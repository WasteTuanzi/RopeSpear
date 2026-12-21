using System;
using System.Collections.Generic;
using UnityEngine;

namespace Tuanzi.RopeSpear;

internal struct RopeSolverSettings
{
    internal float Gravity, Damping, Friction, Radius, Compliance, CornerAngle;
    internal int Iterations, Substeps;
    internal bool SegmentCollision;
    internal bool EnableOptimizations, EnableProfiling;
}

/// <summary>
/// 与 Room、矛和绘制完全解耦的粒子内核。时间单位为一个游戏物理 tick。
/// 碰撞是硬约束，段长是带显式柔顺性的最大距离约束；不可行时不借穿墙满足长度。
/// </summary>
internal sealed class RopePhysicsCore
{
    internal readonly Vector2[] Positions;
    private readonly Vector2[] _velocity;
    private readonly Vector2[] _framePrev;
    private readonly Vector2[] _substepStart;
    private readonly Vector2[] _motionStart;
    private readonly Vector2[] _normals;
    private readonly int[] _normalCount;
    private readonly bool[] _contact;
    private readonly float[] _lambda;
    private readonly Vector2[] _directions, _nodeCorrection, _tangent;
    private readonly int[] _projection;
    private readonly float[] _diagonal, _offDiagonal, _residual, _solution, _workDiagonal, _workRhs;
    private readonly bool[] _active;
    private List<RopeCollider> _candidates = new(16);
    private readonly List<RopeCollider> _queryScratch = new(16);
    private readonly List<RopeCollider> _uncachedCandidates = new(16);
    private readonly List<Vector2> _polyline;
    private readonly PairCache[] _pairCaches;
    private readonly float[] _renderFinalClearance, _renderSweepClearance;
    private readonly Vector2[] _renderNodes;
    private bool _initial = true, _optimized, _profiling, _renderCertified;
    private IRopeCollisionWorld? _lastWorld;
    private RopeSolverSettings _sleepSettings;
    private Vector2 _sleepA, _sleepB;
    private float _sleepLength, _sleepPenetration;
    private long _sleepVersion, _collisionTicks, _distanceTicks;
    private int _quietFrames;
    private const int MaxNormals = 4;
    private const float CachePadding = 2f, RenderPadding = 8f;

    // 候选与分离面见证持久化，不将接触对应的材料粒子固定到墙上。
    // 同一个有效支撑面可跨 tick 复用；切向滑动和离面仍由原长度/接触约束决定。
    private sealed class PairCache
    {
        internal readonly List<RopeCollider> Candidates = new(8);
        internal readonly Dictionary<RopeCollider, Vector2> Witnesses = new();
        internal Vector2 Min, Max;
        internal bool Valid;
    }

    internal int Count => Positions.Length;
    internal float Length { get; private set; }
    internal float Radius { get; private set; } = 1.8f;
    internal float MaximumPenetration { get; private set; }
    internal float MaximumStretch { get; private set; }
    internal int CollisionFallbacks { get; private set; }
    internal int SubstepsUsed { get; private set; }
    internal float AnchorError { get; private set; }
    internal IReadOnlyList<Vector2> Polyline => _polyline;
    internal bool IsSleeping { get; private set; }
    internal int WorldQueries { get; private set; }
    internal int QueryCacheHits { get; private set; }
    internal int ContactTests { get; private set; }
    internal int SweepTests { get; private set; }
    internal int PlaneCertificates { get; private set; }
    internal double StepMilliseconds { get; private set; }
    internal double RenderPreparationMilliseconds { get; private set; }
    internal double CollisionMilliseconds => _collisionTicks * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
    internal double DistanceMilliseconds => _distanceTicks * 1000.0 / System.Diagnostics.Stopwatch.Frequency;

    internal RopePhysicsCore(int count)
    {
        count = Math.Max(8, Math.Min(128, count));
        Positions = new Vector2[count];
        _velocity = new Vector2[count];
        _framePrev = new Vector2[count];
        _substepStart = new Vector2[count];
        _motionStart = new Vector2[count];
        _normals = new Vector2[count * MaxNormals];
        _normalCount = new int[count];
        _contact = new bool[count];
        _lambda = new float[count - 1];
        _directions = new Vector2[count - 1];
        _nodeCorrection = new Vector2[count];
        _tangent = new Vector2[count];
        _projection = new int[count];
        _diagonal = new float[count - 1];
        _offDiagonal = new float[count - 1];
        _residual = new float[count - 1];
        _solution = new float[count - 1];
        _workDiagonal = new float[count - 1];
        _workRhs = new float[count - 1];
        _active = new bool[count - 1];
        _polyline = new List<Vector2>(count);
        _pairCaches = new PairCache[count * 2];
        for (int i = 0; i < _pairCaches.Length; i++) _pairCaches[i] = new PairCache();
        _renderFinalClearance = new float[count - 1];
        _renderSweepClearance = new float[count - 1];
        _renderNodes = new Vector2[count];
    }

    internal void SnapTo(Vector2 a, Vector2 b)
    {
        for (int i = 0; i < Count; i++)
        {
            Positions[i] = _framePrev[i] = a + (b - a) * (i / (float)(Count - 1));
            _velocity[i] = Vector2.zero;
            _contact[i] = false;
        }
        _initial = true;
        ResetHistory();
        Rebuild();
    }

    internal void SetPositions(Vector2[] positions)
    {
        if (positions == null || positions.Length != Count) throw new ArgumentException("绳索快照粒子数不匹配", nameof(positions));
        foreach (var p in positions) if (!RopeCollisionGeometry.Finite(p)) throw new ArgumentException("绳索快照含非有限坐标", nameof(positions));
        for (int i = 0; i < Count; i++)
        {
            _framePrev[i] = Positions[i];
            Positions[i] = positions[i];
            _velocity[i] = Vector2.zero;
            _contact[i] = false;
        }
        _initial = false;
        ResetHistory();
        Rebuild();
    }

    internal bool IsContact(int i) => _contact[Math.Max(0, Math.Min(Count - 1, i))];
    internal bool IsCorner(int i, float angle)
    {
        if (i <= 0 || i >= Count - 1 || !_contact[i]) return false;
        var a = Positions[i] - Positions[i - 1];
        var b = Positions[i + 1] - Positions[i];
        if (a.sqrMagnitude < 0.0001f || b.sqrMagnitude < 0.0001f) return false;
        return Vector2.Dot(a.normalized, b.normalized) < (float)Math.Cos(angle * Math.PI / 180.0);
    }

    internal void Step(IRopeCollisionWorld world, Vector2 a, Vector2 b, float paidOutLength, RopeSolverSettings settings)
    {
        if (!RopeCollisionGeometry.Finite(a) || !RopeCollisionGeometry.Finite(b)) return;
        _optimized = settings.EnableOptimizations;
        _profiling = settings.EnableProfiling;
        long start = Stamp();
        WorldQueries = QueryCacheHits = ContactTests = SweepTests = PlaneCertificates = 0;
        _collisionTicks = _distanceTicks = 0;
        StepMilliseconds = 0;
        Radius = Math.Max(0.5f, settings.Radius);
        MaximumPenetration = MaximumStretch = AnchorError = 0f;
        CollisionFallbacks = 0;
        InvalidateQueries();
        Array.Copy(Positions, _framePrev, Count);
        if (TrySleep(world, a, b, paidOutLength, settings))
        {
            SubstepsUsed = 0;
            FinishTiming(start);
            return;
        }
        IsSleeping = false;
        Vector2 requestedA = a, requestedB = b;
        Vector2 oldA = Positions[0], oldB = Positions[Count - 1];
        // 锚点本身进入墙时，物理端点落到表面；渲染只允许至多4px的末端接头。
        a = ProjectAnchor(world, a, oldA);
        b = ProjectAnchor(world, b, oldB);
        if (!ReferenceEquals(_lastWorld, world) || world is not IRopeWorldState stateAtStart || stateAtStart.GeometryVersion != _sleepVersion)
            Array.Clear(_normalCount, 0, Count);
        float maximumMotion = Math.Max((a - oldA).magnitude, (b - oldB).magnitude);
        for (int i = 1; i < Count - 1; i++) maximumMotion = Math.Max(maximumMotion, _velocity[i].magnitude);
        int adaptive = (int)Math.Ceiling(maximumMotion / 6f);
        SubstepsUsed = Math.Max(1, Math.Min(16, Math.Max(settings.Substeps, adaptive)));
        float dt = 1f / SubstepsUsed;
        float damping = (float)Math.Pow(Math.Max(0.05f, Math.Min(1f, settings.Damping)), dt);
        float friction = (float)Math.Pow(Math.Max(0f, Math.Min(1f, settings.Friction)), dt);
        float rest = Math.Max(0.05f, Math.Max(0f, paidOutLength) / (Count - 1));
        float alpha = Math.Max(0f, settings.Compliance) / (dt * dt);
        int iterations = Math.Max(1, Math.Min(12, settings.Iterations));
        if (_initial)
        {
            // 初次绑定可能已有轻微重叠。这里只做局部去穿透，不重建全局绕墙路径。
            Array.Copy(Positions, _motionStart, Count);
            ResolveAll(world, settings.SegmentCollision, 12);
            _initial = false;
            oldA = Positions[0]; oldB = Positions[Count - 1];
        }
        for (int step = 0; step < SubstepsUsed; step++)
        {
            world.BeginSubstep(step / (float)SubstepsUsed, (step + 1f) / SubstepsUsed);
            // 未声明静态性的世界必须在每个子步刷新候选，防止运动圆从旧包围盒外进入。
            if (world is not IRopeWorldState state || state.HasDynamicColliders) InvalidateQueries();
            bool reuseContactPrediction = _optimized && world is IRopeWorldState staticWorld && !staticWorld.HasDynamicColliders;
            if (!reuseContactPrediction) Array.Clear(_normalCount, 0, Count);
            Array.Clear(_contact, 0, Count);
            Array.Clear(_lambda, 0, _lambda.Length);
            Array.Copy(Positions, _substepStart, Count);
            Array.Copy(Positions, _motionStart, Count);
            for (int i = 1; i < Count - 1; i++)
            {
                _velocity[i] *= damping;
                _velocity[i].y -= Math.Max(0f, settings.Gravity) * dt;
                // 有效静态接触先挡住新的入射速度，不让重力每个子步重新制造一次首次撞击。
                // 仅截入表面分量，离面/切向速度保留；本子步随后的精确接触重收集决定能否继续复用。
                if (reuseContactPrediction) _velocity[i] = FeasibleDirection(i, _velocity[i]);
                Positions[i] += _velocity[i] * dt;
            }
            Array.Clear(_normalCount, 0, Count);
            float progress = (step + 1f) / SubstepsUsed;
            Positions[0] = oldA + (a - oldA) * progress;
            Positions[Count - 1] = oldB + (b - oldB) * progress;
            ResolveAll(world, settings.SegmentCollision, 4);
            EnsureSafeMotion(world, settings.SegmentCollision);
            world.FreezeMotion();
            for (int pass = 0; pass < iterations; pass++)
            {
                Array.Copy(Positions, _motionStart, Count);
                CollectContacts(world, settings.SegmentCollision);
                SolveDistance(rest, alpha);
                ResolveAll(world, settings.SegmentCollision, 3);
                EnsureSafeMotion(world, settings.SegmentCollision);
            }
            // 最终接触重新按几何间隙收集，不依赖本轮是否实际钻入实体。
            CollectContacts(world, settings.SegmentCollision);
            for (int i = 1; i < Count - 1; i++)
            {
                var v = (Positions[i] - _substepStart[i]) / dt;
                for (int n = 0; n < _normalCount[i]; n++)
                {
                    var normal = _normals[i * MaxNormals + n];
                    float vn = Vector2.Dot(v, normal);
                    if (vn < 0f) v -= normal * vn;
                    var tangent = v - normal * Vector2.Dot(v, normal);
                    v -= tangent * (1f - friction);
                }
                if (_contact[i] && v.sqrMagnitude < 0.000225f) v = Vector2.zero;
                _velocity[i] = v;
            }
        }
        AnchorError = Math.Max((Positions[0] - a).magnitude, (Positions[Count - 1] - b).magnitude);
        Rebuild();
        for (int i = 0; i < Count - 1; i++) MaximumStretch += Math.Max(0f, Vector2.Distance(Positions[i], Positions[i + 1]) - rest);
        MaximumPenetration = Penetration(world, settings.SegmentCollision);
        CertifyRendering(world);
        UpdateSleep(world, requestedA, requestedB, paidOutLength, settings);
        FinishTiming(start);
    }

    private long Stamp() => _profiling ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
    private void FinishTiming(long start) { if (_profiling) StepMilliseconds = (System.Diagnostics.Stopwatch.GetTimestamp() - start) * 1000.0 / System.Diagnostics.Stopwatch.Frequency; }
    private void InvalidateQueries() { foreach (var cache in _pairCaches) cache.Valid = false; }
    private void ResetHistory()
    {
        IsSleeping = _renderCertified = false;
        _quietFrames = 0;
        _lastWorld = null;
        Array.Clear(_normalCount, 0, Count);
        foreach (var cache in _pairCaches) { cache.Valid = false; cache.Witnesses.Clear(); }
    }
    private static bool SameSettings(RopeSolverSettings a, RopeSolverSettings b) =>
        a.Gravity == b.Gravity && a.Damping == b.Damping && a.Friction == b.Friction && a.Radius == b.Radius
        && a.Compliance == b.Compliance && a.Substeps == b.Substeps && a.Iterations == b.Iterations
        && a.SegmentCollision == b.SegmentCollision && a.EnableOptimizations == b.EnableOptimizations;
    private bool TrySleep(IRopeCollisionWorld world, Vector2 a, Vector2 b, float length, RopeSolverSettings settings)
    {
        if (!_optimized || _initial || _quietFrames < 40 || !ReferenceEquals(world, _lastWorld)
            || world is not IRopeWorldState state || state.HasDynamicColliders
            || (a - _sleepA).sqrMagnitude != 0f || (b - _sleepB).sqrMagnitude != 0f
            || length != _sleepLength || !SameSettings(settings, _sleepSettings)) return false;
        // 休眠也查询整条链的占用区域，让世界验证实际地形变化；不是仅相信旧版本号。
        var min = Positions[0]; var max = min;
        foreach (var p in Positions) { min = Vector2.Min(min, p); max = Vector2.Max(max, p); }
        var margin = new Vector2(Radius + RenderPadding, Radius + RenderPadding);
        _queryScratch.Clear();
        WorldQueries++;
        world.Query(min - margin, max + margin, _queryScratch);
        if (state.GeometryVersion != _sleepVersion || state.HasDynamicColliders) { _quietFrames = 0; return false; }
        float rest = Math.Max(0.05f, Math.Max(0f, length) / (Count - 1));
        for (int i = 0; i < Count - 1; i++)
        {
            MaximumStretch += Math.Max(0f, Vector2.Distance(Positions[i], Positions[i + 1]) - rest);
            _renderSweepClearance[i] = _renderFinalClearance[i];
        }
        IsSleeping = true;
        MaximumPenetration = _sleepPenetration;
        return true;
    }
    private void UpdateSleep(IRopeCollisionWorld world, Vector2 a, Vector2 b, float length, RopeSolverSettings settings)
    {
        bool quiet = _optimized && world is IRopeWorldState state && !state.HasDynamicColliders
            && CollisionFallbacks == 0 && MaximumPenetration < 0.002f && MaximumStretch < 0.15f && AnchorError < 0.001f;
        for (int i = 1; quiet && i < Count - 1; i++)
        {
            quiet = (Positions[i] - _framePrev[i]).sqrMagnitude < 0.000004f && _velocity[i].sqrMagnitude < 0.000225f;
            // 微小重力下的自由坠落不能被误判静止；首版仅允许有实际承重接触的节点休眠。
            if (settings.Gravity > 0f && FeasibleDirection(i, new Vector2(0f, -1f)).sqrMagnitude > 0.000001f) quiet = false;
        }
        if (!ReferenceEquals(_lastWorld, world) || (a - _sleepA).sqrMagnitude != 0f || (b - _sleepB).sqrMagnitude != 0f
            || length != _sleepLength || !SameSettings(settings, _sleepSettings)) quiet = false;
        _quietFrames = quiet ? Math.Min(40, _quietFrames + 1) : 0;
        _lastWorld = world; _sleepA = a; _sleepB = b; _sleepLength = length; _sleepSettings = settings;
        _sleepVersion = (world as IRopeWorldState)?.GeometryVersion ?? -1;
        _sleepPenetration = MaximumPenetration;
    }

    private Vector2 ProjectAnchor(IRopeCollisionWorld world, Vector2 target, Vector2 previous)
    {
        long start = Stamp();
        for (int pass = 0; pass < 8; pass++)
        {
            Query(world, target, target, previous, previous);
            bool changed = false;
            foreach (var collider in _candidates)
            {
                // 连接对象已在适配层排除。平台下面的锚点不向上硬推。
                ContactTests++;
                if (!RopeCollisionGeometry.Contact(target, target, previous, previous, collider, Radius, out var contact) || contact.Depth <= 0f) continue;
                target += contact.Normal * (contact.Depth + 0.001f);
                changed = true;
            }
            if (!changed) break;
        }
        if (_profiling) _collisionTicks += System.Diagnostics.Stopwatch.GetTimestamp() - start;
        return target;
    }

    private void SolveDistance(float rest, float alpha)
    {
        long start = Stamp();
        // 同一组 XPBD 最大段长约束的联合线性化：J W J^T 是三对角矩阵。
        // O(n) 消去传播长绳张力，避免逐段 GS 的低频误差依赖大量迭代才能收敛。
        for (int i = 0; i < Count - 1; i++)
        {
            var delta = Positions[i + 1] - Positions[i];
            float length = delta.magnitude;
            _directions[i] = length > 0.0001f ? delta / length : Vector2.zero;
            _residual[i] = length - rest - alpha * _lambda[i];
        }
        Array.Clear(_projection, 0, Count);
        BuildDistanceMatrix(alpha);
        SolveActiveDistances();
        BuildNodeCorrections();
        // 用预计的总节点修正选择活动接触边界，而非把每根段的梯度各自截断。
        for (int i = 1; i < Count - 1; i++)
        {
            var direction = _nodeCorrection[i];
            if (Admissible(i, direction)) continue;
            var feasible = FeasibleDirection(i, direction);
            if (feasible.sqrMagnitude <= 0.0000000001f) _projection[i] = 2;
            else { _projection[i] = 1; _tangent[i] = feasible.normalized; }
        }
        BuildDistanceMatrix(alpha);
        SolveActiveDistances();
        BuildNodeCorrections();
        for (int i = 1; i < Count - 1; i++)
            Positions[i] += FeasibleDirection(i, ProjectDistanceDirection(i, _nodeCorrection[i]));
        for (int i = 0; i < Count - 1; i++) _lambda[i] = Math.Max(0f, _lambda[i] + _solution[i]);
        if (_profiling) _distanceTicks += System.Diagnostics.Stopwatch.GetTimestamp() - start;
    }

    private Vector2 ProjectDistanceDirection(int node, Vector2 direction)
    {
        if (node == 0 || node == Count - 1 || _projection[node] == 2) return Vector2.zero;
        return _projection[node] == 1 ? _tangent[node] * Vector2.Dot(_tangent[node], direction) : direction;
    }

    private void BuildDistanceMatrix(float alpha)
    {
        for (int i = 0; i < Count - 1; i++)
        {
            var direction = _directions[i];
            _diagonal[i] = Math.Max(0.000001f, alpha + Vector2.Dot(direction,
                ProjectDistanceDirection(i, direction) + ProjectDistanceDirection(i + 1, direction)));
            _offDiagonal[i] = i < Count - 2
                ? -Vector2.Dot(direction, ProjectDistanceDirection(i + 1, _directions[i + 1])) : 0f;
        }
    }

    private void BuildNodeCorrections()
    {
        Array.Clear(_nodeCorrection, 0, Count);
        for (int i = 0; i < Count - 1; i++)
        {
            var correction = _directions[i] * _solution[i];
            _nodeCorrection[i] += correction;
            _nodeCorrection[i + 1] -= correction;
        }
    }

    private void SolveActiveDistances()
    {
        int count = Count - 1;
        for (int i = 0; i < count; i++) _active[i] = _residual[i] > 0f || _lambda[i] > 0f;
        // 非负拉伸乘子的活动集；松段不产生人工撑开的力。
        for (int pass = 0; pass < 8; pass++)
        {
            for (int i = 0; i < count; i++)
            {
                _workDiagonal[i] = _active[i] ? _diagonal[i] : 1f;
                _workRhs[i] = _active[i] ? _residual[i] : -_lambda[i];
                if (!_active[i]) continue;
                if (i > 0 && !_active[i - 1]) _workRhs[i] += _offDiagonal[i - 1] * _lambda[i - 1];
                if (i + 1 < count && !_active[i + 1]) _workRhs[i] += _offDiagonal[i] * _lambda[i + 1];
            }
            for (int i = 1; i < count; i++)
            {
                if (!_active[i] || !_active[i - 1]) continue;
                float factor = _offDiagonal[i - 1] / _workDiagonal[i - 1];
                _workDiagonal[i] = Math.Max(0.000001f, _workDiagonal[i] - factor * _offDiagonal[i - 1]);
                _workRhs[i] -= factor * _workRhs[i - 1];
            }
            for (int i = count - 1; i >= 0; i--)
            {
                float rhs = _workRhs[i];
                if (i + 1 < count && _active[i] && _active[i + 1]) rhs -= _offDiagonal[i] * _solution[i + 1];
                _solution[i] = rhs / _workDiagonal[i];
            }
            bool changed = false;
            for (int i = 0; i < count; i++)
            {
                if (_active[i] && _lambda[i] + _solution[i] < -0.00001f)
                { _active[i] = false; changed = true; }
                else if (!_active[i])
                {
                    float residual = _residual[i] - _diagonal[i] * _solution[i];
                    if (i > 0) residual -= _offDiagonal[i - 1] * _solution[i - 1];
                    if (i + 1 < count) residual -= _offDiagonal[i] * _solution[i + 1];
                    if (residual > 0.00001f) { _active[i] = true; changed = true; }
                }
            }
            if (!changed) break;
        }
        for (int i = 0; i < count; i++) _solution[i] = Math.Max(-_lambda[i], _solution[i]);
    }

    private Vector2 FeasibleDirection(int i, Vector2 direction)
    {
        if (_normalCount[i] == 0) return direction;
        if (Admissible(i, direction)) return direction;
        // 二维半平面交的最近点只能在原向量、某条边界或锥顶；不反复依序投影法向。
        var best = Vector2.zero;
        float error = direction.sqrMagnitude;
        for (int k = 0; k < _normalCount[i]; k++)
        {
            var normal = _normals[i * MaxNormals + k];
            var candidate = direction - normal * Vector2.Dot(direction, normal);
            float distance = (candidate - direction).sqrMagnitude;
            if (distance < error && Admissible(i, candidate)) { best = candidate; error = distance; }
        }
        return best;
    }

    private bool Admissible(int i, Vector2 direction)
    {
        for (int k = 0; k < _normalCount[i]; k++)
            if (Vector2.Dot(direction, _normals[i * MaxNormals + k]) < -0.000001f) return false;
        return true;
    }

    private int PairIndex(int i, int j) => i == j ? i : Count + i;
    private void Query(IRopeCollisionWorld world, Vector2 a, Vector2 b, Vector2 oldA, Vector2 oldB, int pair = -1, float extra = 0f)
    {
        float margin = Radius + RopeCollisionGeometry.ContactTolerance + extra;
        var extent = new Vector2(margin, margin);
        var min = Vector2.Min(Vector2.Min(a, b), Vector2.Min(oldA, oldB)) - extent;
        var max = Vector2.Max(Vector2.Max(a, b), Vector2.Max(oldA, oldB)) + extent;
        if (_optimized && pair >= 0)
        {
            var cache = _pairCaches[pair];
            if (cache.Valid && min.x >= cache.Min.x && min.y >= cache.Min.y && max.x <= cache.Max.x && max.y <= cache.Max.y)
            { QueryCacheHits++; _candidates = cache.Candidates; return; }
            var pad = new Vector2(CachePadding, CachePadding);
            cache.Min = min - pad; cache.Max = max + pad;
            cache.Candidates.Clear();
            WorldQueries++;
            world.Query(cache.Min, cache.Max, cache.Candidates);
            cache.Valid = true;
            // 对已离开很远的特征做有界清理，避免地形改造/换障碍造成引用无限保活。
            if (cache.Witnesses.Count > cache.Candidates.Count + 16) cache.Witnesses.Clear();
            _candidates = cache.Candidates;
        }
        else
        {
            _candidates = _uncachedCandidates;
            _candidates.Clear();
            WorldQueries++;
            world.Query(min, max, _candidates);
        }
    }

    private bool PlaneClear(int pair, RopeCollider collider, Vector2 oldA, Vector2 oldB, Vector2 a, Vector2 b, float shell)
    {
        if (!_optimized) return false;
        if (!RopeCollisionGeometry.Allowed(collider, oldA, oldB, Radius)) return true;
        var cache = _pairCaches[pair];
        var relative = collider.CircleRadius > 0f ? collider.Center - collider.PreviousCenter : Vector2.zero;
        var previousA = oldA + relative; var previousB = oldB + relative;
        if (!cache.Witnesses.TryGetValue(collider, out var normal) || normal.sqrMagnitude < 0.5f)
        {
            float distance = RopeCollisionGeometry.Distance(previousA, previousB, collider, out _, out var q, out var surface);
            if (distance < RopeCollisionGeometry.Epsilon) return false;
            normal = (q - surface).normalized;
            cache.Witnesses[collider] = normal;
        }
        if (PlaneSeparation(collider, normal, previousA, previousB, a, b) >= shell)
        { PlaneCertificates++; return true; }
        if (collider.CircleRadius > 0f) return false;
        // 最近点相减的法向在长平面上会因浮点消去而略微倾斜；支撑距离随后
        // 被整块地形的宽度放大，安全贴地滑动也无法获证。改用真实边法向重新证明，
        // 不修正物理位置、不放宽半径，也不因为低速而跳过碰撞。
        for (int i = 0; i < collider.Vertices.Length; i++)
        {
            var edge = collider.Vertices[(i + 1) % collider.Vertices.Length] - collider.Vertices[i];
            if (edge.sqrMagnitude < RopeCollisionGeometry.Epsilon * RopeCollisionGeometry.Epsilon) continue;
            normal = new Vector2(edge.y, -edge.x).normalized;
            if (PlaneSeparation(collider, normal, previousA, previousB, a, b) < shell) continue;
            cache.Witnesses[collider] = normal;
            PlaneCertificates++;
            return true;
        }
        // 四端点位于同一支撑半平面 => 整个线性扫掠凸包也在其中，严格证明无碰撞。
        // 任一证明失败仍运行原完整胶囊/时间扫掠，不用低速阈值猜安全。
        return false;
    }

    private static double PlaneSeparation(RopeCollider collider, Vector2 normal,
        Vector2 oldA, Vector2 oldB, Vector2 a, Vector2 b)
    {
        // 以形状局部原点做双精度投影，避免大世界坐标相减损失贴面的微小净空。
        // 法向的单位长度也纳入支撑半径，证书不依赖 normalized 恰好返回单位向量。
        var origin = collider.CircleRadius > 0f ? collider.Center : collider.Vertices[0];
        double nx = normal.x, ny = normal.y;
        double norm = Math.Sqrt(nx * nx + ny * ny);
        double support = collider.CircleRadius > 0f ? collider.CircleRadius * norm : double.MinValue;
        if (collider.CircleRadius <= 0f)
            foreach (var vertex in collider.Vertices)
                support = Math.Max(support, ((double)vertex.x - origin.x) * nx + ((double)vertex.y - origin.y) * ny);
        double minimum = Math.Min(
            Math.Min(((double)oldA.x - origin.x) * nx + ((double)oldA.y - origin.y) * ny,
                     ((double)oldB.x - origin.x) * nx + ((double)oldB.y - origin.y) * ny),
            Math.Min(((double)a.x - origin.x) * nx + ((double)a.y - origin.y) * ny,
                     ((double)b.x - origin.x) * nx + ((double)b.y - origin.y) * ny));
        return norm > 0.0 ? (minimum - support) / norm : double.NegativeInfinity;
    }

    private void ResolveAll(IRopeCollisionWorld world, bool segments, int passes)
    {
        long start = Stamp();
        for (int pass = 0; pass < passes; pass++)
        {
            bool corrected = false;
            for (int i = 1; i < Count - 1; i++) corrected |= ResolvePair(world, i, i);
            if (segments)
                for (int k = 0; k < Count - 1; k++)
                {
                    int i = (pass & 1) == 0 ? k : Count - 2 - k;
                    corrected |= ResolvePair(world, i, i + 1);
                }
            if (!corrected) break;
        }
        if (_profiling) _collisionTicks += System.Diagnostics.Stopwatch.GetTimestamp() - start;
    }

    private bool ResolvePair(IRopeCollisionWorld world, int i, int j)
    {
        int pair = PairIndex(i, j);
        Query(world, Positions[i], Positions[j], _motionStart[i], _motionStart[j], pair);
        bool corrected = false;
        foreach (var collider in _candidates)
        {
            if (PlaneClear(pair, collider, _motionStart[i], _motionStart[j], Positions[i], Positions[j], Radius + RopeCollisionGeometry.ContactTolerance)) continue;
            ContactTests++;
            bool hit = RopeCollisionGeometry.Contact(Positions[i], Positions[j], _motionStart[i], _motionStart[j], collider, Radius, out var contact);
            if (hit && _optimized) _pairCaches[pair].Witnesses[collider] = contact.Normal;
            // 已有支撑半平面能证明整段运动安全时，复用接触而不重新二分首次撞击。
            bool separated = PlaneClear(pair, collider, _motionStart[i], _motionStart[j], Positions[i], Positions[j], Radius - RopeCollisionGeometry.Epsilon);
            if (!separated) SweepTests++;
            if (!separated && RopeCollisionGeometry.Sweep(_motionStart[i], _motionStart[j], Positions[i], Positions[j], collider, Radius, out _, out var swept))
            {
                contact = swept;
                var q = Positions[i] + (Positions[j] - Positions[i]) * contact.T;
                contact.Depth = Radius - Vector2.Dot(q - contact.Surface, contact.Normal);
                hit = true;
            }
            if (!hit || contact.Depth <= 0.00001f) continue;
            float w0 = i == 0 || i == Count - 1 ? 0f : 1f;
            float w1 = j == 0 || j == Count - 1 || i == j ? 0f : 1f;
            float t = i == j ? 0f : contact.T;
            float u = 1f - t;
            float denominator = w0 * u * u + w1 * t * t;
            if (denominator < 0.000001f) continue;
            var correction = contact.Normal * ((contact.Depth + 0.001f) / denominator);
            Positions[i] += correction * (w0 * u);
            if (i != j) Positions[j] += correction * (w1 * t);
            corrected = true;
        }
        return corrected;
    }

    private bool MotionSafe(IRopeCollisionWorld world, bool segments, float fraction)
    {
        int pairs = segments ? Count - 1 : Count;
        for (int i = 0; i < pairs; i++)
        {
            int j = segments ? i + 1 : i;
            var a = _motionStart[i] + (Positions[i] - _motionStart[i]) * fraction;
            var b = _motionStart[j] + (Positions[j] - _motionStart[j]) * fraction;
            int pair = PairIndex(i, j);
            Query(world, a, b, _motionStart[i], _motionStart[j], pair);
            foreach (var collider in _candidates)
            {
                if (PlaneClear(pair, collider, _motionStart[i], _motionStart[j], a, b, Radius - RopeCollisionGeometry.Epsilon)) continue;
                SweepTests++;
                if (RopeCollisionGeometry.SweepBlocked(_motionStart[i], _motionStart[j], a, b, collider, Radius)) return false;
            }
        }
        return true;
    }

    private void EnsureSafeMotion(IRopeCollisionWorld world, bool segments)
    {
        long start = Stamp();
        if (MotionSafe(world, segments, 1f)) { if (_profiling) _collisionTicks += System.Diagnostics.Stopwatch.GetTimestamp() - start; return; }
        // 有限次局部接触投影尚未收敛时，只接受整个链的安全运动前缀。
        // 极端不可行的运动可能让物理锚点暂时落后，AnchorError会显式暴露，绝不强钉穿墙。
        if (!MotionSafe(world, segments, 0f)) { if (_profiling) _collisionTicks += System.Diagnostics.Stopwatch.GetTimestamp() - start; return; }
        float lo = 0f, hi = 1f;
        for (int k = 0; k < 14; k++)
        {
            float middle = (lo + hi) * 0.5f;
            if (MotionSafe(world, segments, middle)) lo = middle;
            else hi = middle;
        }
        for (int i = 0; i < Count; i++) Positions[i] = _motionStart[i] + (Positions[i] - _motionStart[i]) * lo;
        CollisionFallbacks++;
        if (_profiling) _collisionTicks += System.Diagnostics.Stopwatch.GetTimestamp() - start;
    }

    private void AddNormal(int i, Vector2 n)
    {
        if (i <= 0 || i >= Count - 1) return;
        _contact[i] = true;
        for (int k = 0; k < _normalCount[i]; k++) if (Vector2.Dot(_normals[i * MaxNormals + k], n) > 0.995f) return;
        if (_normalCount[i] < MaxNormals) _normals[i * MaxNormals + _normalCount[i]++] = n;
    }

    private void CollectContacts(IRopeCollisionWorld world, bool segments)
    {
        long start = Stamp();
        Array.Clear(_normalCount, 0, Count);
        Array.Clear(_contact, 0, Count);
        int pairs = segments ? Count - 1 : Count;
        for (int i = 0; i < pairs; i++)
        {
            int j = segments ? i + 1 : i;
            int pair = PairIndex(i, j);
            Query(world, Positions[i], Positions[j], _substepStart[i], _substepStart[j], pair);
            foreach (var collider in _candidates)
            {
                if (PlaneClear(pair, collider, _substepStart[i], _substepStart[j], Positions[i], Positions[j], Radius + RopeCollisionGeometry.ContactTolerance)) continue;
                ContactTests++;
                if (RopeCollisionGeometry.Contact(Positions[i], Positions[j], _substepStart[i], _substepStart[j], collider, Radius, out var c))
                {
                    AddNormal(i, c.Normal); AddNormal(j, c.Normal);
                    if (_optimized) _pairCaches[pair].Witnesses[collider] = c.Normal;
                }
            }
        }
        if (_profiling) _collisionTicks += System.Diagnostics.Stopwatch.GetTimestamp() - start;
    }

    private float Penetration(IRopeCollisionWorld world, bool segments)
    {
        long start = Stamp();
        float depth = 0f;
        int pairs = segments ? Count - 1 : Count;
        for (int i = 0; i < pairs; i++)
        {
            int j = segments ? i + 1 : i;
            int pair = PairIndex(i, j);
            Query(world, Positions[i], Positions[j], _substepStart[i], _substepStart[j], pair);
            foreach (var collider in _candidates)
            {
                if (PlaneClear(pair, collider, _substepStart[i], _substepStart[j], Positions[i], Positions[j], Radius + RopeCollisionGeometry.ContactTolerance)) continue;
                ContactTests++;
                if (RopeCollisionGeometry.Contact(Positions[i], Positions[j], _substepStart[i], _substepStart[j], collider, Radius, out var c)) depth = Math.Max(depth, c.Depth);
            }
        }
        if (_profiling) _collisionTicks += System.Diagnostics.Stopwatch.GetTimestamp() - start;
        return depth;
    }

    private void CertifyRendering(IRopeCollisionWorld world)
    {
        long start = Stamp();
        for (int i = 0; i < Count - 1; i++)
        {
            Query(world, Positions[i], Positions[i + 1], _framePrev[i], _framePrev[i + 1], Count + i, RenderPadding);
            float final = RenderPadding, swept = RenderPadding;
            foreach (var collider in _candidates)
            {
                if (!RopeCollisionGeometry.Allowed(collider, _framePrev[i], _framePrev[i + 1], Radius)) continue;
                final = Math.Min(final, RopeCollisionGeometry.Distance(Positions[i], Positions[i + 1], collider, out _, out _, out _));
                // 动态障碍的绘制相位由游戏本体决定，不用当前圆心声称整帧时间插值安全。
                if (collider.CircleRadius > 0f) swept = 0f;
                else swept = Math.Min(swept, RopeCollisionGeometry.HullDistance(_framePrev[i], _framePrev[i + 1], Positions[i], Positions[i + 1], collider));
            }
            _renderFinalClearance[i] = Math.Max(0f, final);
            _renderSweepClearance[i] = Math.Max(0f, swept);
        }
        _renderCertified = true;
        RenderPreparationMilliseconds = _profiling ? (System.Diagnostics.Stopwatch.GetTimestamp() - start) * 1000.0 / System.Diagnostics.Stopwatch.Frequency : 0.0;
    }

    /// <summary>
    /// 绘制只消费本 tick 预先计算的净空，不在渲染帧重复查地形。
    /// Bezier 控制点限制在安全原段的净空胶囊中，凸包性质保证中间曲线不抄墙角。
    /// 时间插值需要所有段的整帧扫掠凸包有足够净空，否则整条链一致回退当前状态。
    /// </summary>
    internal int BuildRenderPath(Vector2[] output, int subdivisions, float timeStacker, float halfWidth)
    {
        subdivisions = Math.Max(1, Math.Min(8, subdivisions));
        int required = (Count - 1) * subdivisions + 1;
        if (output == null || output.Length < required) throw new ArgumentException("绘制路径缓冲不足", nameof(output));
        halfWidth = Math.Max(0f, Math.Min(Radius, halfWidth));
        float time = float.IsNaN(timeStacker) ? 1f : RopeCollisionGeometry.Clamp01(timeStacker);
        bool interpolate = _renderCertified;
        for (int i = 0; interpolate && i < Count - 1; i++)
            if (_renderSweepClearance[i] < halfWidth + 0.001f) interpolate = false;
        for (int i = 0; i < Count; i++) _renderNodes[i] = interpolate ? _framePrev[i] + (Positions[i] - _framePrev[i]) * time : Positions[i];
        int at = 0;
        output[at++] = _renderNodes[0];
        for (int i = 0; i < Count - 1; i++)
        {
            var a = _renderNodes[i]; var b = _renderNodes[i + 1];
            var previous = _renderNodes[Math.Max(0, i - 1)];
            var next = _renderNodes[Math.Min(Count - 1, i + 2)];
            float clearance = !_renderCertified ? 0f : interpolate ? _renderSweepClearance[i] : _renderFinalClearance[i];
            float budget = Math.Max(0f, Math.Min(RenderPadding, clearance - halfWidth - 0.001f));
            var c1 = ClampControl(a + (b - previous) / 6f, a, b, budget);
            var c2 = ClampControl(b - (next - a) / 6f, a, b, budget);
            for (int k = 1; k <= subdivisions; k++)
            {
                float t = k / (float)subdivisions, u = 1f - t;
                output[at++] = k == subdivisions ? b : a * (u * u * u) + c1 * (3f * u * u * t) + c2 * (3f * u * t * t) + b * (t * t * t);
            }
        }
        return at;
    }

    private static Vector2 ClampControl(Vector2 control, Vector2 a, Vector2 b, float budget)
    {
        var closest = RopeCollisionGeometry.Closest(control, a, b, out _);
        var offset = control - closest;
        return offset.sqrMagnitude <= budget * budget ? control : closest + offset.normalized * budget;
    }

    internal Vector2 RenderNode(int i, float timeStacker, float halfWidth)
    {
        i = Math.Max(0, Math.Min(Count - 1, i));
        if (!_renderCertified) return Positions[i];
        for (int k = 0; k < Count - 1; k++) if (_renderSweepClearance[k] < Math.Max(0f, Math.Min(Radius, halfWidth)) + 0.001f) return Positions[i];
        float t = float.IsNaN(timeStacker) ? 1f : RopeCollisionGeometry.Clamp01(timeStacker);
        return _framePrev[i] + (Positions[i] - _framePrev[i]) * t;
    }

    private void Rebuild()
    {
        _polyline.Clear();
        Length = 0f;
        for (int i = 0; i < Count; i++)
        {
            _polyline.Add(Positions[i]);
            if (i > 0) Length += Vector2.Distance(Positions[i - 1], Positions[i]);
        }
    }
}
