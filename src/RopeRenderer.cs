using UnityEngine;

namespace Tuanzi.RopeSpear;

/// <summary>
/// 绘制更新阶段已验收的二级外观折线；关闭外观或收紧/回放时绘制原固定角路线。
/// 不在绘制中积分、不做未认证时间插值或样条，不查询或推出地形。
/// 保留固定容量网格和显式上色；未使用的段退化到终点，不在绘制时重建网格。
/// </summary>
public sealed class RopeRenderer : CosmeticSprite
{
    private const int MaxSegments = RopeSecondaryVisual.Capacity - 1;
    private readonly RopeTether _tether;
    private readonly RopeTetherConfig _cfg;
    private readonly Vector2[] _renderPath = new Vector2[MaxSegments + 1];
    private Color _color;
    private bool _textured;
    private float _textureRepeatLength;
    private int _lastCount, _lastClock, _lastGeneration;
    private long _lastTerrain;
    private float _lastWidth;
    private SoftRopeVisual? _lastVisual;
    private RainWorldGame? _lastGame;
    private Vector2 _lastBody;

    public double LastDrawMilliseconds { get; private set; }
    public bool IsAlive => !slatedForDeletetion;

    public RopeRenderer(Room room, RopeTether tether)
    {
        this.room = room;
        _tether = tether;
        _cfg = tether.Config;
        _color = _cfg.RopeColor;
    }

    public override void Update(bool eu)
    {
        base.Update(eu);
        if (!_tether.IsActive || room != _tether.Room) Destroy();
    }

    public override void InitiateSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam)
    {
        sLeaser.sprites = new FSprite[1];
        string? texture = _cfg.RopeTextureElement;
        _textured = !string.IsNullOrEmpty(texture) && Futile.atlasManager.DoesContainElementWithName(texture);
        var mesh = _textured
            ? TriangleMesh.MakeLongMesh(MaxSegments, false, true, texture!)
            : TriangleMesh.MakeLongMesh(MaxSegments, false, true);
        var element = mesh.element;
        float repeat = _cfg.RopeTextureRepeatLength;
        // Out-of-range UVs are safe only for a dedicated repeat-enabled texture.
        _textureRepeatLength = _textured && repeat >= 1f && repeat <= 10000f
            && element.uvBottomLeft.x == 0f && element.uvBottomLeft.y == 0f
            && element.uvTopRight.x == 1f && element.uvTopRight.y == 1f
            && element.atlas?.texture?.wrapModeV == TextureWrapMode.Repeat ? repeat : 0f;
        if (_cfg.RopeShader != null) mesh.shader = _cfg.RopeShader;
        for (var i = 0; i < mesh.verticeColors.Length; i++) mesh.verticeColors[i] = _color;
        mesh.isVisible = false;
        sLeaser.sprites[0] = mesh;
        AddToContainer(sLeaser, rCam, null);
    }

    public override void ApplyPalette(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, RoomPalette palette)
    {
        if (sLeaser.sprites is null || sLeaser.sprites.Length == 0
            || sLeaser.sprites[0] is not TriangleMesh mesh) return;
        _color = Color.Lerp(_cfg.RopeColor, palette.fogColor, 0.18f);
        for (var i = 0; i < mesh.verticeColors.Length; i++) mesh.verticeColors[i] = _color;
    }

    public override void DrawSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, float timeStacker, Vector2 camPos)
    {
        bool profiling = _cfg.EnableProfiling;
        long start = profiling ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
        try { DrawRoute(sLeaser, rCam, timeStacker, camPos); }
        finally
        {
            LastDrawMilliseconds = profiling
                ? (System.Diagnostics.Stopwatch.GetTimestamp() - start) * 1000d / System.Diagnostics.Stopwatch.Frequency : 0d;
            var visual = _tether.Visual;
            if (visual != null) visual.LastDrawMilliseconds = LastDrawMilliseconds;
        }
    }

    private void DrawRoute(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, float timeStacker, Vector2 camPos)
    {
        base.DrawSprites(sLeaser, rCam, timeStacker, camPos);
        if (sLeaser.deleteMeNextFrame || sLeaser.sprites is null || sLeaser.sprites.Length == 0) return;
        if (slatedForDeletetion || !_tether.IsActive || room != rCam.room || room != _tether.Room)
        {
            sLeaser.sprites[0].isVisible = false;
            return;
        }
        if (sLeaser.sprites[0] is not TriangleMesh mesh) return;
        var visual = _tether.Visual;
        if (visual is null || visual.SuppressRendering)
        {
            _lastCount = 0;
            mesh.isVisible = false;
            return;
        }
        int pointCount = visual.CanDraw && visual.Count >= 2
            ? visual.CopySecondaryRenderPath(_renderPath, timeStacker) : 0;
        float halfWidth = visual.RenderHalfWidth(_cfg) * (_tether.PhysicalSpear ? 0.70f : 1f);
        if (pointCount >= 2 && _tether.PhysicalSpear)
        {
            _lastCount = pointCount;
            _lastWidth = halfWidth;
            _lastVisual = visual;
            _lastGeneration = _tether.Generation;
            _lastGame = room.game;
            _lastClock = room.game?.clock ?? 0;
            _lastTerrain = visual.CachedTerrainVersion;
            _lastBody = _tether.Tip.firstChunk.pos;
        }
        else if (pointCount < 2)
        {
            // Copy 返回零时不会写入缓冲。只复用一帧世界坐标，不续期、不参与物理或同步。
            if (!_tether.PhysicalSpear || _lastCount < 2 || room.game == null
                || !ReferenceEquals(room.game,_lastGame) || !ReferenceEquals(visual,_lastVisual)
                || _lastGeneration != _tether.Generation || _lastTerrain != visual.CachedTerrainVersion
                || (uint)unchecked(room.game.clock - _lastClock) > 1u
                || _tether.State == RopeTetherState.Reeling || _tether.Tip.room != room
                || _tether.Tip.slatedForDeletetion || (_lastBody-_tether.Tip.firstChunk.pos).sqrMagnitude > 48f*48f
                || (_renderPath[0]-_tether.Origin).sqrMagnitude > 40f*40f)
            {
                _lastCount = 0;
                mesh.isVisible = false;
                return;
            }
            pointCount = _lastCount;
            halfWidth = _lastWidth;
        }
        int segments = pointCount - 1;
        mesh.isVisible = true;
        float totalLength = 0f;
        if (_textured && _textureRepeatLength == 0f)
            for (int i = 1; i < pointCount; i++)
                totalLength += Vector2.Distance(_renderPath[i-1], _renderPath[i]);
        float traveled = 0f;
        var previous = _renderPath[0] - camPos;
        for (var i = 0; i < segments; i++)
        {
            var current = _renderPath[i + 1] - camPos;
            var delta = current - previous;
            var dir = delta.sqrMagnitude > 0.000001f ? delta.normalized : Vector2.right;
            var offset = new Vector2(-dir.y, dir.x) * halfWidth;
            int v = i * 4;
            mesh.MoveVertice(v, previous - offset);
            mesh.MoveVertice(v + 1, previous + offset);
            mesh.MoveVertice(v + 2, current - offset);
            mesh.MoveVertice(v + 3, current + offset);
            if (_textured)
            {
                float divisor = _textureRepeatLength > 0f ? _textureRepeatLength : totalLength;
                float from = divisor > 0f ? traveled / divisor : 0f;
                traveled += delta.magnitude;
                float to = divisor > 0f ? traveled / divisor : 0f;
                var element = mesh.element;
                mesh.UVvertices[v] = element.uvBottomLeft + (element.uvTopLeft - element.uvBottomLeft) * from;
                mesh.UVvertices[v+1] = element.uvBottomRight + (element.uvTopRight - element.uvBottomRight) * from;
                mesh.UVvertices[v+2] = element.uvBottomLeft + (element.uvTopLeft - element.uvBottomLeft) * to;
                mesh.UVvertices[v+3] = element.uvBottomRight + (element.uvTopRight - element.uvBottomRight) * to;
            }
            previous = current;
        }
        var tail = _renderPath[segments] - camPos;
        for (int v = segments * 4; v < mesh.vertices.Length; v++) mesh.MoveVertice(v, tail);
    }
}
