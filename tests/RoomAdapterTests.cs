using System;
using System.Collections.Generic;
using Tuanzi.RopeSpear;
using UnityEngine;

internal static class RoomAdapterTests
{
    internal static void RunAll()
    {
        SolidRowsMergeAndRefresh();
        FloorVisibilityAndMerge();
        SlopeTrianglesAndDisabled();
        ConfigurationVariantsStaySeparate();
        CreatureMotionAndPooling();
        CreatureMembershipAndExclusions();
        GeometryVersionValidatesVisitedRows();
        CoreSleepsAndWakesThroughProductionAdapter();
    }

    private static RopeTetherConfig TerrainConfig(bool platforms = true, bool slopes = true) => new()
    {
        TerrainCollision = true,
        CreatureCollision = false,
        CollisionLevel = platforms ? 1f : 0f,
        CollisionSlopes = slopes
    };

    private static RoomRopeCollisionWorld World(Room room, RopeTetherConfig config)
    {
        var world = new RoomRopeCollisionWorld(room);
        world.BeginFrame(config, null, null, null);
        return world;
    }

    private static List<RopeCollider> Query(RoomRopeCollisionWorld world, Vector2 min, Vector2 max)
    {
        var result = new List<RopeCollider>();
        world.Query(min, max, result);
        return result;
    }

    private static List<RopeCollider> Row(RoomRopeCollisionWorld world, int width, int y) =>
        Query(world, new Vector2(0f, y * 20f + 0.1f), new Vector2(width * 20f - 0.1f, (y + 1) * 20f));

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("RoomAdapterTests：" + message);
    }

    private static void Near(float actual, float expected, string message) =>
        Check(float.IsFinite(actual) && Math.Abs(actual - expected) <= 0.0001f,
            $"{message}；实际={actual}，期望={expected}");

    private static void Point(Vector2 actual, Vector2 expected, string message)
    {
        Near(actual.x, expected.x, message + " x");
        Near(actual.y, expected.y, message + " y");
    }

    private static void Polygon(RopeCollider collider, Vector2[] expected, string message)
    {
        Check(!collider.OneWay && collider.CircleRadius == 0f, message + " 应为实体多边形");
        Check(collider.Vertices.Length == expected.Length, message + " 顶点数错误");
        for (int i = 0; i < expected.Length; i++) Point(collider.Vertices[i], expected[i], message + $" 顶点{i}");
    }

    private static void Rectangle(RopeCollider collider, float left, float bottom, float right, float top, string message)
    {
        Polygon(collider, new[]
        {
            new Vector2(left, bottom), new Vector2(right, bottom),
            new Vector2(right, top), new Vector2(left, top)
        }, message);
        Point(collider.Min, new Vector2(left, bottom), message + " 最小包络");
        Point(collider.Max, new Vector2(right, top), message + " 最大包络");
    }

    private static void Platform(RopeCollider collider, float left, float right, float top, string message)
    {
        Check(collider.OneWay && collider.CircleRadius == 0f && collider.Vertices.Length == 2,
            message + " 应为单向线段");
        Point(collider.Vertices[0], new Vector2(left, top), message + " 左端");
        Point(collider.Vertices[1], new Vector2(right, top), message + " 右端");
    }

    private static void SolidRowsMergeAndRefresh()
    {
        var room = new Room(7, 4);
        for (int x = 1; x <= 3; x++) room.SetTile(x, 1, Room.Tile.TerrainType.Solid);
        var config = TerrainConfig();
        var world = World(room, config);
        var initial = Row(world, room.TileWidth, 1);
        Check(initial.Count == 1, "三个相邻 Solid 必须精确合并为一个矩形");
        var merged = initial[0];
        Rectangle(merged, 20f, 20f, 80f, 40f, "三个 Solid 合并范围");
        foreach (float x in new[] { 39.99f, 40f, 40.01f, 59.99f, 60f, 60.01f })
        {
            var atSeam = Query(world, new Vector2(x, 30f), new Vector2(x, 30f));
            Check(atSeam.Count == 1 && ReferenceEquals(atSeam[0], merged), "Solid 内部格缝不能漏掉或产生重复矩形");
            Near(RopeCollisionGeometry.Distance(new Vector2(x, 25f), new Vector2(x, 35f), merged,
                out _, out _, out _), 0f, "Solid 内部格缝应属于实体");
        }

        long builds = world.TileBuilds, checks = world.TileChecks, version = world.GeometryVersion;
        Row(world, room.TileWidth, 1);
        Check(world.TileChecks == checks, "同 tick 的行查询应复用验证结果");
        room.game.clock++;
        world.BeginFrame(config, null, null, null);
        var unchanged = Row(world, room.TileWidth, 1);
        Check(unchanged.Count == 1 && ReferenceEquals(unchanged[0], merged), "无地形变化的跨 tick 应保持 Collider 引用");
        Check(world.TileBuilds == builds, "无地形变化的跨 tick 不能重新构建形状");
        Check(world.TileChecks > checks && world.GeometryVersion == version, "跨 tick 应验证但不改变几何版本");
        var secondWorld = World(room, config);
        var shared = Row(secondWorld, room.TileWidth, 1);
        Check(shared.Count == 1 && ReferenceEquals(shared[0], merged) && secondWorld.TileBuilds == builds,
            "同房间同配置的实例应共享行缓存");

        room.SetTile(2, 1, Room.Tile.TerrainType.Air);
        room.game.clock++;
        world.BeginFrame(config, null, null, null);
        var split = Row(world, room.TileWidth, 1);
        Check(world.GeometryVersion != version && split.Count == 2, "中间 Solid 删除后应变更版本并分裂成两段");
        Rectangle(split[0], 20f, 20f, 40f, 40f, "分裂后的左段");
        Rectangle(split[1], 60f, 20f, 80f, 40f, "分裂后的右段");
        Check(world.TileBuilds == builds + 2, "分裂只应构建两个实际矩形");
        Check(Query(world, new Vector2(41f, 21f), new Vector2(59f, 39f)).Count == 0,
            "删除的中间格不能仍被合并矩形封堵");
        var a = new Vector2(50f, 21f);
        var b = new Vector2(50f, 39f);
        foreach (var collider in split)
            Check(!RopeCollisionGeometry.SweepBlocked(a, b, a, b, collider, 1f), "真实几何查询应允许绳段通过缺口");
    }

    private static void FloorVisibilityAndMerge()
    {
        var room = new Room(7, 4);
        for (int x = 1; x <= 3; x++) room.SetTile(x, 1, Room.Tile.TerrainType.Floor);
        var world = World(room, TerrainConfig());
        var platforms = Row(world, room.TileWidth, 1).FindAll(c => c.OneWay);
        Check(platforms.Count == 1, "三个相邻暴露 Floor 应合并为单个平台");
        Platform(platforms[0], 20f, 80f, 40f, "合并 Floor");
        long version = world.GeometryVersion;

        room.SetTile(2, 2, Room.Tile.TerrainType.Solid);
        room.game.clock++;
        platforms = Row(world, room.TileWidth, 1).FindAll(c => c.OneWay);
        Check(world.GeometryVersion != version && platforms.Count == 2, "上方 Solid 应隐藏中间 Floor 并更新版本");
        Platform(platforms[0], 20f, 40f, 40f, "覆盖后的左 Floor");
        Platform(platforms[1], 60f, 80f, 40f, "覆盖后的右 Floor");
        version = world.GeometryVersion;
        room.SetTile(1, 2, Room.Tile.TerrainType.Solid);
        room.SetTile(3, 2, Room.Tile.TerrainType.Solid);
        room.game.clock++;
        Check(Row(world, room.TileWidth, 1).FindAll(c => c.OneWay).Count == 0,
            "所有 Floor 被上方 Solid 覆盖时不应生成平台");
        Check(world.GeometryVersion != version, "只改变上方覆盖也应更新 Floor 几何版本");

        version = world.GeometryVersion;
        for (int x = 1; x <= 3; x++) room.SetTile(x, 2, Room.Tile.TerrainType.Air);
        room.game.clock++;
        platforms = Row(world, room.TileWidth, 1).FindAll(c => c.OneWay);
        Check(world.GeometryVersion != version && platforms.Count == 1, "移除覆盖后 Floor 应重新显露并合并");
        Platform(platforms[0], 20f, 80f, 40f, "恢复的 Floor");
    }

    private static void SlopeTrianglesAndDisabled()
    {
        var room = new Room(8, 4);
        var directions = new[]
        {
            Room.SlopeDirection.UpLeft, Room.SlopeDirection.UpRight,
            Room.SlopeDirection.DownLeft, Room.SlopeDirection.DownRight
        };
        for (int i = 0; i < directions.Length; i++) room.SetTile(i + 1, 1, Room.Tile.TerrainType.Slope, directions[i]);
        room.SetTile(5, 1, Room.Tile.TerrainType.Slope, Room.SlopeDirection.Broken);
        var world = World(room, TerrainConfig());
        var shapes = Row(world, room.TileWidth, 1);
        Check(shapes.Count == 4, "四类有效斜坡各生成一个三角形，Broken 不生成 Collider");
        for (int i = 0; i < shapes.Count; i++)
        {
            float left = (i + 1) * 20f, right = left + 20f;
            var bl = new Vector2(left, 20f);
            var br = new Vector2(right, 20f);
            var tr = new Vector2(right, 40f);
            var tl = new Vector2(left, 40f);
            Vector2[] expected = i switch
            {
                0 => new[] { bl, br, tr },
                1 => new[] { bl, br, tl },
                2 => new[] { br, tr, tl },
                _ => new[] { bl, tr, tl }
            };
            var missing = i switch { 0 => tl, 1 => tr, 2 => bl, _ => br };
            Polygon(shapes[i], expected, "斜坡 " + directions[i]);
            Check(RopeCollisionGeometry.Inside((expected[0] + expected[1] + expected[2]) / 3f, shapes[i].Vertices),
                "斜坡实体三角形的内部应为实心");
            Check(!RopeCollisionGeometry.Inside(missing, shapes[i].Vertices), "斜坡不能退化成封堵空白半格的矩形");
        }
        var disabled = World(room, TerrainConfig(slopes: false));
        Check(Row(disabled, room.TileWidth, 1).Count == 0, "关闭 CollisionSlopes 后不得返回任何斜坡 Collider");
    }

    private static void ConfigurationVariantsStaySeparate()
    {
        var room = new Room(7, 4);
        room.SetTile(1, 1, Room.Tile.TerrainType.Solid);
        room.SetTile(2, 1, Room.Tile.TerrainType.Floor);
        room.SetTile(3, 1, Room.Tile.TerrainType.Slope, Room.SlopeDirection.UpLeft);
        var worlds = new RoomRopeCollisionWorld[4];
        var configs = new RopeTetherConfig[4];
        var snapshots = new List<RopeCollider>[4];
        for (int variant = 0; variant < 4; variant++)
        {
            bool platforms = (variant & 1) != 0, slopes = (variant & 2) != 0;
            configs[variant] = TerrainConfig(platforms, slopes);
            worlds[variant] = World(room, configs[variant]);
            snapshots[variant] = Row(worlds[variant], room.TileWidth, 1);
            Check(snapshots[variant].Count == 1 + (platforms ? 1 : 0) + (slopes ? 1 : 0),
                $"配置 variant={variant} 的形状数量串用其他配置");
            Check(snapshots[variant].FindAll(c => c.OneWay).Count == (platforms ? 1 : 0), "平台配置不能串用");
            Check(snapshots[variant].FindAll(c => c.Vertices.Length == 3).Count == (slopes ? 1 : 0), "坡配置不能串用");
        }
        long builds = worlds[0].TileBuilds;
        for (int variant = 3; variant >= 0; variant--)
        {
            worlds[variant].BeginFrame(configs[variant], null, null, null);
            var again = Row(worlds[variant], room.TileWidth, 1);
            Check(again.Count == snapshots[variant].Count, "交错读取 variant 后形状数量改变");
            for (int i = 0; i < again.Count; i++) Check(ReferenceEquals(again[i], snapshots[variant][i]), "variant 应复用自身缓存");
        }
        Check(worlds[0].TileBuilds == builds, "已构建的四种 variant 再读不应新增形状");
        long version = worlds[0].GeometryVersion;
        worlds[0].BeginFrame(configs[3], null, null, null);
        Check(worlds[0].GeometryVersion != version && Row(worlds[0], room.TileWidth, 1).Count == 3,
            "同实例切换配置应更新版本并选择正确 variant");
        worlds[0].BeginFrame(configs[0], null, null, null);
        var restored = Row(worlds[0], room.TileWidth, 1);
        Check(restored.Count == 1 && ReferenceEquals(restored[0], snapshots[0][0]), "切回配置应复用原 variant");
        var off = TerrainConfig();
        off.TerrainCollision = false;
        worlds[0].BeginFrame(off, null, null, null);
        Check(Row(worlds[0], room.TileWidth, 1).Count == 0, "地形总开关关闭后不能残留形状");
    }

    private static Creature AddCreature(Room room, int layer, params BodyChunk[] chunks)
    {
        var creature = new Creature(chunks) { room = room };
        room.physicalObjects[layer].Add(creature);
        return creature;
    }

    private static List<RopeCollider> Circles(RoomRopeCollisionWorld world) =>
        Query(world, new Vector2(-1000f, -1000f), new Vector2(1000f, 1000f));

    private static void CreatureMotionAndPooling()
    {
        var room = new Room(5, 5);
        var chunk = new BodyChunk(new Vector2(30f, 50f), 3f, new Vector2(10f, 20f));
        AddCreature(room, 0, chunk);
        var config = new RopeTetherConfig { TerrainCollision = false, CreatureCollision = true };
        var world = World(room, config);
        var circles = Circles(world);
        Check(world.HasDynamicColliders && circles.Count == 1, "生物身体块应生成动态圆");
        var circle = circles[0];
        Check(circle.Vertices.Length == 0 && !circle.OneWay, "生物碰撞应保持圆形而非地形多边形");
        Near(circle.CircleRadius, 3f, "初始半径");
        Point(circle.PreviousCenter, new Vector2(10f, 20f), "初始上帧中心");
        Point(circle.Center, new Vector2(30f, 50f), "初始中心");
        Point(circle.Min, new Vector2(7f, 17f), "初始完整 tick 最小包络");
        Point(circle.Max, new Vector2(33f, 53f), "初始完整 tick 最大包络");

        room.game.clock++;
        chunk.lastPos = new Vector2(30f, 50f);
        chunk.pos = new Vector2(-10f, 80f);
        chunk.rad = 7f;
        world.BeginFrame(config, null, null, null);
        circles = Circles(world);
        Check(circles.Count == 1 && ReferenceEquals(circles[0], circle), "跨 tick 必须复用生物圆对象");
        Near(circle.CircleRadius, 7f, "跨 tick 半径更新");
        Point(circle.Min, new Vector2(-17f, 43f), "跨 tick 反向位移最小包络");
        Point(circle.Max, new Vector2(37f, 87f), "跨 tick 反向位移最大包络");
        var envelopeMin = circle.Min;
        var envelopeMax = circle.Max;
        world.BeginSubstep(0.25f, 0.5f);
        Point(circle.PreviousCenter, new Vector2(20f, 57.5f), "子步上帧中心");
        Point(circle.Center, new Vector2(10f, 65f), "子步中心");
        Point(circle.Min, envelopeMin, "子步不能缩小完整 tick 最小包络");
        Point(circle.Max, envelopeMax, "子步不能缩小完整 tick 最大包络");
        var atTickStart = Query(world, new Vector2(35f, 45f), new Vector2(36f, 46f));
        Check(atTickStart.Count == 1 && ReferenceEquals(atTickStart[0], circle), "子步仍应查询到完整 tick 包络内的候选");
        world.FreezeMotion();
        Point(circle.PreviousCenter, circle.Center, "冻结运动后应消除中心位移");
        Point(circle.Min, envelopeMin, "冻结运动不能丢弃 tick 包络");
        Point(circle.Max, envelopeMax, "冻结运动不能丢弃 tick 包络");

        chunk.lastPos = chunk.pos;
        chunk.rad = 0f;
        room.game.clock++;
        world.BeginFrame(config, null, null, null);
        var clamped = Circles(world);
        Check(clamped.Count == 1 && ReferenceEquals(clamped[0], circle), "半径变化不能替换圆对象");
        Near(circle.CircleRadius, 0.1f, "生物圆最小半径");
    }

    private static void CreatureMembershipAndExclusions()
    {
        var room = new Room(5, 5);
        var config = new RopeTetherConfig { TerrainCollision = false, CreatureCollision = true };
        var first = AddCreature(room, 0, new BodyChunk(new Vector2(10f, 10f), 2f));
        var second = AddCreature(room, 1, new BodyChunk(new Vector2(20f, 20f), 3f), new BodyChunk(new Vector2(30f, 30f), 4f));
        var world = World(room, config);
        Check(Circles(world).Count == 3, "应扫描所有物理层及每个身体块");
        room.physicalObjects[0].Remove(first);
        world.BeginFrame(config, null, null, null);
        Check(Circles(world).Count == 2, "同 clock 减少生物后应立即消除旧圆");
        Point(Circles(world)[0].Center, second.bodyChunks[0].pos, "减少生物后的圆不能保留旧中心");
        room.physicalObjects[1].Remove(second);
        world.BeginFrame(config, null, null, null);
        Check(!world.HasDynamicColliders && Circles(world).Count == 0, "移除所有生物后不应残留动态圆");
        var added = AddCreature(room, 1, new BodyChunk(new Vector2(70f, 60f), 5f));
        world.BeginFrame(config, null, null, null);
        var circles = Circles(world);
        Check(world.HasDynamicColliders && circles.Count == 1, "同 clock 新增生物应立即发现");
        Point(circles[0].Center, added.bodyChunks[0].pos, "新增生物中心");

        var owner = AddCreature(room, 0, new BodyChunk(new Vector2(100f, 100f), 6f));
        var attached = AddCreature(room, 0, new BodyChunk(new Vector2(110f, 100f), 6f));
        var stuck = AddCreature(room, 0, new BodyChunk(new Vector2(120f, 100f), 6f));
        var deleted = AddCreature(room, 0, new BodyChunk(new Vector2(130f, 100f), 6f));
        deleted.slatedForDeletetion = true;
        var foreign = AddCreature(room, 0, new BodyChunk(new Vector2(140f, 100f), 6f));
        foreign.room = new Room(2, 2);
        var nonCreature = new PhysicalObject { room = room };
        room.physicalObjects[0].Add(nonCreature);
        var spear = new Spear { room = room, stuckInObject = stuck };
        room.physicalObjects[0].Add(spear);
        world.BeginFrame(config, spear, owner, attached);
        circles = Circles(world);
        Check(circles.Count == 1, "拥有者、attached、矛插入对象、删除对象、异房间对象及非生物必须排除");
        Point(circles[0].Center, added.bodyChunks[0].pos, "排除后只应剩下正常生物");

        world.BeginFrame(config, added, owner, attached);
        circles = Circles(world);
        Check(circles.Count == 1, "当 tip 本身是生物时必须排除，未被矛插入的正常生物应恢复");
        Point(circles[0].Center, stuck.bodyChunks[0].pos, "tip 排除后的剩余生物");
        config.CreatureCollision = false;
        world.BeginFrame(config, null, null, null);
        Check(!world.HasDynamicColliders && Circles(world).Count == 0, "关闭生物碰撞必须清空动态圆计数");
    }

    private static void CoreSleepsAndWakesThroughProductionAdapter()
    {
        var room = new Room(20, 12);
        for (int x = 0; x < room.TileWidth; x++) room.SetTile(x, 0, Room.Tile.TerrainType.Solid);
        var config = TerrainConfig();
        config.CreatureCollision = true;
        var world = World(room, config);
        var settings = new RopeSolverSettings
        {
            Gravity = 0.42f, Damping = 0.94f, Friction = 0.55f, Radius = 1.8f,
            Compliance = 0.0005f, Iterations = 4, Substeps = 4,
            SegmentCollision = true, EnableOptimizations = true
        };
        var a = new Vector2(60f, 21.801f); var b = new Vector2(220f, 21.801f);
        var core = new RopePhysicsCore(32); core.SnapTo(a, b);
        void Tick(float length)
        {
            room.game.clock++;
            world.BeginFrame(config, null, null, null);
            core.Step(world, a, b, length, settings);
        }
        for (int i = 0; i < 200; i++) Tick(260f);
        Check(core.IsSleeping && core.WorldQueries == 1, "生产Room适配与核心联动未进入合格休眠");
        for (int x = 0; x < room.TileWidth; x++) room.SetTile(x, 0, Room.Tile.TerrainType.Air);
        Tick(260f);
        Check(!core.IsSleeping, "生产Room地形失效未即时唤醒核心");
        for (int i = 0; i < 30; i++) Tick(260f);
        float low = float.MaxValue;
        foreach (var p in core.Positions) low = Math.Min(low, p.y);
        Check(low < 18f, "生产Room删除支撑后核心仍被旧接触吸附");

        for (int x = 0; x < room.TileWidth; x++) room.SetTile(x, 0, Room.Tile.TerrainType.Solid);
        core = new RopePhysicsCore(32); core.SnapTo(a, b);
        for (int i = 0; i < 200; i++) Tick(260f);
        Check(core.IsSleeping, "恢复生产Room支撑后未休眠");
        AddCreature(room, 0, new BodyChunk(new Vector2(140f, 35f), 4f, new Vector2(140f, 5f)));
        Tick(260f);
        Check(!core.IsSleeping && world.HasDynamicColliders, "生产Room同实例新增生物未即时唤醒核心");
        float high = float.MinValue;
        foreach (var p in core.Positions) high = Math.Max(high, p.y);
        Check(high >= 40.78f, "生产Room生物圆未推动唤醒绳链");
    }

    private static void GeometryVersionValidatesVisitedRows()
    {
        var room = new Room(7, 5);
        room.SetTile(1, 1, Room.Tile.TerrainType.Solid);
        room.SetTile(3, 3, Room.Tile.TerrainType.Floor);
        var world = World(room, TerrainConfig());
        Row(world, room.TileWidth, 1);
        // 只访问 Floor 所在行，不把其上方行加入共享行缓存。
        Query(world, new Vector2(0f, 60.1f), new Vector2(room.TileWidth * 20f - 0.1f, 79.9f));
        long version = world.GeometryVersion, checks = world.TileChecks, builds = world.TileBuilds, queries = world.QueryCalls;
        room.game.clock++;
        Check(world.GeometryVersion == version, "只读取版本时，无变化跨 tick 应维持版本");
        Check(world.TileChecks > checks && world.TileBuilds == builds && world.QueryCalls == queries,
            "GeometryVersion 应验证已访问行，但不查询或构建形状");
        checks = world.TileChecks;
        Check(world.GeometryVersion == version && world.TileChecks == checks, "同 tick 连续版本读取不能重复验证");

        // 模拟休眠调用方：改变地形后仅读取状态，不先调用 BeginFrame 或 Query。
        room.SetTile(1, 1, Room.Tile.TerrainType.Air);
        room.game.clock++;
        Check(world.GeometryVersion != version, "版本读取必须主动发现已访问 Solid 行变化");
        Check(world.TileChecks > checks && world.TileBuilds == builds && world.QueryCalls == queries,
            "休眠状态验证不能依赖重新 Query，也不应急于重建形状");

        version = world.GeometryVersion;
        checks = world.TileChecks;
        room.SetTile(3, 4, Room.Tile.TerrainType.Solid);
        room.game.clock++;
        Check(world.GeometryVersion != version, "未访问的上方行改变覆盖时，已访问 Floor 行也必须主动变更版本");
        Check(world.TileChecks > checks && world.TileBuilds == builds && world.QueryCalls == queries,
            "Floor 显隐的版本验证不能依赖查询上方行");
        Check(Row(world, room.TileWidth, 1).Count == 0, "版本验证后删除的 Solid 不能返回旧缓存");
        Check(Row(world, room.TileWidth, 3).FindAll(c => c.OneWay).Count == 0,
            "未直接查询上方行时，版本读取仍须发现 Floor 被覆盖");
    }
}
