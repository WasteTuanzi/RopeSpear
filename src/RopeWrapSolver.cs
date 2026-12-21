using System.Collections.Generic;
using UnityEngine;

namespace Tuanzi.RopeSpear;

/// <summary>
/// 轻量「角点栈」缠绕求解器 —— 2026-11-15 从头重设计的绳索核心。
///
/// 目标（参考「拉电线」类游戏）：绳子**始终是绷直的分段折线**
/// <c>A → 凸角₁ → … → 凸角ₙ → B</c>，绕过障碍就挂住，折角稳定保持，
/// 不做粒子、不做积分、不做下垂 / 摆动 / 软体，也没有逐帧路径规划。
///
/// 三条铁律（前几版所有失败都源于违反其中一条）：
/// 1. **角点是障碍的真实外凸角**，世界坐标固定，由地形决定；
///    端点 A/B 微动不会让角点集合重排 → 不抖、不漂。
/// 2. **只在某一段确实穿过实体时才插入新角点**，绝不凭空产生绕远的假拐点。
/// 3. **只在该角点两侧的转向符号翻转时才解开**；
///    绝不因为「当前 A→B 直线通畅」就删角点 —— 那会让绳子在一帧内
///    从障碍一侧「切」到另一侧，正是反复出现的换侧穿墙。
///
/// 每帧代价：折线段数 × ≤5px 步长的 tile 采样，加上静止短路（A/B 不变时零计算）。
/// 没有凸包、没有扫掠认证、没有分配密集的候选列表。
///
/// 地形判据照玩家 <c>BodyChunk.SolidFloor</c>：Solid 全向阻挡、
/// Floor（单向平台）可选；<c>horizontalBeam</c> / <c>verticalBeam</c> / Slope
/// 一律不参与 —— 梁和杆是 Player 的攀爬逻辑，不属于玩家身体碰撞。
/// </summary>
internal sealed class RopeWrapSolver
{
    private const float ProbeStep = 5f;        // < tile 20px，不会漏过穿过的格子
    private const float TurnDeadzone = 0.05f;  // sin(转角) 阈值，约 2.9°，过滤端点抖动
    private const int CornerScanRadius = 6;    // 在首个阻挡 tile 周围找外凸角的范围（tile）
    private const float MinCornerSpacing = 18f;// 角点之间最小间距，防同一障碍四角被反复插满
    private const int MaxProbeSteps = 512;
    // 每帧最多新建 2 个角点。旧版给 6 轮，一帧内就能把同一块障碍的四个角
    // 全插进去，画面上就是绕成一圈矩形锯齿（16:59 / 17:00 视频实测）。
    private const int MaxWrapPerFrame = 2;

    private struct Wrap
    {
        public Vector2 P;
        public float Sign;   // 建立时的转向符号，unwrap 判据
        public long Key;     // 网格点身份，用于去重，防止同一角反复插入
    }

    private readonly List<Wrap> _wraps = new();
    private readonly List<Vector2> _path = new();

    private Room? _room;
    private Vector2 _lastA, _lastB;
    private bool _hasLast;

    // 运行参数（每帧从配置刷新，不读磁盘）
    private float _padding = 3f;
    private int _maxWraps = 12;
    private bool _collide = true;
    private bool _platforms = false;   // 默认只认 Solid；Floor 需显式开启

    public IReadOnlyList<Vector2> Path => _path;
    public int Count => _path.Count;
    public float Length { get; private set; }
    public string Failure { get; private set; } = "None";
    public bool Frozen { get; private set; }
    public bool Idle { get; private set; }

    public void Configure(Room room, RopeTetherConfig cfg)
    {
        if (!ReferenceEquals(_room, room))
        {
            _room = room;
            _hasLast = false;
        }
        _padding = Mathf.Clamp(cfg.WrapPadding, 0.5f, 10f);
        _maxWraps = Mathf.Clamp(cfg.MaxWrapPoints, 1, 24);
        _collide = cfg.TerrainCollision;
        // Floor 是**单向平台**（BodyChunk.cs:654 用 lastPos.y 判断），玩家可从下方穿过。
        // 旧版不分方向把 Floor 当全向墙，工业房间大量平台 → 每帧一堆假穿墙 → 疯狂插角点。
        // 默认只认 Solid；Floor 需显式开启，仍按全向处理（保守，宁可少缠不绕乱）。
        _platforms = cfg.CollisionLevel >= 0.5f;
    }

    public void Reset(Vector2 a, Vector2 b)
    {
        _wraps.Clear();
        Frozen = false;
        Failure = "None";
        _hasLast = false;
        Rebuild(a, b);
        _lastA = a; _lastB = b; _hasLast = true;
    }

    /// <summary>冻结一整条路径（收回动画 / 远端权威形状回放），不做任何求解。</summary>
    public void Freeze(Vector2[] positions)
    {
        _path.Clear();
        if (positions is not null)
            for (var i = 0; i < positions.Length; i++) _path.Add(positions[i]);
        if (_path.Count < 2) { _path.Clear(); _path.Add(Vector2.zero); _path.Add(Vector2.zero); }
        Frozen = true;
        Idle = false;
        RecomputeLength();
    }

    /// <summary>每帧推进。只做「解开 → 补挂 → 重建折线」三件事。</summary>
    public void Step(Vector2 a, Vector2 b)
    {
        if (_room is null) { Failure = "NoRoom"; Rebuild(a, b); return; }
        if (Frozen) { Frozen = false; _hasLast = false; }   // 冻结结束后重新接管

        Failure = "None";
        Idle = _hasLast && a == _lastA && b == _lastB;
        if (Idle) { Rebuild(a, b); return; }                 // 静止：零计算，形状完全不动
        _lastA = a; _lastB = b; _hasLast = true;

        // 1) 解开：转向符号翻转的角点才弹栈
        Unwrap(a, b);

        // 2) 补挂：逐段找确实穿墙的段，在真实外凸角插入。
        //    严格限制每帧新增数量：缠绕是逐帧自然建立的，一帧插满只会得到锯齿。
        int added = 0;
        for (var pass = 0; pass < MaxWrapPerFrame && added < MaxWrapPerFrame
                           && _wraps.Count < _maxWraps; pass++)
        {
            Rebuild(a, b);
            if (!_collide || !TryWrapOne(a, b)) break;
            added++;
        }

        Rebuild(a, b);
    }

    // ---------------------------------------------------------------- 解开

    /// <summary>
    /// 从后往前检查每个角点：q→p→r 的归一化转向若与建立时符号相反，说明
    /// 绳子已经绕回到该角的另一侧，解开。从小幅抖动到真正绕过之间用
    /// <see cref="TurnDeadzone"/> 做死区，避免端点微动把缠绕解掉。
    /// </summary>
    private void Unwrap(Vector2 a, Vector2 b)
    {
        for (var guard = 0; guard < _maxWraps + 2; guard++)
        {
            bool removed = false;
            for (var i = _wraps.Count - 1; i >= 0; i--)
            {
                var q = i == 0 ? a : _wraps[i - 1].P;
                var r = i == _wraps.Count - 1 ? b : _wraps[i + 1].P;
                float turn = Turn(q, _wraps[i].P, r);
                if (Mathf.Abs(turn) > TurnDeadzone && Mathf.Sign(turn) != _wraps[i].Sign)
                {
                    _wraps.RemoveAt(i);
                    removed = true;
                    break;   // 相邻关系变了，重新从头判
                }
            }
            if (!removed) break;
        }
    }

    /// <summary>q→p→r 的归一化转向 = sin(夹角)，正值左转、负值右转。</summary>
    private static float Turn(Vector2 q, Vector2 p, Vector2 r)
    {
        var d1 = p - q;
        var d2 = r - p;
        float l1 = d1.magnitude, l2 = d2.magnitude;
        if (l1 < 0.001f || l2 < 0.001f) return 0f;
        float cross = d1.x * d2.y - d1.y * d2.x;
        return Mathf.Clamp(cross / (l1 * l2), -1f, 1f);
    }

    // ---------------------------------------------------------------- 补挂

    /// <summary>扫描折线，找到第一条确实穿过实体的段并插入一个角点。</summary>
    private bool TryWrapOne(Vector2 a, Vector2 b)
    {
        for (var i = 0; i < _path.Count - 1; i++)
        {
            var u = _path[i];
            var v = _path[i + 1];
            if (!FirstBlockedTile(u, v, out int hx, out int hy)) continue;

            if (!FindConvexCorner(u, v, hx, hy, out Vector2 c, out long key))
            {
                Failure = "NoConvexCorner";
                return false;   // 保留现状，不清空绳索
            }

            // _path = [a, w0, w1, ..., wn-1, b]；段 i 的插入位置就是 wraps[i]
            var q = i == 0 ? a : _wraps[i - 1].P;
            var r = i >= _wraps.Count ? b : _wraps[i].P;
            float turn = Turn(q, c, r);
            if (Mathf.Abs(turn) < TurnDeadzone) continue;   // 共线角没有意义

            _wraps.Insert(Mathf.Min(i, _wraps.Count),
                new Wrap { P = c, Sign = Mathf.Sign(turn), Key = key });
            return true;
        }
        return false;
    }

    /// <summary>
    /// 在首个阻挡 tile 周围枚举**外凸网格角**（四周 4 个 tile 里恰好 1 个是实体），
    /// 按角点象限向外扩 <c>WrapPadding</c>，要求能从段起点 u 直连到达，
    /// 取代价 <c>|u-c| + |c-v|</c> 最小的一个。
    ///
    /// 注意：不能用「角点离终点更近」过滤（绕长墙必然绕远，会否掉全部有效角点）；
    /// 也不能只在 3×3 邻域找（撞在长墙中部时找不到端点）。用 Key 去重防止
    /// 同一个角被反复插入堆积成缠绕。
    /// </summary>
    private bool FindConvexCorner(Vector2 u, Vector2 v, int hx, int hy,
                                 out Vector2 best, out long bestKey)
    {
        best = Vector2.zero;
        bestKey = 0;
        bool found = false;
        float bestCost = float.MaxValue;

        for (int gx = hx - CornerScanRadius; gx <= hx + CornerScanRadius; gx++)
            for (int gy = hy - CornerScanRadius; gy <= hy + CornerScanRadius; gy++)
            {
                // 网格点 (gx,gy) 周围四个 tile
                bool s00 = Solid(gx - 1, gy - 1), s10 = Solid(gx, gy - 1);
                bool s01 = Solid(gx - 1, gy), s11 = Solid(gx, gy);
                int count = (s00 ? 1 : 0) + (s10 ? 1 : 0) + (s01 ? 1 : 0) + (s11 ? 1 : 0);
                if (count != 1) continue;   // 只要干净的外凸角

                // 用 long 编码避免 gx/gy 为负时碰撞；旧版 int 编码在负坐标会串号。
                long key = ((long)gx << 32) | (uint)gy;

                // 实体所在象限的反方向即绳子该待的那一侧
                float ox = s10 || s11 ? -1f : 1f;
                float oy = s01 || s11 ? -1f : 1f;
                var centre = _room!.MiddleOfTile(gx, gy);
                var c = new Vector2(centre.x - 10f + ox * _padding,
                                    centre.y - 10f + oy * _padding);
                if ((c - u).sqrMagnitude < 4f || (c - v).sqrMagnitude < 4f) continue;

                // 同一角去重复 + 与已有角点保持间距：否则同一块矩形障碍的四个角
                // 会被轮流插满，折线绕成一圈锯齿（视频里右侧那团矩形就是这么来的）。
                bool tooClose = false;
                for (var k = 0; k < _wraps.Count; k++)
                    if (_wraps[k].Key == key || Vector2.Distance(_wraps[k].P, c) < MinCornerSpacing)
                    { tooClose = true; break; }
                if (tooClose) continue;

                if (!SegmentClear(u, c)) continue;

                float cost = Vector2.Distance(u, c) + Vector2.Distance(c, v);
                if (cost < bestCost) { bestCost = cost; best = c; bestKey = key; found = true; }
            }
        return found;   // 不能用 key != 0 判断：网格点 (0,0) 的 key 恰好是 0
    }

    // ---------------------------------------------------------------- 地形查询

    private bool Solid(int tx, int ty)
    {
        if (_room is null) return false;
        var t = _room.GetTile(tx, ty).Terrain;
        if (t == Room.Tile.TerrainType.Solid) return true;
        return _platforms && t == Room.Tile.TerrainType.Floor;
    }

    /// <summary>
    /// 沿线段按 ≤5px 采样，返回第一个落在实体内的 tile。
    /// 端点自己陷在实体里（插墙矛的矛尾、管道口）属于合法状态，跳过该段 ——
    /// 否则绳子末端会被推离矛，画出可见缝隙。
    /// 这是**局部碰撞查询**，不是求 A→B 可见性 / 最短路径 / 绕行拓扑。
    /// </summary>
    private bool FirstBlockedTile(Vector2 u, Vector2 v, out int hx, out int hy)
    {
        hx = hy = 0;
        if (!_collide || _room is null) return false;
        var tu = _room.GetTilePosition(u);
        var tv = _room.GetTilePosition(v);
        if (Solid(tu.x, tu.y) || Solid(tv.x, tv.y)) return false;

        int steps = Mathf.Clamp(Mathf.CeilToInt(Vector2.Distance(u, v) / ProbeStep), 1, MaxProbeSteps);
        for (var s = 1; s < steps; s++)
        {
            var p = Vector2.Lerp(u, v, s / (float)steps);
            var t = _room.GetTilePosition(p);
            if (Solid(t.x, t.y)) { hx = t.x; hy = t.y; return true; }
        }
        return false;
    }

    /// <summary>候选角点必须能从段起点直连到达，否则插进去只是无效折点。</summary>
    private bool SegmentClear(Vector2 u, Vector2 c)
    {
        if (_room is null) return false;
        var tu = _room.GetTilePosition(u);
        if (Solid(tu.x, tu.y)) return false;
        int steps = Mathf.Clamp(Mathf.CeilToInt(Vector2.Distance(u, c) / ProbeStep), 1, MaxProbeSteps);
        for (var s = 1; s <= steps; s++)
        {
            var p = Vector2.Lerp(u, c, s / (float)steps);
            var t = _room.GetTilePosition(p);
            if (Solid(t.x, t.y)) return false;
        }
        return true;
    }

    // ---------------------------------------------------------------- 折线

    private void Rebuild(Vector2 a, Vector2 b)
    {
        _path.Clear();
        _path.Add(a);
        for (var i = 0; i < _wraps.Count; i++) _path.Add(_wraps[i].P);
        _path.Add(b);
        RecomputeLength();
    }

    private void RecomputeLength()
    {
        float total = 0f;
        for (var i = 1; i < _path.Count; i++)
            total += Vector2.Distance(_path[i - 1], _path[i]);
        Length = total;
    }
}
