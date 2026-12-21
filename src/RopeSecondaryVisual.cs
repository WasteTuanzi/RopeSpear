using System;
using System.Collections.Generic;
using UnityEngine;

namespace Tuanzi.RopeSpear;

/// <summary>
/// 每跨按弧长求悬链线平衡位置。每个内节点独立积分，受固定端、材料长度与地形约束。
/// 只有完整绳段的扫掠通过检查后，绘制端才能在两帧之间插值。
/// </summary>
internal sealed class RopeSecondaryVisual
{
    internal const int Capacity = 256;
    private const int MaxSpanSegments = 40;
    // 新外观不能用零碰撞体计数掩盖巨大房间的整行地形查询成本。
    // 这是新增查询行的保守格读取预估预算，不承诺约束权威层已有共享缓存校验的总CPU。
    internal const int RoomQueryCellBudget = 8192;
    private readonly Vector2[] _route = new Vector2[128];
    private readonly Vector2[] _points = new Vector2[Capacity];
    private float _freeSag;
    private readonly float[] _sag = new float[127], _savedSag = new float[127];
    private readonly Vector2[] _previousPoints = new Vector2[Capacity];
    private readonly Vector2[] _endpointDisplacement = new Vector2[128];
    private struct Particle
    {
        internal Vector2 Offset, Velocity;
    }
    // 两个紧凑缓冲区按 span 记录内点，采样密度变更时按材料坐标重采样。
    private Particle[] _nodes = new Particle[Capacity], _savedNodes = new Particle[Capacity];
    private readonly int[] _sizes = new int[127], _savedSizes = new int[127], _starts = new int[127];
    private readonly Vector2[] _chord = new Vector2[MaxSpanSegments + 1];
    private readonly Vector2[] _target = new Vector2[MaxSpanSegments + 1];
    private readonly Vector2[] _trial = new Vector2[MaxSpanSegments + 1];
    private readonly Vector2[] _start = new Vector2[MaxSpanSegments + 1];
    private readonly int[] _segments = new int[127];
    private readonly int[] _layout = new int[127];
    private readonly int[] _quiet = new int[127];
    private readonly float[] _spanLengths = new float[127];
    private readonly float[] _limits = new float[127];
    private readonly List<RopeCollider> _colliders = new();
    private readonly float[,] _weights = new float[MaxSpanSegments + 1, MaxSpanSegments + 1];
    private IRopeCollisionWorld? _world;
    private long _version;
    private int _routeCount, _extra, _budget;
    private float _lastMaterial, _radius, _spacing, _gravity, _damping, _maxSag;
    // 动力身份独立于当前显示及插值证书；暂停不能删除潜在振幅。
    private bool _ready, _currentCertified, _previousCertified, _interpolate, _terrain, _slopes;
    private readonly int[] _historySpan = new int[127];
    private readonly int[] _savedSegments = new int[127];
    private readonly int[] _displaySegments = new int[127];
    private readonly int[] _savedDisplaySegments = new int[127];
    private readonly int[] _savedOffsets = new int[127];
    private readonly int[] _savedQuiet = new int[127];
    private readonly float[] _savedLimits = new float[127];

    private readonly Vector2[] _nextDisplacement = new Vector2[128];
    private bool _curved;
    internal string Reason { get; private set; } = string.Empty;
    private RopeTetherConfig? _renderConfig;
    private object? _renderGame;
    private int _renderClock, _renderRoomWidth, _renderRoomHeight;

    internal int Count { get; private set; }
    internal int ColliderTests { get; private set; }
    internal int WorldQueries { get; private set; }
    internal int ReservedRoomQueryCells { get; private set; }
    internal int Fallbacks { get; private set; }
    internal int SleepingSpans { get; private set; }
    internal float Length { get; private set; }
    internal float SlackBudget { get; private set; }
    internal float CertifiedHalfWidth { get; private set; }
    internal double StepMilliseconds { get; private set; }
    internal string Failure { get; private set; } = string.Empty;

    internal RopeSecondaryVisual()
    {
        for (int n = 2; n <= MaxSpanSegments; n++)
            for (int j = 1; j < n; j++) _weights[n, j] = (float)Math.Sin(Math.PI * j / n);
    }

    internal void Clear()
    {
        _freeSag = 0;
        _ready = _currentCertified = _previousCertified = _interpolate = false;
        Reason = string.Empty;
        Count = _routeCount = 0;
        Length = SlackBudget = 0f;
        ColliderTests = WorldQueries = Fallbacks = SleepingSpans = ReservedRoomQueryCells = 0;
        StepMilliseconds = 0d;
        Failure = string.Empty;
    }

    internal int CopyTo(Vector2[] output)
    {
        if (output == null || output.Length < Count)
            throw new ArgumentException("外观缓冲不足，不能截断固定支点或绳尾", nameof(output));
        if (!CurrentRenderValid()) return 0;
        for (int i = 0; i < Count; i++) output[i] = _points[i];
        return Count;
    }

    internal int CopyTo(Vector2[] output, float timeStacker)
    {
        if (output == null || output.Length < Count)
            throw new ArgumentException("外观缓冲不足，不能截断固定支点或绳尾", nameof(output));
        // 只读取 Update 已提交的证书；Draw 不做查询、积分或修改历史。
        if (!CurrentRenderValid()) return 0;
        bool valid = _interpolate && _ready
            && _renderConfig != null && _renderConfig.SecondaryPhysics
            && _renderConfig.TerrainCollision == _terrain && _renderConfig.CollisionSlopes == _slopes
            && Safe(_renderConfig.Thickness, 1.6f, 0.1f, 100f) <= CertifiedHalfWidth
            && Safe(_renderConfig.MaxLength, 0f, 0f, 1000000f) >= _lastMaterial;
        float t = valid ? Safe(timeStacker, 1f, 0f, 1f) : 1f;
        for (int i = 0; i < Count; i++)
            output[i] = t == 1f ? _points[i] : t == 0f ? _previousPoints[i]
                : _previousPoints[i] + (_points[i] - _previousPoints[i]) * t;
        return Count;
    }

    private bool CurrentRenderValid()
    {
        if (!_currentCertified || _renderConfig == null) return false;
        try
        {
            return RenderWorldValid() && _renderConfig.SecondaryPhysics
                && _renderConfig.TerrainCollision == _terrain && _renderConfig.CollisionSlopes == _slopes
                && (!_curved || Length <= Safe(_renderConfig.MaxLength, 0f, 0f, 1000000f) + 0.002f);
        }
        catch { return false; }
    }

    internal void Pause(string reason, Vector2 a, Vector2 b)
    {
        // 暂停只撤销可见证书，不改变低维动力和端点历史。
        _currentCertified = _interpolate = false;
        Count = 0; Length = 0f;
        ColliderTests = WorldQueries = ReservedRoomQueryCells = SleepingSpans = 0;
        Fallbacks = 1; Reason = reason; Failure = string.Empty; StepMilliseconds = 0d;
        if (_ready && RopeCollisionGeometry.Finite(a) && RopeCollisionGeometry.Finite(b))
        {
            // 权威认证暂停仍知道真实两端，避免恢复时把多tick恒速误作一次启动。
            _endpointDisplacement[0] = a - _route[0]; _route[0] = a;
            _endpointDisplacement[_routeCount - 1] = b - _route[_routeCount - 1]; _route[_routeCount - 1] = b;
        }
    }

    private bool RenderWorldValid()
    {
        // Room 的 GeometryVersion 会校验整行地形，不能在 Draw 中读取它。
        // 只消费同游戏 tick 的 Update 证书；没有游戏时钟则保守拒绝插值。
        if (_world is RoomRopeCollisionWorld roomWorld)
        {
            var room = roomWorld.Room;
            return _renderGame != null && ReferenceEquals(room.game, _renderGame)
                && room.game.clock == _renderClock && room.TileWidth == _renderRoomWidth
                && room.TileHeight == _renderRoomHeight;
        }
        // 无版本接口只允许当前Update已验收链，不具备任何跨tick插值保证。
        if (_world is not IRopeWorldState state) return _world != null;
        return (!state.HasDynamicColliders || !_curved) && state.GeometryVersion == _version;
    }

    internal static float Safe(float value, float fallback, float min, float max) =>
        float.IsNaN(value) || float.IsInfinity(value) ? fallback : Math.Max(min, Math.Min(max, value));

    internal void Step(IRopeCollisionWorld world, IReadOnlyList<Vector2> route,
        float paidOutLength, float halfWidth, RopeTetherConfig cfg, RopeRouteCore? core = null)
    {
        long start = cfg.EnableProfiling ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
        Failure = Reason = string.Empty;
        _previousCertified = _currentCertified;
        _currentCertified = _interpolate = false;
        for (int i = 0; i < Count; i++) _previousPoints[i] = _points[i];
        SaveHistory(route);
        CertifiedHalfWidth = Safe(halfWidth, 1.6f, 0.1f, 100f);
        try
        {
            Simulate(world, route, paidOutLength, halfWidth, cfg, core);
        }
        catch (Exception ex)
        {
            // 外观查询/模拟异常不能越过表现层影响真实武器状态。
            // 此接口只接收调用方的合法权威route；降级不伪造新的地形证书。
            RestoreHistory(route);
            AuthorityFallback(route);
            CommitEndpoints(route);
            Fallbacks++;
            Reason = "Exception";
            Failure = ex.GetType().Name;
        }
        finally
        {
            StepMilliseconds = cfg.EnableProfiling
                ? (System.Diagnostics.Stopwatch.GetTimestamp() - start) * 1000d / System.Diagnostics.Stopwatch.Frequency : 0d;
        }
    }

    private void Simulate(IRopeCollisionWorld world, IReadOnlyList<Vector2> route,
        float paidOutLength, float halfWidth, RopeTetherConfig cfg, RopeRouteCore? core = null)
    {
        ColliderTests = WorldQueries = Fallbacks = SleepingSpans = ReservedRoomQueryCells = 0;
        if (route.Count < 2 || route.Count > 128) { Clear(); return; }
        for (int i = 0; i < route.Count; i++)
            if (!RopeCollisionGeometry.Finite(route[i])) { Clear(); return; }
        var state = world as IRopeWorldState;
        long version = state?.GeometryVersion ?? 0;
        float radius = Safe(halfWidth, 1.6f, 0.1f, 100f) + 0.01f;
        float material = Math.Min(Safe(paidOutLength, 0f, 0f, 1000000f), Safe(cfg.MaxLength, 0f, 0f, 1000000f));
        float spacing = Safe(cfg.SecondarySpacing, 12f, 4f, 40f);
        float gravity = Safe(cfg.SecondaryGravity, 0.42f, 0f, 1.5f);
        float damping = Safe(cfg.SecondaryDamping, 0.9f, 0f, 0.99f);
        float maxSag = Safe(cfg.SecondaryMaxSag, 40f, 0f, 100f);
        int extra = Math.Max(0, Math.Min(128, cfg.SecondaryExtraPoints));
        int budget = Math.Max(0, Math.Min(16384, cfg.SecondaryColliderBudget));
        // 有序固定支点决定动力学身份；设置/地形证书失效不等于振幅和速度失忆。
        bool history = _ready && _routeCount == route.Count;
        for (int i = 0; history && i < route.Count - 1; i++) history &= _historySpan[i] == i;
        bool sameCollision = _previousCertified && ReferenceEquals(_world, world) && radius == _radius
            && cfg.TerrainCollision == _terrain && cfg.CollisionSlopes == _slopes
            && (state == null || version == _version);
        bool settingsChanged = extra != _extra || spacing != _spacing || gravity != _gravity
            || damping != _damping || maxSag != _maxSag || budget != _budget;
        bool motionCertified = history && sameCollision && state != null && material == _lastMaterial;
        // 没有版本保证的世界不允许休眠；动态碰撞不属于本阶段，直接使用原路线。
        bool supported = state == null || !state.HasDynamicColliders;
        float routeLength = 0f;
        for (int i = 0; i < route.Count - 1; i++)
        {
            _spanLengths[i] = Vector2.Distance(route[i], route[i + 1]);
            routeLength += _spanLengths[i];
        }
        if (float.IsNaN(routeLength) || float.IsInfinity(routeLength)) { Clear(); return; }
        // 同材料不代表旧直段一定在当前材料包络内：未放出的旧端距可能更长。
        // 折线弧长对对应点线性插值是凸函数，前后都在包络内才能保证中间态不超料。
        motionCertified &= Length <= Math.Max(routeLength, material);
        int previousCount = Count;
        SlackBudget = Math.Max(0f, material - routeLength);
        if (cfg.FollowTerrainAtEndpoints)
        {
            // 绳矛走轻量路径。独立 RopeBase 使用方仍可选择原有的逐节点模拟。
            SimpleSpans(world, route, core, supported && sameCollision && !settingsChanged && material == _lastMaterial,
                supported ? extra : 0, spacing, gravity, damping, maxSag, Math.Min(512, budget), radius, routeLength);
            motionCertified = SlackBudget > 0f && motionCertified && previousCount == Count && !settingsChanged
                && CertifySimpleInterpolation(world, radius, Math.Min(512, budget));
        }
        else
        {
            // 完整保留每次出现的支点（包括重复点），额外容量只用于边内细分。
            // 投掷会拉长span，密度不能永久锁在Begin时极短的两点布局。
            int retained = 0;
            for (int i = 0; i < route.Count - 1; i++)
            {
                int h = _historySpan[i];
                bool keepSample = h >= 0 && _savedSizes[h] > 1
                    && _spanLengths[i] > 0.0001f && SlackBudget > 0.0001f && retained < extra;
                _layout[i] = keepSample ? 2 : 1;
                if (keepSample) retained++;
            }
            for (int k = retained; k < extra; k++)
            {
                int best = -1; float benefit = 0f;
                for (int i = 0; i < route.Count - 1; i++)
                {
                    // 围绕密度阈值留出 10% spacing 的滞回带，避免端点细微往返使布局闪烁。
                    int h = _historySpan[i];
                    float hysteresis = h >= 0 ? spacing * (_savedSegments[h] > _layout[i] ? -0.1f : 0.1f) : 0f;
                    if (_layout[i] >= MaxSpanSegments || _spanLengths[i] <= spacing * _layout[i] + hysteresis) continue;
                    float score = _spanLengths[i] / _layout[i];
                    if (score > benefit) { benefit = score; best = i; }
                }
                if (best < 0) break;
                _layout[best]++;
            }
            Count = 1; _points[0] = route[0]; Length = 0f;
            int roomCellsLeft = RoomQueryCellBudget;
            int previousOffset = 0, write = 0, remaining = 0;
            for (int i = 0; i < route.Count - 1; i++) remaining += _layout[i] - 1;
            for (int i = 0; i < route.Count - 1; i++)
            {
                int h = _historySpan[i];
                bool spanHistory = h >= 0;
                previousOffset = spanHistory ? _savedOffsets[h] : -1;
                bool spanRebuilt = !spanHistory || !sameCollision || _savedDisplaySegments[h] != _layout[i];
                _segments[i] = _layout[i];
                if (spanRebuilt)
                {
                    // 布局不同无法对应真实旧采样，只验收当前链，明确拒绝旧链过渡插值。
                    if (_ready)
                    {
                        Fallbacks++;
                        Note(!spanHistory || _savedDisplaySegments[h] != _layout[i] ? "Layout" : "CertificateChanged");
                    }
                    motionCertified = false;
                }
                _quiet[i] = !spanRebuilt ? _savedQuiet[h] : 0;
                var a = route[i]; var b = route[i + 1]; int n = _segments[i];
                var displacementA = spanHistory ? a - _route[h] : Vector2.zero;
                var displacementB = spanHistory ? b - _route[h + 1] : Vector2.zero;
                var acceleration = spanHistory ? (displacementA - _endpointDisplacement[h]
                    + displacementB - _endpointDisplacement[h + 1]) * -0.22f : Vector2.zero;
                float allowance = routeLength > 0.0001f ? SlackBudget * (_spanLengths[i] / routeLength) : 0f;
                float limit = _spanLengths[i] + allowance;
                bool stationary = !spanRebuilt && !settingsChanged && Equal(a, _route[h]) && Equal(b, _route[h + 1])
                    && acceleration.sqrMagnitude == 0f && material == _lastMaterial && limit == _savedLimits[h];
                bool sleep = stationary && state != null && _quiet[i] >= 12;
                int oldN = spanHistory ? _savedSizes[h] : 1;
                _limits[i] = limit;
                _displaySegments[i] = n;
                bool active = cfg.SecondaryPhysics && supported && n > 1 && allowance >= 0.0001f
                    && maxSag > 0f && ColliderTests < budget;
                bool commit = false;
                if (!active)
                {
                    if (oldN > 1 || (n > 1 && ColliderTests >= budget)) Fallbacks++;
                    motionCertified = false;
                    Note(allowance < 0.0001f ? "Taut" : budget == 0 || ColliderTests >= budget ? "ColliderBudget"
                        : !supported ? "DynamicWorld" : n == 1 ? "Layout" : "Disabled");
                }
                else if (sleep)
                {
                    SleepingSpans++;
                    for (int j = 0; j <= n; j++) _trial[j] = _previousPoints[previousOffset + j];
                    commit = true;
                }
                else
                {
                    Equilibrium(a, b, n, limit, maxSag);
                    var min = Vector2.Min(a, b); var max = Vector2.Max(a, b);
                    for (int j = 0; j <= n; j++)
                    {
                        _start[j] = spanRebuilt ? _chord[j] : _previousPoints[previousOffset + j];
                        Include(_start[j], ref min, ref max);
                        if (j == 0 || j == n) { _trial[j] = _chord[j]; continue; }
                        var node = History(h, j, n);
                        var offset = node.Offset;
                        var target = _target[j];
                        var impulse = acceleration * _weights[n, j];
                        // 各点向自身的平衡位置运动。由接触面支撑的节点可单独停止。
                        var drive = target * gravity / Math.Max(1f, _depth);
                        var velocity = node.Velocity * damping + drive - offset * 0.005f + impulse;
                        if (velocity.sqrMagnitude > 144f) velocity = velocity.normalized * 12f;
                        var next = offset + velocity;
                        if (target.sqrMagnitude > 0.00001f)
                        {
                            float excess = Vector2.Dot(next - target, target) / target.sqrMagnitude;
                            if (excess > 0f) next -= target * excess;
                        }
                        if (next.sqrMagnitude > maxSag * maxSag) next = next.normalized * maxSag;
                        _trial[j] = _chord[j] + next;
                        Include(_trial[j], ref min, ref max);
                    }
                    LimitLength(n, limit);
                    var shell = new Vector2(radius, radius);
                    if (ReserveRoomQuery(world, min - shell, max + shell, cfg.TerrainCollision, ref roomCellsLeft))
                    {
                        ReservedRoomQueryCells = RoomQueryCellBudget - roomCellsLeft;
                        _colliders.Clear(); WorldQueries++;
                        world.Query(min - shell, max + shell, _colliders);
                        commit = ProjectContacts(n, radius, budget, limit);
                        if (!commit && !spanRebuilt && ColliderTests < budget)
                        {
                            // 当旧端点和新端点之间的扫掠受阻，只能提交独立验收的新静态形状。
                            motionCertified = false; Fallbacks++;
                            Array.Copy(_chord, _start, n + 1);
                            commit = ProjectContacts(n, radius, budget, limit);
                        }
                        if (!commit) Note(ColliderTests >= budget ? "ColliderBudget" : "MotionRejected");
                    }
                    else Note("QueryBudget");
                    if (!commit) { Fallbacks++; motionCertified = false; }
                }

                bool quiet = stationary && commit;
                // 即使本帧拉紧或无预算，也保存可容纳的动力历史。
                remaining -= n - 1;
                int saved = commit ? n : Math.Min(oldN, Capacity - write - remaining + 1);
                _sizes[i] = saved;
                for (int j = 1; j < saved; j++)
                {
                    var particle = History(h, j, saved);
                    if (commit && !sleep)
                    {
                        var offset = _trial[j] - _chord[j];
                        particle.Velocity = offset - particle.Offset;
                        particle.Offset = offset;
                        if (particle.Velocity.sqrMagnitude > 0.0004f) quiet = false;
                    }
                    _nodes[write++] = particle;
                }
                _quiet[i] = quiet ? _quiet[i] + 1 : 0;
                var previous = a;
                for (int j = 1; j <= n; j++)
                {
                    var point = j == n ? b : commit ? _trial[j] : a + (b - a) * (j / (float)n);
                    _points[Count++] = point; Length += Vector2.Distance(previous, point); previous = point;
                }
            }
        }
        // Query期间地形版本变化时不能提交候选；保留动力历史但隐藏未认证外观。
        if (state != null && state.GeometryVersion != version)
        {
            RestoreHistory(route);
            AuthorityFallback(route); CommitEndpoints(route); Fallbacks++; Note("WorldChanged");
            return;
        }
        // 拉紧/预算降级分支同样提交端点位移，否则再次松绳会把整段恒速误当启动。
        CommitEndpoints(route);
        _world = world; _version = version; _radius = radius;
        _extra = extra; _spacing = spacing; _gravity = gravity; _damping = damping;
        _maxSag = maxSag; _budget = budget; _lastMaterial = material; _ready = true;
        _terrain = cfg.TerrainCollision; _slopes = cfg.CollisionSlopes; _renderConfig = cfg;
        if (world is RoomRopeCollisionWorld roomWorld)
        {
            _renderGame = roomWorld.Room.game;
            _renderClock = roomWorld.Room.game?.clock ?? 0;
            _renderRoomWidth = roomWorld.Room.TileWidth; _renderRoomHeight = roomWorld.Room.TileHeight;
        }
        _currentCertified = true;
        // 直段细分后的 float 长度累加误差会随端点位置跳动。拉紧时根本没有
        // 下垂材料，权威路线可以受拉超过 MaxLength，不能误判成超料松绳而隐藏。
        _curved = SlackBudget > 0f && Length > routeLength + 0.0001f;
        if (SlackBudget == 0f) Length = routeLength;
        _interpolate = motionCertified && Fallbacks == 0;
    }

    private bool CertifySimpleInterpolation(IRopeCollisionWorld world, float radius, int budget)
    {
        if (Count < 2 || Fallbacks != 0) return false;
        int cells = RoomQueryCellBudget - ReservedRoomQueryCells;
        var pad = new Vector2(radius, radius);
        for (int i = 1; i < Count; i++)
        {
            var a = _previousPoints[i - 1];
            var b = _previousPoints[i];
            var c = _points[i - 1];
            var d = _points[i];
            if (Equal(a,c) && Equal(b,d)) continue;
            var min = Vector2.Min(Vector2.Min(a,b),Vector2.Min(c,d)) - pad;
            var max = Vector2.Max(Vector2.Max(a,b),Vector2.Max(c,d)) + pad;
            if (ColliderTests >= budget || !ReserveRoomQuery(world,min,max,true,ref cells)) return false;
            ReservedRoomQueryCells = RoomQueryCellBudget - cells;
            _colliders.Clear();
            WorldQueries++;
            world.Query(min,max,_colliders);
            foreach (var collider in _colliders)
            {
                if (ColliderTests >= budget) return false;
                ColliderTests++;
                if (!(RopeCollisionGeometry.HullDistance(a,b,c,d,collider) >= radius)) return false;
            }
        }
        return true;
    }

    // 每跨一个自由度。向下的抛物线近似浅悬链线，所有偏移仅用于显示。
    private void SimpleSpans(IRopeCollisionWorld world, IReadOnlyList<Vector2> route, RopeRouteCore? core,
        bool reusable, int extra, float spacing, float gravity, float damping, float maxSag, int budget,
        float radius, float routeLength)
    {
        if (reusable && _freeSag > 0f && route.Count == _routeCount && Count >= 2
            && world is IRopeWorldState && core != null)
        {
            bool same = true;
            for (int k=0; k<route.Count; k++)
                if (!Equal(route[k],_route[k])) { same=false; break; }
            if (same) { SleepingSpans=route.Count-1; return; }
        }
        Count = 1; _points[0] = route[0]; Length = 0;
        int cells = RoomQueryCellBudget;
        float priorSag = _ready ? _freeSag : 0f;
        _freeSag = 0f;
        float previousPeak = priorSag;
        if (_ready && route.Count != _routeCount && (route.Count==2 || _routeCount==2))
            for(int k=0;k<_routeCount-1;k++) previousPeak=Math.Max(previousPeak,_savedSag[k]);
        for (int i = 0; i < route.Count - 1; i++)
        {
            int end = i+1;
            while (core != null && end < route.Count-1 && end-i < 8
                && core.TryGetCornerSource(end, out var wall) && route[end].y < wall.y) end++;
            if (end > i+1 && SlackBudget > 0 && extra > 0 && ColliderTests < budget
                && Underpass(world, route, i, end, routeLength, maxSag, gravity, radius, budget, ref cells, ref extra))
            {
                i = end-1;
                continue;
            }
            var a = route[i]; var b = route[i+1];
            int h = _historySpan[i];
            float d = _spanLengths[i];
            float slack = routeLength > 0 ? SlackBudget * (d / routeLength) : 0;
            // 抛物线弧长增量不超过 8*sag²/(3*d)，每跨只花自己的余量。
            float target = Math.Min(maxSag, (float)Math.Sqrt(0.375 * d * slack));
            target = Math.Min(target, Math.Abs(a.x - b.x) * 0.22f) * Math.Min(1f, gravity / 0.42f);
            // 下角不能承担向上的拉力，贴底的跨保留合法折线。
            if (core != null && (core.TryGetCornerSource(i, out var u) && a.y < u.y ||
                core.TryGetCornerSource(i+1, out var v) && b.y < v.y)) target = 0;
            int n = target < 0.1f || budget == 0 ? 1 :
                Math.Min(1 + extra, Math.Max(2, Math.Min(8, (int)Math.Ceiling(d / Math.Max(20f, spacing)))));
            extra -= n - 1;
            _sizes[i] = 1;
            _segments[i] = _displaySegments[i] = n;
            bool still = reusable && h >= 0 && _savedDisplaySegments[h] == n &&
                Equal(a, _route[h]) && Equal(b, _route[h+1]) && target == _savedLimits[h];
            _limits[i] = target;
            float sag = 0;
            bool shaped = false;
            _quiet[i] = 0;
            if (n > 1 && still && _savedQuiet[h] > 0)
            {
                sag = _savedSag[h]; _quiet[i] = 1; SleepingSpans++;
                Array.Copy(_previousPoints,_savedOffsets[h],_trial,0,n+1);
                shaped=true;
            }
            else if (n > 1)
            {
                float old = h >= 0 ? _savedSag[h] : previousPeak;
                float rate = Math.Max(0.22f, 1f - damping * 0.76f);
                sag = Math.Min(target, old + (target - old) * rate);
                if (target - sag < 0.1f) sag = target;
                var margin = new Vector2(radius, radius);
                var min = Vector2.Min(a,b) - margin - new Vector2(0,sag);
                var max = Vector2.Max(a,b) + margin;
                if (ColliderTests >= budget || !ReserveRoomQuery(world,min,max,true,ref cells))
                { sag = 0; Fallbacks++; Note("Budget"); }
                else
                {
                    _colliders.Clear(); WorldQueries++;
                    world.Query(min,max,_colliders);
                    shaped=FitBow(a,b,n,sag,radius,budget,d+slack);
                    if(!shaped) { sag=0; Fallbacks++; Note("Budget"); }
                    if (ColliderTests < budget && (sag == target || still && Math.Abs(old-sag)<0.04f)) _quiet[i] = 1;
                }
            }
            _sag[i] = sag;
            var last = a;
            for (int j = 1; j <= n; j++)
            {
                var point = j == n ? b : shaped ? _trial[j] : a+(b-a)*(j/(float)n);
                _points[Count++] = point;
                Length += Vector2.Distance(last,point); last = point;
            }
        }
        ReservedRoomQueryCells = RoomQueryCellBudget - cells;
        if (SlackBudget == 0) Note("Taut");
    }

    // 下角只是拉直时的最短路径。把下方连续几段一起放松，保留每个原角的
    // 横坐标，逐段检查原折线到候选绳形之间的完整区域，避免跨过薄墙。
    private bool Underpass(IRopeCollisionWorld world, IReadOnlyList<Vector2> path, int first, int end,
        float total, float maxSag, float gravity, float radius, int budget, ref int cells, ref int extra)
    {
        var a = path[first]; var b = path[end];
        float dx = b.x-a.x;
        if (Math.Abs(dx)<2f || total<=0) return false;
        float length = 0;
        for(int k=first;k<end;k++)
        {
            if ((path[k+1].x-path[k].x)*dx<=0) return false;
            length += _spanLengths[k];
        }
        float limit = length + SlackBudget * (length/total);
        float d = Vector2.Distance(a,b);
        float sag = Math.Min(Math.Min(maxSag, Math.Abs(dx)*0.22f),
            (float)Math.Sqrt(0.375*d*Math.Max(0f,limit-d))) * Math.Min(1f,gravity/0.42f);
        if (sag<0.1f) return false;
        int n=0, left=Math.Min(extra,8);
        var min=a; var max=a;
        _chord[0]=_trial[0]=a;
        for(int k=first;k<end;k++)
        {
            int m=1+Math.Min(left,(int)(8f*_spanLengths[k]/length));
            left-=m-1;
            _layout[k]=m;
            for(int j=1;j<=m;j++)
            {
                var p=j==m ? path[k+1] : path[k]+(path[k+1]-path[k])*(j/(float)m);
                _chord[++n]=p;
                float t=(p.x-a.x)/dx;
                float y=Bow(a,b,t,sag).y;
                _trial[n]=j==m && k+1==end ? b : new Vector2(p.x,Math.Min(p.y,y));
                Include(p,ref min,ref max); Include(_trial[n],ref min,ref max);
            }
        }
        var pad=new Vector2(radius,radius);
        if(!ReserveRoomQuery(world,min-pad,max+pad,true,ref cells)) return false;
        _colliders.Clear(); WorldQueries++; world.Query(min-pad,max+pad,_colliders);
        float lo=0,hi=1;
        for(int pass=0;pass<7 && hi-lo>0.01f && ColliderTests<budget;pass++)
        {
            float f=pass==0 ? 1f : (lo+hi)*0.5f;
            bool ok=true; float arc=0; var prev=a;
            for(int j=1;j<=n && ok;j++)
            {
                var p=_chord[j-1]; var q=_chord[j];
                var next=q+(_trial[j]-q)*f;
                arc+=Vector2.Distance(prev,next);
                foreach(var c in _colliders)
                {
                    if(Math.Max(p.x,q.x)+radius<c.Min.x || Math.Min(p.x,q.x)-radius>c.Max.x ||
                       Math.Min(prev.y,next.y)-radius>c.Max.y || Math.Max(p.y,q.y)+radius<c.Min.y) continue;
                    if(ColliderTests>=budget) {ok=false;break;}
                    ColliderTests++;
                    if(!(RopeCollisionGeometry.HullDistance(p,q,prev,next,c)>=radius)) {ok=false;break;}
                }
                prev=next;
            }
            if(ok && arc<=limit) lo=f; else hi=f;
        }
        if(lo<=0) return false;
        if(first==0 && end==path.Count-1) _freeSag=sag*lo;
        for(int k=first;k<end;k++)
        {
            _sizes[k]=1; _segments[k]=_displaySegments[k]=_layout[k];
            _quiet[k]=0; _limits[k]=_sag[k]=0;
            extra-=_layout[k]-1;
        }
        for(int j=1;j<=n;j++)
        {
            var p=_chord[j]+(_trial[j]-_chord[j])*lo;
            Length+=Vector2.Distance(_points[Count-1],p);
            _points[Count++]=p;
        }
        return true;
    }

    private static Vector2 Bow(Vector2 a, Vector2 b, float t, float sag) =>
        a + (b-a)*t - new Vector2(0,4f*sag*t*(1f-t));

    // 台面只托住局部。每次只抬高碰撞边的两个端点，已经检查过的边
    // 因此只会缩小扫掠区域。保留原弦作上界，最后按整跨材料量再次收紧。
    private bool FitBow(Vector2 a, Vector2 b, int n, float sag, float radius, int budget, float limit)
    {
        // 将最靠近上沿的采样点对齐到平台外侧，避免台面托起跨过边缘的整条短段。
        float dx=b.x-a.x;
        int support=-1;
        float at=0, depth=0;
        if(Math.Abs(dx)>2f && n>=3 && Math.Abs(a.y-b.y)>radius)
        {
            bool right=(a.y>b.y)==(dx>0);
            foreach(var c in _colliders)
            {
                float x=right ? c.Max.x+radius+0.1f : c.Min.x-radius-0.1f;
                float t=(x-a.x)/dx;
                if(t<=0.35f/n || t>=1f-0.35f/n) continue;
                float y=c.Max.y+radius;
                float penetration=y-Bow(a,b,t,sag).y;
                if(y>a.y+(b.y-a.y)*t+radius || penetration<=depth) continue;
                depth=penetration; at=t;
                support=Math.Max(1,Math.Min(n-1,(int)(n*t+0.5f)));
            }
        }
        for(int j=0;j<=n;j++)
        {
            float t=support<0 ? j/(float)n : j<=support ? at*j/support :
                at+(1f-at)*(j-support)/(n-support);
            _chord[j]=j==n ? b : a+(b-a)*t;
            _trial[j]=j==n ? b : Bow(a,b,t,sag);
        }
        bool clipped=false;
        for(int j=1;j<=n;j++)
        {
            var p=_chord[j-1]; var q=_chord[j];
            var u=_trial[j-1]; var v=_trial[j];
            float lo=0,hi=1;
            for(int k=0;k<8;k++)
            {
                float scale=k==0 ? 1f : (lo+hi)*0.5f;
                var start=p+(u-p)*scale;
                var end=q+(v-q)*scale;
                bool clear=true;
                foreach(var c in _colliders)
                {
                    if(Math.Max(p.x,q.x)+radius<c.Min.x || Math.Min(p.x,q.x)-radius>c.Max.x ||
                       Math.Min(start.y,end.y)-radius>c.Max.y || Math.Max(p.y,q.y)+radius<c.Min.y) continue;
                    if(ColliderTests>=budget) return false;
                    ColliderTests++;
                    if(!(RopeCollisionGeometry.HullDistance(p,q,start,end,c)>=radius)) {clear=false; break;}
                }
                if(clear) {lo=scale;if(k==0) break;} else hi=scale;
            }
            if(lo==1f) continue;
            clipped=true;
            _trial[j-1]=p+(u-p)*lo;
            _trial[j]=q+(v-q)*lo;
        }
        if(!clipped) return true;
        // 对接触点两侧的自由段恢复一致曲率，修正只向上移动，不扩大已检查区域。
        float free=support<0 ? 1f : Math.Max(at,1f-at);
        float curvature=4f*sag/(free*free);
        for(int pass=0;pass<8;pass++)
        {
            bool moved=false;
            for(int k=1;k<n;k++)
            {
                int j=pass%2==0 ? k : n-k;
                float left=support<0 ? 1f/n : j<=support ? at/support : (1f-at)/(n-support);
                float right=support<0 ? 1f/n : j<support ? at/support : (1f-at)/(n-support);
                float y=(_trial[j-1].y*right+_trial[j+1].y*left)/(left+right)-curvature*left*right;
                if(y>_trial[j].y+0.01f) { _trial[j].y=Math.Min(y,_chord[j].y); moved=true; }
            }
            if(!moved) break;
        }
        float low=0,high=1;
        for(int k=0;k<9;k++)
        {
            float scale=k==0 ? 1f : (low+high)*0.5f;
            var prev=a; float length=0;
            for(int j=1;j<=n;j++)
            {
                var next=_chord[j]+(_trial[j]-_chord[j])*scale;
                length+=Vector2.Distance(prev,next); prev=next;
            }
            if(length<=limit) {low=scale;if(k==0) return true;} else high=scale;
        }
        for(int j=1;j<n;j++) _trial[j]=_chord[j]+(_trial[j]-_chord[j])*low;
        return true;
    }

    private void Note(string reason)
    {
        // 固定字符串供诊断/既有周期性能日志读取，活动tick不拼接或刷屏。
        if (Reason.Length == 0 || Reason == "Layout" || Reason == "CertificateChanged" || reason == "WorldChanged"
            || reason == "QueryBudget" || reason == "ColliderBudget") Reason = reason;
    }

    private static void Include(Vector2 p, ref Vector2 min, ref Vector2 max)
    { min = Vector2.Min(min, p); max = Vector2.Max(max, p); }

    private void SaveHistory(IReadOnlyList<Vector2> route)
    {
        int offset = 0, start = 0;
        (_savedNodes, _nodes) = (_nodes, _savedNodes);
        for (int i = 0; i < _routeCount - 1; i++)
        {
            _savedSag[i] = _sag[i];
            _starts[i] = start; _savedSizes[i] = _sizes[i];
            start += Math.Max(0, _sizes[i] - 1);
            _savedSegments[i] = _segments[i]; _savedQuiet[i] = _quiet[i]; _savedLimits[i] = _limits[i];
            _savedDisplaySegments[i] = _displaySegments[i]; _savedOffsets[i] = offset;
            offset += _displaySegments[i];
        }
        for (int i = 0; i < 127; i++) _historySpan[i] = -1;
        if (!_ready || route.Count < 2 || route.Count > 128) return;
        // 以两端锚定的有序前缀/后缀保守匹配。重复角只继承已锚定出现顺序，
        // 中间歧义部分不猜测身份，也不跨越新增/删除角混接动力历史。
        int prefix = 0, oldSpans = _routeCount - 1, spans = route.Count - 1;
        while (prefix < spans && prefix < oldSpans
            && SameNode(route, prefix, prefix) && SameNode(route, prefix + 1, prefix + 1))
        { _historySpan[prefix] = prefix; prefix++; }
        int current = spans - 1, old = oldSpans - 1;
        while (current >= prefix && old >= prefix
            && SameNode(route, current + 1, old + 1) && SameNode(route, current, old))
        { _historySpan[current--] = old--; }
        // 两处局部变更之间也可能有未变span。只继承新旧全路线中各唯一一次、
        // 且保持单调顺序的内部边；重复角歧义区域宁可重建，不猜第几次出现。
        int cursor = prefix;
        for (int i = prefix; i <= current; i++)
        {
            if (i == 0 || i + 1 == spans) continue;
            int occurrences = 0;
            for (int k = 1; k < spans - 1; k++)
                if (Equal(route[i], route[k]) && Equal(route[i + 1], route[k + 1])) occurrences++;
            if (occurrences != 1) continue;
            int match = -1, oldOccurrences = 0;
            for (int k = 1; k < oldSpans - 1; k++)
                if (Equal(route[i], _route[k]) && Equal(route[i + 1], _route[k + 1]))
                { oldOccurrences++; match = k; }
            if (oldOccurrences == 1 && match >= cursor && match <= old)
            { _historySpan[i] = match; cursor = match + 1; }
        }
    }

    private bool SameNode(IReadOnlyList<Vector2> route, int current, int old)
    {
        if (current == 0 || old == 0) return current == 0 && old == 0;
        if (current == route.Count - 1 || old == _routeCount - 1)
            return current == route.Count - 1 && old == _routeCount - 1;
        return Equal(route[current], _route[old]);
    }

    private void RestoreHistory(IReadOnlyList<Vector2> route)
    {
        int write = 0;
        for (int i = 0; i < route.Count - 1 && i < 127; i++)
        {
            int h = _historySpan[i];
            _sizes[i] = h >= 0 ? _savedSizes[h] : 1;
            for (int j = 1; j < _sizes[i]; j++) _nodes[write++] = History(h, j, _sizes[i]);
            _segments[i] = h >= 0 ? _savedSegments[h] : 1;
            _limits[i] = h >= 0 ? _savedLimits[h] : 0f;
            _quiet[i] = 0;
        }
    }

    private void AuthorityFallback(IReadOnlyList<Vector2> route)
    {
        // 调用方权威路线仍由门面决定能否画；本层没有当前世界证书时隐藏。
        Count = 0; Length = 0f; _currentCertified = _interpolate = false;
        for (int i = 0; i < route.Count - 1 && i < 127; i++) _displaySegments[i] = 0;
    }

    private void CommitEndpoints(IReadOnlyList<Vector2> route)
    {
        if (route.Count < 2 || route.Count > 128) return;
        for (int i = 0; i < route.Count; i++)
        {
            int old = i == 0 ? (_historySpan[0] == 0 ? 0 : -1)
                : _historySpan[i - 1] >= 0 ? _historySpan[i - 1] + 1
                : i < route.Count - 1 ? _historySpan[i] : -1;
            _nextDisplacement[i] = old >= 0 ? route[i] - _route[old] : Vector2.zero;
        }
        for (int i = 0; i < route.Count; i++)
        { _endpointDisplacement[i] = _nextDisplacement[i]; _route[i] = route[i]; }
        _routeCount = route.Count; _ready = true;
    }

    internal static bool ReserveRoomQuery(IRopeCollisionWorld world, Vector2 min, Vector2 max,
        bool terrain, ref int remainingCells)
    {
        if (!terrain || world is not RoomRopeCollisionWorld roomWorld) return true;
        var room = roomWorld.Room;
        if (max.x < -20f || (double)min.x >= ((double)room.TileWidth + 1d) * 20d) return true;
        double y0 = Math.Max(-1d, Math.Floor((double)min.y / 20d));
        double y1 = Math.Min(room.TileHeight, Math.Floor((double)max.y / 20d));
        if (y1 < y0) return true;
        // Floor识别最多多查一次上格；即使当前不支持平台也要计入适配层缓存准备成本。
        double cost = (y1 - y0 + 1d) * ((double)room.TileWidth + 2d) * 2d;
        if (cost > remainingCells) return false;
        remainingCells -= (int)cost;
        return true;
    }

    private Particle History(int h, int j, int n)
    {
        if (h < 0 || _savedSizes[h] <= 1) return default;
        int m = _savedSizes[h];
        float x = (float)(j * m) / n;
        int k = (int)x;
        var left = k == 0 ? default : _savedNodes[_starts[h] + k - 1];
        var right = k + 1 >= m ? default : _savedNodes[_starts[h] + k];
        left.Offset += (right.Offset - left.Offset) * (x - k);
        left.Velocity += (right.Velocity - left.Velocity) * (x - k);
        return left;
    }

    private float _depth;
    private static double Asinh(double x) => Math.Sign(x) * Math.Log(Math.Abs(x) + Math.Sqrt(1d + x * x));

    // L² - dy² = (2 a sinh(dx / 2a))²。用弧长反解 x，而非等分 x，陡峭段也有足够采样。
    private void Equilibrium(Vector2 from, Vector2 to, int n, float length, float maxSag)
    {
        double dx = Math.Abs((double)to.x - from.x), dy = (double)to.y - from.y;
        double horizontal = Math.Sqrt(Math.Max(0d, (double)length * length - dy * dy));
        double lo = 0, hi = 32;
        for (int i = 0; i < 32; i++)
        {
            double u = (lo + hi) * 0.5;
            if (dx * Math.Sinh(u) < horizontal * u) lo = u; else hi = u;
        }
        double scale = dx / (2 * hi);
        double s0 = (dy / Math.Tanh(hi) - length) * 0.5;
        double y0 = Math.Sqrt(scale * scale + s0 * s0);
        _depth = 0f;
        _chord[0] = from; _chord[n] = to;
        for (int j = 1; j < n; j++)
        {
            double t = (double)j / n, arc = s0 + length * t;
            double x = dx < 0.001 ? dx * t : scale * (Asinh(arc / scale) - Asinh(s0 / scale));
            double y = Math.Sqrt(scale * scale + arc * arc) - y0;
            _chord[j] = from + (to - from) * (float)t;
            _target[j] = new Vector2((float)((x - dx * t) * Math.Sign(to.x - from.x)), (float)(y - dy * t));
            _depth = Math.Max(_depth, _target[j].magnitude);
        }
        if (_depth > maxSag)
        {
            for (int j = 1; j < n; j++) _target[j] *= maxSag / _depth;
            _depth = maxSag;
        }
    }

    private float Arc(int n, float factor)
    {
        float length = 0f;
        var previous = _chord[0];
        for (int j = 1; j <= n; j++)
        {
            var p = _chord[j] + (_trial[j] - _chord[j]) * factor;
            length += Vector2.Distance(previous, p);
            previous = p;
        }
        return length;
    }

    private void LimitLength(int n, float length)
    {
        if (Arc(n, 1f) <= length) return;
        float lo = 0f, hi = 1f;
        for (int k = 0; k < 16; k++)
        {
            float mid = (lo + hi) * 0.5f;
            if (Arc(n, mid) <= length) lo = mid; else hi = mid;
        }
        for (int j = 1; j < n; j++) _trial[j] = _chord[j] + (_trial[j] - _chord[j]) * lo;
    }

    private bool ClearEdge(int j, Vector2 a, Vector2 b, float radius, int budget)
    {
        foreach (var c in _colliders)
        {
            if (ColliderTests >= budget) return false;
            ColliderTests++;
            if (c.OneWay || c.CircleRadius > 0f) return false;
            if (!(RopeCollisionGeometry.HullDistance(_start[j - 1], _start[j], a, b, c) >= radius)) return false;
        }
        return true;
    }

    // 先把已碰地的单个节点限制在接触面上，避免一条边的两个端点轮流拖动彼此。
    private void SupportNodes(int n, float radius, int budget)
    {
        for (int j = 1; j < n; j++)
        {
            var a = _chord[j]; var b = _trial[j];
            foreach (var c in _colliders)
            {
                if (ColliderTests >= budget || c.OneWay || c.CircleRadius > 0f) return;
                if (b.x < c.Min.x - radius || b.x > c.Max.x + radius ||
                    b.y < c.Min.y - radius || b.y > c.Max.y + radius) continue;
                ColliderTests++;
                if (RopeCollisionGeometry.Distance(b, b, c, out _, out _, out _) >= radius) continue;
                float lo = 0f, hi = 1f;
                for (int k = 0; k < 14 && ColliderTests < budget; k++)
                {
                    float t = (lo + hi) * 0.5f;
                    var q = a + (b - a) * t;
                    ColliderTests++;
                    if (RopeCollisionGeometry.Distance(a, q, c, out _, out _, out _) >= radius + 0.003f) lo = t;
                    else hi = t;
                }
                b = _trial[j] = a + (b - a) * lo;
            }
        }
    }

    private bool ProjectContacts(int n, float radius, int budget, float length)
    {
        SupportNodes(n, radius, budget);
        LimitLength(n, length);
        // 只收回发生接触的边，复查相邻共享节点。每轮修正后重新约束总材料。
        for (int pass = 0; pass < 5; pass++)
        {
            bool clean = true;
            for (int j = 1; j <= n; j++)
            {
                var a = _trial[j - 1]; var b = _trial[j];
                if (ClearEdge(j, a, b, radius, budget)) continue;
                if (pass == 4 || ColliderTests >= budget) return false;
                clean = false;
                float lo = 0f, hi = 1f;
                var u = _chord[j - 1]; var v = _chord[j];
                for (int k = 0; k < 10 && ColliderTests < budget; k++)
                {
                    float mid = (lo + hi) * 0.5f;
                    if (ClearEdge(j, u + (a - u) * mid, v + (b - v) * mid, radius, budget)) lo = mid;
                    else hi = mid;
                }
                _trial[j - 1] = u + (a - u) * lo;
                _trial[j] = v + (b - v) * lo;
            }
            if (clean) return true;
            LimitLength(n, length);
        }
        return false;
    }

    private static bool Equal(Vector2 a, Vector2 b) => a.x == b.x && a.y == b.y;
}
