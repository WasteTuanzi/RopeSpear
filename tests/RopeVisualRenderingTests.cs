using System;
using System.Collections.Generic;
using System.Linq;
using Tuanzi.RopeSpear;
using UnityEngine;

// 调用实际生产Renderer/Effect控制流，FSprite只记录顶点；不模拟Futile/GPU/Player/Shortcut运输。
internal static class RopeVisualRenderingTests
{
    internal static IEnumerable<(string Name, Action Run)> Cases
    {
        get
        {
            yield return ("visual-texture-shader-uv", TextureShader);
            yield return ("visual-texture-repeat-arc", () => TextureRepeat(true));
            yield return ("visual-texture-repeat-unsafe-fallback", () => TextureRepeat(false));
            yield return ("visual-spear-one-tick-hold", OneTickHold);
            yield return ("visual-spear-entry-animation", EntryAnimation);
            yield return ("visual-render-production-consumer-no-integration", RendererConsumer);
            yield return ("visual-render-moving-certified-time-readonly", RendererInterpolation);
            yield return ("visual-render-full-256-points-and-repeat-tail", FullCapacityEffect);
            yield return ("visual-pipe-effect-independent-of-released-tether", DetachedEffect);
            yield return ("visual-pipe-effect-terrain-change-ends-display", TerrainChange);
            yield return ("visual-pipe-effect-room-change-ends-display", RoomChange);
            yield return ("visual-pipe-effect-cloned-config-and-budget", FrozenConfigAndBudget);
            yield return ("visual-pipe-effect-wide-room-query-cost-guard", PipeWideRoomQueryGuard);
            yield return ("visual-pipe-effect-paused-room-expiry", () => PausedRoomExpiry(10));
            yield return ("visual-pipe-effect-clock-wrap-expiry", () => PausedRoomExpiry(int.MaxValue - 30));
            yield return ("visual-secondary-query-error-cosmetic-fallback", QueryErrorFallback);
            yield return ("visual-secondary-exact-8190-room-motion-query-union", ExactRoomQueryUnion);
            yield return ("visual-secondary-draw-current-vs-interpolation-material-certificate", CurrentDrawCertificate);
            yield return ("visual-secondary-facade-final-rejection-recovers-history", FacadeRejectedHistory);
            yield return ("visual-secondary-sleep-other-span-material-wake", OtherSpanMaterialWake);
            yield return ("visual-secondary-width-change-between-step-and-draw", WidthChangeBetweenStepAndDraw);
            yield return ("visual-secondary-wide-room-query-cost-guard", WideRoomQueryGuard);
            yield return ("visual-secondary-room-motion-floor-material-2000", RoomFloorMotion2000);
            yield return ("visual-secondary-static-floor-sleep-2000", StaticFloorSleep2000);
            yield return ("visual-secondary-active-warm-zero-allocation", ActiveWarmZeroAllocation);
        }
    }

    private static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }
    private static Vector2 V(float x, float y) => new(x, y);
    private static TriangleMesh Mesh(CosmeticSprite sprite, Room room, out RoomCamera camera, out RoomCamera.SpriteLeaser leaser)
    {
        camera = new RoomCamera { room = room }; leaser = new RoomCamera.SpriteLeaser();
        sprite.InitiateSprites(leaser, camera);
        sprite.ApplyPalette(leaser, camera, new RoomPalette());
        sprite.DrawSprites(leaser, camera, 0f, Vector2.zero);
        return (TriangleMesh)leaser.sprites![0];
    }

    private static void TextureShader()
    {
        var room = new Room(30,20);
        var tip = new PhysicalObject(new BodyChunk(V(240,100),2f)){room=room};
        var shader = new FShader();
        var cfg = new RopeTetherConfig { RopeTextureElement = "test-rope", RopeShader = shader };
        var tether = new RopeTether(room,tip,V(40,100),cfg);
        try
        {
            tether.Begin(tether.Origin);
            tether.Update(false,false);
            var mesh = Mesh(new RopeRenderer(room,tether),room,out _,out _);
            var path = new Vector2[256];
            int count = tether.Visual!.CopySecondaryRenderPath(path);
            Check(mesh.isVisible && ReferenceEquals(mesh.shader,shader) && count>=2,"texture shader");
            Check(mesh.UVvertices[0].x==0 && mesh.UVvertices[1].x==1
                && Math.Abs(mesh.UVvertices[(count-2)*4+2].y-1)<0.001f,"arc length UV");
        }
        finally { tether.Release(); }
    }

    private static void TextureRepeat(bool repeatable)
    {
        var room = new Room(30,20);
        var tip = new PhysicalObject(new BodyChunk(V(240,100),2f)){room=room};
        var cfg = new RopeTetherConfig
        {
            RopeTextureElement = repeatable ? "repeat-rope" : "test-rope",
            RopeTextureRepeatLength = 10f
        };
        var tether = new RopeTether(room,tip,V(40,100),cfg);
        try
        {
            tether.Begin(tether.Origin);
            tether.Update(false,false);
            var mesh = Mesh(new RopeRenderer(room,tether),room,out _,out _);
            var path = new Vector2[256];
            int count = tether.Visual!.CopySecondaryRenderPath(path);
            float length = 0f;
            for (int i=1; i<count; i++) length += Vector2.Distance(path[i-1],path[i]);
            float end = mesh.UVvertices[(count-2)*4+2].y;
            Check(Math.Abs(end - (repeatable ? length/10f : 1f)) < .001f,"repeat arc");
        }
        finally { tether.Release(); }
    }

    private static void OneTickHold()
    {
        var room = new Room(30,20);
        var tip = new PhysicalObject(new BodyChunk(V(240,100),2f)){room=room};
        room.SetTile(13,5,Room.Tile.TerrainType.Solid);
        var t = new RopeTether(room,tip,V(40,100),new RopeTetherConfig());
        RopeSpearProductionPolicy.Apply(t);
        try
        {
            t.Begin(t.Origin); t.Update(true,false);
            var renderer = new RopeRenderer(room,t);
            var mesh = Mesh(renderer,room,out var camera,out var leaser);
            Check(mesh.isVisible,"initial rope");
            var old = mesh.vertices[0];
            room.game.clock++;
            renderer.DrawSprites(leaser,camera,0.5f,V(2,3));
            Check(mesh.isVisible && Vector2.Distance(mesh.vertices[0],old-V(2,3))<0.001f,"hold camera");
            room.game.clock++;
            renderer.DrawSprites(leaser,camera,0.5f,Vector2.zero);
            Check(!mesh.isVisible,"hold expired");
            t.Update(false,false);
            renderer.DrawSprites(leaser,camera,0.5f,Vector2.zero);
            Check(mesh.isVisible,"resume");
            room.game.clock++;
            tip.firstChunk.pos=V(270,110);
            t.Update(false,false);
            renderer.DrawSprites(leaser,camera,0.5f,Vector2.zero);
            Check(t.RouteSuspended && mesh.isVisible,"blocked endpoint hold");
            room.game.clock++;
            tip.firstChunk.pos=V(240,100);
            t.Update(false,false);
            renderer.DrawSprites(leaser,camera,0.5f,Vector2.zero);
            Check(!t.RouteSuspended && mesh.isVisible,"blocked endpoint recovery");
            t.Release();
            renderer.DrawSprites(leaser,camera,0.5f,Vector2.zero);
            Check(!mesh.isVisible,"released rope");
        }
        finally {if(t.IsActive)t.Release();}
    }

    private static void EntryAnimation()
    {
        foreach(int deadline in new[]{3,6})
        {
            var room = new Room(30,20);
            var tip = new PhysicalObject(new BodyChunk(V(440,100),2f)){room=room};
            var t = new RopeTether(room,tip,V(40,100),new RopeTetherConfig());
            RopeSpearProductionPolicy.Apply(t);
            try
            {
                t.Begin(t.Origin); t.StartReel(true);
                for(int i=1;i<=deadline;i++)
                {
                    float old=t.ReelProgress;
                    room.game.clock++;
                    t.AdvanceEntryReel(i,deadline==3 && i==3);
                    t.Update(false,false);
                    if(i<deadline) Check(t.IsActive && t.ReelProgress>0 && t.ReelProgress<old,"entry progress");
                }
                Check(t.State==RopeTetherState.Returned,"entry deadline");
            }
            finally {if(t.IsActive)t.Release();}
        }
    }

    private static void RendererConsumer()
    {
        var oldAuthority = RopeSyncBridge.IsLocalOverride; var oldSink = RopeSyncBridge.DataSink;
        RopeSyncBridge.IsLocalOverride = null; RopeSyncBridge.DataSink = null;
        var room = new Room(30, 20);
        var cfg = new RopeTetherConfig();
        var tip = new PhysicalObject(new BodyChunk(V(240, 100), 2f)) { room = room };
        var tether = new RopeTether(room, tip, V(40, 100), cfg);
        try
        {
            tether.Begin(tether.Origin);
            for (int tick = 0; tick < 80; tick++) { room.game.clock++; tether.Update(true, false); }
            Check(tether.Visual!.IsValid && tether.Visual.SecondaryLength > tether.RopeLength, "生产门面未产生松弛外观");
            var route = tether.Visual.CapturePositions(); float length = tether.RopeLength;
            var renderer = new RopeRenderer(room, tether);
            var mesh = Mesh(renderer, room, out var camera, out var leaser);
            var expected = new Vector2[256]; int count = tether.Visual.CopySecondaryRenderPath(expected);
            Check(mesh.isVisible && count > route.Length, "Renderer未消费已认证二级链");
            var shape = expected.Take(count).ToArray();
            for (int k = 0; k < 50; k++)
            {
                float t = k / 49f;
                renderer.DrawSprites(leaser, camera, t, Vector2.zero);
                int rendered = tether.Visual.CopySecondaryRenderPath(expected, t);
                for (int i = 0; i < rendered - 1; i++)
                    Check(Vector2.Distance((mesh.vertices[i * 4] + mesh.vertices[i * 4 + 1]) * 0.5f, expected[i]) < 0.0001f,
                        "Draw未消费同timeStacker的认证链");
            }
            tether.Visual.CopySecondaryRenderPath(expected);
            Check(expected.Take(count).SequenceEqual(shape) && tether.Visual.CapturePositions().SequenceEqual(route)
                && tether.RopeLength == length, "绘制改变了外观缓存或权威路线");
            // 单独绳尾接管只隐藏显示，绝不撤销证书或同步形状。
            tether.Visual.SuppressRendering = true;
            renderer.DrawSprites(leaser, camera, 0.5f, Vector2.zero);
            Check(!mesh.isVisible && tether.Visual.IsValid && tether.Visual.CanDraw
                && tether.Visual.CapturePositions().SequenceEqual(route), "收尾隐藏污染权威路线");
        }
        finally { tether.Release(); RopeSyncBridge.IsLocalOverride = oldAuthority; RopeSyncBridge.DataSink = oldSink; }
    }

    private static void RendererInterpolation()
    {
        var oldAuthority = RopeSyncBridge.IsLocalOverride; var oldSink = RopeSyncBridge.DataSink;
        RopeSyncBridge.IsLocalOverride = null; RopeSyncBridge.DataSink = null;
        var room = new Room(30, 20);
        var cfg = new RopeTetherConfig { MaxLength = 600, SecondaryGravity = 0.1f };
        var a = V(40, 100); var b = V(160, 100);
        var tip = new PhysicalObject(new BodyChunk(b, 2)) { room = room };
        var tether = new RopeTether(room, tip, a, cfg);
        try
        {
            tether.Begin(a); var visual = tether.Visual!; var control = new SoftRopeVisual(32); control.SnapTo(a, b);
            var previous = new Vector2[256]; var current = new Vector2[256]; var timed = new Vector2[256];
            for (int tick = 0; tick < 12; tick++)
            {
                room.game.clock++; visual.Step(room, a, b, 300, cfg); control.Step(room, a, b, 300, cfg);
            }
            int count = visual.CopySecondaryRenderPath(previous);
            // 留在布局滞回带内，专门验证有对应采样的移动插值，而非布局降级分支。
            b += V(0.25f, 1); tip.firstChunk.pos = b; room.game.clock++;
            visual.Step(room, a, b, 300, cfg); control.Step(room, a, b, 300, cfg);
            Check(visual.SecondaryFallbacks == 0 && visual.CopySecondaryRenderPath(current) == count,
                "移动 Renderer 反例未取得真实同布局过渡证书");
            var authority = visual.CapturePositions(); var snapshot = visual.CaptureSnapshotPositions();
            float authorityLength = visual.Length, secondaryLength = visual.SecondaryLength;
            int tests = visual.SecondaryColliderTests, queries = visual.SecondaryWorldQueries, fallbacks = visual.SecondaryFallbacks;
            long tiles = visual.TerrainTileChecks;
            var renderer = new RopeRenderer(room, tether);
            var mesh = Mesh(renderer, room, out var camera, out var leaser);
            foreach (float t in new[] { 0f, 0.5f, 1f })
            {
                renderer.DrawSprites(leaser, camera, t, Vector2.zero);
                Check(visual.CopySecondaryRenderPath(timed, t) == count, "插值改变完整链布局");
                for (int i = 0; i < count - 1; i++)
                {
                    var expectedA = previous[i] + (current[i] - previous[i]) * t;
                    var expectedB = previous[i + 1] + (current[i + 1] - previous[i + 1]) * t;
                    Check(Vector2.Distance((mesh.vertices[i * 4] + mesh.vertices[i * 4 + 1]) * 0.5f, expectedA) < 0.0001f
                        && Vector2.Distance((mesh.vertices[i * 4 + 2] + mesh.vertices[i * 4 + 3]) * 0.5f, expectedB) < 0.0001f,
                        "真实移动Draw time=" + t + " 段=" + i + " 没有正确前后插值");
                }
            }
            for (int i = 0; i < 1000; i++) renderer.DrawSprites(leaser, camera, i % 3 * 0.5f, Vector2.zero);
            visual.CopySecondaryRenderPath(timed);
            Check(timed.Take(count).SequenceEqual(current.Take(count)) && visual.CapturePositions().SequenceEqual(authority)
                && visual.CaptureSnapshotPositions().SequenceEqual(snapshot) && visual.Length == authorityLength
                && visual.SecondaryLength == secondaryLength && visual.SecondaryColliderTests == tests
                && visual.SecondaryWorldQueries == queries && visual.SecondaryFallbacks == fallbacks
                && visual.TerrainTileChecks == tiles, "多Draw改变模拟/证书/快照或触发地形查询");
            // 时钟已经推进但尚无 Update，Draw 不得调用带整行地形校验副作用的版本 getter。
            room.game.clock++; renderer.DrawSprites(leaser, camera, 0f, Vector2.zero);
            Check(visual.TerrainTileChecks == tiles, "过期证书Draw偷偷触发整行地形查询");
            Check(!mesh.isVisible && visual.CopySecondaryRenderPath(timed, 0f) == 0,
                "缺少同clock当前证书应隐藏，不能无条件返回旧弯曲链");
            visual.Step(room, a, b, 300, cfg); control.Step(room, a, b, 300, cfg);
            visual.CopySecondaryRenderPath(timed); control.CopySecondaryRenderPath(previous);
            Check(timed.Take(count).SequenceEqual(previous.Take(count)), "多Draw改变下一Update积分结果");
        }
        finally { tether.Release(); RopeSyncBridge.IsLocalOverride = oldAuthority; RopeSyncBridge.DataSink = oldSink; }
    }

    private static void FullCapacityEffect()
    {
        var room = new Room(100, 30);
        var path = Enumerable.Range(0, 256).Select(i => V(40 + i * 2, 100 + (i % 2))).ToArray();
        path[255] = path[254];
        var cfg = new RopeTetherConfig { PipeReelVisualSpeed = 1f };
        Check(RopeReelEffect.TryCreate(room, path, path.Length, cfg, 1.6f, out var effect), "256点收尾捕获失败");
        var mesh = Mesh(effect!, room, out var camera, out var leaser);
        Check(mesh.isVisible && mesh.vertices.Length == 255 * 4, "收尾mesh容量不足");
        // 四个截面顶点的中心必须落到每个输入端点，重复尾点不能丢。
        for (int i = 0; i < 255; i++)
        {
            var start = (mesh.vertices[i * 4] + mesh.vertices[i * 4 + 1]) * 0.5f;
            var end = (mesh.vertices[i * 4 + 2] + mesh.vertices[i * 4 + 3]) * 0.5f;
            Check(Vector2.Distance(start, path[i]) < 0.0001f && Vector2.Distance(end, path[i + 1]) < 0.0001f,
                "收尾mesh截断支点或绳尾 " + i);
        }
        var before = mesh.vertices.ToArray();
        for (int k = 0; k < 50; k++) effect!.DrawSprites(leaser, camera, k / 49f, Vector2.zero);
        Check(mesh.vertices.SequenceEqual(before), "收尾在Draw中缩短");
        for (int k = 0; k < 80; k++) { room.game.clock++; effect!.Update(true); }
        effect!.DrawSprites(leaser, camera, 1f, Vector2.zero);
        Check(effect.slatedForDeletetion && !mesh.isVisible, "收尾缺少有限生命周期");
    }

    private static void DetachedEffect()
    {
        var oldAuthority = RopeSyncBridge.IsLocalOverride; RopeSyncBridge.IsLocalOverride = null;
        var room = new Room(20, 20); var cfg = new RopeTetherConfig { SecondaryPhysics = false, PipeReelVisualSpeed = 10f };
        var tip = new PhysicalObject(new BodyChunk(V(140, 100), 2f)) { room = room };
        var tether = new RopeTether(room, tip, V(40, 100), cfg);
        try
        {
            tether.Begin(tether.Origin);
            var capture = new Vector2[256]; int count = tether.Visual!.CopySecondaryRenderPath(capture);
            Check(RopeReelEffect.TryCreate(room, capture, count, cfg, 1.6f, out var effect), "独立收尾捕获失败");
            tether.Release(); var position = tip.firstChunk.pos; var velocity = tip.firstChunk.vel;
            effect!.Update(true);
            var mesh = Mesh(effect, room, out _, out _);
            Check(mesh.isVisible && !effect.slatedForDeletetion, "Release截断独立收尾动画");
            Check(Vector2.Distance((mesh.vertices[2] + mesh.vertices[3]) * 0.5f, V(130, 100)) < 0.0001f,
                "独立收尾未按捕获弧长收回10像素");
            Check(tip.firstChunk.pos.Equals(position) && tip.firstChunk.vel.Equals(velocity) && !tether.IsActive,
                "独立cosmetic重新施力/移动/激活物品");
        }
        finally { tether.Release(); RopeSyncBridge.IsLocalOverride = oldAuthority; }
    }

    private static void TerrainChange()
    {
        var room = new Room(20, 20); var path = new[] { V(40, 21.62f), V(240, 21.62f) };
        for (int x = 0; x < 20; x++) room.SetTile(x, 0, Room.Tile.TerrainType.Solid);
        var cfg = new RopeTetherConfig();
        Check(RopeReelEffect.TryCreate(room, path, 2, cfg, 1.6f, out var effect), "合法贴地链无法捕获");
        var mesh = Mesh(effect!, room, out var camera, out var leaser);
        room.SetTile(5, 1, Room.Tile.TerrainType.Solid); room.game.clock++;
        effect!.Update(true); effect.DrawSprites(leaser, camera, 1f, Vector2.zero);
        Check(effect.slatedForDeletetion && !mesh.isVisible, "地形版本变化后继续显示旧收尾证书");
    }

    private static void RoomChange()
    {
        var room = new Room(20, 20); var path = new[] { V(40, 100), V(240, 100) };
        Check(RopeReelEffect.TryCreate(room, path, 2, new RopeTetherConfig(), 1.6f, out var effect), "房间身份用例捕获失败");
        effect!.room = new Room(20, 20); effect.Update(true);
        Check(effect.slatedForDeletetion, "独立收尾迁移到新房间");
    }

    private sealed class EmptyWorld : IRopeCollisionWorld, IRopeWorldState
    {
        public long GeometryVersion => 1;
        public bool HasDynamicColliders => false;
        public void Query(Vector2 min, Vector2 max, List<RopeCollider> result) { }
        public void BeginSubstep(float from, float to) { }
        public void FreezeMotion() { }
    }

    private static void OtherSpanMaterialWake()
    {
        var world = new EmptyWorld(); var secondary = new RopeSecondaryVisual();
        var path = new[] { V(0, -100), V(0, 0), V(100, 0), V(100, -100) };
        var cfg = new RopeTetherConfig { MaxLength = 360f };
        for (int i = 0; i < 200; i++) secondary.Step(world, path, 360f, 1.6f, cfg);
        Check(secondary.SleepingSpans > 0, "材料份额反例没有进入休眠");
        path[0] = V(0, -150);
        secondary.Step(world, path, 360f, 1.6f, cfg);
        Check(secondary.Length <= 360.002f, "其他端跨拉长后休眠内跨未收紧，总外观长=" + secondary.Length);
    }

    private static void StaticFloorSleep2000()
    {
        var room = new Room(30, 20); var cfg = new RopeTetherConfig();
        for (int x = 0; x < 30; x++) room.SetTile(x, 0, Room.Tile.TerrainType.Solid);
        var world = new RoomRopeCollisionWorld(room); world.BeginRouteFrame(cfg);
        var secondary = new RopeSecondaryVisual(); var route = new[] { V(50, 45), V(250, 45) };
        var buffer = new Vector2[256];
        for (int tick = 0; tick < 100; tick++) { room.game.clock++; secondary.Step(world, route, 420f, 1.6f, cfg); }
        Check(secondary.SleepingSpans == 1, "贴地外观未进入休眠");
        int count = secondary.CopyTo(buffer); var frozen = buffer.Take(count).ToArray(); long queries = world.QueryCalls;
        long builds = world.TileBuilds;
        for (int tick = 0; tick < 2000; tick++)
        {
            room.game.clock++; secondary.Step(world, route, 420f, 1.6f, cfg);
            Check(secondary.CopyTo(buffer) == count && secondary.SleepingSpans == 1, "静止贴地外观反复唤醒");
            for (int i = 0; i < count; i++)
                Check(buffer[i].x == frozen[i].x && buffer[i].y == frozen[i].y && buffer[i].y >= 21.6f,
                    "静止贴地出现抖动或进入实体");
        }
        Check(world.QueryCalls == queries && world.TileBuilds == builds, "外观休眠仍反复查询/重建地形形状");
        Console.WriteLine($"  二级贴地静止2000tick：Query增量={world.QueryCalls - queries}，TileBuilds增量={world.TileBuilds - builds}，显示点={count}；仅离线桩");
    }

    private static void ActiveWarmZeroAllocation()
    {
        var world = new EmptyWorld(); var cfg = new RopeTetherConfig(); var secondary = new RopeSecondaryVisual();
        var route = new[] { V(50, 100), V(250, 100) }; var buffer = new Vector2[256];
        for (int i = 0; i < 200; i++)
        {
            route[0].x = 50 + (float)Math.Sin(i * 0.2) * 0.1f;
            secondary.Step(world, route, 420f, 1.6f, cfg); secondary.CopyTo(buffer);
        }
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 2048; i++)
        {
            route[0].x = 50 + (float)Math.Sin(i * 0.2) * 0.1f;
            secondary.Step(world, route, 420f, 1.6f, cfg); secondary.CopyTo(buffer);
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Check(secondary.Length > 200f && allocated == 0, "实际活动松绳预热后仍逐帧分配=" + allocated);
        Console.WriteLine($"  二级活动松绳预热后2048步：线程新增分配={allocated}；不代表探索新地形或真实Unity/Futile分配");
    }

    private static void RoomFloorMotion2000()
    {
        var room = new Room(30, 20); var cfg = new RopeTetherConfig();
        for (int x = 0; x < 30; x++) room.SetTile(x, 0, Room.Tile.TerrainType.Solid);
        var visual = new SoftRopeVisual(32); var buffer = new Vector2[256];
        visual.SnapTo(V(50, 50), V(250, 50));
        int peakTests = 0, fallbacks = 0; float peakLength = 0f;
        for (int tick = 0; tick < 2000; tick++)
        {
            room.game.clock++;
            var a = V(50 + (float)Math.Sin(tick * 0.07) * 10, 50 + (float)Math.Sin(tick * 0.11) * 20);
            var b = V(250 + (float)Math.Cos(tick * 0.08) * 10, 50 + (float)Math.Cos(tick * 0.09) * 20);
            visual.Step(room, a, b, 420f, cfg);
            Check(visual.IsValid && visual.Count == 2, "外观地面运动改变了无拐角权威直线 " + tick);
            int count = visual.CopySecondaryRenderPath(buffer);
            Check(count >= 2 && buffer[0].Equals(a) && buffer[count - 1].Equals(b), "外观端点脱钉 " + tick);
            double arc = 0d;
            for (int i = 0; i < count; i++)
            {
                // 平地完整线段最低y等于两端最低y，是独立解析净空检查而非生产碰撞调用。
                Check(buffer[i].y >= 21.6f - 0.00001f, "最终可见段进入平地实体 " + tick);
                if (i > 0)
                {
                    double x = (double)buffer[i].x - buffer[i - 1].x;
                    double y = (double)buffer[i].y - buffer[i - 1].y;
                    arc += Math.Sqrt(x * x + y * y);
                }
            }
            Check(arc <= 420.002d && visual.SecondaryColliderTests <= 2048, "外观材料或碰撞预算越界 " + tick);
            peakTests = Math.Max(peakTests, visual.SecondaryColliderTests);
            peakLength = Math.Max(peakLength, (float)arc); fallbacks += visual.SecondaryFallbacks;
        }
        Console.WriteLine($"  二级Room运动2000tick：最大窄相测试={peakTests}，最大可见弧长={peakLength:F3}，降级={fallbacks}；仅离线桩，不代表FPS");
    }

    private static void PipeWideRoomQueryGuard()
    {
        var room = new Room(5000, 10); var cfg = new RopeTetherConfig();
        // 观察者与效果共享同一房间行缓存，可检出效果偷偷扫描整行而不是只看自身Query计数。
        var observer = new RoomRopeCollisionWorld(room); observer.BeginRouteFrame(cfg);
        var route = new[] { V(40, 100), V(440, 100) };
        bool created = RopeReelEffect.TryCreate(room, route, 2, cfg, 1.6f, out var effect);
        try
        {
            Check(!created && effect is null && observer.TileChecks == 0 && observer.TileBuilds == 0,
                "独立收尾绕过宽房间新增查询格预算，扫描格数=" + observer.TileChecks);
        }
        finally { effect?.Destroy(); }
    }

    private static void ExactRoomQueryUnion()
    {
        var room = new Room(1363, 20);
        var cfg = new RopeTetherConfig { SecondaryMaxSag = 20 };
        var world = new RoomRopeCollisionWorld(room); world.BeginRouteFrame(cfg);
        var secondary = new RopeSecondaryVisual(); var route = new[] { V(40, 118.3f), V(240, 118.3f) };
        var buffer = new Vector2[256];
        for (int i = 0; i < 200; i++) { room.game.clock++; secondary.Step(world, route, 420, 1.6f, cfg); }
        int count = secondary.CopyTo(buffer); float middleY = buffer[count / 2].y;
        route[0] += V(0, 0.2f); route[1] += V(0, 0.2f); room.game.clock++;
        secondary.Step(world, route, 420, 1.6f, cfg);
        Check(secondary.ReservedRoomQueryCells == 8190 && secondary.WorldQueries == 1 && secondary.Fallbacks == 0,
            "真实样本并集只需8190格，旧真实点重复加振幅导致预算降级：reserved=" + secondary.ReservedRoomQueryCells + " reason=" + secondary.Reason);
        Check(secondary.CopyTo(buffer) == count && buffer[count / 2].y < 101,
            "玩家上移0.2立即退回绿直线，未继承下垂状态");
        Check(Math.Abs(buffer[count / 2].y - middleY - 0.2f) < 1, "合法微动幅度突变");
        cfg.SecondaryColliderBudget = 0; room.game.clock++; secondary.Step(world, route, 420, 1.6f, cfg);
        Check(secondary.WorldQueries == 0 && secondary.Reason == "ColliderBudget", "预算临时归零原因不明确");
        cfg.SecondaryColliderBudget = 2048; room.game.clock++; secondary.Step(world, route, 420, 1.6f, cfg);
        secondary.CopyTo(buffer); Check(buffer[count / 2].y < 101, "Room预算恢复从0重新下垂");
        route[0] += V(0, 60); route[1] += V(0, 60); room.game.clock++;
        secondary.Step(world, route, 420, 1.6f, cfg);
        Check(secondary.Reason == "QueryBudget" && secondary.WorldQueries == 0,
            "真实过大运动查询框仍必须拒绝，不能用旧证书冒充验收");
        secondary.CopyTo(buffer); Check(buffer[count / 2].y == route[0].y,
            "查询预算拒绝时不得重钉并显示未经认证的旧振幅");
        route[0] -= V(0, 60); route[1] -= V(0, 60);
        // 返回的第一tick旧直链仍在高处，完整运动框可再次超预算；下一tick静态可重新认证。
        for (int i = 0; i < 2; i++) { room.game.clock++; secondary.Step(world, route, 420, 1.6f, cfg); }
        secondary.CopyTo(buffer);
        Check(buffer[count / 2].y < 101 && secondary.WorldQueries == 1,
            "短暂QueryBudget失效恢复删除了潜在下垂状态");
    }

    private static void CurrentDrawCertificate()
    {
        var room = new Room(30, 20); var cfg = new RopeTetherConfig();
        var visual = new SoftRopeVisual(32); var a = V(40, 100); var b = V(240, 100);
        visual.SnapTo(a, b);
        for (int i = 0; i < 80; i++) { room.game.clock++; visual.Step(room, a, b, 420, cfg); }
        cfg.SecondaryExtraPoints = 7; room.game.clock++; visual.Step(room, a, b, 420, cfg);
        var current = new Vector2[256]; var timed = new Vector2[256]; int count = visual.CopySecondaryRenderPath(current);
        Check(count == 9 && visual.SecondaryFallbacks > 0, "布局改变反例没有生成合法当前链");
        long tiles = visual.TerrainTileChecks; int tests = visual.SecondaryColliderTests, queries = visual.SecondaryWorldQueries;
        for (int i = 0; i < 200; i++)
        {
            Check(visual.CopySecondaryRenderPath(timed, i % 3 * 0.5f) == count
                && timed.Take(count).SequenceEqual(current.Take(count)),
                "插值证书失效不等于同clock当前静态链失效");
        }
        float max = cfg.MaxLength; cfg.MaxLength = 201;
        Check(visual.SecondaryLength > cfg.MaxLength && visual.CopySecondaryRenderPath(timed) == 0
            && visual.CopySecondaryRenderPath(timed, 1) == 0,
            "材料上限缩至超料不能无条件显示当前旧曲链");
        Check(visual.CopyRenderPath(timed, 16, 0.5f, 1.6f) == visual.Count,
            "默认基础CopyRenderPath语义不得改变");
        cfg.MaxLength = max;
        Check(visual.CopySecondaryRenderPath(timed) == count && timed.Take(count).SequenceEqual(current.Take(count)),
            "只读材料撤销不应修改潜在历史/当前缓存");
        Check(visual.TerrainTileChecks == tiles && visual.SecondaryColliderTests == tests && visual.SecondaryWorldQueries == queries,
            "证书判断在Draw中查询/积分");
    }

    private static void FacadeRejectedHistory()
    {
        var room = new Room(30, 20); var cfg = new RopeTetherConfig();
        var visual = new SoftRopeVisual(32); var a = V(40, 100); var b = V(240, 100); var buffer = new Vector2[256];
        visual.SnapTo(a, b);
        for (int i = 0; i < 80; i++) { room.game.clock++; visual.Step(room, a, b, 420, cfg); }
        int count = visual.CopySecondaryRenderPath(buffer); float oldY = buffer[count / 2].y;
        int operations = cfg.RouteMaxOperations; cfg.RouteMaxOperations = 0;
        room.game.clock++; visual.Step(room, a + V(0.2f, 0), b, 420, cfg);
        Check(!visual.IsValid && visual.CopySecondaryRenderPath(buffer) == 0 && visual.SecondaryReason == "RouteRejected",
            "最终权威认证失败须隐藏但不能清空动力历史");
        cfg.RouteMaxOperations = operations; room.game.clock++; visual.Step(room, a, b, 420, cfg);
        count = visual.CopySecondaryRenderPath(buffer);
        Check(visual.IsValid && count > 2 && buffer[count / 2].y < oldY + 5,
            "最终认证失败恢复后重新从直线缓慢下垂");
        room.game.clock++; visual.CertifyRoute(room, a + V(0.1f, 0), b, cfg);
        int pendingCount = visual.CopySecondaryRenderPath(buffer);
        Check(pendingCount == 0 && visual.CopySecondaryRenderPath(buffer, 0.5f) == 0,
            "前置pending不得泄露旧二级链或闪回权威直段");
        long tiles = visual.TerrainTileChecks;
        room.game.clock++;
        Check(visual.CopySecondaryRenderPath(buffer) == 0 && visual.CopySecondaryRenderPath(buffer, 1f) == 0
            && visual.TerrainTileChecks == tiles, "提前退出跨tick仍只能隐藏，Draw不得补积分或查询");
        visual.Step(room, a + V(0.1f, 0), b, 420, cfg);
        count = visual.CopySecondaryRenderPath(buffer);
        Check(count > 2 && buffer[count / 2].y < oldY + 5,
            "pending恢复最终提交应继承潜在下垂而不是从零开始");
    }

    private static void WideRoomQueryGuard()
    {
        var room = new Room(5000, 10); var cfg = new RopeTetherConfig { SecondaryColliderBudget = 1 };
        var world = new RoomRopeCollisionWorld(room); world.BeginRouteFrame(cfg);
        var secondary = new RopeSecondaryVisual(); var route = new[] { V(40, 100), V(440, 100) };
        secondary.Step(world, route, 420f, 1.6f, cfg);
        Check(world.QueryCalls == 0 && world.TileChecks == 0 && secondary.Fallbacks > 0
            && secondary.ReservedRoomQueryCells <= 8192 && Math.Abs(secondary.Length - 400f) < 0.001f,
            "零碰撞体掩盖了巨大房间的新整行扫描，或查询成本降级改变了原直段");
    }

    private static void WidthChangeBetweenStepAndDraw()
    {
        var room = new Room(20, 20);
        for (int x = 0; x < 20; x++) room.SetTile(x, 0, Room.Tile.TerrainType.Solid);
        var cfg = new RopeTetherConfig(); var visual = new SoftRopeVisual(32);
        // 新Thickness+Padding+Guard也必须让权威端点合法，避免把路线拒绝误当二级宽度更新。
        visual.SnapTo(V(40, 22.1f), V(64, 22.1f)); visual.Step(room, V(40, 22.1f), V(64, 22.1f), 25f, cfg);
        var output = new Vector2[256]; int count = visual.CopySecondaryRenderPath(output);
        Check(visual.IsValid && count > 2 && output.Take(count).Min(p => p.y) < 22.1f, "线宽反例未产生已认证下垂");
        float certified = visual.RenderHalfWidth(cfg);
        cfg.Thickness = 1.8f;
        Check(visual.RenderHalfWidth(cfg) <= certified, "Step到Draw之间增大线宽绕过二级净空证书");
        room.game.clock++; visual.Step(room, V(40, 22.1f), V(64, 22.1f), 25f, cfg);
        Check(visual.IsValid && Math.Abs(visual.RenderHalfWidth(cfg) - 1.8f) < 0.0001f, "下一tick线宽未重新认证更新");
    }

    private sealed class ThrowingWorld : IRopeCollisionWorld, IRopeWorldState
    {
        public long GeometryVersion => 1;
        public bool HasDynamicColliders => false;
        public void Query(Vector2 min, Vector2 max, List<RopeCollider> result) => throw new InvalidOperationException("模拟二级查询异常");
        public void BeginSubstep(float from, float to) { }
        public void FreezeMotion() { }
    }

    private static void QueryErrorFallback()
    {
        var path = new[] { V(40, 100), V(240, 100) }; var original = path.ToArray();
        var secondary = new RopeSecondaryVisual();
        secondary.Step(new ThrowingWorld(), path, 420f, 1.6f, new RopeTetherConfig());
        var output = new Vector2[256]; int count = secondary.CopyTo(output);
        Check(count == 0 && path.SequenceEqual(original)
            && secondary.Failure == nameof(InvalidOperationException) && secondary.Reason == "Exception" && secondary.Fallbacks == 1,
            "二级查询异常应单独隐藏未认证显示，不能篡改权威路线或伪造证书");
    }

    private static void PausedRoomExpiry(int startClock)
    {
        var room = new Room(20, 20); room.game.clock = startClock;
        var path = new[] { V(40, 100), V(240, 100) };
        Check(RopeReelEffect.TryCreate(room, path, 2, new RopeTetherConfig(), 1.6f, out var effect), "时钟用例捕获失败");
        var mesh = Mesh(effect!, room, out var camera, out var leaser);
        Check(mesh.isVisible, "时钟用例初始不可见");
        // 不更新旧房间效果，推进游戏时钟；返回时Draw也必须立即隐藏过期链。
        room.game.clock = unchecked(startClock + 81);
        effect!.DrawSprites(leaser, camera, 0.5f, Vector2.zero);
        Check(!mesh.isVisible, "暂停房间返回后重播过期收尾");
        effect.Update(true);
        Check(effect.slatedForDeletetion, "过期收尾未结束生命周期");
    }

    private static void FrozenConfigAndBudget()
    {
        var room = new Room(20, 20); var path = new[] { V(40, 100), V(140, 100), V(240, 100) };
        var cfg = new RopeTetherConfig { PipeReelVisualSpeed = 10f, RefreshFromOptions = _ => throw new Exception("不应调用原实体配置委托") };
        Check(RopeReelEffect.TryCreate(room, path, 3, cfg, 1.6f, out var effect), "配置冻结捕获失败");
        cfg.PipeReelVisualSpeed = 120f; cfg.RouteMaxColliderTests = 0;
        effect!.Update(true);
        var mesh = Mesh(effect, room, out _, out _);
        Check(mesh.isVisible && !effect.slatedForDeletetion, "效果读取了后来的配置或委托");
        Check(Vector2.Distance((mesh.vertices[6] + mesh.vertices[7]) * 0.5f, V(230, 100)) < 0.0001f, "收尾速度未冻结");
        cfg.RouteMaxColliderTests = 8192; cfg.RouteMaxOperations = 1;
        Check(!RopeReelEffect.TryCreate(room, path, 3, cfg, 1.6f, out _), "收尾查询预算未保守拒绝");
    }
}
