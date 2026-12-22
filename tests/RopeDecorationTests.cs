using System;
using System.Collections.Generic;
using System.Linq;
using Tuanzi.RopeSpear;
using UnityEngine;

// 实际编译并调用生产 decor；桩只记录精灵变换、容器和控制流，不执行 Futile/Unity GPU。
public static class RopeDecorationTests
{
    internal static IEnumerable<(string Name, Action Run)> Cases
    {
        get
        {
            yield return ("decoration-anchor-pivot-interpolation", PivotInterpolation);
            yield return ("decoration-real-length-tail-frame", LengthAndTailFrame);
            yield return ("decoration-rotated-normal-frame", RotatedFrame);
            yield return ("decoration-visible-tail-outside-shaft-continuous-14px", VisibleTail);
            yield return ("decoration-invalid-geometry-hides", InvalidGeometry);
            yield return ("decoration-repeated-read-is-stateless", RepeatedReads);
            yield return ("decoration-production-init-repeat-no-wrap-sprites", Initialization);
            yield return ("decoration-production-explicit-shaft-keeps-mod-sprites", ExplicitShaft);
            yield return ("decoration-production-default-index-captured-once", DefaultIndex);
            yield return ("decoration-production-unheld-poses-active-long-rope-short-tail", PosesAndLongRope);
            yield return ("decoration-resting-hand", RestingHand);
            yield return ("decoration-draped-tail-ground", DrapedTailGround);
            yield return ("decoration-active-rope-hand", ActiveRopeHand);
            yield return ("decoration-production-grasp-zero-one-other-hand", HeldHands);
            yield return ("decoration-production-hand-switch-other-item-read-only", SwitchHands);
            yield return ("decoration-production-hand-grasp-bidirectional-stale-invalid", InvalidGrasps);
            yield return ("decoration-production-hand-player-graphics-lifecycle-invalid", InvalidPlayers);
            yield return ("decoration-production-hand-max-distance-invalid-restored", HandDistance);
            yield return ("decoration-production-hand-interpolation-two-endpoints-camera", HandInterpolation);
            yield return ("decoration-production-hand-active-long-rope-independent", HeldLongRope);
            yield return ("decoration-production-hand-thrown-ground-never-old-hand", HeldToGround);
            yield return ("decoration-production-hand-invalid-geometry-whole-fallback", InvalidHandGeometry);
            yield return ("decoration-production-held-resource-recovery-two-camera-retired", HeldResources);
            yield return ("decoration-production-held-stateless-no-hotpath-allocation", HeldStateless);
            yield return ("decoration-production-interpolated-anchor-camera-rotation", DrawInterpolation);
            yield return ("decoration-production-vibration-uses-shaft-not-poison-tip", Vibration);
            yield return ("decoration-production-array-clone-no-duplicate", ArrayClone);
            yield return ("decoration-production-array-replacement-restores-tail", ArrayReplacement);
            yield return ("decoration-production-inplace-shaft-replacement-recovers", InPlaceReplacement);
            yield return ("decoration-production-partial-lines-keeps-other-mod-slots", PartialLines);
            yield return ("decoration-production-container-detach-and-follow", ContainerFollow);
            yield return ("decoration-production-reorder-stays-below-occluder", Reorder);
            yield return ("decoration-production-double-camera-independent", DoubleCamera);
            yield return ("decoration-production-camera-identity-rebind", CameraRebind);
            yield return ("decoration-production-base-cleanup-never-resurrects", BaseCleanup);
            yield return ("decoration-production-room-abstract-delete-invalid-never-resurrects", InvalidLifecycle);
            yield return ("decoration-production-remove-only-owned-sprites", ManualRemoval);
            yield return ("decoration-production-poison-index-cached-until-reinit", PoisonReinitialization);
            yield return ("decoration-production-disabled-invalid-style-shaft-hidden", HiddenAndInvalidDraw);
            yield return ("decoration-production-invalid-index-does-not-guess", InvalidIndex);
            yield return ("decoration-production-finite-camera-subtraction-overflow-hides", CameraOverflow);
        }
    }

    public static string RunAll()
    {
        int passed = 0;
        foreach (var test in Cases)
        {
            try { test.Run(); passed++; }
            catch (Exception ex) { throw new InvalidOperationException(test.Name + "：" + ex.Message, ex); }
        }
        return "生产装饰几何/绘制记录专项通过=" + passed + "；未验证 Futile/Unity GPU 实机可见性、真实相机调度或地形穿透。";
    }

    private static void PivotInterpolation()
    {
        Near(RopeDecorationGeometry.InterpolatedAnchorY(false, false, 0.5f), 0.5f);
        Near(RopeDecorationGeometry.InterpolatedAnchorY(true, true, 0.5f), 0.85f);
        Near(RopeDecorationGeometry.InterpolatedAnchorY(false, true, 0f), 0.5f);
        Near(RopeDecorationGeometry.InterpolatedAnchorY(false, true, 0.5f), 0.675f);
        Near(RopeDecorationGeometry.InterpolatedAnchorY(false, true, 1f), 0.85f);
        Near(RopeDecorationGeometry.InterpolatedAnchorY(true, false, 0.25f), 0.7625f);
        Near(RopeDecorationGeometry.InterpolatedAnchorY(false, true, -1f), 0.5f);
        Near(RopeDecorationGeometry.InterpolatedAnchorY(false, true, 2f), 0.85f);
        Require(float.IsNaN(RopeDecorationGeometry.InterpolatedAnchorY(false, true, float.NaN)), "非法插值被使用");
    }

    private static void LengthAndTailFrame()
    {
        var position = new Vector2(100, 200);
        Point(Frame(position, Vector2.up, 0.5f, 52f).Tail, new Vector2(100, 174));
        Point(Frame(position, Vector2.up, 0.85f, 52f).Tail, new Vector2(100, 155.8f));
        Point(Frame(position, Vector2.up, 0.85f, 80f).Tail, new Vector2(100, 132));
        Point(Frame(position, Vector2.up,
            RopeDecorationGeometry.InterpolatedAnchorY(false, true, 0.5f), 80f).Tail, new Vector2(100, 146));
    }

    private static void RotatedFrame()
    {
        var frame = Frame(new Vector2(10, 20), new Vector2(3, 4), 0.5f, 52f);
        Point(frame.Direction, new Vector2(0.6f, 0.8f));
        Point(frame.Normal, new Vector2(-0.8f, 0.6f));
        Near(Vector2.Dot(frame.Direction, frame.Normal), 0f);
        Point(frame.Tail, new Vector2(-5.6f, -0.8f));
        Point(Frame(new Vector2(10, 20), new Vector2(0, -1), 0.85f, 52f).Tail, new Vector2(10, 64.2f));
        Point(Frame(Vector2.zero, new Vector2(0, 0.000001f), 0.5f, 52f).Direction, Vector2.up);
    }

    private static void VisibleTail()
    {
        // 落地、抛出及没有有效玩家手时，仍保留杆外三段 14px 尾绳。
        foreach (var direction in new[] { Vector2.up, Vector2.right, -Vector2.up, -Vector2.right, new Vector2(-3, -4) })
        foreach (float length in new[] { 20f, 52f, 80f })
        foreach (float anchor in new[] { 0.5f, 0.675f, 0.85f })
        {
            var frame = Frame(new Vector2(100, 200), direction, anchor, length);
            var end = frame.Tail;
            float total = 0f;
            for (int i = 0; i < RopeDecorationGeometry.TailSegments; i++)
            {
                Require(RopeDecorationGeometry.TryTailSegment(frame, i, 14f, 0.7f, out var tail), "合法尾段被拒绝");
                Point(tail.Start, end);
                Point(tail.Start + tail.Direction * tail.Length, tail.End);
                Near(tail.Length, 14f / 3f);
                Require(Vector2.Dot(tail.End - frame.Tail, frame.Direction) < 0f, "短尾仍埋在矛杆内部");
                end = tail.End;
                total += tail.Length;
            }
            Near(total, 14f);
            Require(Vector2.Distance(end, frame.Tail) <= 14.0001f, "短尾超出配置长度包络");
        }
        var horizontal = Frame(Vector2.zero, Vector2.right, 0.5f, 52f);
        Require(RopeDecorationGeometry.TryTailSegment(horizontal, 2, 14, 0.7f, out var last), "水平尾段失败");
        Require(last.End.y < horizontal.Tail.y, "水平矛尾没有自然下垂");
    }

    private static void InvalidGeometry()
    {
        var frame = Frame(Vector2.zero, Vector2.up, 0.5f, 52);
        foreach (float value in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
        {
            Require(!RopeDecorationGeometry.TryFrame(new Vector2(value, 0), Vector2.up, 0.5f, 52, out _), "非法位置被接受");
            Require(!RopeDecorationGeometry.TryFrame(Vector2.zero, new Vector2(0, value), 0.5f, 52, out _), "非法旋转被接受");
            Require(!RopeDecorationGeometry.TryFrame(Vector2.zero, Vector2.up, value, 52, out _), "非法锚点被接受");
            Require(!RopeDecorationGeometry.TryFrame(Vector2.zero, Vector2.up, 0.5f, value, out _), "非法矛长被接受");
            Require(!RopeDecorationGeometry.TryLine(Vector2.zero, Vector2.up, value, out _), "非法宽度被接受");
            Require(!RopeDecorationGeometry.TryTailSegment(frame, 0, value, 0.7f, out _), "非法尾长被接受");
        }
        Require(!RopeDecorationGeometry.TryFrame(Vector2.zero, Vector2.zero, 0.5f, 52, out _), "无旋转却伪造方向");
        foreach (float length in new[] { 0f, -1f })
        {
            Require(!RopeDecorationGeometry.TryFrame(Vector2.zero, Vector2.up, 0.5f, length, out _), "非正矛长被接受");
            Require(!RopeDecorationGeometry.TryTailSegment(frame, 0, length, 0.7f, out _), "非正尾长被接受");
        }
        foreach (float width in new[] { 0f, -1f, float.MaxValue })
            Require(!RopeDecorationGeometry.TryTailSegment(frame, 0, 14, width, out _), "非正或溢出宽度被接受");
        foreach (int segment in new[] { -1, 3, int.MaxValue })
            Require(!RopeDecorationGeometry.TryTailSegment(frame, segment, 14, 0.7f, out _), "非法尾段索引被使用");
        Require(!RopeDecorationGeometry.TryTailSegment(default, 0, 14, 0.7f, out _), "无效姿态被使用");
        Require(!RopeDecorationGeometry.TryFrame(Vector2.zero, Vector2.up, 1.01f, 52, out _), "矛外锚点被接受");
        Require(!RopeDecorationGeometry.TryLine(Vector2.zero, Vector2.zero, 0.7f, out _), "重合端点被接受");
    }

    private static void RepeatedReads()
    {
        var frame = Frame(new Vector2(100, 200), new Vector2(3, 4), 0.675f, 52);
        Require(RopeDecorationGeometry.TryTailSegment(frame, 2, 14, 0.7f, out var first), "首次读取失败");
        for (int i = 0; i < 2000; i++)
        {
            Require(RopeDecorationGeometry.TryTailSegment(frame, 2, 14, 0.7f, out var current), "重复读取失败");
            Point(first.Start, current.Start);
            Point(first.End, current.End);
            Near(first.Length, current.Length);
        }
    }

    private static void Initialization()
    {
        var f = new Fixture(append: false);
        var original = f.Leaser.sprites;
        f.Decor.AfterAddToContainer(f.Leaser, f.Camera);
        Require(ReferenceEquals(original, f.Leaser.sprites), "初始化前的 AddToContainer 创建了资源");
        f.Append();
        Require(f.Lines.Length == 3 && f.Lines.All(s => !s.isVisible), "不是只创建三段未显示尾绳");
        var combined = f.Leaser.sprites;
        for (int i = 0; i < 20; i++) f.Decor.AppendSprites(f.Leaser, f.Camera, 0);
        Require(ReferenceEquals(combined, f.Leaser.sprites), "重复初始化无故重复追加数组");
        OneEach(f);
        f.Draw();
        Visible(f);
        Point(Start(f.Lines[0]), new Vector2(100, 174));
    }

    private static void ExplicitShaft()
    {
        var f = new Fixture(baseCount: 3);
        var before = f.BaseSprites.Select(Snapshot).ToArray();
        f.Draw();
        Visible(f);
        Point(Start(f.Lines[0]), new Vector2(100, 174));
        for (int i = 0; i < before.Length; i++)
        {
            Require(ReferenceEquals(f.Leaser.sprites![i], f.BaseSprites[i]), "覆盖了其他模组精灵");
            Require(before[i].Equals(Snapshot(f.BaseSprites[i])), "装饰改写了本体或其他模组变换");
        }
        Require(f.Leaser.sprites!.Length == 6, "创建了缠绕或连手精灵");
    }

    private static void DefaultIndex()
    {
        var f = new Fixture(append: false);
        f.Append(-1);
        var extra = new FSprite("其他模组追加");
        f.Container.AddChild(extra);
        f.Leaser.sprites = f.Leaser.sprites!.Concat(new[] { extra }).ToArray();
        f.Shaft.x = 123f;
        f.Shaft.y = 234f;
        f.Draw(vibrating: true);
        Point(Start(f.Lines[0]), new Vector2(123, 208));
        Require(ReferenceEquals(f.Leaser.sprites![^1], extra), "默认恢复改变了其他模组槽位");
        OneEach(f);
        var legacyMulti = new Fixture(shaftIndex: 1, baseCount: 2, append: false);
        legacyMulti.Append(-1);
        legacyMulti.Draw(vibrating: true);
        Point(Start(legacyMulti.Lines[0]), new Vector2(100, 174));
    }

    private static void PosesAndLongRope()
    {
        var f = new Fixture();
        // 长绳与身份装饰互斥。
        f.Style.WrapTurns = int.MaxValue;
        f.Style.MaxHandDistance = float.NaN;
        foreach (Weapon.Mode pose in Enum.GetValues<Weapon.Mode>())
        foreach (bool active in new[] { false, true })
        {
            f.Spear.mode = pose;
            f.Draw(active: active);
            if (active) { Hidden(f); continue; }
            Visible(f);
            RecordedTail(f, Frame(new Vector2(100, 200), Vector2.up, 0.5f, 52), Vector2.zero);
            Require(f.Leaser.sprites!.Length == 4, "姿态切换追加了手连或缠绕");
        }
    }

    private static void DrapedTailGround()
    {
        var room = new Room(20,10);
        for (int x=0;x<20;x++) room.SetTile(x,1,Room.Tile.TerrainType.Solid);
        var world = new RoomRopeCollisionWorld(room);
        world.BeginRouteFrame(new RopeTetherConfig());
        foreach (var direction in new[] { new Vector2(0,-1), new Vector2(-1,0) })
        {
            var center = direction.y < 0 ? new Vector2(150,65) : new Vector2(150,43);
            Require(RopeDecorationGeometry.TryFrame(center,direction,.5f,47.5f,out var frame),"tail frame");
            var colliders = new List<RopeCollider>();
            Require(RopeDecorationGeometry.TryDrapedTail(frame,68f,.66f,world,colliders,
                out var first,out var second,out var third),"draped tail");
            var lines = new[]{first,second,third}.Where(l=>l.Length>0).ToArray();
            Require(lines.Length>=2 && lines[^1].Start.y < 42f && lines[^1].End.y < 42f,"tail did not reach floor");
            Require(lines.Sum(l=>l.Length) > 62f,"tail did not use material");
            foreach(var line in lines)
            foreach(var collider in colliders)
                Require(RopeCollisionGeometry.Distance(line.Start,line.End,collider,out _,out _,out _) >= .66f,"tail intersects floor");
        }
    }

    private static void ActiveRopeHand()
    {
        foreach (int throwingHand in new[] { 0, 1 })
        {
            var f = new Fixture(baseCount: 3);
            var player = f.Hold(throwingHand);
            var graphics = (PlayerGraphics)player.graphicsModule!;
            int ropeHand = 1 - throwingHand;
            Require(RopeSpearDecoration.SelectRopeHand(player, ropeHand) == ropeHand, "rope hand not retained");
            var hand = graphics.hands![ropeHand]!;
            hand.pos = hand.lastPos = player.firstChunk.pos;
            hand.mode = Limb.Mode.Retracted;
            var expected = RopeSpearDecoration.RestHand(player, ropeHand, 1f);
            Point(RopeSpearDecoration.ActiveHandPosition(player, ropeHand), expected);
            player.grasps[ropeHand] = player.grasps[throwingHand];
            player.grasps[throwingHand] = null;
            Require(RopeSpearDecoration.SelectRopeHand(player, ropeHand) == throwingHand, "rope hand not transferred");
        }
    }

    private static void RestingHand()
    {
        foreach(int held in new[]{0,1})
        {
            var f = new Fixture(baseCount:3);
            var player = f.Hold(held);
            var other = ((PlayerGraphics)player.graphicsModule!).hands![1-held]!;
            other.mode = Limb.Mode.Retracted;
            other.lastPos = other.pos = player.firstChunk.pos;
            f.Draw();
            RecordedHand(f,new Vector2(100,174),new Vector2(held==0 ? 102 : 88,189),Vector2.zero);
        }
    }

    private static void HeldHands()
    {
        foreach (int heldIndex in new[] { 0, 1 })
        {
            var f = new Fixture(baseCount: 3);
            var player = f.Hold(heldIndex);
            var graphics = (PlayerGraphics)player.graphicsModule!;
            var hands = graphics.hands!;
            var bases = f.BaseSprites.Select(Snapshot).ToArray();
            f.Draw();
            RecordedHand(f, new Vector2(100, 174), hands[1 - heldIndex]!.pos, Vector2.zero);
            Require(Vector2.Distance(End(f.Lines[^1]), hands[heldIndex]!.pos) > 1f, "错误连到拿矛的同一只手");
            Require(End(f.Lines[0]).y < 174f && End(f.Lines[1]).y < 174f, "水平连手绳没有略下垂");
            Require(f.Leaser.sprites!.Length == 6, "连手额外创建了精灵");
            for (int i = 0; i < bases.Length; i++)
                Require(bases[i].Equals(Snapshot(f.BaseSprites[i])), "连手改写本体或其他模组精灵");
            OneEach(f);
        }
    }

    private static void SwitchHands()
    {
        var f = new Fixture();
        var player = f.Hold(0);
        var graphics = (PlayerGraphics)player.graphicsModule!;
        var otherItem = new PhysicalObject(new BodyChunk(new Vector2(60, 174), 3)) { room = f.Room };
        var itemGrasp = new Creature.Grasp(player, otherItem, 1);
        player.grasps![1] = itemGrasp;
        otherItem.grabbedBy.Add(itemGrasp);
        var spearGrasp = player.grasps[0]!;
        var body = player.bodyChunks[0];
        body.vel = new Vector2(7, 8);
        var before = (body.pos, body.lastPos, body.vel, otherItem.firstChunk.pos, otherItem.firstChunk.vel,
            graphics.hands![0]!.lastPos, graphics.hands[0]!.pos, graphics.hands[1]!.lastPos, graphics.hands[1]!.pos);
        var array = f.Leaser.sprites;
        f.Draw();
        RecordedHand(f, new Vector2(100, 174), graphics.hands[1]!.pos, Vector2.zero);
        // 与真实 SwitchGrasps/UpdateGraspIndexes 一致，由测试显式更新字段，不模拟玩家行为。
        player.grasps[0] = itemGrasp;
        player.grasps[1] = spearGrasp;
        itemGrasp.graspUsed = 0;
        spearGrasp.graspUsed = 1;
        f.Draw();
        RecordedHand(f, new Vector2(100, 174), graphics.hands[0]!.pos, Vector2.zero);
        Require(before.Equals((body.pos, body.lastPos, body.vel, otherItem.firstChunk.pos, otherItem.firstChunk.vel,
            graphics.hands[0]!.lastPos, graphics.hands[0]!.pos, graphics.hands[1]!.lastPos, graphics.hands[1]!.pos)),
            "视觉连接改动玩家身体、手或另一只手持有的物品");
        Require(ReferenceEquals(player.grasps[1], spearGrasp) && ReferenceEquals(player.grasps[0], itemGrasp)
            && ReferenceEquals(f.Spear.grabbedBy[0], spearGrasp) && ReferenceEquals(otherItem.grabbedBy[0], itemGrasp),
            "绘制写回了抓握身份");
        Require(ReferenceEquals(array, f.Leaser.sprites), "换手重新分配精灵数组");
        OneEach(f);
    }

    private static void InvalidGrasps()
    {
        foreach (int invalid in Enumerable.Range(0, 14))
        {
            var f = new Fixture();
            var player = f.Hold(0);
            var grasp = player.grasps![0]!;
            f.Draw();
            RecordedHand(f, new Vector2(100, 174), new Vector2(60, 174), Vector2.zero);
            if (invalid == 0) f.Spear.grabbedBy.Clear();
            if (invalid == 1) player.grasps[0] = null;
            if (invalid == 2) player.grasps[0] = new Creature.Grasp(player, f.Spear, 0);
            if (invalid == 3) grasp.discontinued = true;
            if (invalid == 4) grasp.grabbed = new PhysicalObject();
            if (invalid == 5) grasp.grabber = new Creature();
            if (invalid == 6) grasp.graspUsed = -1;
            if (invalid == 7) grasp.graspUsed = 2;
            if (invalid == 8) { player.grasps[1] = grasp; player.grasps[0] = null; }
            if (invalid == 9) player.grasps = null;
            if (invalid == 10) player.grasps = new Creature.Grasp?[1];
            if (invalid == 11) f.Spear.grabbedBy[0] = null!;
            if (invalid == 12)
            {
                var duplicate = new Creature.Grasp(player, f.Spear, 1);
                player.grasps[1] = duplicate;
                f.Spear.grabbedBy.Add(duplicate);
            }
            if (invalid == 13) player.grasps[1] = new Creature.Grasp(player, f.Spear, 1);
            f.Draw();
            RecordedDefaultTail(f);
        }
        var recovery = new Fixture();
        var holder = recovery.Hold(1);
        recovery.Spear.grabbedBy.Insert(0, new Creature.Grasp(holder, recovery.Spear, 0) { discontinued = true });
        recovery.Draw();
        RecordedHand(recovery, new Vector2(100, 174), new Vector2(130, 174), Vector2.zero);
    }

    private static void InvalidPlayers()
    {
        foreach (int invalid in Enumerable.Range(0, 16))
        {
            var f = new Fixture();
            var player = f.Hold(0);
            var graphics = (PlayerGraphics)player.graphicsModule!;
            f.Draw();
            if (invalid == 0) player.slatedForDeletetion = true;
            if (invalid == 1) player.inShortcut = true;
            if (invalid == 2) player.room = new Room(20, 20);
            if (invalid == 3) player.room = null;
            if (invalid == 4) player.abstractPhysicalObject.realizedObject = null;
            if (invalid == 5) player.abstractPhysicalObject.realizedObject = new PhysicalObject();
            if (invalid == 6) player.graphicsModule = null;
            if (invalid == 7) player.graphicsModule = new GraphicsModule(player);
            if (invalid == 8) graphics.dispose = true;
            if (invalid == 9) graphics.owner = new Player();
            if (invalid == 10) graphics.hands = null;
            if (invalid == 11) graphics.hands = new SlugcatHand?[1];
            if (invalid == 12) graphics.hands![0] = null;
            if (invalid == 13) graphics.hands![1] = null;
            if (invalid == 14) graphics.hands![1] = graphics.hands[0];
            if (invalid == 15) player.abstractPhysicalObject = null!;
            f.Draw();
            RecordedDefaultTail(f);
            Require(ReferenceEquals(f.Shaft.container, f.Container), "无效玩家使矛装饰宿主被清理");
        }
    }

    private static void HandDistance()
    {
        var f = new Fixture();
        var player = f.Hold(0);
        var other = ((PlayerGraphics)player.graphicsModule!).hands![1]!;
        foreach (float invalid in new[] { 0f, -1f, float.NaN, float.PositiveInfinity, float.NegativeInfinity, 39f })
        {
            f.Style.MaxHandDistance = 70f;
            f.Draw();
            RecordedHand(f, new Vector2(100, 174), new Vector2(60, 174), Vector2.zero);
            f.Style.MaxHandDistance = invalid;
            f.Draw();
            RecordedDefaultTail(f);
        }
        f.Style.MaxHandDistance = 40f;
        f.Draw();
        RecordedHand(f, new Vector2(100, 174), new Vector2(60, 174), Vector2.zero);
        f.Style.MaxHandDistance = 70f;
        other.lastPos = other.pos = new Vector2(29.9f, 174);
        f.Draw();
        RecordedDefaultTail(f);
        other.lastPos = other.pos = new Vector2(30, 174);
        f.Draw();
        RecordedHand(f, new Vector2(100, 174), other.pos, Vector2.zero);
        other.lastPos = other.pos = new Vector2(20, 174);
        f.Style.MaxHandDistance = 80f;
        f.Draw();
        RecordedHand(f, new Vector2(100, 174), other.pos, Vector2.zero);
    }

    private static void HandInterpolation()
    {
        foreach (int held in new[] { 0, 1 })
        foreach (float t in new[] { 0f, 0.5f, 1f })
        foreach (var camera in new[] { Vector2.zero, new Vector2(15, 25), new Vector2(-90, 140) })
        {
            var f = new Fixture();
            var player = f.Hold(held);
            var hands = ((PlayerGraphics)player.graphicsModule!).hands!;
            hands[held]!.lastPos = new Vector2(100, 200);
            hands[held]!.pos = new Vector2(140, 240);
            var other = hands[1 - held]!;
            other.lastPos = new Vector2(75, 172);
            other.pos = new Vector2(90, 208);
            f.Spear.firstChunk.pos = new Vector2(140, 240);
            f.Spear.rotation = Vector2.right;
            f.Draw(stack: t, camPos: camera, pivot: true);
            var direction = (Vector2)Vector3.Slerp(Vector2.up, Vector2.right, t);
            var frame = Frame(new Vector2(100, 200) + new Vector2(40, 40) * t, direction,
                RopeDecorationGeometry.InterpolatedAnchorY(false, true, t), 52f);
            var hand = other.lastPos + (other.pos - other.lastPos) * t;
            RecordedHand(f, frame.Tail, hand, camera);
            Require(Vector2.Distance(End(f.Lines[^1]) + camera, hands[held]!.pos) > 1f, "插值连接使用拿矛手或当前帧而非插值手");
        }
        var vibrating = new Fixture(shaftIndex: 1, baseCount: 2);
        var holder = vibrating.Hold(1);
        var hand0 = ((PlayerGraphics)holder.graphicsModule!).hands![0]!;
        hand0.lastPos = new Vector2(130, 174);
        hand0.pos = new Vector2(150, 220);
        vibrating.BaseSprites[0].x = 800f;
        vibrating.BaseSprites[0].y = 900f;
        vibrating.Shaft.x = 123f;
        vibrating.Shaft.y = 234f;
        var before = Snapshot(vibrating.Shaft);
        var cam = new Vector2(20, 30);
        vibrating.Draw(stack: 0.5f, camPos: cam, lastPivot: true, pivot: false, length: 80f, vibrating: true);
        RecordedHand(vibrating, new Vector2(143, 210), new Vector2(140, 197), cam);
        Require(before.Equals(Snapshot(vibrating.Shaft)), "手绳改写杆或另采随机振动");
    }

    private static void HeldLongRope()
    {
        var f = new Fixture();
        f.Hold(0);
        f.Draw(active: false);
        var prior = f.Lines.Select(Snapshot).ToArray();
        f.Style.WrapTurns = int.MaxValue;
        f.Draw(active: true);
        Hidden(f);
        f.Draw(active: false);
        RecordedHand(f, new Vector2(100, 174), new Vector2(60, 174), Vector2.zero);
        for (int i = 0; i < prior.Length; i++) Require(prior[i].Equals(Snapshot(f.Lines[i])), "活动受力长绳改变了独立装饰");
        Require(f.Leaser.sprites!.Length == 4, "活动长绳或缠绕参数追加了装饰精灵");
    }

    private static void HeldToGround()
    {
        var f = new Fixture();
        var player = f.Hold(1);
        foreach (Weapon.Mode pose in Enum.GetValues<Weapon.Mode>())
        {
            if (pose == Weapon.Mode.Carried) continue;
            f.Spear.mode = Weapon.Mode.Carried;
            f.Draw();
            RecordedHand(f, new Vector2(100, 174), new Vector2(130, 174), Vector2.zero);
            // 即使另一模组尚未清理旧 grasp，真正抛出/落地/背负也绝不能连旧手。
            f.Spear.mode = pose;
            f.Draw(active: true);
            Hidden(f);
            f.Draw(active: false);
            RecordedDefaultTail(f);
        }
        f.Spear.mode = Weapon.Mode.Carried;
        player.grasps![1] = null;
        f.Draw();
        RecordedDefaultTail(f);
        f.Spear.grabbedBy.Clear();
        f.Draw();
        RecordedDefaultTail(f);
    }

    private static void InvalidHandGeometry()
    {
        foreach (int index in new[] { 0, 1 })
        foreach (float invalid in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
        foreach (bool last in new[] { false, true })
        foreach (float t in new[] { 0f, 0.5f, 1f })
        {
            var f = new Fixture();
            var player = f.Hold(0);
            var hand = ((PlayerGraphics)player.graphicsModule!).hands![index]!;
            f.Draw();
            if (last) hand.lastPos = new Vector2(invalid, 174);
            else hand.pos = new Vector2(60, invalid);
            f.Draw(stack: t);
            RecordedDefaultTail(f);
        }
        var overlap = new Fixture();
        var holder = overlap.Hold(0);
        var other = ((PlayerGraphics)holder.graphicsModule!).hands![1]!;
        other.lastPos = other.pos = new Vector2(100, 174);
        overlap.Draw();
        RecordedDefaultTail(overlap);
        other.lastPos = new Vector2(-3e38f, 174);
        other.pos = new Vector2(3e38f, 174);
        overlap.Style.MaxHandDistance = float.MaxValue;
        overlap.Draw(stack: 0.5f);
        RecordedDefaultTail(overlap);
        other.lastPos = other.pos = new Vector2(60, 174);
        overlap.Style.HalfWidth = float.MaxValue;
        overlap.Draw();
        Hidden(overlap);
        overlap.Style.HalfWidth = 0.7f;
        overlap.Spear.rotation = new Vector2(float.NaN, 0);
        overlap.Draw();
        Hidden(overlap);
        foreach (int segment in new[] { -1, 3 })
            Require(!RopeDecorationGeometry.TryHandSegment(Vector2.zero, Vector2.up, segment, 0.7f, out _), "无效手绳索引被接受");
        var overflow = new Fixture();
        var overflowPlayer = overflow.Hold(0);
        overflow.Draw();
        var distant = ((PlayerGraphics)overflowPlayer.graphicsModule!).hands![1]!;
        distant.lastPos = distant.pos = new Vector2(1e38f, 174);
        overflow.Style.MaxHandDistance = float.MaxValue;
        // 第一段屏幕坐标仍有限，后段相减才溢出，必须整条隐藏而非留下一段。
        overflow.Draw(camPos: new Vector2(-3e38f, 0));
        Hidden(overflow);
        Require(overflow.Lines.All(line => RopeDecorationGeometry.Finite(line.x)
            && RopeDecorationGeometry.Finite(line.y) && RopeDecorationGeometry.Finite(line.scaleY)
            && RopeDecorationGeometry.Finite(line.rotation)), "手绳后段失败写入了非有限精灵变换");
    }

    private static void HeldResources()
    {
        var f = new Fixture(baseCount: 3);
        f.Hold(0);
        f.Draw();
        var camera2 = new RoomCamera { room = f.Room };
        var shaft2 = new FSprite("第二相机杆");
        var container2 = new FContainer();
        container2.AddChild(shaft2);
        var leaser2 = new RoomCamera.SpriteLeaser { sprites = new[] { shaft2 } };
        f.Decor.AppendSprites(leaser2, camera2, 0);
        var secondLines = leaser2.sprites!.Skip(1).ToArray();
        var camPos = new Vector2(50, 60);
        f.Decor.Draw(f.Spear, leaser2, camera2, 0.5f, camPos, Vector2.up, false, false, false, f.Style);
        RecordedHandLines(secondLines, new Vector2(100, 174), new Vector2(60, 174), camPos);
        var secondPrior = secondLines.Select(Snapshot).ToArray();
        var replacement = new FSprite("替换杆");
        var mod = new FSprite("其他模组保留");
        var replacementContainer = new FContainer();
        replacementContainer.AddChild(replacement);
        replacementContainer.AddChild(mod);
        f.Leaser.sprites = new[] { replacement, mod };
        f.Draw(camPos: new Vector2(10, 20));
        RecordedHand(f, new Vector2(100, 174), new Vector2(60, 174), new Vector2(10, 20));
        Require(f.Leaser.sprites!.Length == 5 && ReferenceEquals(f.Leaser.sprites[1], mod), "手绳恢复覆盖其他模组槽位");
        OneEach(f);
        Require(f.Lines.All(s => ReferenceEquals(s.container, replacementContainer)), "手绳没有跟随新杆容器");
        for (int i = 0; i < secondPrior.Length; i++) Require(secondPrior[i].Equals(Snapshot(secondLines[i])), "第一相机恢复改写第二相机");
        f.Decor.RemoveSprites(f.Leaser);
        f.Draw();
        Detached(f);
        Require(secondLines.All(s => s.isVisible && ReferenceEquals(s.container, container2)), "退休一台相机清理了另一台手绳");
        f.Leaser.sprites = new[] { replacement, mod };
        var retired = f.Leaser.sprites;
        f.Draw();
        f.Decor.AfterAddToContainer(f.Leaser, f.Camera);
        Detached(f);
        Require(ReferenceEquals(retired, f.Leaser.sprites), "有效持有者使退休 leaser 复活");
        f.Decor.AppendSprites(f.Leaser, f.Camera, 0);
        f.Draw();
        RecordedHand(f, new Vector2(100, 174), new Vector2(60, 174), Vector2.zero);
        OneEach(f);
        f.Leaser.CleanSpritesAndRemove();
        f.Draw();
        f.Decor.AppendSprites(f.Leaser, f.Camera, 0);
        Detached(f);
    }

    private static void HeldStateless()
    {
        var f = new Fixture();
        f.Hold(0);
        for (int i = 0; i < 100; i++) f.Draw();
        var prior = f.Lines.Select(Snapshot).ToArray();
        var array = f.Leaser.sprites;
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 2000; i++) f.Draw(active: (i & 1) == 0);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Require(allocated == 0, "稳定手持绘制热路径发生分配：" + allocated);
        Require(ReferenceEquals(array, f.Leaser.sprites), "稳定手持绘制替换精灵数组");
        for (int i = 0; i < prior.Length; i++) Require(prior[i].Equals(Snapshot(f.Lines[i])), "静态视觉读取累计了状态");
        OneEach(f);
    }

    private static void DrawInterpolation()
    {
        var f = new Fixture();
        f.Spear.firstChunk.lastPos = new Vector2(100, 200);
        f.Spear.firstChunk.pos = new Vector2(140, 240);
        f.Spear.rotation = Vector2.right;
        var cameraPosition = new Vector2(15, 25);
        f.Draw(stack: 0.5f, camPos: cameraPosition, lastPivot: false, pivot: true);
        var frame = Frame(new Vector2(120, 220), new Vector2(1, 1), 0.675f, 52);
        RecordedTail(f, frame, cameraPosition);
        Near(f.Lines.Sum(s => s.scaleY), 14f);
        f.Draw(stack: 0.25f, camPos: cameraPosition, lastPivot: true, pivot: false, length: 80f);
        Vector2 direction = Vector3.Slerp(Vector2.up, Vector2.right, 0.25f);
        RecordedTail(f, Frame(new Vector2(110, 210), direction, 0.7625f, 80), cameraPosition);
    }

    private static void Vibration()
    {
        var f = new Fixture(shaftIndex: 1, baseCount: 2);
        f.BaseSprites[0].x = 800f;
        f.BaseSprites[0].y = 900f;
        f.Shaft.x = 123f;
        f.Shaft.y = 234f;
        var before = Snapshot(f.Shaft);
        f.Draw(vibrating: true, camPos: new Vector2(20, 30));
        Point(Start(f.Lines[0]), new Vector2(123, 208));
        Require(before.Equals(Snapshot(f.Shaft)), "短尾改写了本体振动变换");
        RecordedTail(f, Frame(new Vector2(143, 264), Vector2.up, 0.5f, 52), new Vector2(20, 30));
    }

    private static void ArrayClone()
    {
        var f = new Fixture();
        f.Draw();
        f.Leaser.sprites = f.Leaser.sprites!.ToArray();
        var copied = f.Leaser.sprites;
        for (int i = 0; i < 20; i++) f.Draw();
        Require(ReferenceEquals(copied, f.Leaser.sprites), "换数组身份但未丢精灵仍重复追加");
        OneEach(f);
        Visible(f);
    }

    private static void ArrayReplacement()
    {
        var f = new Fixture();
        f.Draw();
        f.Leaser.RemoveAllSpritesFromContainer();
        var newShaft = new FSprite("新本体杆") { x = 100, y = 200 };
        var mod = new FSprite("替换后其他模组");
        f.Container.AddChild(newShaft);
        f.Container.AddChild(mod);
        f.Leaser.sprites = new[] { newShaft, mod };
        f.Draw();
        Visible(f);
        Require(f.Leaser.sprites!.Length == 5 && ReferenceEquals(f.Leaser.sprites[0], newShaft)
            && ReferenceEquals(f.Leaser.sprites[1], mod), "替换后未恢复或覆盖本体/其他模组");
        OneEach(f);
        for (int i = 0; i < 20; i++) f.Draw();
        Require(f.Leaser.sprites.Length == 5, "每帧恢复重复追加");
    }

    private static void InPlaceReplacement()
    {
        var f = new Fixture();
        f.Draw();
        var originalArray = f.Leaser.sprites;
        var next = new FSprite("原数组中的新杆");
        var nextContainer = new FContainer();
        nextContainer.AddChild(next);
        f.Leaser.sprites![0] = next;
        f.Draw();
        Require(ReferenceEquals(originalArray, f.Leaser.sprites), "原地换杆追加数组");
        Require(f.Lines.All(line => ReferenceEquals(line.container, nextContainer)), "原地换杆没有重新绑定容器");
        Require(ReferenceEquals(f.Shaft.container, f.Container), "装饰移除了不属于自己的旧本体精灵");
        Visible(f);
        OneEach(f);
    }

    private static void PartialLines()
    {
        var f = new Fixture();
        f.Draw();
        var mod = new FSprite("占据原尾段槽位的其他模组");
        f.Container.AddChild(mod);
        f.Leaser.sprites![2] = mod;
        f.Draw();
        Require(f.Leaser.sprites!.Length == 5 && ReferenceEquals(f.Leaser.sprites[2], mod), "丢失部分资源时覆盖了其他模组槽位");
        OneEach(f);
        Visible(f);
    }

    private static void ContainerFollow()
    {
        var f = new Fixture();
        f.Draw();
        f.Shaft.RemoveFromContainer();
        f.Draw();
        Detached(f);
        var nextContainer = new FContainer();
        nextContainer.AddChild(f.Shaft);
        f.Decor.AfterAddToContainer(f.Leaser, f.Camera);
        Require(f.Lines.All(line => ReferenceEquals(line.container, nextContainer)), "AddToContainer 后未跟杆");
        f.Draw();
        Visible(f);
        Require(f.Container.testChildren.Count == 0, "旧容器残留尾绳");
        var thirdContainer = new FContainer();
        thirdContainer.AddChild(f.Shaft);
        f.Draw();
        Require(f.Lines.All(line => ReferenceEquals(line.container, thirdContainer)), "Draw 未恢复漏掉的容器迁移通知");
    }

    private static void Reorder()
    {
        var f = new Fixture();
        var blocker = new FSprite("杆前的遮挡物");
        f.Container.AddChild(blocker);
        f.Draw();
        Require(f.Container.GetChildIndex(f.Lines[^1]) < f.Container.GetChildIndex(blocker), "短尾被搬到全局最前而越过遮挡物");
        var background = new FSprite("杆后的对象");
        f.Container.AddChild(background);
        f.Container.AddChild(f.Shaft);
        f.Container.AddChild(blocker);
        f.Draw();
        int shaft = f.Container.GetChildIndex(f.Shaft);
        for (int i = 0; i < f.Lines.Length; i++)
            Require(f.Container.GetChildIndex(f.Lines[i]) == shaft + 1 + i, "杆原地换遮挡顺序后尾段未紧邻杆");
        Require(f.Container.GetChildIndex(f.Lines[^1]) < f.Container.GetChildIndex(blocker), "重排越过杆前对象");
    }

    private static void DoubleCamera()
    {
        var f = new Fixture();
        var camera2 = new RoomCamera { room = f.Room };
        var shaft2 = new FSprite("第二相机杆");
        var container2 = new FContainer();
        container2.AddChild(shaft2);
        var leaser2 = new RoomCamera.SpriteLeaser { sprites = new[] { shaft2 } };
        f.Decor.AppendSprites(leaser2, camera2, 0);
        var lines2 = leaser2.sprites!.Skip(1).ToArray();
        f.Draw(camPos: new Vector2(10, 20));
        f.Decor.Draw(f.Spear, leaser2, camera2, 1f, new Vector2(50, 60), Vector2.up, false, false, false, f.Style);
        Point(Start(f.Lines[0]), new Vector2(90, 154));
        Point(Start(lines2[0]), new Vector2(50, 114));
        Require(!f.Lines.Intersect(lines2).Any(), "双相机共用短尾精灵");
        Require(lines2.All(line => ReferenceEquals(line.container, container2)), "第二相机短尾挂在第一相机容器");
        f.Decor.RemoveSprites(f.Leaser);
        Detached(f);
        Require(lines2.All(line => line.isVisible && ReferenceEquals(line.container, container2)), "清理一台相机误清理另一台");
    }

    private static void CameraRebind()
    {
        var f = new Fixture();
        f.Draw();
        var next = new RoomCamera { room = f.Room };
        var container = new FContainer();
        container.AddChild(f.Shaft);
        f.Decor.Draw(f.Spear, f.Leaser, next, 1f, new Vector2(10, 20), Vector2.up, false, false, false, f.Style);
        Visible(f);
        Point(Start(f.Lines[0]), new Vector2(90, 154));
        Require(f.Lines.All(line => ReferenceEquals(line.container, container)), "相机身份变化后未恢复");
        OneEach(f);
    }

    private static void BaseCleanup()
    {
        var f = new Fixture();
        f.Draw();
        f.Leaser.CleanSpritesAndRemove();
        var originalArray = f.Leaser.sprites;
        for (int i = 0; i < 5; i++)
        {
            f.Draw();
            f.Decor.AfterAddToContainer(f.Leaser, f.Camera);
            f.Decor.AppendSprites(f.Leaser, f.Camera, 0);
        }
        Detached(f);
        Require(ReferenceEquals(originalArray, f.Leaser.sprites) && f.Container.testChildren.Count == 0, "基类清理后被恢复数组/重新挂回");
    }

    private static void InvalidLifecycle()
    {
        foreach (int invalid in Enumerable.Range(0, 5))
        {
            var f = new Fixture();
            f.Draw();
            if (invalid == 0) f.Spear.slatedForDeletetion = true;
            if (invalid == 1) f.Spear.room = null;
            if (invalid == 2) f.Spear.room = new Room(10, 10);
            if (invalid == 3) f.Spear.abstractPhysicalObject.realizedObject = null;
            if (invalid == 4) f.Spear.abstractPhysicalObject.realizedObject = new PhysicalObject();
            var mod = new FSprite("失效后数组中的其他模组");
            f.Container.AddChild(mod);
            var replacement = new[] { f.Shaft, mod };
            f.Leaser.sprites = replacement;
            f.Draw();
            f.Decor.AfterAddToContainer(f.Leaser, f.Camera);
            Detached(f);
            Require(ReferenceEquals(replacement, f.Leaser.sprites), "宿主身份失效时先追加再清理");
            f.Spear.slatedForDeletetion = false;
            f.Spear.room = f.Room;
            f.Spear.abstractPhysicalObject.realizedObject = f.Spear;
            f.Draw();
            Detached(f);
            Require(ReferenceEquals(replacement, f.Leaser.sprites), "未重新初始化就复活退休 leaser");
            Require(ReferenceEquals(f.Shaft.container, f.Container) && ReferenceEquals(mod.container, f.Container), "失效清理移除了其他精灵");
        }
    }

    private static void ManualRemoval()
    {
        var f = new Fixture(baseCount: 3);
        f.Draw();
        f.Decor.RemoveSprites(f.Leaser);
        f.Decor.RemoveSprites(f.Leaser);
        Detached(f);
        Require(f.BaseSprites.All(s => ReferenceEquals(s.container, f.Container)), "清理短尾移除了本体或其他模组");
        f.Draw();
        Detached(f);
        var array = f.Leaser.sprites;
        f.Decor.AppendSprites(f.Leaser, f.Camera, 0);
        f.Draw();
        Visible(f);
        Require(ReferenceEquals(array, f.Leaser.sprites), "明确重初始化重复追加旧资源");
        OneEach(f);
    }

    private static void PoisonReinitialization()
    {
        // 对应真实源码的“poison 清零后下一帧才重初始化”分支；只记录调用，不模拟本体毒尖逻辑。
        var f = new Fixture(shaftIndex: 1, baseCount: 2);
        f.Draw(active: true);
        f.Shaft.x = 125f;
        f.Shaft.y = 225f;
        f.Draw(vibrating: true);
        Point(Start(f.Lines[0]), new Vector2(125, 199));
        f.Leaser.RemoveAllSpritesFromContainer();
        var newShaft = new FSprite("毒耗尽后的普通杆") { x = 100, y = 200 };
        f.Container.AddChild(newShaft);
        f.Leaser.sprites = new[] { newShaft };
        f.Decor.AfterAddToContainer(f.Leaser, f.Camera);
        Detached(f);
        f.Decor.AppendSprites(f.Leaser, f.Camera, 0);
        f.Draw();
        Visible(f);
        OneEach(f);
        Point(Start(f.Lines[0]), new Vector2(100, 174));
        Require(f.Leaser.sprites!.Length == 4, "毒耗尽重初始化残留重复尾段");
    }

    private static void HiddenAndInvalidDraw()
    {
        var f = new Fixture();
        f.Draw();
        f.Style.Enabled = false;
        f.Draw();
        Hidden(f);
        f.Style.Enabled = true;
        f.Shaft.isVisible = false;
        f.Draw();
        Hidden(f);
        f.Shaft.isVisible = true;
        foreach (float invalid in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
        {
            f.Draw();
            f.Draw(stack: invalid);
            Hidden(f);
            f.Draw();
            f.Draw(camPos: new Vector2(invalid, 0));
            Hidden(f);
            f.Style.TailLength = invalid;
            f.Draw();
            Hidden(f);
            f.Style.TailLength = 14f;
            f.Style.HalfWidth = invalid;
            f.Draw();
            Hidden(f);
            f.Style.HalfWidth = 0.7f;
            f.Style.Color = new Color(1, invalid, 0);
            f.Draw();
            Hidden(f);
            f.Style.Color = new Color(1, 0.84f, 0);
        }
        f.Spear.firstChunk.pos = new Vector2(float.NaN, 200);
        f.Draw();
        Hidden(f);
        foreach (var line in f.Lines)
            Require(RopeDecorationGeometry.Finite(line.x) && RopeDecorationGeometry.Finite(line.y)
                && RopeDecorationGeometry.Finite(line.rotation) && RopeDecorationGeometry.Finite(line.scaleY), "非法绘制向精灵写入非有限变换");
    }

    private static void InvalidIndex()
    {
        var f = new Fixture(append: false);
        var originalArray = f.Leaser.sprites;
        f.Decor.AppendSprites(f.Leaser, f.Camera, 99);
        Require(ReferenceEquals(originalArray, f.Leaser.sprites), "非法显式索引被猜成普通杆");
        f.Append();
        f.Draw(index: 99);
        Detached(f);
        f.Draw(index: 1);
        Detached(f);
        Require(f.Leaser.sprites!.Length == 4, "错误地把自己的尾段当杆后追加资源");
        f.Draw(index: 0);
        Visible(f);
        OneEach(f);
    }

    private static void CameraOverflow()
    {
        var f = new Fixture();
        f.Draw();
        var prior = f.Lines.Select(s => (s.x, s.y, s.rotation, s.scaleY)).ToArray();
        f.Spear.firstChunk.lastPos = f.Spear.firstChunk.pos = new Vector2(1e38f, 200);
        f.Draw(camPos: new Vector2(-3e38f, 0));
        Hidden(f);
        for (int i = 0; i < f.Lines.Length; i++)
            Require(prior[i].Equals((f.Lines[i].x, f.Lines[i].y, f.Lines[i].rotation, f.Lines[i].scaleY)),
                "有限输入相减溢出向精灵写入了无穷变换");
    }

    private sealed class Fixture
    {
        internal readonly Room Room = new(20, 20);
        internal readonly RoomCamera Camera;
        internal readonly RoomCamera.SpriteLeaser Leaser;
        internal readonly FContainer Container = new();
        internal readonly RopeSpearDecoration Decor = new();
        internal readonly RopeSpearDecorationStyle Style = new();
        internal readonly Spear Spear;
        internal readonly FSprite[] BaseSprites;
        internal readonly FSprite Shaft;
        internal FSprite[] Lines = Array.Empty<FSprite>();
        private readonly int _shaftIndex;

        internal Fixture(int shaftIndex = 0, int baseCount = 1, bool append = true)
        {
            _shaftIndex = shaftIndex;
            Camera = new RoomCamera { room = Room };
            Spear = new Spear(new BodyChunk(new Vector2(100, 200), 5f)) { room = Room };
            BaseSprites = Enumerable.Range(0, baseCount).Select(i => new FSprite("本体/模组精灵" + i)
                { x = 700 + i, y = 800 + i, rotation = 27, anchorY = 0.25f }).ToArray();
            Shaft = BaseSprites[shaftIndex];
            Shaft.x = 100;
            Shaft.y = 200;
            Shaft.rotation = 0;
            Shaft.anchorY = 0.5f;
            foreach (var sprite in BaseSprites) Container.AddChild(sprite);
            Leaser = new RoomCamera.SpriteLeaser { sprites = BaseSprites };
            if (append) Append();
        }

        internal Player Hold(int heldIndex)
        {
            var player = new Player(new BodyChunk(new Vector2(95, 195), 5f)) { room = Room };
            var graphics = new PlayerGraphics(player);
            graphics.hands![0]!.lastPos = graphics.hands[0]!.pos = new Vector2(130, 174);
            graphics.hands[1]!.lastPos = graphics.hands[1]!.pos = new Vector2(60, 174);
            player.graphicsModule = graphics;
            var grasp = new Creature.Grasp(player, Spear, heldIndex);
            player.grasps![heldIndex] = grasp;
            Spear.grabbedBy.Clear();
            Spear.grabbedBy.Add(grasp);
            Spear.mode = Weapon.Mode.Carried;
            return player;
        }

        internal void Append(int? index = null)
        {
            Decor.AppendSprites(Leaser, Camera, index ?? _shaftIndex);
            Lines = Leaser.sprites!.Skip(BaseSprites.Length).ToArray();
        }

        internal void Draw(float stack = 1f, Vector2? camPos = null, bool lastPivot = false,
            bool pivot = false, bool active = false, bool vibrating = false, float length = 52f, int? index = null)
        {
            if (index.HasValue)
                Decor.Draw(Spear, Leaser, Camera, stack, camPos ?? Vector2.zero, Vector2.up,
                    lastPivot, pivot, active, Style, length, vibrating, index.Value);
            else
                Decor.Draw(Spear, Leaser, Camera, stack, camPos ?? Vector2.zero, Vector2.up,
                    lastPivot, pivot, active, Style, length, vibrating);
        }
    }

    private static void RecordedDefaultTail(Fixture f)
    {
        RecordedTail(f, Frame(new Vector2(100, 200), Vector2.up, 0.5f, 52f), Vector2.zero);
        Near(f.Lines.Sum(line => line.scaleY), 14f);
    }

    private static void RecordedHand(Fixture f, Vector2 tail, Vector2 hand, Vector2 camPos)
    {
        Visible(f);
        RecordedHandLines(f.Lines, tail, hand, camPos);
    }

    private static void RecordedHandLines(FSprite[] lines, Vector2 tail, Vector2 hand, Vector2 camPos)
    {
        Require(lines.Length == 3 && lines.All(s => s.isVisible), "手绳只显示了部分段");
        Point(Start(lines[0]) + camPos, tail);
        Point(End(lines[^1]) + camPos, hand);
        for (int i = 0; i < lines.Length; i++)
        {
            Require(RopeDecorationGeometry.TryHandSegment(tail, hand, i, 0.7f, out var segment), "预期手绳段失败");
            Point(Start(lines[i]) + camPos, segment.Start);
            Point(End(lines[i]) + camPos, segment.End);
            if (i > 0) Point(Start(lines[i]), End(lines[i - 1]));
            Near(lines[i].scaleX, 1.4f);
            Near(lines[i].anchorX, 0.5f);
            Near(lines[i].anchorY, 0f);
        }
    }

    private static void RecordedTail(Fixture f, RopeDecorationGeometry.SpearFrame frame, Vector2 camPos)
    {
        Visible(f);
        for (int i = 0; i < f.Lines.Length; i++)
        {
            Require(RopeDecorationGeometry.TryTailSegment(frame, i, f.Style.TailLength, f.Style.HalfWidth, out var segment), "预期尾段失败");
            Point(Start(f.Lines[i]) + camPos, segment.Start);
            Point(End(f.Lines[i]) + camPos, segment.End);
            Near(f.Lines[i].scaleX, 1.4f);
            Near(f.Lines[i].color.g, 0.84f);
            Near(f.Lines[i].anchorX, 0.5f);
            Near(f.Lines[i].anchorY, 0f);
        }
    }

    private static Vector2 Start(FSprite sprite) => new(sprite.x, sprite.y);
    private static Vector2 End(FSprite sprite)
    {
        double radians = sprite.rotation * Math.PI / 180d;
        return Start(sprite) + new Vector2((float)Math.Sin(radians), (float)Math.Cos(radians)) * sprite.scaleY;
    }

    private static object Snapshot(FSprite s) =>
        (s.x, s.y, s.rotation, s.anchorX, s.anchorY, s.scaleX, s.scaleY, s.color, s.isVisible, s.container);

    private static void OneEach(Fixture f)
    {
        foreach (var line in f.Lines)
            Require(f.Leaser.sprites!.Count(s => ReferenceEquals(s, line)) == 1, "同 leaser 数组中重复或缺少尾段");
        Require(f.Lines.Select(s => s.container).Where(c => c is not null)
            .All(c => f.Lines.All(line => c!.testChildren.Count(n => ReferenceEquals(n, line)) == 1)), "容器中尾段重复或缺失");
    }

    private static void Visible(Fixture f) => Require(f.Lines.Length == 3 && f.Lines.All(s => s.isVisible), "生产 Draw 未显示完整一缕短尾");
    private static void Hidden(Fixture f) => Require(f.Lines.All(s => !s.isVisible), "应隐藏时仍显示短尾");
    private static void Detached(Fixture f)
    {
        Hidden(f);
        Require(f.Lines.All(s => s.container is null), "清理后短尾仍挂容器");
    }

    private static RopeDecorationGeometry.SpearFrame Frame(Vector2 position, Vector2 rotation, float anchor, float length)
    {
        Require(RopeDecorationGeometry.TryFrame(position, rotation, anchor, length, out var frame), "矛姿态构建失败");
        return frame;
    }

    private static void Point(Vector2 actual, Vector2 expected, float tolerance = 0.0001f)
    {
        Near(actual.x, expected.x, tolerance);
        Near(actual.y, expected.y, tolerance);
    }

    private static void Near(float actual, float expected, float tolerance = 0.0001f) =>
        Require(RopeDecorationGeometry.Finite(actual) && Math.Abs(actual - expected) <= tolerance,
            "数值不符：实际=" + actual + " 预期=" + expected);

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
