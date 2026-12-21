using System;
using System.Collections.Generic;
using Tuanzi.RopeSpear;
using UnityEngine;

internal static class RopeRouteRoomTests
{
    internal static IEnumerable<(string Name, Action Run)> Cases
    {
        get
        {
            yield return ("route-room-solid-unwind-rewind", SolidUnwindRewind);
            yield return ("route-room-four-slopes-clearance", FourSlopesClearance);
            yield return ("route-room-floor-creature-ignored", FloorCreatureIgnored);
            yield return ("route-room-no-creature-scan", NoCreatureScan);
            yield return ("route-room-next-tick-insert-revokes", NextTickInsertRevokes);
            yield return ("route-room-next-tick-remove-unwinds", NextTickRemoveUnwinds);
            yield return ("route-room-terrain-config-revalidates", TerrainConfigRevalidates);
            yield return ("route-room-slopes-config-revalidates", SlopesConfigRevalidates);
            yield return ("route-room-ignored-config-keeps-certificate", IgnoredConfigKeepsCertificate);
            yield return ("route-room-idle-query-and-tile-cost", IdleQueryAndTileCost);
        }
    }

    private static RopeRouteSettings Settings(float radius = 1f) => new()
    {
        Radius = radius, MaxNodes = 128, MaxOperations = 1024, MaxColliderTests = 8192
    };

    private static RoomRopeCollisionWorld World(Room room, RopeTetherConfig config)
    {
        var world = new RoomRopeCollisionWorld(room);
        world.BeginRouteFrame(config);
        return world;
    }

    private static Vector2[] SolidPolygon() => new[]
    {
        new Vector2(60, 60), new Vector2(80, 60), new Vector2(80, 80), new Vector2(60, 80)
    };

    private static Vector2[] UpperSeed() => new[]
    {
        new Vector2(40, 50), new Vector2(58.8f, 81.2f), new Vector2(81.2f, 81.2f), new Vector2(100, 50)
    };

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("RopeRouteRoomTests：" + message);
    }

    private static bool Same(Vector2 a, Vector2 b) => a.x == b.x && a.y == b.y;

    private static Vector2[] Copy(IReadOnlyList<Vector2> path)
    {
        var result = new Vector2[path.Count];
        for (int i = 0; i < result.Length; i++) result[i] = path[i];
        return result;
    }

    private static void Success(RopeRouteCore core, RoomRopeCollisionWorld world, Vector2 a, Vector2 b,
        RopeRouteSettings settings, string label, params Vector2[][] polygons)
    {
        long queries = world.QueryCalls;
        Check(core.Step(world, a, b, settings), label + " 被拒绝，原因=" + core.Failure);
        Check(core.IsValid && core.Failure == RopeRouteFailure.None, label + " 成功状态错误");
        Check(core.Count >= 2 && core.Count <= 128 && core.Count == core.Path.Count, label + " 节点数错误");
        Check(Same(core.Path[0], a) && Same(core.Path[core.Count - 1], b), label + " 未精确提交端点");
        Check(world.QueryCalls - queries == core.WorldQueries, label + " 实际Query与核心计数不符");
        Check(core.WorldQueries <= settings.MaxOperations && core.ColliderTests <= settings.MaxColliderTests,
            label + " 超出默认操作/碰撞预算");
        AssertClear(core.Path, settings.Radius, label, polygons);
        double length = 0;
        for (int i = 1; i < core.Count; i++) length += Distance(core.Path[i - 1], core.Path[i]);
        Check(float.IsFinite(core.Length) && Math.Abs(core.Length - length) <= 0.002, label + " 折线长度不符");
    }

    private static void Rejected(RopeRouteCore core, RoomRopeCollisionWorld world, Vector2 a, Vector2 b,
        RopeRouteFailure expected, string label)
    {
        var before = Copy(core.Path);
        float length = core.Length;
        long queries = world.QueryCalls;
        Check(!core.Step(world, a, b, Settings()), label + " 不应发布新路线");
        Check(!core.IsValid && !core.IsSleeping && core.Failure == expected,
            label + " 未撤销认证或失败原因错误，实际=" + core.Failure);
        Check(core.Count == before.Length && core.Length.Equals(length), label + " 改变已提交节点数/长度");
        for (int i = 0; i < before.Length; i++) Check(Same(core.Path[i], before[i]), label + " 改变已提交节点" + i);
        Check(core.WorldQueries > 0 && world.QueryCalls - queries == core.WorldQueries,
            label + " 未重验或Query计数不符");
        Check(core.WorldQueries <= 1024 && core.ColliderTests <= 8192, label + " 超出默认预算");
    }

    private static void SolidUnwindRewind()
    {
        var room = new Room(10, 10);
        room.SetTile(3, 3, Room.Tile.TerrainType.Solid);
        var config = new RopeTetherConfig();
        var world = World(room, config);
        var polygon = SolidPolygon();
        var seed = UpperSeed();
        var core = new RopeRouteCore(); core.SetPath(seed);
        var a = seed[0]; var b = seed[seed.Length - 1];
        Success(core, world, a, b, Settings(), "Room实心格上绕", polygon);
        Check(core.Count >= 4, "实心格上绕被直线穿墙替代");
        double initial = AngleSum(core.Path, new Vector2(70, 70)), expected = initial;
        var trajectory = new List<Vector2> { b };
        AppendLine(trajectory, new Vector2(100, 100), 30);
        AppendLine(trajectory, new Vector2(40, 100), 40);
        AppendLine(trajectory, new Vector2(40, 55), 30);
        for (int i = 1; i < trajectory.Count; i++) Advance(trajectory[i], "实心格解绕 " + i);
        Check(core.Count == 2, "同侧空域未解除实心格绕行");
        for (int i = trajectory.Count - 2; i >= 0; i--) Advance(trajectory[i], "实心格反向缠绕 " + i);
        Check(core.Count >= 4 && Math.Abs(expected - initial) < 0.004, "反向轨迹未恢复实心格绕行历史");

        void Advance(Vector2 next, string label)
        {
            AssertClear(new[] { b, next }, 1, label + " 端点轨迹", polygon);
            expected += AngleDelta(b, next, new Vector2(70, 70));
            room.game.clock++;
            world.BeginRouteFrame(config);
            Success(core, world, a, next, Settings(), label, polygon);
            Check(Math.Abs(AngleSum(core.Path, new Vector2(70, 70)) - expected) < 0.004,
                label + " 独立连续绕数历史改变");
            b = next;
        }
    }

    private static void FourSlopesClearance()
    {
        var directions = new[] { Room.SlopeDirection.UpLeft, Room.SlopeDirection.UpRight,
            Room.SlopeDirection.DownLeft, Room.SlopeDirection.DownRight };
        for (int variant = 0; variant < directions.Length; variant++)
        {
            var room = new Room(10, 10);
            room.SetTile(3, 3, Room.Tile.TerrainType.Slope, directions[variant]);
            var config = new RopeTetherConfig();
            var world = World(room, config);
            // 独立指定实体三角形，并镜像净空路线；不从生产Collider导出验收形状。
            var triangle = new[] { Transform(new Vector2(60, 60)), Transform(new Vector2(80, 60)),
                Transform(new Vector2(80, 80)) };
            var a = Transform(new Vector2(65, 67.2f)); var b = Transform(new Vector2(75, 77.2f));
            var core = new RopeRouteCore(); core.Reset(a, b);
            Success(core, world, a, b, Settings(), "坡面空白半格 " + directions[variant], triangle);
            Check(core.Count == 2, "坡面空白半格被整格矩形封堵");
            for (int i = 0; i < 64; i++)
            {
                float shift = (float)Math.Sin(i * 0.1) * 0.5f;
                var nextA = Transform(new Vector2(65 + shift, 67.2f + shift));
                var nextB = Transform(new Vector2(75 + shift, 77.2f + shift));
                room.game.clock++;
                world.BeginRouteFrame(config);
                Success(core, world, nextA, nextB, Settings(), "坡面切向移动 " + directions[variant], triangle);
                Check(core.Count == 2, "坡面切向净空移动制造多余节点");
            }
            var seed = new[] { Transform(new Vector2(40, 70)), Transform(new Vector2(58, 82)),
                Transform(new Vector2(82, 82)), Transform(new Vector2(100, 70)) };
            core.SetPath(seed);
            Success(core, world, seed[0], seed[seed.Length - 1], Settings(), "坡面上绕 " + directions[variant], triangle);
            Check(core.Count > 2, "横穿坡面实体的直连被误认证");

            Vector2 Transform(Vector2 point) => new(
                variant == 1 || variant == 3 ? 140 - point.x : point.x,
                variant == 2 || variant == 3 ? 140 - point.y : point.y);
        }
    }

    private static void FloorCreatureIgnored()
    {
        var room = new Room(10, 10);
        room.SetTile(3, 3, Room.Tile.TerrainType.Floor);
        var creature = new Creature(new BodyChunk(new Vector2(70, 75), 8, new Vector2(70, 65))) { room = room };
        room.physicalObjects[0].Add(creature);
        var config = new RopeTetherConfig { CollisionLevel = 1, CreatureCollision = true };
        var world = new RoomRopeCollisionWorld(room);
        var a = new Vector2(70, 50); var b = new Vector2(70, 100);
        world.BeginFrame(config, null, null, null);
        var legacyShapes = new List<RopeCollider>();
        world.Query(new Vector2(60, 50), new Vector2(80, 100), legacyShapes);
        Check(world.HasDynamicColliders && legacyShapes.Exists(c => c.OneWay)
            && legacyShapes.Exists(c => c.CircleRadius > 0), "旧入口未保持Floor和生物语义");
        var core = new RopeRouteCore(); core.Reset(a, b);
        Check(!core.Step(world, a, b, Settings()) && core.Failure == RopeRouteFailure.UnsupportedCollider,
            "旧入口的动态圆必须被新核心显式拒绝");

        world.BeginRouteFrame(config);
        Check(!world.HasDynamicColliders, "新入口保留了旧入口动态圆计数");
        var shapes = new List<RopeCollider>();
        world.Query(new Vector2(60, 50), new Vector2(80, 100), shapes);
        Check(shapes.Count == 0, "新入口返回了Floor或生物");
        Success(core, world, a, b, Settings(), "Floor及生物所在位置直穿");
        Check(core.Count == 2, "忽略Floor和生物时不应制造绕点");
        // 桩的Air只表示地形为空，未模拟horizontalBeam/verticalBeam标志，不能冒充实机梁杆测试。
        a = new Vector2(85, 50); b = new Vector2(85, 100);
        Success(core, world, a, b, Settings(), "邻近Air格保持直连（梁杆标志未模拟）");
    }

    private static void NoCreatureScan()
    {
        var room = new Room(6, 6);
        // 扫描哨兵：若新入口枚举物理层或读取身体块，此离线用例立即失败。
        room.physicalObjects[0].Add(new Creature { room = room, bodyChunks = null! });
        room.physicalObjects[1] = null!;
        var world = World(room, new RopeTetherConfig { CreatureCollision = true });
        var a = new Vector2(30, 30); var b = new Vector2(90, 30);
        var core = new RopeRouteCore(); core.Reset(a, b);
        Success(core, world, a, b, Settings(), "新入口不扫描生物哨兵");
        Check(!world.HasDynamicColliders, "不扫描生物入口声明了动态形状");
    }

    private static void NextTickInsertRevokes()
    {
        var room = new Room(10, 10);
        var config = new RopeTetherConfig();
        var world = World(room, config);
        var a = new Vector2(40, 70); var b = new Vector2(100, 70);
        var core = new RopeRouteCore(); core.Reset(a, b);
        Success(core, world, a, b, Settings(), "插地形前认证");
        Success(core, world, a, b, Settings(), "插地形前休眠");
        Check(core.IsSleeping && core.WorldQueries == 0, "插地形前未复用静止认证");
        long version = world.GeometryVersion;
        room.SetTile(3, 3, Room.Tile.TerrainType.Solid);
        room.game.clock++;
        world.BeginRouteFrame(config);
        Rejected(core, world, a, b, RopeRouteFailure.GeometryChanged, "下tick插实体撤销证书");
        Check(world.GeometryVersion != version, "下tick插实体未改变几何版本");
        Rejected(core, world, a, b, RopeRouteFailure.InvalidSeed, "拒绝后的同tick不可重新静止获证");
        room.SetTile(3, 3, Room.Tile.TerrainType.Air);
        room.game.clock++;
        world.BeginRouteFrame(config);
        Success(core, world, a, b, Settings(), "移除插入实体后重新验收");
    }

    private static void NextTickRemoveUnwinds()
    {
        var room = new Room(10, 10);
        room.SetTile(3, 3, Room.Tile.TerrainType.Solid);
        var config = new RopeTetherConfig();
        var world = World(room, config);
        var seed = UpperSeed();
        var core = new RopeRouteCore(); core.SetPath(seed);
        var a = seed[0]; var b = seed[seed.Length - 1];
        Success(core, world, a, b, Settings(), "移除前上绕", SolidPolygon());
        Success(core, world, a, b, Settings(), "移除前休眠", SolidPolygon());
        long version = world.GeometryVersion;
        room.SetTile(3, 3, Room.Tile.TerrainType.Air);
        room.game.clock++;
        world.BeginRouteFrame(config);
        Success(core, world, a, b, Settings(), "下tick移除障碍重验解绕");
        Check(world.GeometryVersion != version && !core.IsSleeping && core.WorldQueries > 0 && core.Count == 2,
            "删除障碍未撤销静止证书并收紧旧绕点");
    }

    private static void TerrainConfigRevalidates()
    {
        var room = new Room(10, 10);
        room.SetTile(3, 3, Room.Tile.TerrainType.Solid);
        var config = new RopeTetherConfig();
        var world = World(room, config);
        var seed = UpperSeed();
        // 此项要求关闭碰撞后直线横穿实体；原UpperSeed的两端y=50位于实体下方，恢复后直线仍合法。
        seed[0] = new Vector2(40, 70); seed[seed.Length - 1] = new Vector2(100, 70);
        var core = new RopeRouteCore(); core.SetPath(seed);
        var a = seed[0]; var b = seed[seed.Length - 1];
        Success(core, world, a, b, Settings(), "Terrain开关前上绕", SolidPolygon());
        Success(core, world, a, b, Settings(), "Terrain开关前休眠", SolidPolygon());
        long version = world.GeometryVersion, checks = world.TileChecks;
        config.TerrainCollision = false;
        world.BeginRouteFrame(config);
        Success(core, world, a, b, Settings(), "同clock关闭Terrain重验");
        Check(world.GeometryVersion != version && core.WorldQueries > 0 && !core.IsSleeping && core.Count == 2,
            "Terrain关闭未重新验收或未解绕");
        Check(world.TileChecks == checks, "Terrain关闭仍扫描地形");
        config.TerrainCollision = true;
        world.BeginRouteFrame(config);
        Rejected(core, world, a, b, RopeRouteFailure.GeometryChanged, "同clock恢复Terrain不可沿用穿墙直线证书");
        Check(world.TileChecks == checks, "仅配置切换扩大同clock扫描成本");
        config.TerrainCollision = false;
        world.BeginRouteFrame(config);
        Success(core, world, a, b, Settings(), "Terrain再次关闭重新认证");
    }

    private static void SlopesConfigRevalidates()
    {
        var room = new Room(10, 10);
        room.SetTile(3, 3, Room.Tile.TerrainType.Slope, Room.SlopeDirection.UpLeft);
        var triangle = new[] { new Vector2(60, 60), new Vector2(80, 60), new Vector2(80, 80) };
        var config = new RopeTetherConfig();
        var world = World(room, config);
        var seed = new[] { new Vector2(40, 70), new Vector2(58, 82), new Vector2(82, 82), new Vector2(100, 70) };
        var core = new RopeRouteCore(); core.SetPath(seed);
        var a = seed[0]; var b = seed[seed.Length - 1];
        Success(core, world, a, b, Settings(), "Slopes开关前上绕", triangle);
        Success(core, world, a, b, Settings(), "Slopes开关前休眠", triangle);
        long version = world.GeometryVersion, checks = world.TileChecks;
        config.CollisionSlopes = false;
        world.BeginRouteFrame(config);
        Success(core, world, a, b, Settings(), "同clock关闭Slopes重验");
        Check(world.GeometryVersion != version && core.WorldQueries > 0 && !core.IsSleeping && core.Count == 2,
            "Slopes关闭未重新验收或未解绕");
        config.CollisionSlopes = true;
        world.BeginRouteFrame(config);
        Rejected(core, world, a, b, RopeRouteFailure.GeometryChanged, "同clock恢复Slopes撤销穿坡证书");
        Check(world.TileChecks == checks, "Slopes切换扩大同clock扫描成本");
        config.CollisionSlopes = false;
        world.BeginRouteFrame(config);
        Success(core, world, a, b, Settings(), "Slopes再次关闭重新认证");
    }

    private static void IgnoredConfigKeepsCertificate()
    {
        var room = new Room(10, 10);
        room.SetTile(3, 3, Room.Tile.TerrainType.Floor);
        var config = new RopeTetherConfig();
        var world = World(room, config);
        var a = new Vector2(70, 50); var b = new Vector2(70, 100);
        var core = new RopeRouteCore(); core.Reset(a, b);
        Success(core, world, a, b, Settings(), "无效配置变化前认证");
        long version = world.GeometryVersion, queries = world.QueryCalls, checks = world.TileChecks;
        for (int i = 0; i < 16; i++)
        {
            config.CollisionLevel = i % 2 == 0 ? 0 : 1;
            config.CreatureCollision = i % 2 != 0;
            world.BeginRouteFrame(config);
            Success(core, world, a, b, Settings(), "忽略Floor及生物配置变化");
            Check(core.IsSleeping && core.WorldQueries == 0 && !world.HasDynamicColliders,
                "无效Floor/生物选项破坏新入口静止证书");
        }
        Check(world.GeometryVersion == version && world.QueryCalls == queries && world.TileChecks == checks,
            "无效配置变化新增版本、Query或同clock地形校验");
    }

    private static void IdleQueryAndTileCost()
    {
        var room = new Room(12, 6);
        for (int x = 0; x < room.TileWidth; x++) room.SetTile(x, 1, Room.Tile.TerrainType.Solid);
        room.SetTile(2, 2, Room.Tile.TerrainType.Floor);
        room.SetTile(5, 2, Room.Tile.TerrainType.Floor);
        var config = new RopeTetherConfig();
        var world = World(room, config);
        var warm = new List<RopeCollider>();
        world.Query(new Vector2(0, 20.1f), new Vector2(239.9f, 59.9f), warm);
        Check(warm.Count == 1 && world.TileBuilds == 1, "缓存预热只应构建合并Solid，不构建Floor");
        var floor = new[] { new Vector2(0, 20), new Vector2(240, 20), new Vector2(240, 40), new Vector2(0, 40) };
        var a = new Vector2(40, 41.83f); var b = new Vector2(200, 41.83f);
        var core = new RopeRouteCore(); core.Reset(a, b);
        Success(core, world, a, b, Settings(1.8f), "静止成本前认证", floor);
        var shared = World(room, config);
        long version = world.GeometryVersion, sharedVersion = shared.GeometryVersion;
        long queries = world.QueryCalls, checks = world.TileChecks, builds = world.TileBuilds;
        const int ticks = 2000;
        // 两个已访问行，每行width+2格；两个Floor各需额外读取一格上方显隐状态。
        long checksPerTick = 2 * (room.TileWidth + 2) + 2;
        Check(checks == checksPerTick, "预热GetTile校验计数与独立行/显隐成本不符");
        for (int i = 0; i < ticks; i++)
        {
            room.game.clock++;
            world.BeginRouteFrame(config);
            Check(world.TileChecks == checks + i * checksPerTick, "BeginRouteFrame不应主动扫描地形");
            Success(core, world, a, b, Settings(1.8f), "静止帧成本 " + i, floor);
            Check(core.IsSleeping && core.WorldQueries == 0 && core.ColliderTests == 0 && core.Tightenings == 0,
                "静止路线仍Query或收紧");
            Check(world.TileChecks == checks + (i + 1) * checksPerTick, "跨tick实际tile校验成本不符");
            Check(world.GeometryVersion == version && shared.GeometryVersion == sharedVersion,
                "不变几何或共享实例版本改变");
            Check(world.TileChecks == checks + (i + 1) * checksPerTick,
                "同clock重复/共享版本读取重复扫描地形");
        }
        Check(world.QueryCalls == queries && world.TileBuilds == builds && shared.TileChecks == world.TileChecks,
            "核心零Query诊断掩盖真实Query/形状构建或共享成本");
        Console.WriteLine($"  Room静止{ticks}tick：Query增量={world.QueryCalls - queries}，TileChecks增量={world.TileChecks - checks}，每tick={checksPerTick}，TileBuilds增量={world.TileBuilds - builds}；仅离线桩，不代表实机/FPS");
    }

    private static void AppendLine(List<Vector2> points, Vector2 end, int steps)
    {
        var start = points[points.Count - 1];
        for (int i = 1; i <= steps; i++) points.Add(i == steps ? end : start + (end - start) * (i / (float)steps));
    }

    private static double AngleDelta(Vector2 a, Vector2 b, Vector2 center)
    {
        double ax = (double)a.x - center.x, ay = (double)a.y - center.y;
        double bx = (double)b.x - center.x, by = (double)b.y - center.y;
        return Math.Atan2(ax * by - ay * bx, ax * bx + ay * by);
    }

    private static double AngleSum(IReadOnlyList<Vector2> path, Vector2 center)
    {
        double angle = 0;
        for (int i = 1; i < path.Count; i++) angle += AngleDelta(path[i - 1], path[i], center);
        return angle;
    }

    // 独立double解析oracle：测试直接指定实体顶点，不调用生产Contact/Distance/Sweep，不沿绳采样。
    private static void AssertClear(IReadOnlyList<Vector2> path, double radius, string label, params Vector2[][] polygons)
    {
        for (int i = 0; i < path.Count; i++)
        {
            Check(float.IsFinite(path[i].x) && float.IsFinite(path[i].y), label + " 非有限节点");
            if (i == 0) continue;
            foreach (var polygon in polygons)
            {
                double distance = SegmentPolygonDistance(path[i - 1], path[i], polygon);
                Check(distance + 0.0002 >= radius + 0.02,
                    label + " 独立段-实体净空不足，段=" + (i - 1) + "，净空=" + distance);
            }
        }
    }

    private static double Distance(Vector2 a, Vector2 b)
    {
        double x = (double)b.x - a.x, y = (double)b.y - a.y;
        return Math.Sqrt(x * x + y * y);
    }

    private static double Cross(Vector2 a, Vector2 b, Vector2 c) =>
        ((double)b.x - a.x) * ((double)c.y - a.y) - ((double)b.y - a.y) * ((double)c.x - a.x);

    private static bool Inside(Vector2 point, Vector2[] polygon)
    {
        bool positive = false, negative = false;
        for (int i = 0; i < polygon.Length; i++)
        {
            double side = Cross(polygon[i], polygon[(i + 1) % polygon.Length], point);
            positive |= side > 0; negative |= side < 0;
        }
        return !(positive && negative);
    }

    private static double PointSegmentDistance(Vector2 point, Vector2 a, Vector2 b)
    {
        double dx = (double)b.x - a.x, dy = (double)b.y - a.y, squared = dx * dx + dy * dy;
        double t = squared == 0 ? 0 : Math.Clamp((((double)point.x - a.x) * dx + ((double)point.y - a.y) * dy) / squared, 0, 1);
        double x = point.x - (a.x + dx * t), y = point.y - (a.y + dy * t);
        return Math.Sqrt(x * x + y * y);
    }

    private static bool Intersects(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
    {
        double ac = Cross(a, b, c), ad = Cross(a, b, d), ca = Cross(c, d, a), cb = Cross(c, d, b);
        return Math.Min(ac, ad) <= 0 && Math.Max(ac, ad) >= 0 && Math.Min(ca, cb) <= 0 && Math.Max(ca, cb) >= 0
            && Math.Max(Math.Min(a.x, b.x), Math.Min(c.x, d.x)) <= Math.Min(Math.Max(a.x, b.x), Math.Max(c.x, d.x))
            && Math.Max(Math.Min(a.y, b.y), Math.Min(c.y, d.y)) <= Math.Min(Math.Max(a.y, b.y), Math.Max(c.y, d.y));
    }

    private static double SegmentPolygonDistance(Vector2 a, Vector2 b, Vector2[] polygon)
    {
        if (Inside(a, polygon) || Inside(b, polygon)) return 0;
        double minimum = double.PositiveInfinity;
        for (int i = 0; i < polygon.Length; i++)
        {
            var c = polygon[i]; var d = polygon[(i + 1) % polygon.Length];
            if (Intersects(a, b, c, d)) return 0;
            minimum = Math.Min(minimum, Math.Min(PointSegmentDistance(a, c, d), PointSegmentDistance(b, c, d)));
            minimum = Math.Min(minimum, Math.Min(PointSegmentDistance(c, a, b), PointSegmentDistance(d, a, b)));
        }
        return minimum;
    }
}
