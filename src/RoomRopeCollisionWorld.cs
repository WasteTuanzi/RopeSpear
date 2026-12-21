using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace Tuanzi.RopeSpear;

/// <summary>雨世界地形/生物适配层。梁和杆的标志从不参与查询。</summary>
internal sealed class RoomRopeCollisionWorld : IRopeCollisionWorld, IRopeWorldState
{
    private static readonly ConditionalWeakTable<Room, TerrainCache> TerrainCaches = new();
    private readonly Room _room;
    private readonly TerrainCache _terrainCache;
    private readonly List<MovingCircle> _creatures = new();
    private int _creatureCount;
    private bool _terrain, _platforms, _slopes;
    private long _geometryVersion, _observedTerrainVersion;

    internal long CachedTerrainVersion => _terrainCache.Version;
    internal long TileBuilds => _terrainCache.TileBuilds;
    internal long TileChecks => _terrainCache.TileChecks;
    internal long QueryCalls { get; private set; }

    public bool HasDynamicColliders => _creatureCount != 0;

    // 地形行按游戏tick共享校验；同clock内由其他模组改写已缓存的格子，最迟下一tick发现。
    // 因此本适配层不承诺同tick动态地形的即时认证，Radius变化也不能代替地形版本通知。
    public long GeometryVersion
    {
        get
        {
            if (_terrain) _terrainCache.Validate(_room);
            ObserveTerrainVersion();
            return _geometryVersion;
        }
    }

    private struct TileState
    {
        internal Room.Tile.TerrainType Terrain;
        internal Room.SlopeDirection Slope;
        internal bool FloorExposed;
    }

    private sealed class CachedRow
    {
        internal readonly TileState[] Tiles;
        internal readonly List<RopeCollider>?[] Variants = new List<RopeCollider>?[4];
        internal bool Initialized;
        internal int Clock;

        internal CachedRow(int width) => Tiles = new TileState[width + 2];
    }

    private sealed class TerrainCache
    {
        private readonly Dictionary<int, CachedRow> _rows = new();
        private int _width = -1, _height = -1;
        private RainWorldGame? _game;
        private bool _validated;
        private int _clock;
        internal long Version, TileBuilds, TileChecks;

        internal void Validate(Room room)
        {
            if (_width != room.TileWidth || _height != room.TileHeight || !ReferenceEquals(_game, room.game))
            {
                _width = room.TileWidth;
                _height = room.TileHeight;
                _game = room.game;
                _rows.Clear();
                _validated = false;
                Version++;
            }
            int clock = _game?.clock ?? 0;
            if (_game != null && _validated && _clock == clock) return;
            // 版本读取也验证曾查询过的行，静态绳索睡眠时不依赖再次 Query 才发现改地形。
            foreach (var entry in _rows) ValidateRow(room, entry.Key, entry.Value, clock);
            _clock = clock;
            _validated = true;
        }

        internal CachedRow GetRow(Room room, int y)
        {
            if (!_rows.TryGetValue(y, out var row))
            {
                row = new CachedRow(_width);
                _rows.Add(y, row);
            }
            ValidateRow(room, y, row, _game?.clock ?? 0);
            return row;
        }

        private void ValidateRow(Room room, int y, CachedRow row, int clock)
        {
            if (_game != null && row.Initialized && row.Clock == clock) return;
            bool changed = false;
            for (int i = 0; i < row.Tiles.Length; i++)
            {
                int x = i - 1;
                var terrain = room.GetTile(x, y).Terrain;
                TileChecks++;
                var slope = terrain == Room.Tile.TerrainType.Slope ? room.IdentifySlope(x, y) : Room.SlopeDirection.Broken;
                bool exposed = false;
                if (terrain == Room.Tile.TerrainType.Floor)
                {
                    exposed = room.GetTile(x, y + 1).Terrain != Room.Tile.TerrainType.Solid;
                    TileChecks++;
                }
                var previous = row.Tiles[i];
                if (previous.Terrain != terrain || previous.Slope != slope || previous.FloorExposed != exposed)
                    changed = true;
                row.Tiles[i] = new TileState { Terrain = terrain, Slope = slope, FloorExposed = exposed };
            }
            if (row.Initialized && changed)
            {
                Array.Clear(row.Variants, 0, row.Variants.Length);
                Version++;
            }
            row.Initialized = true;
            row.Clock = clock;
        }

        internal List<RopeCollider> Shapes(CachedRow row, int y, bool platforms, bool slopes)
        {
            int variant = (platforms ? 1 : 0) | (slopes ? 2 : 0);
            var shapes = row.Variants[variant];
            if (shapes != null) return shapes;
            shapes = new List<RopeCollider>();
            row.Variants[variant] = shapes;
            for (int i = 0; i < row.Tiles.Length; i++)
            {
                var tile = row.Tiles[i];
                int x = i - 1;
                if (tile.Terrain == Room.Tile.TerrainType.Solid)
                {
                    int start = x;
                    while (i + 1 < row.Tiles.Length && row.Tiles[i + 1].Terrain == Room.Tile.TerrainType.Solid) i++;
                    // 同一行的完整 Solid 连续区间替代逐格矩形，不引入空洞或最短路径。
                    shapes.Add(Rectangle(start * 20f, y * 20f, i * 20f, (y + 1) * 20f));
                }
                else if (platforms && tile.Terrain == Room.Tile.TerrainType.Floor && tile.FloorExposed)
                {
                    int start = x;
                    while (i + 1 < row.Tiles.Length && row.Tiles[i + 1].Terrain == Room.Tile.TerrainType.Floor
                        && row.Tiles[i + 1].FloorExposed) i++;
                    shapes.Add(new RopeCollider(new[] { new Vector2(start * 20f, (y + 1) * 20f),
                        new Vector2(i * 20f, (y + 1) * 20f) }, oneWay: true));
                }
                else if (slopes && tile.Terrain == Room.Tile.TerrainType.Slope)
                {
                    var collider = Slope(x, y, tile.Slope);
                    if (collider == null) continue;
                    shapes.Add(collider);
                }
                else continue;
                TileBuilds++;
            }
            return shapes;
        }
    }

    private sealed class MovingCircle
    {
        internal Vector2 From, To;
        internal readonly RopeCollider Collider = new(Vector2.zero, Vector2.zero, 0.1f);

        internal void Update(BodyChunk chunk)
        {
            From = chunk.lastPos;
            To = chunk.pos;
            Collider.PreviousCenter = From;
            Collider.Center = To;
            Collider.CircleRadius = Math.Max(0.1f, chunk.rad);
            var radius = new Vector2(Collider.CircleRadius, Collider.CircleRadius);
            // 子步仅更新中心；Query 始终保留整 tick 包络，供核心跨子步复用 pair。
            Collider.Min = Vector2.Min(From, To) - radius;
            Collider.Max = Vector2.Max(From, To) + radius;
        }
    }

    internal RoomRopeCollisionWorld(Room room)
    {
        _room = room;
        _terrainCache = TerrainCaches.GetValue(room, _ => new TerrainCache());
        _observedTerrainVersion = _terrainCache.Version;
    }

    internal Room Room => _room;

    internal void BeginRouteFrame(RopeTetherConfig config)
    {
        bool terrain = config.TerrainCollision, slopes = config.CollisionSlopes;
        if (_terrain != terrain || _platforms || _slopes != slopes) _geometryVersion++;
        _terrain = terrain;
        _platforms = false;
        _slopes = slopes;
        _creatureCount = 0;
    }

    internal void BeginFrame(RopeTetherConfig config, PhysicalObject? tip, PhysicalObject? owner, PhysicalObject? attached)
    {
        bool terrain = config.TerrainCollision, platforms = config.CollisionLevel >= 1f, slopes = config.CollisionSlopes;
        if (_terrain != terrain || _platforms != platforms || _slopes != slopes) _geometryVersion++;
        _terrain = terrain;
        _platforms = platforms;
        _slopes = slopes;
        _creatureCount = 0;
        if (!config.CreatureCollision) return;
        foreach (var layer in _room.physicalObjects)
            foreach (var obj in layer)
            {
                if (obj is not Creature creature || ReferenceEquals(obj, tip) || ReferenceEquals(obj, owner)
                    || ReferenceEquals(obj, attached) || (tip is Spear spear && ReferenceEquals(obj, spear.stuckInObject))
                    || obj.slatedForDeletetion || obj.room != _room) continue;
                foreach (var chunk in creature.bodyChunks)
                {
                    if (_creatureCount == _creatures.Count) _creatures.Add(new MovingCircle());
                    _creatures[_creatureCount++].Update(chunk);
                }
            }
    }

    public void BeginSubstep(float from, float to)
    {
        for (int i = 0; i < _creatureCount; i++)
        {
            var body = _creatures[i];
            body.Collider.PreviousCenter = body.From + (body.To - body.From) * from;
            body.Collider.Center = body.From + (body.To - body.From) * to;
        }
    }

    public void FreezeMotion()
    {
        for (int i = 0; i < _creatureCount; i++) _creatures[i].Collider.PreviousCenter = _creatures[i].Collider.Center;
    }

    public void Query(Vector2 min, Vector2 max, List<RopeCollider> result)
    {
        QueryCalls++;
        if (_terrain)
        {
            _terrainCache.Validate(_room);
            int x0 = Math.Max(-1, (int)Math.Floor(min.x / 20f));
            int y0 = Math.Max(-1, (int)Math.Floor(min.y / 20f));
            int x1 = Math.Min(_room.TileWidth, (int)Math.Floor(max.x / 20f));
            int y1 = Math.Min(_room.TileHeight, (int)Math.Floor(max.y / 20f));
            if (x0 <= x1)
                for (int y = y0; y <= y1; y++)
                {
                    var row = _terrainCache.GetRow(_room, y);
                    var shapes = _terrainCache.Shapes(row, y, _platforms, _slopes);
                    int first = 0, end = shapes.Count;
                    while (first < end)
                    {
                        int middle = first + (end - first) / 2;
                        if (shapes[middle].Max.x < min.x) first = middle + 1;
                        else end = middle;
                    }
                    for (int i = first; i < shapes.Count; i++)
                    {
                        var collider = shapes[i];
                        if (collider.Min.x > max.x) break;
                        if (Overlap(min, max, collider.Min, collider.Max)) result.Add(collider);
                    }
                }
        }
        ObserveTerrainVersion();
        for (int i = 0; i < _creatureCount; i++)
        {
            var collider = _creatures[i].Collider;
            if (Overlap(min, max, collider.Min, collider.Max)) result.Add(collider);
        }
    }

    private void ObserveTerrainVersion()
    {
        if (_observedTerrainVersion == _terrainCache.Version) return;
        _observedTerrainVersion = _terrainCache.Version;
        _geometryVersion++;
    }

    private static bool Overlap(Vector2 a, Vector2 b, Vector2 c, Vector2 d) => a.x <= d.x && b.x >= c.x && a.y <= d.y && b.y >= c.y;

    private static RopeCollider Rectangle(float left, float bottom, float right, float top) =>
        new(new[] { new Vector2(left, bottom), new Vector2(right, bottom), new Vector2(right, top), new Vector2(left, top) });

    private static RopeCollider? Slope(int x, int y, Room.SlopeDirection slope)
    {
        float left = x * 20f, bottom = y * 20f, right = left + 20f, top = bottom + 20f;
        var bl = new Vector2(left, bottom); var br = new Vector2(right, bottom);
        var tr = new Vector2(right, top); var tl = new Vector2(left, top);
        // 命名对应 BodyChunk：UpLeft 的表面从左下升向右上，实体在其下方。
        if (slope == Room.SlopeDirection.UpLeft) return new RopeCollider(new[] { bl, br, tr });
        if (slope == Room.SlopeDirection.UpRight) return new RopeCollider(new[] { bl, br, tl });
        if (slope == Room.SlopeDirection.DownLeft) return new RopeCollider(new[] { br, tr, tl });
        if (slope == Room.SlopeDirection.DownRight) return new RopeCollider(new[] { bl, tr, tl });
        return null;
    }
}
