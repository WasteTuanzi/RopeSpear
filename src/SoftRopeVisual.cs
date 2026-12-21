using System;
using System.Collections.Generic;
using UnityEngine;

namespace Tuanzi.RopeSpear;

/// <summary>
/// 固定墙顶点绳路门面。只有地形外轮廓顶点能成为本地拐点；不积分旧粒子链，
/// 不用碰撞接触点或临时交点作绕点。独立分段外观运动不写回权威路线。
/// 回放与本地认证分开，绘制保留所有角。
/// </summary>
public sealed class SoftRopeVisual
{
    private readonly RopeRouteCore _core = new();
    private RoomRopeCollisionWorld? _world;
    // 与权威查询实例分开，二级外观不能改变它的flags/版本/生物碰撞状态。
    private RoomRopeCollisionWorld? _secondaryWorld;
    private readonly RopeSecondaryVisual _secondary = new();
    internal long CachedTerrainVersion => _world?.CachedTerrainVersion ?? -1;
    internal bool SuppressRendering { get; set; }
    public int SecondaryPointCount => _secondary.Count;
    public float SecondaryLength => _secondary.Length;
    public int SecondaryColliderTests => _secondary.ColliderTests;
    public int SecondaryWorldQueries => _secondary.WorldQueries;
    public int SecondaryReservedQueryCells => _secondary.ReservedRoomQueryCells;
    public int SecondaryFallbacks => _secondary.Fallbacks;
    public int SecondarySleepingSpans => _secondary.SleepingSpans;
    public double SecondaryStepMilliseconds => _secondary.StepMilliseconds;
    public string SecondaryFailure => _secondary.Failure;
    public string SecondaryReason => _secondary.Reason;
    private bool _secondaryHidden;
    private bool _replay;
    // 前置认证只更新权威路线；旧外观必须等待本 tick 最终端点提交后才能显示。
    private bool _secondaryPending;
    private int _profileFrames, _profileSleeping, _profileGC0;
    private double _profileStep, _profilePeak, _profileWorld;
    private long _profileQueries, _profileTests, _profileCorners;
    private long _profileBuildStart, _profileTileStart;
    private double _profileSecondary;
    private long _profileSecondaryQueries, _profileSecondaryTests, _profileSecondaryFallbacks;

    public SoftRopeVisual(int segments) { }
    public int Count => _core.Count;
    public float Length => _core.Length;
    public IReadOnlyList<Vector2> Polyline => _core.Path;
    public float CollisionRadius => _core.Radius;
    public bool IsValid => !_replay && _core.IsValid;
    public bool CanDraw => _replay || _core.IsValid;
    public bool IsReplay => _replay;
    public bool IsSleeping => !_replay && _core.IsSleeping;
    public string RouteFailure => _core.Failure.ToString();
    public int WorldQueries => _core.WorldQueries;
    public int ColliderTests => _core.ColliderTests;
    public int Tightenings => _core.Tightenings;
    public double StepMilliseconds => _core.StepMilliseconds;
    public double WorldPreparationMilliseconds { get; private set; }
    public long TerrainShapeBuilds => _world?.TileBuilds ?? 0;
    public long TerrainTileChecks => _world?.TileChecks ?? 0;
    public double LastDrawMilliseconds { get; internal set; }

    [Obsolete("固定顶点模式不测量粒子穿透；请检查IsValid和RouteFailure")]
    public float MaximumPenetration => float.NaN;
    [Obsolete("固定顶点模式没有粒子伸长残差")]
    public float MaximumStretch => float.NaN;
    [Obsolete("旧粒子统计已弃用；外观降级请检查SecondaryFallbacks")]
    public int CollisionFallbacks => 0;
    [Obsolete("固定顶点模式不积分子步")]
    public int SubstepsUsed => 0;
    [Obsolete("认证路线使用真实端点")]
    public float AnchorError => IsValid ? 0f : float.NaN;
    [Obsolete("固定顶点模式不使用粒子候选缓存计数")]
    public int QueryCacheHits => 0;
    [Obsolete("请使用ColliderTests")]
    public int ContactTests => ColliderTests;
    [Obsolete("固定顶点模式没有粒子扫掠")]
    public int SweepTests => 0;
    [Obsolete("固定顶点模式没有粒子分离面")]
    public int PlaneCertificates => 0;
    [Obsolete("请使用StepMilliseconds")]
    public double CollisionMilliseconds => double.NaN;
    [Obsolete("固定顶点模式不求解粒子约束")]
    public double DistanceMilliseconds => double.NaN;
    [Obsolete("旧统计已弃用；外观准备耗时请使用SecondaryStepMilliseconds")]
    public double RenderPreparationMilliseconds => 0d;

    private int Clamp(int i) => Math.Max(0, Math.Min(Count - 1, i));
    public Vector2 Point(int i) => _core.Path[Clamp(i)];
    public Vector2 Interpolated(int i, float timeStacker) => Point(i);

    /// <summary>返回这个拐点对应的原始墙顶点，而不是线宽外扩后的绘制坐标。</summary>
    public bool TryGetWallVertex(int i, out Vector2 vertex)
    {
        if (!IsValid) { vertex = Vector2.zero; return false; }
        return _core.TryGetCornerSource(i, out vertex);
    }
    public bool IsRouteNode(int i) => TryGetWallVertex(i, out _);
    // 固定角身份不能由转角大小重新决定；哪怕转角很小，也仍是同一墙顶点。
    public bool IsCorner(int i) => IsRouteNode(i);
    [Obsolete("固定顶点不是粒子碰撞接触，请使用TryGetWallVertex")]
    public bool IsContact(int i) => IsRouteNode(i);

    public void SnapTo(Vector2 a, Vector2 b)
    {
        _core.Reset(a, b);
        _secondary.Clear();
        _secondaryHidden = false;
        _secondaryPending = false;
        SuppressRendering = false;
        _replay = false;
        _profileFrames = 0;
    }
    internal void SetCollisionOwners(PhysicalObject? tip, PhysicalObject? owner, PhysicalObject? attached) { }

    private RopeRouteSettings Prepare(Room room, RopeTetherConfig cfg)
    {
        if (_world == null || _world.Room != room)
        {
            _world = new RoomRopeCollisionWorld(room);
            _profileFrames = 0;
        }
        long start = cfg.EnableProfiling ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
        _world.BeginRouteFrame(cfg);
        WorldPreparationMilliseconds = cfg.EnableProfiling
            ? (System.Diagnostics.Stopwatch.GetTimestamp() - start) * 1000d / System.Diagnostics.Stopwatch.Frequency : 0d;
        return new RopeRouteSettings
        {
            // 外侧位置只由墙顶点、两条外轮廓边及固定净空决定，不读运动接触法线。
            Radius = Math.Max(0.1f, cfg.Thickness) + Math.Max(0f, cfg.WrapPadding),
            MaxNodes = Math.Min(cfg.RouteMaxNodes, Math.Max(0, Math.Min(126, cfg.MaxWrapPoints)) + 2),
            MaxOperations = cfg.RouteMaxOperations,
            MaxColliderTests = cfg.RouteMaxColliderTests,
            FollowTerrainAtEndpoints = cfg.FollowTerrainAtEndpoints,
            EnableProfiling = cfg.EnableProfiling
        };
    }

    internal void CertifyRoute(Room room, Vector2 a, Vector2 b, RopeTetherConfig cfg)
    {
        var settings = Prepare(room, cfg);
        _replay = false;
        _secondaryPending = true;
        _core.Step(_world!, a, b, settings);
    }

    public void Step(Room room, Vector2 a, Vector2 b, float ropeLength, RopeTetherConfig cfg)
    {
        CertifyRoute(room, a, b, cfg);
        if (_core.IsValid && cfg.SecondaryPhysics)
        {
            if (_secondaryWorld == null || _secondaryWorld.Room != room)
                _secondaryWorld = new RoomRopeCollisionWorld(room);
            _secondaryWorld.BeginRouteFrame(cfg);
            _secondary.Step(_secondaryWorld, _core.Path, ropeLength, BaseRenderHalfWidth(cfg), cfg, _core);
        }
        else _secondary.Pause(_core.IsValid ? "Disabled" : "RouteRejected", a, b);
        _secondaryHidden = cfg.SecondaryPhysics && (!_core.IsValid || _secondary.Count < 2);
        _secondaryPending = false;
        RecordPerformance(room, cfg);
    }
    internal bool SetFrozenPositions(Room room, Vector2[] positions, RopeTetherConfig cfg)
    {
        var settings = Prepare(room, cfg);
        _replay = false;
        bool valid = _core.CertifyShape(_world!, positions, settings);
        // 收回的武器仍沿冻结的权威弧长移动；收紧时不另外展开余料或改变冻结轨迹。
        _secondary.Clear();
        _secondaryHidden = false;
        _secondaryPending = false;
        RecordPerformance(room, cfg);
        return valid;
    }
    public void SetPositions(Vector2[] positions)
    {
        _core.SetPath(positions);
        _secondary.Clear();
        _secondaryHidden = false;
        _secondaryPending = false;
        SuppressRendering = false;
        _replay = true;
    }

    private void RecordPerformance(Room room, RopeTetherConfig cfg)
    {
        if (!cfg.EnableProfiling) { _profileFrames = 0; return; }
        if (_profileFrames == 0)
        {
            _profileStep = _profilePeak = _profileWorld = 0;
            _profileQueries = _profileTests = _profileCorners = _profileSleeping = 0;
            _profileGC0 = GC.CollectionCount(0);
            _profileSecondary = 0;
            _profileSecondaryQueries = _profileSecondaryTests = _profileSecondaryFallbacks = 0;
            _profileBuildStart = TerrainShapeBuilds;
            _profileTileStart = TerrainTileChecks;
        }
        _profileFrames++;
        _profileStep += StepMilliseconds;
        _profilePeak = Math.Max(_profilePeak, StepMilliseconds);
        _profileWorld += WorldPreparationMilliseconds;
        _profileQueries += WorldQueries;
        _profileTests += ColliderTests;
        _profileCorners += Tightenings;
        _profileSecondary += SecondaryStepMilliseconds;
        _profileSecondaryQueries += SecondaryWorldQueries;
        _profileSecondaryTests += SecondaryColliderTests;
        _profileSecondaryFallbacks += SecondaryFallbacks;
        if (IsSleeping) _profileSleeping++;
        if (_profileFrames < 200) return;
        RopeRuntime.WriteLog(FormattableString.Invariant(
            $"[rope-perf] mode=geometric route=fixed-wall-vertices room={room.abstractRoom.name} nodes={Count} samples={_profileFrames} sleep={_profileSleeping} step_ms_avg={_profileStep / _profileFrames:F3} step_ms_peak={_profilePeak:F3} world_prepare_ms_avg={_profileWorld / _profileFrames:F3} draw_ms_last={LastDrawMilliseconds:F3} queries_avg={_profileQueries / (double)_profileFrames:F1} collider_tests_avg={_profileTests / (double)_profileFrames:F1} corner_changes_avg={_profileCorners / (double)_profileFrames:F1} terrain_builds_delta={TerrainShapeBuilds - _profileBuildStart} tile_checks_delta={TerrainTileChecks - _profileTileStart} process_gc0_delta={GC.CollectionCount(0) - _profileGC0} secondary_nodes={SecondaryPointCount} secondary_ms_avg={_profileSecondary / _profileFrames:F3} secondary_queries_avg={_profileSecondaryQueries / (double)_profileFrames:F1} secondary_tests_avg={_profileSecondaryTests / (double)_profileFrames:F1} secondary_fallbacks={_profileSecondaryFallbacks} secondary_room_query_cells_reserved_last={SecondaryReservedQueryCells} secondary_sleep_spans={SecondarySleepingSpans} secondary_reason={SecondaryReason} secondary_failure={SecondaryFailure} valid={IsValid} failure={RouteFailure}"));
        _profileFrames = 0;
    }

    // 把线宽决策放在门面，便于同时验证本地认证和纯形状回放。
    private float BaseRenderHalfWidth(RopeTetherConfig cfg)
    {
        float requested = RopeSecondaryVisual.Safe(cfg.Thickness, 1.6f, 0.1f, 100f);
        // 纯形状回放没有本地净空证书，不能用实例默认/历史Radius改变同一回放的线宽。
        return _replay ? requested : Math.Min(requested, CollisionRadius);
    }

    internal float RenderHalfWidth(RopeTetherConfig cfg)
    {
        float requested = BaseRenderHalfWidth(cfg);
        // 第三方可在Update到Draw之间修改公开配置；旧二级链只允许缩细，不能绕过线宽证书。
        return !_replay && _secondary.Count >= 2 ? Math.Min(requested, _secondary.CertifiedHalfWidth) : requested;
    }

    public int CopyRenderPath(Vector2[] output, int subdivisions, float timeStacker, float halfWidth)
    {
        if (!CanDraw) return 0;
        if (output == null || output.Length < Count)
            throw new ArgumentException("绘制缓冲不足，不能截断固定墙角路线", nameof(output));
        for (int i = 0; i < Count; i++) output[i] = Point(i);
        return Count;
    }
    /// <summary>仅用于最终外观绘制。Count/Point/Length/快照仍是原权威路线。</summary>
    public int CopySecondaryRenderPath(Vector2[] output)
    {
        // 前置认证后的提前退出不得伪装为已完成外观：隐藏，不闪回权威直段。
        if (!CanDraw || SuppressRendering || !_replay && (_secondaryPending || _secondaryHidden)) return 0;
        if (!_replay && !_secondaryPending && _secondary.Count >= 2) return _secondary.CopyTo(output);
        return CopyRenderPath(output, 1, 0f, 0f);
    }

    /// <summary>只在 Update 对真实前后完整外观链取得同布局扫掠证书后进行时间插值。</summary>
    public int CopySecondaryRenderPath(Vector2[] output, float timeStacker)
    {
        // 前置认证后的提前退出不得伪装为已完成外观：隐藏，不闪回权威直段。
        if (!CanDraw || SuppressRendering || !_replay && (_secondaryPending || _secondaryHidden)) return 0;
        if (!_replay && !_secondaryPending && _secondary.Count >= 2) return _secondary.CopyTo(output, timeStacker);
        return CopyRenderPath(output, 1, timeStacker, 0f);
    }

    public Vector2[] CapturePositions()
    {
        var result = new Vector2[Count];
        for (int i = 0; i < Count; i++) result[i] = Point(i);
        return result;
    }
    // 超预算必须拒绝连接，不能为满足快照上限删掉墙角。
    internal Vector2[] CaptureSnapshotPositions(bool includeSlack = false)
    {
        if (!CanDraw) return Array.Empty<Vector2>();
        int n = _secondary.Count;
        if (includeSlack && !_replay && !_secondaryPending && !_secondaryHidden && n >= 2 && n <= 128)
        {
            var points = new Vector2[Math.Max(8, n)];
            if (_secondary.CopyTo(points) == n)
            {
                // 短绳重复末点补足协议长度，绝不重采样切掉墙角。
                for (int i = n; i < points.Length; i++) points[i] = points[n - 1];
                return points;
            }
        }
        return _core.CapturePositions();
    }

    public Vector2 PointAt(float t)
    {
        float wanted = Math.Max(0f, Math.Min(1f, t)) * Length;
        float walked = 0f;
        for (int i = 1; i < Count; i++)
        {
            float distance = Vector2.Distance(Point(i - 1), Point(i));
            if (distance > 0.0001f && (walked + distance >= wanted || i == Count - 1))
                return Point(i - 1) + (Point(i) - Point(i - 1)) * Math.Max(0f, Math.Min(1f, (wanted - walked) / distance));
            walked += distance;
        }
        return Point(Count - 1);
    }
    public float[] CumulativeLengths()
    {
        var result = new float[Count];
        for (int i = 1; i < Count; i++) result[i] = result[i - 1] + Vector2.Distance(Point(i - 1), Point(i));
        return result;
    }
    public Vector2 DirectionToTip()
    {
        for (int i = Count - 2; i >= 0; i--)
        {
            var d = Point(Count - 1) - Point(i);
            if (d.sqrMagnitude > 0.0001f) return d.normalized;
        }
        return Vector2.zero;
    }
}
