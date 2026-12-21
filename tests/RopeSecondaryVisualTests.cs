using System;
using System.Collections.Generic;
using Tuanzi.RopeSpear;
using UnityEngine;

// 仅执行真实生产外观与门面；预期净空、段距离、扫掠凸包由本文件独立计算。
// Room/BodyChunk 是显式维护的离线数据，不验证 Unity 绘制或游戏生命周期。
internal static class RopeSecondaryVisualTests
{
    private const float Width = 0.6f;
    private const double ClearanceTolerance = 0.00002;

    internal static IEnumerable<(string Name, Action Run)> Cases
    {
        get
        {
            yield return ("warehouse-taut-never-blinks", WarehouseTaut);
            yield return ("warehouse-straight-recall-time", StraightRecall);
            yield return ("warehouse-upper-ledge-slack", UpperLedge);
            yield return ("warehouse-slack-under-platform", UnderPlatform);
            yield return ("warehouse-retrieve-over-ledge", RetrieveOverLedge);
            yield return ("warehouse-stalled-and-moving", StalledAndMoving);
            yield return ("warehouse-passive-corner", () => CornerPull(false));
            yield return ("warehouse-winch-at-corner", CornerWinch);
            yield return ("warehouse-settle-after-hand-motion", SettleAfterMotion);
            yield return ("warehouse-moving-cost", MovingCost);
            yield return ("warehouse-hand-pose-change", HandChange);
            yield return ("warehouse-shaft-sweep", ShaftSweep);
            yield return ("warehouse-catenary-equilibrium", Catenary);
            yield return ("warehouse-winch-owner-and-snapshot", Winch);
            yield return ("secondary-sag-and-endpoint-inertia", SagAndEndpointInertia);
            yield return ("secondary-complete-motion-certificate-budget-no-double-test", CompleteMotionBudget);
            yield return ("secondary-budget-exception-version-pause-history-recovery", PauseHistoryRecovery);
            yield return ("secondary-taut-to-slack-latent-history-recovery", TautHistoryRecovery);
            yield return ("secondary-local-corner-delete-ordered-span-history", LocalCornerHistory);
            yield return ("secondary-long-moving-start-stop-retains-sag", LongMovingContinuity);
            yield return ("secondary-acceleration-start-constant-stop-taut-history", EndpointAcceleration);
            yield return ("secondary-layout-hysteresis-and-settings-preserve-history", HistoryAndHysteresis);
            yield return ("secondary-layout-earlier-span-real-history-offset", EarlierSpanLayout);
            yield return ("secondary-certified-motion-interpolation-and-revocation", CertifiedInterpolation);
            yield return ("secondary-uncertified-transitions-current-state-only", UncertifiedInterpolation);
            yield return ("secondary-unissued-material-not-max-length", UnissuedMaterial);
            yield return ("secondary-multiple-spans-shared-material", SharedMaterial);
            yield return ("secondary-ordered-repeated-pivots-short-vertical", OrderedPivots);
            yield return ("secondary-128-route-plus-128-extras", FullCapacity);
            yield return ("secondary-sanitized-nan-infinity-extremes", SanitizedSettings);
            yield return ("secondary-gravity-and-damping-controls", GravityAndDamping);
            yield return ("secondary-taut-no-sag", Taut);
            yield return ("secondary-disabled-restores-authority-route", DisabledRestoresRoute);
            yield return ("secondary-floor-2000-stable-sleep-zero-query", Floor2000);
            yield return ("secondary-rectangle-between-sample-points", RectangleBetweenSamples);
            yield return ("secondary-slope-triangle-full-segments", SlopeTriangle);
            yield return ("secondary-segment-sweep-endpoint-motion", SegmentSweep);
            yield return ("secondary-segment-sweep-mixed-motion-layouts", MixedSegmentSweep);
            yield return ("secondary-display-rebuild-explicit-fallback", DisplayRebuildFallback);
            yield return ("secondary-budget-span-only-fallback", BudgetFallback);
            yield return ("secondary-mid-query-version-only-fallback", VersionDuringQuery);
            yield return ("secondary-dynamic-world-authority-only", DynamicWorld);
            yield return ("secondary-short-throw-layout-grows", LayoutGrows);
            yield return ("secondary-active-core-2048-zero-allocation", CoreZeroAllocation);
            yield return ("secondary-active-facade-2048-zero-allocation", FacadeZeroAllocation);
            yield return ("secondary-copy-read-timestacker-no-integration", ReadDoesNotIntegrate);
            yield return ("secondary-local-wall-raw-route-snapshot-isolation", LocalWallIsolation);
            yield return ("secondary-local-force-and-snapshot-on-off", LocalForceIsolation);
            yield return ("secondary-tether-one-final-step-history", TetherOneFinalStep);
            yield return ("secondary-frozen-route-no-slack-expansion", FrozenRoute);
            yield return ("secondary-remote-no-authentication-no-force", RemoteReplay);
        }
    }

    private static RopeTetherConfig Config() => new()
    {
        Thickness = Width, WrapPadding = 0.4f, MaxLength = 1000f,
        MaxWrapPoints = 126, RouteMaxNodes = 128, RouteMaxOperations = 8192,
        RouteMaxColliderTests = 16384, TerrainCollision = true, CollisionSlopes = true,
        SecondaryPhysics = true, SecondaryExtraPoints = 48, SecondarySpacing = 12f,
        SecondaryGravity = 0.42f, SecondaryDamping = 0.9f, SecondaryMaxSag = 40f,
        SecondaryColliderBudget = 2048, EnableProfiling = false,
        PayoutSpeed = 1200f, PullReleaseOver = 1000f
    };

    private static Vector2 V(float x, float y) => new(x, y);
    private static Vector2[] Rectangle(float left, float bottom, float right, float top) =>
        new[] { V(left, bottom), V(right, bottom), V(right, top), V(left, top) };
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("RopeSecondaryVisualTests：" + message);
    }
    private static bool Same(Vector2 a, Vector2 b) =>
        BitConverter.SingleToInt32Bits(a.x) == BitConverter.SingleToInt32Bits(b.x)
        && BitConverter.SingleToInt32Bits(a.y) == BitConverter.SingleToInt32Bits(b.y);
    private static void SamePath(IReadOnlyList<Vector2> actual, IReadOnlyList<Vector2> expected, string label)
    {
        Check(actual.Count == expected.Count, label + " 点数变化");
        for (int i = 0; i < expected.Count; i++) Check(Same(actual[i], expected[i]), label + " 点" + i + " 被修改");
    }
    private static Vector2[] Copy(RopeSecondaryVisual visual)
    {
        var output = new Vector2[visual.Count];
        Check(visual.CopyTo(output) == output.Length, "外观复制未返回完整点数");
        return output;
    }
    private static Vector2[] CopySecondary(SoftRopeVisual visual)
    {
        var buffer = new Vector2[256]; int count = visual.CopySecondaryRenderPath(buffer);
        var output = new Vector2[count]; Array.Copy(buffer, output, count); return output;
    }
    private static double Arc(IReadOnlyList<Vector2> points)
    {
        double total = 0;
        for (int i = 1; i < points.Count; i++)
        {
            double x = (double)points[i].x - points[i - 1].x, y = (double)points[i].y - points[i - 1].y;
            total += Math.Sqrt(x * x + y * y);
        }
        return total;
    }
    private static void Material(RopeSecondaryVisual visual, IReadOnlyList<Vector2> route, float paid, float max)
    {
        var points = Copy(visual); double length = Arc(points);
        Check(length <= Math.Max(Arc(route), Math.Min(paid, max)) + 0.002, "多个span各自重复花费共享材料，长度=" + length);
        Check(Math.Abs(length - visual.Length) < 0.002, "外观Length与最终折线不一致");
        Finite(points); Ordered(points, route);
    }
    private static void Finite(IReadOnlyList<Vector2> points)
    {
        foreach (var p in points) Check(float.IsFinite(p.x) && float.IsFinite(p.y), "输出存在NaN/Infinity");
    }
    private static void Ordered(IReadOnlyList<Vector2> points, IReadOnlyList<Vector2> route)
    {
        Check(points.Count >= route.Count && Same(points[0], route[0]) && Same(points[^1], route[^1]), "丢失路线端点");
        int next = 0;
        for (int i = 0; i < points.Count && next < route.Count; i++) if (Same(points[i], route[next])) next++;
        Check(next == route.Count, "未按每次出现的顺序保留支点（含重复点/终点）");
    }
    private static void Advance(RopeSecondaryVisual visual, StaticWorld world, Vector2[] route,
        float paid, RopeTetherConfig cfg, int ticks)
    {
        for (int i = 0; i < ticks; i++) { world.Tick++; visual.Step(world, route, paid, Width, cfg); }
    }
    private static float MidOffset(Vector2[] points, Vector2 a, Vector2 b)
    {
        int middle = points.Length / 2;
        return points[middle].y - (a.y + (b.y - a.y) * (middle / (float)(points.Length - 1)));
    }

    private static void WarehouseTaut()
    {
        var cfg = Config(); cfg.MaxLength = 420; cfg.FollowTerrainAtEndpoints = true;
        var world = new StaticWorld(); var visual = new RopeSecondaryVisual();
        var route = new[]{ V(780,320), V(542,338), V(378,338), V(378,382), V(542,382), V(566,326) };
        var buf = new Vector2[256];
        for (int i=0; i<4000; i++)
        {
            route[0] = V(660+125*MathF.Sin(i*.055f),270+88*MathF.Max(0,MathF.Sin(i*.135f)));
            if(i==1000) route=new[]{V(0,0),V(164.63f,625.8f)};
            if(i==2000) route=new[]{V(0,0),V(1184.2f,523.3f),V(1360,522.1f)};
            Advance(visual, world, route, 420, cfg, 1);
            Check(visual.CopyTo(buf, 0.5f) == visual.Count && visual.Count == route.Length && Same(buf[0],route[0]) && Same(buf[visual.Count-1],route[^1]), "拉紧绳消失 tick=" + i);
            Check(visual.CopyTo(buf) == visual.Count, "快照丢失");
        }
    }

    private static void StraightRecall()
    {
        var room = new Room(40,20);
        var tip = new PhysicalObject(new BodyChunk(V(486,150),5)){room=room};
        var t = new RopeTether(room,tip,V(100,150),Config());
        t.TipAnchor = () => tip.firstChunk.pos - V(26,0);
        t.CanCatch = () => Vector2.Distance(t.Origin,tip.firstChunk.pos)<49f;
        RopeSpearProductionPolicy.Apply(t);
        try
        {
            t.Begin(t.Origin); t.AttachFromTip(); t.DetachAnchor();
            int ticks=0;
            while(t.IsActive && ticks<60)
            {
                room.game.clock++; ticks++;
                t.Update(false,true);
                if(t.IsActive) tip.firstChunk.pos+=tip.firstChunk.vel;
            }
            Console.WriteLine($"straight recall ticks={ticks}");
            Check(t.State==RopeTetherState.Returned && ticks<=21,"straight recall");
        }
        finally { t.Release(); }
    }

    private static void UpperLedge()
    {
        foreach(bool reverse in new[]{false,true})
        foreach(float material in new[]{360f,390f})
            UpperLedge(reverse,material);
    }

    private static void UpperLedge(bool reverse,float material)
    {
        var room = new Room(36,20);
        for(int x=4;x<10;x++) room.SetTile(x,9,Room.Tile.TerrainType.Solid);
        for(int x=0;x<35;x++) room.SetTile(x,3,Room.Tile.TerrainType.Solid);
        var cfg=Config(); cfg.FollowTerrainAtEndpoints=true;
        var v=new SoftRopeVisual(32);
        var b=V(450,86);
        var start=V(192,221); v.SnapTo(reverse?b:start,reverse?start:b);
        v.Step(room,reverse?b:start,reverse?start:b,material,cfg);
        bool bent=false, straight=false;
        var last=new float[23];
        var ledge = new RopeCollider(new[]{V(80,180),V(200,180),V(200,200),V(80,200)});
        for(int i=-25;i<=112;i++)
        {
            float x=126+(i<0 ? 0 : i<=56 ? i : 112-i);
            var a=V(x,221);
            v.Step(room,reverse?b:a,reverse?a:b,material,cfg);
            if(i<0) continue;
            bent |= v.Count>2; straight |= v.Count==2;
            var line=CopySecondary(v);
            if(reverse) Array.Reverse(line);
            Check(v.IsValid && line.Length>2 && v.SecondaryLength<=material+0.01f,$"upper material {i} {v.RouteFailure} {line.Length} {v.SecondaryLength}");
            for(int j=1;j<line.Length;j++)
            {
                var p=line[j-1]; var q=line[j];
                Check(RopeCollisionGeometry.HullDistance(p,q,p,q,ledge)>=Width && Math.Min(p.y,q.y)>=80+Width,"upper collision");
                for(int k=0;k<last.Length;k++)
                {
                    float sample=200+10*k;
                    if(p.x>sample || q.x<=sample) continue;
                    float y=p.y+(q.y-p.y)*(sample-p.x)/(q.x-p.x);
                    Check(i==0 || Math.Abs(last[k]-y)<7f,$"jump x={x} at={sample} {last[k]} -> {y} count={v.Count}");
                    if(k==12 && x>151) Check(y<134f,$"sag lost x={x} y={y}");
                    last[k]=y;
                }
            }
        }
        Check(straight && bent,"upper transition missing");
    }

    private static void UnderPlatform()
    {
        var room = new Room(32,18);
        for(int x=8;x<13;x++) room.SetTile(x,6,Room.Tile.TerrainType.Solid);
        var cfg = Config(); cfg.FollowTerrainAtEndpoints = true;
        var visual = new SoftRopeVisual(32);
        var a = V(60,145); var b = V(300,80);
        visual.SnapTo(a,b);
        for(int i=0;i<25;i++) visual.Step(room,a,b,280,cfg);
        for(int i=0;i<58;i++)
        {
            a = V(60,145+(i<20 ? i : i<39 ? 38-i : i-38));
            visual.Step(room,a,b,280,cfg);
            var line = CopySecondary(visual);
            Check(visual.IsValid && line.Length>2 && visual.SecondaryLength<=280.01f, $"slack lost {i} {visual.Count} {line.Length}");
            for(int j=1;j<line.Length;j++)
                if(line[j-1].x<=160 && line[j].x>=160)
                    Check(line[j-1].y+(line[j].y-line[j-1].y)*(160-line[j-1].x)/(line[j].x-line[j-1].x)<111, $"snap {i} {visual.Count} {line.Length} {line[j-1].y} {line[j].y} {visual.SecondaryReason}");
        }
        Check(visual.Count>2,"expected obstructed chord");
        var stable = CopySecondary(visual);
        visual.Step(room,a,b,280,cfg);
        SamePath(stable, CopySecondary(visual), "stationary underpass");
        Check(visual.SecondaryWorldQueries==0,"idle underpass queries");
        visual.Step(room,a,b,200,cfg);
        SamePath(CopySecondary(visual),visual.CapturePositions(),"taut corner");
    }

    private static void RetrieveOverLedge()
    {
        foreach (var arm in new[]{V(0,26), V(-10,24), V(10,24)})
            RetrieveOverLedge(arm);
    }

    private static void RetrieveOverLedge(Vector2 arm)
    {
        var room = new Room(24,16);
        for(int x=2;x<=8;x++) for(int y=0;y<5;y++) room.SetTile(x,y,Room.Tile.TerrainType.Solid);
        var cfg = Config();
        var tip = new PhysicalObject(new BodyChunk(V(193,31),5)){room=room};
        var t = new RopeTether(room,tip,V(210,135),cfg);
        t.TipAnchor = () => tip.firstChunk.pos + arm;
        RopeSpearProductionPolicy.Apply(t);
        var guard = new RopeTipMotionGuard();
        var world = new RoomRopeCollisionWorld(room);
        try
        {
            t.Begin(t.Origin);
            t.Origin = V(65,136);
            t.Update(false,false);
            Check(t.CornerCount>0,"missing ledge");
            t.AttachFromTip(); t.DetachAnchor();
            for(int i=0;i<120 && t.IsActive;i++)
            {
                room.game.clock++;
                t.Update(false,true);
                if(!t.IsActive) break;
                var body = tip.firstChunk;
                world.BeginRouteFrame(cfg);
                body.vel -= V(0,0.9f);
                var shift = guard.ClipShaftTravel(world,body.pos-arm,body.pos+arm,body.vel,1.84f);
                body.pos += shift;
                body.vel = shift;
            }
            Check(t.State==RopeTetherState.Returned, $"ledge {tip.firstChunk.pos.x}/{tip.firstChunk.pos.y} {t.BreakReason}");
        }
        finally { t.Release(); }
    }

    private static void StalledAndMoving()
    {
        foreach (bool moving in new[]{false,true})
        foreach (bool winch in new[]{false,true})
        {
            var room = new Room(60,20);
            var cfg = Config(); cfg.MaxLength = 300f;
            var tip = new PhysicalObject(new BodyChunk(V(790,100),5)){room=room};
            var t = new RopeTether(room,tip,V(80,100),cfg);
            RopeSpearProductionPolicy.Apply(t);
            int breaks = 0;
            t.ConnectionBroken += _ => breaks++;
            try
            {
                t.Begin(t.Origin); t.AttachFromTip(); t.DetachAnchor();
                for(int i=0;i<130 && t.IsActive;i++)
                {
                    room.game.clock++;
                    tip.firstChunk.vel = Vector2.zero;
                    tip.firstChunk.pos = V(790-(moving?i:0),100+i%2);
                    t.Origin = V(80-i*0.3f,100);
                    t.Update(false,winch);
                    if(i==13 && !moving) Check(tip.firstChunk.vel.y > 1f, "no lift on stalled shaft");
                    if(i<45) Check(t.IsActive && tip.firstChunk.vel.x < 0, "no sustained pull");
                }
                Check(moving ? t.IsActive && breaks==0 : t.Broken && t.BreakReason=="Jammed" && breaks==1,"jam classification");
            }
            finally { t.Release(); }
        }
    }

    private static void CornerWinch() => CornerPull(true);
    private static void CornerPull(bool winch)
    {
        var room = new Room(20,12);
        room.SetTile(4,2,Room.Tile.TerrainType.Solid);
        room.SetTile(3,2,Room.Tile.TerrainType.Solid);
        var cfg = Config(); if (!winch) cfg.MaxLength = 5;
        var tip = new PhysicalObject(new BodyChunk(V(76,65),5)){room=room};
        var origin = V(106,15);
        var t = new RopeTether(room,tip,origin,cfg);
        t.TipAnchor = () => tip.firstChunk.pos + V(26,0);
        RopeSpearProductionPolicy.Apply(t);
        try
        {
            t.Begin(origin);
            // 先让绳路触及右上角，再把玩家移到右下方，末段几乎竖直。
            t.Origin = V(94,10);
            t.Update(false,false);
            t.AttachFromTip(); t.DetachAnchor();
            t.Update(false,winch);
            Check(t.CornerCount>0 && t.HasCurrentRoute, "绕角测试未产生真实支点");
            Check(tip.firstChunk.vel.x > 1 && tip.firstChunk.collideWithTerrain &&
                Same(tip.firstChunk.pos,V(76,65)), "尾部到角时必须沿台面拉动中心，不能搬运或只向下压");
        }
        finally { t.Release(); }
    }

    private static void SettleAfterMotion()
    {
        var cfg = Config(); cfg.FollowTerrainAtEndpoints = true;
        var route = new[]{V(0,100),V(245,110)};
        var world = new StaticWorld(); var visual = new RopeSecondaryVisual();
        Advance(visual, world, route, 245, cfg, 60);
        for(int i=0;i<5;i++)
        {
            route[0] += V(6,1);
            Advance(visual,world,route,245,cfg,1);
        }
        var moving = Copy(visual);
        Advance(visual,world,route,245,cfg,24);
        var settled = Copy(visual);
        Advance(visual,world,route,245,cfg,120);
        var final = Copy(visual);
        Check(visual.SleepingSpans == 1 && visual.WorldQueries == 0 && visual.Count <= 9, "静止后仍查询地形或细分超限");
        float max = 0, initial = 0;
        for(int j=1;j<final.Length-1;j++)
        {
            max = Math.Max(max, Vector2.Distance(settled[j],final[j]));
            initial = Math.Max(initial, Vector2.Distance(moving[j],final[j]));
        }
        Console.WriteLine($"停止时最大偏差={initial:F3} 24tick后={max:F3}px");
        Check(initial > 2 && max < 0.5f,"松绳停止后仍有明显漂移");
    }

    private static void MovingCost()
    {
        var world = new StaticWorld(Rectangle(-100,-20,400,0));
        var route = new[]{V(0,22),V(280,12)};
        var buffer = new Vector2[256];
        foreach (bool light in new[]{false,true})
        {
            var cfg = Config(); cfg.FollowTerrainAtEndpoints = light;
            var visual = new RopeSecondaryVisual();
            int nodes = 0, checks = 0;
            void Run(int ticks)
            {
                for(int k=0;k<ticks;k++)
                {
                    route[0] = V(28*MathF.Sin(k*.052f), 22+10*MathF.Sin(k*.125f));
                    Advance(visual,world,route,350,cfg,1);
                    int count = visual.CopyTo(buffer);
                    if(count<2 || (light && count>9)) throw new Exception("移动绳链点数异常");
                    nodes += count; checks += visual.ColliderTests;
                }
            }
            Run(500); nodes = checks = 0;
            var watch = new System.Diagnostics.Stopwatch();
            long start = GC.GetAllocatedBytesForCurrentThread();
            watch.Start(); Run(5000); watch.Stop();
            long allocated = GC.GetAllocatedBytesForCurrentThread() - start;
            Console.WriteLine($"light={light} 5000tick {watch.Elapsed.TotalMilliseconds:F2}ms 分配={allocated} 平均点数={nodes/5000f:F2} 平均碰撞检查={checks/5000f:F2}");
            Check(allocated == 0, "移动时发生额外分配");
        }
    }

    private static void HandChange()
    {
        var cfg = Config(); cfg.FollowTerrainAtEndpoints = true;
        var visual = new RopeSecondaryVisual();
        var floor = Rectangle(-100,-20,200,0); var world = new StaticWorld(floor);
        var route = new[]{V(0,16),V(96,10)};
        Advance(visual,world,route,150,cfg,120);
        var before = Copy(visual); route[0] += V(0,15);
        Advance(visual,world,route,150,cfg,1);
        var after = Copy(visual);
        AssertClear(after,new[]{floor},Width,"姿态切换后全段净空");
        Check(after[after.Length/2].y < before[before.Length/2].y + 4, "手势切换把整段贴地绳抬起");
        Material(visual, route, 150, cfg.MaxLength);
    }

    private static void ShaftSweep()
    {
        var wall = Rectangle(860,100,880,140);
        var world = new StaticWorld(wall);
        var guard = new RopeTipMotionGuard();
        var shift = guard.ClipShaftTravel(world,V(887,108),V(939,106),V(-30,4),1.84f);
        Check(shift.x > -5.17f && shift.x < -5.14f && shift.y == 4, "矛尾越过台阶或丢失贴墙速度");
        var across = guard.ClipShaftTravel(world,V(840,150),V(900,150),V(0,-60),1.84f);
        Check(across.y > -8.17f && across.y < -8.14f, "矛杆中部穿过地形");
    }

    private static void Catenary()
    {
        var cfg = Config(); cfg.SecondaryMaxSag=100;
        var visual = new RopeSecondaryVisual(); var route = new[]{V(-60,100),V(60,100)};
        float paid = (float)(120*Math.Sinh(1));
        Advance(visual,new StaticWorld(),route,paid,cfg,200);
        foreach(var p in Copy(visual))
            Check(Math.Abs(p.y-(100+60*(Math.Cosh(p.x/60)-Math.Cosh(1)))) < .05, "静止节点偏离悬链线");
    }

    private static void Winch()
    {
        var room = new Room(50,30); var cfg=Config(); cfg.MaxLength=300;
        var tip=new PhysicalObject(new BodyChunk(V(360,200),5)){room=room};
        var owner=new PhysicalObject(new BodyChunk(V(100,200),8)){room=room};
        var t=new RopeTether(room,tip,owner.firstChunk.pos,cfg);
        RopeSpearProductionPolicy.Apply(t); t.OwnerBodyChunk=()=>owner.firstChunk;
        owner.firstChunk.vel=V(7,3);
        try
        {
            t.Begin(owner.firstChunk.pos); t.AttachFromTip();
            for (int i=0;i<45;i++) {room.game.clock++;t.Update(false,false);}
            SamePath(t.CaptureSnapshot().ParticlePositions, CopySecondary(t.Visual!), "雨甸必须收到真实下垂");
            t.Origin=V(52,200);t.Update(false,false);
            Check(Same(owner.firstChunk.vel,V(7,3)), "插墙拉紧改变玩家速度");
            var before=tip.firstChunk.pos;t.Update(false,true);
            Check(t.Winching && tip.firstChunk.vel.x<0 && Same(before,tip.firstChunk.pos) && tip.firstChunk.collideWithTerrain, "收线必须施力并保留碰撞");
            Check(Same(owner.firstChunk.vel,V(7,3)), "收线改变玩家速度");
        }
        finally {t.Release();}
    }

    private static void CompleteMotionBudget()
    {
        var cfg = Config(); cfg.SecondaryColliderBudget = 20;
        var far = Rectangle(-1000, -1000, 1000, -500);
        var world = new StaticWorld(far) { ReturnAll = true };
        var route = new[] { V(0, 100), V(120, 100) }; var visual = new RopeSecondaryVisual();
        Advance(visual, world, route, 300, cfg, 1); var before = Copy(visual);
        Check(before.Length == 11 && visual.ColliderTests == 10, "首次完整静态证书应只使用10次测试");
        Advance(visual, world, route, 300, cfg, 1); var after = Copy(visual);
        Check(visual.ColliderTests == 10 && visual.Fallbacks == 0 && after[5].y < before[5].y - 0.1f,
            "20次预算被旧/base/候选/最终重复认证耗尽，已验收候选失忆");
        AssertSweepClear(before, after, far, Width);
        var timed = new Vector2[visual.Count]; visual.CopyTo(timed, 0.5f);
        AssertClear(timed, new[] { far }, Width, "预算证书插值全段");
        Near(timed[5], (before[5] + after[5]) * 0.5f, "完整成功证书必须同时允许插值");
    }

    private static void PauseHistoryRecovery()
    {
        var cfg = Config(); var world = new StaticWorld(); var visual = new RopeSecondaryVisual();
        var route = new[] { V(0, 100), V(120, 100) };
        Advance(visual, world, route, 300, cfg, 60);
        float initial = Amplitude(Copy(visual), route[0], route[1]).y;
        cfg.SecondaryColliderBudget = 0;
        for (int i = 0; i < 8; i++)
        {
            route[0] += V(0.2f, 0); route[1] += V(0.2f, 0);
            Advance(visual, world, route, 300, cfg, 1);
            Check(Math.Abs(MidOffset(Copy(visual), route[0], route[1])) < 0.00001f
                && visual.Reason == "ColliderBudget", "预算暂停不得显示未认证曲链，必须明确原因");
        }
        cfg.SecondaryColliderBudget = 2048; Advance(visual, world, route, 300, cfg, 1);
        Check(Amplitude(Copy(visual), route[0], route[1]).y < initial * 0.8f, "短暂零预算恢复振幅从0重启");
        world.ThrowOnQuery = true; route[0] += V(0.1f, 0);
        Advance(visual, world, route, 300, cfg, 1);
        Check(visual.Count == 0 && visual.Reason == "Exception", "异常不能显示未经认证的链");
        Advance(visual, world, route, 300, cfg, 1);
        Check(Amplitude(Copy(visual), route[0], route[1]).y < initial * 0.7f, "查询异常删除动力历史");
        world.ChangeVersionOnQuery = true; route[0] += V(0.1f, 0);
        Advance(visual, world, route, 300, cfg, 1);
        Check(visual.Count == 0 && visual.Reason == "WorldChanged", "查询中版本变化不能提交旧候选");
        Advance(visual, world, route, 300, cfg, 1);
        Check(Amplitude(Copy(visual), route[0], route[1]).y < initial * 0.7f, "版本撤销删除潜在振幅");
        Material(visual, route, 300, cfg.MaxLength);
    }

    private static void TautHistoryRecovery()
    {
        var cfg = Config(); var world = new StaticWorld(); var visual = new RopeSecondaryVisual();
        var route = new[] { V(0, 100), V(120, 100) };
        Advance(visual, world, route, 300, cfg, 80);
        float initial = Amplitude(Copy(visual), route[0], route[1]).y;
        for (int i = 0; i < 20; i++)
        {
            route[0] += V(0.25f, 0); route[1] += V(0.25f, 0);
            Advance(visual, world, route, 120, cfg, 1);
            Check(visual.Reason == "Taut" && visual.WorldQueries == 0, "无余料只能画直线且不查询");
            Material(visual, route, 120, cfg.MaxLength);
        }
        route[0] += V(0.25f, 0); route[1] += V(0.25f, 0);
        Advance(visual, world, route, 300, cfg, 1);
        Check(Amplitude(Copy(visual), route[0], route[1]).y < initial * 0.8f,
            "真余料0后恢复松弛不能从0重新下垂");
    }

    private static Vector2 SpanAmplitude(Vector2[] points, Vector2 a, Vector2 b)
    {
        int first = Array.FindIndex(points, p => Same(p, a));
        int last = first + 1;
        while (last < points.Length && !Same(points[last], b)) last++;
        Check(first >= 0 && last < points.Length && last - first > 1, "局部历史反例没有内部样本");
        int n = last - first, j = n / 2;
        return (points[first + j] - (a + (b - a) * (j / (float)n))) / (float)Math.Sin(Math.PI * j / n);
    }

    private static void LocalCornerHistory()
    {
        var cfg = Config(); cfg.SecondaryGravity = 0.1f; cfg.SecondaryMaxSag = 100;
        var world = new StaticWorld(); var visual = new RopeSecondaryVisual();
        var route = new[] { V(0, 100), V(60, 100), V(100, 130), V(140, 100), V(200, 100), V(200, 100), V(260, 100) };
        Advance(visual, world, route, 800, cfg, 25);
        var control = new RopeSecondaryVisual(); Advance(control, world, route, 800, cfg, 26);
        var expected = Copy(control);
        var changed = new[] { route[0], route[1], route[3], route[4], route[5], route[6] };
        Advance(visual, world, changed, 800, cfg, 1); var actual = Copy(visual);
        Near(SpanAmplitude(actual, changed[0], changed[1]), SpanAmplitude(expected, route[0], route[1]), "删局部角保留前缀span");
        Near(SpanAmplitude(actual, changed[^2], changed[^1]), SpanAmplitude(expected, route[^2], route[^1]), "重复角有序后缀span继承");
        Ordered(actual, changed); Material(visual, changed, 800, cfg.MaxLength);
        Check(visual.Fallbacks > 0, "局部拓扑变更不能冒充全链同布局插值");
        // 两端附近同时删角时，中间未变唯一边也不能全体失忆。
        route = new[] { V(0, 100), V(30, 130), V(60, 100), V(120, 100), V(180, 100), V(210, 130), V(240, 100), V(300, 100) };
        visual = new RopeSecondaryVisual(); control = new RopeSecondaryVisual();
        Advance(visual, world, route, 900, cfg, 25); Advance(control, world, route, 900, cfg, 26);
        expected = Copy(control); changed = new[] { route[0], route[2], route[3], route[4], route[6], route[7] };
        Advance(visual, world, changed, (float)(900 * Arc(changed) / Arc(route)), cfg, 1); actual = Copy(visual);
        Near(SpanAmplitude(actual, route[2], route[3]), SpanAmplitude(expected, route[2], route[3]), "双局部变更保留有序唯一中间span");
        Near(SpanAmplitude(actual, route[3], route[4]), SpanAmplitude(expected, route[3], route[4]), "唯一中间span顺序不能交叉");
        Ordered(actual, changed); Material(visual, changed, 900, cfg.MaxLength);
    }

    private static void LongMovingContinuity()
    {
        var cfg = Config(); var world = new StaticWorld(); var visual = new RopeSecondaryVisual();
        var route = new[] { V(0, 100), V(120, 100) }; Advance(visual, world, route, 300, cfg, 150);
        for (int i = 0; i < 1600; i++)
        {
            var before = Copy(visual); var delta = i % 100 < 40 ? V(0.2f, 0.1f) : i % 100 < 80 ? V(-0.2f, -0.1f) : Vector2.zero;
            route[0] += delta; route[1] += delta; Advance(visual, world, route, 300, cfg, 1);
            var after = Copy(visual);
            Check(MidOffset(after, route[0], route[1]) < -20 && visual.Fallbacks == 0,
                "长时间启停轻微移动出现直线重启tick=" + i);
            Check(Math.Abs(MidOffset(before, before[0], before[^1]) - MidOffset(after, route[0], route[1])) < 2,
                "启停下垂状态不连续tick=" + i);
            Material(visual, route, 300, cfg.MaxLength);
        }
    }

    private static void SagAndEndpointInertia()
    {
        var cfg = Config(); var world = new StaticWorld(); var route = new[] { V(0, 100), V(120, 100) };
        var original = (Vector2[])route.Clone(); var visual = new RopeSecondaryVisual();
        Advance(visual, world, route, 200, cfg, 25); var before = Copy(visual);
        Check(before.Length > 2 && MidOffset(before, route[0], route[1]) < -3, "有真实余料时没有数值下垂");
        SamePath(route, original, "外观不能修改输入route"); Material(visual, route, 200, cfg.MaxLength);
        // 平移保持长度及布局，只激励二维速度；下一静止tick仍应保留横向惯性。
        route[0] += V(6, 0); route[1] += V(6, 0);
        Advance(visual, world, route, 200, cfg, 1); var moved = Copy(visual);
        int m = moved.Length / 2; float impulse = moved[m].x - (before[m].x + 6);
        Check(impulse < -0.1f, "端点移动被当成无惯性的直接平移");
        Advance(visual, world, route, 200, cfg, 1); var next = Copy(visual);
        // 原方向断言对应位移驱动；真正加速度在停止时产生相反脉冲，允许反向回摆。
        Check(next[m].x > moved[m].x + 0.05f, "端点停止未产生与启动相反的加速度脉冲");
        Material(visual, route, 200, cfg.MaxLength);
    }

    private static Vector2 Amplitude(Vector2[] points, Vector2 a, Vector2 b)
    {
        int j = points.Length / 2, n = points.Length - 1;
        return (points[j] - (a + (b - a) * (j / (float)n))) / (float)Math.Sin(Math.PI * j / n);
    }
    private static void Near(Vector2 actual, Vector2 expected, string label) =>
        Check(Vector2.Distance(actual, expected) < 0.0002f, label + " 实际=" + actual + " 预期=" + expected);

    private static void TetherOneFinalStep()
    {
        var cfg = Config(); var room = new Room(30, 30);
        var origin = V(100, 300); var tip = new PhysicalObject(new BodyChunk(V(220, 300), 2)) { room = room };
        var tether = new RopeTether(room, tip, origin, cfg);
        tether.Begin(origin);
        var reference = new TerrainRope(room, origin, tip.firstChunk.pos, cfg);
        reference.Update(origin, tip.firstChunk.pos, cfg, tether.PaidOutLength);
        try
        {
            for (int tick = 0; tick < 30; tick++)
            {
                // 上一tick可见链必须在推进clock之前读取，过期证书现在明确隐藏。
                var before = CopySecondary(tether.Visual!);
                room.game.clock++;
                var movement = tick < 12 ? V(2, 0) : tick < 18 ? V(-1, 0.5f) : Vector2.zero;
                tether.Origin += movement; tip.firstChunk.HardSetPosition(tip.firstChunk.pos + movement);
                tether.BeforeRopeSolve = () =>
                {
                    // 前置路线证书已经刷新，但外观历史绝不能在回调前推进。
                    Check(tether.HasCurrentRoute, "前置认证被删除，受力仍消费旧端点");
                    var visible = CopySecondary(tether.Visual!);
                    Check(visible.Length == 0,
                        "前置阶段必须隐藏未完成外观，不泄露旧二级链，也不闪回权威直段");
                    tip.firstChunk.HardSetPosition(tip.firstChunk.pos + V(0.1f, 0));
                };
                tether.Update(false, false);
                Check(tether.IsActive && tether.HasCurrentRoute, "普通更新未提交最终端点");
                reference.Update(tether.Origin, tip.firstChunk.pos, cfg, tether.PaidOutLength);
                SamePath(CopySecondary(tether.Visual!), CopySecondary(reference.Visual), "每tick只能推进一次外观");
                if (tick > 2) Check(before.Length > 2, "测试未激活松绳外观历史");
            }
        }
        finally { tether.Release(); }
    }

    private static void EndpointAcceleration()
    {
        var cfg = Config(); cfg.SecondaryGravity = 0; cfg.SecondaryMaxSag = 100;
        var world = new StaticWorld(); var visual = new RopeSecondaryVisual();
        var route = new[] { V(0, 100), V(120, 100) };
        Advance(visual, world, route, 600, cfg, 1);
        Vector2 amp = Vector2.zero, velocity = Vector2.zero, previousDelta = Vector2.zero;
        for (int i = 0; i < 12; i++)
        {
            var delta = i < 8 ? V(2, 0) : Vector2.zero;
            route[0] += delta; route[1] += delta;
            var impulse = (delta - previousDelta) * -0.44f;
            velocity = velocity * cfg.SecondaryDamping - amp * 0.005f + impulse;
            amp += velocity;
            Advance(visual, world, route, 600, cfg, 1);
            Near(Amplitude(Copy(visual), route[0], route[1]), amp, "启动/恒速/停止tick=" + i);
            if (i > 0 && i < 8) Check(impulse.sqrMagnitude == 0, "恒速端点不应持续输入加速度");
            if (i == 8) Check(impulse.x > 0, "停止脉冲必须与启动相反");
            previousDelta = delta;
        }
        // 拉紧时仍记录端点上一位移：在恒速运动中重新放出余料，不得伪造启动脉冲。
        var taut = new RopeSecondaryVisual(); route = new[] { V(0, 100), V(120, 100) };
        Advance(taut, world, route, 120, cfg, 1);
        for (int i = 0; i < 6; i++)
        {
            route[0] += V(2, 0); route[1] += V(2, 0);
            Advance(taut, world, route, i < 5 ? 120 : 600, cfg, 1);
        }
        Near(Amplitude(Copy(taut), route[0], route[1]), Vector2.zero, "拉紧恒速恢复余料");
        Advance(taut, world, route, 600, cfg, 1);
        Near(Amplitude(Copy(taut), route[0], route[1]), V(0.88f, 0), "恢复松绳后的停止脉冲");
    }

    private static void HistoryAndHysteresis()
    {
        var cfg = Config(); cfg.SecondaryGravity = 0.1f; cfg.SecondaryMaxSag = 100;
        var world = new StaticWorld(); var visual = new RopeSecondaryVisual();
        var route = new[] { V(0, 100), V(119.9f, 100) };
        float ampY = 0, velocityY = 0, previousY = 0;
        for (int i = 0; i < 34; i++)
        {
            if (i < 20) route[1] = V(i % 2 == 0 ? 119.9f : 120.1f, 100);
            else route[1] = V(i % 2 == 0 ? 122f : 120.1f, 100);
            if (i == 22) cfg.SecondaryGravity = 0.15f;
            if (i == 24) cfg.SecondaryDamping = 0.6f;
            if (i == 26) cfg.SecondaryColliderBudget = 1024;
            if (i == 28) world.GeometryVersion++;
            velocityY = velocityY * cfg.SecondaryDamping - cfg.SecondaryGravity - ampY * 0.005f;
            ampY += velocityY;
            Advance(visual, world, route, 600, cfg, 1);
            var amplitude = Amplitude(Copy(visual), route[0], route[1]);
            // 奇数段没有正中节点，改用相邻弧长样本的连续性验证重采样。
            if (i < 20) Check(Math.Abs(amplitude.y - ampY) < 0.0002f, "原布局动力学异常");
            else
            {
                Check(Math.Abs(amplitude.y - ampY) < 0.85f, "重采样后丢失下垂历史");
                Check(i == 20 ? Math.Abs(previousY - amplitude.y) < 0.15f :
                    amplitude.y < previousY && previousY - amplitude.y < 0.8f, "下垂出现跳变 tick=" + i);
            }
            previousY = amplitude.y;
            Check(visual.Count == (i < 20 ? 11 : 12), "密度阈值往返没有滞回tick=" + i);
            if (i == 20 || i == 28) Check(visual.Fallbacks > 0, "布局/地形变更必须明确标记未认证过渡");
            else if (i > 0) Check(visual.Fallbacks == 0, "同布局历史变化不应伪装成全部显示降级tick=" + i);
            Material(visual, route, 600, cfg.MaxLength);
        }
        route[1] = V(118.7f, 100); Advance(visual, world, route, 600, cfg, 1);
        velocityY = velocityY * cfg.SecondaryDamping - cfg.SecondaryGravity - ampY * 0.005f; ampY += velocityY;
        Check(visual.Count == 11 && visual.Fallbacks > 0, "越过下滞回边界后布局未收缩或假冒过渡证书");
        var beforePause = MidOffset(Copy(visual), route[0], route[1]);
        cfg.SecondaryExtraPoints = 0; Advance(visual, world, route, 600, cfg, 1);
        Check(visual.Count == 2 && visual.Fallbacks > 0, "暂时取消内部采样未明确降级");
        cfg.SecondaryExtraPoints = 48; Advance(visual, world, route, 600, cfg, 1);
        velocityY = velocityY * cfg.SecondaryDamping - cfg.SecondaryGravity - ampY * 0.005f; ampY += velocityY;
        var resumed = MidOffset(Copy(visual), route[0], route[1]);
        Check(resumed < beforePause && beforePause - resumed < 1.5f,
            "无内部采样后恢复布局丢失振幅/速度历史");
    }

    private static void EarlierSpanLayout()
    {
        // 先前 span 增加一个样本，不得用新链偏移读取后续 span 的旧可见点。
        var obstacle = Rectangle(123, 211, 125, 213);
        var world = new StaticWorld(obstacle) { ReturnAll = true };
        var cfg = Config(); cfg.SecondaryGravity = 0.05f;
        var route = new[] { V(0.1f, 100), V(120, 100), V(120, 220), V(240, 220) };
        var visual = new RopeSecondaryVisual(); Advance(visual, world, route, 600, cfg, 8);
        int beforeCount = visual.Count;
        route[0] = V(-2, 100); Advance(visual, world, route, 600, cfg, 1);
        Check(visual.Count == beforeCount + 1 && visual.Fallbacks == 1,
            "先前span布局变化污染了后续span真实旧链偏移/证书");
        var before = Copy(visual); AssertClear(before, new[] { obstacle }, Width, "先前span重布局后的完整链");
        route[^1] += V(0.1f, 0.1f); Advance(visual, world, route, 600, cfg, 1);
        var after = Copy(visual); Check(visual.Fallbacks == 0, "布局切换后未恢复真实同布局验收");
        AssertSweepClear(before, after, obstacle, Width);
        var output = new Vector2[after.Length]; visual.CopyTo(output, 0.5f);
        for (int i = 0; i < output.Length; i++) Near(output[i], before[i] + (after[i] - before[i]) * 0.5f, "多span真实历史插值");
        AssertClear(output, new[] { obstacle }, Width, "多span插值全段");
    }

    private static void CertifiedInterpolation()
    {
        var obstacle = Rectangle(-22, -20, -18, 8); var world = new StaticWorld(obstacle);
        var cfg = Config(); cfg.SecondaryExtraPoints = 3; cfg.SecondarySpacing = 4;
        var route = new[] { V(-40, 24), V(40, 24) }; var visual = new RopeSecondaryVisual();
        Advance(visual, world, route, 180, cfg, 40); var before = Copy(visual);
        route[0] += V(0.25f, 1); route[1] += V(-0.25f, 1);
        Advance(visual, world, route, 180, cfg, 1); var after = Copy(visual);
        Check(visual.Fallbacks == 0, "插值反例没有真实前后链扫掠证书");
        AssertSweepClear(before, after, obstacle, Width);
        var output = new Vector2[visual.Count]; long queries = world.Queries;
        int tests = visual.ColliderTests, fallbacks = visual.Fallbacks;
        foreach (float t in new[] { 0f, 0.5f, 1f })
        {
            visual.CopyTo(output, t);
            for (int i = 0; i < output.Length; i++)
                Near(output[i], before[i] + (after[i] - before[i]) * t, "认证插值t=" + t + " 点=" + i);
            AssertClear(output, new[] { obstacle }, Width, "插值完整可见段");
            Check(Arc(output) <= 180.002, "插值借用额外材料");
        }
        for (int i = 0; i < 1000; i++) visual.CopyTo(output, i % 3 * 0.5f);
        SamePath(Copy(visual), after, "多次插值读取不得修改当前链");
        Check(world.Queries == queries && visual.ColliderTests == tests && visual.Fallbacks == fallbacks,
            "多次插值读取不能修改碰撞或降级状态");
        visual.CopyTo(output, -10); SamePath(output, before, "负time钳制");
        visual.CopyTo(output, 10); SamePath(output, after, "大time钳制");
        visual.CopyTo(output, float.NaN); SamePath(output, after, "非有限time当前态");
        world.GeometryVersion++;
        Check(visual.CopyTo(output, 0) == 0 && visual.CopyTo(output) == 0,
            "真正世界版本失效不能无条件显示旧弯曲链");
        world.GeometryVersion--;
        visual.CopyTo(output, 0); SamePath(output, before, "只读版本撤销不应破坏已保存历史");
        cfg.Thickness = Width + 0.1f; visual.CopyTo(output, 0.5f);
        SamePath(output, after, "线宽变更不得消费旧证书");
        cfg.Thickness = Width; cfg.MaxLength = 170; visual.CopyTo(output, 0);
        SamePath(output, after, "材料上限缩小不得消费旧证书");
        cfg.MaxLength = 1000; cfg.TerrainCollision = false;
        Check(visual.CopyTo(output, 0) == 0, "碰撞设置切换不得消费旧证书");
    }

    private static void UncertifiedInterpolation()
    {
        var world = new StaticWorld(); var cfg = Config();
        var route = new[] { V(0, 100), V(119.9f, 100) }; var visual = new RopeSecondaryVisual();
        var output = new Vector2[256];
        void CurrentOnly(string label)
        {
            var current = Copy(visual);
            foreach (float t in new[] { 0f, 0.5f, 1f })
            {
                int count = visual.CopyTo(output, t);
                Check(count == current.Length, label + " 点数错误");
                for (int i = 0; i < count; i++) Check(Same(output[i], current[i]), label + " 无证书却插值");
            }
        }
        Advance(visual, world, route, 300, cfg, 1); CurrentOnly("首次显示");
        Advance(visual, world, route, 300, cfg, 12);
        route[1] = V(122, 100); Advance(visual, world, route, 300, cfg, 1); CurrentOnly("布局变化");
        Advance(visual, world, route, 300, cfg, 1);
        world.GeometryVersion++; Advance(visual, world, route, 300, cfg, 1); CurrentOnly("地形变化");
        Advance(visual, world, route, 300, cfg, 1);
        Advance(visual, world, route, 290, cfg, 1); CurrentOnly("材料变化");
        Advance(visual, world, route, 290, cfg, 1);
        visual.Step(world, route, 290, Width + 0.1f, cfg); CurrentOnly("宽度变化");
        cfg.SecondaryColliderBudget = 0; Advance(visual, world, route, 290, cfg, 1); CurrentOnly("预算归零");
        cfg.SecondaryColliderBudget = 2048; Advance(visual, world, route, 122, cfg, 1); CurrentOnly("拉紧");
        world.HasDynamicColliders = true; Advance(visual, world, route, 300, cfg, 1); CurrentOnly("动态世界");
        world = new StaticWorld(); Advance(visual, world, route, 300, cfg, 1); CurrentOnly("世界身份切换");
        visual = new RopeSecondaryVisual(); route = new[] { V(0, 100), V(130, 100) };
        Advance(visual, world, route, 126, cfg, 1);
        route[1] = V(125, 100); Advance(visual, world, route, 126, cfg, 1);
        Check(visual.Fallbacks == 0, "旧端距超料反例应保持同布局并通过几何验收");
        CurrentOnly("旧直链超过当前材料包络");
        var unversioned = new UnversionedWorld();
        visual.Step(unversioned, route, 300, Width, cfg);
        route[0] += V(1, 1); route[1] += V(1, 1);
        visual.Step(unversioned, route, 300, Width, cfg); CurrentOnly("世界不提供版本保证");
    }

    private static void UnissuedMaterial()
    {
        var cfg = Config(); cfg.MaxLength = 10000; var world = new StaticWorld();
        var route = new[] { V(-60, 80), V(60, 80) }; var visual = new RopeSecondaryVisual();
        foreach (float paid in new[] { 0f, 80f, 120f })
        {
            Advance(visual, world, route, paid, cfg, 80); var points = Copy(visual);
            Check(visual.SlackBudget == 0 && Math.Abs(MidOffset(points, route[0], route[1])) < 0.00001,
                "未放出的MaxLength被借作松绳材料"); Material(visual, route, paid, cfg.MaxLength);
        }
        Advance(visual, world, route, 180, cfg, 30);
        Check(MidOffset(Copy(visual), route[0], route[1]) < -3, "真正放出的余料未启用下垂");
    }

    private static void SharedMaterial()
    {
        var cfg = Config(); cfg.MaxLength = 265; var world = new StaticWorld(); var visual = new RopeSecondaryVisual();
        var route = new[] { V(0, 130), V(75, 130), V(75, 170), V(180, 170) };
        foreach (float paid in new[] { 0f, 220f, 223f, 230f, 260f, 500f, 221f })
            for (int i = 0; i < 80; i++)
            {
                world.Tick++; visual.Step(world, route, paid, Width, cfg); Material(visual, route, paid, cfg.MaxLength);
            }
    }

    private static void OrderedPivots()
    {
        var cfg = Config(); var world = new StaticWorld(); var visual = new RopeSecondaryVisual();
        var routes = new[]
        {
            new[] { V(0, 80), V(50, 80), V(50, 80), V(50, 140), V(0, 80), V(0, 80) },
            new[] { V(0, 80), V(0.000001f, 80), V(0.000001f, 80), V(0, 160), V(0, 160) },
            new[] { V(0, 160), V(0, 80), V(0, 80) },
            new[] { V(7, 7), V(7, 7), V(7, 7) }
        };
        foreach (var route in routes)
        {
            Advance(visual, world, route, (float)Arc(route) + 100, cfg, 60);
            Material(visual, route, (float)Arc(route) + 100, cfg.MaxLength);
        }
    }

    private static void FullCapacity()
    {
        var cfg = Config(); cfg.SecondaryExtraPoints = 128; cfg.SecondarySpacing = 4;
        cfg.MaxLength = 20000; var world = new StaticWorld(); var visual = new RopeSecondaryVisual(); var route = new Vector2[128];
        for (int i = 0; i < route.Length; i++) route[i] = V(i * 80, 100 + (i % 2) * 40);
        var original = (Vector2[])route.Clone(); Advance(visual, world, route, (float)Arc(route) + 50, cfg, 4);
        Check(visual.Count == 256, "128路线点+128extra未完整利用256点容量");
        Ordered(Copy(visual), route); SamePath(route, original, "满容量输入");
        bool threw = false;
        try { visual.CopyTo(new Vector2[255]); } catch (ArgumentException) { threw = true; }
        Check(threw, "缓冲不足静默截断末端或墙角");
        threw = false; try { visual.CopyTo(null!); } catch (ArgumentException) { threw = true; }
        Check(threw, "null缓冲未显式拒绝");
        threw = false; try { visual.CopyTo(new Vector2[255], 0.5f); } catch (ArgumentException) { threw = true; }
        Check(threw, "时间插值接口缓冲不足静默截断完整链");
    }

    private static void SanitizedSettings()
    {
        var route = new[] { V(-60, 60), V(60, 60) }; var world = new StaticWorld();
        foreach (float value in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, float.MaxValue, -float.MaxValue })
        {
            var cfg = Config(); cfg.SecondarySpacing = cfg.SecondaryGravity = cfg.SecondaryDamping = cfg.SecondaryMaxSag = value;
            var visual = new RopeSecondaryVisual(); Advance(visual, world, route, 220, cfg, 50);
            Material(visual, route, 220, cfg.MaxLength);
            Check(visual.Count <= 256 && visual.ColliderTests <= 2048, "异常配置绕过硬预算");
        }
        foreach (int value in new[] { int.MinValue, int.MaxValue })
        {
            var cfg = Config(); cfg.SecondaryExtraPoints = cfg.SecondaryColliderBudget = value;
            var visual = new RopeSecondaryVisual(); Advance(visual, world, route, 220, cfg, 30);
            Material(visual, route, 220, cfg.MaxLength); Check(visual.Count <= 256, "extra溢出");
        }
        foreach (float value in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
        {
            var cfg = Config(); var visual = new RopeSecondaryVisual();
            visual.Step(world, route, value, value, cfg); Finite(Copy(visual));
            Check(visual.SlackBudget == 0 && Math.Abs(Arc(Copy(visual)) - Arc(route)) < 0.002, "非有限paid被转换成可用余料");
            cfg.MaxLength = value; visual.Step(world, route, 220, Width, cfg); Finite(Copy(visual));
            Check(visual.SlackBudget == 0, "非有限MaxLength被当成无限材料");
        }
    }

    private static void GravityAndDamping()
    {
        var world = new StaticWorld(); var route = new[] { V(0, 100), V(120, 100) };
        var zero = Config(); zero.SecondaryGravity = 0; var none = new RopeSecondaryVisual();
        Advance(none, world, route, 240, zero, 40);
        Check(Math.Abs(MidOffset(Copy(none), route[0], route[1])) < 0.00001, "关闭重力仍自行下垂");
        var low = Config(); low.SecondaryGravity = 0.1f; low.SecondaryDamping = 0;
        var high = Config(); high.SecondaryGravity = 0.1f; high.SecondaryDamping = 0.9f;
        var a = new RopeSecondaryVisual(); var b = new RopeSecondaryVisual();
        Advance(a, world, route, 240, low, 8); Advance(b, world, route, 240, high, 8);
        Check(MidOffset(Copy(b), route[0], route[1]) < MidOffset(Copy(a), route[0], route[1]) - 0.5f,
            "damping未保留速度或读取了旧RopeDamping");
    }

    private static void Taut()
    {
        var cfg = Config(); var world = new StaticWorld(); var route = new[] { V(0, 80), V(120, 80) };
        var visual = new RopeSecondaryVisual(); Advance(visual, world, route, 200, cfg, 30);
        Advance(visual, world, route, 120, cfg, 1); var points = Copy(visual);
        Check(visual.SlackBudget == 0 && Math.Abs(MidOffset(points, route[0], route[1])) < 0.00001, "Taut保留旧松绳惯性");
        for (int i = 0; i < 40; i++)
        {
            route[0] += V(0.1f, 0); route[1] += V(0.1f, 0);
            Advance(visual, world, route, 120, cfg, 1); Material(visual, route, 120, cfg.MaxLength);
            Check(Math.Abs(MidOffset(Copy(visual), route[0], route[1])) < 0.00001, "拉紧移动仍有下垂");
        }
    }

    private static void DisabledRestoresRoute()
    {
        var cfg = Config(); var room = new Room(16, 16); var visual = new SoftRopeVisual(32);
        var a = V(30, 100); var b = V(150, 100); visual.SnapTo(a, b);
        for (int i = 0; i < 30; i++) { room.game.clock++; visual.Step(room, a, b, 200, cfg); }
        Check(CopySecondary(visual).Length > visual.Count, "开关对照未先生成外观");
        bool activeThrew = false;
        try { visual.CopySecondaryRenderPath(new Vector2[visual.SecondaryPointCount - 1]); } catch (ArgumentException) { activeThrew = true; }
        Check(activeThrew, "活动外观缓冲不足静默丢失末端");
        var authority = visual.CapturePositions(); cfg.SecondaryPhysics = false;
        room.game.clock++; visual.Step(room, a, b, 200, cfg);
        SamePath(CopySecondary(visual), authority, "关闭后必须完整恢复原route");
        Check(visual.SecondaryPointCount == 0 && visual.SecondaryWorldQueries == 0, "关闭后残留积分/查询");
        bool threw = false; try { visual.CopySecondaryRenderPath(new Vector2[1]); } catch (ArgumentException) { threw = true; }
        Check(threw, "门面不足缓冲静默截断原route");
        cfg.SecondaryPhysics = true; room.game.clock++; visual.Step(room, a, b, 200, cfg);
        Check(CopySecondary(visual).Length > authority.Length, "重新启用未重建外观");
        SamePath(visual.CapturePositions(), authority, "开关不能改权威");
    }

    private static void Floor2000()
    {
        var floor = Rectangle(-1000, -100, 1000, 0); var world = new StaticWorld(floor);
        var cfg = Config(); cfg.SecondaryMaxSag = 100; var route = new[] { V(-80, 24), V(80, 24) };
        var visual = new RopeSecondaryVisual(); Vector2[]? settled = null; bool slept = false;
        for (int i = 0; i < 2000; i++)
        {
            world.Tick++; visual.Step(world, route, 240, Width, cfg); var points = Copy(visual);
            AssertClear(points, new[] { floor }, Width, "地面2000tick"); Material(visual, route, 240, cfg.MaxLength);
            if (i == 1500) settled = points;
            if (i > 1500)
            {
                SamePath(points, settled!, "贴地静止后稳定性");
                Check(visual.SleepingSpans == 1 && visual.WorldQueries == 0 && visual.ColliderTests == 0, "贴地未休眠或仍查询地形");
                slept = true;
            }
        }
        Check(slept && MidOffset(Copy(visual), route[0], route[1]) < -10, "贴地用例未真正下垂到支撑面");
        long before = world.Queries; Advance(visual, world, route, 240, cfg, 20);
        Check(world.Queries == before, "sleep诊断为0但实际仍调用Query");
        world.GeometryVersion++; Advance(visual, world, route, 240, cfg, 1);
        Check(visual.SleepingSpans == 0 && visual.WorldQueries > 0, "静态地形版本变动没有唤醒");
    }

    private static void RectangleBetweenSamples()
    {
        var obstacle = Rectangle(-22, -20, -18, 8); var world = new StaticWorld(obstacle);
        var cfg = Config(); cfg.SecondaryExtraPoints = 1; cfg.SecondarySpacing = 40;
        cfg.SecondaryMaxSag = 100; cfg.SecondaryGravity = 1.5f;
        var route = new[] { V(-40, 14), V(40, 14) }; var visual = new RopeSecondaryVisual();
        for (int i = 0; i < 160; i++)
        {
            Advance(visual, world, route, 180, cfg, 1); var points = Copy(visual);
            Check(points.Length == 3, "段中障碍验收必须仅有一个内部采样点");
            AssertClear(points, new[] { obstacle }, Width, "矩形障碍夹在采样点之间");
        }
        Check(MidOffset(Copy(visual), route[0], route[1]) < -2, "矩形段中验收只撤销了全部下垂");
        // 这个独立反例的三个节点均在墙外，但可见段中间穿墙；验证oracle不是节点检测。
        var bad = new[] { V(-40, 14), V(0, -8), V(40, 14) };
        foreach (var p in bad) Check(!Inside(p, obstacle), "段中反例节点应全部在墙外");
        Check(PolygonDistance(bad[0], bad[1], obstacle) == 0, "独立段距离漏掉节点之间的穿墙");
    }

    private static void SlopeTriangle()
    {
        var triangle = new[] { V(-40, -20), V(40, -20), V(40, 20) };
        var world = new StaticWorld(triangle); var cfg = Config(); cfg.SecondaryMaxSag = 100;
        var route = new[] { V(-30, 15), V(30, 75) }; var visual = new RopeSecondaryVisual();
        for (int i = 0; i < 300; i++)
        {
            Advance(visual, world, route, 200, cfg, 1);
            AssertClear(Copy(visual), new[] { triangle }, Width, "坡三角全段净空"); Material(visual, route, 200, cfg.MaxLength);
        }
        Check(MidOffset(Copy(visual), route[0], route[1]) < -4, "坡面用例未启用下垂");
    }

    private static void SegmentSweep()
    {
        var obstacle = Rectangle(-22, -20, -18, 8); var world = new StaticWorld(obstacle); var cfg = Config();
        cfg.SecondaryExtraPoints = 1; cfg.SecondarySpacing = 40;
        var route = new[] { V(-40, 22), V(40, 22) }; var visual = new RopeSecondaryVisual();
        Advance(visual, world, route, 180, cfg, 35); var before = Copy(visual); int checkedSweeps = 0;
        for (int i = 0; i < 80; i++)
        {
            float y = 22 + (float)Math.Sin(i * 0.1) * 3;
            route[0] = V(-40, y); route[1] = V(40, y);
            Advance(visual, world, route, 180, cfg, 1); var after = Copy(visual);
            AssertClear(after, new[] { obstacle }, Width, "端点移动最终外观");
            if (visual.Fallbacks == 0)
            {
                try { AssertSweepClear(before, after, obstacle, Width); }
                catch (InvalidOperationException ex) { throw new InvalidOperationException("端点移动tick=" + i + "；" + ex.Message, ex); }
                checkedSweeps++;
            }
            before = after;
        }
        Check(checkedSweeps > 20, "扫掠用例全程fallback，没有验收连续运动");
        // 两端轨迹和前后可见段都不碰墙，只有段扫过的内部区域穿墙。
        bool rejected = false;
        try { AssertSweepClear(new[] { V(-40, 14), V(0, 14) }, new[] { V(-40, -30), V(0, -30) }, obstacle, Width); }
        catch (InvalidOperationException) { rejected = true; }
        Check(rejected, "独立扫掠oracle退化成端点或前后静态检测");
    }

    private static void DisplayRebuildFallback()
    {
        var cfg = Config(); cfg.SecondaryExtraPoints = 1;
        var world = new StaticWorld(); var route = new[] { V(-40, 80), V(40, 80) };
        var visual = new RopeSecondaryVisual(); Advance(visual, world, route, 180, cfg, 30);
        Check(visual.Fallbacks == 0 && MidOffset(Copy(visual), route[0], route[1]) < -3f,
            "显示重建反例未先建立正常下垂链");
        Advance(visual, world, route, 80, cfg, 1);
        Check(visual.Fallbacks > 0 && visual.WorldQueries == 0 && Math.Abs(Arc(Copy(visual)) - 80d) < 0.002,
            "无材料强制收紧未报告无运动证书的显示降级");
        Advance(visual, world, route, 180, cfg, 30);
        cfg.SecondaryExtraPoints = 3; Advance(visual, world, route, 180, cfg, 1);
        Check(visual.Count == 5 && visual.Fallbacks > 0, "布局变化重建却冒充连续扫掠认证");
        world.GeometryVersion++; Advance(visual, world, route, 180, cfg, 1);
        Check(visual.Fallbacks > 0, "地形证书版本变化重建未显式标记显示降级");
        Advance(visual, world, route, 180, cfg, 1);
        Check(visual.Fallbacks == 0, "正常后续安全运动被全部标降级逃避验收");
    }

    private static void MixedSegmentSweep()
    {
        // 同一最终链认证还要覆盖横移、双端不同高低、材料变化和多种段布局，
        // 不能只修正一次同高竖直平移；每个非降级样本独立验证整段四点凸包。
        var obstacle = Rectangle(-22, -20, -18, 8);
        int totalSweeps = 0;
        foreach (int extra in new[] { 1, 3, 7 })
        {
            var world = new StaticWorld(obstacle); var cfg = Config();
            cfg.SecondaryExtraPoints = extra; cfg.SecondarySpacing = 4f;
            var route = new[] { V(-40, 24), V(40, 24) }; var visual = new RopeSecondaryVisual();
            Advance(visual, world, route, 180, cfg, 60);
            var before = Copy(visual); int checkedSweeps = 0;
            for (int i = 0; i < 360; i++)
            {
                route[0] = V(-40 + (float)Math.Sin(i * 0.071) * 3, 24 + (float)Math.Sin(i * 0.11) * 4);
                route[1] = V(40 + (float)Math.Cos(i * 0.053) * 2, 24 + (float)Math.Sin(i * 0.137) * 4);
                float paid = 170 + (float)Math.Sin(i * 0.031) * 30;
                Advance(visual, world, route, paid, cfg, 1); var after = Copy(visual);
                Check(after.Length == extra + 2, "混合运动布局被重建成直段逃避扫掠");
                AssertClear(after, new[] { obstacle }, Width, "混合运动最终外观");
                Material(visual, route, paid, cfg.MaxLength);
                if (visual.Fallbacks == 0)
                {
                    try { AssertSweepClear(before, after, obstacle, Width); }
                    catch (InvalidOperationException ex)
                    { throw new InvalidOperationException("混合运动extra=" + extra + " tick=" + i + "；" + ex.Message, ex); }
                    checkedSweeps++;
                }
                before = after;
            }
            Check(checkedSweeps > 180, "混合运动extra=" + extra + " 连续验收=" + checkedSweeps + "/360，大部分样本降级，不能冒充连续运动验收");
            totalSweeps += checkedSweeps;
        }
        Console.WriteLine("  混合运动完整凸包验收=" + totalSweeps + "/1080（2/4/8段），不含明确显示降级样本");
    }

    private static void BudgetFallback()
    {
        // 每span一次完整认证已足够；11次预算让前两span成功、末span真实耗尽。
        var cfg = Config(); cfg.SecondaryColliderBudget = 11;
        var far = Rectangle(-1000, -1000, 1000, -500); var world = new StaticWorld(far) { ReturnAll = true };
        var route = new[] { V(0, 100), V(60, 100), V(120, 100), V(180, 100) }; var visual = new RopeSecondaryVisual();
        Advance(visual, world, route, 280, cfg, 1); var points = Copy(visual);
        Check(visual.ColliderTests <= 11 && visual.Fallbacks > 0, "碰撞测试超预算或未报告降级");
        Check(points[2].y < 99.9f && points[^3].y == 100, "预算耗尽撤销前面已认证span，或保留末段未验收摆动");
        Ordered(points, route); Material(visual, route, 280, cfg.MaxLength);
        cfg.SecondaryColliderBudget = 0; Advance(visual, world, route, 280, cfg, 1);
        Check(visual.WorldQueries == 0 && visual.ColliderTests == 0, "0预算仍发起外观查询");
        foreach (var p in Copy(visual)) Check(p.y == 100, "0预算未降级成直段");
        var room = new Room(16, 16); var facade = new SoftRopeVisual(32); var a = V(30, 100); var b = V(150, 100);
        facade.SnapTo(a, b); facade.Step(room, a, b, 250, cfg);
        Check(facade.IsValid && facade.CanDraw && facade.RouteFailure == "None", "外观0预算撤销本地authority");
    }

    private static void VersionDuringQuery()
    {
        var cfg = Config(); var world = new StaticWorld(); var visual = new RopeSecondaryVisual();
        var route = new[] { V(0, 100), V(120, 100) };
        Advance(visual, world, route, 200, cfg, 20); var original = (Vector2[])route.Clone();
        world.ChangeVersionOnQuery = true; route[0] += V(0.2f, 0);
        Advance(visual, world, route, 200, cfg, 1);
        Check(visual.Fallbacks > 0 && visual.Count == 0 && visual.CopyTo(new Vector2[256]) == 0,
            "Query中版本变化必须隐藏未认证外观，不能提交候选或假冒当前证书");
        Check(Same(route[1], original[1]), "版本变化写回原route");
        Advance(visual, world, route, 200, cfg, 2);
        Check(visual.Count > route.Length, "版本fallback污染下一帧布局恢复");
    }

    private static void DynamicWorld()
    {
        var world = new StaticWorld { HasDynamicColliders = true }; var cfg = Config();
        var route = new[] { V(0, 80), V(120, 80) }; var visual = new RopeSecondaryVisual();
        Advance(visual, world, route, 240, cfg, 40);
        foreach (var p in Copy(visual)) Check(p.y == 80, "不支持动态world仍展开余料");
        Check(world.Queries == 0 && visual.SleepingSpans == 0, "动态world仍查询或错误休眠");
    }

    private static void LayoutGrows()
    {
        var world = new StaticWorld(); var cfg = Config(); var route = new[] { V(30, 80), V(31, 80) };
        var visual = new RopeSecondaryVisual(); Advance(visual, world, route, 2, cfg, 1);
        Check(visual.Count == 2, "极短初始throw意外展开多点");
        route[1] = V(210, 80); Advance(visual, world, route, 240, cfg, 12);
        Check(visual.Count > 8 && MidOffset(Copy(visual), route[0], route[1]) < -2, "投掷变长后布局永久停留2点");
        Ordered(Copy(visual), route); Material(visual, route, 240, cfg.MaxLength);
        route[1] = V(31, 80); Advance(visual, world, route, 2, cfg, 1);
        Check(visual.Count == 3 && Same(Copy(visual)[^1], route[^1]), "有余料/潜在振幅时容量允许应保留内部样本，不能残留旧末端");
        Material(visual, route, 2, cfg.MaxLength);
        cfg.SecondaryExtraPoints = 0; Advance(visual, world, route, 2, cfg, 1);
        Check(visual.Count == 2, "容量归零仍须降级，不能强行保留内部样本");
    }

    private static void CoreZeroAllocation()
    {
        var world = new StaticWorld(Rectangle(-1000, -1000, 1000, -500)) { ReturnAll = true };
        var cfg = Config(); var route = new[] { V(0, 100), V(120, 100) }; var visual = new RopeSecondaryVisual(); var buffer = new Vector2[256];
        for (int i = 0; i < 256; i++)
        {
            route[0] = V(i % 2 * 0.25f, 100); world.Tick++; visual.Step(world, route, 200, Width, cfg); visual.CopyTo(buffer);
        }
        long start = GC.GetAllocatedBytesForCurrentThread(); int queries = 0;
        for (int i = 0; i < 2048; i++)
        {
            route[0] = V(i % 2 * 0.25f, 100); world.Tick++; visual.Step(world, route, 200, Width, cfg);
            visual.CopyTo(buffer); queries += visual.WorldQueries;
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - start;
        Check(allocated == 0 && queries > 1024, "活动数值外观2048step预热后分配=" + allocated + "；不能用sleep掩盖活动成本");
    }

    private static void FacadeZeroAllocation()
    {
        var room = new Room(16, 16); var cfg = Config(); var visual = new SoftRopeVisual(32);
        var a = V(30, 100); var b = V(150, 100); var buffer = new Vector2[256]; visual.SnapTo(a, b);
        for (int i = 0; i < 256; i++)
        {
            room.game.clock++; var shift = V(i % 2 * 0.25f, 0);
            visual.Step(room, a + shift, b + shift, 200, cfg); visual.CopySecondaryRenderPath(buffer);
        }
        long start = GC.GetAllocatedBytesForCurrentThread(); int queries = 0;
        for (int i = 0; i < 2048; i++)
        {
            room.game.clock++; var shift = V(i % 2 * 0.25f, 0);
            visual.Step(room, a + shift, b + shift, 200, cfg); visual.CopySecondaryRenderPath(buffer);
            visual.CopyRenderPath(buffer, 16, 0.5f, Width); queries += visual.SecondaryWorldQueries;
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - start;
        Check(allocated == 0 && visual.IsValid && queries > 1024, "活动门面2048step预热后分配=" + allocated);
    }

    private static void ReadDoesNotIntegrate()
    {
        var room = new Room(16, 16); var cfg = Config(); var a = V(30, 100); var b = V(150, 100);
        var observed = new SoftRopeVisual(32); var control = new SoftRopeVisual(32); observed.SnapTo(a, b); control.SnapTo(a, b);
        for (int i = 0; i < 12; i++) { room.game.clock++; observed.Step(room, a, b, 200, cfg); control.Step(room, a, b, 200, cfg); }
        var original = CopySecondary(observed); var route = observed.CapturePositions(); var snapshot = observed.CaptureSnapshotPositions();
        int queries = observed.SecondaryWorldQueries, tests = observed.SecondaryColliderTests;
        long tiles = observed.TerrainTileChecks; var buffer = new Vector2[256];
        foreach (float time in new[] { -100f, 0f, 0.2f, 1f, 100f, float.NaN, float.PositiveInfinity })
            for (int j = 0; j < 256; j++)
            {
                Check(observed.CopyRenderPath(buffer, j % 32, time, j) == observed.Count, "CopyRenderPath改采样语义");
                for (int k = 0; k < route.Length; k++) Check(Same(buffer[k], route[k]), "timeStacker改变原route");
                observed.CopySecondaryRenderPath(buffer); observed.CopySecondaryRenderPath(buffer, time);
                observed.Interpolated(0, time); observed.PointAt(0.3f);
                _ = observed.SecondaryLength; _ = observed.Length;
            }
        SamePath(CopySecondary(observed), original, "读取/绘制不应积分");
        SamePath(observed.CapturePositions(), route, "读取不改authority");
        SamePath(observed.CaptureSnapshotPositions(), snapshot, "读取不改快照");
        Check(observed.SecondaryWorldQueries == queries && observed.SecondaryColliderTests == tests
            && observed.TerrainTileChecks == tiles, "读取触发碰撞/地形查询");
        room.game.clock++; observed.Step(room, a, b, 200, cfg); control.Step(room, a, b, 200, cfg);
        SamePath(CopySecondary(observed), CopySecondary(control), "读取次数改变下一tick积分结果");
    }

    private static Room WallRoom()
    {
        var room = new Room(16, 16);
        for (int y = 3; y < 6; y++) for (int x = 3; x < 6; x++) room.SetTile(x, y, Room.Tile.TerrainType.Solid);
        return room;
    }
    private static Vector2[] WallSeed() => new[] { V(30, 30), V(55, 125), V(125, 125), V(150, 30) };

    private static void LocalWallIsolation()
    {
        var room = WallRoom(); var on = Config(); var off = Config(); off.SecondaryPhysics = false;
        var seed = WallSeed(); var a = new SoftRopeVisual(32); var b = new SoftRopeVisual(32);
        a.SetPositions(seed); b.SetPositions(seed); Vector2[]? fixedRoute = null;
        for (int i = 0; i < 100; i++)
        {
            room.game.clock++; var first = seed[0] + V((float)Math.Sin(i) * 0.05f, 0);
            var last = seed[^1] + V((float)Math.Cos(i) * 0.05f, 0);
            a.Step(room, first, last, 500, on); b.Step(room, first, last, 500, off);
            Check(a.IsValid && b.IsValid && a.Count == 4, "本地wall认证未成立");
            SamePath(a.CapturePositions(), b.CapturePositions(), "on/off权威路线");
            SamePath(a.CaptureSnapshotPositions(), b.CaptureSnapshotPositions(), "on/off快照路线");
            Check(a.Length == b.Length && a.ColliderTests == b.ColliderTests && a.WorldQueries == b.WorldQueries,
                "外观改变权威Length或认证查询实例");
            if (i == 0) fixedRoute = a.CapturePositions();
            for (int j = 1; j <= 2; j++)
            {
                var raw = j == 1 ? V(60, 120) : V(120, 120);
                Check(a.TryGetWallVertex(j, out var actual) && Same(actual, raw) && a.IsCorner(j)
                    && Same(a.Point(j), fixedRoute![j]), "下垂改变raw身份、固定墙角或坐标");
            }
            var secondary = CopySecondary(a); Ordered(secondary, a.Polyline);
            AssertClear(secondary, new[] { Rectangle(60, 60, 120, 120) }, Width, "本地wall外观全段");
            Check(Arc(secondary) <= Math.Max(a.Length, 500) + 0.002, "本地wall外观材料超预算");
        }
        Check(a.SecondaryPointCount > a.Count, "wall对照没有启用数值外观");
    }

    private static void SnapshotSame(RopeSyncSnapshot a, RopeSyncSnapshot b)
    {
        Check(a.State == b.State && a.AnchorKind == b.AnchorKind && Same(a.Origin, b.Origin)
            && a.RoomIndex == b.RoomIndex && Same(a.AttachPos, b.AttachPos) && a.HasAttach == b.HasAttach
            && a.PaidOutLength == b.PaidOutLength && a.ReelProgress == b.ReelProgress
            && a.AnchorEntityNumber == b.AnchorEntityNumber && a.AnchorChunkIndex == b.AnchorChunkIndex && a.HandIndex == b.HandIndex,
            "on/off改变业务快照字段");
        SamePath(a.ParticlePositions, b.ParticlePositions, "业务快照不得包含外观点");
    }

    private static void LocalForceIsolation()
    {
        var oldLocal = RopeSyncBridge.IsLocalOverride; var oldSink = RopeSyncBridge.DataSink;
        var oldRequested = RopeSyncBridge.RemoteRequested; RopeTether? on = null, off = null;
        try
        {
            RopeSyncBridge.IsLocalOverride = _ => true; RopeSyncBridge.DataSink = null; RopeSyncBridge.RemoteRequested = null;
            var room = new Room(16, 16); var a = V(30, 100); var b = V(150, 100);
            var c1 = Config(); var c2 = Config(); c2.SecondaryPhysics = false;
            c1.MaxLength = c2.MaxLength = 160; c1.PullOwnerStrength = c2.PullOwnerStrength = 0.8f;
            var tip1 = new PhysicalObject(new BodyChunk(b, 2)) { room = room };
            var tip2 = new PhysicalObject(new BodyChunk(b, 2)) { room = room };
            var owner1 = new PhysicalObject(new BodyChunk(a, 2)) { room = room };
            var owner2 = new PhysicalObject(new BodyChunk(a, 2)) { room = room };
            on = new RopeTether(room, tip1, a, c1) { OwnerBodyChunk = () => owner1.firstChunk };
            off = new RopeTether(room, tip2, a, c2) { OwnerBodyChunk = () => owner2.firstChunk };
            on.Begin(a); off.Begin(a); bool sawSlack = false, sawForce = false;
            for (int i = 0; i < 50; i++)
            {
                float x = i < 30 ? 150 : 210; tip1.firstChunk.pos = tip2.firstChunk.pos = V(x, 100);
                tip1.firstChunk.vel = tip2.firstChunk.vel = V(3, 0); owner1.firstChunk.vel = owner2.firstChunk.vel = V(1, 0);
                room.game.clock++; on.Update(false, false); off.Update(false, false);
                Check(on.IsActive && off.IsActive && on.RopeLength == off.RopeLength && on.PaidOutLength == off.PaidOutLength,
                    "外观改变本地受力路线/材料/状态");
                Check(Same(tip1.firstChunk.pos, tip2.firstChunk.pos) && Same(tip1.firstChunk.vel, tip2.firstChunk.vel)
                    && Same(owner1.firstChunk.pos, owner2.firstChunk.pos) && Same(owner1.firstChunk.vel, owner2.firstChunk.vel),
                    "外观反向修改tip或owner身体位置/速度");
                SnapshotSame(on.CaptureSnapshot(), off.CaptureSnapshot());
                if (on.Visual!.SecondaryLength > on.RopeLength + 0.01f) sawSlack = true;
                if (!Same(tip1.firstChunk.vel, V(3, 0))) sawForce = true;
            }
            Check(sawSlack && sawForce, "on/off对照未同时经历真实下垂和到限受力");
        }
        finally
        {
            RopeSyncBridge.DataSink = null; RopeSyncBridge.RemoteRequested = null;
            try { on?.Release(); off?.Release(); }
            finally { RopeSyncBridge.IsLocalOverride = oldLocal; RopeSyncBridge.DataSink = oldSink; RopeSyncBridge.RemoteRequested = oldRequested; }
        }
    }

    private static void FrozenRoute()
    {
        var room = new Room(16, 16); var cfg = Config(); var visual = new SoftRopeVisual(32);
        var route = new[] { V(30, 100), V(80, 110), V(80, 110), V(150, 100) };
        visual.SnapTo(route[0], route[^1]); visual.Step(room, route[0], route[^1], 300, cfg);
        for (int i = 0; i < 80; i++)
        {
            room.game.clock++; Check(visual.SetFrozenPositions(room, route, cfg), "合法冻结形状认证失败");
            SamePath(visual.CapturePositions(), route, "冻结原route不可收紧");
            SamePath(CopySecondary(visual), route, "冻结不额外展开松绳");
            Check(visual.SecondaryPointCount == 0 && visual.SecondaryWorldQueries == 0, "冻结仍积分外观");
        }
    }

    private static void RemoteReplay()
    {
        var oldLocal = RopeSyncBridge.IsLocalOverride; var oldSink = RopeSyncBridge.DataSink;
        var oldRequested = RopeSyncBridge.RemoteRequested; RopeTether? tether = null;
        try
        {
            RopeSyncBridge.IsLocalOverride = _ => false; RopeSyncBridge.RemoteRequested = null;
            int publications = 0; RopeSyncBridge.DataSink = (_, _) => publications++;
            var room = WallRoom(); var cfg = Config(); var origin = V(30, 80);
            var tip = new PhysicalObject(new BodyChunk(V(40, 40), 2)) { room = room };
            var owner = new PhysicalObject(new BodyChunk(origin, 2)) { room = room };
            tether = new RopeTether(room, tip, origin, cfg) { IsRemote = true, OwnerBodyChunk = () => owner.firstChunk };
            tether.Begin(origin);
            var route = new Vector2[8]; for (int i = 0; i < 8; i++) route[i] = V(30 + i * 120f / 7, 80);
            var snapshot = new RopeSyncSnapshot
            {
                State = (byte)RopeTetherState.Flying, AnchorKind = (byte)RopeAnchorKind.None,
                Origin = origin, RoomIndex = room.abstractRoom.index, ParticlePositions = route, PaidOutLength = 800
            };
            tether.ApplySnapshot(snapshot); var before = tip.firstChunk.pos;
            tip.firstChunk.vel = V(9, -2); owner.firstChunk.vel = V(1, 3);
            for (int i = 0; i < 80; i++)
            {
                room.game.clock++; tether.Update(false, true); var visual = tether.Visual!;
                Check(visual.IsReplay && visual.CanDraw && !visual.IsValid, "远端墙中形状冒充本地认证");
                SamePath(CopySecondary(visual), route, "远端画原route而非展开余料");
                Check(visual.SecondaryPointCount == 0 && visual.SecondaryWorldQueries == 0 && visual.WorldQueries == 0
                    && visual.ColliderTests == 0 && visual.TerrainTileChecks == 0 && visual.TerrainShapeBuilds == 0,
                    "远端触发地形认证/外观积分");
                for (int j = 0; j < visual.Count; j++) Check(!visual.TryGetWallVertex(j, out _), "远端伪造raw墙角身份");
                Check(Same(tip.firstChunk.pos, before) && Same(tip.firstChunk.vel, V(9, -2))
                    && Same(owner.firstChunk.vel, V(1, 3)), "远端回放施力或移动本地身体");
            }
            Check(publications == 0, "远端回放发布本地快照");
        }
        finally
        {
            RopeSyncBridge.DataSink = null; RopeSyncBridge.RemoteRequested = null;
            try { tether?.Release(); }
            finally { RopeSyncBridge.IsLocalOverride = oldLocal; RopeSyncBridge.DataSink = oldSink; RopeSyncBridge.RemoteRequested = oldRequested; }
        }
    }

    private sealed class UnversionedWorld : IRopeCollisionWorld
    {
        public void Query(Vector2 min, Vector2 max, List<RopeCollider> result) { }
        public void BeginSubstep(float from, float to) { }
        public void FreezeMotion() { }
    }

    private sealed class StaticWorld : IRopeCollisionWorld, IRopeWorldState
    {
        private readonly RopeCollider[] _colliders;
        internal int Tick;
        internal long Queries;
        internal bool ReturnAll, ChangeVersionOnQuery, ThrowOnQuery;
        public long GeometryVersion { get; set; } = 1;
        public bool HasDynamicColliders { get; set; }
        internal StaticWorld(params Vector2[][] polygons)
        {
            _colliders = new RopeCollider[polygons.Length];
            for (int i = 0; i < polygons.Length; i++) _colliders[i] = new RopeCollider(polygons[i]);
        }
        public void Query(Vector2 min, Vector2 max, List<RopeCollider> result)
        {
            Queries++;
            if (ThrowOnQuery) { ThrowOnQuery = false; throw new InvalidOperationException("模拟暂时查询失败"); }
            for (int i = 0; i < _colliders.Length; i++)
            {
                var c = _colliders[i];
                if (ReturnAll || c.Max.x >= min.x && c.Min.x <= max.x && c.Max.y >= min.y && c.Min.y <= max.y) result.Add(c);
            }
            if (ChangeVersionOnQuery) { GeometryVersion++; ChangeVersionOnQuery = false; }
        }
        public void BeginSubstep(float from, float to) { }
        public void FreezeMotion() { }
    }

    // 独立双精度几何：点内/边交/最近点，不调用任何生产碰撞方法或ClearMotion。
    private static double Cross(Vector2 a, Vector2 b, Vector2 c) =>
        ((double)b.x - a.x) * ((double)c.y - a.y) - ((double)b.y - a.y) * ((double)c.x - a.x);
    private static bool OnSegment(Vector2 p, Vector2 a, Vector2 b) => Math.Abs(Cross(a, b, p)) <= 1e-10
        && p.x >= Math.Min(a.x, b.x) && p.x <= Math.Max(a.x, b.x)
        && p.y >= Math.Min(a.y, b.y) && p.y <= Math.Max(a.y, b.y);
    private static bool Intersects(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
    {
        double x = Cross(a, b, c), y = Cross(a, b, d), z = Cross(c, d, a), w = Cross(c, d, b);
        return x * y < 0 && z * w < 0 || OnSegment(c, a, b) || OnSegment(d, a, b) || OnSegment(a, c, d) || OnSegment(b, c, d);
    }
    private static bool Inside(Vector2 p, Vector2[] polygon)
    {
        bool inside = false;
        for (int i = 0, j = polygon.Length - 1; i < polygon.Length; j = i++)
        {
            var a = polygon[j]; var b = polygon[i];
            if (OnSegment(p, a, b)) return true;
            if ((a.y > p.y) != (b.y > p.y)
                && p.x < a.x + ((double)p.y - a.y) * ((double)b.x - a.x) / ((double)b.y - a.y)) inside = !inside;
        }
        return inside;
    }
    private static double PointSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        double x = (double)b.x - a.x, y = (double)b.y - a.y, length = x * x + y * y;
        double t = length == 0 ? 0 : Math.Max(0, Math.Min(1, (((double)p.x - a.x) * x + ((double)p.y - a.y) * y) / length));
        double dx = p.x - (a.x + x * t), dy = p.y - (a.y + y * t); return Math.Sqrt(dx * dx + dy * dy);
    }
    private static double SegmentDistance(Vector2 a, Vector2 b, Vector2 c, Vector2 d) => Intersects(a, b, c, d) ? 0
        : Math.Min(Math.Min(PointSegment(a, c, d), PointSegment(b, c, d)), Math.Min(PointSegment(c, a, b), PointSegment(d, a, b)));
    private static double PolygonDistance(Vector2 a, Vector2 b, Vector2[] polygon)
    {
        if (Inside(a, polygon) || Inside(b, polygon)) return 0;
        double best = double.PositiveInfinity;
        for (int i = 0; i < polygon.Length; i++) best = Math.Min(best, SegmentDistance(a, b, polygon[i], polygon[(i + 1) % polygon.Length]));
        return best;
    }
    private static void AssertClear(Vector2[] points, Vector2[][] polygons, float radius, string label)
    {
        Finite(points);
        foreach (var polygon in polygons)
        {
            foreach (var p in points) Check(!Inside(p, polygon), label + "：节点位于地形内");
            for (int i = 1; i < points.Length; i++)
            {
                double distance = PolygonDistance(points[i - 1], points[i], polygon);
                Check(distance + ClearanceTolerance >= radius, label + "：可见段" + i + "净空=" + distance + " < " + radius);
            }
        }
    }
    private static Vector2[] Hull(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
    {
        var sorted = new[] { a, b, c, d };
        Array.Sort(sorted, (x, y) => x.x == y.x ? x.y.CompareTo(y.y) : x.x.CompareTo(y.x));
        var unique = new List<Vector2>(4);
        foreach (var p in sorted) if (unique.Count == 0 || !Same(p, unique[^1])) unique.Add(p);
        if (unique.Count < 3) return unique.ToArray();
        var chain = new List<Vector2>(8);
        foreach (var p in unique)
        {
            while (chain.Count >= 2 && Cross(chain[^2], chain[^1], p) <= 0) chain.RemoveAt(chain.Count - 1);
            chain.Add(p);
        }
        int lower = chain.Count;
        for (int i = unique.Count - 2; i >= 0; i--)
        {
            var p = unique[i];
            while (chain.Count > lower && Cross(chain[^2], chain[^1], p) <= 0) chain.RemoveAt(chain.Count - 1);
            chain.Add(p);
        }
        chain.RemoveAt(chain.Count - 1); return chain.ToArray();
    }
    private static void AssertSweepClear(Vector2[] before, Vector2[] after, Vector2[] polygon, float radius)
    {
        Check(before.Length == after.Length, "连续扫掠布局意外变化");
        for (int i = 1; i < before.Length; i++)
        {
            var hull = Hull(before[i - 1], before[i], after[i - 1], after[i]);
            if (hull.Length >= 3) foreach (var p in polygon) Check(!Inside(p, hull), "运动段凸包包含障碍顶点");
            for (int j = 0; j < hull.Length; j++)
            {
                double distance = PolygonDistance(hull[j], hull[(j + 1) % hull.Length], polygon);
                Check(distance + ClearanceTolerance >= radius,
                    $"运动段{i}整凸包净空={distance:R} < {radius}；旧=({before[i - 1].x:R},{before[i - 1].y:R})->({before[i].x:R},{before[i].y:R})；新=({after[i - 1].x:R},{after[i - 1].y:R})->({after[i].x:R},{after[i].y:R})");
            }
        }
    }
}
