using System;
using UnityEngine;

namespace Tuanzi.RopeSpear;

/// <summary>
/// 独立于武器类型的绳索状态机。只有本机权威实例施力并维护几何绳路；
/// 远端只回放形状，收回沿冻结的弧长路径逐段裁短。
/// </summary>
public sealed class RopeTether
{
    private readonly RopeTetherConfig _cfg;
    private TerrainRope? _rope;
    private SoftRopeVisual? _visual;
    private BodyChunk? _attachedChunk;
    private PhysicalObject? _attachedObject;
    private Func<Vector2>? _attachedPoint;
    private int _generation;
    internal int Generation => _generation;
    internal long SnapshotRevision;
    // 同Tip更换实例后，旧实例不能再向外发布；显式重新Begin/Register时恢复。
    internal bool RegistrationSuperseded;
    private float _reelProgress = 1f;
    private bool _updating;
    private bool _publishingUpdate;
    private bool _startingReel;
    private bool _released;
    private int _breakTicks;
    private int _lastBreakClock = int.MinValue;
    internal bool StretchBreakDisabled;
    internal bool KeepConnectionOnRouteFailureForced;
    private bool _routeEstablished;
    internal bool PhysicalSpear;
    private int _jamTicks, _jamClock;
    private Vector2 _jamPosition, _jamDirection;
    private Vector2 _ledge, _clearAxis;
    private int _clearTicks;
    internal bool Winching { get; private set; }
    internal Func<bool>? CanCatch { get; set; }
    private float _winchStart;
    private int _settleTicks;

    private bool _retreating;
    private int _lastRetreatClock = int.MinValue;
    internal string LastRetreatFailure { get; private set; } = "None";
    private Vector2[]? _reelPath;
    private Vector2[]? _reelPositions;
    private float[]? _reelLengths;
    private float _reelTotalLength;
    private float _reelRemaining;
    private float _entryFraction = -1f;
    private float _reelPaidOutStart;
    private Vector2 _reelAnchor;

    /// <summary>构造连接容器；须调用 Begin 才开始活动。每个物品只允许一个当前连接。</summary>
    public RopeTether(Room room, PhysicalObject tip, Vector2 origin, RopeTetherConfig? config = null)
    {
        Room = room;
        Tip = tip;
        Origin = origin;
        _cfg = config ?? new RopeTetherConfig();
        State = RopeTetherState.Idle;
        AnchorKind = RopeAnchorKind.None;
        RopeSyncBridge.Register(this);
    }

    /// <summary>当前连接所在房间。</summary>
    public Room Room { get; private set; }
    /// <summary>绳索末端的实体物品。</summary>
    public PhysicalObject Tip { get; }
    /// <summary>当前实例使用的可修改配置。</summary>
    public RopeTetherConfig Config => _cfg;
    /// <summary>当前连接状态。</summary>
    public RopeTetherState State { get; private set; }
    /// <summary>当前附着类型。</summary>
    public RopeAnchorKind AnchorKind { get; private set; }

    /// <summary>发射端同房间坐标。收回期间使用冻结路径的起点。</summary>
    public Vector2 Origin { get; set; }

    /// <summary>绳头的实际连接点，默认是 Tip.firstChunk.pos。</summary>
    public Func<Vector2>? TipAnchor;

    /// <summary>发射端持绳手索引（0/1），用于联机快照；255 代表未知。</summary>
    public byte OwnerHandIndex { get; set; } = 255;
    /// <summary>当前附着点世界坐标。</summary>
    public Vector2 AttachPos { get; private set; }
    /// <summary>已放出的材料长度，单位像素。</summary>
    public float PaidOutLength { get; private set; }
    /// <summary>剩余收回长度比例，1 为尚未收回，0 为完成。</summary>
    public float ReelProgress => _reelProgress;
    /// <summary>当前认证路线的几何弧长，单位像素。</summary>
    public float RopeLength => _routeEstablished || _visual is { IsReplay: true } ? _rope?.Length ?? 0f : 0f;
    /// <summary>当前路线经过的地形拐点数量。</summary>
    public int CornerCount => _rope?.CornerCount ?? 0;
    /// <summary>飞行、附着、拖拽或回收中的连接。</summary>
    public bool IsActive => State is RopeTetherState.Flying or RopeTetherState.Attached
        or RopeTetherState.Reeling or RopeTetherState.Dragging;
    /// <summary>远端回放标志；远端不执行本地绳索受力。</summary>
    public bool IsRemote { get; set; }
    /// <summary>本实例具有模拟权限且不是远端回放。</summary>
    public bool IsLocal => !IsRemote && RopeSyncBridge.IsLocal(Tip);
    /// <summary>可选玩家身体块提供器，用于宿主信息读取。</summary>
    public Func<BodyChunk?>? OwnerBodyChunk { get; set; }
    /// <summary>当前路线和外观读取入口；连接释放后为 null。</summary>
    public SoftRopeVisual? Visual => _visual;
    /// <summary>当前权威地形路线容器。</summary>
    public TerrainRope? Rope => _rope;

    /// <summary>在状态、放线和外力完成后，最终端点采样前更新武器姿态。</summary>
    public Action? BeforeRopeSolve { get; set; }

    internal Action? BeforeStateUpdate { get; set; }
    internal Vector2 ReelDirection { get; private set; }

    /// <summary>附着建立后触发。</summary>
    public event Action<RopeTether>? Attached;
    /// <summary>冻结路线回收开始时触发。</summary>
    public event Action<RopeTether>? ReelStarted;
    /// <summary>连接收回结束并释放后触发；宿主负责实际抓握。</summary>
    public event Action<RopeTether>? Returned;
    /// <summary>拉力超过附着阈值时触发；宿主应恢复武器自由模式。</summary>
    public event Action<RopeTether>? AnchorPulled;
    /// <summary>末端施力事件，单位为本 tick 的速度增量；可用于附加力矩。</summary>
    public event Action<Vector2>? TipForce;

    /// <summary>认证失败通知。RouteSuspended 为 true 时仍连接；旧默认配置仍立即释放。</summary>
    public event Action<RopeTether>? RouteRejected;
    /// <summary>连接断裂并释放后触发。</summary>
    public event Action<RopeTether>? ConnectionBroken;
    /// <summary>路线暂时未认证，连接仍然活动。</summary>
    public bool RouteSuspended { get; private set; }
    /// <summary>连接是否因断绳策略终止。</summary>
    public bool Broken { get; private set; }
    /// <summary>最近一次路线失败原因，None 表示无失败。</summary>
    public string LastRouteFailure { get; private set; } = "None";
    /// <summary>最近一次断绳原因。</summary>
    public string BreakReason { get; private set; } = "None";
    /// <summary>连接终止原因。</summary>
    public string TerminationReason { get; private set; } = "None";
    /// <summary>独立基础 API 的连续超长计数。</summary>
    public int SevereStretchTicks => _breakTicks;

    /// <summary>只认可当前真实端点的本地证书，不使用保留的旧端点或远端回放。</summary>
    public bool HasCurrentRoute
    {
        get
        {
            int generation = _generation;
            var rope = _rope;
            var state = State;
            if (!IsActive || IsRemote || RouteSuspended || RegistrationSuperseded || rope is null || !rope.Visual.IsValid) return false;
            var tip = TipPos();
            return generation == _generation && state == State && ReferenceEquals(rope, _rope)
                && !RegistrationSuperseded && rope.Visual.IsValid && Same(Origin, rope.A) && Same(tip, rope.B)
                && Tip.room == Room && !Tip.slatedForDeletetion;
        }
    }

    private Vector2 TipPos() => TipAnchor?.Invoke() ?? Tip.firstChunk.pos;

    /// <summary>开始新一代连接，使用调用时真实端点。</summary>
    public void Begin(Vector2 origin)
    {
        int generation = ++_generation;
        _released = false;
        Winching = false;
        _winchStart = 0f;
        _settleTicks = 0;
        _jamTicks = 0;
        _jamClock = int.MinValue;
        _clearTicks = 0;
        RouteSuspended = Broken = false;
        BreakReason = TerminationReason = LastRouteFailure = "None";
        _breakTicks = 0;
        _lastBreakClock = int.MinValue;
        State = RopeTetherState.Idle;
        _routeEstablished = false;
        _rope = null;
        _visual = null;
        PaidOutLength = 0f;
        AnchorKind = RopeAnchorKind.None;
        AttachPos = Vector2.zero;
        _attachedChunk = null;
        _attachedObject = null;
        _attachedPoint = null;
        _reelProgress = 1f;
        ClearReelPath();
        RopeSyncBridge.Register(this);
        Origin = origin;
        bool Current() => generation == _generation && !RegistrationSuperseded
            && State == RopeTetherState.Idle && _rope is null && _visual is null;
        // 权限和owner委托可能移动身体或重启连接；真实末端必须在它们返回后采样。
        var owner = OwnerBodyChunk?.Invoke()?.owner;
        if (!Current()) return;
        bool local = IsLocal;
        if (!Current()) return;
        var tip = TipPos();
        if (!Current()) return;
        if (!Finite(origin) || !Finite(Origin) || !Finite(tip) || !ValidMaterial() || Tip.room != Room || Tip.slatedForDeletetion)
        {
            RejectRoute("InvalidInitialization", terminal: true);
            return;
        }
        if (!Same(origin, Origin)) return;
        PaidOutLength = Vector2.Distance(origin, tip);
        if (!Finite(PaidOutLength)) { RejectRoute("NonFinite", terminal: true); return; }
        var rope = new TerrainRope(Room, origin, tip, _cfg, 1f);
        rope.SetCollisionOwners(Tip, owner, _attachedObject);
        _rope = rope;
        _visual = rope.Visual;
        if (local)
        {
            rope.Update(origin, tip, _cfg, PaidOutLength);
            if (generation != _generation || RegistrationSuperseded || State != RopeTetherState.Idle
                || !ReferenceEquals(rope, _rope)) return;
        }
        // 初次认证失败也保留合法连接，但没有证书的容器不能发布、施力或冻结收回。
        State = RopeTetherState.Flying;
        if (local && !rope.Visual.IsValid) { RejectRoute(rope.Visual.RouteFailure); return; }
        _routeEstablished = local;
        // 远端仅创建未绘制容器，等待权威快照，不做初始地形求解。
        PublishState();
    }

    /// <summary>当前端点先认证再施力；姿态更新后重新验收最终矛尾。</summary>
    public void Update(bool eu, bool recallPressed)
    {
        int generation = _generation;
        if (!IsActive || _updating || _publishingUpdate || RegistrationSuperseded) return;
        // 权限与配置委托也是外部代码，必须先锁住更新入口。
        _updating = true;
        try
        {
            if (!IsLocal || generation != _generation || !IsActive || RegistrationSuperseded) return;
            _cfg.RefreshFromOptions?.Invoke(_cfg);
            if (generation != _generation || RegistrationSuperseded || !IsActive) return;
            if (!ValidMaterial() || !Finite(PaidOutLength) || PaidOutLength < 0f
                || Tip.room != Room || Tip.slatedForDeletetion)
            { RejectRoute("InvalidInput", terminal: true); return; }
            BeforeStateUpdate?.Invoke();
            if (generation != _generation || RegistrationSuperseded || !IsActive) return;
            if (PhysicalSpear && recallPressed && State != RopeTetherState.Reeling)
                Winching = true;
            else if (recallPressed && State is RopeTetherState.Attached or RopeTetherState.Dragging)
                StartReel();
            if (generation != _generation || RegistrationSuperseded || !IsActive || _rope is null) return;

            if (State == RopeTetherState.Reeling)
            {
                float paidBeforeStep = PaidOutLength;
                StepReel();
                BeforeRopeSolve?.Invoke();
                if (generation != _generation || RegistrationSuperseded || !IsActive || _rope is null) return;
                var chunk = Tip.firstChunk;
                var position = TipPos();
                if (generation != _generation || RegistrationSuperseded || !IsActive || _rope is null) return;
                var offset = position - chunk.pos;
                var next = _reelAnchor - offset;
                if (!Finite(next)) { RejectRoute("NonFiniteReelAnchor"); return; }
                // 先验收冻结前缀，地形变化/预算失败时不把武器先移进非法位置。
                if (!_rope.SetFrozenPositions(_reelPositions!, _cfg))
                {
                    PaidOutLength = paidBeforeStep;
                    RejectRoute(_rope.Visual.RouteFailure);
                    return;
                }
                var previous = chunk.pos;
                var previousVelocity = chunk.vel;
                var travel = next - previous;
                chunk.HardSetPosition(next);
                chunk.vel = travel.sqrMagnitude > 0.001f
                    ? travel.normalized * _cfg.ReelSpeed : Vector2.zero;
                var b = TipPos();
                if (generation != _generation || RegistrationSuperseded || !IsActive || _rope is null) return;
                // 通常offset补偿精确落到冻结端点；浮点误差/第三方锚点需按真实结果重新验收。
                if (b.x != _reelAnchor.x || b.y != _reelAnchor.y)
                {
                    _reelPositions![_reelPositions.Length - 1] = b;
                    if (!_rope.SetFrozenPositions(_reelPositions, _cfg))
                    {
                        chunk.HardSetPosition(previous);
                        chunk.vel = previousVelocity;
                        PaidOutLength = paidBeforeStep;
                        RejectRoute(_rope.Visual.RouteFailure);
                        return;
                    }
                }
                if (_reelRemaining <= 0f)
                {
                    State = RopeTetherState.Returned;
                    var handler = Returned;
                    int returnedGeneration = _generation;
                    Release();
                    if (_generation == unchecked(returnedGeneration + 1) && State == RopeTetherState.Returned)
                        InvokeGenerationEvent(handler, _generation);
                    return;
                }
            }
            else
            {
                // 本体与发射端已可能移动。先验收当前端点，失效证书不能先施力再在帧尾拒绝。
                if (!SolveCurrentRoute(generation)) return;
                if (PhysicalSpear && Winching)
                {
                    if (State != RopeTetherState.Dragging)
                    {
                        // 脱离原生插入模式会改变矛的旋转中心，必须重新检查尾端。
                        if (State == RopeTetherState.Flying) State = RopeTetherState.Attached;
                        InvokeGenerationEvent(AnchorPulled, generation);
                        if (generation != _generation || !IsActive || RegistrationSuperseded) return;
                        DetachAnchor();
                        if (generation != _generation || State != RopeTetherState.Dragging || !SolveCurrentRoute(generation)) return;
                    }
                    if (_winchStart == 0f) _winchStart = Mathf.Max(1f, PaidOutLength);
                    PaidOutLength = Mathf.Max(0f, PaidOutLength - _cfg.ReelSpeed);
                    _reelProgress = PaidOutLength / _winchStart;
                    if (_rope.Length < 32f && _rope.CornerCount == 0 && (CanCatch?.Invoke() ?? true) && generation == _generation && HasCurrentRoute)
                    {
                        State = RopeTetherState.Returned;
                        var handler = Returned;
                        Release();
                        if (_generation == unchecked(generation + 1) && State == RopeTetherState.Returned)
                            InvokeGenerationEvent(handler, _generation);
                        return;
                    }
                }
                else if (State == RopeTetherState.Flying && PhysicalSpear)
                {
                    // 自由放线贴随实际路径，卷盘留少量余量，反弹后不继续空放到最大值。
                    FeedSpool();
                    if (_rope.Length > _cfg.MaxLength) ApplyLineForce();
                }
                else if (State == RopeTetherState.Flying)
                {
                    PaidOutLength = Mathf.Min(_cfg.MaxLength, PaidOutLength + _cfg.PayoutSpeed / 40f);
                    if (_rope.Length > _cfg.MaxLength) SoftBrake();
                }
                if (State == RopeTetherState.Attached)
                {
                    if (AnchorKind == RopeAnchorKind.BodyChunk)
                    {
                        if (_attachedObject is null || _attachedObject.slatedForDeletetion
                            || _attachedObject.room != Room) DetachAnchor();
                        else
                        {
                            var target = _attachedObject;
                            var provider = _attachedPoint;
                            var chunk = _attachedChunk;
                            var point = provider?.Invoke() ?? chunk?.pos ?? TipPos();
                            if (generation != _generation || RegistrationSuperseded || !IsActive || _rope is null) return;
                            // 持续取点也可启动收回/脱附/重新附着；旧分支不能继续普通求解。
                            if (State != RopeTetherState.Attached || AnchorKind != RopeAnchorKind.BodyChunk
                                || !ReferenceEquals(target, _attachedObject) || !ReferenceEquals(provider, _attachedPoint)
                                || !ReferenceEquals(chunk, _attachedChunk)) return;
                            if (target.slatedForDeletetion || target.room != Room || !Finite(point)) DetachAnchor();
                            else AttachPos = point;
                        }
                    }
                    if (State == RopeTetherState.Attached && PhysicalSpear && _settleTicks > 0)
                    {
                        // 让卷盘跟随投掷后收回的手臂，避免命中瞬间就拉紧或拔出。
                        _settleTicks--;
                        FeedSpool();
                    }
                    if (State == RopeTetherState.Attached) ApplyTension();
                }
                if (generation != _generation || RegistrationSuperseded || !IsActive || _rope is null || State == RopeTetherState.Reeling) return;
                if (State == RopeTetherState.Dragging)
                {
                    if (PhysicalSpear) ApplyLineForce();
                    else ApplyDrag();
                }
                if (generation != _generation || RegistrationSuperseded || !IsActive || _rope is null || State == RopeTetherState.Reeling) return;
                BeforeRopeSolve?.Invoke();
                if (generation != _generation || RegistrationSuperseded || !IsActive || _rope is null || State == RopeTetherState.Reeling) return;
                // 姿态可以移动矛尾，必须再验收最终真实端点；仅此处推进一次外观历史。
                if (!SolveCurrentRoute(generation, advanceSecondary: true)) return;
            }
            if (generation != _generation || RegistrationSuperseded || !IsActive) return;
            CheckSevereStretch(_rope!.Length);
            if (generation != _generation || RegistrationSuperseded || !IsActive) return;
        }
        finally
        {
            _updating = false;
        }
        // 最终广播仍在更新入口锁内；Begin可以发布新代，但观察者不能嵌套运行Update。
        _publishingUpdate = true;
        try { PublishState(); }
        finally { _publishingUpdate = false; }
    }

    /// <summary>建立地形附着；可选 rayTrace 进一步定位墙体。</summary>
    public void AttachToTerrain(Vector2 approximatePos, bool rayTrace = true)
    {
        int generation = _generation;
        var state = State;
        if (!IsActive || RegistrationSuperseded || !IsLocal || generation != _generation || State != state
            || RegistrationSuperseded || State == RopeTetherState.Reeling || !Finite(approximatePos)) return;
        AttachPos = approximatePos;
        if (rayTrace)
        {
            var exact = SharedPhysics.ExactTerrainRayTracePos(Room, Origin, approximatePos);
            if (exact.HasValue) AttachPos = exact.Value;
        }
        AnchorKind = RopeAnchorKind.Terrain;
        _attachedChunk = null;
        _attachedObject = null;
        _attachedPoint = null;
        State = RopeTetherState.Attached;
        _settleTicks = 10;
        PaidOutLength = Mathf.Min(Mathf.Max(PaidOutLength, RopeLength), _cfg.MaxLength);
        InvokeGenerationEvent(Attached, generation);
        if (generation == _generation && !RegistrationSuperseded) PublishState();
    }

    /// <summary>使用当前末端作为地形附着点。</summary>
    public void AttachFromTip()
    {
        int generation = _generation;
        var point = TipPos();
        if (generation == _generation) AttachToTerrain(point, rayTrace: false);
    }

    /// <summary>将连接附着至目标身体块。</summary>
    public void AttachToChunk(BodyChunk chunk)
    {
        int generation = _generation;
        var state = State;
        if (!IsActive || RegistrationSuperseded || !IsLocal || generation != _generation || State != state
            || RegistrationSuperseded || State == RopeTetherState.Reeling || chunk.owner.room != Room || !Finite(chunk.pos)) return;
        AttachPos = chunk.pos;
        AnchorKind = RopeAnchorKind.BodyChunk;
        _attachedChunk = chunk;
        _attachedObject = chunk.owner;
        _attachedPoint = null;
        State = RopeTetherState.Attached;
        _settleTicks = 10;
        PaidOutLength = Mathf.Min(Mathf.Max(PaidOutLength, RopeLength), _cfg.MaxLength);
        InvokeGenerationEvent(Attached, generation);
        if (generation == _generation && !RegistrationSuperseded) PublishState();
    }

    /// <summary>附肢等没有命中 BodyChunk 的对象，保留其真实移动连接点。</summary>
    public void AttachToObjectPoint(PhysicalObject target, Func<Vector2> point)
    {
        int generation = _generation;
        var state = State;
        if (!IsActive || !IsLocal || generation != _generation || State != state
            || state == RopeTetherState.Reeling || target is null
            || target.slatedForDeletetion || target.room != Room || point is null) return;
        var position = point();
        // 第三方附肢取点可释放/重启绳索、进入收回或改变目标生命周期。
        // 回调返回的旧点不能复活已释放连接，也不能覆盖新一代状态。
        if (generation != _generation || State != state || !IsActive || _rope is null || _visual is null
            || target.slatedForDeletetion || target.room != Room || !Finite(position)) return;
        bool local = IsLocal;
        if (!local || generation != _generation || State != state || !IsActive
            || target.slatedForDeletetion || target.room != Room) return;
        _attachedObject = target;
        _attachedPoint = point;
        _attachedChunk = null;
        AttachPos = position;
        AnchorKind = RopeAnchorKind.BodyChunk;
        State = RopeTetherState.Attached;
        _settleTicks = 10;
        PaidOutLength = Mathf.Min(Mathf.Max(PaidOutLength, RopeLength), _cfg.MaxLength);
        InvokeGenerationEvent(Attached, generation);
        if (generation == _generation && !RegistrationSuperseded) PublishState();
    }

    /// <summary>目标消失/脱附时清掉附着引用，进入仍连接绳索的自由拖拽状态。</summary>
    public void DetachAnchor()
    {
        int generation = _generation;
        if (RegistrationSuperseded || !IsLocal || generation != _generation || RegistrationSuperseded
            || State != RopeTetherState.Attached) return;
        _attachedChunk = null;
        _attachedObject = null;
        _attachedPoint = null;
        AttachPos = Vector2.zero;
        AnchorKind = RopeAnchorKind.None;
        State = RopeTetherState.Dragging;
        PublishState();
    }

    /// <summary>跨入管道的最后一帧赶上 grasp 迁移，仍由当前 tick 的收回分支正常收尾。</summary>
    public void CompleteReel()
    {
        int generation = _generation;
        // 权限委托也可重入Begin/Release；旧管道完成请求不能写入新一代收回进度。
        bool local = IsLocal;
        if (local && generation == _generation && !RegistrationSuperseded
            && State == RopeTetherState.Reeling) _reelRemaining = 0f;
    }

    /// <summary>启动冻结路线收回；force 允许从飞行状态开始。</summary>
    public void StartReel(bool force = false)
    {
        if (_startingReel || RegistrationSuperseded) return;
        _startingReel = true;
        try { StartReelCore(force); }
        finally { _startingReel = false; }
    }

    private void StartReelCore(bool force)
    {
        int generation = _generation;
        if (!IsLocal || generation != _generation || _visual is null || _rope is null) return;
        if (!force && State is not (RopeTetherState.Attached or RopeTetherState.Dragging)) return;
        if (State is not (RopeTetherState.Flying or RopeTetherState.Attached or RopeTetherState.Dragging)) return;
        // 先恢复同代历史认证并接入真实端点；失败时不冻结旧端点、不触发脱墙物理。
        if (!SolveCurrentRoute(generation)) return;
        // 在脱墙、改变武器 pivot 前冻结完整路线，不能在变形路径上反复按进度采样。
        _reelPath = _visual.CapturePositions();
        _reelPositions = new Vector2[_reelPath.Length];
        _reelLengths = new float[_reelPath.Length];
        for (var i = 1; i < _reelPath.Length; i++)
            _reelLengths[i] = _reelLengths[i - 1] + Vector2.Distance(_reelPath[i - 1], _reelPath[i]);
        _reelTotalLength = _reelRemaining = _reelLengths[_reelLengths.Length - 1];
        _reelPaidOutStart = PaidOutLength;
        _reelAnchor = _reelPath[_reelPath.Length - 1];
        ReelDirection = _rope!.DirectionToTip();
        Origin = _reelPath[0];
        State = RopeTetherState.Reeling;
        _reelProgress = 1f;
        InvokeGenerationEvent(ReelStarted, generation);
        if (generation == _generation && !RegistrationSuperseded) PublishState();
    }

    // 自动宿主清理不重复发布已释放终态；公开显式 Release 保留旧 generation/通知语义。
    internal void ReleaseFromHost()
    {
        if (!_released || IsActive) Release();
    }

    /// <summary>清理前发布释放终态；Returned 事件仍能读取 Returned 状态。</summary>
    public void Release()
    {
        _released = true;
        Winching = false;
        int generation = ++_generation;
        State = State == RopeTetherState.Returned ? RopeTetherState.Returned : RopeTetherState.Idle;
        RouteSuspended = false;
        AnchorKind = RopeAnchorKind.None;
        AttachPos = Vector2.zero;
        PaidOutLength = 0f;
        _attachedChunk = null;
        _attachedObject = null;
        _attachedPoint = null;
        _rope = null;
        _visual = null;
        _routeEstablished = false;
        ClearReelPath();
        RopeSyncBridge.RaiseSnapshotChanged(this);
        // 终态通知可重入同一实例的Begin，不能随后注销新连接。
        if (_generation == generation) RopeSyncBridge.Unregister(this);
    }

    /// <summary>捕获可传输的当前状态和坐标；贴图与 shader 由各客户端物品配置提供。</summary>
    public RopeSyncSnapshot CaptureSnapshot() => new()
    {
        State = (byte)State,
        AnchorKind = (byte)AnchorKind,
        // 状态事件可能发生在端点更新前，发送的是已提交路线的真正起点。
        Origin = _visual is { CanDraw: true } ? _visual.Point(0) : Finite(Origin) ? Origin : Vector2.zero,
        RoomIndex = Room.abstractRoom.index,
        ParticlePositions = _visual?.CaptureSnapshotPositions(PhysicalSpear) ?? Array.Empty<Vector2>(),
        AttachPos = AttachPos,
        HasAttach = AnchorKind != RopeAnchorKind.None,
        PaidOutLength = PaidOutLength,
        ReelProgress = _reelProgress,
        AnchorEntityNumber = _attachedObject?.abstractPhysicalObject?.ID.number ?? 0,
        AnchorChunkIndex = _attachedChunk?.index ?? -1,
        HandIndex = OwnerHandIndex,
    };

    /// <summary>远端回放收到的快照，仅更新连接状态和显示。</summary>
    public void ApplySnapshot(RopeSyncSnapshot s)
    {
        if (IsLocal || !s.IsValidForRoom(Room.abstractRoom.index)) return;
        var state = (RopeTetherState)s.State;
        if (state is RopeTetherState.Idle or RopeTetherState.Returned)
        {
            State = state;
            Release();
            return;
        }
        State = state;
        AnchorKind = (RopeAnchorKind)s.AnchorKind;
        // 兼容旧快照可能落后的Origin：完整形状才是远端端点的权威来源。
        Origin = s.ParticlePositions[0];
        AttachPos = s.AttachPos;
        PaidOutLength = s.PaidOutLength;
        _reelProgress = s.ReelProgress;
        OwnerHandIndex = s.HandIndex;
        _attachedChunk = null;
        _attachedObject = null;
        _attachedPoint = null;
        var positions = s.ParticlePositions;
        if (_visual is null)
        {
            _rope = new TerrainRope(Room, Origin, positions[positions.Length - 1], _cfg, 1f);
            _visual = _rope.Visual;
        }
        // 门面可直接容纳2～128点；点数改变不重建，不修改接收方配置。
        _rope!.SetPositions(Origin, positions[positions.Length - 1], positions);
    }

    private void SoftBrake()
    {
        if (!HasCurrentRoute) return;
        var dir = _rope!.DirectionToTip();
        if (dir.sqrMagnitude < 0.001f) return;
        var chunk = Tip.firstChunk;
        float outward = Vector2.Dot(chunk.vel, dir);
        if (outward > 0f) chunk.vel -= dir * (outward * _cfg.BrakeStrength);
    }

    internal void AdvanceEntryReel(int tick, bool inShortcut)
    {
        if (!PhysicalSpear || State != RopeTetherState.Reeling || !IsLocal) return;
        float t = inShortcut ? 1f : Mathf.Clamp01(tick / 6f);
        _entryFraction = 1f - t*t*(3f-2f*t);
    }

    private void StepReel()
    {
        _reelRemaining = _entryFraction >= 0f
            ? Mathf.Min(_reelRemaining, _reelTotalLength * _entryFraction)
            : Mathf.Max(0f, _reelRemaining - _cfg.ReelSpeed);
        _entryFraction = -1f;
        _reelProgress = _reelTotalLength > 0f ? _reelRemaining / _reelTotalLength : 0f;
        PaidOutLength = _reelPaidOutStart * _reelProgress;
        Origin = _reelPath![0];
        _reelAnchor = Origin;
        ReelDirection = Vector2.zero;
        int cut = 1;
        while (cut < _reelPath.Length && _reelLengths![cut] < _reelRemaining) cut++;
        if (cut < _reelPath.Length && _reelRemaining > 0f)
        {
            float segment = _reelLengths![cut] - _reelLengths[cut - 1];
            float t = segment > 0f ? (_reelRemaining - _reelLengths[cut - 1]) / segment : 0f;
            _reelAnchor = _reelPath[cut - 1] + (_reelPath[cut] - _reelPath[cut - 1]) * t;
            ReelDirection = (_reelPath[cut] - _reelPath[cut - 1]).normalized;
        }
        // 保留 cut 之前的全部真实节点，cut 之后重复终点，不均匀重采样。
        for (var i = 0; i < _reelPath.Length; i++)
            _reelPositions![i] = i < cut && _reelRemaining > 0f ? _reelPath[i] : _reelAnchor;
    }

    private void FeedSpool()
    {
        float distance = _rope!.Length;
        float extra = Mathf.Min(22f, distance * 0.065f);
        float feed = Mathf.Max(0f, _cfg.PayoutSpeed / 40f);
        PaidOutLength = Mathf.Min(_cfg.MaxLength, Mathf.Max(PaidOutLength,
            Mathf.Min(distance + extra, Mathf.Max(PaidOutLength, distance) + feed)));
    }

    private void ApplyTension()
    {
        if (!HasCurrentRoute) return;
        float over = _rope!.Length - Mathf.Min(PaidOutLength, _cfg.MaxLength);
        if (over <= 0f) return;
        if (over > _cfg.PullReleaseOver)
        {
            int generation = _generation;
            InvokeGenerationEvent(AnchorPulled, generation);
            if (generation != _generation || RegistrationSuperseded || !IsActive || State != RopeTetherState.Attached) return;
            DetachAnchor();
        }
    }

    // 按雨世界的 tick 计算速度增量。单边弹簧只拉不推，阻尼仅作用在末段方向。
    private void ApplyLineForce()
    {
        if (!HasCurrentRoute) return;
        float extension = _rope!.Length - PaidOutLength;
        if (extension <= 0f) { _clearTicks = 0; return; }
        var outward = _rope.DirectionToTip();
        var body = Tip.firstChunk;
        // 尾端到达外角时，杆的中心还可能落后半根杆。此时沿最后一小段
        // 继续拉只会把杆压在墙上。让中心先越过带身体净空的角，再转入下一段。
        int bend = _rope.Visual.Count - 2;
        bool around = false;
        if (bend > 0 && _rope.Visual.TryGetWallVertex(bend, out var raw))
        {
            var corner = _rope.Visual.Point(bend);
            var offset = corner - raw;
            float reach = Vector2.Distance(_rope.B, body.pos);
            float distance = Vector2.Distance(_rope.B, corner);
            if (distance < reach + 32f && offset.sqrMagnitude > 0.0001f)
            {
                var guide = raw + offset.normalized * (Mathf.Max(body.rad + 4f, reach + 4f));
                var toGuide = guide - body.pos;
                var outgoing = (_rope.Visual.Point(bend - 1) - corner).normalized;
                // 尾锚可能比矛尖提前一整根杆脱离拐点。记住需要越过的台面。
                _ledge = raw;
                _clearAxis = Math.Abs(outgoing.x) > Math.Abs(outgoing.y)
                    ? new Vector2(0f, offset.y >= 0f ? 1f : -1f)
                    : new Vector2(offset.x >= 0f ? 1f : -1f, 0f);
                _clearTicks = 16;
                float blend = Mathf.Clamp01((reach + 32f - distance) / 16f);
                var steer = toGuide + outgoing * (30f * Mathf.Clamp01(1f - toGuide.magnitude / 36f));
                if (steer.sqrMagnitude > 0.001f)
                {
                    outward = (outward * (1f - blend) - steer.normalized * blend).normalized;
                    around = true;
                }
            }
        }
        if (!around && _clearTicks > 0)
        {
            _clearTicks--;
            float projected = Math.Abs(Vector2.Dot(_rope.B - body.pos, _clearAxis));
            float gap = Mathf.Max(body.rad, projected) + 4f - Vector2.Dot(body.pos - _ledge, _clearAxis);
            if (gap > 0f && (body.pos - _ledge).sqrMagnitude < 80f * 80f)
            {
                outward = (outward * 0.25f - _clearAxis).normalized;
                around = true;
            }
            else _clearTicks = 0;
        }
        // 平拉时矛尖可能顶在矮台阶上，绳本身没有拐点。短促抬起，仍走正常整杆碰撞。
        if (!around && bend == 0 && Math.Abs(outward.y) < 0.55f
            && _jamTicks >= 12 && (_jamTicks - 12) % 32 < 4 && body.vel.sqrMagnitude < 36f)
        {
            outward = (outward - new Vector2(0f, 1.35f)).normalized;
            around = true;
        }
        float speed = Vector2.Dot(outward, body.vel);
        // 收线时耗散横向速度，避免矛越过手后持续绕圈。松绳时不施加阻力。
        if (Winching || around)
        {
            var lateral = body.vel - outward * speed;
            body.vel -= lateral * (0.12f + 0.25f * Mathf.Clamp01(1f - extension / 125f));
        }
        float k = Winching ? 0.22f : 0.14f + _cfg.HangStrength;
        float limit = Winching ? Mathf.Min(22f, _cfg.ReelSpeed) : 14f;
        if (around) limit = Mathf.Min(limit, 8f);
        float pull = Mathf.Min(limit, k * extension) + speed;
        float impulse = Mathf.Max(0f, pull * (0.32f + 0.38f * Mathf.Clamp01(_cfg.BrakeStrength)));
        if (impulse <= 0f) return;
        var force = -outward * Mathf.Min(24f, impulse);
        int generation = _generation;
        TipForce?.Invoke(force);
        if (generation == _generation && HasCurrentRoute && IsLocal && generation == _generation)
            body.vel += force;
    }

    private void ApplyDrag()
    {
        if (!HasCurrentRoute) return;
        float over = _rope!.Length - Mathf.Min(PaidOutLength, _cfg.MaxLength);
        if (over <= 0f) return;
        var dir = _rope.DirectionToTip();
        if (dir.sqrMagnitude < 0.001f) return;
        var force = -dir * (Mathf.Min(over, 60f) * 0.06f);
        int generation = _generation;
        var handler = TipForce;
        if (handler != null)
            foreach (var callback in handler.GetInvocationList())
            {
                if (generation != _generation || State != RopeTetherState.Dragging || RegistrationSuperseded
                    || !HasCurrentRoute || generation != _generation) return;
                ((Action<Vector2>)callback)(force);
            }
        if (generation != _generation || State != RopeTetherState.Dragging || RegistrationSuperseded
            || !HasCurrentRoute || generation != _generation) return;
        Tip.firstChunk.vel += force;
    }

    // 只回退当前合法末段；旧路线、非法身体起点以及无角/正常移动均不提供搬运兜底。
    internal bool TryCornerRetreat(IRopeCollisionWorld world, RopeTipMotionGuard guard,
        float tailRadius, Vector2 intoWall, bool tailRotationBlocked)
    {
        int clock = Room.game?.clock ?? 0;
        if (_retreating || _lastRetreatClock == clock) return false;
        LastRetreatFailure = "NotEligible";
        int generation = _generation;
        var state = State;
        var rope = _rope;
        var anchor = TipAnchor;
        var origin = Origin;
        bool Current() => generation == _generation && state == State && ReferenceEquals(rope, _rope)
            && ReferenceEquals(anchor, TipAnchor) && Same(origin, Origin) && !RegistrationSuperseded && !IsRemote
            && AnchorKind == RopeAnchorKind.None && Tip.room == Room && !Tip.slatedForDeletetion;
        if (state is not (RopeTetherState.Flying or RopeTetherState.Dragging) || !Current() || rope is null) return false;
        _retreating = true;
        _lastRetreatClock = clock; // 同 tick 至多一轮，失败也消费预算，重入/Begin 不洗预算。
        RopeRetreatBodyCheckpoint checkpoint = default;
        Vector2 travel = Vector2.zero;
        bool moved = false;
        try
        {
            // 锚点与权限委托均可重入，锁与预算必须先于这些外部调用。
            if (!HasCurrentRoute || !Current() || !IsLocal || !Current()) return false;
            long version = (world as IRopeWorldState)?.GeometryVersion ?? 0;
            if (!Current() || !SolveCurrentRoute(generation) || !Current() || rope.CornerCount == 0) return false;
            var chunk = Tip.firstChunk;
            var tail = TipPos();
            if (!Current() || !HasCurrentRoute || !Current()) return false;
            var previous = rope.Visual.Point(rope.Visual.Count - 2);
            var span = previous - tail;
            float length = span.magnitude;
            float over = rope.Length - Mathf.Min(PaidOutLength, _cfg.MaxLength);
            if (!Finite(length) || length <= 0.01f || !Finite(over) || over <= 0f
                || !Finite(chunk.pos) || !Finite(chunk.vel) || !Finite(chunk.lastPos) || !Finite(chunk.lastLastPos)
                || (chunk.setPos.HasValue && !Same(chunk.setPos.Value, chunk.pos))) return false;
            var direction = span / length;
            // 对面墙接触且沿绳方向离开接触面，或尾部真实旋转受阻；正常沿绳运动不反复额外拉回。
            bool oppositeContact = Finite(intoWall) && intoWall.sqrMagnitude > 0.001f
                && Vector2.Dot(direction, intoWall.normalized) < -0.05f;
            if ((!oppositeContact && !tailRotationBlocked)
                || (chunk.pos - chunk.lastPos).sqrMagnitude > 0.25f) return false;
            travel = direction * Mathf.Min(RopeTipMotionGuard.MaxRetreatDistance, Mathf.Min(over, length - 0.01f));
            checkpoint = new RopeRetreatBodyCheckpoint(chunk);
            if (!guard.AcceptTranslation(world, chunk.pos, chunk.rad, tail, tailRadius, travel,
                RopeTipMotionGuard.TailTranslationPadding))
            { LastRetreatFailure = guard.Failure; return false; }
            bool local = IsLocal;
            if (!local || !Current() || !checkpoint.Matches(Vector2.zero)) return false;
            if (world is IRopeWorldState geometry && geometry.GeometryVersion != version)
            { LastRetreatFailure = "GeometryChanged"; return false; }
            if (!Current() || !checkpoint.Matches(Vector2.zero)) return false;
            checkpoint.Translate(travel);
            moved = true;
            var actualTail = TipPos();
            if (!Current() || !checkpoint.Matches(travel)) return false;
            // center+travel-offset 与 oldTail+travel 不保证逐位相同；先前扫掠已外包余量，
            // 只接受包络内的真实终点，权威路线仍按真实坐标精确认证。
            if (!RopeTipMotionGuard.TailEndpointCovered(tail + travel, actualTail))
            { LastRetreatFailure = "AnchorChanged"; return false; }
            // 保留同一个核心的拓扑栈，并按真实端点再次认证；不会触发第二次外观 Step。
            rope.CertifyRoute(Origin, actualTail, _cfg);
            if (!Current() || !checkpoint.Matches(travel)) return false;
            bool unchanged = world is not IRopeWorldState finalGeometry || finalGeometry.GeometryVersion == version;
            if (!Current() || !checkpoint.Matches(travel)) return false;
            bool stillLocal = IsLocal;
            if (!Current() || !checkpoint.Matches(travel)) return false;
            var finalTail = TipPos();
            if (!Current() || !checkpoint.Matches(travel)) return false;
            if (unchanged && world is IRopeWorldState observedGeometry)
                unchanged = observedGeometry.GeometryVersion == version;
            if (!Current() || !checkpoint.Matches(travel)) return false;
            if (stillLocal && unchanged && rope.Visual.IsValid && Same(rope.B, actualTail)
                && Same(actualTail, finalTail))
            {
                moved = false;
                RouteSuspended = false;
                LastRouteFailure = LastRetreatFailure = "None";
                return true;
            }
            LastRetreatFailure = !stillLocal ? "AuthorityChanged" : !unchanged ? "GeometryChanged"
                : !Same(actualTail, finalTail) ? "AnchorChanged" : rope.Visual.RouteFailure;
            return false;
        }
        catch (Exception ex)
        {
            LastRetreatFailure = ex.GetType().Name;
            return false;
        }
        finally
        {
            // 回调启动新实例/新代/新状态或改动身体时，不覆盖其任何位置、速度和待提交历史。
            if (moved && Current() && checkpoint.Matches(travel))
            {
                checkpoint.Restore();
                try
                {
                    var tail = TipPos();
                    if (Current() && checkpoint.Matches(Vector2.zero))
                    {
                        rope!.CertifyRoute(Origin, tail, _cfg);
                        if (Current() && !rope.Visual.IsValid) RejectRoute(rope.Visual.RouteFailure);
                    }
                }
                catch (Exception ex)
                {
                    if (Current()) RejectRoute(ex.GetType().Name);
                }
            }
            _retreating = false;
        }
    }

    private bool SolveCurrentRoute(int generation, bool advanceSecondary = false)
    {
        var rope = _rope;
        var state = State;
        if (generation != _generation || rope is null || !IsActive || RegistrationSuperseded) return false;
        var owner = OwnerBodyChunk?.Invoke()?.owner;
        if (generation != _generation || state != State || !ReferenceEquals(rope, _rope) || RegistrationSuperseded) return false;
        var tip = TipPos();
        if (generation != _generation || state != State || !ReferenceEquals(rope, _rope) || RegistrationSuperseded) return false;
        if (!ValidMaterial() || !Finite(PaidOutLength) || PaidOutLength < 0f || Tip.room != Room || Tip.slatedForDeletetion)
        { RejectRoute("InvalidInput", terminal: true); return false; }
        if (!Finite(Origin) || !Finite(tip)) { RejectRoute("NonFinite", terminal: true); return false; }
        rope.SetCollisionOwners(Tip, owner, _attachedObject);
        // 从未认证的初始种子没有可恢复历史；仅这一阶段按真实端点重试首次认证。
        // 已经拥有证书的连接仍保留完整历史和端点扫掠，不能洗掉穿墙失败。
        if (!_routeEstablished) rope.Visual.SnapTo(Origin, tip);
        if (advanceSecondary) rope.Update(Origin, tip, _cfg, PaidOutLength);
        else rope.CertifyRoute(Origin, tip, _cfg);
        if (generation != _generation || state != State || !ReferenceEquals(rope, _rope) || RegistrationSuperseded) return false;
        if (!rope.Visual.IsValid) { RejectRoute(rope.Visual.RouteFailure); return false; }
        _routeEstablished = true;
        RouteSuspended = false;
        LastRouteFailure = "None";
        return true;
    }

    private void RejectRoute(string failure, bool terminal = false)
    {
        LastRouteFailure = failure;
        var handler = RouteRejected;
        int generation = _generation;
        if (!terminal && (_cfg.KeepConnectionOnRouteFailure || KeepConnectionOnRouteFailureForced) && IsActive
            && failure is not ("NonFinite" or "InvalidInput" or "NonFiniteReelAnchor"))
        {
            bool first = !RouteSuspended;
            RouteSuspended = true;
            // 冻结收回失效后恢复普通碰撞；留住路线历史，不继续禁碰撞地推进武器。
            if (State == RopeTetherState.Reeling)
            {
                State = RopeTetherState.Dragging;
                _reelProgress = 1f;
                AnchorKind = RopeAnchorKind.None;
                _attachedChunk = null;
                _attachedObject = null;
                _attachedPoint = null;
                AttachPos = Vector2.zero;
                ClearReelPath();
            }
            if (_updating && _routeEstablished)
            {
                var state = State;
                var rope = _rope;
                var tip = TipPos();
                if (generation != _generation || RegistrationSuperseded || !IsActive
                    || state != State || !ReferenceEquals(rope, _rope) || !RouteSuspended) return;
                float lowerBound = Tip.room == Room && Finite(Origin) && Finite(tip)
                    ? Vector2.Distance(Origin, tip) : float.NaN;
                CheckSevereStretch(lowerBound);
                if (generation != _generation || RegistrationSuperseded || !IsActive
                    || state != State || !ReferenceEquals(rope, _rope) || !RouteSuspended) return;
            }
            if (first && generation == _generation) InvokeGenerationEvent(handler, generation);
            return;
        }
        TerminationReason = failure;
        Release();
        // 终态广播已重新Begin时，旧失败回调不能清掉新一代连接。
        if (_generation == unchecked(generation + 1) && !IsActive) InvokeGenerationEvent(handler, _generation);
    }

    private void CheckSevereStretch(float length)
    {
        if (PhysicalSpear && CheckJammed(length)) return;
        if (StretchBreakDisabled || !Finite(length) || !Finite(_cfg.BreakOver) || _cfg.BreakOver <= 0f
            || length - Mathf.Min(PaidOutLength, _cfg.MaxLength) <= _cfg.BreakOver)
        {
            _breakTicks = 0;
            _lastBreakClock = int.MinValue;
            return;
        }
        int clock = Room.game?.clock ?? 0;
        if (_lastBreakClock == clock) return;
        _breakTicks = _lastBreakClock != int.MinValue && clock == unchecked(_lastBreakClock + 1) ? _breakTicks + 1 : 1;
        _lastBreakClock = clock;
        if (_breakTicks < Math.Max(1, Math.Min(120, _cfg.BreakGraceTicks))) return;
        BreakConnection("SevereStretch");
    }

    private bool CheckJammed(float length)
    {
        // 只看矛身沿拉力方向的实际位移，玩家走远或矛尾抖动不算脱困。
        bool loaded = Winching ? (RouteSuspended || length > 32f || CornerCount > 0)
            : length > Mathf.Min(PaidOutLength, _cfg.MaxLength) + 18f;
        if (!loaded || (State != RopeTetherState.Dragging && !RouteSuspended))
        {
            _jamTicks = 0;
            return false;
        }
        int now = Room.game?.clock ?? 0;
        if (_jamClock == now) return false;
        var pos = Tip.firstChunk.pos;
        if (_jamTicks == 0 || now != unchecked(_jamClock + 1)
            || Vector2.Dot(pos - _jamPosition, _jamDirection) >= 10f)
        {
            _jamTicks = 0;
            _jamPosition = pos;
            _jamDirection = RouteSuspended ? (Origin - pos).normalized : -_rope!.DirectionToTip();
        }
        _jamClock = now;
        if (++_jamTicks < (CornerCount >= 12 ? 48 : 96)) return false;
        BreakConnection("Jammed");
        return true;
    }

    private void BreakConnection(string reason)
    {
        Broken = true;
        BreakReason = TerminationReason = reason;
        int generation = _generation;
        var handler = ConnectionBroken;
        Release();
        if (_generation == unchecked(generation + 1) && !IsActive) InvokeGenerationEvent(handler, _generation);
    }

    private bool ValidMaterial() => Finite(_cfg.MaxLength) && _cfg.MaxLength >= 0f;
    private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    private static bool Same(Vector2 a, Vector2 b) => a.x == b.x && a.y == b.y;

    private void InvokeGenerationEvent(Action<RopeTether>? handler, int generation)
    {
        if (handler == null) return;
        var state = State;
        var rope = _rope;
        bool suspended = RouteSuspended;
        foreach (var callback in handler.GetInvocationList())
        {
            if (_generation != generation || State != state || !ReferenceEquals(rope, _rope)
                || RouteSuspended != suspended || RegistrationSuperseded
                || (RopeSyncBridge.TryGet(Tip, out var current) && !ReferenceEquals(current, this))) return;
            ((Action<RopeTether>)callback)(this);
        }
    }

    private void ClearReelPath()
    {
        _reelPath = null;
        _reelPositions = null;
        _reelLengths = null;
        _entryFraction = -1f;
        _reelTotalLength = _reelRemaining = 0f;
        ReelDirection = Vector2.zero;
    }

    private static bool Finite(Vector2 position) =>
        !float.IsNaN(position.x) && !float.IsInfinity(position.x)
        && !float.IsNaN(position.y) && !float.IsInfinity(position.y);

    private void PublishState()
    {
        // 协议不支持活动状态的空路线；暂停期间不发送旧认证端点，也不伪造释放终态。
        if (!_updating && !RegistrationSuperseded && (!IsActive || (!RouteSuspended && _visual is { CanDraw: true })))
            RopeSyncBridge.RaiseSnapshotChanged(this);
    }
}

// 第一方玩法独立禁止自动断裂；旧保存值、刷新委托和子类非零配置都不能重新启用。
internal static class RopeSpearProductionPolicy
{
    internal static void IgnoreLegacyStretchOptions(RopeTetherConfig config) => config.BreakOver = 0f;
    internal static void Apply(RopeTether tether)
    {
        tether.PhysicalSpear = true;
        tether.Config.FollowTerrainAtEndpoints = true;
        tether.StretchBreakDisabled = true;
        tether.KeepConnectionOnRouteFailureForced = true;
    }
}

internal readonly struct RopeRetreatBodyCheckpoint
{
    private readonly BodyChunk? _chunk;
    private readonly Vector2 _position, _previous, _history, _velocity;
    private readonly Vector2? _setPosition;

    internal RopeRetreatBodyCheckpoint(BodyChunk chunk)
    {
        _chunk = chunk;
        _position = chunk.pos;
        _previous = chunk.lastPos;
        _history = chunk.lastLastPos;
        _velocity = chunk.vel;
        _setPosition = chunk.setPos;
    }

    internal bool Matches(Vector2 travel) => _chunk is not null
        && Same(_chunk.pos, _position + travel) && Same(_chunk.lastPos, _previous + travel)
        && Same(_chunk.lastLastPos, _history + travel) && Same(_chunk.vel, _velocity)
        && _chunk.setPos.HasValue == _setPosition.HasValue
        && (!_setPosition.HasValue || Same(_chunk.setPos!.Value, _setPosition.Value + travel));

    internal void Translate(Vector2 travel)
    {
        _chunk!.pos = _position + travel;
        _chunk.lastPos = _previous + travel;
        _chunk.lastLastPos = _history + travel;
        _chunk.setPos = _setPosition.HasValue ? _setPosition.Value + travel : (Vector2?)null;
    }

    internal void Restore()
    {
        _chunk!.pos = _position;
        _chunk.lastPos = _previous;
        _chunk.lastLastPos = _history;
        _chunk.vel = _velocity;
        _chunk.setPos = _setPosition;
    }

    private static bool Same(Vector2 a, Vector2 b) => a.x == b.x && a.y == b.y;
}

/// <summary>武器投掷只排队，等本体提交待应用的位置/朝向后再首次建绳。</summary>
internal sealed class RopeDeferredBegin
{
    private Action? _begin;
    internal void Queue(Action begin) => _begin = begin;
    internal void Cancel() => _begin = null;
    internal void CompleteBodyUpdate()
    {
        var begin = _begin;
        _begin = null;
        // 回调可以排队下一次投掷，不能在其返回后再清掉新请求。
        begin?.Invoke();
    }
}

/// <summary>
/// 收回时位置由认证冻结路线控制。本体仍更新，但不再次积分上一tick的收回速度。
/// 只恢复同实例、同一代且仍在收回的身体，绝不回滚回调中已开始的新连接。
/// </summary>
internal readonly struct RopeReelBodyCheckpoint
{
    private readonly RopeTether? _tether;
    private readonly int _generation;
    private readonly BodyChunk? _chunk;
    private readonly Vector2 _position, _velocity;

    internal RopeReelBodyCheckpoint(RopeTether tether)
    {
        _tether = tether;
        _generation = tether.Generation;
        _chunk = tether.Tip.firstChunk;
        _position = _chunk.pos;
        _velocity = _chunk.vel;
        _chunk.vel = Vector2.zero;
        // BodyChunk.Update优先消费setPos，水流/浮力等也不能把禁碰撞的矛推进实体。
        _chunk.setPos = _position;
    }

    internal void Restore(RopeTether? current)
    {
        if (_tether is null || !ReferenceEquals(current, _tether) || current.Generation != _generation
            || current.RegistrationSuperseded || current.State != RopeTetherState.Reeling
            || !ReferenceEquals(current.Tip.firstChunk, _chunk)) return;
        _chunk!.HardSetPosition(_position);
        _chunk.setPos = null;
        _chunk.vel = _velocity;
    }
}
