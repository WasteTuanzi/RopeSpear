using RWCustom;
using UnityEngine;

namespace Tuanzi.RopeSpear;

/// <summary>
/// 绳索调试可视化，独立绘制在 HUD 层。
/// 绿色为完整实际路线；红色只标本地认证拐点对应的原始墙顶点。
/// 蓝色为端点，青色为冻结或回放的普通内部点；不按角度推断墙角，不做时间插值。
/// </summary>
public sealed class RopeDebugOverlay : CosmeticSprite
{
    private const int MinimumCapacity = 8;
    private readonly RopeTether _tether;
    private Vector2[] _points = new Vector2[MinimumCapacity];

    public RopeDebugOverlay(Room room, RopeTether tether)
    {
        this.room = room;
        _tether = tether;
    }

    public override void Update(bool eu)
    {
        base.Update(eu);
        if (!_tether.IsActive || room != _tether.Room) Destroy();
    }

    public override void InitiateSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam)
    {
        int capacity = Mathf.Max(MinimumCapacity, _tether.Visual?.Count ?? 0);
        // 每个路线点复用一个标记，完整路线需要 capacity - 1 条线。
        sLeaser.sprites = new FSprite[capacity * 2 - 1];
        var hud = rCam.ReturnFContainer("HUD");
        for (var i = 0; i < sLeaser.sprites.Length; i++)
        {
            var sprite = new FSprite("pixel", true) { isVisible = false };
            sLeaser.sprites[i] = sprite;
            hud.AddChild(sprite);
        }
    }

    public override void DrawSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, float timeStacker, Vector2 camPos)
    {
        base.DrawSprites(sLeaser, rCam, timeStacker, camPos);
        if (sLeaser.deleteMeNextFrame || sLeaser.sprites == null) return;
        if (slatedForDeletetion || !_tether.IsActive || room != rCam.room || room != _tether.Room)
        {
            sLeaser.CleanSpritesAndRemove();
            return;
        }
        for (var i = 0; i < sLeaser.sprites.Length; i++) sLeaser.sprites[i].isVisible = false;

        var visual = _tether.Visual;
        if (visual is null || !visual.CanDraw || visual.Count < 2) return;
        int count = visual.Count;
        int capacity = (sLeaser.sprites.Length + 1) / 2;
        if (count > capacity)
        {
            for (var i = 0; i < sLeaser.sprites.Length; i++) sLeaser.sprites[i].RemoveFromContainer();
            InitiateSprites(sLeaser, rCam);
            capacity = (sLeaser.sprites.Length + 1) / 2;
        }
        if (_points.Length < count) _points = new Vector2[count];
        for (var i = 0; i < count; i++) _points[i] = visual.Point(i);

        int lineBase = capacity;
        var blue = new Color(0.25f, 0.6f, 1f);
        var cyan = new Color(0.4f, 1f, 1f);
        for (var i = 0; i < count; i++)
        {
            bool corner = visual.TryGetWallVertex(i, out var vertex);
            bool internalPoint = i > 0 && i < count - 1;
            // 红点证明墙角来源；绿色折线仍画在线宽外侧的固定路线坐标。
            Dot(sLeaser.sprites[i], corner ? vertex : _points[i], camPos,
                corner ? Color.red : internalPoint ? cyan : blue, corner ? 7f : 5f, corner ? 1f : 0.9f);
        }

        // 逐段绘制完整路线，不简化节点、不设固定条数截断。
        for (var i = 0; i < count - 1; i++)
        {
            var a = _points[i];
            var b = _points[i + 1];
            var sprite = sLeaser.sprites[lineBase + i];
            sprite.isVisible = true;
            sprite.color = new Color(0.2f, 1f, 0.35f);
            // 绿线比绳子细且半透明，否则会把 2px 宽的橙绳整个盖住。
            sprite.alpha = 0.5f;
            sprite.anchorX = 0.5f;
            sprite.anchorY = 0f;
            sprite.rotation = Custom.AimFromOneVectorToAnother(a, b);
            sprite.scaleX = 1f;
            sprite.scaleY = Vector2.Distance(a, b);
            sprite.x = a.x - camPos.x;
            sprite.y = a.y - camPos.y;
        }
    }

    private static void Dot(FSprite sprite, Vector2 world, Vector2 camPos, Color color, float size, float alpha)
    {
        sprite.isVisible = true;
        sprite.color = color;
        sprite.alpha = alpha;
        sprite.anchorX = 0.5f;
        sprite.anchorY = 0.5f;
        sprite.rotation = 0f;
        sprite.scaleX = size;
        sprite.scaleY = size;
        sprite.x = world.x - camPos.x;
        sprite.y = world.y - camPos.y;
    }
}
