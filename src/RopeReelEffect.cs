using System;
using System.Collections.Generic;
using UnityEngine;

namespace Tuanzi.RopeSpear;

/// <summary>旧房间内独立短命的收尾折线。仅显示已捕获形状，不施力、不抓握、不搬运 abstract。</summary>
internal sealed class RopeReelEffect : CosmeticSprite
{
    private readonly Room _originalRoom;
    private readonly AbstractRoom _originalAbstractRoom;
    private readonly int _originalRoomIndex;
    private readonly RainWorldGame? _originalGame;
    private readonly int _createdClock;
    private readonly RopeTetherConfig _cfg;
    private readonly float _halfWidth;
    private readonly RopeReelVisualPath _path = new();
    private readonly RoomRopeCollisionWorld _world;
    private readonly List<RopeCollider> _colliders = new();
    private readonly Vector2[] _candidatePath = new Vector2[RopeReelVisualPath.MaxPoints];
    private readonly Vector2[] _renderPath = new Vector2[RopeReelVisualPath.MaxPoints];
    private int _renderCount;
    private long _geometryVersion;
    private bool _accepted;
    private Color _color;

    private RopeReelEffect(Room originalRoom, RopeTetherConfig config, float halfWidth)
    {
        room = _originalRoom = originalRoom;
        _originalAbstractRoom = originalRoom.abstractRoom;
        _originalRoomIndex = originalRoom.abstractRoom.index;
        _originalGame = originalRoom.game;
        _createdClock = _originalGame?.clock ?? 0;
        _cfg = config.Clone();
        // 独立效果不调用旧实体的配置刷新委托，颜色、速度与碰撞选项全部冻结。
        _cfg.RefreshFromOptions = null;
        _halfWidth = halfWidth;
        _color = _cfg.RopeColor;
        _world = new RoomRopeCollisionWorld(originalRoom);
    }

    internal static bool TryCreate(Room originalRoom, Vector2[] source, int count,
        RopeTetherConfig config, float halfWidth, out RopeReelEffect? effect)
    {
        effect = null;
        if (float.IsNaN(halfWidth) || float.IsInfinity(halfWidth) || halfWidth <= 0f || halfWidth > 100f)
            return false;
        var candidate = new RopeReelEffect(originalRoom, config, halfWidth);
        if (!candidate._path.TryCapture(source, count, candidate._cfg.PipeReelVisualSpeed)
            || !candidate.PrepareRenderPath())
        {
            candidate.Destroy();
            return false;
        }
        effect = candidate;
        return true;
    }

    public override void Update(bool eu)
    {
        base.Update(eu);
        if (slatedForDeletetion) return;
        try
        {
            if (!InOriginalRoom() || LifetimeExpired) { Destroy(); return; }
            _path.AdvanceTick();
            if (!PrepareRenderPath()) Destroy();
        }
        catch (Exception)
        {
            // 只兜底 cosmetic 工作；不能把地形适配异常传播给真实运输和抓握流程。
            Destroy();
        }
    }

    private bool InOriginalRoom() => ReferenceEquals(room, _originalRoom)
        && ReferenceEquals(room.abstractRoom, _originalAbstractRoom)
        && ReferenceEquals(room.game, _originalGame)
        && room.abstractRoom.index == _originalRoomIndex;

    // 旧房间暂停更新也不能在返回后重放过期效果；同时保留模型自身的80次更新上限。
    private bool LifetimeExpired => _originalGame is not null
        && unchecked((uint)(_originalGame.clock - _createdClock)) >= RopeReelVisualPath.MaxLifetimeTicks;

    private bool PrepareRenderPath()
    {
        _renderCount = 0;
        int count = _path.CopyCurrentPath(_candidatePath);
        if (count < 2 || !InOriginalRoom()) return false;
        _world.BeginRouteFrame(_cfg);
        long version = _world.GeometryVersion;
        // 地形身份变了就保守结束；不重路由、不迁移、不用旧证书继续显示。
        if (_accepted && version != _geometryVersion) return false;

        int testsLeft = Math.Min(8192, _cfg.RouteMaxColliderTests);
        int queriesLeft = Math.Min(RopeReelVisualPath.MaxPoints - 1, _cfg.RouteMaxOperations);
        if (testsLeft < 1 || queriesLeft < 1) return false;
        // 与二级外观使用同一保守净空，不额外抬高阈值导致合法停靠链在接管瞬间消失。
        float radius = _halfWidth + 0.01f;
        var shell = new Vector2(radius, radius);
        var min = _candidatePath[0]; var max = min;
        for (int i = 1; i < count; i++)
        { min = Vector2.Min(min, _candidatePath[i]); max = Vector2.Max(max, _candidatePath[i]); }
        int roomCellsLeft = RopeSecondaryVisual.RoomQueryCellBudget;
        // 整个冻结前缀共用一次宽相，避免把同一缓存行按255条细分段重复计费。
        // Query之前限制新增整行读取，零碰撞体不等于零查询成本。
        if (!RopeSecondaryVisual.ReserveRoomQuery(_world, min - shell, max + shell, _cfg.TerrainCollision, ref roomCellsLeft)) return false;
        _colliders.Clear();
        _world.Query(min - shell, max + shell, _colliders);
        for (int i = 1; i < count; i++)
        {
            if (queriesLeft-- <= 0) return false;
            var a = _candidatePath[i - 1];
            var b = _candidatePath[i];
            // 一次有界宽相、最多255段/8192次碰撞体测试；逐完整段验收，不做稀疏采样。
            foreach (var collider in _colliders)
            {
                if (testsLeft-- <= 0 || collider.OneWay || collider.CircleRadius > 0f) return false;
                float distance = RopeCollisionGeometry.HullDistance(a, b, a, b, collider);
                if (float.IsNaN(distance) || float.IsInfinity(distance) || distance < radius) return false;
            }
        }
        if (_world.GeometryVersion != version) return false;
        Array.Copy(_candidatePath, _renderPath, count);
        _renderCount = count;
        _geometryVersion = version;
        _accepted = true;
        return true;
    }

    public override void Destroy()
    {
        _renderCount = 0;
        base.Destroy();
    }

    public override void InitiateSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam)
    {
        sLeaser.sprites = new FSprite[1];
        var mesh = TriangleMesh.MakeLongMesh(RopeReelVisualPath.MaxPoints - 1, false, true);
        for (int i = 0; i < mesh.verticeColors.Length; i++) mesh.verticeColors[i] = _color;
        mesh.isVisible = false;
        sLeaser.sprites[0] = mesh;
        AddToContainer(sLeaser, rCam, null);
    }

    public override void ApplyPalette(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, RoomPalette palette)
    {
        if (sLeaser.sprites is null || sLeaser.sprites.Length == 0
            || sLeaser.sprites[0] is not TriangleMesh mesh) return;
        _color = Color.Lerp(_cfg.RopeColor, palette.fogColor, 0.18f);
        for (int i = 0; i < mesh.verticeColors.Length; i++) mesh.verticeColors[i] = _color;
    }

    public override void DrawSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, float timeStacker, Vector2 camPos)
    {
        base.DrawSprites(sLeaser, rCam, timeStacker, camPos);
        if (sLeaser.deleteMeNextFrame || sLeaser.sprites is null || sLeaser.sprites.Length == 0) return;
        if (sLeaser.sprites[0] is not TriangleMesh mesh) return;
        if (slatedForDeletetion || !InOriginalRoom() || LifetimeExpired || room != rCam.room || _renderCount < 2)
        {
            mesh.isVisible = false;
            return;
        }
        // Draw只消费Update已生成并验收的完整前缀；画法与原Renderer相同，无插值/样条/碰撞查询。
        mesh.isVisible = true;
        int segments = _renderCount - 1;
        var previous = _renderPath[0] - camPos;
        for (int i = 0; i < segments; i++)
        {
            var current = _renderPath[i + 1] - camPos;
            var delta = current - previous;
            var dir = delta.sqrMagnitude > 0.000001f ? delta.normalized : Vector2.right;
            var offset = new Vector2(-dir.y, dir.x) * _halfWidth;
            int v = i * 4;
            mesh.MoveVertice(v, previous - offset);
            mesh.MoveVertice(v + 1, previous + offset);
            mesh.MoveVertice(v + 2, current - offset);
            mesh.MoveVertice(v + 3, current + offset);
            previous = current;
        }
        var tail = _renderPath[segments] - camPos;
        for (int v = segments * 4; v < mesh.vertices.Length; v++) mesh.MoveVertice(v, tail);
    }
}
