using System;
using System.Collections.Generic;
using Tuanzi.RopeSpear;
using UnityEngine;

// 只通过生产接口更新路线；地形、外轮廓、净空和历史的期望值由本文件独立提供。
// Room 桩仅提供明确指定的格子，不把这些离线用例当成真实游戏生命周期验证。
internal static class RopeFixedVertexTests
{
    private const double Guard = 0.02;
    private const double TwoPi = Math.PI * 2;
    // 仅处理单精度坐标的数值误差；不借用生产碰撞内部容差，不降低 Radius + Guard。
    private const double DistanceTolerance = 0.000002;

    internal static IEnumerable<(string Name, Action Run)> Cases
    {
        get
        {
            yield return ("fixed-vertex-raw-source-and-fixed-miter", RawSourceAndFixedMiter);
            yield return ("fixed-vertex-slope-miter-micro-motion", SlopeMiterMicroMotion);
            yield return ("fixed-vertex-no-free-endpoint-history", NoFreeEndpointHistory);
            yield return ("fixed-vertex-long-flat-tile-seams", LongFlatTileSeams);
            yield return ("fixed-vertex-multirow-rectangle-union", MultirowRectangleUnion);
            yield return ("fixed-vertex-triangles-form-rectangle", TrianglesFormRectangle);
            yield return ("fixed-vertex-collinear-slope-join", CollinearSlopeJoin);
            yield return ("fixed-vertex-concave-union-not-convex", ConcaveUnionNotConvex);
            yield return ("fixed-vertex-diagonal-point-contact", DiagonalPointContact);
            yield return ("fixed-vertex-large-motion-multiple-corners", LargeMotionMultipleCorners);
            yield return ("fixed-vertex-three-turns-reverse", () => TurnsReverse(1));
            yield return ("fixed-vertex-three-turns-reverse-clockwise", () => TurnsReverse(-1));
            yield return ("fixed-vertex-snapshot-all-certified-corners", SnapshotAllCertifiedCorners);
            yield return ("fixed-vertex-frozen-free-points-not-corners", FrozenFreePointsNotCorners);
            yield return ("fixed-vertex-failure-transaction-and-recovery", FailureTransactionAndRecovery);
            yield return ("fixed-vertex-facade-wall-vertex-micro-motion", FacadeWallVertexMicroMotion);
            yield return ("fixed-vertex-facade-replay-failure-no-authentication", FacadeReplayFailureNoAuthentication);
            yield return ("fixed-vertex-near-corner-offset-outside-history-triangle", NearCornerOutsideHistoryTriangle);
            yield return ("fixed-vertex-frozen-duplicate-corners-cannot-sleep", FrozenDuplicateCornersCannotSleep);
            yield return ("fixed-vertex-replay-width-independent-of-local-history", ReplayWidthIndependentOfLocalHistory);
            yield return ("fixed-vertex-public-polyline-cannot-mutate-certificate", PublicPolylineCannotMutateCertificate);
        }
    }

    // 密集分块用例测试几何正确性而非性能；预算固定，不因某一步失败而动态放宽。
    private static RopeRouteSettings Settings(float radius = 1f) => new()
    {
        Radius = radius, MaxNodes = 128, MaxOperations = 8192, MaxColliderTests = 16384
    };

    private static RopeTetherConfig Config() => new()
    {
        Thickness = 0.75f, WrapPadding = 0.25f, MaxWrapPoints = 126,
        RouteMaxNodes = 128, RouteMaxOperations = 8192, RouteMaxColliderTests = 16384,
        TerrainCollision = true, CollisionSlopes = true, EnableProfiling = false
    };

    private static Vector2 V(float x, float y) => new(x, y);
    private static Vector2[] Rectangle(float left, float bottom, float right, float top) =>
        new[] { V(left, bottom), V(right, bottom), V(right, top), V(left, top) };
    private static Vector2[] Square() => Rectangle(-10, -10, 10, 10);
    private static Vector2[] UpperSeed() => new[] { V(-30, -20), V(-11.2f, 11.2f), V(11.2f, 11.2f), V(30, -20) };
    private static Vector2[] SlopeSeed() => new[] { V(-40, -10), V(-25, 30), V(25, 30), V(40, -10) };
    private static Vector2[] Triangle() => new[] { V(-20, -20), V(20, -20), V(20, 20) };

    private static void RawSourceAndFixedMiter()
    {
        var polygon = Square(); var world = new IndependentWorld(polygon); var corners = ConvexCorners(polygon);
        var core = Seeded(world, UpperSeed(), corners, "原始墙角来源");
        ExpectSources(core, V(-10, 10), V(10, 10));
        Check(!core.TryGetCornerSource(-1, out _) && !core.TryGetCornerSource(0, out _)
            && !core.TryGetCornerSource(core.Count - 1, out _) && !core.TryGetCornerSource(core.Count, out _),
            "端点或越界索引冒充墙角");
        var fixedNodes = Copy(core.Path); var fixedSources = Sources(core);
        var a = core.Path[0]; var b = core.Path[^1];
        for (int i = 1; i <= 160; i++)
        {
            var nextA = a + V((float)Math.Sin(i * 0.13) * 0.08f, (float)Math.Cos(i * 0.17) * 0.06f);
            var nextB = b + V((float)Math.Sin(i * 0.11) * 0.07f, (float)Math.Cos(i * 0.19) * 0.05f);
            Advance(core, world, nextA, nextB, corners, new[] { V(0, 0) }, "矩形端点微动 " + i);
            FixedInteriors(core, fixedNodes, fixedSources, "矩形端点微动 " + i);
        }
        // 换合法输入形状和入射角，仍须得到逐位相同的固定墙角；不是只测试缓存复用。
        var other = Seeded(world, new[] { a, V(-15, 18), V(15, 18), b }, corners, "独立种子认证");
        FixedInteriors(other, fixedNodes, fixedSources, "固定角不能依赖输入自由点");
        var snapshot = core.CapturePositions();
        Check(snapshot.Length == 8, "短认证路线快照未满足八点协议");
        AssertSnapshot(core, snapshot, "短认证路线快照");
    }

    private static void SlopeMiterMicroMotion()
    {
        var polygon = Triangle(); var world = new IndependentWorld(polygon); var corners = ConvexCorners(polygon);
        var core = Seeded(world, SlopeSeed(), corners, "斜边固定miter");
        ExpectSources(core, V(20, 20));
        var fixedNodes = Copy(core.Path); var fixedSources = Sources(core);
        // 45度斜边与竖边的miter并不是raw+(Radius,Radius)，也不是运动接触点。
        Check(core.Path[1].y > 22.4f && core.Path[1].x > 21f, "斜角被轴对齐外扩或碰撞点替代");
        var a = core.Path[0]; var b = core.Path[^1];
        for (int i = 1; i <= 100; i++)
        {
            Advance(core, world, a + V((float)Math.Sin(i) * 0.05f, 0.03f),
                b + V((float)Math.Cos(i) * 0.07f, -0.02f), corners, new[] { V(5, -10) }, "斜角微动 " + i);
            FixedInteriors(core, fixedNodes, fixedSources, "斜角微动 " + i);
        }
    }

    private static void NoFreeEndpointHistory()
    {
        var polygon = Square(); var world = new IndependentWorld(polygon); var corners = ConvexCorners(polygon);
        var a = V(-45, -35); var b = V(45, -35); var core = new RopeRouteCore(); core.Reset(a, b);
        Success(core, world, a, b, corners, "自由历史初始");
        for (int i = 1; i <= 400; i++)
        {
            var nextA = a + V((float)Math.Sin(i * 0.09) * 3, (float)Math.Cos(i * 0.07));
            var nextB = b + V((float)Math.Cos(i * 0.11) * 2, (float)Math.Sin(i * 0.05));
            Advance(core, world, nextA, nextB, corners, new[] { V(0, 0) }, "自由端点历史 " + i);
            Check(core.Count == 2, "没有绕墙的端点历史残留为中间节点");
        }
    }

    private static void LongFlatTileSeams() => RectangleTiles(1, "长平墙内部格缝");
    private static void MultirowRectangleUnion() => RectangleTiles(3, "多行矩形并集");

    private static void RectangleTiles(int rows, string label)
    {
        var polygons = new List<Vector2[]>();
        for (int y = 0; y < rows; y++)
            for (int x = 0; x < 10; x++) polygons.Add(Rectangle(-100 + x * 20, -20 * rows + y * 20, -80 + x * 20, -20 * rows + (y + 1) * 20));
        var world = new IndependentWorld(polygons.ToArray());
        var outline = Rectangle(-100, -20 * rows, 100, 0); var corners = ConvexCorners(outline);
        // 格缝上方的自由种子只是合法输入，提交后只能剩整个并集的两端真实凸角。
        var seed = new List<Vector2> { V(-130, -20 * rows - 10), V(-103, 3) };
        for (int x = -80; x <= 80; x += 20) seed.Add(V(x, 3 + (x % 40 == 0 ? 1 : 0)));
        seed.Add(V(103, 3)); seed.Add(V(130, -20 * rows - 10));
        var core = Seeded(world, seed.ToArray(), corners, label);
        ExpectSources(core, V(-100, 0), V(100, 0));
        var fixedNodes = Copy(core.Path); var fixedSources = Sources(core);
        var a = core.Path[0]; var b = core.Path[^1];
        for (int i = 1; i <= 40; i++)
        {
            Advance(core, world, a + V((float)Math.Sin(i) * 0.04f, 0), b + V((float)Math.Cos(i) * 0.04f, 0),
                corners, new[] { V(0, -10 * rows) }, label + " 微动 " + i);
            FixedInteriors(core, fixedNodes, fixedSources, label);
        }
        var free = new RopeRouteCore(); var left = V(-90, 2); var right = V(90, 2); free.Reset(left, right);
        Success(free, world, left, right, corners, label + " 平边直连");
        for (int i = 0; i < 100; i++)
        {
            var shift = V((float)Math.Sin(i * 0.12) * 5, 0);
            Advance(free, world, left + shift, right + shift, corners, new[] { V(0, -10 * rows) }, label + " 切向移动");
            Check(free.Count == 2, label + " 的平边或内部格缝被当成挂点");
        }
    }

    private static void TrianglesFormRectangle()
    {
        foreach (bool otherDiagonal in new[] { false, true })
        foreach (bool reverseOrder in new[] { false, true })
        {
            Vector2[] first = otherDiagonal ? new[] { V(-10, -10), V(10, -10), V(-10, 10) }
                : new[] { V(-10, -10), V(10, -10), V(10, 10) };
            Vector2[] second = otherDiagonal ? new[] { V(10, -10), V(10, 10), V(-10, 10) }
                : new[] { V(-10, -10), V(10, 10), V(-10, 10) };
            var world = reverseOrder ? new IndependentWorld(second, first) : new IndependentWorld(first, second);
            var corners = ConvexCorners(Square());
            var core = Seeded(world, UpperSeed(), corners, "两三角拼矩形");
            // 对角线端点本身虽是真实矩形角，但固定偏移必须来自并集边，不得来自三角斜边。
            ExpectSources(core, V(-10, 10), V(10, 10));
            var before = Copy(core.Path); var sources = Sources(core);
            Advance(core, world, V(-30.05f, -20), V(30.05f, -20), corners, new[] { V(0, 0) }, "三角并集微动");
            FixedInteriors(core, before, sources, "三角并集固定角");
        }
    }

    private static void CollinearSlopeJoin()
    {
        var world = new IndependentWorld(new[] { V(-20, -20), V(0, -20), V(0, 0) },
            new[] { V(0, -20), V(20, -20), V(20, 20), V(0, 0) });
        var corners = ConvexCorners(Triangle());
        var core = Seeded(world, SlopeSeed(), corners, "共线坡拼接上绕");
        ExpectSources(core, V(20, 20));
        for (int i = 1; i < core.Count - 1; i++)
        {
            Check(core.TryGetCornerSource(i, out var raw) && !BitsSame(raw, V(0, 0)) && !BitsSame(raw, V(0, -20)),
                "共线坡面接缝或内部底缝被认证为凸角");
        }
        var free = new RopeRouteCore(); var a = V(-10, -6); var b = V(10, 14); free.Reset(a, b);
        Success(free, world, a, b, corners, "跨共线坡接缝直连");
        for (int i = 0; i < 100; i++)
        {
            var shift = V((float)Math.Sin(i * 0.1) * 2, (float)Math.Sin(i * 0.1) * 2);
            Advance(free, world, a + shift, b + shift, corners, new[] { V(5, -10) }, "共线坡切向运动");
            Check(free.Count == 2, "共线斜坡直连挂住了人工拼缝");
        }
    }

    private static void ConcaveUnionNotConvex()
    {
        var world = new IndependentWorld(Rectangle(-20, -20, 20, 0), Rectangle(-20, 0, 0, 20));
        // 独立写出L形并集的CCW外轮廓；(0,0)是凹角而不是可挂凸角。
        var outline = new[] { V(-20, -20), V(20, -20), V(20, 0), V(0, 0), V(0, 20), V(-20, 20) };
        var corners = ConvexCorners(outline);
        var seed = new[] { V(30, -30), V(25, 25), V(-25, 25), V(-30, -30) };
        var core = Seeded(world, seed, corners, "L形凹角排除");
        ExpectSources(core, V(20, 0), V(0, 20), V(-20, 20));
        Advance(core, world, V(30.1f, -30), V(-30.1f, -30), corners,
            new[] { V(10, -10), V(-10, 10) }, "L形凹角微动");
        var free = new RopeRouteCore(); var a = V(4, 5); var b = V(15, 5); free.Reset(a, b);
        Success(free, world, a, b, corners, "凹口空域直连");
        Check(free.Count == 2, "凹口空域出现伪凸角");
    }

    private static void DiagonalPointContact()
    {
        var first = Rectangle(-20, -20, 0, 0); var second = Rectangle(0, 0, 20, 20);
        var world = new IndependentWorld(first, second); var corners = new List<CornerSpec>();
        foreach (var corner in ConvexCorners(first)) if (!BitsSame(corner.Raw, V(0, 0))) corners.Add(corner);
        foreach (var corner in ConvexCorners(second)) if (!BitsSame(corner.Raw, V(0, 0))) corners.Add(corner);
        var seed = new[] { V(-40, -30), V(-25, 25), V(25, 25), V(40, -30) };
        var core = Seeded(world, seed, corners.ToArray(), "两实体对角点接触");
        Check(core.Count >= 4, "点接触组合的上绕路线被非法直连");
        for (int i = 1; i <= 40; i++)
        {
            Advance(core, world, seed[0] + V((float)Math.Sin(i) * 0.05f, 0),
                seed[^1] + V((float)Math.Cos(i) * 0.05f, 0), corners.ToArray(),
                new[] { V(-10, -10), V(10, 10) }, "点接触组合微动");
        }
        // 所有提交节点已由allow-list验收；共享raw(0,0)的两个不连通占据扇区不能合成一个凸角。
    }

    private static void LargeMotionMultipleCorners()
    {
        var polygon = Square(); var world = new IndependentWorld(polygon); var corners = ConvexCorners(polygon);
        var a = V(-30, 0); var oldB = V(-30, 100); var core = new RopeRouteCore(); core.Reset(a, oldB);
        Success(core, world, a, oldB, corners, "大运动初始左侧直线");
        Check(core.Count == 2, "大运动初始不应预置绕角");
        // 单条端点弦段从左上高处到右侧，独立净空合法，最终直连穿墙，须一次形成两个上角。
        Advance(core, world, a, V(30, 0), corners, new[] { V(0, 0) }, "一次合法大运动形成多角");
        ExpectSources(core, V(-10, 10), V(10, 10));
        Advance(core, world, a, V(35, -30), corners, new[] { V(0, 0) }, "大运动后旧端点不残留");
    }

    private static void NearCornerOutsideHistoryTriangle()
    {
        var polygon = Rectangle(-20, -20, 0, 0); var world = new IndependentWorld(polygon);
        var corners = ConvexCorners(polygon);
        var a = V(1.2f, 0); var oldB = V(0.9f, 0.9f); var b = V(0, 1.2f);
        var core = new RopeRouteCore(); core.Reset(a, oldB);
        Success(core, world, a, oldB, corners, "近墙角合法种子");
        // 两条历史边与端点运动均满足圆形净空，但直连会穿过角的净空区。
        // 唯一raw(0,0)和固定miter(1.02,1.02)都在历史三角形外，不能因此漏掉真实墙角。
        Advance(core, world, a, b, corners, new[] { V(-10, -10) }, "固定miter在历史三角形外");
        ExpectSources(core, V(0, 0));
    }

    private static void FrozenDuplicateCornersCannotSleep()
    {
        var world = new IndependentWorld(Square()); var corners = ConvexCorners(Square());
        var core = Seeded(world, UpperSeed(), corners, "重复角冻结初始");
        var canonical = Copy(core.Path); var sources = Sources(core);
        var frozen = new[] { canonical[0], canonical[1], canonical[1], canonical[2], canonical[3] };
        Check(core.CertifyShape(world, frozen, Settings()), "重复角冻结验收失败");
        SamePath(core.Path, frozen, "冻结必须保留重复角而不能提前收紧");
        Success(core, world, frozen[0], frozen[^1], corners, "重复角冻结后普通求解");
        FixedInteriors(core, canonical, sources, "重复真实角不能绕过普通求解规范化");
    }

    private static void ReplayWidthIndependentOfLocalHistory()
    {
        var room = new Room(12, 12); var cfg = new RopeTetherConfig { Thickness = 1.6f, WrapPadding = 0.2f };
        var path = new[] { V(30, 30), V(80, 30) };
        var fresh = new SoftRopeVisual(32); var used = new SoftRopeVisual(32);
        used.SnapTo(path[0], path[^1]); used.Step(room, path[0], path[^1], 100, cfg);
        Check(used.IsValid && used.RenderHalfWidth(cfg) <= used.CollisionRadius, "本地线宽超过认证净空");
        fresh.SetPositions(path); used.SetPositions(path);
        Check(fresh.IsReplay && used.IsReplay && !fresh.IsValid && !used.IsValid, "纯回放误用本地证书");
        Check(Bits(fresh.RenderHalfWidth(cfg)) == Bits(cfg.Thickness)
            && Bits(used.RenderHalfWidth(cfg)) == Bits(cfg.Thickness), "回放线宽受实例旧认证半径或默认半径影响");
    }

    private static void PublicPolylineCannotMutateCertificate()
    {
        var room = new Room(12, 12); room.SetTile(3, 3, Room.Tile.TerrainType.Solid);
        var cfg = Config(); var visual = new SoftRopeVisual(32); var a = V(40, 100); var b = V(100, 100);
        visual.SnapTo(a, b); visual.Step(room, a, b, 100, cfg);
        Check(visual.IsValid, "只读Polyline测试未取得合法证书");
        var before = visual.CapturePositions(); var exported = visual.Polyline;
        // IReadOnlyList声明不够：第三方不应能转成IList并改成横穿墙的(40,70)->(100,70)。
        if (exported is IList<Vector2> writable)
        {
            bool rejected = false;
            try { writable[0] = V(40, 70); } catch (NotSupportedException) { rejected = true; }
            Check(rejected, "公开Polyline可转型写入并破坏已认证形状");
            Check(writable.IsReadOnly, "Polyline包装没有禁止写入");
        }
        SamePath(visual.Polyline, before, "第三方转型写入改变权威绳路");
        visual.Step(room, a, b, 100, cfg);
        Check(visual.IsValid && visual.IsSleeping, "保护只读输出后合法idle证书丢失");
        SamePath(visual.Polyline, before, "idle错误复用了被修改的路径");
    }

    private static List<Vector2> CircleTrajectory(int direction, int turns)
    {
        const int perTurn = 96; var result = new List<Vector2> { V(30, -30) };
        for (int i = 1; i <= perTurn * turns; i++)
        {
            double theta = -Math.PI / 4 + direction * TwoPi * i / perTurn;
            result.Add(i % perTurn == 0 ? result[0] : V((float)(Math.Sqrt(1800) * Math.Cos(theta)),
                (float)(Math.Sqrt(1800) * Math.Sin(theta))));
        }
        return result;
    }

    private static RopeRouteCore Wind(IndependentWorld world, CornerSpec[] corners, List<Vector2> trajectory, string label)
    {
        var a = V(-30, -30); var core = new RopeRouteCore(); core.Reset(a, trajectory[0]);
        Success(core, world, a, trajectory[0], corners, label + " 初始");
        for (int i = 1; i < trajectory.Count; i++)
            Advance(core, world, a, trajectory[i], corners, new[] { V(0, 0) }, label + " 前进 " + i);
        return core;
    }

    private static void TurnsReverse(int direction)
    {
        var world = new IndependentWorld(Square()); var corners = ConvexCorners(Square());
        var trajectory = CircleTrajectory(direction, 3);
        double initial = Angle(new[] { V(-30, -30), trajectory[0] }, V(0, 0));
        var core = Wind(world, corners, trajectory, "连续三圈");
        Check(Math.Abs(Angle(core.Path, V(0, 0)) - initial - direction * 3 * TwoPi) < 0.00001,
            "重复三圈历史被删除或方向颠倒");
        Check(core.Count >= 12, "多圈路线被全局去重或角点合并");
        var occurrences = new int[corners.Length];
        for (int i = 1; i < core.Count - 1; i++)
        {
            Check(core.TryGetCornerSource(i, out var raw), "三圈路线存在没有真实身份的历史端点");
            for (int j = 0; j < corners.Length; j++) if (BitsSame(raw, corners[j].Raw)) occurrences[j]++;
        }
        int repeated = 0; foreach (int count in occurrences) if (count >= 2) repeated++;
        Check(repeated == 4, "三圈必须重复保留四个真实角身份，不能仅保留唯一角集合");
        for (int i = trajectory.Count - 2; i >= 0; i--)
            Advance(core, world, core.Path[0], trajectory[i], corners, new[] { V(0, 0) }, "三圈反向解绕 " + i);
        Check(core.Count == 2 && Math.Abs(Angle(core.Path, V(0, 0)) - initial) < 0.00001,
            "原轨迹反向后未完全解绕，或残留自由历史节点");
    }

    private static void SnapshotAllCertifiedCorners()
    {
        var world = new IndependentWorld(Square()); var corners = ConvexCorners(Square());
        var core = Wind(world, corners, CircleTrajectory(1, 4), "认证四圈快照");
        Check(core.Count > 8, "快照必须来自实际认证的多圈路线，不得用任意输入自由点冒充角");
        var before = Copy(core.Path); var sources = Sources(core); var snapshot = core.CapturePositions();
        AssertSnapshot(core, snapshot, "四圈全部角快照");
        Check(snapshot.Length == core.Count, "超过八点的快照进行了重新采样或截断");
        var replay = new RopeRouteCore(); replay.SetPath(snapshot);
        Check(!replay.IsValid, "导入认证快照自行复用了地形证书");
        AssertNoCoreSources(replay, "快照导入不能伪造墙角身份");
        Success(replay, world, snapshot[0], snapshot[^1], corners, "快照重新本地认证");
        FixedInteriors(replay, before, sources, "快照重新认证保全重复角和次序");
        snapshot[1] = V(777, 888);
        SamePath(core.Path, before, "外部改写快照改变权威路线");
    }

    private static void FrozenFreePointsNotCorners()
    {
        var world = new IndependentWorld(Square()); var corners = ConvexCorners(Square());
        var core = new RopeRouteCore(); var shape = UpperSeed();
        AssertClear(shape, world.Polygons, 1, "首次冻结输入独立净空");
        Check(core.CertifyShape(world, shape, Settings()) && core.IsValid, "合法冻结输入无法逐边认证");
        SamePath(core.Path, shape, "冻结不应偷偷收紧输入");
        AssertNoCoreSources(core, "首次冻结自由输入被伪造为墙角");
        Success(core, world, shape[0], shape[^1], corners, "冻结后正常求解");
        ExpectSources(core, V(-10, 10), V(10, 10));
        var canonical = Copy(core.Path); var canonicalSources = Sources(core);
        var frozen = new[] { canonical[0], canonical[0] + (canonical[1] - canonical[0]) * 0.5f,
            canonical[1], canonical[2], canonical[3] };
        AssertClear(frozen, world.Polygons, 1, "带自由共线点冻结输入净空");
        Check(core.CertifyShape(world, frozen, Settings()), "带额外自由点的冻结形状被错误拒绝");
        SamePath(core.Path, frozen, "冻结应逐位保留完整候选形状");
        Check(!core.TryGetCornerSource(1, out _), "冻结新增自由点冒充认证墙角");
        for (int i = 2; i <= 3; i++)
        {
            Check(core.TryGetCornerSource(i, out var raw) && BitsSame(raw, canonicalSources[i - 1]),
                "冻结丢失已有真实角身份");
        }
        Success(core, world, frozen[0], frozen[^1], corners, "冻结自由点恢复正常求解");
        FixedInteriors(core, canonical, canonicalSources, "正常求解必须消除冻结自由点");
        var empty = new IndependentWorld(); var free = new RopeRouteCore();
        var freeShape = new[] { V(-5, 5), V(-2, 8), V(-2, 8), V(2, 7), V(5, 5) };
        Check(free.CertifyShape(empty, freeShape, Settings()), "空地合法冻结折线被拒绝");
        SamePath(free.Path, freeShape, "空地冻结擅自删点"); AssertNoCoreSources(free, "空地冻结不能认证虚构角");
        Success(free, empty, freeShape[0], freeShape[^1], Array.Empty<CornerSpec>(), "空地冻结后普通求解");
        Check(free.Count == 2, "普通求解继续保留空地冻结自由点");
    }

    private static void FailureTransactionAndRecovery()
    {
        var world = new IndependentWorld(Square()); var corners = ConvexCorners(Square());
        var core = Seeded(world, UpperSeed(), corners, "事务初始");
        Reject(core, world, core.Path[0], V(-30, 20), Settings(), RopeRouteFailure.EndpointMotionBlocked,
            "端点运动穿墙事务");
        Success(core, world, V(-30, -20), V(30, -20), corners, "端点拒绝后重新验收");
        var tiny = Settings(); tiny.MaxOperations = 1;
        Reject(core, world, V(-30.1f, -20), V(30.1f, -20), tiny, RopeRouteFailure.BudgetExceeded, "操作预算事务");
        Success(core, world, V(-30, -20), V(30, -20), corners, "预算恢复完整认证");
        tiny = Settings(); tiny.MaxNodes = 2;
        Reject(core, world, core.Path[0], core.Path[^1], tiny, RopeRouteFailure.BudgetExceeded, "休眠节点预算事务");
        Success(core, world, V(-30, -20), V(30, -20), corners, "节点预算恢复");
        // 查询中途版本改变，即使候选几何没有碰撞，也必须整体拒绝，不能发布半更新身份。
        world.ChangeOnQuery = world.QueryCalls + 1;
        Reject(core, world, V(-30.05f, -20), V(30.05f, -20), Settings(), RopeRouteFailure.GeometryChanged,
            "查询中版本改变事务");
        world.ChangeOnQuery = -1;
        Success(core, world, V(-30, -20), V(30, -20), corners, "版本稳定后恢复认证");
    }

    private static Room FacadeRoom()
    {
        var room = new Room(12, 12);
        for (int y = 3; y <= 5; y++) for (int x = 3; x <= 5; x++) room.SetTile(x, y, Room.Tile.TerrainType.Solid);
        return room;
    }
    private static Vector2[] FacadeSeed() => new[] { V(30, 40), V(57.5f, 122.5f), V(122.5f, 122.5f), V(150, 40) };
    private static Vector2[][] FacadePolygons() => new[] { Rectangle(60, 60, 120, 120) };

    private static void FacadeWallVertexMicroMotion()
    {
        var room = FacadeRoom(); var cfg = Config(); var visual = new SoftRopeVisual(32); var seed = FacadeSeed();
        var corners = ConvexCorners(FacadePolygons()[0]);
        AssertClear(seed, FacadePolygons(), 1, "门面种子净空");
        visual.SetPositions(seed); AssertNoVisualSources(visual, "门面回放种子");
        visual.Step(room, seed[0], seed[^1], 500, cfg);
        AssertVisual(visual, seed[0], seed[^1], corners, "门面多行墙认证");
        Check(visual.Count == 4, "门面多行矩形并集残留内部行缝或自由点");
        var before = visual.CapturePositions(); var sources = new Vector2[visual.Count];
        for (int i = 1; i < visual.Count - 1; i++)
            Check(visual.TryGetWallVertex(i, out sources[i]), "门面没有暴露真实原始墙角");
        Check(BitsSame(sources[1], V(60, 120)) && BitsSame(sources[2], V(120, 120)),
            "门面返回绘制偏移点、格缝点或任意碰撞点而非原始外轮廓角");
        for (int i = 1; i <= 100; i++)
        {
            var a = seed[0] + V((float)Math.Sin(i) * 0.07f, 0.03f);
            var b = seed[^1] + V((float)Math.Cos(i) * 0.05f, -0.04f);
            AssertClear(new[] { visual.Point(0), a }, FacadePolygons(), 1, "门面A端点运动");
            AssertClear(new[] { visual.Point(visual.Count - 1), b }, FacadePolygons(), 1, "门面B端点运动");
            double expected = Angle(visual.Polyline, V(90, 90))
                + Delta(visual.Point(visual.Count - 1), b, V(90, 90)) - Delta(visual.Point(0), a, V(90, 90));
            room.game.clock++; visual.Step(room, a, b, 500, cfg);
            AssertVisual(visual, a, b, corners, "门面微动 " + i);
            Check(Math.Abs(Angle(visual.Polyline, V(90, 90)) - expected) < 0.00001, "门面微动改变绕行历史");
            Check(visual.Count == before.Length, "门面微动节点数漂移");
            for (int j = 1; j < visual.Count - 1; j++)
            {
                Check(BitsSame(visual.Point(j), before[j]) && visual.TryGetWallVertex(j, out var raw)
                    && BitsSame(raw, sources[j]), "门面微动角身份或坐标没有逐位固定");
                Check(visual.IsRouteNode(j) && visual.IsCorner(j), "门面真实墙角标记不一致");
            }
        }
        Check(!visual.TryGetWallVertex(-1, out _) && !visual.TryGetWallVertex(0, out _)
            && !visual.TryGetWallVertex(visual.Count - 1, out _) && !visual.TryGetWallVertex(visual.Count, out _),
            "门面端点或越界索引冒充墙角");
        var output = new Vector2[visual.Count];
        Check(visual.CopyRenderPath(output, 16, 0.3f, 0.01f) == visual.Count, "绘制截断或改采样固定角");
        SamePath(output, visual.Polyline, "绘制必须保留完整固定角");
        var snapshot = visual.CaptureSnapshotPositions(); int extra = snapshot.Length - visual.Count;
        for (int i = 1; i < visual.Count; i++) Check(BitsSame(snapshot[i + extra], visual.Point(i)), "门面协议快照丢失实际角");
    }

    private static void FacadeReplayFailureNoAuthentication()
    {
        var room = FacadeRoom(); var cfg = Config(); var visual = new SoftRopeVisual(32); var seed = FacadeSeed();
        var corners = ConvexCorners(FacadePolygons()[0]);
        visual.SetPositions(seed); visual.Step(room, seed[0], seed[^1], 500, cfg);
        AssertVisual(visual, seed[0], seed[^1], corners, "门面回放失败初始");
        var original = visual.CapturePositions(); var protocol = visual.CaptureSnapshotPositions();
        visual.SetPositions(protocol);
        Check(visual.IsReplay && visual.CanDraw && !visual.IsValid, "回放冒充本地认证");
        AssertNoVisualSources(visual, "即使坐标来自已认证角，纯回放仍不得暴露认证墙角");
        protocol[0] = V(999, 999);
        Check(BitsSame(visual.Point(0), original[0]), "回放没有复制输入");
        room.game.clock++; visual.Step(room, original[0], original[^1], 500, cfg);
        AssertVisual(visual, original[0], original[^1], corners, "协议回放重新本地认证");
        SamePath(visual.Polyline, original, "协议共线补点未消除或改变角身份位置");
        var frozen = new[] { original[0], original[0] + (original[1] - original[0]) * 0.5f,
            original[1], original[2], original[3] };
        AssertClear(frozen, FacadePolygons(), 1, "门面冻结候选净空");
        Check(visual.SetFrozenPositions(room, frozen, cfg) && visual.IsValid && !visual.IsReplay, "门面冻结认证失败");
        SamePath(visual.Polyline, frozen, "门面冻结不能收紧");
        Check(!visual.TryGetWallVertex(1, out _) && !visual.IsCorner(1), "门面冻结自由点冒充真实角");
        Check(visual.TryGetWallVertex(2, out var left) && BitsSame(left, V(60, 120))
            && visual.TryGetWallVertex(3, out var right) && BitsSame(right, V(120, 120)), "冻结丢失已有真实角");
        room.game.clock++; visual.Step(room, original[0], original[^1], 500, cfg);
        AssertVisual(visual, original[0], original[^1], corners, "门面冻结后普通求解");
        var committed = visual.CapturePositions(); float length = visual.Length;
        // 最终端点本身在空地，但整条端点运动穿过实体；不能补接头或绕开历史验收。
        room.game.clock++; visual.Step(room, committed[0], V(30, 140), 500, cfg);
        Check(!visual.IsValid && !visual.IsReplay && !visual.CanDraw && visual.RouteFailure == "EndpointMotionBlocked",
            "门面穿墙失败仍获证、回放或可绘制");
        SamePath(visual.Polyline, committed, "失败门面改变已提交角或端点");
        Check(Bits(visual.Length) == Bits(length), "门面失败改变已提交长度");
        AssertNoVisualSources(visual, "失败保留旧数据但不能冒充当前认证墙角");
        Check(visual.CopyRenderPath(new Vector2[128], 1, 1, 1) == 0 && visual.CaptureSnapshotPositions().Length == 0,
            "失败门面发布旧角作为当前有效绘制或同步形状");
    }

    private static RopeRouteCore Seeded(IndependentWorld world, Vector2[] seed, CornerSpec[] corners, string label)
    {
        AssertClear(seed, world.Polygons, 1, label + " 输入独立净空");
        var core = new RopeRouteCore(); core.SetPath(seed);
        Check(!core.IsValid, label + " 导入形状提前获证"); AssertNoCoreSources(core, label + " 导入自由点");
        var expected = new double[world.Polygons.Length];
        for (int i = 0; i < expected.Length; i++) expected[i] = Angle(seed, InteriorPoint(world.Polygons[i]));
        Success(core, world, seed[0], seed[^1], corners, label);
        for (int i = 0; i < expected.Length; i++) AssertHistory(core.Path, InteriorPoint(world.Polygons[i]), expected[i], label);
        return core;
    }

    private static void Advance(RopeRouteCore core, IndependentWorld world, Vector2 a, Vector2 b,
        CornerSpec[] corners, Vector2[] centers, string label)
    {
        var oldA = core.Path[0]; var oldB = core.Path[^1];
        AssertClear(new[] { oldA, a }, world.Polygons, 1, label + " A运动合法性");
        AssertClear(new[] { oldB, b }, world.Polygons, 1, label + " B运动合法性");
        var expected = new double[centers.Length];
        for (int i = 0; i < centers.Length; i++)
            expected[i] = Angle(core.Path, centers[i]) + Delta(oldB, b, centers[i]) - Delta(oldA, a, centers[i]);
        Success(core, world, a, b, corners, label);
        for (int i = 0; i < centers.Length; i++) AssertHistory(core.Path, centers[i], expected[i], label);
    }

    private static void Success(RopeRouteCore core, IndependentWorld world, Vector2 a, Vector2 b, CornerSpec[] corners, string label)
    {
        Check(core.Step(world, a, b, Settings()), label + " 合法更新被拒绝，原因=" + core.Failure);
        Check(core.IsValid && core.Failure == RopeRouteFailure.None && core.Count == core.Path.Count
            && core.Count >= 2 && core.Count <= 128, label + " 成功状态非法");
        Check(BitsSame(core.Path[0], a) && BitsSame(core.Path[^1], b), label + " 端点未逐位精确提交");
        Check(Bits(core.Radius) == Bits(1), label + " 半径被实现降低");
        AssertClear(core.Path, world.Polygons, 1, label + " 全部绳段净空");
        double length = Length(core.Path);
        Check(float.IsFinite(core.Length) && Math.Abs(core.Length - length) <= 0.0001 + length * 0.0000002,
            label + " 长度不是完整提交折线长度");
        for (int i = 1; i < core.Count - 1; i++)
        {
            Check(core.TryGetCornerSource(i, out var raw), label + " 中间节点没有真实墙角身份，index=" + i);
            Check(IsOriginalVertex(raw, world.Polygons), label + " 身份不是输入地形的原始顶点");
            AssertCorner(core.Path[i], raw, corners, 1, label + " 角" + i);
        }
    }

    private static void Reject(RopeRouteCore core, IndependentWorld world, Vector2 a, Vector2 b,
        RopeRouteSettings settings, RopeRouteFailure failure, string label)
    {
        var before = Copy(core.Path); var sources = Sources(core); float length = core.Length;
        Check(!core.Step(world, a, b, settings) && !core.IsValid && !core.IsSleeping && core.Failure == failure,
            label + " 未拒绝或失败原因错误，实际=" + core.Failure);
        SamePath(core.Path, before, label + " 节点事务");
        Check(Bits(core.Length) == Bits(length), label + " 长度事务");
        FixedInteriors(core, before, sources, label + " 墙角身份事务");
    }

    private static void AssertVisual(SoftRopeVisual visual, Vector2 a, Vector2 b, CornerSpec[] corners, string label)
    {
        Check(visual.IsValid && visual.CanDraw && !visual.IsReplay && visual.RouteFailure == "None", label + " 门面未认证，原因=" + visual.RouteFailure);
        Check(BitsSame(visual.Point(0), a) && BitsSame(visual.Point(visual.Count - 1), b), label + " 门面端点漂移");
        Check(Bits(visual.CollisionRadius) == Bits(1), label + " 门面忽略线宽或WrapPadding");
        AssertClear(visual.Polyline, FacadePolygons(), 1, label + " 门面独立净空");
        for (int i = 1; i < visual.Count - 1; i++)
        {
            Check(visual.TryGetWallVertex(i, out var raw), label + " 非冻结路线保留自由节点");
            Check(IsOriginalVertex(raw, FacadePolygons()), label + " 返回非原始墙顶点");
            AssertCorner(visual.Point(i), raw, corners, 1, label + " 门面角" + i);
        }
    }

    private static void AssertNoCoreSources(RopeRouteCore core, string label)
    {
        for (int i = 0; i < core.Count; i++) Check(!core.TryGetCornerSource(i, out _), label + " index=" + i);
    }
    private static void AssertNoVisualSources(SoftRopeVisual visual, string label)
    {
        for (int i = 0; i < visual.Count; i++)
            Check(!visual.TryGetWallVertex(i, out _) && !visual.IsRouteNode(i) && !visual.IsCorner(i), label + " index=" + i);
    }
    private static Vector2[] Sources(RopeRouteCore core)
    {
        var result = new Vector2[core.Count];
        for (int i = 1; i < core.Count - 1; i++) Check(core.TryGetCornerSource(i, out result[i]), "保存身份时发现非真实角");
        return result;
    }
    private static void FixedInteriors(RopeRouteCore core, Vector2[] positions, Vector2[] sources, string label)
    {
        Check(core.Count == positions.Length, label + " 固定角数量改变");
        for (int i = 1; i < core.Count - 1; i++)
            Check(BitsSame(core.Path[i], positions[i]) && core.TryGetCornerSource(i, out var raw) && BitsSame(raw, sources[i]),
                label + " 角位置或来源未逐位固定，index=" + i);
    }
    private static void ExpectSources(RopeRouteCore core, params Vector2[] sources)
    {
        Check(core.Count == sources.Length + 2, "提交节点数不等于独立期望的真实角数，实际=" + core.Count);
        for (int i = 0; i < sources.Length; i++)
            Check(core.TryGetCornerSource(i + 1, out var raw) && BitsSame(raw, sources[i]), "角来源或顺序不符，index=" + i);
    }
    private static void AssertSnapshot(RopeRouteCore core, Vector2[] snapshot, string label)
    {
        Check(snapshot.Length == Math.Max(8, core.Count) && snapshot.Length <= 128, label + " 点数非法或删角");
        int extra = snapshot.Length - core.Count;
        Check(BitsSame(snapshot[0], core.Path[0]), label + " 首端点丢失");
        for (int i = 1; i < core.Count; i++) Check(BitsSame(snapshot[i + extra], core.Path[i]), label + " 原节点或重复角被改写");
        double previous = 0;
        for (int i = 1; i <= extra; i++)
        {
            double t = Projection(snapshot[i], core.Path[0], core.Path[1]);
            Check(t >= previous && t >= 0 && t <= 1 && PointSegmentDistance(snapshot[i], core.Path[0], core.Path[1]) <= DistanceTolerance,
                label + " 协议补点不共线或次序非法");
            previous = t;
        }
        Check(Math.Abs(Length(snapshot) - Length(core.Path)) <= 0.00001, label + " 快照改变折线长度");
    }

    private readonly struct CornerSpec
    {
        internal readonly Vector2 Previous, Raw, Next;
        internal CornerSpec(Vector2 previous, Vector2 raw, Vector2 next) { Previous = previous; Raw = raw; Next = next; }
    }
    private static CornerSpec[] ConvexCorners(Vector2[] boundary)
    {
        var result = new List<CornerSpec>();
        for (int i = 0; i < boundary.Length; i++)
        {
            var previous = boundary[(i + boundary.Length - 1) % boundary.Length]; var raw = boundary[i]; var next = boundary[(i + 1) % boundary.Length];
            if (Cross(previous, raw, next) > 0) result.Add(new CornerSpec(previous, raw, next));
        }
        return result.ToArray();
    }
    private static void AssertCorner(Vector2 position, Vector2 raw, CornerSpec[] corners, double radius, string label)
    {
        CornerSpec spec = default; bool found = false;
        foreach (var candidate in corners) if (BitsSame(candidate.Raw, raw)) { spec = candidate; found = true; break; }
        Check(found, label + " 原始点不是独立外轮廓的有效凸角（内缝、凹角、共线或点接触），raw=" + raw);
        double px = (double)spec.Raw.x - spec.Previous.x, py = (double)spec.Raw.y - spec.Previous.y;
        double qx = (double)spec.Next.x - spec.Raw.x, qy = (double)spec.Next.y - spec.Raw.y;
        double plen = Math.Sqrt(px * px + py * py), qlen = Math.Sqrt(qx * qx + qy * qy);
        double n1x = py / plen, n1y = -px / plen, n2x = qy / qlen, n2y = -qx / qlen;
        // 独立解两个单位法线的线性方程，不调用核心的圆角、碰撞或miter辅助函数。
        double det = n1x * n2y - n1y * n2x, clearance = radius + Guard;
        double expectedX = raw.x + clearance * (n2y - n1y) / det;
        double expectedY = raw.y + clearance * (n1x - n2x) / det;
        // 交点的舍入界限考虑两条斜边的条件数；随后仍逐边要求完整净空，且微动必须逐位不变。
        double condition = Math.Max(1, (Math.Abs(n1x) + Math.Abs(n1y) + Math.Abs(n2x) + Math.Abs(n2y)) / Math.Abs(det));
        double toleranceX = 4 * condition * FloatUlp((float)expectedX), toleranceY = 4 * condition * FloatUlp((float)expectedY);
        Check(Math.Abs(position.x - expectedX) <= toleranceX && Math.Abs(position.y - expectedY) <= toleranceY,
            label + " 固定miter坐标错误，raw=" + raw + " position=" + position);
        double dx = (double)position.x - raw.x, dy = (double)position.y - raw.y;
        Check(n1x * dx + n1y * dy + 1e-9 >= clearance && n2x * dx + n2y * dy + 1e-9 >= clearance,
            label + " 两条真实外轮廓边的固定Radius+0.02净空不足");
    }
    private static double FloatUlp(float value) => Math.Max(1e-7,
        Math.Max(Math.Abs((double)MathF.BitIncrement(value) - value), Math.Abs((double)value - MathF.BitDecrement(value))));
    private static bool IsOriginalVertex(Vector2 raw, Vector2[][] polygons)
    {
        foreach (var polygon in polygons) foreach (var point in polygon) if (BitsSame(raw, point)) return true;
        return false;
    }

    private static void AssertClear(IReadOnlyList<Vector2> path, Vector2[][] polygons, double radius, string label)
    {
        Check(path.Count >= 2, label + " 路线不足两点");
        foreach (var point in path) Check(float.IsFinite(point.x) && float.IsFinite(point.y), label + " 非有限点");
        for (int i = 1; i < path.Count; i++)
            for (int j = 0; j < polygons.Length; j++)
            {
                double distance = SegmentPolygonDistance(path[i - 1], path[i], polygons[j]);
                Check(distance + DistanceTolerance >= radius + Guard,
                    label + " 独立段-实体净空不足，segment=" + (i - 1) + " polygon=" + j + " distance=" + distance);
            }
    }
    private static double SegmentPolygonDistance(Vector2 a, Vector2 b, Vector2[] polygon)
    {
        if (Inside(a, polygon) || Inside(b, polygon)) return 0;
        double minimum = double.PositiveInfinity;
        for (int i = 0; i < polygon.Length; i++)
        {
            var c = polygon[i]; var d = polygon[(i + 1) % polygon.Length];
            if (SegmentsIntersect(a, b, c, d)) return 0;
            minimum = Math.Min(minimum, Math.Min(PointSegmentDistance(a, c, d), PointSegmentDistance(b, c, d)));
            minimum = Math.Min(minimum, Math.Min(PointSegmentDistance(c, a, b), PointSegmentDistance(d, a, b)));
        }
        return minimum;
    }
    private static bool Inside(Vector2 point, Vector2[] polygon)
    {
        for (int i = 0; i < polygon.Length; i++) if (Cross(polygon[i], polygon[(i + 1) % polygon.Length], point) < 0) return false;
        return true;
    }
    private static bool SegmentsIntersect(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
    {
        double ac = Cross(a, b, c), ad = Cross(a, b, d), ca = Cross(c, d, a), cb = Cross(c, d, b);
        if (((ac > 0 && ad < 0) || (ac < 0 && ad > 0)) && ((ca > 0 && cb < 0) || (ca < 0 && cb > 0))) return true;
        return OnSegment(a, c, d) || OnSegment(b, c, d) || OnSegment(c, a, b) || OnSegment(d, a, b);
    }
    private static bool OnSegment(Vector2 point, Vector2 a, Vector2 b) => Math.Abs(Cross(a, b, point)) <= 1e-12
        && point.x >= Math.Min(a.x, b.x) && point.x <= Math.Max(a.x, b.x)
        && point.y >= Math.Min(a.y, b.y) && point.y <= Math.Max(a.y, b.y);
    private static double Projection(Vector2 point, Vector2 a, Vector2 b)
    {
        double dx = (double)b.x - a.x, dy = (double)b.y - a.y, denominator = dx * dx + dy * dy;
        return denominator == 0 ? 0 : (((double)point.x - a.x) * dx + ((double)point.y - a.y) * dy) / denominator;
    }
    private static double PointSegmentDistance(Vector2 point, Vector2 a, Vector2 b)
    {
        double t = Math.Max(0, Math.Min(1, Projection(point, a, b)));
        double dx = point.x - (a.x + ((double)b.x - a.x) * t), dy = point.y - (a.y + ((double)b.y - a.y) * t);
        return Math.Sqrt(dx * dx + dy * dy);
    }
    private static double Cross(Vector2 a, Vector2 b, Vector2 c) =>
        ((double)b.x - a.x) * ((double)c.y - a.y) - ((double)b.y - a.y) * ((double)c.x - a.x);
    private static double Length(IReadOnlyList<Vector2> path)
    {
        double length = 0;
        for (int i = 1; i < path.Count; i++)
        {
            double x = (double)path[i].x - path[i - 1].x, y = (double)path[i].y - path[i - 1].y;
            length += Math.Sqrt(x * x + y * y);
        }
        return length;
    }
    private static Vector2 InteriorPoint(Vector2[] polygon)
    {
        double x = 0, y = 0; foreach (var point in polygon) { x += point.x; y += point.y; }
        return V((float)(x / polygon.Length), (float)(y / polygon.Length));
    }
    private static double Delta(Vector2 a, Vector2 b, Vector2 center)
    {
        double ax = (double)a.x - center.x, ay = (double)a.y - center.y;
        double bx = (double)b.x - center.x, by = (double)b.y - center.y;
        return Math.Atan2(ax * by - ay * bx, ax * bx + ay * by);
    }
    private static double Angle(IReadOnlyList<Vector2> path, Vector2 center)
    {
        double result = 0; for (int i = 1; i < path.Count; i++) result += Delta(path[i - 1], path[i], center);
        return result;
    }
    private static void AssertHistory(IReadOnlyList<Vector2> path, Vector2 center, double expected, string label)
    {
        double actual = Angle(path, center), principal = Delta(path[0], path[^1], center);
        Check(Math.Abs(actual - expected) < 0.00001, label + " 连续绕行历史改变，actual=" + actual + " expected=" + expected);
        Check(Math.Round((actual - principal) / TwoPi) == Math.Round((expected - principal) / TwoPi), label + " 整数绕数改变");
    }
    private static Vector2[] Copy(IReadOnlyList<Vector2> path)
    {
        var result = new Vector2[path.Count]; for (int i = 0; i < result.Length; i++) result[i] = path[i]; return result;
    }
    private static int Bits(float value) => BitConverter.SingleToInt32Bits(value);
    private static bool BitsSame(Vector2 a, Vector2 b) => Bits(a.x) == Bits(b.x) && Bits(a.y) == Bits(b.y);
    private static void SamePath(IReadOnlyList<Vector2> actual, IReadOnlyList<Vector2> expected, string label)
    {
        Check(actual.Count == expected.Count, label + " 点数改变");
        for (int i = 0; i < actual.Count; i++) Check(BitsSame(actual[i], expected[i]), label + " 点坐标未逐位保留，index=" + i);
    }
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("RopeFixedVertexTests：" + message);
    }

    private sealed class IndependentWorld : IRopeCollisionWorld, IRopeWorldState
    {
        internal readonly Vector2[][] Polygons;
        private readonly RopeCollider[] _colliders;
        internal long QueryCalls, ChangeOnQuery = -1;
        public long GeometryVersion { get; private set; }
        public bool HasDynamicColliders => false;
        internal IndependentWorld(params Vector2[][] polygons)
        {
            Polygons = new Vector2[polygons.Length][]; _colliders = new RopeCollider[polygons.Length];
            for (int i = 0; i < polygons.Length; i++)
            {
                Polygons[i] = Copy(polygons[i]);
                double area = 0;
                for (int j = 1; j < polygons[i].Length - 1; j++) area += Cross(polygons[i][0], polygons[i][j], polygons[i][j + 1]);
                Check(polygons[i].Length >= 3 && area > 0, "独立世界必须提供静态CCW实体");
                for (int j = 0; j < polygons[i].Length; j++)
                    for (int k = 0; k < polygons[i].Length; k++)
                        Check(Cross(polygons[i][j], polygons[i][(j + 1) % polygons[i].Length], polygons[i][k]) >= 0,
                            "独立世界实体必须凸，凹外轮廓需要分解为多个实体");
                _colliders[i] = new RopeCollider(Copy(polygons[i]));
            }
        }
        public void Query(Vector2 min, Vector2 max, List<RopeCollider> result)
        {
            QueryCalls++; if (QueryCalls == ChangeOnQuery) GeometryVersion++;
            foreach (var collider in _colliders)
                if (collider.Max.x >= min.x && collider.Min.x <= max.x && collider.Max.y >= min.y && collider.Min.y <= max.y)
                    result.Add(collider);
        }
        public void BeginSubstep(float from, float to) { }
        public void FreezeMotion() { }
    }
}
