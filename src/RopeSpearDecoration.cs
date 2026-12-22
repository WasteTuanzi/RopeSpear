using System;
using System.Runtime.CompilerServices;
using System.Collections.Generic;
using RWCustom;
using UnityEngine;

namespace Tuanzi.RopeSpear;

/// <summary>独立于受力绳配置的纯视觉连手绳及短尾参数。</summary>
public sealed class RopeSpearDecorationStyle
{
    /// <summary>是否显示未投掷时的连手绳和落地短尾。</summary>
    public bool Enabled { get; set; } = true;
    /// <summary>落地短尾的长度，单位像素。</summary>
    public float TailLength { get; set; } = 14f;
    /// <summary>空闲矛的尾绳是否随重力垂向地面并沿地形裁切。默认 false 保留旧短尾外观。</summary>
    public bool DrapeTail { get; set; }
    /// <summary>装饰绳半宽，单位像素。</summary>
    public float HalfWidth { get; set; } = 0.7f;
    /// <summary>矛尾与另一只手的最大连接距离；非有限或非正值回退短尾。</summary>
    public float MaxHandDistance { get; set; } = 70f;
    /// <summary>保留公开 API 兼容，但不再创建缠绕精灵，此参数被忽略。</summary>
    public int WrapTurns { get; set; } = 3;
    /// <summary>可选 Futile 图集元素名。每个装饰绳段沿纵向使用完整贴图；null 使用纯色。</summary>
    public string? TextureElement { get; set; }
    /// <summary>可选 Futile shader。创建装饰后设置亦可；null 使用默认 shader。</summary>
    public FShader? Shader { get; set; }
    /// <summary>装饰绳颜色，贴图模式下作为乘色。</summary>
    public Color Color { get; set; } = new Color(1f, 0.84f, 0f);
}

/// <summary>
/// 在本体 InitiateSprites 之后追加、在本体 DrawSprites 之后绘制。
/// 不创建 tether，只读当前持有者的真实另一只手；不改抓握或物理，不提供地形不穿透认证。
/// </summary>
public sealed class RopeSpearDecoration
{
    private static readonly RopeTetherConfig DrapeCollisionConfig = new() { CreatureCollision = false };
    private readonly ConditionalWeakTable<RoomCamera.SpriteLeaser, LeaserResources> _resources = new();

    private sealed class LeaserResources
    {
        internal readonly FSprite[] Lines = new FSprite[RopeDecorationGeometry.TailSegments];
        internal RoomCamera Camera;
        internal FSprite Shaft = null!;
        internal int ShaftIndex;
        internal bool Retired;
        internal readonly FShader? DefaultShader;
        internal readonly FAtlasElement DefaultElement;
        internal RoomRopeCollisionWorld? TailWorld;
        internal readonly List<RopeCollider> TailColliders = new();

        internal LeaserResources(RoomCamera camera, int shaftIndex)
        {
            Camera = camera;
            ShaftIndex = shaftIndex;
            for (int i = 0; i < Lines.Length; i++)
                Lines[i] = new FSprite("pixel", true) { anchorX = 0.5f, anchorY = 0f, isVisible = false };
            DefaultShader = Lines[0].shader;
            DefaultElement = Lines[0].element;
        }

        internal void Hide()
        {
            foreach (var line in Lines) line.isVisible = false;
        }

        internal void Detach()
        {
            Hide();
            foreach (var line in Lines) line.RemoveFromContainer();
        }
    }

    /// <summary>
    /// 保留全部本体及其他模组 sprites。第一方应按真实 Spear 初始化分支显式传杆索引。
    /// 默认值仅在首次初始化兼容旧 API：单精灵取 0、多精灵取 1；恢复时沿用已确定索引，
    /// 绝不再根据变化后的数组长度猜杆。重复初始化复用本 leaser 的三段短尾。
    /// </summary>
    public void AppendSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, int shaftSpriteIndex = -1)
    {
        if (sLeaser.deleteMeNextFrame) { RemoveSprites(sLeaser); return; }
        if (!_resources.TryGetValue(sLeaser, out var resources))
        {
            var sprites = sLeaser.sprites;
            if (sprites is null || sprites.Length == 0) return;
            int index = shaftSpriteIndex < 0 ? (sprites.Length > 1 ? 1 : 0) : shaftSpriteIndex;
            if (index >= sprites.Length || sprites[index] is null) return;
            resources = new LeaserResources(rCam, index);
            _resources.Add(sLeaser, resources);
        }
        else if (shaftSpriteIndex >= 0) resources.ShaftIndex = shaftSpriteIndex;
        resources.Retired = false;
        resources.Hide();
        if (TryResources(sLeaser, rCam, out resources)) FollowWeaponContainer(resources);
    }

    /// <summary>
    /// 在本体 AddToContainer 之后调用。可能早于 AppendSprites，此时不创建资源。
    /// 装饰跟随杆当前 container，仅紧邻杆前方，不跳到全局前景或 HUD。
    /// </summary>
    public void AfterAddToContainer(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam)
    {
        if (sLeaser.deleteMeNextFrame) { RemoveSprites(sLeaser); return; }
        if (TryResources(sLeaser, rCam, out var resources)) FollowWeaponContainer(resources);
    }

    /// <summary>
    /// 必须在 base.DrawSprites 返回后调用。长绳活动时隐藏所有短绳；
    /// 可选杆索引用于自定义武器显式恢复，未传时沿用 AppendSprites 确定的索引。
    /// </summary>
    public void Draw(Spear spear, RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, float timeStacker,
        Vector2 camPos, Vector2 lastRotation, bool lastPivotAtTip, bool pivotAtTip, bool activeLongRope,
        RopeSpearDecorationStyle style, float spearLength = 52f, bool vibrating = false) =>
        Draw(spear, sLeaser, rCam, timeStacker, camPos, lastRotation, lastPivotAtTip, pivotAtTip,
            activeLongRope, style, spearLength, vibrating, -1);

    public void Draw(Spear spear, RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, float timeStacker,
        Vector2 camPos, Vector2 lastRotation, bool lastPivotAtTip, bool pivotAtTip, bool activeLongRope,
        RopeSpearDecorationStyle style, float spearLength, bool vibrating, int shaftSpriteIndex)
    {
        // 基类可能刚执行清理；必须先检查宿主身份，禁止随后恢复数组或重新挂回短尾。
        if (sLeaser.deleteMeNextFrame || spear.slatedForDeletetion || spear.room is null
            || spear.room != rCam.room || !ReferenceEquals(spear.abstractPhysicalObject.realizedObject, spear))
        {
            RemoveSprites(sLeaser);
            return;
        }
        if (shaftSpriteIndex >= 0 && _resources.TryGetValue(sLeaser, out var current))
            current.ShaftIndex = shaftSpriteIndex;
        if (!TryResources(sLeaser, rCam, out var resources)) return;
        resources.Hide();
        if (activeLongRope || !style.Enabled || !resources.Shaft.isVisible || !RopeDecorationGeometry.Finite(timeStacker)
            || !RopeDecorationGeometry.Finite(camPos) || !Finite(style.Color)
            || !FollowWeaponContainer(resources)) return;

        float t = Math.Max(0f, Math.Min(1f, timeStacker));
        var position = spear.firstChunk.lastPos + (spear.firstChunk.pos - spear.firstChunk.lastPos) * t;
        Vector2 direction = Vector3.Slerp(lastRotation, spear.rotation, timeStacker);
        float anchorY = RopeDecorationGeometry.InterpolatedAnchorY(lastPivotAtTip, pivotAtTip, timeStacker);
        // 复用本体这一帧的随机振动位移，避免另抽随机数导致短尾与矛杆分离。
        if (vibrating) position = new Vector2(resources.Shaft.x, resources.Shaft.y) + camPos;
        if (!RopeDecorationGeometry.TryFrame(position, direction, anchorY, spearLength, out var frame)) return;
        RopeDecorationGeometry.Line first = default, second = default, third = default;
        bool connected = TryOtherHand(spear, t, frame.Tail, style.MaxHandDistance, out var hand)
            && RopeDecorationGeometry.TryHandSegment(frame.Tail, hand, 0, style.HalfWidth, out first)
            && RopeDecorationGeometry.TryHandSegment(frame.Tail, hand, 1, style.HalfWidth, out second)
            && RopeDecorationGeometry.TryHandSegment(frame.Tail, hand, 2, style.HalfWidth, out third);
        // 全部几何先生成，失败时整条回退短尾，不让已绘制的连手段残留。
        if (!connected)
        {
            if (style.DrapeTail && spear.mode != Weapon.Mode.Carried && spear.mode != Weapon.Mode.OnBack)
            {
                if (resources.TailWorld == null || resources.TailWorld.Room != spear.room)
                    resources.TailWorld = new RoomRopeCollisionWorld(spear.room);
                resources.TailWorld.BeginRouteFrame(DrapeCollisionConfig);
                if (!RopeDecorationGeometry.TryDrapedTail(frame, style.TailLength, style.HalfWidth,
                    resources.TailWorld, resources.TailColliders, out first, out second, out third)) return;
            }
            else
            {
                float tailLength = style.DrapeTail ? Math.Min(14f, style.TailLength) : style.TailLength;
                if (!(RopeDecorationGeometry.TryTailSegment(frame, 0, tailLength, style.HalfWidth, out first)
                    && RopeDecorationGeometry.TryTailSegment(frame, 1, tailLength, style.HalfWidth, out second)
                    && RopeDecorationGeometry.TryTailSegment(frame, 2, tailLength, style.HalfWidth, out third))) return;
            }
        }
        var texture = !string.IsNullOrEmpty(style.TextureElement) && Futile.atlasManager.DoesContainElementWithName(style.TextureElement)
            ? Futile.atlasManager.GetElementWithName(style.TextureElement) : resources.DefaultElement;
        foreach (var line in resources.Lines)
        {
            if (line.element != texture) line.element = texture;
            var shader = style.Shader ?? resources.DefaultShader;
            if (line.shader != shader) line.shader = shader;
        }
        if (!DrawLine(resources.Lines[0], first, style.Color, camPos)
            || !DrawLine(resources.Lines[1], second, style.Color, camPos)
            || !DrawLine(resources.Lines[2], third, style.Color, camPos)) resources.Hide();
    }

    internal static Vector2 RestHand(Player player, int index, float t)
    {
        var body = player.firstChunk;
        var center = body.lastPos + (body.pos - body.lastPos) * t;
        var up = Vector2.up;
        if (player.bodyChunks.Length > 1)
        {
            var hips = player.bodyChunks[1];
            var axis = center - (hips.lastPos + (hips.pos - hips.lastPos) * t);
            if (axis.sqrMagnitude > 0.01f) up = axis.normalized;
        }
        return center - up * 6f + new Vector2(up.y,-up.x) * (index == 0 ? -7f : 7f);
    }

    // Keep the hand that already holds the rope. If it takes an item,
    // transfer the rope to the other free hand without changing grasps.
    internal static int SelectRopeHand(Player player, int preferred)
    {
        int hand = preferred == 0 ? 0 : 1;
        if (player.grasps is not { Length: >= 2 }) return hand;
        return player.grasps[hand] != null && player.grasps[1-hand] == null ? 1-hand : hand;
    }

    internal static Vector2 ActiveHandPosition(Player player, int hand)
    {
        if (player.grasps is { Length: >= 2 } && player.grasps[hand] != null
            && player.graphicsModule is PlayerGraphics graphics
            && graphics.hands != null && hand < graphics.hands.Length
            && graphics.hands[hand] is { } occupied
            && RopeDecorationGeometry.Finite(occupied.pos)
            && (occupied.pos-player.firstChunk.pos).sqrMagnitude < 70f*70f)
            return occupied.pos;
        return RestHand(player, hand, 1f);
    }

    private static bool TryOtherHand(Spear spear, float t, Vector2 tail, float maxDistance, out Vector2 position)
    {
        position = default;
        if (spear.mode != Weapon.Mode.Carried || spear.grabbedBy is null
            || !RopeDecorationGeometry.Finite(maxDistance) || maxDistance <= 0f) return false;
        try
        {
            bool found = false;
            for (int i = 0; i < spear.grabbedBy.Count; i++)
            {
                var grasp = spear.grabbedBy[i];
                if (grasp is null || grasp.discontinued || !ReferenceEquals(grasp.grabbed, spear)
                    || grasp.grabber is not Player player || grasp.graspUsed < 0 || grasp.graspUsed > 1
                    || player.grasps is null || player.grasps.Length < 2
                    || !ReferenceEquals(player.grasps[grasp.graspUsed], grasp)) continue;
                // 不能把不同玩家或同矛双手的歧义抓握解释成任意一个旧手端点。
                if (found || ReferenceEquals(player.grasps[1 - grasp.graspUsed]?.grabbed, spear)
                    || player.slatedForDeletetion || player.inShortcut || player.room != spear.room
                    || player.abstractPhysicalObject is null
                    || !ReferenceEquals(player.abstractPhysicalObject.realizedObject, player)
                    || player.graphicsModule is not PlayerGraphics graphics || graphics.dispose
                    || !ReferenceEquals(graphics.owner, player) || graphics.hands is null || graphics.hands.Length < 2)
                    return false;
                var held = graphics.hands[grasp.graspUsed];
                var other = graphics.hands[1 - grasp.graspUsed];
                if (held is null || other is null || ReferenceEquals(held, other)
                    || !RopeDecorationGeometry.Finite(held.lastPos) || !RopeDecorationGeometry.Finite(held.pos)
                    || !RopeDecorationGeometry.Finite(other.lastPos) || !RopeDecorationGeometry.Finite(other.pos)) return false;
                // 与 PlayerGraphics.DrawSprites 的 vector8 同帧采样，不读取玩家精灵屏幕坐标。
                var heldPosition = held.lastPos + (held.pos - held.lastPos) * t;
                position = other.mode == Limb.Mode.Retracted && player.grasps[1-grasp.graspUsed] == null
                    ? RestHand(player,1-grasp.graspUsed,t)
                    : other.lastPos + (other.pos - other.lastPos) * t;
                if (!RopeDecorationGeometry.Finite(heldPosition) || !RopeDecorationGeometry.Finite(position)) return false;
                double dx = (double)position.x - tail.x, dy = (double)position.y - tail.y;
                if (dx * dx + dy * dy > (double)maxDistance * maxDistance) return false;
                found = true;
            }
            return found;
        }
        catch (Exception)
        {
            // 模组替换的玩家姿态异常也仅影响视觉，绝不保留上一次的手位置。
            position = default;
            return false;
        }
    }

    public void RemoveSprites(RoomCamera.SpriteLeaser sLeaser)
    {
        if (!_resources.TryGetValue(sLeaser, out var resources)) return;
        resources.Detach();
        // 保留弱引用表中的退休状态；只有新的显式初始化可恢复，普通 Draw 不会复活已清理 leaser。
        resources.Retired = true;
    }

    private bool TryResources(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, out LeaserResources resources)
    {
        if (!_resources.TryGetValue(sLeaser, out resources!) || resources.Retired) return false;
        var sprites = sLeaser.sprites;
        if (sprites is null || resources.ShaftIndex < 0 || resources.ShaftIndex >= sprites.Length
            || sprites[resources.ShaftIndex] is null || Array.IndexOf(resources.Lines, sprites[resources.ShaftIndex]) >= 0)
        {
            resources.Detach();
            return false;
        }
        var shaft = sprites[resources.ShaftIndex];
        if (!ReferenceEquals(resources.Camera, rCam) || !ReferenceEquals(resources.Shaft, shaft)) resources.Detach();
        resources.Camera = rCam;
        resources.Shaft = shaft;

        int missing = 0;
        foreach (var line in resources.Lines)
            if (Array.IndexOf(sprites, line) < 0) missing++;
        if (missing > 0)
        {
            // 数组换身份、原地替换杆、其他模组追加或丢掉部分短尾均可恢复；不覆盖任何已有槽位。
            var combined = new FSprite[sprites.Length + missing];
            Array.Copy(sprites, combined, sprites.Length);
            int index = sprites.Length;
            foreach (var line in resources.Lines)
                if (Array.IndexOf(sprites, line) < 0) combined[index++] = line;
            sLeaser.sprites = combined;
        }
        return true;
    }

    private static bool FollowWeaponContainer(LeaserResources resources)
    {
        var container = resources.Shaft.container;
        if (container is null) { resources.Detach(); return false; }
        // 本体换遮挡顺序但未换 container 时也重新邻接，仍保留杆前方其他对象的遮挡。
        for (int i = resources.Lines.Length - 1; i >= 0; i--)
        {
            var line = resources.Lines[i];
            if (!ReferenceEquals(line.container, container)) { line.RemoveFromContainer(); container.AddChild(line); }
            line.MoveInFrontOfOtherNode(resources.Shaft);
        }
        return true;
    }

    private static bool DrawLine(FSprite sprite, RopeDecorationGeometry.Line line, Color color, Vector2 camPos)
    {
        if (line.Length <= 0f) { sprite.isVisible = false; return true; }
        var start = line.Start - camPos;
        if (!RopeDecorationGeometry.Finite(start) || !RopeDecorationGeometry.Finite(line.End - camPos)) return false;
        sprite.x = start.x;
        sprite.y = start.y;
        sprite.scaleX = line.HalfWidth * 2f / Math.Max(0.001f, sprite.element.sourceSize.x);
        sprite.scaleY = line.Length / Math.Max(0.001f, sprite.element.sourceSize.y);
        sprite.rotation = Custom.VecToDeg(line.Direction);
        sprite.color = color;
        sprite.isVisible = true;
        return true;
    }

    private static bool Finite(Color color) => RopeDecorationGeometry.Finite(color.r)
        && RopeDecorationGeometry.Finite(color.g) && RopeDecorationGeometry.Finite(color.b)
        && RopeDecorationGeometry.Finite(color.a);
}
