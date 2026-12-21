using System;
using System.Collections.Generic;
using UnityEngine;

namespace Tuanzi.RopeSpear;

internal enum RopeRouteFailure
{
    None, NonFinite, InvalidInput, InvalidSeed, EndpointMotionBlocked, GeometryChanged,
    BudgetExceeded, VerificationFailed, UnsupportedCollider
}

internal struct RopeRouteSettings
{
    internal float Radius;
    internal int MaxNodes, MaxOperations, MaxColliderTests;
    internal bool EnableProfiling, FollowTerrainAtEndpoints;
}

/// <summary>
/// 权威绕点只有静态墙体并集外轮廓的固定凸顶点。端点历史仅在工作缓冲中拼接，
/// 每次替换限于一个局部三角形，并验收被消去的区域；不寻找全局最短路。
/// 墙角身份和净空位置独立于绳运动，重复绕行可以重复保留同一个真实墙角。
/// </summary>
internal sealed class RopeRouteCore
{
    private const double Guard = 0.02;
    private const double InteriorEpsilon = 0.00005;
    private const double GeometryEpsilon = 1e-8;
    private const double TwoPi = Math.PI * 2;
    private const int WorkLimit = 256;

    private readonly struct Node
    {
        internal readonly Vector2 Position, Source;
        internal readonly bool IsCorner;
        internal Node(Vector2 position) { Position = position; Source = default; IsCorner = false; }
        internal Node(Vector2 position, Vector2 source) { Position = position; Source = source; IsCorner = true; }
    }

    private readonly struct Edge
    {
        internal readonly double X, Y, Length;
        internal Edge(Vector2 a, Vector2 b)
        {
            X = (double)b.x - a.x; Y = (double)b.y - a.y;
            Length = Math.Sqrt(X * X + Y * Y);
        }
        internal double Side(Vector2 origin, Vector2 point) =>
            (X * ((double)point.y - origin.y) - Y * ((double)point.x - origin.x)) / Length;
    }

    private readonly struct Offset
    {
        internal readonly double X, Y;
        internal Offset(double x, double y) { X = x; Y = y; }
    }

    private sealed class Polygon
    {
        internal readonly Vector2[] Vertices;
        internal readonly Edge[] Edges;
        // 仅用于边和局部消去区域验收，绝不作为绕点候选。
        internal readonly Offset[] Shell;
        internal Polygon(Vector2[] vertices, Edge[] edges, Offset[] shell) { Vertices = vertices; Edges = edges; Shell = shell; }
    }

    private sealed class VertexComparer : IEqualityComparer<Vector2>
    {
        internal static readonly VertexComparer Instance = new();
        public bool Equals(Vector2 a, Vector2 b) => Same(a, b);
        public int GetHashCode(Vector2 point) => unchecked(point.x.GetHashCode() * 397 ^ point.y.GetHashCode());
    }

    private readonly struct Arc
    {
        internal readonly double Start, End;
        internal Arc(double start, double end) { Start = start; End = end; }
    }

    private readonly List<Vector2> _path = new(128);
    private readonly System.Collections.ObjectModel.ReadOnlyCollection<Vector2> _readOnlyPath;
    private readonly List<Node> _nodes = new(128), _work = new(WorkLimit);
    private readonly List<Node> _points = new(WorkLimit), _hull = new(WorkLimit * 2), _replacement = new(WorkLimit);
    private readonly List<RopeCollider> _candidates = new(64), _neighbors = new(32), _edgeCandidates = new(64);
    private readonly List<Polygon> _polygons = new(64);
    private readonly List<Arc> _arcs = new(64);
    private readonly Dictionary<RopeCollider, Polygon> _polygonCache = new();
    private readonly Dictionary<Vector2, Node> _cornerCache = new(VertexComparer.Instance);
    private IRopeCollisionWorld? _world, _cacheWorld;
    private long _version, _cacheVersion;
    private float _cacheRadius, _committedRadius;
    private bool _certified, _canonical;
    private int _operations;
    private RopeRouteSettings _settings;

    internal IReadOnlyList<Vector2> Path => _readOnlyPath;
    internal int Count => _path.Count;
    internal float Length { get; private set; }
    internal float Radius { get; private set; } = 1f;
    internal bool IsValid { get; private set; }
    internal bool IsSleeping { get; private set; }
    internal RopeRouteFailure Failure { get; private set; }
    internal int WorldQueries { get; private set; }
    internal int ColliderTests { get; private set; }
    internal int Tightenings { get; private set; }
    internal double StepMilliseconds { get; private set; }

    internal RopeRouteCore()
    {
        // 包装只建一次，阻止公开Polyline被转型写入后绕过证书/端点历史检查。
        _readOnlyPath = _path.AsReadOnly();
        Reset(Vector2.zero, Vector2.zero);
    }

    internal void Reset(Vector2 a, Vector2 b)
    {
        _path.Clear(); _path.Add(a); _path.Add(b);
        _nodes.Clear(); _nodes.Add(new Node(a)); _nodes.Add(new Node(b));
        Length = (float)Distance(a, b);
        IsValid = IsSleeping = _certified = _canonical = false;
        Failure = RopeRouteFailure.None;
        _world = _cacheWorld = null;
        _polygonCache.Clear(); _cornerCache.Clear();
    }

    /// <summary>只导入形状，不认证地形，也不把回放自由点标成墙角。</summary>
    internal void SetPath(IReadOnlyList<Vector2> path)
    {
        if (path == null || path.Count < 2 || path.Count > 128)
            throw new ArgumentException("几何绳路必须含2到128个点", nameof(path));
        for (int i = 0; i < path.Count; i++)
            if (!RopeCollisionGeometry.Finite(path[i]))
                throw new ArgumentException("几何绳路含非有限坐标", nameof(path));
        _work.Clear();
        for (int i = 0; i < path.Count; i++) _work.Add(new Node(path[i]));
        CopyCommitted();
        IsValid = IsSleeping = _certified = _canonical = false;
        Failure = RopeRouteFailure.None;
        _world = _cacheWorld = null;
        _polygonCache.Clear(); _cornerCache.Clear();
    }

    internal bool TryGetCornerSource(int index, out Vector2 vertex)
    {
        vertex = default;
        if (index <= 0 || index >= _nodes.Count - 1 || !_nodes[index].IsCorner
            || Collinear(_nodes[index - 1].Position, _nodes[index].Position, _nodes[index + 1].Position)) return false;
        vertex = _nodes[index].Source;
        return true;
    }

    /// <summary>保存全部实际节点，只在第一条边补共线点满足8到128点快照协议。</summary>
    internal Vector2[] CapturePositions()
    {
        int count = Math.Max(8, _path.Count), extra = count - _path.Count;
        var result = new Vector2[count];
        result[0] = _path[0];
        for (int i = 1; i <= extra; i++)
            result[i] = _path[0] + (_path[1] - _path[0]) * (i / (float)(extra + 1));
        for (int i = 1; i < _path.Count; i++) result[i + extra] = _path[i];
        return result;
    }

    internal bool Step(IRopeCollisionWorld world, Vector2 a, Vector2 b, RopeRouteSettings settings)
    {
        long start = Begin(settings);
        try
        {
            if (!ValidPoint(a) || !ValidPoint(b)) return Reject(Failure);
            if (!ValidSettings(world, _path.Count)) return Reject(Failure);
            long version = (world as IRopeWorldState)?.GeometryVersion ?? 0;
            bool sameGeometry = SameGeometry(world, version);
            PrepareCache(world, version);
            if (_certified && _canonical && sameGeometry && Same(a, _path[0]) && Same(b, _path[_path.Count - 1]))
            {
                IsValid = IsSleeping = true;
                return true;
            }
            if (_certified && sameGeometry && _path.Count == 2)
            {
                int direct = ClearDirectMotion(world, _path[0], _path[1], a, b);
                if (direct < 0) return Reject(Failure);
                if (direct > 0)
                {
                    if (!VersionMatches(world, version)) return Reject(RopeRouteFailure.GeometryChanged);
                    _work.Clear(); _work.Add(new Node(a)); _work.Add(new Node(b));
                    Commit(world, version, true);
                    return true;
                }
            }
            bool seedValid = (_certified && sameGeometry) || Validate(world, _path);
            _work.Clear();
            AddDistinct(new Node(a));
            if (!seedValid)
            {
                if (Failure != RopeRouteFailure.None || _certified || _path.Count != 2
                    || !_settings.FollowTerrainAtEndpoints || !AppendMotion(world, new Node(b)))
                    return Reject(Failure != RopeRouteFailure.None ? Failure :
                        _certified ? RopeRouteFailure.GeometryChanged : RopeRouteFailure.InvalidSeed);
            }
            else
            {
                if (!AppendMotion(world, _nodes[0])) return Reject(Failure != RopeRouteFailure.None
                    ? Failure : RopeRouteFailure.EndpointMotionBlocked);
                for (int i = 1; i < _nodes.Count; i++)
                    AddDistinct(sameGeometry ? _nodes[i] : new Node(_nodes[i].Position));
                if (!AppendMotion(world, new Node(b))) return Reject(Failure != RopeRouteFailure.None
                    ? Failure : RopeRouteFailure.EndpointMotionBlocked);
            }
            if (_work.Count == 1) _work.Add(new Node(b));
            // 旧端点只存在于此次工作缓冲；不能在提交时冒充永久绕点。
            _work[0] = new Node(a); _work[_work.Count - 1] = new Node(b);
            bool changed;
            do
            {
                changed = false;
                for (int i = 1; i < _work.Count - 1; i++)
                {
                    if (!Spend()) return Reject(Failure);
                    int result = Tighten(world, i);
                    if (result < 0) return Reject(Failure);
                    if (result > 0) { changed = true; i = Math.Max(0, i - 2); }
                }
            } while (changed);
            if (_work.Count > settings.MaxNodes) return Reject(RopeRouteFailure.BudgetExceeded);
            for (int i = 1; i < _work.Count - 1; i++)
            {
                Node node = _work[i];
                if (!node.IsCorner || !_cornerCache.TryGetValue(node.Source, out var corner)
                    || !corner.IsCorner || !Same(corner.Position, node.Position))
                    return Reject(RopeRouteFailure.VerificationFailed);
            }
            if (!ValidateWork(world)) return Reject(Failure == RopeRouteFailure.None ? RopeRouteFailure.VerificationFailed : Failure);
            if (!VersionMatches(world, version)) return Reject(RopeRouteFailure.GeometryChanged);
            Commit(world, version, true);
            return true;
        }
        finally { End(start); }
    }

    /// <summary>冻结路线逐边验收，不收紧、不补点、不改变候选形状。</summary>
    internal bool CertifyShape(IRopeCollisionWorld world, IReadOnlyList<Vector2> shape, RopeRouteSettings settings)
    {
        long start = Begin(settings);
        try
        {
            if (shape == null || shape.Count < 2 || shape.Count > 128) return Reject(RopeRouteFailure.InvalidInput);
            if (!ValidSettings(world, shape.Count)) return Reject(Failure);
            long version = (world as IRopeWorldState)?.GeometryVersion ?? 0;
            bool sameGeometry = SameGeometry(world, version);
            PrepareCache(world, version);
            if (!Validate(world, shape)) return Reject(Failure == RopeRouteFailure.None ? RopeRouteFailure.VerificationFailed : Failure);
            if (!VersionMatches(world, version)) return Reject(RopeRouteFailure.GeometryChanged);
            _work.Clear();
            bool canonical = true;
            for (int i = 0; i < shape.Count; i++)
            {
                Node node = new(shape[i]);
                if (i > 0 && i < shape.Count - 1 && sameGeometry)
                    for (int j = 1; j < _nodes.Count - 1; j++)
                        if (_nodes[j].IsCorner && Same(_nodes[j].Position, shape[i])) { node = _nodes[j]; break; }
                if (i > 0 && i < shape.Count - 1 && !node.IsCorner) canonical = false;
                _work.Add(node);
            }
            // 冻结可以原样保留重复点或共线点，但这些形状不能绕过下一次普通规范化。
            for (int i = 1; i < _work.Count - 1; i++)
                if (Collinear(_work[i - 1].Position, _work[i].Position, _work[i + 1].Position)) canonical = false;
            Commit(world, version, canonical);
            return true;
        }
        finally { End(start); }
    }

    private long Begin(RopeRouteSettings settings)
    {
        _settings = settings;
        _operations = WorldQueries = ColliderTests = Tightenings = 0;
        IsSleeping = false; Failure = RopeRouteFailure.None;
        return settings.EnableProfiling ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
    }

    private void End(long start) => StepMilliseconds = _settings.EnableProfiling
        ? (System.Diagnostics.Stopwatch.GetTimestamp() - start) * 1000d / System.Diagnostics.Stopwatch.Frequency : 0d;

    private bool ValidPoint(Vector2 point)
    {
        if (!RopeCollisionGeometry.Finite(point)) { Failure = RopeRouteFailure.NonFinite; return false; }
        if (!InRange(point)) { Failure = RopeRouteFailure.InvalidInput; return false; }
        return true;
    }

    private bool ValidSettings(IRopeCollisionWorld world, int count)
    {
        float radius = _settings.Radius;
        if (float.IsNaN(radius) || float.IsInfinity(radius) || radius < 0) { Failure = RopeRouteFailure.NonFinite; return false; }
        if (world == null || radius > 100) { Failure = RopeRouteFailure.InvalidInput; return false; }
        if (_settings.MaxNodes < 2 || _settings.MaxNodes > 128 || count > _settings.MaxNodes
            || _settings.MaxOperations < 1 || _settings.MaxColliderTests < 1)
        { Failure = RopeRouteFailure.BudgetExceeded; return false; }
        if (world is IRopeWorldState state && state.HasDynamicColliders)
        { Failure = RopeRouteFailure.UnsupportedCollider; return false; }
        return true;
    }

    private bool SameGeometry(IRopeCollisionWorld world, long version) => ReferenceEquals(world, _world)
        && world is IRopeWorldState && version == _version && _committedRadius == _settings.Radius;

    private void PrepareCache(IRopeCollisionWorld world, long version)
    {
        if (!ReferenceEquals(world, _cacheWorld) || world is not IRopeWorldState
            || version != _cacheVersion || _cacheRadius != _settings.Radius)
        {
            _polygonCache.Clear(); _cornerCache.Clear();
            _cacheWorld = world; _cacheVersion = version; _cacheRadius = _settings.Radius;
        }
        Radius = _settings.Radius;
    }

    private static bool VersionMatches(IRopeCollisionWorld world, long version) =>
        world is not IRopeWorldState state || state.GeometryVersion == version;

    private void Commit(IRopeCollisionWorld world, long version, bool canonical)
    {
        CopyCommitted();
        _world = world; _version = version; _committedRadius = Radius;
        _canonical = canonical; _certified = IsValid = true;
    }

    private void CopyCommitted()
    {
        _nodes.Clear(); _path.Clear();
        double length = 0;
        for (int i = 0; i < _work.Count; i++)
        {
            Node node = _work[i]; _nodes.Add(node); _path.Add(node.Position);
            if (i > 0) length += Distance(_work[i - 1].Position, node.Position);
        }
        Length = (float)length;
    }

    private bool Reject(RopeRouteFailure failure)
    {
        Failure = failure; IsValid = IsSleeping = _certified = false;
        return false;
    }

    private bool Spend(int count = 1)
    {
        if (count <= _settings.MaxOperations - _operations) { _operations += count; return true; }
        Failure = RopeRouteFailure.BudgetExceeded;
        return false;
    }

    private bool Test()
    {
        if (ColliderTests >= _settings.MaxColliderTests) { Failure = RopeRouteFailure.BudgetExceeded; return false; }
        ColliderTests++;
        return Spend();
    }

    private bool Query(IRopeCollisionWorld world, Vector2 min, Vector2 max, List<RopeCollider> result, double padding)
    {
        if (!Spend()) return false;
        result.Clear(); WorldQueries++;
        world.Query(new Vector2(RoundOut(min.x - padding, false), RoundOut(min.y - padding, false)),
            new Vector2(RoundOut(max.x + padding, true), RoundOut(max.y + padding, true)), result);
        return true;
    }

    private Polygon? GetPolygon(RopeCollider collider)
    {
        if (!Test()) return null;
        if (collider.CircleRadius != 0 || collider.OneWay || collider.Vertices.Length < 3)
        { Failure = RopeRouteFailure.UnsupportedCollider; return null; }
        if (_polygonCache.TryGetValue(collider, out var cached)) return cached;
        var vertices = collider.Vertices;
        if (vertices.Length > WorkLimit) { Failure = RopeRouteFailure.BudgetExceeded; return null; }
        for (int i = 0; i < vertices.Length; i++) if (!ValidPoint(vertices[i])) return null;
        var edges = new Edge[vertices.Length];
        double area = 0;
        for (int i = 0; i < vertices.Length; i++)
        {
            if (!Spend()) return null;
            edges[i] = new Edge(vertices[i], vertices[(i + 1) % vertices.Length]);
            if (edges[i].Length <= GeometryEpsilon) { Failure = RopeRouteFailure.InvalidInput; return null; }
            if (i > 0 && i < vertices.Length - 1) area += Cross(vertices[0], vertices[i], vertices[i + 1]);
            for (int j = 0; j < vertices.Length; j++)
                if (edges[i].Side(vertices[i], vertices[j]) < -GeometryEpsilon)
                { Failure = RopeRouteFailure.InvalidInput; return null; }
        }
        if (area <= GeometryEpsilon) { Failure = RopeRouteFailure.InvalidInput; return null; }
        var shell = new Offset[vertices.Length];
        for (int i = 0; i < vertices.Length; i++)
        {
            Edge previous = edges[(i + edges.Length - 1) % edges.Length], next = edges[i];
            double nx = previous.Y / previous.Length, ny = -previous.X / previous.Length;
            double mx = next.Y / next.Length, my = -next.X / next.Length;
            if (!MiterDirection(nx, ny, mx, my, out double dx, out double dy))
            { Failure = RopeRouteFailure.InvalidInput; return null; }
            double clearance = Radius + Guard;
            shell[i] = new Offset(vertices[i].x + dx * clearance, vertices[i].y + dy * clearance);
        }
        var polygon = new Polygon(vertices, edges, shell);
        _polygonCache.Add(collider, polygon);
        return polygon;
    }

    private bool Validate(IRopeCollisionWorld world, IReadOnlyList<Vector2> path)
    {
        for (int i = 0; i < path.Count; i++) if (!ValidPoint(path[i])) return false;
        for (int i = 1; i < path.Count; i++) if (!SegmentClear(world, path[i - 1], path[i])) return false;
        return true;
    }

    private bool ValidateWork(IRopeCollisionWorld world)
    {
        for (int i = 0; i < _work.Count; i++) if (!ValidPoint(_work[i].Position)) return false;
        for (int i = 1; i < _work.Count; i++)
            if (!SegmentClear(world, _work[i - 1].Position, _work[i].Position)) return false;
        return true;
    }

    // 玩家手部动画和矛的 pivot 可能在一个 tick 内越过凸角。只修补这段短运动，
    // 原有缠绕顺序全部保留。只允许可见的外轮廓顶点，不穿过整堵墙寻找捷径。
    private readonly List<Node> _detour = new(24);
    private bool AppendMotion(IRopeCollisionWorld world, Node end)
    {
        var a = _work[_work.Count - 1].Position;
        var b = end.Position;
        if (Same(a, b)) return true;
        if (SegmentClear(world, a, b)) { AddDistinct(end); return true; }
        if (!_settings.FollowTerrainAtEndpoints || Failure != RopeRouteFailure.None || Distance(a, b) > 80d) return false;
        if (!Query(world, Vector2.Min(a, b), Vector2.Max(a, b), _candidates, 25d + Radius)) return false;
        _detour.Clear();
        double best = Distance(a, b) + 50d;
        foreach (var c in _candidates)
            foreach (var v in c.Vertices)
            {
                if (Distance(a, v) + Distance(v, b) > best) continue;
                if (!TryCorner(world, v, out var node)) return false;
                if (node.IsCorner && _detour.Count < 24) _detour.Add(node);
            }
        int first = -1, last = -1;
        for (int i = 0; i < _detour.Count; i++)
        {
            var x = _detour[i].Position;
            if (!SegmentClear(world, a, x)) continue;
            for (int j = 0; j < _detour.Count; j++)
            {
                var y = _detour[j].Position;
                double len = Distance(a, x) + Distance(x, y) + Distance(y, b);
                if (len >= best || !SegmentClear(world, y, b) || (i != j && !SegmentClear(world, x, y))) continue;
                best = len; first = i; last = j;
            }
        }
        if (first < 0 || Failure != RopeRouteFailure.None) return false;
        AddDistinct(_detour[first]); AddDistinct(_detour[last]); AddDistinct(end);
        return true;
    }

    private bool SegmentClear(IRopeCollisionWorld world, Vector2 a, Vector2 b)
    {
        if (!Query(world, Vector2.Min(a, b), Vector2.Max(a, b), _edgeCandidates, Radius + Guard)) return false;
        foreach (var collider in _edgeCandidates)
        {
            var polygon = GetPolygon(collider);
            if (polygon == null || SegmentBlocked(a, b, polygon)) return false;
        }
        return true;
    }

    private bool TriangleClear(IRopeCollisionWorld world, Vector2 a, Vector2 b, Vector2 c)
    {
        if (Collinear(a, b, c)) return true;
        if (!Query(world, Vector2.Min(a, Vector2.Min(b, c)), Vector2.Max(a, Vector2.Max(b, c)),
            _edgeCandidates, Radius + Guard)) return false;
        foreach (var collider in _edgeCandidates)
        {
            var polygon = GetPolygon(collider);
            if (polygon == null || TrianglePhysicalBlocked(a, b, c, polygon)) return false;
        }
        return true;
    }

    /// <summary>四端点凸包的整个净空区域为空时，一次查询即可证明直线绳与端点的运动。</summary>
    private int ClearDirectMotion(IRopeCollisionWorld world, Vector2 oldA, Vector2 oldB, Vector2 a, Vector2 b)
    {
        if (!Query(world, Vector2.Min(Vector2.Min(oldA, oldB), Vector2.Min(a, b)),
            Vector2.Max(Vector2.Max(oldA, oldB), Vector2.Max(a, b)), _candidates, Radius + Guard)) return -1;
        _points.Clear(); _points.Add(new Node(oldA)); _points.Add(new Node(oldB)); _points.Add(new Node(a)); _points.Add(new Node(b));
        Hull();
        foreach (var collider in _candidates)
        {
            var polygon = GetPolygon(collider);
            if (polygon == null) return -1;
            if (_hull.Count <= 2)
            {
                if (SegmentBlocked(_hull[0].Position, _hull[_hull.Count - 1].Position, polygon)) return 0;
            }
            else for (int i = 1; i < _hull.Count - 1; i++)
            {
                if (!Test()) return -1;
                if (TriangleBlocked(_hull[0].Position, _hull[i].Position, _hull[i + 1].Position, polygon)) return 0;
            }
        }
        return 1;
    }

    private int Tighten(IRopeCollisionWorld world, int index)
    {
        Node middle = _work[index];
        Vector2 p = _work[index - 1].Position, q = middle.Position, r = _work[index + 1].Position;
        if (Collinear(p, q, r))
        {
            if (!SegmentClear(world, p, r)) return Failure == RopeRouteFailure.None ? 0 : -1;
            _work.RemoveAt(index); Tightenings++;
            if (_work.Count > 2 && Same(_work[index - 1].Position, _work[index].Position)) _work.RemoveAt(index);
            return 1;
        }
        if (!Query(world, Vector2.Min(p, Vector2.Min(q, r)), Vector2.Max(p, Vector2.Max(q, r)),
            _candidates, Radius + Guard)) return -1;
        _polygons.Clear();
        bool middleNeeded = false;
        foreach (var collider in _candidates)
        {
            var polygon = GetPolygon(collider);
            if (polygon == null) return -1;
            if (!TriangleBlocked(p, q, r, polygon)) continue;
            _polygons.Add(polygon);
            if (middle.IsCorner && Inside(middle.Source, polygon)) middleNeeded = true;
        }
        _points.Clear(); _points.Add(_work[index - 1]); _points.Add(_work[index + 1]);
        foreach (var polygon in _polygons)
            foreach (var raw in polygon.Vertices)
            {
                if (!Spend() || !TryCorner(world, raw, out var corner)) return -1;
                if (corner.IsCorner && LocalCorner(corner, p, q, r))
                {
                    if (_points.Count >= WorkLimit) { Failure = RopeRouteFailure.BudgetExceeded; return -1; }
                    _points.Add(corner);
                }
            }
        // 锐角的固定miter可能远离raw的查询框；已认证角不能因此失去身份。
        if (middleNeeded)
        {
            if (!TryCorner(world, middle.Source, out var corner)) return -1;
            if (corner.IsCorner && LocalCorner(corner, p, q, r))
            {
                if (_points.Count >= WorkLimit) { Failure = RopeRouteFailure.BudgetExceeded; return -1; }
                _points.Add(corner);
            }
        }
        if (!Spend(_points.Count)) return -1;
        Hull();
        int start = -1, end = -1;
        for (int i = 0; i < _hull.Count; i++)
        {
            if (Same(_hull[i].Position, p)) start = i;
            if (Same(_hull[i].Position, r)) end = i;
        }
        if (start < 0 || end < 0) return 0;
        _replacement.Clear();
        int direction = Cross(p, r, q) > 0 ? -1 : 1;
        for (int i = (start + direction + _hull.Count) % _hull.Count; i != end;
            i = (i + direction + _hull.Count) % _hull.Count)
        {
            Node node = _hull[i];
            if (!node.IsCorner || !LocalCorner(node, p, q, r)) return 0;
            _replacement.Add(node);
            if (_replacement.Count >= _hull.Count) return 0;
        }
        if (_replacement.Count == 1 && Same(_replacement[0].Position, q))
        {
            if (middle.IsCorner && Same(middle.Source, _replacement[0].Source)) return 0;
            _work[index] = _replacement[0]; Tightenings++;
            return 1;
        }
        double before = Distance(p, q) + Distance(q, r), after = 0;
        Vector2 last = p;
        foreach (var node in _replacement) { after += Distance(last, node.Position); last = node.Position; }
        after += Distance(last, r);
        // 自由种子转成固定miter可能稍微变长；固定角之间仍只作单调局部收紧。
        if (middle.IsCorner && after > before + GeometryEpsilon) return 0;
        if (_work.Count - 1 + _replacement.Count > WorkLimit) { Failure = RopeRouteFailure.BudgetExceeded; return -1; }

        last = p;
        for (int i = 0; i <= _replacement.Count; i++)
        {
            Vector2 next = i == _replacement.Count ? r : _replacement[i].Position;
            if (!SegmentClear(world, last, next)) return Failure == RopeRouteFailure.None ? 0 : -1;
            // miter可伸到旧三角形外，因此验收完整新扇区，而不只复用旧三角形的障碍列表。
            if (!TriangleClear(world, q, last, next)) return Failure == RopeRouteFailure.None ? 0 : -1;
            last = next;
        }
        _work.RemoveAt(index); _work.InsertRange(index, _replacement);
        Tightenings++;
        return 1;
    }

    /// <summary>
    /// 每个raw只查询一次局部并集。有效半平面交出每个实体的切向占据弧，
    /// 合并后只有单一且小于pi的占据弧才是真实凸角；直边、内缝、凹角和点接触均排除。
    /// </summary>
    private bool TryCorner(IRopeCollisionWorld world, Vector2 raw, out Node corner)
    {
        if (_cornerCache.TryGetValue(raw, out corner)) return true;
        corner = new Node(raw);
        if (!Query(world, raw, raw, _neighbors, 0.0001)) return false;
        _arcs.Clear();
        bool full = false;
        foreach (var collider in _neighbors)
        {
            var polygon = GetPolygon(collider);
            if (polygon == null) return false;
            bool inside = true, active = false;
            double start = 0, end = 0;
            for (int i = 0; i < polygon.Edges.Length; i++)
            {
                double side = polygon.Edges[i].Side(polygon.Vertices[i], raw);
                if (side < -GeometryEpsilon) { inside = false; break; }
            }
            if (!inside) continue;
            for (int i = 0; i < polygon.Edges.Length; i++)
            {
                if (polygon.Edges[i].Side(polygon.Vertices[i], raw) > GeometryEpsilon) continue;
                double angle = Angle(polygon.Edges[i].X, polygon.Edges[i].Y);
                if (!active) { start = angle; end = angle + Math.PI; active = true; }
                else
                {
                    double shifted = angle + Math.Floor((start - angle) / TwoPi) * TwoPi;
                    double lo = Math.Max(start, shifted), hi = Math.Min(end, shifted + Math.PI);
                    if (hi - lo <= GeometryEpsilon)
                    {
                        shifted += TwoPi;
                        lo = Math.Max(start, shifted); hi = Math.Min(end, shifted + Math.PI);
                    }
                    start = lo; end = hi;
                }
            }
            if (!active) { full = true; continue; }
            if (end - start <= GeometryEpsilon) continue;
            double width = end - start;
            start = NormalizeAngle(start); end = start + width;
            if (end > TwoPi) { _arcs.Add(new Arc(start, TwoPi)); _arcs.Add(new Arc(0, end - TwoPi)); }
            else _arcs.Add(new Arc(start, end));
        }
        if (!full && _arcs.Count != 0)
        {
            if (!Spend(_arcs.Count)) return false;
            SortArcs();
            int count = 0;
            for (int i = 0; i < _arcs.Count; i++)
            {
                Arc arc = _arcs[i];
                if (count != 0 && arc.Start <= _arcs[count - 1].End + GeometryEpsilon)
                    _arcs[count - 1] = new Arc(_arcs[count - 1].Start, Math.Max(_arcs[count - 1].End, arc.End));
                else _arcs[count++] = arc;
            }
            double start = _arcs[0].Start, end = _arcs[0].End;
            if (count == 2 && start <= GeometryEpsilon && _arcs[1].End >= TwoPi - GeometryEpsilon)
            { start = _arcs[1].Start; end += TwoPi; count = 1; }
            if (count == 1 && end - start > GeometryEpsilon && end - start < Math.PI - GeometryEpsilon)
            {
                double nx = Math.Sin(start), ny = -Math.Cos(start);
                double mx = -Math.Sin(end), my = Math.Cos(end);
                if (!FixedMiter(raw, nx, ny, mx, my, out var position)) return false;
                corner = new Node(position, raw);
            }
        }
        _cornerCache.Add(raw, corner);
        return true;
    }

    private bool FixedMiter(Vector2 raw, double nx, double ny, double mx, double my, out Vector2 position)
    {
        position = default;
        if (!MiterDirection(nx, ny, mx, my, out double dx, out double dy))
        { Failure = RopeRouteFailure.InvalidInput; return false; }
        double clearance = Radius + Guard, padding = 0;
        for (int attempt = 0; attempt < 4; attempt++)
        {
            double x = raw.x + dx * (clearance + padding), y = raw.y + dy * (clearance + padding);
            position = new Vector2(RoundOut(x, dx >= 0), RoundOut(y, dy >= 0));
            if (!ValidPoint(position)) return false;
            double ax = (double)position.x - raw.x, ay = (double)position.y - raw.y;
            if (nx * ax + ny * ay >= clearance && mx * ax + my * ay >= clearance) return true;
            // 分量向外round未必同时向两条斜边的外侧round，补固定ULP余量后再验两平面。
            double ux = Ulp(position.x), uy = Ulp(position.y);
            padding = Math.Max(padding * 2, 2 * (Math.Max(Math.Abs(nx), Math.Abs(mx)) * ux + Math.Max(Math.Abs(ny), Math.Abs(my)) * uy));
        }
        Failure = RopeRouteFailure.VerificationFailed;
        return false;
    }

    private static bool MiterDirection(double nx, double ny, double mx, double my, out double dx, out double dy)
    {
        double denominator = 1 + nx * mx + ny * my;
        if (denominator >= 1)
        { dx = (nx + mx) / denominator; dy = (ny + my) / denominator; return true; }
        // 锐角时1+dot会消去有效位；直接解两条单位法线约束，避免误拒绝可表示的固定角。
        double determinant = nx * my - ny * mx;
        dx = dy = 0;
        if (Math.Abs(determinant) <= 1e-14) return false;
        dx = (my - ny) / determinant; dy = (nx - mx) / determinant;
        return true;
    }

    private bool SegmentBlocked(Vector2 a, Vector2 b, Polygon polygon)
    {
        double clearance = Radius + Guard - InteriorEpsilon;
        for (int i = 0; i < polygon.Edges.Length; i++)
            if (Math.Max(polygon.Edges[i].Side(polygon.Vertices[i], a), polygon.Edges[i].Side(polygon.Vertices[i], b)) <= -clearance)
                return false;
        if (Inside(a, polygon) || Inside(b, polygon)) return true;
        double squared = clearance * clearance;
        for (int i = 0; i < polygon.Vertices.Length; i++)
            if (SegmentDistanceSquared(a, b, polygon.Vertices[i], polygon.Vertices[(i + 1) % polygon.Vertices.Length]) < squared) return true;
        return false;
    }

    private bool TrianglePhysicalBlocked(Vector2 a, Vector2 b, Vector2 c, Polygon polygon)
    {
        double area = Cross(a, b, c);
        if (Math.Abs(area) <= 1e-10) return false;
        if (area < 0) { var swap = b; b = c; c = swap; }
        double clearance = Radius + Guard - InteriorEpsilon;
        bool separated = false;
        for (int i = 0; i < polygon.Edges.Length; i++)
        {
            Edge edge = polygon.Edges[i]; Vector2 origin = polygon.Vertices[i];
            double maximum = Math.Max(edge.Side(origin, a), Math.Max(edge.Side(origin, b), edge.Side(origin, c)));
            if (maximum <= -clearance) return false;
            if (maximum < 0) separated = true;
        }
        for (int i = 0; i < 3; i++)
        {
            Vector2 from = i == 0 ? a : i == 1 ? b : c, to = i == 0 ? b : i == 1 ? c : a;
            Edge edge = new(from, to);
            double maximum = double.NegativeInfinity;
            foreach (var vertex in polygon.Vertices) maximum = Math.Max(maximum, edge.Side(from, vertex));
            if (maximum <= -clearance) return false;
            if (maximum < 0) separated = true;
        }
        if (!separated) return true;
        double squared = clearance * clearance;
        for (int i = 0; i < polygon.Vertices.Length; i++)
        {
            Vector2 from = polygon.Vertices[i], to = polygon.Vertices[(i + 1) % polygon.Vertices.Length];
            if (SegmentDistanceSquared(a, b, from, to) < squared || SegmentDistanceSquared(b, c, from, to) < squared
                || SegmentDistanceSquared(c, a, from, to) < squared) return true;
        }
        return false;
    }

    private bool TriangleBlocked(Vector2 a, Vector2 b, Vector2 c, Polygon polygon)
    {
        double area = Cross(a, b, c);
        if (Math.Abs(area) <= 1e-10) return false;
        if (area < 0) { var swap = b; b = c; c = swap; }
        double clearance = Radius + Guard - InteriorEpsilon;
        for (int i = 0; i < polygon.Edges.Length; i++)
        {
            Edge edge = polygon.Edges[i]; Vector2 origin = polygon.Vertices[i];
            double maximum = Math.Max(edge.Side(origin, a), Math.Max(edge.Side(origin, b), edge.Side(origin, c)));
            if (maximum <= -clearance) return false;
        }
        for (int i = 0; i < 3; i++)
        {
            Vector2 from = i == 0 ? a : i == 1 ? b : c, to = i == 0 ? b : i == 1 ? c : a;
            Edge edge = new(from, to);
            double maximum = double.NegativeInfinity;
            foreach (var vertex in polygon.Shell)
                maximum = Math.Max(maximum, (edge.X * (vertex.Y - from.y) - edge.Y * (vertex.X - from.x)) / edge.Length);
            if (maximum <= InteriorEpsilon) return false;
        }
        return true;
    }

    private static bool Inside(Vector2 point, Polygon polygon)
    {
        for (int i = 0; i < polygon.Edges.Length; i++) if (polygon.Edges[i].Side(polygon.Vertices[i], point) < 0) return false;
        return true;
    }

    private static double SegmentDistanceSquared(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
    {
        double ac = Cross(a, b, c), ad = Cross(a, b, d), ca = Cross(c, d, a), cb = Cross(c, d, b);
        if (((ac <= 0 && ad >= 0) || (ac >= 0 && ad <= 0)) && ((ca <= 0 && cb >= 0) || (ca >= 0 && cb <= 0))
            && Math.Max(Math.Min(a.x, b.x), Math.Min(c.x, d.x)) <= Math.Min(Math.Max(a.x, b.x), Math.Max(c.x, d.x))
            && Math.Max(Math.Min(a.y, b.y), Math.Min(c.y, d.y)) <= Math.Min(Math.Max(a.y, b.y), Math.Max(c.y, d.y))) return 0;
        return Math.Min(Math.Min(PointSegmentSquared(a, c, d), PointSegmentSquared(b, c, d)),
            Math.Min(PointSegmentSquared(c, a, b), PointSegmentSquared(d, a, b)));
    }

    private static double PointSegmentSquared(Vector2 point, Vector2 a, Vector2 b)
    {
        double dx = (double)b.x - a.x, dy = (double)b.y - a.y, squared = dx * dx + dy * dy;
        double t = squared == 0 ? 0 : Math.Max(0, Math.Min(1, (((double)point.x - a.x) * dx + ((double)point.y - a.y) * dy) / squared));
        double x = point.x - (a.x + dx * t), y = point.y - (a.y + dy * t);
        return x * x + y * y;
    }

    private void AddDistinct(Node node)
    {
        if (_work.Count == 0 || !Same(_work[_work.Count - 1].Position, node.Position)) _work.Add(node);
        else if (node.IsCorner) _work[_work.Count - 1] = node;
    }

    private bool LocalCorner(Node node, Vector2 p, Vector2 q, Vector2 r)
    {
        if (InTriangle(node.Source, p, q, r)) return true;
        // 绳的净空可能进入局部区域而raw与miter都在三角形外。
        // 只扩展真实固定墙角的候选资格，绝不把最近点或接触点加入路线；
        // 替换后仍逐边及完整新扇区验收，不能凭候选邻近就提交。
        double clearance = Radius + Guard;
        if (Math.Min(PointSegmentSquared(node.Source, p, q),
            Math.Min(PointSegmentSquared(node.Source, q, r), PointSegmentSquared(node.Source, r, p)))
            <= clearance * clearance) return true;
        double sign = Cross(p, q, r) > 0 ? 1 : -1;
        return sign * Cross(p, q, node.Position) >= -InteriorEpsilon * Distance(p, q)
            && sign * Cross(q, r, node.Position) >= -InteriorEpsilon * Distance(q, r)
            && sign * Cross(r, p, node.Position) >= -InteriorEpsilon * Distance(r, p);
    }

    private static bool InTriangle(Vector2 point, Vector2 p, Vector2 q, Vector2 r)
    {
        double sign = Cross(p, q, r) > 0 ? 1 : -1;
        return sign * Cross(p, q, point) >= -GeometryEpsilon && sign * Cross(q, r, point) >= -GeometryEpsilon
            && sign * Cross(r, p, point) >= -GeometryEpsilon;
    }

    private void Hull()
    {
        for (int i = _points.Count / 2 - 1; i >= 0; i--) SiftNodes(i, _points.Count);
        for (int end = _points.Count - 1; end > 0; end--)
        { var swap = _points[0]; _points[0] = _points[end]; _points[end] = swap; SiftNodes(0, end); }
        _hull.Clear();
        foreach (var node in _points)
        {
            if (_hull.Count != 0 && Same(_hull[_hull.Count - 1].Position, node.Position)) continue;
            while (_hull.Count >= 2 && Cross(_hull[_hull.Count - 2].Position, _hull[_hull.Count - 1].Position, node.Position) <= 0)
                _hull.RemoveAt(_hull.Count - 1);
            _hull.Add(node);
        }
        int lower = _hull.Count;
        for (int i = _points.Count - 2; i >= 0; i--)
        {
            Node node = _points[i];
            if (_hull.Count != 0 && Same(_hull[_hull.Count - 1].Position, node.Position)) continue;
            while (_hull.Count > lower && Cross(_hull[_hull.Count - 2].Position, _hull[_hull.Count - 1].Position, node.Position) <= 0)
                _hull.RemoveAt(_hull.Count - 1);
            _hull.Add(node);
        }
        if (_hull.Count > 1) _hull.RemoveAt(_hull.Count - 1);
    }

    private void SiftNodes(int root, int count)
    {
        while (root * 2 + 1 < count)
        {
            int child = root * 2 + 1;
            if (child + 1 < count && Compare(_points[child], _points[child + 1]) < 0) child++;
            if (Compare(_points[root], _points[child]) >= 0) return;
            var swap = _points[root]; _points[root] = _points[child]; _points[child] = swap; root = child;
        }
    }

    private static int Compare(Node a, Node b)
    {
        int x = a.Position.x.CompareTo(b.Position.x);
        if (x != 0) return x;
        int y = a.Position.y.CompareTo(b.Position.y);
        if (y != 0) return y;
        // 相同位置优先保留真实身份，不能被同位置的临时自由点盖掉。
        if (a.IsCorner != b.IsCorner) return a.IsCorner ? -1 : 1;
        int sourceX = a.Source.x.CompareTo(b.Source.x);
        return sourceX != 0 ? sourceX : a.Source.y.CompareTo(b.Source.y);
    }

    private void SortArcs()
    {
        for (int i = _arcs.Count / 2 - 1; i >= 0; i--) SiftArcs(i, _arcs.Count);
        for (int end = _arcs.Count - 1; end > 0; end--)
        { var swap = _arcs[0]; _arcs[0] = _arcs[end]; _arcs[end] = swap; SiftArcs(0, end); }
    }

    private void SiftArcs(int root, int count)
    {
        while (root * 2 + 1 < count)
        {
            int child = root * 2 + 1;
            if (child + 1 < count && Compare(_arcs[child], _arcs[child + 1]) < 0) child++;
            if (Compare(_arcs[root], _arcs[child]) >= 0) return;
            var swap = _arcs[root]; _arcs[root] = _arcs[child]; _arcs[child] = swap; root = child;
        }
    }

    private static int Compare(Arc a, Arc b) => a.Start != b.Start ? a.Start.CompareTo(b.Start) : a.End.CompareTo(b.End);
    private static double Angle(double x, double y) => NormalizeAngle(Math.Atan2(y, x));
    private static double NormalizeAngle(double angle) { angle %= TwoPi; return angle < 0 ? angle + TwoPi : angle; }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]
    private struct FloatBits
    {
        [System.Runtime.InteropServices.FieldOffset(0)] internal float Value;
        [System.Runtime.InteropServices.FieldOffset(0)] internal int Bits;
    }

    private static float RoundOut(double value, bool upward)
    {
        var bits = new FloatBits { Value = (float)value };
        if (upward ? bits.Value < value : bits.Value > value)
        {
            if (bits.Value == 0) return upward ? float.Epsilon : -float.Epsilon;
            bits.Bits += (bits.Value > 0) == upward ? 1 : -1;
        }
        return bits.Value;
    }

    private static double Ulp(float value)
    {
        var bits = new FloatBits { Value = Math.Abs(value) };
        float before = bits.Value; bits.Bits++;
        return (double)bits.Value - before;
    }

    private static bool InRange(Vector2 point) => Math.Abs(point.x) <= 1000000f && Math.Abs(point.y) <= 1000000f;
    private static bool Same(Vector2 a, Vector2 b) => a.x == b.x && a.y == b.y;
    private static bool Collinear(Vector2 p, Vector2 q, Vector2 r) => Math.Abs(Cross(p, q, r)) <= 1e-10;
    private static double Cross(Vector2 a, Vector2 b, Vector2 c) =>
        ((double)b.x - a.x) * ((double)c.y - a.y) - ((double)b.y - a.y) * ((double)c.x - a.x);
    private static double Distance(Vector2 a, Vector2 b)
    {
        double x = (double)b.x - a.x, y = (double)b.y - a.y;
        return Math.Sqrt(x * x + y * y);
    }
}
