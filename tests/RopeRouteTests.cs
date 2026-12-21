using System;
using System.Collections.Generic;
using Tuanzi.RopeSpear;
using UnityEngine;

internal static class RopeRouteTests
{
    private const double Margin = 0.02;
    private const double ClearanceTolerance = 0.0002;
    private const double AngleTolerance = 0.004;
    private const double TwoPi = Math.PI * 2;

    internal static IEnumerable<(string Name, Action Run)> Cases
    {
        get
        {
            yield return ("route-free-short", FreeShort);
            yield return ("route-floor-2000", Floor2000);
            yield return ("route-rect-unwind-rewind", RectUnwindRewind);
            yield return ("route-two-turns-reverse", TwoTurnsReverse);
            yield return ("route-two-turns-reverse-clockwise", TwoTurnsReverseClockwise);
            yield return ("route-large-legal-motion", LargeLegalMotion);
            yield return ("route-multiple-obstacles", MultipleObstacles);
            yield return ("route-concave-u-boxes", ConcaveUBoxes);
            yield return ("route-collinear-duplicate-tiny-angle", DegeneratePoints);
            yield return ("route-seed-cross-wall", SeedCrossWall);
            yield return ("route-import-not-certified", ImportNotCertified);
            yield return ("route-endpoint-whole-wall", EndpointWholeWall);
            yield return ("route-endpoint-radius-clearance", EndpointRadiusClearance);
            yield return ("route-geometry-insert-rollback", GeometryInsertRollback);
            yield return ("route-geometry-version-wake", GeometryVersionWake);
            yield return ("route-nonfinite-endpoints", NonFiniteEndpoints);
            yield return ("route-nonfinite-radius", NonFiniteRadius);
            yield return ("route-operation-budget-rollback", OperationBudgetRollback);
            yield return ("route-node-budget-rollback", NodeBudgetRollback);
            yield return ("route-node-budget-idle-rollback", NodeBudgetIdleRollback);
            yield return ("route-collider-budget-rollback", ColliderBudgetRollback);
            yield return ("route-snapshot-short-padding", SnapshotShortPadding);
            yield return ("route-snapshot-all-corners", SnapshotAllCorners);
            yield return ("route-idle-zero-query", IdleZeroQuery);
            yield return ("route-active-zero-allocation", ActiveZeroAllocation);
            yield return ("route-circle-unsupported", CircleUnsupported);
            yield return ("route-oneway-unsupported", OneWayUnsupported);
            yield return ("route-random-legal-history", RandomLegalHistory);
            yield return ("route-random-slope-history", RandomSlopeHistory);
            yield return ("route-noncommutative-obstacle-history", NonCommutativeHistory);
            yield return ("route-floor-query-reference32", FloorQueryReference32);
        }
    }

    private static void NonCommutativeHistory()
    {
        var world = new StaticWorld(Box(-30, -10, -10, 10), Box(10, -10, 30, 10));
        var a = new Vector2(-70, -30); var b = new Vector2(-20, -30);
        var core = new RopeRouteCore(); core.Reset(a, b);
        Success(core, world, a, b, Settings(), "非交换历史初始");
        var trajectory = new List<Vector2> { b };
        void Loop(float center, bool reverse)
        {
            var loop = new List<Vector2> { b };
            AppendLine(loop, new Vector2(center, -30), 8);
            AppendLine(loop, new Vector2(center - 20, -30), 8);
            AppendLine(loop, new Vector2(center - 20, 20), 20);
            AppendLine(loop, new Vector2(center + 20, 20), 20);
            AppendLine(loop, new Vector2(center + 20, -30), 20);
            AppendLine(loop, new Vector2(center, -30), 8);
            AppendLine(loop, b, 8);
            if (reverse) for (int i = loop.Count - 2; i >= 0; i--) trajectory.Add(loop[i]);
            else for (int i = 1; i < loop.Count; i++) trajectory.Add(loop[i]);
        }
        Loop(-20, false); Loop(20, false); Loop(-20, true); Loop(20, true);
        var word = new List<int>();
        var last = b;
        for (int i = 1; i < trajectory.Count; i++)
        {
            var next = trajectory[i];
            foreach (int token in CutWord(new[] { last, next })) Reduce(word, token);
            Success(core, world, a, next, Settings(), "非交换历史前进 " + i);
            EqualWord(CutWord(core.Path), word, "非交换历史前进 " + i);
            last = next;
        }
        Check(word.Count == 4 && core.Count > 2, "A B A^-1 B^-1 被按总绕数归零错误抹掉");
        for (int i = trajectory.Count - 2; i >= 0; i--)
        {
            var next = trajectory[i];
            foreach (int token in CutWord(new[] { last, next })) Reduce(word, token);
            Success(core, world, a, next, Settings(), "非交换历史逆行 " + i);
            EqualWord(CutWord(core.Path), word, "非交换历史逆行 " + i);
            last = next;
        }
        Check(word.Count == 0 && core.Count == 2, "反向还原后非交换历史未消除");
        Console.WriteLine("  双障碍A B A^-1 B^-1：逐步核对有序穿越词，非仅逐障碍总绕数；反向恢复直线");
    }

    private static void Reduce(List<int> word, int token)
    {
        if (word.Count != 0 && word[word.Count - 1] == -token) word.RemoveAt(word.Count - 1);
        else word.Add(token);
    }
    private static void EqualWord(List<int> actual, List<int> expected, string label)
    {
        Check(actual.Count == expected.Count, label + "：有序穿越词长度变化 actual=" + string.Join(",", actual) + " expected=" + string.Join(",", expected));
        for (int i = 0; i < actual.Count; i++) Check(actual[i] == expected[i], label + "：绕行次序改变");
    }
    private static List<int> CutWord(IReadOnlyList<Vector2> path)
    {
        var word = new List<int>();
        for (int i = 1; i < path.Count; i++)
        {
            var a = path[i - 1]; var b = path[i];
            double first = double.PositiveInfinity, second = double.PositiveInfinity;
            int one = 0, two = 0;
            for (int id = 1; id <= 2; id++)
            {
                double x = id == 1 ? -20 : 20;
                if (!((a.x < x && b.x >= x) || (a.x >= x && b.x < x))) continue;
                double t = (x - a.x) / ((double)b.x - a.x);
                if (a.y + ((double)b.y - a.y) * t <= 10) continue;
                int token = b.x > a.x ? id : -id;
                if (t < first) { second = first; two = one; first = t; one = token; }
                else { second = t; two = token; }
            }
            if (one != 0) Reduce(word, one);
            if (two != 0) Reduce(word, two);
        }
        return word;
    }

    private static RopeRouteSettings Settings() => new()
    {
        Radius = 1f, MaxNodes = 128, MaxOperations = 1024, MaxColliderTests = 8192,
        EnableProfiling = false
    };

    private static RopeCollider Box(float left, float bottom, float right, float top) => new(new[]
    {
        new Vector2(left, bottom), new Vector2(right, bottom),
        new Vector2(right, top), new Vector2(left, top)
    });

    private static StaticWorld RectangleWorld() => new(Box(-10, -10, 10, 10));
    private static StaticWorld FloorWorld() => new(Box(-4000, -100, 4000, 0));
    private static Vector2[] UpperSeed() => new[]
    {
        new Vector2(-30, -20), new Vector2(-11.2f, 11.2f),
        new Vector2(11.2f, 11.2f), new Vector2(30, -20)
    };

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    private static bool Same(Vector2 a, Vector2 b) => a.x == b.x && a.y == b.y;
    private static double Distance(Vector2 a, Vector2 b) => Distance(new DPoint(a), new DPoint(b));
    private static double Distance(DPoint a, DPoint b)
    {
        double x = b.X - a.X, y = b.Y - a.Y;
        return Math.Sqrt(x * x + y * y);
    }

    private static Vector2[] Copy(IReadOnlyList<Vector2> path)
    {
        var copy = new Vector2[path.Count];
        for (int i = 0; i < copy.Length; i++) copy[i] = path[i];
        return copy;
    }

    private static void Unchanged(RopeRouteCore core, IReadOnlyList<Vector2> before, string label)
    {
        Check(core.Count == before.Count && core.Path.Count == before.Count, label + "：失败改变了已提交节点数");
        for (int i = 0; i < before.Count; i++)
            Check(Same(core.Path[i], before[i]), label + "：失败改变了已提交节点 " + i);
    }

    private static void Rejected(RopeRouteCore core, StaticWorld world, Vector2 a, Vector2 b,
        RopeRouteSettings settings, RopeRouteFailure failure, string label)
    {
        var before = Copy(core.Path);
        float length = core.Length;
        Check(!core.Step(world, a, b, settings), label + "：应拒绝而非发布新路线");
        Check(!core.IsValid, label + "：失败路线仍被标为有效");
        Check(core.Failure == failure, label + "：实际失败原因=" + core.Failure + "，期望=" + failure);
        Unchanged(core, before, label);
        Check(core.Length.Equals(length), label + "：失败改变了已提交长度");
    }

    private static void Success(RopeRouteCore core, StaticWorld world, Vector2 a, Vector2 b,
        RopeRouteSettings settings, string label)
    {
        Check(core.Step(world, a, b, settings), label + "：合法连续更新被拒绝，原因=" + core.Failure);
        Check(core.IsValid && core.Failure == RopeRouteFailure.None, label + "：成功状态不一致");
        Check(core.Count >= 2 && core.Count <= settings.MaxNodes && core.Count == core.Path.Count,
            label + "：节点数非法");
        Check(Same(core.Path[0], a) && Same(core.Path[core.Count - 1], b), label + "：端点没有精确提交");
        Check(Finite(core.Radius) && Math.Abs(core.Radius - settings.Radius) <= 0.000001,
            label + "：提交半径与配置不符");
        Check(core.WorldQueries >= 0 && core.ColliderTests >= 0 && core.Tightenings >= 0,
            label + "：诊断计数为负");
        Check(core.ColliderTests <= settings.MaxColliderTests, label + "：碰撞测试超过固定预算");
        Check(!double.IsNaN(core.StepMilliseconds) && !double.IsInfinity(core.StepMilliseconds)
            && core.StepMilliseconds >= 0, label + "：耗时诊断非法");
        AssertClear(core.Path, world, settings.Radius, label);
        double length = PolylineLength(core.Path);
        Check(Finite(core.Length) && Math.Abs(core.Length - length) <= 0.002 + length * 0.000002,
            label + "：长度不是已提交折线的长度");
    }

    private static RopeRouteCore Seeded(StaticWorld world, Vector2[] path, string label)
    {
        AssertClear(path, world, 1, label + " 初始路线独立验收");
        var core = new RopeRouteCore();
        core.SetPath(path);
        Success(core, world, path[0], path[path.Length - 1], Settings(), label);
        return core;
    }

    private static void FreeShort()
    {
        var world = new StaticWorld();
        var a = new Vector2(-0.01f, 3); var b = new Vector2(0.01f, 3);
        var core = new RopeRouteCore();
        core.Reset(a, b);
        Success(core, world, a, b, Settings(), "自由短绳");
        Check(core.Count == 2, "自由短绳不应产生粒子或中间绕点");
        for (int i = 0; i < 100; i++)
        {
            var shift = new Vector2(i * 0.1f, i * 0.03f);
            Success(core, world, a + shift, b + shift, Settings(), "自由短绳移动 " + i);
            Check(core.Count == 2, "自由移动后节点不应增长");
        }
    }

    private static void Floor2000()
    {
        var world = FloorWorld();
        var a = new Vector2(-80, 1.1f); var b = new Vector2(80, 1.1f);
        var core = new RopeRouteCore(); core.Reset(a, b);
        Success(core, world, a, b, Settings(), "平地初始");
        long queries = 0;
        for (int i = 0; i < 2000; i++)
        {
            var shift = new Vector2((float)Math.Sin(i * 0.013) * 300, 0);
            Success(core, world, a + shift, b + shift, Settings(), "平地稳定 " + i);
            Check(core.Count == 2, "平地2000步产生多余绕点，step=" + i);
            Check(Math.Abs(core.Length - 160) < 0.001, "平地长度漂移");
            Check(core.WorldQueries <= 64, "两节点平地每步查询超过64次");
            queries += core.WorldQueries;
        }
        Console.WriteLine("  路线平地2000步：节点恒为2，查询=" + queries + "；半径固定1");
    }

    private static void RectUnwindRewind()
    {
        var world = RectangleWorld();
        var seed = UpperSeed();
        var core = Seeded(world, seed, "矩形上绕");
        var a = seed[0]; var b = seed[seed.Length - 1];
        double initial = AngleSum(core.Path, new DPoint(0, 0)), expected = initial;
        Check(core.Count >= 4, "初始上绕不能穿墙化简为直线");
        var trajectory = new List<Vector2> { b };
        AppendLine(trajectory, new Vector2(30, 30), 30);
        AppendLine(trajectory, new Vector2(-30, 30), 40);
        AppendLine(trajectory, new Vector2(-30, -15), 30);
        for (int i = 1; i < trajectory.Count; i++)
        {
            var next = trajectory[i];
            Advance(core, world, a, b, a, next, ref expected, new DPoint(0, 0), "上绕解绕 " + i);
            b = next;
        }
        Check(core.Count == 2, "同侧端点应解绕为两节点");
        for (int i = trajectory.Count - 2; i >= 0; i--)
        {
            var next = trajectory[i];
            Advance(core, world, a, b, a, next, ref expected, new DPoint(0, 0), "反向恢复上绕 " + i);
            b = next;
        }
        Check(Math.Abs(expected - initial) < AngleTolerance && core.Count >= 4,
            "反向运动未恢复上侧绕行历史");
    }

    private static void TwoTurnsReverse() => TurnsReverse(1);
    private static void TwoTurnsReverseClockwise() => TurnsReverse(-1);

    private static void TurnsReverse(int direction)
    {
        var world = RectangleWorld();
        var a = new Vector2(-30, -30); var b = new Vector2(30, -30);
        var core = new RopeRouteCore(); core.Reset(a, b);
        Success(core, world, a, b, Settings(), "双圈初始");
        double initial = AngleSum(core.Path, new DPoint(0, 0)), expected = initial;
        const int stepsPerTurn = 120;
        var trajectory = new Vector2[stepsPerTurn * 2 + 1]; trajectory[0] = b;
        for (int i = 1; i < trajectory.Length; i++)
        {
            double theta = -Math.PI / 4 + direction * TwoPi * i / stepsPerTurn;
            trajectory[i] = i % stepsPerTurn == 0 ? trajectory[0] :
                new Vector2((float)(Math.Sqrt(1800) * Math.Cos(theta)), (float)(Math.Sqrt(1800) * Math.Sin(theta)));
            var next = trajectory[i];
            Advance(core, world, a, b, a, next, ref expected, new DPoint(0, 0), "连续绕圈 " + i);
            b = next;
        }
        double turns = (AngleSum(core.Path, new DPoint(0, 0)) - initial) / TwoPi;
        Check(Math.Abs(turns - direction * 2) < 0.001, "两整圈历史被删除，实际圈数=" + turns);
        Check(core.Count >= 8, "双圈路线不能全局合并重复角点");
        for (int i = trajectory.Length - 2; i >= 0; i--)
        {
            var next = trajectory[i];
            Advance(core, world, a, b, a, next, ref expected, new DPoint(0, 0), "双圈反向撤绕 " + i);
            b = next;
        }
        Check(Math.Abs(AngleSum(core.Path, new DPoint(0, 0)) - initial) < AngleTolerance,
            "返回起点后绕数未归零");
        Check(core.Count == 2, "反向撤绕后不能残留重复角或无限增点");
    }

    private static void LargeLegalMotion()
    {
        var world = RectangleWorld();
        var core = Seeded(world, UpperSeed(), "大位移初始上绕");
        var a = core.Path[0]; var b = core.Path[core.Count - 1];
        double expected = AngleSum(core.Path, new DPoint(0, 0));
        foreach (var next in new[] { new Vector2(35, 40), new Vector2(-35, 40), new Vector2(-35, -15) })
        {
            Advance(core, world, a, b, a, next, ref expected, new DPoint(0, 0), "合法大位移跨角");
            b = next;
        }
        Check(core.Count == 2, "大位移经过多个角后没有局部解绕");
    }

    private static void MultipleObstacles()
    {
        var world = new StaticWorld(Box(-25, -10, -5, 15), Box(5, -15, 25, 10));
        var path = new[] { new Vector2(-45, -30), new Vector2(-26.2f, 16.2f),
            new Vector2(-3.8f, 16.2f), new Vector2(26.2f, 16.2f), new Vector2(45, -30) };
        ExercisePolylineWorld(world, path, new[] { new Vector2(45, 35), new Vector2(-45, 35),
            new Vector2(-45, -25) }, new[] { new DPoint(-15, 0), new DPoint(15, 0) }, "多障碍");
    }

    private static void ConcaveUBoxes()
    {
        var world = new StaticWorld(Box(-25, -20, -15, 20), Box(15, -20, 25, 20), Box(-15, -20, 15, -10));
        var path = new[] { new Vector2(0, 0), new Vector2(-13.8f, 21.2f),
            new Vector2(-26.2f, 21.2f), new Vector2(-40, -30) };
        ExercisePolylineWorld(world, path, new[] { new Vector2(-40, 35), new Vector2(0, 35),
            new Vector2(0, 5) }, new[] { new DPoint(-20, 0), new DPoint(20, 0), new DPoint(0, -15) }, "凹U凸box并集");
    }

    private static void ExercisePolylineWorld(StaticWorld world, Vector2[] path, Vector2[] stops,
        DPoint[] centers, string label)
    {
        var core = Seeded(world, path, label);
        var a = path[0]; var b = path[path.Length - 1];
        var expected = new double[centers.Length];
        for (int i = 0; i < centers.Length; i++) expected[i] = AngleSum(core.Path, centers[i]);
        var trajectory = new List<Vector2> { b };
        foreach (var stop in stops) AppendLine(trajectory, stop, 24);
        for (int step = 1; step < trajectory.Count; step++)
        {
            var next = trajectory[step];
            AssertMotionClear(world, b, next, 1, label + " 端点运动");
            for (int i = 0; i < centers.Length; i++) expected[i] += AngleDelta(b, next, centers[i]);
            Success(core, world, a, next, Settings(), label + " 更新 " + step);
            for (int i = 0; i < centers.Length; i++) AssertAngle(core.Path, centers[i], expected[i], label);
            b = next;
        }
        Check(core.Count == 2, label + "：进入锚点同侧空域后应解除所有绕行");
        for (int step = trajectory.Count - 2; step >= 0; step--)
        {
            var next = trajectory[step];
            AssertMotionClear(world, b, next, 1, label + " 反向端点运动");
            for (int i = 0; i < centers.Length; i++) expected[i] += AngleDelta(b, next, centers[i]);
            Success(core, world, a, next, Settings(), label + " 反向更新 " + step);
            for (int i = 0; i < centers.Length; i++) AssertAngle(core.Path, centers[i], expected[i], label);
            b = next;
        }
    }

    private static void DegeneratePoints()
    {
        var world = new StaticWorld();
        var path = new[] { new Vector2(-30, 20), new Vector2(-30, 20), new Vector2(-10, 20),
            new Vector2(0, 20.000002f), new Vector2(0, 20.000002f), new Vector2(10, 20), new Vector2(30, 20) };
        var core = Seeded(world, path, "重复/共线/极小角");
        for (int i = 0; i < 20; i++)
        {
            var shift = new Vector2(i * 0.01f, 0);
            Success(core, world, path[0] + shift, path[path.Length - 1] + shift, Settings(), "退化路线收紧");
            Check(core.Count == 2, "自由空间退化折线必须收紧为两端点");
        }
        var around = UpperSeed();
        var duplicated = new[] { around[0], around[1], around[1], around[2], around[2], around[3] };
        var obstacleCore = Seeded(RectangleWorld(), duplicated, "绕角重复点");
        Check(obstacleCore.Count >= 4, "删除相邻重复点不得同时抹掉绕角");
    }

    private static void SeedCrossWall()
    {
        var world = RectangleWorld();
        var core = new RopeRouteCore(); core.Reset(new Vector2(-30, 0), new Vector2(30, 0));
        Rejected(core, world, core.Path[0], core.Path[core.Count - 1], Settings(), RopeRouteFailure.InvalidSeed,
            "穿墙初始直线");
    }

    private static void ImportNotCertified()
    {
        var world = RectangleWorld();
        var core = new RopeRouteCore();
        core.SetPath(new[] { new Vector2(-30, 0), new Vector2(30, 0) });
        Check(!core.IsValid, "SetPath 不得自行宣称导入路线地形合法");
        Rejected(core, world, new Vector2(-30, 0), new Vector2(30, 0), Settings(),
            RopeRouteFailure.InvalidSeed, "导入穿墙快照");
        core.SetPath(UpperSeed());
        Check(!core.IsValid, "合法外观的快照仍需世界验证");
        Success(core, world, new Vector2(-30, -20), new Vector2(30, -20), Settings(), "导入合法上绕后验证");
    }

    private static void EndpointWholeWall()
    {
        var world = new StaticWorld(Box(-2, -100, 2, 100));
        var a = new Vector2(-30, -20); var b = new Vector2(-20, 20);
        var core = new RopeRouteCore(); core.Reset(a, b);
        Success(core, world, a, b, Settings(), "整墙扫掠初始");
        Rejected(core, world, new Vector2(30, -20), new Vector2(20, 20), Settings(),
            RopeRouteFailure.EndpointMotionBlocked, "两个端点跨整墙且新直线本身合法");
        Check(core.Path[0].x < 0 && core.Path[core.Count - 1].x < 0, "失败不得强接新端点");
    }

    private static void EndpointRadiusClearance()
    {
        var world = RectangleWorld();
        var a = new Vector2(-30, 10.5f); var b = new Vector2(-20, 10.5f);
        var core = new RopeRouteCore(); core.Reset(a, b);
        Success(core, world, a, b, Settings(), "半径扫掠初始");
        Rejected(core, world, a, new Vector2(30, 10.5f), Settings(),
            RopeRouteFailure.EndpointMotionBlocked, "不碰原墙但缺乏半径净空的端点轨迹");
    }

    private static void GeometryInsertRollback()
    {
        var world = new StaticWorld();
        var a = new Vector2(-30, 20); var b = new Vector2(30, 20);
        var core = new RopeRouteCore(); core.Reset(a, b);
        Success(core, world, a, b, Settings(), "几何插入初始");
        for (int i = 0; i < 4; i++) Success(core, world, a, b, Settings(), "插入前休眠");
        world.Replace(Box(-5, 15, 5, 25));
        Rejected(core, world, a, b, Settings(), RopeRouteFailure.GeometryChanged, "新地形截断已提交路线");
        Check(core.WorldQueries > 0, "几何变更不能沿用休眠零查询证书");
    }

    private static void GeometryVersionWake()
    {
        var world = RectangleWorld();
        var core = Seeded(world, UpperSeed(), "版本唤醒初始");
        var a = core.Path[0]; var b = core.Path[core.Count - 1];
        Success(core, world, a, b, Settings(), "版本唤醒前休眠");
        world.Replace();
        Success(core, world, a, b, Settings(), "移除障碍后重新验证");
        Check(core.WorldQueries > 0, "版本变化且端点不动也必须查询");
        Check(core.Count == 2, "移除障碍应允许局部收紧而非保留过期绕角");
    }

    private static void NonFiniteEndpoints()
    {
        foreach (float invalid in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
        for (int component = 0; component < 4; component++)
        {
            var world = RectangleWorld();
            var core = Seeded(world, UpperSeed(), "非有限端点初始");
            var a = core.Path[0]; var b = core.Path[core.Count - 1];
            if (component == 0) a.x = invalid;
            else if (component == 1) a.y = invalid;
            else if (component == 2) b.x = invalid;
            else b.y = invalid;
            Rejected(core, world, a, b, Settings(), RopeRouteFailure.NonFinite, "非有限端点分量 " + component);
        }
    }

    private static void NonFiniteRadius()
    {
        foreach (float invalid in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
        {
            var world = RectangleWorld();
            var core = Seeded(world, UpperSeed(), "非有限半径初始");
            var settings = Settings(); settings.Radius = invalid;
            Rejected(core, world, core.Path[0], core.Path[core.Count - 1], settings,
                RopeRouteFailure.NonFinite, "非有限半径");
        }
    }

    private static void OperationBudgetRollback()
    {
        var world = RectangleWorld();
        var core = Seeded(world, UpperSeed(), "操作预算初始");
        var settings = Settings(); settings.MaxOperations = 1;
        Rejected(core, world, new Vector2(-31, -20), new Vector2(31, -20), settings,
            RopeRouteFailure.BudgetExceeded, "单次操作预算");
        Check(core.Count >= 4, "预算耗尽不得清空绕点或退回穿墙直线");
    }

    private static void NodeBudgetRollback()
    {
        var world = RectangleWorld();
        var core = Seeded(world, UpperSeed(), "节点预算初始");
        var settings = Settings(); settings.MaxNodes = 2;
        Rejected(core, world, new Vector2(-31, -20), new Vector2(31, -20), settings,
            RopeRouteFailure.BudgetExceeded, "绕行所需节点超过上限");
        Check(core.Count >= 4, "节点上限不得通过删绕点达成");
    }

    private static void NodeBudgetIdleRollback()
    {
        var world = RectangleWorld();
        var core = Seeded(world, UpperSeed(), "休眠节点预算初始");
        var a = core.Path[0]; var b = core.Path[core.Count - 1];
        Success(core, world, a, b, Settings(), "休眠节点预算预热");
        var settings = Settings(); settings.MaxNodes = 2;
        Rejected(core, world, a, b, settings, RopeRouteFailure.BudgetExceeded,
            "端点不变也不能绕过更小节点上限");
        Check(core.Count >= 4, "休眠预算拒绝不得清空绕点");
    }

    private static void ColliderBudgetRollback()
    {
        var world = new StaticWorld(Box(-10, -10, 10, 10), Box(-8, -8, 8, 8), Box(-6, -6, 6, 6));
        var core = Seeded(world, UpperSeed(), "碰撞测试预算初始");
        var settings = Settings(); settings.MaxColliderTests = 1;
        Rejected(core, world, new Vector2(-31, -20), new Vector2(31, -20), settings,
            RopeRouteFailure.BudgetExceeded, "碰撞测试单次预算");
        Check(core.ColliderTests <= 1, "碰撞诊断次数不得超过明确上限");
    }

    private static void SnapshotShortPadding()
    {
        for (int count = 2; count <= 7; count++)
        {
            foreach (bool straight in new[] { false, true })
            {
                var path = new Vector2[count];
                for (int i = 0; i < count; i++) path[i] = new Vector2(i * 3, straight ? 10 : (i % 2 == 0 ? 10 : 13));
                var core = new RopeRouteCore(); core.SetPath(path);
                AssertSnapshot(core, path, "短快照节点=" + count + " 共线=" + straight);
            }
        }
    }

    private static void SnapshotAllCorners()
    {
        foreach (int count in new[] { 8, 16, 64, 128 })
        {
            var path = new Vector2[count];
            for (int i = 0; i < count; i++) path[i] = new Vector2(i * 2, 30 + (i % 3));
            var core = new RopeRouteCore(); core.SetPath(path);
            AssertSnapshot(core, path, "全角点快照节点=" + count);
        }
        var loop = new[] { new Vector2(-30, -30), new Vector2(11.2f, -11.2f),
            new Vector2(11.2f, 11.2f), new Vector2(-11.2f, 11.2f), new Vector2(-11.2f, -11.2f),
            new Vector2(11.2f, -11.2f), new Vector2(11.2f, 11.2f), new Vector2(-11.2f, 11.2f),
            new Vector2(-11.2f, -11.2f), new Vector2(30, -30) };
        var loopCore = new RopeRouteCore(); loopCore.SetPath(loop);
        AssertSnapshot(loopCore, loop, "重复绕角快照");
    }

    private static void AssertSnapshot(RopeRouteCore core, Vector2[] original, string label)
    {
        var committed = Copy(core.Path);
        var snapshot = core.CapturePositions();
        Check(snapshot.Length >= 8 && snapshot.Length <= 128, label + "：快照长度必须为8..128");
        Check(snapshot.Length >= original.Length, label + "：快照丢失原节点");
        Check(Same(snapshot[0], original[0]) && Same(snapshot[snapshot.Length - 1], original[original.Length - 1]),
            label + "：快照端点不一致");
        int segment = 0;
        double previousT = 0;
        for (int i = 0; i < snapshot.Length; i++)
        {
            var point = snapshot[i];
            Check(Finite(point.x) && Finite(point.y), label + "：快照存在非有限点");
            if (segment < original.Length - 1 && Same(point, original[segment + 1]))
            {
                segment++; previousT = 0;
                continue;
            }
            Check(segment < original.Length - 1, label + "：快照终点后添加了点");
            double t = Project(new DPoint(point), new DPoint(original[segment]), new DPoint(original[segment + 1]));
            Check(t + 0.000001 >= previousT && t >= -0.000001 && t <= 1.000001,
                label + "：新增共线点改变原始顺序");
            Check(PointSegmentDistance(new DPoint(point), new DPoint(original[segment]),
                new DPoint(original[segment + 1])) <= 0.00005, label + "：快照新增非共线点或抹角");
            previousT = t;
        }
        Check(segment == original.Length - 1, label + "：快照未按顺序保留每个原路线点");
        Check(Math.Abs(PolylineLength(snapshot) - PolylineLength(original)) <= 0.0005,
            label + "：共线补点改变路线长度");
        Unchanged(core, committed, label);
        snapshot[0] = new Vector2(12345, 6789);
        Unchanged(core, committed, label + " 外部改写快照");
    }

    private static void IdleZeroQuery()
    {
        foreach (bool wrapped in new[] { false, true })
        {
            var world = RectangleWorld();
            var path = wrapped ? UpperSeed() : new[] { new Vector2(-30, 30), new Vector2(30, 30) };
            var core = Seeded(world, path, "休眠初始");
            var a = path[0]; var b = path[path.Length - 1];
            for (int i = 0; i < 8; i++) Success(core, world, a, b, Settings(), "休眠预热");
            var committed = Copy(core.Path);
            long beforeQueries = world.QueryCalls;
            for (int i = 0; i < 2000; i++)
            {
                Success(core, world, a, b, Settings(), "静态零查询 " + i);
                Check(core.IsSleeping, "不变端点及世界未进入休眠");
                Check(core.WorldQueries == 0 && core.ColliderTests == 0 && core.Tightenings == 0,
                    "休眠帧仍执行地形查询或收紧");
            }
            Check(world.QueryCalls == beforeQueries, "休眠诊断为零但实际世界仍被查询");
            Unchanged(core, committed, "休眠路线");
        }
    }

    private static void ActiveZeroAllocation()
    {
        foreach (bool wrapped in new[] { false, true })
        {
            var world = wrapped ? RectangleWorld() : FloorWorld();
            var path = wrapped ? UpperSeed() : new[] { new Vector2(-80, 1.1f), new Vector2(80, 1.1f) };
            var core = Seeded(world, path, "零分配初始");
            var a = path[0]; var b = path[path.Length - 1];
            var settings = Settings();
            for (int i = 0; i < 2048; i++)
            {
                var shift = new Vector2((i & 31) * 0.02f, 0);
                Check(core.Step(world, a + shift, b + shift, settings), "零分配预热失败");
            }
            bool success = true;
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 2048; i++)
            {
                var shift = new Vector2((i & 31) * 0.02f, 0);
                success &= core.Step(world, a + shift, b + shift, settings);
            }
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Check(success && core.IsValid, "测量循环出现路线拒绝");
            Check(allocated == 0, "预热后活动路线2048步线程分配必须为0，实际=" + allocated + "，上绕=" + wrapped);
            AssertClear(core.Path, world, 1, "零分配末帧净空");
        }
    }

    private static void CircleUnsupported()
    {
        var world = new StaticWorld(new RopeCollider(new Vector2(0, 0), new Vector2(0, 0), 10));
        var core = new RopeRouteCore(); core.Reset(new Vector2(-30, 0), new Vector2(30, 0));
        Rejected(core, world, new Vector2(-30, 0), new Vector2(30, 0), Settings(),
            RopeRouteFailure.UnsupportedCollider, "静态圆主动拒绝");
    }

    private static void OneWayUnsupported()
    {
        var world = new StaticWorld(new RopeCollider(new[] { new Vector2(-10, 0), new Vector2(10, 0) }, true));
        var core = new RopeRouteCore(); core.Reset(new Vector2(0, -20), new Vector2(0, 20));
        Rejected(core, world, new Vector2(0, -20), new Vector2(0, 20), Settings(),
            RopeRouteFailure.UnsupportedCollider, "单向平台主动拒绝而不是上穿忽略");
    }

    private static void RandomLegalHistory()
    {
        var world = new StaticWorld(Box(-18, -10, -6, 10), Box(6, -10, 18, 10));
        RandomHistory(world, new[] { new DPoint(-12, 0), new DPoint(12, 0) }, 20261115, "随机多障碍历史");
    }

    private static void RandomSlopeHistory()
    {
        var slope = new RopeCollider(new[] { new Vector2(-12, -10), new Vector2(12, -10), new Vector2(12, 12) });
        var world = new StaticWorld(slope);
        RandomHistory(world, new[] { new DPoint(4, -8.0 / 3) }, 923741, "随机坡三角形历史");
    }

    private static void RandomHistory(StaticWorld world, DPoint[] centers, int randomSeed, string label)
    {
        var random = new Random(randomSeed);
        var a = new Vector2(-45, -35); var b = new Vector2(45, -35);
        var core = new RopeRouteCore(); core.Reset(a, b);
        Success(core, world, a, b, Settings(), label + " 初始");
        var expected = new double[centers.Length];
        for (int j = 0; j < centers.Length; j++) expected[j] = AngleSum(core.Path, centers[j]);
        var historyA = new List<Vector2> { a }; var historyB = new List<Vector2> { b };
        double thetaA = Math.Atan2(a.y, a.x), thetaB = Math.Atan2(b.y, b.x);
        for (int i = 0; i < 900; i++)
        {
            // 第一段保证绕两圈，随后随机正反运动；每条连接都先由独立净空解析验收。
            thetaB += i < 480 ? TwoPi / 180 : (random.NextDouble() - 0.5) * 0.16;
            thetaA += (random.NextDouble() - 0.5) * 0.035;
            double radiusA = 54 + random.NextDouble() * 4, radiusB = 54 + random.NextDouble() * 4;
            var nextA = new Vector2((float)(radiusA * Math.Cos(thetaA)), (float)(radiusA * Math.Sin(thetaA)));
            var nextB = new Vector2((float)(radiusB * Math.Cos(thetaB)), (float)(radiusB * Math.Sin(thetaB)));
            UpdateBoth(core, world, a, b, nextA, nextB, centers, expected, label + " step=" + i);
            a = nextA; b = nextB; historyA.Add(a); historyB.Add(b);
        }
        for (int i = historyA.Count - 2; i >= 0; i--)
        {
            var nextA = historyA[i]; var nextB = historyB[i];
            UpdateBoth(core, world, a, b, nextA, nextB, centers, expected, label + " reverse=" + i);
            a = nextA; b = nextB;
        }
        Check(core.Count == 2, label + "：完整反向历史后应撤去所有绕点");
        Console.WriteLine("  " + label + "：1800次合法双端点更新及反向还原，每段独立净空、逐障碍绕数验收");
    }

    private static void UpdateBoth(RopeRouteCore core, StaticWorld world, Vector2 oldA, Vector2 oldB,
        Vector2 a, Vector2 b, DPoint[] centers, double[] expected, string label)
    {
        AssertMotionClear(world, oldA, a, 1, label + " A运动");
        AssertMotionClear(world, oldB, b, 1, label + " B运动");
        for (int j = 0; j < centers.Length; j++)
            expected[j] += AngleDelta(oldB, b, centers[j]) - AngleDelta(oldA, a, centers[j]);
        Success(core, world, a, b, Settings(), label);
        for (int j = 0; j < centers.Length; j++) AssertAngle(core.Path, centers[j], expected[j], label);
    }

    private static void FloorQueryReference32()
    {
        var world = FloorWorld();
        var a = new Vector2(-80, 1.1f); var b = new Vector2(80, 1.1f);
        var route = new RopeRouteCore(); route.Reset(a, b);
        var particles = new RopePhysicsCore(32); particles.SnapTo(a, b);
        var routeSettings = Settings(); routeSettings.EnableProfiling = true;
        var particleSettings = new RopeSolverSettings
        {
            Gravity = 0, Damping = 0.94f, Friction = 0.55f, Radius = 1,
            Compliance = 0.0005f, CornerAngle = 25, Iterations = 4, Substeps = 4,
            SegmentCollision = true, EnableOptimizations = false, EnableProfiling = true
        };
        for (int i = 0; i < 64; i++)
        {
            var shift = new Vector2(i * 0.1f, 0);
            Check(route.Step(world, a + shift, b + shift, routeSettings), "查询参考预热路线拒绝");
            particles.Step(world, a + shift, b + shift, 160, particleSettings);
        }
        long routeQueries = 0, particleQueries = 0, colliderTests = 0;
        double routeTime = 0, particleTime = 0;
        for (int i = 64; i < 264; i++)
        {
            var shift = new Vector2(i * 0.1f, 0);
            Success(route, world, a + shift, b + shift, routeSettings, "32粒子查询参考 " + i);
            particles.Step(world, a + shift, b + shift, 160, particleSettings);
            Check(route.Count == 2 && route.WorldQueries <= 64 && route.ColliderTests <= 128,
                "平地路线应保持两节点和固定查询/碰撞预算");
            routeQueries += route.WorldQueries; particleQueries += particles.WorldQueries;
            colliderTests += route.ColliderTests;
            routeTime += route.StepMilliseconds; particleTime += particles.StepMilliseconds;
        }
        Check(particleQueries > 0 && routeQueries < particleQueries,
            "路线查询未少于未优化的32粒子参考，route=" + routeQueries + " particles=" + particleQueries);
        Console.WriteLine($"  200步平地 route/32粒子 queries={routeQueries}/{particleQueries}，route colliderTests={colliderTests}，核心诊断耗时={routeTime:F3}/{particleTime:F3}ms；不以计时断言性能，不代表游戏FPS");
    }

    private static void Advance(RopeRouteCore core, StaticWorld world, Vector2 oldA, Vector2 oldB,
        Vector2 a, Vector2 b, ref double expected, DPoint center, string label)
    {
        AssertMotionClear(world, oldA, a, 1, label + " A轨迹");
        AssertMotionClear(world, oldB, b, 1, label + " B轨迹");
        expected += AngleDelta(oldB, b, center) - AngleDelta(oldA, a, center);
        Success(core, world, a, b, Settings(), label);
        AssertAngle(core.Path, center, expected, label);
    }

    private static void AppendLine(List<Vector2> points, Vector2 end, int steps)
    {
        var start = points[points.Count - 1];
        for (int i = 1; i <= steps; i++) points.Add(i == steps ? end : start + (end - start) * ((float)i / steps));
    }

    private static double PolylineLength(IReadOnlyList<Vector2> path)
    {
        double length = 0;
        for (int i = 1; i < path.Count; i++) length += Distance(path[i - 1], path[i]);
        return length;
    }

    private static double AngleDelta(Vector2 a, Vector2 b, DPoint center)
    {
        double ax = a.x - center.X, ay = a.y - center.Y;
        double bx = b.x - center.X, by = b.y - center.Y;
        return Math.Atan2(ax * by - ay * bx, ax * bx + ay * by);
    }

    private static double AngleSum(IReadOnlyList<Vector2> path, DPoint center)
    {
        double angle = 0;
        for (int i = 1; i < path.Count; i++) angle += AngleDelta(path[i - 1], path[i], center);
        return angle;
    }

    private static void AssertAngle(IReadOnlyList<Vector2> path, DPoint center, double expected, string label)
    {
        double actual = AngleSum(path, center);
        Check(Math.Abs(actual - expected) < AngleTolerance,
            label + "：独立连续绕数历史不符，实际角=" + actual + "，期望=" + expected);
        double principal = AngleDelta(path[0], path[path.Count - 1], center);
        long expectedTurns = (long)Math.Round((expected - principal) / TwoPi);
        long actualTurns = (long)Math.Round((actual - principal) / TwoPi);
        Check(actualTurns == expectedTurns, label + "：整数绕数历史发生改变");
    }

    private static void AssertClear(IReadOnlyList<Vector2> path, StaticWorld world, double radius, string label)
    {
        Check(path.Count >= 2, label + "：路线少于两个点");
        for (int i = 0; i < path.Count; i++)
        {
            Check(Finite(path[i].x) && Finite(path[i].y), label + "：非有限点 " + i);
            if (i > 0) AssertMotionClear(world, path[i - 1], path[i], radius, label + " segment=" + (i - 1));
        }
    }

    private static void AssertMotionClear(StaticWorld world, Vector2 a, Vector2 b, double radius, string label)
    {
        for (int i = 0; i < world.Colliders.Length; i++)
        {
            var collider = world.Colliders[i];
            Check(!collider.OneWay && collider.CircleRadius == 0 && collider.Vertices.Length >= 3,
                label + "：独立净空验收仅用于静态凸多边形");
            double distance = SegmentPolygonDistance(new DPoint(a), new DPoint(b), world.Polygons[i]);
            Check(distance + ClearanceTolerance >= radius + Margin,
                label + "：独立双精度段-多边形净空不足，shape=" + i + "，distance=" + distance);
            // 保留欧氏半径+Guard独立验收，再检查平行外移边围成的固定miter净空。
            // 旧轴对齐方块Minkowski模型在斜边多增加了方向相关净空，不是本轮固定轮廓边模型。
            DPoint[] expanded = Math.Abs(radius - 1) < 0.000001 ? world.Expanded[i] : Inflate(world.Polygons[i], radius + Margin);
            Check(!SegmentEntersInterior(new DPoint(a), new DPoint(b), expanded, ClearanceTolerance),
                label + "：段进入固定平行边miter净空内部，shape=" + i);
        }
    }

    private readonly struct DPoint
    {
        internal readonly double X, Y;
        internal DPoint(double x, double y) { X = x; Y = y; }
        internal DPoint(Vector2 point) { X = point.x; Y = point.y; }
    }

    private static double Cross(DPoint a, DPoint b, DPoint c) =>
        (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);

    private static double Project(DPoint point, DPoint a, DPoint b)
    {
        double dx = b.X - a.X, dy = b.Y - a.Y, denominator = dx * dx + dy * dy;
        return denominator == 0 ? 0 : ((point.X - a.X) * dx + (point.Y - a.Y) * dy) / denominator;
    }

    private static double PointSegmentDistance(DPoint point, DPoint a, DPoint b)
    {
        double t = Math.Max(0, Math.Min(1, Project(point, a, b)));
        return Distance(point, new DPoint(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t));
    }

    private static bool Inside(DPoint point, DPoint[] polygon)
    {
        bool positive = false, negative = false;
        for (int i = 0; i < polygon.Length; i++)
        {
            double side = Cross(polygon[i], polygon[(i + 1) % polygon.Length], point);
            positive |= side > 1e-10; negative |= side < -1e-10;
        }
        return !(positive && negative);
    }

    private static bool OnSegment(DPoint point, DPoint a, DPoint b) =>
        Math.Abs(Cross(a, b, point)) <= 1e-10 && point.X >= Math.Min(a.X, b.X) - 1e-10
        && point.X <= Math.Max(a.X, b.X) + 1e-10 && point.Y >= Math.Min(a.Y, b.Y) - 1e-10
        && point.Y <= Math.Max(a.Y, b.Y) + 1e-10;

    private static bool Intersects(DPoint a, DPoint b, DPoint c, DPoint d)
    {
        double ac = Cross(a, b, c), ad = Cross(a, b, d), ca = Cross(c, d, a), cb = Cross(c, d, b);
        if (((ac > 0 && ad < 0) || (ac < 0 && ad > 0)) && ((ca > 0 && cb < 0) || (ca < 0 && cb > 0))) return true;
        return OnSegment(c, a, b) || OnSegment(d, a, b) || OnSegment(a, c, d) || OnSegment(b, c, d);
    }

    private static double SegmentPolygonDistance(DPoint a, DPoint b, DPoint[] polygon)
    {
        if (Inside(a, polygon) || Inside(b, polygon)) return 0;
        double minimum = double.PositiveInfinity;
        for (int i = 0; i < polygon.Length; i++)
        {
            var c = polygon[i]; var d = polygon[(i + 1) % polygon.Length];
            if (Intersects(a, b, c, d)) return 0;
            minimum = Math.Min(minimum, PointSegmentDistance(a, c, d));
            minimum = Math.Min(minimum, PointSegmentDistance(b, c, d));
            minimum = Math.Min(minimum, PointSegmentDistance(c, a, b));
            minimum = Math.Min(minimum, PointSegmentDistance(d, a, b));
        }
        return minimum;
    }

    private static bool SegmentEntersInterior(DPoint a, DPoint b, DPoint[] polygon, double tolerance)
    {
        double enter = 0, exit = 1;
        for (int i = 0; i < polygon.Length; i++)
        {
            var p = polygon[i]; var q = polygon[(i + 1) % polygon.Length];
            double threshold = tolerance * Distance(p, q);
            double start = Cross(p, q, a) - threshold, end = Cross(p, q, b) - threshold;
            double change = end - start;
            if (Math.Abs(change) < 1e-14)
            {
                if (start < 0) return false;
                continue;
            }
            double crossing = -start / change;
            if (change > 0) enter = Math.Max(enter, crossing);
            else exit = Math.Min(exit, crossing);
            if (enter > exit) return false;
        }
        return enter <= exit && exit >= 0 && enter <= 1;
    }

    private static DPoint[] Inflate(DPoint[] polygon, double radius)
    {
        // 独立用两条外移直线的联立方程求交，不调用生产miter或碰撞函数。
        var result = new DPoint[polygon.Length];
        for (int i = 0; i < polygon.Length; i++)
        {
            var before = polygon[(i + polygon.Length - 1) % polygon.Length];
            var point = polygon[i]; var after = polygon[(i + 1) % polygon.Length];
            double dx = point.X - before.X, dy = point.Y - before.Y;
            double length = Math.Sqrt(dx * dx + dy * dy);
            double nx = dy / length, ny = -dx / length;
            dx = after.X - point.X; dy = after.Y - point.Y;
            length = Math.Sqrt(dx * dx + dy * dy);
            double mx = dy / length, my = -dx / length;
            double determinant = nx * my - ny * mx;
            double x, y;
            if (Math.Abs(determinant) < 1e-12) { x = nx * radius; y = ny * radius; }
            else { x = radius * (my - ny) / determinant; y = radius * (nx - mx) / determinant; }
            result[i] = new DPoint(point.X + x, point.Y + y);
        }
        return result;
    }

    private sealed class StaticWorld : IRopeCollisionWorld, IRopeWorldState
    {
        internal RopeCollider[] Colliders { get; private set; } = Array.Empty<RopeCollider>();
        internal DPoint[][] Polygons { get; private set; } = Array.Empty<DPoint[]>();
        internal DPoint[][] Expanded { get; private set; } = Array.Empty<DPoint[]>();
        internal long QueryCalls { get; private set; }
        public long GeometryVersion { get; private set; }
        public bool HasDynamicColliders => false;

        internal StaticWorld(params RopeCollider[] colliders) => SetColliders(colliders);
        internal void Replace(params RopeCollider[] colliders) { SetColliders(colliders); GeometryVersion++; }

        private void SetColliders(RopeCollider[] colliders)
        {
            Colliders = colliders;
            Polygons = new DPoint[colliders.Length][]; Expanded = new DPoint[colliders.Length][];
            for (int i = 0; i < colliders.Length; i++)
            {
                var vertices = colliders[i].Vertices;
                var polygon = new DPoint[vertices.Length];
                for (int j = 0; j < vertices.Length; j++) polygon[j] = new DPoint(vertices[j]);
                Polygons[i] = polygon;
                Expanded[i] = vertices.Length >= 3 ? Inflate(polygon, 1 + Margin) : Array.Empty<DPoint>();
            }
        }

        public void Query(Vector2 min, Vector2 max, List<RopeCollider> result)
        {
            QueryCalls++;
            for (int i = 0; i < Colliders.Length; i++)
            {
                var collider = Colliders[i];
                if (collider.Max.x >= min.x && collider.Min.x <= max.x && collider.Max.y >= min.y && collider.Min.y <= max.y)
                    result.Add(collider);
            }
        }

        public void BeginSubstep(float from, float to) { }
        public void FreezeMotion() { }
    }
}
