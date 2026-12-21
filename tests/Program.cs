using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using Tuanzi.RopeSpear;
using UnityEngine;

internal static class Program
{
    private const float PenetrationLimit = 0.02f;
    // 480px绳长约1%的累计段长数值残差预算；不改变任何碰撞穿透阈值。
    private const float StretchResidualBudget = 5f;
    private static readonly List<(string Name, Action Run)> Cases = new()
    {
        ("floor-2000", Floor2000),
        ("floor-horizontal-slide", FloorHorizontalSlide),
        ("initial-point-shallow-recovery", () => InitialPointRecovery(0.25f)),
        ("initial-point-deep-recovery", () => InitialPointRecovery(15f)),
        ("initial-segment-shallow-recovery", () => InitialSegmentRecovery(0.25f)),
        ("initial-segment-deep-recovery", () => InitialSegmentRecovery(10f)),
        ("wall-whole-sweep", WholeWallSweep),
        ("segment-middle-sweep", MiddleSegmentSweep),
        ("segment-tiny-corner", TinyCorner),
        ("contact-weight-midpoint", () => ContactWeight(1, 2, new(-10, 2), new(10, 2), 0.5f)),
        ("contact-weight-near-anchor", () => ContactWeight(0, 1, new(-1, 2), new(9, 2), 0.1f)),
        ("full-chain-length-and-snapshot", FullChain),
        ("oneway-upward", OneWayUp),
        ("oneway-downward", OneWayDown),
        ("slope-triangle", Slope),
        ("slope-constraint-pull", SlopeConstraintPull),
        ("circle-static-sweep", CircleSweep),
        ("circle-static-core", CircleStatic),
        ("circle-constraint-pull", CircleConstraintPull),
        ("circle-moving-start-overlap", CircleMovingStartOverlap),
        ("circle-moving-sweep", CircleMovingSweep),
        ("circle-moving-core", CircleMovingCore),
        ("determinism-three-runs", Determinism),
        ("long-rope-corners", LongRope),
        ("segment-disabled-control", SegmentDisabled),
        ("snapshot-validation", SnapshotValidation),
        ("rigid-taut-static", RigidTautStatic),
        ("infeasible-length-diagnostics", InfeasibleLengthDiagnostics),
        ("initial-short-intersection-witness", InitialShortIntersectionWitness),
        ("rotating-hull-clear", RotatingHullClear),
        ("optimized-free-reference", OptimizedFreeReference),
        ("optimized-floor-budget", OptimizedFloorBudget),
        ("sleep-endpoint-length-wake", SleepEndpointLengthWake),
        ("sleep-geometry-wake", SleepGeometryWake),
        ("contact-leave-floor-edge", ContactLeaveFloorEdge),
        ("safe-curve-floor", SafeCurveFloor),
        ("safe-curve-clear-space", SafeCurveClearSpace),
        ("safe-render-zero-allocation", SafeRenderZeroAllocation),
        ("adapter-production-cache", RoomAdapterTests.RunAll),
        ("plane-certificate-long-floor", PlaneCertificateLongFloor),
        ("plane-certificate-random-hulls", PlaneCertificateRandomHulls),
        ("optimized-declared-dynamic-cache", OptimizedDeclaredDynamicCache),
        ("sleep-dynamic-wake", SleepDynamicWake),
        ("sleep-free-low-gravity", SleepFreeLowGravity),
        ("safe-curve-wall-corner", SafeCurveWallCorner),
        ("route-smoke", RouteSmoke),
        ("route-certificate-revocation", RouteCertificateRevocation),
        ("route-precision-regressions", RoutePrecisionRegressions),
        ("route-particle-cost-comparison", RouteParticleCostComparison),
        ("route-frozen-transaction", RouteFrozenTransaction),
        ("route-mid-query-version-change", RouteMidQueryVersionChange)
    };

    private static int Main(string[] args)
    {
        Cases.AddRange(RopeRouteTests.Cases);
        Cases.AddRange(RopeFixedVertexTests.Cases);
        Cases.AddRange(RopeRouteRoomTests.Cases);
        Cases.AddRange(RopeRouteRuntimeTests.Cases);
        Cases.AddRange(RopeVisualRenderingTests.Cases);
        Cases.AddRange(RopeReelVisualTests.Cases);
        Cases.AddRange(RopeSecondaryVisualTests.Cases);
        Cases.AddRange(RopeBaseApiTests.Cases);
        Cases.AddRange(RopeDecorationTests.Cases);
        // 基础库没有内容插件依赖；测试宿主显式接诊断接收器保留原日志断言。
        RopeRuntime.LogSink = message => RopeSpearPlugin.Log.LogInfo(message);
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;
        if (args.Contains("--list")) { foreach (var item in Cases) Console.WriteLine(item.Name); return 0; }
        string? filter = null;
        int repeats = 1;
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--filter" && i + 1 < args.Length) filter = args[++i];
            else if (args[i] == "--repeat" && i + 1 < args.Length && int.TryParse(args[++i], out int n) && n > 0) repeats = n;
            else { Console.Error.WriteLine("参数：--list | --filter 名称子串 | --repeat 正整数"); return 2; }
        }
        var selected = Cases.Where(c => filter == null || c.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (selected.Length == 0) { Console.Error.WriteLine("没有匹配的测试。"); return 2; }
        Console.WriteLine($"真实生产核心离线回归；节点/段穿透阈值={PenetrationLimit}像素；不引用Unity运行时、不使用包依赖。");
        var total = Stopwatch.StartNew();
        int passed = 0, failed = 0;
        for (int repeat = 1; repeat <= repeats; repeat++)
        foreach (var test in selected)
        {
            var clock = Stopwatch.StartNew();
            try { test.Run(); passed++; Console.WriteLine($"通过 {test.Name} 重跑={repeat} 实测={clock.Elapsed.TotalMilliseconds:F2}ms"); }
            catch (Exception ex)
            {
                failed++;
                Console.WriteLine($"失败 {test.Name} 重跑={repeat} 实测={clock.Elapsed.TotalMilliseconds:F2}ms\n  {ex.GetBaseException().Message}");
                if (ex is not TestFailure) Console.WriteLine(ex);
            }
        }
        Console.WriteLine($"结果：通过={passed} 失败={failed} 总实测={total.Elapsed.TotalSeconds:F3}s；计时仅代表该离线测试进程，不代表游戏FPS。");
        return failed == 0 ? 0 : 1;
    }

    private static void RouteFrozenTransaction()
    {
        var world = new StaticWorld(Box(-10, -10, 10, 10));
        var settings = new RopeRouteSettings { Radius = 1, MaxNodes = 128, MaxOperations = 1024, MaxColliderTests = 8192 };
        var path = new[] { new Vector2(-30, 0), new Vector2(-12, 12), new Vector2(12, 12), new Vector2(30, 0) };
        var core = new RopeRouteCore();
        Check(core.CertifyShape(world, path, settings), "冻结形状初验失败");
        Check(core.Path.SequenceEqual(path), "冻结验收擅自收紧原路");
        var invalid = new[] { path[0], path[3] };
        Check(!core.CertifyShape(world, invalid, settings) && !core.IsValid, "非法冻结直线被认证");
        Check(core.Path.SequenceEqual(path), "非法冻结形状破坏已提交路径");
        Check(core.CertifyShape(world, path, settings), "非法冻结后恢复失败");
        foreach (int budget in new[] { 0, 1, 2 })
        {
            var limited = settings; limited.MaxOperations = budget;
            Check(!core.CertifyShape(world, path, limited), "冻结操作预算未拒绝");
            Check(!core.IsValid && core.Path.SequenceEqual(path), "预算拒绝仍写形状或保留认证");
            Check(core.CertifyShape(world, path, settings), "预算恢复后冻结形状未重验");
        }
        var bad = settings; bad.MaxNodes = 3;
        Check(!core.CertifyShape(world, path, bad) && core.Failure == RopeRouteFailure.BudgetExceeded, "冻结节点预算未拒绝");
        Check(core.CertifyShape(world, path, settings), "节点预算恢复失败");
        bad = settings; bad.MaxColliderTests = 1;
        // 原路径离障碍较远，AABB内无候选；用贴近膨胀边界的多段平地形状消耗真实碰撞预算。
        var countedWorld = new StaticWorld(Box(-100, -100, 100, 10));
        var countedPath = Enumerable.Range(0, 4).Select(i => new Vector2(-30 + i * 20, 11.02f)).ToArray();
        Check(!core.CertifyShape(countedWorld, countedPath, bad) && core.ColliderTests == 1,
            $"冻结碰撞预算越界或未拒绝 tests={core.ColliderTests} failure={core.Failure}");
        Check(core.CertifyShape(world, path, settings), "碰撞预算恢复失败");
        var clipped = new[] { path[0], path[1], new Vector2(0, 12), new Vector2(0, 12) };
        Check(core.CertifyShape(world, clipped, settings) && core.Path.SequenceEqual(clipped), "冻结前缀裁短/重复尾点被修改");
    }

    private sealed class QueryChangingWorld : IRopeCollisionWorld, IRopeWorldState
    {
        public long GeometryVersion { get; private set; }
        public bool HasDynamicColliders => false;
        internal bool ChangeOnQuery;
        public void Query(Vector2 min, Vector2 max, List<RopeCollider> result)
        {
            if (ChangeOnQuery) { ChangeOnQuery = false; GeometryVersion++; }
        }
        public void BeginSubstep(float from, float to) { }
        public void FreezeMotion() { }
    }

    private static void RouteMidQueryVersionChange()
    {
        var world = new QueryChangingWorld();
        var settings = new RopeRouteSettings { Radius = 1, MaxNodes = 128, MaxOperations = 1024, MaxColliderTests = 8192 };
        var a = new Vector2(-30, 20); var b = new Vector2(30, 20);
        var core = new RopeRouteCore(); core.Reset(a, b);
        Check(core.Step(world, a, b, settings), "版本测试种子失败");
        var old = core.Path.ToArray();
        world.ChangeOnQuery = true;
        Check(!core.Step(world, a, b + new Vector2(1, 0), settings)
            && core.Failure == RopeRouteFailure.GeometryChanged && core.Path.SequenceEqual(old) && !core.IsValid,
            "直线快路在Query中途改版本仍提交");
        Check(core.Step(world, a, b, settings), "版本变化后无法重新认证");
        world.ChangeOnQuery = true;
        Check(!core.CertifyShape(world, new[] { a, b }, settings)
            && core.Failure == RopeRouteFailure.GeometryChanged && !core.IsValid,
            "冻结认证在Query中途改版本仍提交");
        Check(core.CertifyShape(world, new[] { a, b }, settings), "冻结版本变化后无法恢复");
        core.Reset(a, b); world.ChangeOnQuery = true;
        Check(!core.Step(world, a, b, settings) && core.Failure == RopeRouteFailure.GeometryChanged,
            "初始验收在Query中途改版本仍提交");
    }

    private static void RouteSmoke()
    {
        var world = new StaticWorld(Box(-10, -10, 10, 10));
        var core = new RopeRouteCore();
        var settings = new RopeRouteSettings { Radius = 1, MaxNodes = 128, MaxOperations = 1024, MaxColliderTests = 8192, EnableProfiling = true };
        var a = new Vector2(-30, 0); var b = new Vector2(30, 0);
        core.SetPath(new[] { a, new Vector2(-12, 12), new Vector2(12, 12), b });
        Check(core.Step(world, a, b, settings), $"初始化上绕失败 {core.Failure}: {string.Join(",", core.Path)}");
        Console.WriteLine($"  几何上绕 nodes={core.Count} length={core.Length} path={string.Join(",", core.Path)}");
        b = new Vector2(30, 20);
        Check(core.Step(world, a, b, settings), $"右端上移失败 {core.Failure}");
        a = new Vector2(-30, 20);
        Check(core.Step(world, a, b, settings), $"左端上移失败 {core.Failure}");
        Check(core.Count == 2, $"空旷上方未解绕 count={core.Count}: {string.Join(",", core.Path)}");
        b = new Vector2(30, 0);
        Check(core.Step(world, a, b, settings), $"右端下移失败 {core.Failure}");
        a = new Vector2(-30, 0);
        Check(core.Step(world, a, b, settings), $"左端下移失败 {core.Failure}");
        Check(core.Count == 4, $"反向新增上绕角失败 count={core.Count}: {string.Join(",", core.Path)}");
        Check(core.Step(world, a, b, settings) && core.WorldQueries == 0, "静止几何路线未复用认证");
        var old = core.Path.ToArray();
        Check(!core.Step(world, new Vector2(30, 0), b, settings), "穿墙端点运动被错误接受");
        Check(core.Path.SequenceEqual(old) && !core.IsValid, "拒绝更新仍修改/认证已提交路线");
    }

    private static void RoutePrecisionRegressions()
    {
        var settings = new RopeRouteSettings { Radius = 0, MaxNodes = 128, MaxOperations = 1024, MaxColliderTests = 8192 };
        var world = new StaticWorld(Box(-1, -1, 1, 1));
        var q = new Vector2(-1.02f, 1.02f); var r = new Vector2(1.00164223f, 1.02009749f);
        var core = new RopeRouteCore(); core.Reset(q, r);
        Check(core.Step(world, q, r, settings), "邻近端点回归种子失败");
        var p = new Vector2(-1.02003348f, 1.01994395f);
        Check(core.Step(world, p, r, settings), $"精确端点身份回归失败 {core.Failure}");
        Check(core.Path[0].x == p.x && core.Path[0].y == p.y, "近点替代了真实端点");
        world = new StaticWorld(Box(-543.3955078125f, -3407.001953125f, -540.062255859375f, -3399.82666015625f));
        p = new Vector2(-543.41552734375f, -3399.78515625f);
        q = new Vector2(-540.042236328125f, -3399.806640625f);
        r = new Vector2(-540.042236328125f, -3399.912109375f);
        core.SetPath(new[] { p, q, r });
        Check(core.Step(world, p, r, settings), $"固定墙角舍入回归失败 {core.Failure}");
        for (int i = 1; i < core.Count; i++)
            Check(SegmentPolygonDistance(core.Path[i - 1], core.Path[i], world.Colliders[0].Vertices) >= 0.019,
                "固定墙角舍入后路线净空损失");
        for (int i = 1; i < core.Count - 1; i++)
            Check(core.TryGetCornerSource(i, out var source) && world.Colliders[0].Vertices.Contains(source),
                "精度回归留下非墙顶点拐点");
        world = new StaticWorld(Box(-100, 999980, 100, 999990));
        settings.Radius = 1.82f;
        core.Reset(new Vector2(-50, 999991.8125f), new Vector2(50, 999991.8125f));
        Check(!core.Step(world, core.Path[0], core.Path[1], settings), "大坐标舍入吞掉净空仍被认证");
        core.Reset(new Vector2(-50, 999991.875f), new Vector2(50, 999991.875f));
        Check(core.Step(world, core.Path[0], core.Path[1], settings), "向外舍入拒绝实际合法大坐标路线");
        var random = new Random(52631);
        settings.Radius = 1;
        world = new StaticWorld(Box(-10, -10, 10, 10));
        p = new Vector2(-30, -20); r = new Vector2(30, -20);
        core.SetPath(new[] { p, new Vector2(-12, 12), new Vector2(12, 12), r });
        Check(core.Step(world, p, r, settings), "微动压力种子失败");
        int maximum = 0;
        for (int i = 0; i < 100000; i++)
        {
            var a = p + new Vector2((float)(random.NextDouble() * 0.002 - 0.001), (float)(random.NextDouble() * 0.002 - 0.001));
            var b = r + new Vector2((float)(random.NextDouble() * 0.002 - 0.001), (float)(random.NextDouble() * 0.002 - 0.001));
            if (!core.Step(world, a, b, settings)) throw new TestFailure($"10万步微动拒绝 step={i} count={core.Count} reason={core.Failure}");
            maximum = Math.Max(maximum, core.Count);
            if (i % 1000 == 0)
            {
                for (int j = 1; j < core.Count; j++) Check(SegmentPolygonDistance(core.Path[j - 1], core.Path[j], world.Colliders[0].Vertices) >= 1,
                    "微动压力净空损失");
                for (int j = 1; j < core.Count - 1; j++)
                    Check(core.TryGetCornerSource(j, out var source) && world.Colliders[0].Vertices.Contains(source),
                        "微动压力留下自由端点或临时交点");
            }
        }
        Check(maximum <= 4, $"10万步微动端点堆积为历史节点 count_peak={maximum}");
        Console.WriteLine($"  浮点退化/精确端点/大坐标向外舍入回归；10万步双端微动最大节点={maximum}");
    }

    private static void RouteCertificateRevocation()
    {
        var world = new StaticWorld(Floor());
        var a = new Vector2(-30, 1.83f); var b = new Vector2(30, 1.83f);
        var settings = new RopeRouteSettings { Radius = 1.8f, MaxNodes = 128, MaxOperations = 1024, MaxColliderTests = 8192 };
        var core = new RopeRouteCore(); core.Reset(a, b);
        Check(core.Step(world, a, b, settings), "原半径路线未认证");
        settings.Radius = 3;
        Check(!core.Step(world, a, b, settings), "扩大半径未撤销旧认证");
        Check(!core.Step(world, a, b, settings) && !core.IsSleeping, "失败后的下一帧通过idle误获证");
        settings.Radius = 1.8f;
        Check(core.Step(world, a, b, settings), "恢复半径不能重新验收合法旧路线");
        settings.Radius = float.MaxValue;
        Check(!core.Step(world, a, b, settings), "极端有限半径被接受");
        settings.Radius = 1.8f;
        Check(!core.Step(world, new Vector2(float.MaxValue, 0), b, settings), "极端有限端点被接受");
    }

    private static void RouteParticleCostComparison()
    {
        var world = new StaticWorld(Floor());
        var a = new Vector2(-80, 1.83f); var b = new Vector2(80, 1.83f);
        var route = new RopeRouteCore(); route.Reset(a, b);
        var particle = new RopePhysicsCore(32); particle.SnapTo(a, b);
        var geometric = new RopeRouteSettings { Radius = 1.8f, MaxNodes = 128, MaxOperations = 1024, MaxColliderTests = 8192, EnableProfiling = true };
        var physical = Settings(); physical.EnableProfiling = true;
        for (int i = 0; i < 100; i++) { Check(route.Step(world, a, b, geometric), "几何比较预热失败"); particle.Step(world, a, b, 160, physical); }
        long oldQueries = 0, newQueries = 0; double oldMs = 0, newMs = 0;
        for (int i = 1; i <= 200; i++)
        {
            var offset = new Vector2(i * 0.25f, 0);
            particle.Step(world, a + offset, b + offset, 160, physical);
            Check(route.Step(world, a + offset, b + offset, geometric), "几何平地移动失败 " + route.Failure);
            Check(route.Count == 2, "平地滑动制造绕点");
            oldQueries += particle.WorldQueries; newQueries += route.WorldQueries;
            oldMs += particle.StepMilliseconds; newMs += route.StepMilliseconds;
        }
        Check(newQueries < oldQueries * 0.05 && newQueries <= 2400, $"几何查询未降到结构预算 old={oldQueries} new={newQueries}");
        Console.WriteLine($"  相同端点/半径/平地200步：旧粒子/新几何 queries={oldQueries}/{newQueries} step_ms={oldMs:F3}/{newMs:F3}；离线计时不是游戏FPS");
    }

    private static RopeSolverSettings Settings(bool segments = true, float gravity = 0.42f) => new()
    {
        Gravity = gravity, Damping = 0.94f, Friction = 0.55f, Radius = 1.8f,
        Compliance = 0.0005f, CornerAngle = 25f, Iterations = 4, Substeps = 4, SegmentCollision = segments, EnableOptimizations = true
    };

    private static RopeCollider Box(float left, float bottom, float right, float top) => new(new[]
    {
        new Vector2(left, bottom), new Vector2(right, bottom), new Vector2(right, top), new Vector2(left, top)
    });
    private static RopeCollider Floor() => Box(-2000, -100, 2000, 0);
    private static void Check(bool condition, string message) { if (!condition) throw new TestFailure(message); }
    private static void Near(float actual, float expected, float tolerance, string label) =>
        Check(float.IsFinite(actual) && Math.Abs(actual - expected) <= tolerance, $"{label}: 实际={actual:G9} 期望={expected:G9} 容差={tolerance:G9}");
    private static void Finite(RopePhysicsCore core, string label)
    {
        for (int i = 0; i < core.Count; i++)
            Check(float.IsFinite(core.Positions[i].x) && float.IsFinite(core.Positions[i].y), $"{label}: 节点{i} 非有限={core.Positions[i]}");
        Check(float.IsFinite(core.Length) && float.IsFinite(core.MaximumPenetration) && float.IsFinite(core.MaximumStretch) && float.IsFinite(core.AnchorError), $"{label}: 诊断量非有限");
    }
    private static void CheckSweep(Vector2 oldA, Vector2 oldB, Vector2 a, Vector2 b, RopeCollider c, float radius, string label)
    {
        Check(RopeCollisionGeometry.Sweep(oldA, oldB, a, b, c, radius, out float time, out var contact), $"{label}: 扫掠漏检 old={oldA}->{oldB} new={a}->{b} radius={radius}");
        Check(float.IsFinite(time) && time >= 0 && time < 1 && RopeCollisionGeometry.Finite(contact.Normal) && contact.Normal.sqrMagnitude > 0.9f,
            $"{label}: 非法time={time} normal={contact.Normal}");
        Console.WriteLine($"  {label}: time={time:G9} T={contact.T:G9} normal={contact.Normal}");
    }

    private static void OptimizedFreeReference()
    {
        var world = new StaticWorld();
        var a = new Vector2(-80, 60); var b = new Vector2(80, 60);
        var original = new RopePhysicsCore(32); original.SnapTo(a, b);
        var optimized = new RopePhysicsCore(32); optimized.SnapTo(a, b);
        var oldSettings = Settings(); oldSettings.EnableOptimizations = false;
        for (int step = 0; step < 240; step++)
        {
            var shift = new Vector2((float)Math.Sin(step * 0.035) * 20f, (float)Math.Cos(step * 0.02) * 5f);
            original.Step(world, a + shift, b + shift, 260, oldSettings);
            optimized.Step(world, a + shift, b + shift, 260, Settings());
            for (int i = 0; i < original.Count; i++) Near(Vector2.Distance(original.Positions[i], optimized.Positions[i]), 0f, 0f, $"自由绳逐位等价 step={step} node={i}");
        }
    }

    private static void OptimizedFloorBudget()
    {
        var world = new StaticWorld(Floor());
        var a = new Vector2(-80, 1.801f); var b = new Vector2(80, 1.801f);
        var original = new RopePhysicsCore(32); original.SnapTo(a, b);
        var optimized = new RopePhysicsCore(32); optimized.SnapTo(a, b);
        var settings = Settings(); settings.EnableProfiling = true;
        var oldSettings = settings; oldSettings.EnableOptimizations = false;
        for (int step = 0; step < 100; step++) { original.Step(world, a, b, 160, oldSettings); optimized.Step(world, a, b, 160, settings); }
        long oldQueries = 0, newQueries = 0, oldSweeps = 0, newSweeps = 0;
        double oldTime = 0, newTime = 0;
        for (int step = 0; step < 200; step++)
        {
            var shift = new Vector2((step + 1) * 0.25f, 0);
            original.Step(world, a + shift, b + shift, 160, oldSettings);
            optimized.Step(world, a + shift, b + shift, 160, settings);
            oldQueries += original.WorldQueries; newQueries += optimized.WorldQueries;
            oldSweeps += original.SweepTests; newSweeps += optimized.SweepTests;
            oldTime += original.StepMilliseconds; newTime += optimized.StepMilliseconds;
            AssertClear(optimized, world.Colliders, $"优化预算移动={step}");
            AssertAnchors(optimized, a + shift, b + shift, $"优化预算移动={step}");
        }
        Check(newQueries < oldQueries * 0.2, $"候选查询未达到结构削减目标 old={oldQueries} new={newQueries}");
        Check(newSweeps < oldSweeps * 0.2, $"持续接触仍反复首次扫掠 old={oldSweeps} new={newSweeps}");
        Console.WriteLine($"  200步平地同速滑动：旧/新 queries={oldQueries}/{newQueries} sweeps={oldSweeps}/{newSweeps} 核心累计计时={oldTime:F3}/{newTime:F3}ms（含绘制净空预计算，不代表游戏FPS）");
    }

    private static void PlaneCertificateLongFloor()
    {
        var core = new RopePhysicsCore(8);
        typeof(RopePhysicsCore).GetField("_optimized", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(core, true);
        var plane = typeof(RopePhysicsCore).GetMethod("PlaneClear", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var floor = Floor();
        bool Prove(Vector2 oldA, Vector2 oldB, Vector2 a, Vector2 b) =>
            (bool)plane.Invoke(core, new object[] { 0, floor, oldA, oldB, a, b, 1.8f })!;
        // 长边最近点产生的微小法向倾斜，不能破坏真平面上的证书；更不能扩大安全区域。
        var random = new Random(20261115);
        for (int i = 0; i < 1000; i++)
        {
            float x = (float)(random.NextDouble() * 1600 - 800);
            var a = new Vector2(x, 1.801f); var b = a + new Vector2(7.1347f, 0f);
            Check(Prove(a, b, a + new Vector2(0.25f, 0), b + new Vector2(0.25f, 0)), "长地面安全滑动未获得真实边支撑面证书");
            Check(!Prove(a, b, new Vector2(a.x, -5), new Vector2(b.x, -5)), "缓存旧支撑面错误认证穿过地面的运动");
            Check(!Prove(new Vector2(a.x, 8), new Vector2(b.x, -8), a, b), "旧段已交地面不能获得安全证书");
        }
        Console.WriteLine("  长地面1000组滑动获证，2000组交墙/旧段交墙全部拒证；未放宽绳半径");
    }

    private static void PlaneCertificateRandomHulls()
    {
        var core = new RopePhysicsCore(8);
        typeof(RopePhysicsCore).GetField("_optimized", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(core, true);
        var plane = typeof(RopePhysicsCore).GetMethod("PlaneClear", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var shapes = new[] { Box(-5, -3, 5, 3), new RopeCollider(new[] { new Vector2(-10, -10), new Vector2(10, -10), new Vector2(10, 10) }),
            new RopeCollider(new Vector2(4, 2), new Vector2(-5, -3), 3f) };
        var random = new Random(923741); int accepted = 0, rejected = 0;
        Vector2 Point() => new((float)(random.NextDouble() * 80 - 40), (float)(random.NextDouble() * 80 - 40));
        bool TriangleContains(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            if (Math.Abs(Cross(a, b, c)) < 1e-12) return false;
            double x = Cross(a, b, p), y = Cross(b, c, p), z = Cross(c, a, p);
            return (x >= 0 && y >= 0 && z >= 0) || (x <= 0 && y <= 0 && z <= 0);
        }
        double HullClearance(Vector2[] hull, RopeCollider shape)
        {
            bool InsideHull(Vector2 p) => TriangleContains(p, hull[0], hull[1], hull[2]) || TriangleContains(p, hull[0], hull[1], hull[3])
                || TriangleContains(p, hull[0], hull[2], hull[3]) || TriangleContains(p, hull[1], hull[2], hull[3]);
            if (shape.CircleRadius > 0f && InsideHull(shape.Center)) return -shape.CircleRadius;
            foreach (var vertex in shape.Vertices) if (InsideHull(vertex)) return 0;
            double minimum = double.PositiveInfinity;
            for (int i = 0; i < 4; i++) for (int j = i + 1; j < 4; j++)
                minimum = Math.Min(minimum, shape.CircleRadius > 0f
                    ? PointSegmentDistance(shape.Center, hull[i], hull[j]) - shape.CircleRadius
                    : SegmentPolygonDistance(hull[i], hull[j], shape.Vertices));
            return minimum;
        }
        foreach (var shape in shapes) for (int i = 0; i < 3000; i++)
        {
            var oldA = Point(); var oldB = Point(); var a = Point(); var b = Point();
            bool safe = (bool)plane.Invoke(core, new object[] { 0, shape, oldA, oldB, a, b, 1.8f })!;
            if (!safe) { rejected++; continue; }
            accepted++;
            var relative = shape.CircleRadius > 0f ? shape.Center - shape.PreviousCenter : Vector2.zero;
            double clearance = HullClearance(new[] { oldA + relative, oldB + relative, a, b }, shape);
            Check(clearance >= 1.8 - 0.000001, $"缓存分离面错误获证：独立双精度完整凸包净空={clearance:G9}");
        }
        Check(accepted > 100 && rejected > 100, "分离面压力测试不能全部空拒绝或全部获证");
        Console.WriteLine($"  9000组随机运动凸包，获证={accepted} 拒证={rejected}；获证者全部通过独立解析净空，包含运动圆相对坐标");
    }

    private sealed class DeclaredMovingWorld(IRopeCollisionWorld inner) : IRopeCollisionWorld, IRopeWorldState
    {
        public long GeometryVersion => 0;
        public bool HasDynamicColliders => true;
        public void Query(Vector2 min, Vector2 max, List<RopeCollider> result) => inner.Query(min, max, result);
        public void BeginSubstep(float from, float to) => inner.BeginSubstep(from, to);
        public void FreezeMotion() => inner.FreezeMotion();
    }

    private static void OptimizedDeclaredDynamicCache()
    {
        foreach (bool optimized in new[] { false, true })
        {
            var moving = new MovingCircleWorld(new(0, -40), new(0, 40), 4);
            var world = new DeclaredMovingWorld(moving);
            var a = new Vector2(-30, 0); var b = new Vector2(30, 0);
            var core = new RopePhysicsCore(24); core.SnapTo(a, b);
            var settings = Settings(gravity: 0); settings.EnableOptimizations = optimized;
            settings.Substeps = 16;
            core.Step(world, a, b, 210, settings);
            AssertClear(core, new[] { moving.Collider }, $"动态声明+缓存={optimized}");
            AssertAnchors(core, a, b, $"动态声明+缓存={optimized}");
            Check(core.Positions.Max(p => p.y) >= 45.8f - PenetrationLimit,
                $"圆从原候选包络外进入却漏判 optimized={optimized}");
            Check(moving.Begins == 16 && moving.Freezes == 16 && !core.IsSleeping, "动态世界子步或休眠状态错误");
        }
    }

    private static void SleepDynamicWake()
    {
        var floor = Floor();
        var a = new Vector2(-80, 1.801f); var b = new Vector2(80, 1.801f);
        // 保持世界身份不变，在已休眠绳下加入并向上移动的圆。
        var mutable = new MutableCircleWorld(floor);
        var core = new RopePhysicsCore(32); core.SnapTo(a, b);
        for (int i = 0; i < 200; i++) core.Step(mutable, a, b, 260, Settings());
        Check(core.IsSleeping, "可变测试世界未先休眠");
        mutable.Moving = new MovingCircleWorld(new(0, -15), new(0, 15), 4);
        core.Step(mutable, a, b, 260, Settings());
        Check(!core.IsSleeping && core.SubstepsUsed > 0, "动态生物出现未即时唤醒同世界休眠绳");
        AssertClear(core, new[] { floor, mutable.Moving.Collider }, "动态生物唤醒");
        Check(core.Positions.Max(p => p.y) >= 20.8f - PenetrationLimit, "动态生物唤醒后未推动绳");
    }

    private sealed class MutableCircleWorld(RopeCollider floor) : IRopeCollisionWorld, IRopeWorldState
    {
        internal MovingCircleWorld? Moving;
        public long GeometryVersion => 0;
        public bool HasDynamicColliders => Moving != null;
        public void Query(Vector2 min, Vector2 max, List<RopeCollider> result)
        {
            if (floor.Max.x >= min.x && floor.Min.x <= max.x && floor.Max.y >= min.y && floor.Min.y <= max.y) result.Add(floor);
            Moving?.Query(min, max, result);
        }
        public void BeginSubstep(float from, float to) => Moving?.BeginSubstep(from, to);
        public void FreezeMotion() => Moving?.FreezeMotion();
    }

    private static void SleepFreeLowGravity()
    {
        var world = new StaticWorld();
        // 以零高度起步，使微重力每子步的位移可被 float 表示，不把坐标ULP当成休眠。
        var a = new Vector2(-80, 0); var b = new Vector2(80, 0);
        var core = new RopePhysicsCore(32); core.SnapTo(a, b);
        var reference = new RopePhysicsCore(32); reference.SnapTo(a, b);
        var oldSettings = Settings(gravity: 0.000001f); oldSettings.EnableOptimizations = false;
        for (int i = 0; i < 200; i++)
        {
            core.Step(world, a, b, 500, Settings(gravity: 0.000001f));
            reference.Step(world, a, b, 500, oldSettings);
            Check(!core.IsSleeping, "微重力自由松段被错误休眠");
            for (int node = 0; node < core.Count; node++)
                Near(Vector2.Distance(core.Positions[node], reference.Positions[node]), 0f, 0f, "微重力自由松段与不休眠参考逐位等价");
        }
        Check(core.Positions.Min(p => p.y) < 0f, "微重力自由松段没有积分下落");
    }

    private static void SafeCurveWallCorner()
    {
        var wall = Box(-20, -100, 20, 20); var world = new StaticWorld(wall);
        var positions = new[] { new Vector2(-70, 0), new Vector2(-35, 15), new Vector2(-23, 23), new Vector2(-5, 21.801f),
            new Vector2(5, 21.801f), new Vector2(23, 23), new Vector2(35, 15), new Vector2(70, 0) };
        var core = new RopePhysicsCore(8); core.SetPositions(positions);
        core.Step(world, positions[0], positions[^1], 500, Settings(gravity: 0));
        AssertClear(core, world.Colliders, "墙角绘制物理底线");
        var output = new Vector2[57];
        for (int sub = 1; sub <= 8; sub++) for (int frame = 0; frame <= 8; frame++)
            AssertRenderClear(output, core.BuildRenderPath(output, sub, frame / 8f, 1.6f), wall, 1.6f);
    }

    private static RopePhysicsCore SleepingFloor(StaticWorld world, Vector2 a, Vector2 b, float length)
    {
        var core = new RopePhysicsCore(32); core.SnapTo(a, b);
        for (int i = 0; i < 200; i++) core.Step(world, a, b, length, Settings());
        Check(core.IsSleeping && core.SubstepsUsed == 0 && core.WorldQueries == 1 && core.SweepTests == 0, "合格静态平地未休眠/未保留一轮世界验证");
        return core;
    }

    private static void SleepEndpointLengthWake()
    {
        var world = new StaticWorld(Floor());
        var a = new Vector2(-80, 1.801f); var b = new Vector2(80, 1.801f);
        var core = SleepingFloor(world, a, b, 160);
        a.x += 1f; b.x += 1f;
        core.Step(world, a, b, 160, Settings());
        Check(!core.IsSleeping && core.SubstepsUsed > 0, "端点移动未立即唤醒");
        AssertAnchors(core, a, b, "端点唤醒");
        for (int i = 0; i < 200; i++) core.Step(world, a, b, 160, Settings());
        Check(core.IsSleeping, "移动后未重新达到休眠");
        core.Step(world, a, b, 180, Settings());
        Check(!core.IsSleeping && core.SubstepsUsed > 0, "材料放线长度改变未立即唤醒");
        Console.WriteLine("  静态休眠每tick一轮占用区域验证；端点/放线变化立即唤醒");
    }

    private static void SleepGeometryWake()
    {
        var world = new StaticWorld(Floor());
        var a = new Vector2(-80, 1.801f); var b = new Vector2(80, 1.801f);
        var core = SleepingFloor(world, a, b, 260);
        world.Colliders[0] = Box(-2000, -1000, 2000, -900); world.GeometryVersion++;
        core.Step(world, a, b, 260, Settings());
        Check(!core.IsSleeping, "地形版本改变未立即唤醒");
        for (int i = 0; i < 30; i++) core.Step(world, a, b, 260, Settings());
        Check(core.Positions.Skip(1).Take(core.Count - 2).Min(p => p.y) < -2f, "支撑移除后绳仍被旧接触吸附");
        AssertClear(core, world.Colliders, "地形移除唤醒");
    }

    private static void ContactLeaveFloorEdge()
    {
        var world = new StaticWorld(Box(-1000, -100, 0, 0));
        var a = new Vector2(-80, 1.801f); var b = new Vector2(-20, 1.801f);
        var core = new RopePhysicsCore(32); core.SnapTo(a, b);
        for (int i = 0; i < 120; i++) core.Step(world, a, b, 120, Settings());
        for (int i = 0; i < 480; i++)
        {
            var shift = new Vector2(120f * Math.Min(i + 1, 240) / 240f, 0f);
            core.Step(world, a + shift, b + shift, 120, Settings());
            AssertClear(core, world.Colliders, $"离开地面边缘 step={i}");
        }
        float low = core.Positions.Min(p => p.y);
        Check(low < -2f, $"接触离面后未恢复摆动/下垂 low={low}");
        Check(!Enumerable.Range(1, core.Count - 2).Any(core.IsContact), "已离开地面的绳仍保留接触标记");
        Console.WriteLine($"  滑过真实地形末端后解除接触，松弛最低Y={low:G9}px；非永久固定粒子");
    }

    private static void AssertRenderClear(Vector2[] points, int count, RopeCollider collider, float halfWidth)
    {
        for (int i = 0; i < count - 1; i++)
        {
            double distance = SegmentPolygonDistance(points[i], points[i + 1], collider.Vertices);
            Check(distance >= halfWidth - PenetrationLimit, $"绘制段{i}抄墙角：净空={distance:G9} 半宽={halfWidth}");
        }
    }

    private static void SafeCurveFloor()
    {
        var floor = Floor(); var world = new StaticWorld(floor);
        var positions = new[] { new Vector2(-60, 25), new Vector2(-40, 1.801f), new Vector2(-20, 1.801f), new Vector2(0, 25), new Vector2(20, 30), new Vector2(40, 35), new Vector2(60, 30), new Vector2(80, 25) };
        var core = new RopePhysicsCore(8); core.SetPositions(positions);
        core.Step(world, positions[0], positions[^1], 400, Settings(gravity: 0));
        var output = new Vector2[57];
        for (int sub = 1; sub <= 8; sub++)
        for (int frame = 0; frame <= 4; frame++)
        {
            int count = core.BuildRenderPath(output, sub, frame / 4f, 1.6f);
            Check(count == 7 * sub + 1, "安全绘制数量错误");
            AssertRenderClear(output, count, floor, 1.6f);
            for (int i = 0; i < 8; i++) Near(Vector2.Distance(output[i * sub], core.Positions[i]), 0, 0.00001f, "曲线保留物理节点");
        }
        Console.WriteLine("  会使普通Catmull-Rom切入地面的控制链：1..8绘制细分、5个时间位置均通过完整渲染段净空验收");
    }

    private static void SafeCurveClearSpace()
    {
        var positions = new[] { new Vector2(0, 0), new Vector2(20, 15), new Vector2(40, 0), new Vector2(60, 25), new Vector2(80, 15), new Vector2(100, 0), new Vector2(120, 10), new Vector2(140, 0) };
        var world = new StaticWorld(); var core = new RopePhysicsCore(8); core.SetPositions(positions);
        core.Step(world, positions[0], positions[^1], 640, Settings(gravity: 0));
        var output = new Vector2[29]; core.BuildRenderPath(output, 4, 1f, 1.6f);
        bool curved = false;
        for (int i = 0; i < 7; i++) for (int k = 1; k < 4; k++)
            curved |= PointSegmentDistance(output[i * 4 + k], core.Positions[i], core.Positions[i + 1]) > 0.1;
        Check(curved, "自由空间细分仍全部共线，未改善空间折线");
        var before = core.Positions.ToArray();
        core.Step(world, before[0] + new Vector2(10, 0), before[^1] + new Vector2(10, 0), 640, Settings(gravity: 0));
        core.BuildRenderPath(output, 4, 0f, 1.6f);
        Near(Vector2.Distance(output[0], before[0]), 0f, 0f, "空中时间插值左端");
        Near(Vector2.Distance(output[^1], before[^1]), 0f, 0f, "空中时间插值右端");
    }

    private static void SafeRenderZeroAllocation()
    {
        var core = new RopePhysicsCore(32); var world = new StaticWorld();
        core.SnapTo(new Vector2(-80, 10), new Vector2(80, 10));
        core.Step(world, core.Positions[0], core.Positions[^1], 260, Settings(gravity: 0));
        var output = new Vector2[125];
        for (int i = 0; i < 100; i++) core.BuildRenderPath(output, 4, 0.5f, 1.6f);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++) core.BuildRenderPath(output, 4, 0.5f, 1.6f);
        long allocation = GC.GetAllocatedBytesForCurrentThread() - before;
        Check(allocation == 0, $"安全绘制稳定缓冲仍分配：{allocation}字节");
        Console.WriteLine("  安全绘制路径稳定缓冲1000次调用：当前线程新增分配=0字节（不包含Unity网格）");
    }

    private static void Floor2000()
    {
        var world = new StaticWorld(Floor());
        var a = new Vector2(-80, 35); var b = new Vector2(80, 35);
        var core = new RopePhysicsCore(32); core.SnapTo(a, b);
        var min = Enumerable.Repeat(float.PositiveInfinity, core.Count).ToArray();
        var max = Enumerable.Repeat(float.NegativeInfinity, core.Count).ToArray();
        var touched = new bool[core.Count];
        float peakDepth = 0; int fallbacks = 0;
        for (int step = 0; step < 2000; step++)
        {
            core.Step(world, a, b, 260, Settings()); Finite(core, $"floor step={step}");
            peakDepth = Math.Max(peakDepth, AssertClear(core, world.Colliders, $"floor step={step}"));
            fallbacks += core.CollisionFallbacks;
            if (step >= 1500)
                for (int i = 1; i < core.Count - 1; i++)
                {
                    min[i] = Math.Min(min[i], core.Positions[i].y); max[i] = Math.Max(max[i], core.Positions[i].y);
                    touched[i] |= core.Positions[i].y <= core.Radius + PenetrationLimit;
                }
        }
        float amplitude = 0; int groundNodes = 0;
        for (int i = 1; i < core.Count - 1; i++)
            if (touched[i]) { groundNodes++; amplitude = Math.Max(amplitude, max[i] - min[i]); }
        Console.WriteLine($"  2000步；后500步地面节点={groundNodes} 最大Y振幅={amplitude:G9}px 峰值穿透={peakDepth:G9}px 回退={fallbacks}");
        Check(groundNodes > 0, "松弛绳未落到地面，振幅验收不可空通过");
        Check(amplitude <= 0.02f, $"地面节点Y振幅={amplitude:G9}px 超过固定阈值0.02px");
        Near(Vector2.Distance(core.Positions[0], a), 0, 0.001f, "左固定端");
        Near(Vector2.Distance(core.Positions[^1], b), 0, 0.001f, "右固定端");
    }

    private static void FloorHorizontalSlide()
    {
        var world = new StaticWorld(Floor());
        var a = new Vector2(-80, 1.801f); var b = new Vector2(80, 1.801f);
        var core = new RopePhysicsCore(32); core.SnapTo(a, b);
        float peakDepth = AssertClear(core, world.Colliders, "floor-slide initial"), peakAnchor = 0;
        int fallbacks = 0; bool touched = false;
        for (int step = 0; step < 120; step++)
        {
            core.Step(world, a, b, 160, Settings()); Finite(core, $"floor-slide settle={step}");
            peakDepth = Math.Max(peakDepth, AssertClear(core, world.Colliders, $"floor-slide settle={step}"));
            peakAnchor = Math.Max(peakAnchor, AssertAnchors(core, a, b, $"floor-slide settle={step}"));
        }
        var baseline = core.Positions.ToArray();
        for (int step = 0; step < 480; step++)
        {
            float shift = 60f * Math.Min(step + 1, 240) / 240f;
            var movedA = a + new Vector2(shift, 0); var movedB = b + new Vector2(shift, 0);
            core.Step(world, movedA, movedB, 160, Settings()); Finite(core, $"floor-slide move={step}");
            peakDepth = Math.Max(peakDepth, AssertClear(core, world.Colliders, $"floor-slide move={step}"));
            peakAnchor = Math.Max(peakAnchor, AssertAnchors(core, movedA, movedB, $"floor-slide move={step}"));
            fallbacks += core.CollisionFallbacks;
            touched |= Enumerable.Range(1, core.Count - 2).Any(core.IsContact);
            if (step >= 420) AssertStretchBudget(core, 160, $"floor-slide tail={step}");
        }
        float sum = 0, minimum = float.PositiveInfinity;
        for (int i = 1; i < core.Count - 1; i++)
        {
            float displacement = core.Positions[i].x - baseline[i].x;
            sum += displacement; minimum = Math.Min(minimum, displacement);
            Near(core.Positions[i].y, core.Radius, PenetrationLimit, $"floor-slide 节点{i}仍贴地");
        }
        float average = sum / (core.Count - 2);
        Check(touched, "水平随动必须发生真实地面接触");
        Check(average >= 50f && minimum >= 40f, $"固定端水平移动60px后绳链未随动: 内点平均={average:G9}px 最小={minimum:G9}px");
        Console.WriteLine($"  地面两固定端240步整体水平移动60px+240步静置；内点平均X位移={average:G9}px 最小={minimum:G9}px 穿透={peakDepth:G9}px 锚误差={peakAnchor:G9}px 回退={fallbacks}");
    }

    private static void InitialPointRecovery(float embeddedDepth)
    {
        var world = new StaticWorld(Floor());
        var a = new Vector2(-40, 8); var b = new Vector2(40, 8);
        var core = new RopePhysicsCore(8); core.SnapTo(a, b);
        var points = core.Positions.ToArray(); points[3].y = -embeddedDepth; core.SetPositions(points);
        Check(PointInside(points[3], world.Colliders[0].Vertices), "初始点必须嵌入实体，而非仅重叠半径壳");
        Near(NodeDepth(points[3], world.Colliders[0], core.Radius), core.Radius + embeddedDepth, 0.0001f, "初始点独立实体深度");
        float initialDepth = PeakDepth(core, world.Colliders, out _), peak = 0, peakAnchor = 0;
        for (int step = 0; step < 120; step++)
        {
            core.Step(world, a, b, 200, Settings(gravity: 0)); Finite(core, $"initial-point depth={embeddedDepth} step={step}");
            peak = Math.Max(peak, AssertClear(core, world.Colliders, $"initial-point depth={embeddedDepth} step={step}"));
            peakAnchor = Math.Max(peakAnchor, AssertAnchors(core, a, b, $"initial-point depth={embeddedDepth} step={step}"));
        }
        Check(core.Positions[3].y >= core.Radius - PenetrationLimit, $"初始嵌点未恢复: {core.Positions[3]}");
        Console.WriteLine($"  快照单点嵌实体={embeddedDepth:G9}px；初始独立穿透={initialDepth:G9}px 首步起120步节点+段恢复峰值={peak:G9}px 锚误差={peakAnchor:G9}px；可行绳长200px");
    }

    private static void InitialSegmentRecovery(float embeddedDepth)
    {
        var collider = Box(-16, -60, 16, 0); var world = new StaticWorld(collider);
        var a = new Vector2(-140, -embeddedDepth); var b = new Vector2(140, -embeddedDepth);
        var core = new RopePhysicsCore(8); core.SnapTo(a, b);
        // 相邻中央节点位于x=-20/+20，均离实体侧壁4px；只有中央段穿实体。
        for (int i = 0; i < core.Count; i++)
            Check(NodeDepth(core.Positions[i], collider, core.Radius) <= 0, $"初始段场景节点{i}必须完全安全");
        Check(PointInside(new Vector2(0, -embeddedDepth), collider.Vertices), "中央段必须横穿实体内部");
        Check(SegmentPolygonDistance(core.Positions[3], core.Positions[4], collider.Vertices) == 0, "独立解析几何未确认中央段初始实体相交");
        // 上绕明确可行：(-140,y)->(-20,4)->(20,4)->(140,y)小于400px预算。
        var feasiblePath = new[] { a, new Vector2(-20, 4), new Vector2(20, 4), b };
        var feasible = new RopePhysicsCore(8); feasible.SetPositions(Along(feasiblePath, feasible.Count));
        Check(feasible.Length < 400, "初始段恢复场景绳长预算不足");
        AssertClear(feasible, world.Colliders, "initial-segment 可行绕行见证");
        float initialDepth = PeakDepth(core, world.Colliders, out _), peak = 0, peakAnchor = 0;
        for (int step = 0; step < 120; step++)
        {
            core.Step(world, a, b, 400, Settings(gravity: 0)); Finite(core, $"initial-segment depth={embeddedDepth} step={step}");
            peak = Math.Max(peak, AssertClear(core, world.Colliders, $"initial-segment depth={embeddedDepth} step={step}"));
            peakAnchor = Math.Max(peakAnchor, AssertAnchors(core, a, b, $"initial-segment depth={embeddedDepth} step={step}"));
        }
        Console.WriteLine($"  SnapTo中央段嵌实体={embeddedDepth:G9}px；全部初始节点安全；初始独立穿透={initialDepth:G9}px 首步起120步恢复峰值={peak:G9}px 锚误差={peakAnchor:G9}px；安全绕行见证长度={feasible.Length:G9}px<400px");
    }

    private static void WholeWallSweep()
    {
        var c = Box(-1, -100, 1, 100); var a = new Vector2(-20, 0); var b = new Vector2(20, 0);
        Check(!RopeCollisionGeometry.Contact(a, a, a, a, c, 1.8f, out _) && !RopeCollisionGeometry.Contact(b, b, b, b, c, 1.8f, out _), "整堵墙场景两端必须均在墙外");
        CheckSweep(a, a, b, b, c, 1.8f, "整堵墙点扫掠");
    }
    private static void MiddleSegmentSweep()
    {
        var c = Box(-1, -10, 1, 10);
        var oa = new Vector2(-20, 15); var ob = new Vector2(20, 15);
        var a = new Vector2(-20, 0); var b = new Vector2(20, 0);
        Check(!RopeCollisionGeometry.Sweep(oa, oa, a, a, c, 1.8f, out _, out _) && !RopeCollisionGeometry.Sweep(ob, ob, b, b, c, 1.8f, out _, out _), "两端点轨迹应完全在墙外");
        CheckSweep(oa, ob, a, b, c, 1.8f, "仅段中部横穿墙");
        Check(RopeCollisionGeometry.Contact(a, b, oa, ob, c, 1.8f, out _), "中段静态横穿漏检");
    }
    private static void TinyCorner()
    {
        var c = Box(0, 0, 10, 10);
        var a = new Vector2(-1234, 1234.001f); var b = new Vector2(9876, -9875.999f);
        var offset = new Vector2(0, 40); var oa = a + offset; var ob = b + offset;
        double cornerSum = (double)a.x + a.y;
        Check(cornerSum > 0 && cornerSum < 0.002, $"墙角相交段构造失效: x+y={cornerSum:G17}");
        Check(PointOutsideDistance(a, c.Vertices) > 1000 && PointOutsideDistance(b, c.Vertices) > 1000, "极短交段两端必须远离墙");
        Check(SegmentPolygonDistance(a, b, c.Vertices) < 1e-6, "独立解析几何必须确认真实相交，不能只用扩张壳接近代替");
        Console.WriteLine($"  墙角实体内交段约={cornerSum * Math.Sqrt(2):G9}px；全段长={Vector2.Distance(a, b):G9}px；不使用段内采样");
        Check(RopeCollisionGeometry.Contact(a, b, a, b, c, 0.5f, out _), "极短墙角交段静态漏检");
        CheckSweep(oa, ob, a, b, c, 0.5f, "极短墙角段扫掠");
    }

    private static void ContactWeight(int i, int j, Vector2 a, Vector2 b, float expectedT)
    {
        var core = new RopePhysicsCore(8);
        var points = Enumerable.Range(0, 8).Select(k => new Vector2(100 + k * 10, 100)).ToArray();
        points[i] = a; points[j] = b; core.SetPositions(points);
        var c = new RopeCollider(Vector2.zero, Vector2.zero, 1f);
        Check(RopeCollisionGeometry.Contact(a, b, a, b, c, core.Radius, out var contact), "接触权重场景必须命中");
        Near(contact.T, expectedT, 0.00001f, "接触位置T");
        var startField = typeof(RopePhysicsCore).GetField("_motionStart", BindingFlags.Instance | BindingFlags.NonPublic)!;
        Array.Copy(points, (Vector2[])startField.GetValue(core)!, points.Length);
        var resolve = typeof(RopePhysicsCore).GetMethod("ResolvePair", BindingFlags.Instance | BindingFlags.NonPublic)!;
        bool corrected = (bool)resolve.Invoke(core, new object[] { new StaticWorld(c), i, j })!;
        Check(corrected, "真实ResolvePair未施加接触修正");
        float w0 = i == 0 || i == core.Count - 1 ? 0 : 1, w1 = j == 0 || j == core.Count - 1 ? 0 : 1;
        float t = contact.T, u = 1 - t, d = w0 * u * u + w1 * t * t;
        var expectedA = contact.Normal * ((contact.Depth + 0.001f) * w0 * u / d);
        var expectedB = contact.Normal * ((contact.Depth + 0.001f) * w1 * t / d);
        Near(Vector2.Distance(core.Positions[i] - a, expectedA), 0, 0.0002f, "真实生产路径端点A加权修正");
        Near(Vector2.Distance(core.Positions[j] - b, expectedB), 0, 0.0002f, "真实生产路径端点B加权修正");
        Near(Vector2.Dot((core.Positions[i] - a) * u + (core.Positions[j] - b) * t, contact.Normal), contact.Depth + 0.001f, 0.0002f, "接触点位移");
        Console.WriteLine($"  T={t:G9} w0={w0} w1={w1} dA={core.Positions[i] - a} dB={core.Positions[j] - b}");
    }
    private static void FullChain()
    {
        var points = new[] { new Vector2(0, 0), new Vector2(10, 0), new Vector2(10, 10), new Vector2(20, 10), new Vector2(20, 20), new Vector2(30, 20), new Vector2(30, 30), new Vector2(40, 30) };
        var core = new RopePhysicsCore(points.Length); core.SetPositions(points);
        Near(core.Length, 70, 0.00001f, "真实全链长度"); Check(core.Length > Vector2.Distance(points[0], points[^1]), "不得以端点直线长度代替全链");
        Check(core.Polyline.Count == points.Length, "折线不能简化删节点");
        for (int i = 0; i < points.Length; i++) Near(Vector2.Distance(core.Positions[i], points[i]), 0, 0, $"快照弯角节点{i}");
        points[2] = new Vector2(999, 999);
        Near(Vector2.Distance(core.Positions[2], new Vector2(10, 10)), 0, 0, "快照必须复制，不能共享输入数组");
        core.Step(new StaticWorld(), core.Positions[0], core.Positions[^1], 1000, Settings(gravity: 0));
        Near(core.Length, 70, 0.00001f, "空world无重力保留全链"); Near(Vector2.Distance(core.Positions[2], new Vector2(10, 10)), 0, 0.00001f, "Step保留弯角");
    }
    private static RopeCollider Platform() => new(new[] { new Vector2(-100, 0), new Vector2(100, 0) }, true);
    private static void OneWayUp()
    {
        var c = Platform(); var a = new Vector2(-20, -10); var b = new Vector2(20, -10); var na = a + new Vector2(0, 20); var nb = b + new Vector2(0, 20);
        Check(!RopeCollisionGeometry.Sweep(a, b, na, nb, c, 1.8f, out _, out _), "OneWay从下向上不应阻挡");
        Check(!RopeCollisionGeometry.Contact(new(-20, 0), new(20, 0), a, b, c, 1.8f, out _), "OneWay下面起步中段接触不应阻挡");
    }
    private static void OneWayDown()
    {
        var c = Platform(); var a = new Vector2(-20, 10); var b = new Vector2(20, 10);
        CheckSweep(a, b, new(-20, -10), new(20, -10), c, 1.8f, "OneWay从上向下");
        var core = new RopePhysicsCore(16); core.SnapTo(new(-30, 15), new(30, 15));
        var world = new StaticWorld(c);
        for (int step = 0; step < 300; step++)
        {
            core.Step(world, new(-30, 15), new(30, 15), 100, Settings()); Finite(core, $"oneway step={step}");
            for (int i = 0; i < core.Count; i++) Check(core.Positions[i].y >= core.Radius - PenetrationLimit, $"OneWay下落穿透: step={step} node={i} pos={core.Positions[i]}");
        }
        Check(core.Positions.Min(p => p.y) <= core.Radius + 0.02f, "OneWay下落必须实际着地");
    }
    private static void Slope()
    {
        var c = new RopeCollider(new[] { new Vector2(-80, 0), new Vector2(80, 0), new Vector2(80, 100) });
        CheckSweep(new(0, 130), new(0, 130), new(0, -20), new(0, -20), c, 1.8f, "三角斜坡扫掠");
        var a = new Vector2(-110, 90); var b = new Vector2(110, 150);
        var core = new RopePhysicsCore(32); core.SnapTo(a, b); var world = new StaticWorld(c);
        float depth = 0;
        for (int step = 0; step < 400; step++) { core.Step(world, a, b, 320, Settings()); Finite(core, $"slope step={step}"); depth = Math.Max(depth, AssertClear(core, world.Colliders, $"slope step={step}")); }
        Check(Enumerable.Range(1, core.Count - 2).Any(core.IsContact), "斜坡场景必须实际接触");
        Console.WriteLine($"  斜坡400步独立几何峰值穿透={depth:G9}px");
    }
    private static void SlopeConstraintPull()
    {
        var collider = new RopeCollider(new[] { new Vector2(-200, -200), new Vector2(200, -200), new Vector2(200, 200) });
        var world = new StaticWorld(collider);
        var tangent = new Vector2(1, 1).normalized; var normal = new Vector2(-1, 1).normalized;
        var a = tangent * -60 + normal * 1.801f; var b = tangent * 60 + normal * 1.801f;
        var core = new RopePhysicsCore(24); core.SnapTo(a, b);
        float peak = AssertClear(core, world.Colliders, "slope-pull initial"), peakAnchor = 0;
        int fallbacks = 0; bool touched = false;
        for (int step = 0; step < 60; step++)
        {
            core.Step(world, a, b, 120, Settings(gravity: 0)); Finite(core, $"slope-pull settle={step}");
            peak = Math.Max(peak, AssertClear(core, world.Colliders, $"slope-pull settle={step}"));
            peakAnchor = Math.Max(peakAnchor, AssertAnchors(core, a, b, $"slope-pull settle={step}"));
        }
        var baseline = core.Positions.ToArray();
        for (int step = 0; step < 540; step++)
        {
            float shift = 60f * Math.Min(step + 1, 240) / 240f;
            var movedA = a + tangent * shift; var movedB = b + tangent * shift;
            core.Step(world, movedA, movedB, 120, Settings(gravity: 0)); Finite(core, $"slope-pull move={step}");
            peak = Math.Max(peak, AssertClear(core, world.Colliders, $"slope-pull move={step}"));
            peakAnchor = Math.Max(peakAnchor, AssertAnchors(core, movedA, movedB, $"slope-pull move={step}"));
            fallbacks += core.CollisionFallbacks;
            touched |= Enumerable.Range(1, core.Count - 2).Any(core.IsContact);
            if (step >= 480) AssertStretchBudget(core, 120, $"slope-pull tail={step}");
        }
        float sum = 0, minimum = float.PositiveInfinity;
        for (int i = 1; i < core.Count - 1; i++)
        {
            float displacement = Vector2.Dot(core.Positions[i] - baseline[i], tangent);
            sum += displacement; minimum = Math.Min(minimum, displacement);
            // 零重力没有法向载荷；允许安全脱离，不把接触约束误验收成吸附约束。
        }
        float average = sum / (core.Count - 2);
        Check(touched, "坡面约束拉动必须真实接触坡面");
        Check(average >= 50 && minimum >= 40, $"坡面接触投影锁死切向长度修正: 平均位移={average:G9}px 最小={minimum:G9}px");
        Console.WriteLine($"  45度坡面零重力，固定端切向拉动60px；内点平均切向位移={average:G9}px 最小={minimum:G9}px 穿透={peak:G9}px 锚误差={peakAnchor:G9}px 回退={fallbacks}");
    }

    private static void CircleSweep()
    {
        var c = new RopeCollider(Vector2.zero, Vector2.zero, 4);
        CheckSweep(new(-20, 0), new(-20, 0), new(20, 0), new(20, 0), c, 1.8f, "静态生物圆整圆穿越");
        CheckSweep(new(-20, 15), new(20, 15), new(-20, -15), new(20, -15), c, 1.8f, "静态生物圆段中部穿越");
    }
    private static void CircleStatic()
    {
        var c = new RopeCollider(new(0, 10), new(0, 10), 12);
        var a = new Vector2(-45, 35); var b = new Vector2(45, 35); var core = new RopePhysicsCore(24); core.SnapTo(a, b);
        var world = new StaticWorld(c); float depth = 0; bool touched = false;
        for (int step = 0; step < 400; step++)
        {
            core.Step(world, a, b, 140, Settings()); Finite(core, $"circle-static step={step}");
            depth = Math.Max(depth, AssertClear(core, world.Colliders, $"circle-static step={step}"));
            touched |= Enumerable.Range(1, core.Count - 2).Any(core.IsContact);
        }
        Check(touched, "静态生物圆场景必须实际接触"); Console.WriteLine($"  静态圆400步峰值穿透={depth:G9}px");
    }
    private static void CircleConstraintPull()
    {
        var collider = new RopeCollider(Vector2.zero, Vector2.zero, 20); var world = new StaticWorld(collider);
        const float paidOutLength = 135;
        var path = new List<Vector2> { new(-60, 0) };
        // 半圆离散折线与重新等弧长取点后的弦均留出真实半径净空。
        for (int i = 0; i <= 48; i++)
        {
            double angle = Math.PI * (1 - i / 48.0);
            path.Add(new Vector2(21.95f * (float)Math.Cos(angle), 21.95f * (float)Math.Sin(angle)));
        }
        path.Add(new Vector2(60, 0));
        var core = new RopePhysicsCore(32); core.SetPositions(Along(path.ToArray(), core.Count));
        var a = path[0]; var b = path[^1];
        foreach (float shift in new[] { 0f, 20f })
        {
            var witness = new RopePhysicsCore(core.Count);
            witness.SetPositions(Along(new[] { a + new Vector2(shift, 0), new Vector2(-8, 22), new Vector2(8, 22), b + new Vector2(shift, 0) }, witness.Count));
            AssertClear(witness, world.Colliders, $"circle-pull 平移{shift}px安全绕行见证");
            Check(witness.Length < paidOutLength, $"圆面拉动场景绳长不足: 平移={shift} 安全见证长度={witness.Length:G9}px 预算={paidOutLength}px");
        }
        float initialLength = core.Length, peak = AssertClear(core, world.Colliders, "circle-pull initial"), peakAnchor = 0;
        bool touched = false; int fallbacks = 0;
        for (int step = 0; step < 360; step++)
        {
            core.Step(world, a, b, paidOutLength, Settings()); Finite(core, $"circle-pull contract={step}");
            peak = Math.Max(peak, AssertClear(core, world.Colliders, $"circle-pull contract={step}"));
            peakAnchor = Math.Max(peakAnchor, AssertAnchors(core, a, b, $"circle-pull contract={step}"));
            touched |= Enumerable.Range(1, core.Count - 2).Any(core.IsContact);
            fallbacks += core.CollisionFallbacks;
            if (step >= 300) AssertStretchBudget(core, paidOutLength, $"circle-pull contract-tail={step}");
        }
        Check(initialLength - core.Length >= 8f, $"圆面接触下绳长未收敛: 初始={initialLength:G9}px 当前={core.Length:G9}px");
        var baseline = core.Positions.ToArray(); var contactMaterial = new HashSet<int>();
        for (int i = 0; i < core.Count - 1; i++)
            if (PointSegmentDistance(collider.Center, baseline[i], baseline[i + 1]) <= collider.CircleRadius + core.Radius + PenetrationLimit)
            {
                if (i > 0) contactMaterial.Add(i);
                if (i + 1 < core.Count - 1) contactMaterial.Add(i + 1);
            }
        Check(touched && contactMaterial.Count > 0, "圆面拉动必须先产生独立几何确认的实际接触，不能空通过");
        for (int step = 0; step < 480; step++)
        {
            // 两固定端同向移动20px；全过程锚点仍在圆的左右两侧，绕行有充足长度。
            float shift = 20f * Math.Min(step + 1, 160) / 160f;
            var movedA = a + new Vector2(shift, 0); var movedB = b + new Vector2(shift, 0);
            core.Step(world, movedA, movedB, paidOutLength, Settings()); Finite(core, $"circle-pull move={step}");
            peak = Math.Max(peak, AssertClear(core, world.Colliders, $"circle-pull move={step}"));
            peakAnchor = Math.Max(peakAnchor, AssertAnchors(core, movedA, movedB, $"circle-pull move={step}"));
            fallbacks += core.CollisionFallbacks;
            if (step >= 420) AssertStretchBudget(core, paidOutLength, $"circle-pull move-tail={step}");
        }
        float tangentSum = 0, xSum = 0;
        foreach (int i in contactMaterial)
        {
            var radial = (baseline[i] - collider.Center).normalized;
            var tangent = new Vector2(radial.y, -radial.x);
            tangentSum += Vector2.Dot(core.Positions[i] - baseline[i], tangent);
        }
        for (int i = 1; i < core.Count - 1; i++) xSum += core.Positions[i].x - baseline[i].x;
        float tangentAverage = tangentSum / contactMaterial.Count, xAverage = xSum / (core.Count - 2);
        Check(tangentAverage >= 2f, $"圆面接触材料点未被约束带动滑动: 平均切向位移={tangentAverage:G9}px 接触材料点={contactMaterial.Count}");
        Check(xAverage >= 8f, $"圆面固定端同移20px后整链近似冻结: 内点平均X位移={xAverage:G9}px");
        Console.WriteLine($"  静态圆r=20px，初始上绕长度={initialLength:G9}px 收敛目标135px后固定端同移20px；接触材料平均切向={tangentAverage:G9}px 内点平均X={xAverage:G9}px 穿透={peak:G9}px 锚误差={peakAnchor:G9}px 回退={fallbacks}");
    }

    private static void CircleMovingStartOverlap()
    {
        var world = new MovingCircleWorld(new(0, 0), new(0, 12), 8);
        var a = new Vector2(-45, 6); var b = new Vector2(45, 6);
        var core = new RopePhysicsCore(24); core.SnapTo(a, b);
        float initialDepth = PeakDepth(core, new[] { world.Collider }, out _);
        Check(initialDepth >= 3.7f, $"运动圆起点必须已经与初始绳实体重叠: 独立穿透={initialDepth:G9}px");
        Check(NodeDepth(a, world.Collider, core.Radius) <= 0 && NodeDepth(b, world.Collider, core.Radius) <= 0, "运动圆重叠场景锚点必须安全");
        var baseline = core.Positions.ToArray();
        core.Step(world, a, b, 180, Settings(gravity: 0)); Finite(core, "circle-moving-start-overlap");
        float peak = AssertClear(core, new[] { world.Collider }, "circle-moving-start-overlap 首步恢复");
        float peakAnchor = AssertAnchors(core, a, b, "circle-moving-start-overlap 首步恢复");
        Check(world.Begins == core.SubstepsUsed && world.Freezes == core.SubstepsUsed, "重叠起步运动圆每子步必须更新并冻结运动");
        float maxY = core.Positions.Max(p => p.y), displacement = 0;
        for (int i = 1; i < core.Count - 1; i++) displacement = Math.Max(displacement, Vector2.Distance(core.Positions[i], baseline[i]));
        Check(maxY >= 21.8f - PenetrationLimit && displacement >= 8f, $"起点重叠的运动圆未推动上方绳链: maxY={maxY:G9}px 内点最大位移={displacement:G9}px");
        var stopped = new StaticWorld(new RopeCollider(new(0, 12), new(0, 12), 8));
        for (int step = 0; step < 120; step++)
        {
            core.Step(stopped, a, b, 180, Settings(gravity: 0)); Finite(core, $"circle-moving-start-overlap stopped={step}");
            peak = Math.Max(peak, AssertClear(core, stopped.Colliders, $"circle-moving-start-overlap stopped={step}"));
            peakAnchor = Math.Max(peakAnchor, AssertAnchors(core, a, b, $"circle-moving-start-overlap stopped={step}"));
        }
        Console.WriteLine($"  运动圆r=8px从(0,0)到(0,12)，初始绳y=6实体重叠={initialDepth:G9}px；首步最大Y={maxY:G9}px 内点最大位移={displacement:G9}px 首步+120静置步峰值穿透={peak:G9}px 锚误差={peakAnchor:G9}px；可行绳长180px");
    }

    private static void CircleMovingSweep()
    {
        var c = new RopeCollider(new(0, 15), new(0, -15), 4);
        var a = new Vector2(-20, 0); var b = new Vector2(20, 0);
        Check(RopeCollisionGeometry.Distance(a, b, c, out _, out _, out _) > 1.8f, "运动圆当前位置必须已经越过静止绳");
        CheckSweep(a, b, a, b, c, 1.8f, "运动圆穿越静止中段");
    }
    private static void CircleMovingCore()
    {
        var world = new MovingCircleWorld(new(0, -15), new(0, 15), 4);
        var a = new Vector2(-30, 0); var b = new Vector2(30, 0); var core = new RopePhysicsCore(24); core.SnapTo(a, b);
        core.Step(world, a, b, 150, Settings(gravity: 0)); Finite(core, "circle-moving");
        float depth = AssertClear(core, new[] { world.Collider }, "circle-moving final");
        Check(core.Positions.Max(p => p.y) >= 20.8f - PenetrationLimit, $"运动圆从y=-15到15穿过绳后未推动绳: maxY={core.Positions.Max(p => p.y):G9}");
        Check(world.Begins == core.SubstepsUsed && world.Freezes == core.SubstepsUsed, "运动world每子步必须更新并冻结运动");
        Console.WriteLine($"  运动圆核心: 最大Y={core.Positions.Max(p => p.y):G9} 穿透={depth:G9} substeps={core.SubstepsUsed} fallback={core.CollisionFallbacks}");
    }
    private static void Determinism()
    {
        Vector2[] Run()
        {
            var core = new RopePhysicsCore(24); var a = new Vector2(-60, 30); var b = new Vector2(60, 30); core.SnapTo(a, b); var world = new StaticWorld(Floor(), new RopeCollider(new(5, 7), new(5, 7), 5));
            for (int i = 0; i < 250; i++) { core.Step(world, a, b, 200, Settings()); Finite(core, $"determinism step={i}"); AssertClear(core, world.Colliders, $"determinism step={i}"); }
            return core.Positions.ToArray();
        }
        var baseline = Run(); ulong hash = Hash(baseline);
        for (int run = 1; run < 3; run++)
        {
            var next = Run();
            for (int i = 0; i < baseline.Length; i++)
                Check(BitConverter.SingleToInt32Bits(baseline[i].x) == BitConverter.SingleToInt32Bits(next[i].x) && BitConverter.SingleToInt32Bits(baseline[i].y) == BitConverter.SingleToInt32Bits(next[i].y), $"重跑{run + 1}节点{i}不确定: {baseline[i]} != {next[i]}");
            Check(hash == Hash(next), "逐位确定性hash不一致");
        }
        Console.WriteLine($"  三次重跑250步逐位一致 hash={hash:X16}");
    }
    private static ulong Hash(Vector2[] points)
    {
        ulong result = 14695981039346656037UL;
        foreach (var p in points) { result = unchecked((result ^ (uint)BitConverter.SingleToInt32Bits(p.x)) * 1099511628211UL); result = unchecked((result ^ (uint)BitConverter.SingleToInt32Bits(p.y)) * 1099511628211UL); }
        return result;
    }
    private static void LongRope()
    {
        var world = new StaticWorld(Floor(), Box(-20, 0, 20, 80));
        var path = new[] { new Vector2(-130, 60), new Vector2(-30, 92), new Vector2(30, 92), new Vector2(130, 60) };
        var core = new RopePhysicsCore(96); core.SetPositions(Along(path, core.Count)); var a = path[0]; var b = path[^1];
        float peak = AssertClear(core, world.Colliders, "long initial"), tailStretch = 0, peakAnchor = 0;
        int fallbacks = 0; bool touched = false;
        for (int step = 0; step < 1200; step++)
        {
            core.Step(world, a, b, 480, Settings()); Finite(core, $"long step={step}");
            peak = Math.Max(peak, AssertClear(core, world.Colliders, $"long step={step}"));
            peakAnchor = Math.Max(peakAnchor, AssertAnchors(core, a, b, $"long step={step}"));
            fallbacks += core.CollisionFallbacks; touched |= Enumerable.Range(1, core.Count - 2).Any(core.IsContact);
            if (step >= 600)
            {
                tailStretch = Math.Max(tailStretch, AssertStretchBudget(core, 480, $"long 最后600步 step={step}"));
            }
        }
        Check(touched, "长绳角点场景必须实际接触");
        Console.WriteLine($"  长绳96节点1200步（前600步收敛+后600步严格验收）全节点+全段峰值穿透={peak:G9}px length={core.Length:G9}px 最后600步累计段长残差峰值={tailStretch:G9}px<=5px 锚误差峰值={peakAnchor:G9}px<=0.02px fallback={fallbacks}");
    }
    private static Vector2[] Along(Vector2[] path, int count)
    {
        var lengths = new float[path.Length];
        for (int i = 1; i < path.Length; i++) lengths[i] = lengths[i - 1] + Vector2.Distance(path[i - 1], path[i]);
        var result = new Vector2[count];
        for (int i = 0; i < count; i++)
        {
            float distance = lengths[^1] * i / (count - 1); int k = 1;
            while (k < path.Length - 1 && distance > lengths[k]) k++;
            result[i] = path[k - 1] + (path[k] - path[k - 1]) * ((distance - lengths[k - 1]) / (lengths[k] - lengths[k - 1]));
        }
        return result;
    }
    private static void SegmentDisabled()
    {
        var c = Box(-1, -1, 1, 1); var world = new StaticWorld(c);
        var points = new[] { new Vector2(-30, 5), new Vector2(-20, 5), new Vector2(-20, 0), new Vector2(20, 0), new Vector2(20, 5), new Vector2(25, 5), new Vector2(30, 5), new Vector2(35, 5) };
        var off = new RopePhysicsCore(8); off.SetPositions(points); var on = new RopePhysicsCore(8); on.SetPositions(points);
        off.Step(world, points[0], points[^1], 1000, Settings(false, 0)); on.Step(world, points[0], points[^1], 1000, Settings(true, 0));
        Finite(off, "segments=false"); Finite(on, "segments=true");
        for (int i = 0; i < off.Count; i++) Check(NodeDepth(off.Positions[i], c, off.Radius) <= PenetrationLimit, $"对照组节点{i}本身不应穿墙");
        float disabledDepth = PeakDepth(off, new[] { c }, out string where);
        Check(disabledDepth > PenetrationLimit, "禁用段碰撞的对照应显示两端安全但中段横穿");
        float enabledDepth = AssertClear(on, new[] { c }, "segments=true");
        Console.WriteLine($"  段碰撞关闭真实穿透={disabledDepth:G9}px ({where}) 开启穿透={enabledDepth:G9}px；关闭诊断={off.MaximumPenetration:G9}");
    }

    private static void InitialShortIntersectionWitness()
    {
        var collider = Box(0, 0, 3, 20);
        var a = new Vector2(-3, 15); var b = new Vector2(300, 15);
        Check(SegmentPolygonDistance(a, b, collider.Vertices) == 0, "独立几何应确认短段交墙");
        Check(RopeCollisionGeometry.Contact(a, b, a, b, collider, 1.8f, out var contact), "起点已交墙必须产生接触");
        var witness = a + (b - a) * contact.T;
        Check(contact.Depth > 1.8f && PointInside(witness, collider.Vertices),
            $"接触必须落在真实交段，而不是远离实体的全段中点：T={contact.T} witness={witness} depth={contact.Depth}");
    }

    private static void RotatingHullClear()
    {
        var oldA = new Vector2(-10, 0); var oldB = new Vector2(10, 0);
        var a = new Vector2(0, -10); var b = new Vector2(0, 10);
        // 线性旋转扫过第一/第三象限，四端点凸包却包含第二/第四象限。
        foreach (var collider in new[] { new RopeCollider(new(-3, 3), new(-3, 3), 0.5f), Box(-3.2f, 2.8f, -2.8f, 3.2f) })
            Check(!RopeCollisionGeometry.Sweep(oldA, oldB, a, b, collider, 1.8f, out _, out _),
                "时间细分应排除空白凸包区域的假扫掠接触");
    }

    private static void SnapshotValidation()
    {
        var snapshot = new RopeSyncSnapshot
        {
            State = (byte)RopeTetherState.Flying, AnchorKind = (byte)RopeAnchorKind.None,
            RoomIndex = 7, Origin = new(1, 2), AttachPos = Vector2.zero,
            ParticlePositions = Enumerable.Repeat(new Vector2(1, 2), 8).ToArray(),
            PaidOutLength = 20f, ReelProgress = 1f
        };
        Check(snapshot.IsValidForRoom(7), "正常活动快照应被接受");
        Check(!snapshot.IsValidForRoom(8), "旧房间快照必须被拒绝");
        var bad = snapshot; bad.Origin.x = float.NaN;
        Check(!bad.IsValidForRoom(7), "NaN起点必须在懒创建之前拒绝");
        bad = snapshot; bad.ParticlePositions = snapshot.ParticlePositions.ToArray(); bad.ParticlePositions[2].y = float.PositiveInfinity;
        Check(!bad.IsValidForRoom(7), "无限粒子必须拒绝");
        bad = snapshot; bad.PaidOutLength = -1;
        Check(!bad.IsValidForRoom(7), "负绳长必须拒绝");
        bad = snapshot; bad.ReelProgress = 2;
        Check(!bad.IsValidForRoom(7), "越界进度必须拒绝");
        bad = snapshot; bad.State = 255;
        Check(!bad.IsValidForRoom(7), "未知状态必须拒绝");
        bad = snapshot; bad.AnchorKind = 255;
        Check(!bad.IsValidForRoom(7), "未知附着类型必须拒绝");
        foreach (int count in new[] { 0, 7, 129 })
        {
            bad = snapshot; bad.ParticlePositions = new Vector2[count];
            Check(!bad.IsValidForRoom(7), $"活动快照节点数{count}必须拒绝");
        }
        snapshot.State = (byte)RopeTetherState.Returned; snapshot.ParticlePositions = Array.Empty<Vector2>();
        Check(snapshot.IsValidForRoom(7), "本房间空数组终态必须能清理");
        Check(!snapshot.IsValidForRoom(8), "旧房间终态不得清理新房间绳索");
    }

    private static void RigidTautStatic()
    {
        var a = new Vector2(-95, 50); var b = new Vector2(95, 50);
        var core = new RopePhysicsCore(96); core.SnapTo(a, b);
        var baseline = core.Positions.ToArray(); var settings = Settings(gravity: 0); settings.Compliance = 0;
        for (int step = 0; step < 300; step++)
        {
            core.Step(new StaticWorld(), a, b, 190, settings); Finite(core, $"rigid-taut {step}");
            AssertAnchors(core, a, b, $"rigid-taut {step}");
            for (int i = 0; i < core.Count; i++) Near(Vector2.Distance(core.Positions[i], baseline[i]), 0, 0.02f, $"刚性绷直静态节点{i}");
        }
    }

    private static void InfeasibleLengthDiagnostics()
    {
        var a = new Vector2(-50, 50); var b = new Vector2(50, 50);
        var core = new RopePhysicsCore(32); core.SnapTo(a, b);
        var settings = Settings(gravity: 0); settings.Compliance = 0;
        for (int step = 0; step < 100; step++)
        {
            core.Step(new StaticWorld(), a, b, 80, settings); Finite(core, $"infeasible {step}");
            AssertAnchors(core, a, b, $"infeasible {step}");
            Check(core.MaximumStretch >= 19.99f, "锚点相距100、只放80的不可行长度必须暴露残差，不能伪造满足");
            Check(core.Length < 120, $"不可行刚性绳不能爆炸：length={core.Length}");
        }
    }

    private static float AssertAnchors(RopePhysicsCore core, Vector2 a, Vector2 b, string label)
    {
        float actual = Math.Max(Vector2.Distance(core.Positions[0], a), Vector2.Distance(core.Positions[^1], b));
        Check(float.IsFinite(actual) && actual <= PenetrationLimit, $"{label}: 实际固定锚点误差={actual:G9}px > {PenetrationLimit}px; 左={core.Positions[0]} 目标={a}; 右={core.Positions[^1]} 目标={b}; 生产AnchorError={core.AnchorError:G9}px");
        Check(float.IsFinite(core.AnchorError) && core.AnchorError <= PenetrationLimit, $"{label}: 生产AnchorError={core.AnchorError:G9}px 超阈值；实际={actual:G9}px");
        return actual;
    }

    private static float AssertStretchBudget(RopePhysicsCore core, float paidOutLength, string label)
    {
        double rest = paidOutLength / (core.Count - 1.0), actual = 0;
        for (int i = 0; i < core.Count - 1; i++) actual += Math.Max(0, Math.Sqrt(Squared(core.Positions[i], core.Positions[i + 1])) - rest);
        Check(double.IsFinite(actual) && actual <= StretchResidualBudget, $"{label}: 独立累计正段长残差={actual:G9}px > {StretchResidualBudget}px；Length={core.Length:G9}px 放出长度={paidOutLength:G9}px；不得以全链长度小于预算掩盖局部长段拉伸");
        Check(float.IsFinite(core.MaximumStretch) && core.MaximumStretch <= StretchResidualBudget, $"{label}: 生产MaximumStretch={core.MaximumStretch:G9}px > {StretchResidualBudget}px；独立累计={actual:G9}px");
        Near(core.MaximumStretch, (float)actual, 0.002f, $"{label}累计段长残差诊断与独立计算一致");
        return Math.Max((float)actual, core.MaximumStretch);
    }

    // 独立双精度几何验收：解析线段距离/相交，不调用生产Contact，也不沿绳采样。
    private static float AssertClear(RopePhysicsCore core, IEnumerable<RopeCollider> colliders, string label)
    {
        float depth = PeakDepth(core, colliders, out string where);
        Check(depth <= PenetrationLimit, $"{label}: 独立几何穿透={depth:G9}px > {PenetrationLimit}px; {where}; 生产MaximumPenetration={core.MaximumPenetration:G9}");
        Check(core.MaximumPenetration <= PenetrationLimit, $"{label}: 生产MaximumPenetration={core.MaximumPenetration:G9}px 超阈值；独立={depth:G9}px");
        return depth;
    }
    private static float PeakDepth(RopePhysicsCore core, IEnumerable<RopeCollider> colliders, out string where)
    {
        float peak = 0; where = "无穿透";
        foreach (var c in colliders)
        {
            for (int i = 0; i < core.Count; i++)
            {
                float depth = NodeDepth(core.Positions[i], c, core.Radius);
                if (depth > peak) { peak = depth; where = $"node={i} p={core.Positions[i]}"; }
            }
            for (int i = 0; i < core.Count - 1; i++)
            {
                float depth = (float)(core.Radius - (c.CircleRadius > 0 ? PointSegmentDistance(c.Center, core.Positions[i], core.Positions[i + 1]) - c.CircleRadius : SegmentPolygonDistance(core.Positions[i], core.Positions[i + 1], c.Vertices)));
                if (depth > peak) { peak = depth; where = $"segment={i}->{i + 1} a={core.Positions[i]} b={core.Positions[i + 1]}"; }
            }
        }
        return Math.Max(0, peak);
    }
    private static float NodeDepth(Vector2 p, RopeCollider c, float radius)
    {
        if (c.CircleRadius > 0) return (float)(radius + c.CircleRadius - Math.Sqrt(Squared(p, c.Center)));
        double distance = PointOutsideDistance(p, c.Vertices);
        return (float)(radius + (PointInside(p, c.Vertices) ? distance : -distance));
    }
    private static double Squared(Vector2 a, Vector2 b) { double x = (double)a.x - b.x, y = (double)a.y - b.y; return x * x + y * y; }
    private static double PointSegmentDistance(Vector2 p, Vector2 a, Vector2 b)
    {
        double dx = (double)b.x - a.x, dy = (double)b.y - a.y, dd = dx * dx + dy * dy;
        double t = dd == 0 ? 0 : Math.Clamp((((double)p.x - a.x) * dx + ((double)p.y - a.y) * dy) / dd, 0, 1);
        double x = p.x - ((double)a.x + dx * t), y = p.y - ((double)a.y + dy * t); return Math.Sqrt(x * x + y * y);
    }
    private static double Cross(Vector2 a, Vector2 b, Vector2 p) => ((double)b.x - a.x) * ((double)p.y - a.y) - ((double)b.y - a.y) * ((double)p.x - a.x);
    private static bool PointInside(Vector2 p, Vector2[] vertices)
    {
        if (vertices.Length < 3) return false;
        for (int i = 0; i < vertices.Length; i++) if (Cross(vertices[i], vertices[(i + 1) % vertices.Length], p) < 0) return false;
        return true;
    }
    private static double PointOutsideDistance(Vector2 p, Vector2[] vertices)
    {
        double result = double.PositiveInfinity; int edges = vertices.Length == 2 ? 1 : vertices.Length;
        for (int i = 0; i < edges; i++) result = Math.Min(result, PointSegmentDistance(p, vertices[i], vertices[(i + 1) % vertices.Length]));
        return result;
    }
    private static bool Intersects(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
    {
        double aa = Cross(a, b, c), ab = Cross(a, b, d), ba = Cross(c, d, a), bb = Cross(c, d, b);
        return Math.Min(aa, ab) <= 0 && Math.Max(aa, ab) >= 0 && Math.Min(ba, bb) <= 0 && Math.Max(ba, bb) >= 0 &&
            Math.Max(Math.Min(a.x, b.x), Math.Min(c.x, d.x)) <= Math.Min(Math.Max(a.x, b.x), Math.Max(c.x, d.x)) &&
            Math.Max(Math.Min(a.y, b.y), Math.Min(c.y, d.y)) <= Math.Min(Math.Max(a.y, b.y), Math.Max(c.y, d.y));
    }
    private static double SegmentPolygonDistance(Vector2 a, Vector2 b, Vector2[] vertices)
    {
        if (PointInside(a, vertices) || PointInside(b, vertices)) return 0;
        double result = double.PositiveInfinity; int edges = vertices.Length == 2 ? 1 : vertices.Length;
        for (int i = 0; i < edges; i++)
        {
            var c = vertices[i]; var d = vertices[(i + 1) % vertices.Length];
            if (Intersects(a, b, c, d)) return 0;
            result = Math.Min(result, Math.Min(Math.Min(PointSegmentDistance(a, c, d), PointSegmentDistance(b, c, d)), Math.Min(PointSegmentDistance(c, a, b), PointSegmentDistance(d, a, b))));
        }
        return result;
    }
    private sealed class TestFailure(string message) : Exception(message);
    private sealed class StaticWorld(params RopeCollider[] colliders) : IRopeCollisionWorld, IRopeWorldState
    {
        public long GeometryVersion { get; set; }
        public bool HasDynamicColliders => Colliders.Any(c => c.CircleRadius > 0f);
        internal RopeCollider[] Colliders { get; } = colliders;
        public void Query(Vector2 min, Vector2 max, List<RopeCollider> result)
        {
            foreach (var c in Colliders) if (c.Max.x >= min.x && c.Min.x <= max.x && c.Max.y >= min.y && c.Min.y <= max.y) result.Add(c);
        }
        public void BeginSubstep(float from, float to) { }
        public void FreezeMotion() { }
    }
    private sealed class MovingCircleWorld(Vector2 start, Vector2 end, float radius) : IRopeCollisionWorld
    {
        internal RopeCollider Collider { get; } = new(start, start, radius);
        internal int Begins, Freezes;
        public void Query(Vector2 min, Vector2 max, List<RopeCollider> result)
        {
            var c = Collider;
            if (c.Max.x >= min.x && c.Min.x <= max.x && c.Max.y >= min.y && c.Min.y <= max.y) result.Add(c);
        }
        public void BeginSubstep(float from, float to)
        {
            Begins++; Collider.PreviousCenter = start + (end - start) * from; Collider.Center = start + (end - start) * to; Bounds();
        }
        public void FreezeMotion() { Freezes++; Collider.PreviousCenter = Collider.Center; Bounds(); }
        private void Bounds()
        {
            var extent = new Vector2(radius, radius); Collider.Min = Vector2.Min(Collider.Center, Collider.PreviousCenter) - extent; Collider.Max = Vector2.Max(Collider.Center, Collider.PreviousCenter) + extent;
        }
    }
}
