using System;
using System.Collections.Generic;
using UnityEngine;

namespace Tuanzi.RopeSpear;

/// <summary>
/// 游戏接口适配：完整几何绳路同步给本体Rope，保留第三方读取接口。
/// 本体Rope只作为数据容器，不运行其最短路径/拐点增删逻辑。
/// </summary>
public sealed class TerrainRope
{
    private readonly Room _room;
    public readonly Rope Rope;
    public readonly SoftRopeVisual Visual;
    public Room Room => _room;
    public float Length => Visual.Length;
    public int CornerCount
    {
        get { int count = 0; for (int i = 1; i < Visual.Count - 1; i++) if (Visual.IsCorner(i)) count++; return count; }
    }
    public Vector2 A => Rope.A;
    public Vector2 B => Rope.B;

    public TerrainRope(Room room, Vector2 a, Vector2 b, RopeTetherConfig cfg, float thickness = 1f)
    {
        _room = room;
        Rope = new Rope(room, a, b, thickness);
        Visual = new SoftRopeVisual(cfg.VisualSegments);
        Visual.SnapTo(a, b);
        SyncRope();
    }

    public void SetCollisionOwners(PhysicalObject? tip, PhysicalObject? owner) => Visual.SetCollisionOwners(tip, owner, null);
    public void SetCollisionOwners(PhysicalObject? tip, PhysicalObject? owner, PhysicalObject? attached) => Visual.SetCollisionOwners(tip, owner, attached);

    public void Update(Vector2 a, Vector2 b, RopeTetherConfig cfg, float ropeLength)
    {
        Visual.Step(_room, a, b, ropeLength, cfg);
        if (Visual.IsValid) SyncRope();
    }

    /// <summary>受力前仅认证当前权威路线，不积分外观，也不清除其真实上一帧历史。</summary>
    internal void CertifyRoute(Vector2 a, Vector2 b, RopeTetherConfig cfg)
    {
        Visual.CertifyRoute(_room, a, b, cfg);
        if (Visual.IsValid) SyncRope();
    }

    /// <summary>权威形状回放或沿已冻结的完整绳路收回；不另做一轮本地模拟。</summary>
    public void SetPositions(Vector2 a, Vector2 b, Vector2[] positions)
    {
        CheckEndpoints(a, b, positions);
        Visual.SetPositions(positions);
        SyncRope();
    }

    internal bool SetFrozenPositions(Vector2[] positions, RopeTetherConfig cfg)
    {
        if (!Visual.SetFrozenPositions(_room, positions, cfg)) return false;
        SyncRope();
        return true;
    }

    private static void CheckEndpoints(Vector2 a, Vector2 b, Vector2[] positions)
    {
        if (positions == null || positions.Length < 2 || positions.Length > 128
            || positions[0].x != a.x || positions[0].y != a.y
            || positions[positions.Length - 1].x != b.x || positions[positions.Length - 1].y != b.y)
            throw new ArgumentException("形状端点必须与真实连接点一致，不能另画接头", nameof(positions));
    }

    private void SyncRope()
    {
        Rope.A = Visual.Point(0);
        Rope.B = Visual.Point(Visual.Count - 1);
        Rope.totalLength = Visual.Length;
        Rope.bends.Clear();
        for (int i = 1; i < Visual.Count - 1; i++)
            Rope.bends.Add(new Rope.Corner(FloatRect.CornerLabel.A, Visual.Point(i)));
    }

    public void Reset(Vector2 pos) { Rope.Reset(pos); Visual.SnapTo(pos, pos); SyncRope(); }
    public List<Vector2> Polyline() => new(Visual.Polyline);
    public Vector2 PointAt(float t) => Visual.PointAt(t);
    public float[] CumulativeLengths() => Visual.CumulativeLengths();
    public Vector2 DirectionToTip() => Visual.DirectionToTip();
}
