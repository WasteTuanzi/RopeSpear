using System;
using RWCustom;
using UnityEngine;

namespace Tuanzi.RopeSpear;

/// <summary>
/// 开箱即用的绳索矛。它只是 <see cref="RopeTether"/> 的一个使用示例：
/// 投出后连绳、插墙后附着、按拾取键沿折线收回。
///
/// 第三方可以直接继承本类改数值 / 外观，也可以完全不用它，把
/// <see cref="RopeTether"/> 挂到自己的任意 PhysicalObject 上。
/// </summary>
public class RopeSpear : Spear
{
    /// <summary>当前活动绳索连接。投掷后创建，拾取、断开、换房后释放。子类可读取状态及订阅事件。</summary>
    protected RopeTether? Tether;
    private RopeTetherConfig _weaponConfig = new();
    /// <summary>覆盖为 true 时显示最短路线和墙角的调试标记，仅影响本物品。</summary>
    protected virtual bool ShowDebugOverlay => false;
    private RopeRenderer? _renderer;
    private RopeDebugOverlay? _debugOverlay;
    private readonly RopeSpearDecoration _identityDecoration = new();
    private readonly RopeSpearDecorationStyle _identityDecorationStyle = new() { HalfWidth = 0.53f };

    /// <summary>子类可以独立覆盖短绳装饰；不影响真实绳长或玩家受力。</summary>
    protected virtual RopeSpearDecorationStyle DecorationStyle => _identityDecorationStyle;

    /// <summary>按本体初始化分支确定杆槽位；不根据其他模组追加后的数组长度猜测。</summary>
    protected virtual int DecorationShaftSpriteIndex => IsNeedle ? 0
        : bugSpear || (abstractSpear is not null && abstractSpear.poison > 0f) ? 1 : 0;
    private Player? _owner;
    private bool _reelingPose;
    private bool _tetherRemoteIdentity;
    private readonly RopeDeferredBegin _deferredBegin = new();

    /// <summary>玩家进管道触发的自动收回进行中。保持入口前合法锚点、跳过重复触发。</summary>
    private bool _autoReel;
    private int _entryTick;

    /// <summary>入口前最后认证的外侧锚点，不是精确管道入口 tile 的几何中心。</summary>
    private Vector2? _pipeMouth;

    private bool _limitLaunchSpeed;

    /// <summary>本体 Nullable 异常兜底的日志限流（最多 3 条，绝不刷屏）。</summary>
    private int _nullableGuardLogs;

    /// <summary>投出这把矛的那只手（-1 = 未知）。投出后 grasp 已释放，必须缓存。</summary>
    private int _throwHand = -1;
    private int _ropeHand = -1;
    private static readonly Vector2[] HandRenderPath = new Vector2[RopeSecondaryVisual.Capacity];

    /// <summary>本帧绳张力施加在矛尾上的力（由 RopeTether.TipForce 汇总）。</summary>
    private Vector2 _tipForce;

    /// <summary>绳索扭矩产生的角速度（度/帧），交给本体 Weapon.rotationSpeed 应用。</summary>
    private float _angVel;
    private readonly RopeTipMotionGuard _tipMotionGuard = new();
    private RoomRopeCollisionWorld? _tipMotionWorld;
    private readonly RopeTetherConfig _tipMotionConfig = new() { CreatureCollision = false, CollisionLevel = 1f };
    private Vector2 _releasedWallNormal;
    private int _wallSlideTicks;
    private bool _tailRotationBlocked;

    /// <summary>矛精灵真实高度（像素）。见 Assembly-CSharp/Spear.cs：pivot 在正中时半长 26 → 全高 52。</summary>
    protected virtual float SpearSpriteLength => 52f;

    /// <summary>自由矛接地时额外消耗的切向速度比例（0..1）。只作用于非主动回收阶段，默认 0。</summary>
    protected virtual float GroundSlideFriction => 0f;

    // Spear.Update 在 Free 态会因移动 >6px 触发 SetRandomSpin，落地还会强制随机平放朝向
    // （Spear.cs:237-259），会把我们由力矩算出的朝向覆盖掉。这两个 private 字段需要压住。
    private static readonly System.Reflection.FieldInfo? SpinningField =
        typeof(Spear).GetField("spinning", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
    private static readonly System.Reflection.FieldInfo? StillCounterField =
        typeof(Spear).GetField("stillCounter", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
    private static readonly System.Reflection.FieldInfo? AddPolesField =
        typeof(Spear).GetField("addPoles", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
    private static readonly System.Reflection.FieldInfo? StuckChunkIndexField =
        typeof(Spear).GetField("stuckInChunkIndex", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
    private Vector2? _lastSameRoomOrigin;
    private PhysicalObject? _creatureTetherTarget;
    private PhysicalObject.Appendage.Pos? _creatureTetherAppendage;
    private int _anchorGuardLogs;
    private int _returnGuardLogs;
    private int _routeGuardLogs;
    private int _rotationGuardLogs;

    /// <summary>每次建立本地或远端连接时调用，返回独立配置。覆盖后可通过 base.CreateConfig() 修改默认参数；联机双方应返回相同的设置。</summary>
    protected virtual RopeTetherConfig CreateConfig()
    {
        return new RopeTetherConfig { MaxWrapPoints = 48, RouteMaxOperations = 4096, KeepConnectionOnRouteFailure = true, BreakOver = 0f };
    }

    public RopeSpear(AbstractPhysicalObject abstractPhysicalObject, World world)
        : base(abstractPhysicalObject, world)
    {
        alwaysStickInWalls = true;
        spearDamageBonus = 0.2f;
    }

    public override void InitiateSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam)
    {
        base.InitiateSprites(sLeaser, rCam);
        InitializeRopeDecoration(sLeaser, rCam);
    }

    /// <summary>自定义精灵初始化结束后调用，创建短绳绘制资源。普通子类通过 base.InitiateSprites 自动调用。</summary>
    protected void InitializeRopeDecoration(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam)
    {
        _identityDecoration.AppendSprites(sLeaser, rCam, DecorationShaftSpriteIndex);
    }

    public override void AddToContainer(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, FContainer newContatiner)
    {
        if (sLeaser.deleteMeNextFrame)
        {
            _identityDecoration.RemoveSprites(sLeaser);
            return;
        }
        base.AddToContainer(sLeaser, rCam, newContatiner);
        RefreshRopeDecorationContainer(sLeaser, rCam);
    }

    /// <summary>自定义 AddToContainer 完成后调用，令短绳跟随矛身容器。</summary>
    protected void RefreshRopeDecorationContainer(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam)
    {
        _identityDecoration.AfterAddToContainer(sLeaser, rCam);
    }

    public override void DrawSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam,
        float timeStacker, Vector2 camPos)
    {
        base.DrawSprites(sLeaser, rCam, timeStacker, camPos);
        DrawRopeDecoration(sLeaser, rCam, timeStacker, camPos);
    }

    /// <summary>自定义矛身 DrawSprites 完成后调用；自定义网格应将 useSpriteVibration 设为 false。</summary>
    protected void DrawRopeDecoration(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, float timeStacker, Vector2 camPos, bool useSpriteVibration = true)
    {
        _identityDecoration.Draw(this, sLeaser, rCam, timeStacker, camPos,
            lastRotation, lastPivotAtTip, pivotAtTip, Tether?.IsActive == true,
            DecorationStyle, SpearSpriteLength, vibrating: useSpriteVibration && vibrate > 0);
    }

    public override void Thrown(Creature thrownBy, Vector2 thrownPos, Vector2? firstFrameTraceFromPos,
        IntVector2 throwDir, float frc, bool eu)
    {
        _limitLaunchSpeed = thrownBy is Player;
        base.Thrown(thrownBy, thrownPos, firstFrameTraceFromPos, throwDir, frc, eu);
        // 本体 Thrown 会重置 alwaysStickInWalls，重新断言以保证插墙附着可靠
        alwaysStickInWalls = true;
        if (thrownBy is Player player && room is not null)
        {
            // Player.ThrowObject 在调用 Thrown 时 grasps[grasp] 仍指向这把矛
            // （Player.cs:9630/9684 之后才释放），所以此刻解析投掷手是可靠的。
            _throwHand = ResolveThrowHand(player);
            ClearTether();
            // Thrown只写setRotation，MoveFromOutsideMyUpdate还可能只写setPos。
            // 此时采样rotation/pos会用到旧矛尾；在下次base.Update提交后再认证种子。
            _deferredBegin.Queue(() =>
            {
                if (room is not null && !slatedForDeletetion && !player.slatedForDeletetion
                    && player.room == room && grabbedBy.Count == 0 && RopeSyncBridge.IsLocal(this))
                    StartTether(player);
            });
        }
    }

    public override void PickedUp(Creature upPicker)
    {
        base.PickedUp(upPicker);
        ClearTether();
        RestorePhysics();
        if (upPicker is Player player)
        {
            _owner = player;
            _throwHand = ResolveThrowHand(player);
        }
    }

    public override void PlaceInRoom(Room placeRoom)
    {
        ClearTether();
        base.PlaceInRoom(placeRoom);
    }

    public override void NewRoom(Room newRoom)
    {
        ClearTether();
        base.NewRoom(newRoom);
    }

    public override void Destroy()
    {
        base.Destroy();
        ClearTether();
    }

    public override bool HitSomething(SharedPhysics.CollisionResult result, bool eu)
    {
        if (Tether is { State: RopeTetherState.Reeling }) return false;
        return base.HitSomething(result, eu);
    }

    public override void Update(bool eu)
    {
        // RemoveFromRoom 不是虚方法，抽象化也不会调用 realizedObject.Destroy。
        // 不再逐帧更新的旧实例由桥接层和 renderer 的生命周期检查清理。
        if (room is null || slatedForDeletetion || abstractPhysicalObject.realizedObject != this)
        {
            ClearTether();
            RestorePhysics();
            return;
        }
        if (Tether is { } current)
        {
            bool local = RopeSyncBridge.IsLocal(this);
            if (current.IsRemote == local || _tetherRemoteIdentity == local)
            {
                // 缓存创建身份，避免 ApplyRemote 先改 IsRemote 后掩盖 authority 边沿。
                // 身份切换不继承旧路线或Reeling物理；等待下一次投掷/远端快照。
                current.IsRemote = !local;
                ClearTether();
                RestorePhysics();
            }
            else if (current.Room != room)
            {
                ClearTether();
                RestorePhysics();
            }
        }
        // 生物附着时 stuckInWall == null 是合法的；只有插墙分支必须有墙锚点。
        if (mode == Weapon.Mode.StuckInWall && !stuckInWall.HasValue)
        {
            ReleaseWallStick();
            ChangeMode(Weapon.Mode.Free);
            RestorePhysics();
        }
        if (!stuckInWall.HasValue) AddPolesField?.SetValue(this, false);
        if (mode == Weapon.Mode.StuckInCreature && !HasValidCreatureAnchor(out var anchorReason))
            ReleaseInvalidCreatureAnchor(anchorReason);

        // 必须在 base.Update 之前压住：Spear.Update 的 Free 分支在移动 >6px 时会
        // SetRandomSpin() 把 spinning 重新设回 true，累计 stillCounter > 20 又会
        // 强制平放朝向并把 vel 清零。上一版只在 base.Update 之后压，等于没压住。
        if (Tether is { IsLocal: true } && grabbedBy.Count == 0)
        {
            SpinningField?.SetValue(this, false);
            StillCounterField?.SetValue(this, 0);
        }

        // Player.ThrownSpear 在 Thrown 返回后还会加速。只限制本地投出的首帧。
        if (_limitLaunchSpeed)
        {
            _limitLaunchSpeed = false;
            if (mode == Weapon.Mode.Thrown && firstChunk.vel.sqrMagnitude > 42f * 42f
                && RopeSyncBridge.IsLocal(this))
                firstChunk.vel = firstChunk.vel.normalized * 42f;
        }
        var nativeRotation = rotation;
        var nativePosition = firstChunk.pos;
        bool freeBefore = mode == Weapon.Mode.Free;
        var nativeTether = Tether;
        int nativeGeneration = nativeTether?.Generation ?? -1;
        var reelTether = Tether;
        var reelCheckpoint = _reelingPose && reelTether is { State: RopeTetherState.Reeling, IsLocal: true }
            && ReferenceEquals(Tether, reelTether) && _reelingPose && reelTether.State == RopeTetherState.Reeling
            ? new RopeReelBodyCheckpoint(reelTether) : default;

        // 只处理 Nullable.Value 的异常；保留限量完整栈，其他 InvalidOperationException 继续抛出。
        try
        {
            base.Update(eu);
        }
        catch (InvalidOperationException ex) when (IsNullableValueException(ex))
        {
            // 先恢复上一认证位置，再清理连接和临时收回物理。
            reelCheckpoint.Restore(Tether);
            if (_nullableGuardLogs < 3)
            {
                _nullableGuardLogs++;
                Debug.Log("[RopeSpear] Spear.Update 抛出 Nullable 异常，已兜底: " +
                          "mode=" + mode +
                          " stuckInWall=" + stuckInWall.HasValue +
                          " setRotation=" + setRotation.HasValue +
                          " tether=" + (Tether is not null) +
                          " addPoles=" + AddPolesField?.GetValue(this) +
                          " exception=" + ex);
            }
            ReleaseWallStick();
            if (mode != Weapon.Mode.StuckInCreature) PulledOutOfStuckObject();
            stuckInObject = null;
            stuckInAppendage = null;
            setRotation = null;
            stuckInWall = null;
            ChangeMode(Weapon.Mode.Free);
            firstChunk.vel = Vector2.zero;
            ClearTether();
            RestorePhysics();
            return;
        }

        finally
        {
            reelCheckpoint.Restore(Tether);
        }

        // 暂停只停绳力，不能让本体随机翻滚绕过尾锚扫掠；同代自由矛的原生旋转也需验收。
        if (freeBefore && mode == Weapon.Mode.Free && grabbedBy.Count == 0 && !_reelingPose
            && nativeTether is { IsLocal: true } && ReferenceEquals(Tether, nativeTether)
            && nativeTether.Generation == nativeGeneration && Finite(nativePosition) && Finite(nativeRotation))
        {
            if (_tipMotionWorld == null || _tipMotionWorld.Room != room)
                _tipMotionWorld = new RoomRopeCollisionWorld(room);
            _tipMotionWorld.BeginRouteFrame(_tipMotionConfig);
            var arm = nativeRotation.normalized * (SpearSpriteLength * 0.5f);
            var travel = firstChunk.pos - nativePosition;
            float radius = nativeTether.Config.Thickness + nativeTether.Config.WrapPadding + 0.04f;
            var allowed = _tipMotionGuard.ClipShaftTravel(_tipMotionWorld, nativePosition - arm,
                nativePosition + arm, travel, radius);
            if ((travel - allowed).sqrMagnitude > 0.000001f)
            {
                firstChunk.pos = nativePosition + allowed;
                firstChunk.vel = RopeTipMotionGuard.SurfaceMotion(firstChunk.vel, travel - allowed, 0.02f);
            }
        }
        GuardNativeRopeRotation(nativeTether, nativeGeneration, nativeRotation);
        // Native surfaceFriction has different meanings on flat tiles and slopes.
        // Additional passive floor damping preserves airborne momentum and winch traction.
        if (mode == Weapon.Mode.Free && grabbedBy.Count == 0 && !_reelingPose
            && firstChunk.ContactPoint.y < 0 && GroundSlideFriction > 0f
            && Tether?.Winching != true && RopeSyncBridge.IsLocal(this))
            firstChunk.vel = RopeTipMotionGuard.SurfaceMotion(firstChunk.vel, new Vector2(0f,-1f), GroundSlideFriction);
        if (grabbedBy.Count > 0) _deferredBegin.Cancel();
        else
        {
            if (Tether is { IsLocal: true } && !_reelingPose) FitShaft();
            _deferredBegin.CompleteBodyUpdate();
        }
        SyncDebugOverlay();
        SyncRenderer();

        // 远端的 Thrown 不会被重放，tether 由 RopeSyncBridge.ApplyRemote 懒创建；
        // 单机下不自动创建，避免从存档恢复的插墙矛凭空多出一条绳。
        if (Tether is null || room is null || grabbedBy.Count > 0)
        {
            if (Tether is not null) ClearTether();
            return;
        }

        if (!Tether.IsActive)
        {
            ClearTether();
            RestorePhysics();
            return;
        }
        // 远端端点和形状只来自ApplySnapshot，不能用本地玩家/矛位置覆盖。
        if (!Tether.IsLocal) return;
        bool recall = _owner is not null && !_owner.slatedForDeletetion && _owner.room == room
                      && !_owner.inShortcut && _owner.enteringShortCut is null && _owner.input[0].pckp;
        var tether = Tether;
        tether.Update(eu, recall);
        if (ReferenceEquals(Tether, tether) && tether.IsActive && tether.RouteSuspended)
        {
            firstChunk.vel = SurfaceMotion(firstChunk.vel, tether.Config.TipSlideFriction);
            if (_wallSlideTicks > 0) _wallSlideTicks--;
        }
    }

    private void UpdateTetherState()
    {
        var tether = Tether;
        if (tether is null || !tether.IsLocal) return;
        if (_owner is null || _owner.slatedForDeletetion || (_owner.room != room && !_owner.inShortcut))
        {
            // 已离开管道并跨房间时保留矛在原房间，不搬运 abstract 对象、不混用坐标。
            LogReturnGuard("主人已失效或已跨房间，停止收回并保留原房间矛");
            ClearTether();
            RestorePhysics();
            return;
        }
        if (!_autoReel && (_owner.enteringShortCut is not null || _owner.inShortcut))
            BeginAutoReel();
        if (!ReferenceEquals(Tether, tether)) return;
        // 在入口前用短促的加速收线，最晚在原生运输开始时交还抓握。
        if (_autoReel && tether.State == RopeTetherState.Reeling)
            tether.AdvanceEntryReel(++_entryTick, _owner.inShortcut);
        if (!ReferenceEquals(Tether, tether)) return;
        if (_creatureTetherTarget is not null &&
            (mode != Weapon.Mode.StuckInCreature || !ReferenceEquals(stuckInObject, _creatureTetherTarget)
             || !ReferenceEquals(stuckInAppendage, _creatureTetherAppendage)
             || !HasValidCreatureAnchor(out _)))
        {
            _creatureTetherTarget = null;
            _creatureTetherAppendage = null;
            tether.DetachAnchor();
            if (!ReferenceEquals(Tether, tether)) return;
        }
        if (tether.State == RopeTetherState.Flying)
        {
            if (mode == Weapon.Mode.StuckInCreature && HasValidCreatureAnchor(out _))
            {
                _creatureTetherTarget = stuckInObject;
                _creatureTetherAppendage = stuckInAppendage;
                // chunk 只保障 Spear.Update 的辅助访问；实际绳锚点始终是矛尾。
                tether.AttachToObjectPoint(stuckInObject, SpearTailPos);
            }
            else if (mode == Weapon.Mode.StuckInWall)
                tether.AttachFromTip();
            else if (mode == Weapon.Mode.Free)
            {
                // 落地和反弹仍是自由矛，不能把接触地面当作插入墙体。
                tether.AttachFromTip();
                tether.DetachAnchor();
            }
            if (!ReferenceEquals(Tether, tether)) return;
        }
        if (_autoReel && tether.State != RopeTetherState.Reeling)
        {
            _autoReel = false;
            _pipeMouth = null;
        }
        if (tether.State != RopeTetherState.Reeling)
            tether.Origin = _autoReel && _pipeMouth.HasValue ? _pipeMouth.Value : OwnerPos();
    }

    private void UpdateTetherPose()
    {
        if (Tether is null || !Tether.IsLocal) return;
        if (_reelingPose && Tether.State == RopeTetherState.Reeling)
        {
            firstChunk.collideWithTerrain = false;
            firstChunk.goThroughFloors = true;
            if (Tether.ReelDirection.sqrMagnitude > 0.001f) rotation = Tether.ReelDirection;
            // 收回的形状没有时间插值，矛本身也不插值旧pivot/旧朝向制造接头偏移。
            pivotAtTip = lastPivotAtTip = false;
            lastRotation = rotation;
            setRotation = rotation;
            rotationSpeed = 0f;
            _angVel = 0f;
        }
        else
        {
            var tether = Tether;
            int generation = tether.Generation;
            TryCornerRetreat();
            if (!ReferenceEquals(Tether, tether) || tether.Generation != generation || !tether.IsActive) return;
            ApplyRopeTorque();
        }
    }

    private void TryCornerRetreat()
    {
        var tether = Tether;
        bool blocked = _tailRotationBlocked;
        _tailRotationBlocked = false;
        if (tether is null || room is null || mode != Weapon.Mode.Free || grabbedBy.Count != 0
            || !firstChunk.collideWithTerrain || tether.State is not (RopeTetherState.Flying or RopeTetherState.Dragging)) return;
        var cp = firstChunk.ContactPoint;
        if (!blocked && cp.x == 0 && cp.y == 0) return;
        int generation = tether.Generation;
        try
        {
            if (_tipMotionWorld is null || _tipMotionWorld.Room != room)
                _tipMotionWorld = new RoomRopeCollisionWorld(room);
            _tipMotionWorld.BeginFrame(_tipMotionConfig, this, _owner, stuckInObject);
            if (!ReferenceEquals(Tether, tether) || tether.Generation != generation) return;
            tether.TryCornerRetreat(_tipMotionWorld, _tipMotionGuard,
                Math.Max(0.1f, tether.Config.Thickness) + Math.Max(0f, tether.Config.WrapPadding),
                new Vector2(cp.x, cp.y), blocked);
        }
        catch (Exception ex)
        {
            if (_rotationGuardLogs < 3)
            {
                _rotationGuardLogs++;
                Debug.Log("[RopeSpear] 有界贴角回退已拒绝: " + ex.GetType().Name);
            }
        }
    }

    private bool HasValidCreatureAnchor(out string reason)
    {
        reason = "附着对象已失效或已离开当前房间";
        var target = stuckInObject;
        if (target is null || target.slatedForDeletetion || room is null || target.room != room
            || target.abstractPhysicalObject.realizedObject != target) return false;
        reason = "附着旋转或墙锚点非有限值";
        if (!Finite(stuckRotation) || (stuckInWall.HasValue && !Finite(stuckInWall.Value))) return false;
        if (stuckInAppendage is not null)
        {
            if (!HasValidAppendage(target, stuckInAppendage, out reason)) return false;
            // 本体的 appendage 分支保留真实几何，但分支尾部仍无条件访问 stuckInChunk。
            if (!HasSafeStuckChunk(target))
            {
                reason = "合法 appendage 缺少可安全恢复的辅助 chunk";
                if (StuckChunkIndexField is null || target.bodyChunks is null) return false;
                int safeIndex = -1;
                for (int i = 0; i < target.bodyChunks.Length; i++)
                    if (IsSafeChunk(target, i))
                    {
                        safeIndex = i;
                        break;
                    }
                if (safeIndex < 0) return false;
                StuckChunkIndexField.SetValue(this, safeIndex);
            }
            reason = string.Empty;
            return true;
        }
        reason = "命中 chunk 的索引、对象身份或数值不合法";
        if (!HasSafeStuckChunk(target)) return false;
        reason = string.Empty;
        return true;
    }

    private bool HasSafeStuckChunk(PhysicalObject target) =>
        StuckChunkIndexField?.GetValue(this) is int index && IsSafeChunk(target, index);

    private static bool IsSafeChunk(PhysicalObject target, int index)
    {
        var chunks = target.bodyChunks;
        if (chunks is null || index < 0 || index >= chunks.Length) return false;
        var chunk = chunks[index];
        return chunk is not null && ReferenceEquals(chunk.owner, target) && chunk.index == index
            && Finite(chunk.pos) && Finite(chunk.vel) && Finite(chunk.Rotation)
            && Finite(chunk.mass) && chunk.mass > 0f && Finite(chunk.rad) && chunk.rad >= 0f;
    }

    private static bool HasValidAppendage(PhysicalObject target, PhysicalObject.Appendage.Pos pos,
        out string reason)
    {
        reason = "appendage 不属于当前对象的现有集合";
        var appendage = pos.appendage;
        if (appendage is null || !ReferenceEquals(appendage.owner, target) || target.appendages is null
            || appendage.appIndex < 0 || appendage.appIndex >= target.appendages.Count
            || !ReferenceEquals(target.appendages[appendage.appIndex], appendage)) return false;
        reason = "appendage segments、prevSegment 或插值比例不合法";
        var segments = appendage.segments;
        if (segments is null || segments.Length < 2 || pos.prevSegment < 0
            || pos.prevSegment >= segments.Length - 1 || !Finite(pos.distanceToNext)
            || pos.distanceToNext < 0f || pos.distanceToNext > 1f) return false;
        foreach (var segment in segments)
            if (!Finite(segment)) return false;
        if (!Finite(appendage.OnAppendagePosition(pos)) || !Finite(appendage.OnAppendageDirection(pos)))
            return false;
        reason = string.Empty;
        return true;
    }

    private void ReleaseInvalidCreatureAnchor(string reason)
    {
        if (_anchorGuardLogs < 3)
        {
            _anchorGuardLogs++;
            Debug.Log("[RopeSpear] 安全脱离生物附着: " + reason);
        }
        ReleaseWallStick();
        stuckInObject = null;
        stuckInAppendage = null;
        setRotation = null;
        stuckInWall = null;
        ChangeMode(Weapon.Mode.Free);
        RestorePhysics();
        var tether = Tether;
        _creatureTetherTarget = null;
        _creatureTetherAppendage = null;
        if (tether is { IsLocal: true, State: RopeTetherState.Attached }) tether.DetachAnchor();
    }

    private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    private static bool Finite(Vector2 value) => Finite(value.x) && Finite(value.y);

    private static bool IsNullableValueException(InvalidOperationException ex)
    {
        var declaringType = ex.TargetSite?.DeclaringType;
        return (declaringType is not null && declaringType.IsGenericType
                && declaringType.GetGenericTypeDefinition() == typeof(Nullable<>))
            || (ex.StackTrace?.IndexOf("System.Nullable`1", StringComparison.Ordinal) ?? -1) >= 0
            || (ex.StackTrace?.IndexOf("ThrowInvalidOperationException_InvalidOperation_NoValue", StringComparison.Ordinal) ?? -1) >= 0
            || ex.Message.IndexOf("Nullable object must have a value", StringComparison.Ordinal) >= 0;
    }

    /// <summary>
    /// 扭矩 / 朝向：完全由「力」驱动，不读绳子的方向或位置。
    ///
    /// (1) 绳张力 F 作用在**矛尾**（偏离质心 r），力矩 τ = r × F 决定角加速度；
    /// (2) 矛被绳吊在半空时，重力作用在质心、绳的悬挂点在矛尾 —— 这是一个重力摆，
    ///     稳定平衡是「矛尾在上、矛尖朝下」。
    ///
    /// 关键：**自己积分角度并写 setRotation，不用 rotationSpeed**。
    /// 本体 Weapon.Update(Weapon.cs:142-152) 里 setRotation 优先于 rotationSpeed；
    /// 而 Spear.Update 在 Free 态的 SetRandomSpin / landing 分支会直接改 rotation，
    /// 只写 rotationSpeed 会被抢掉（实测三轮矛尖都朝上就是这么来的）。
    /// 姿态只在尾部完整旋转弧验收后应用；贴墙切向摩擦不代替原生平移碰撞。
    /// </summary>
    private void ApplyRopeTorque()
    {
        var tether = Tether;
        if (tether is { IsActive: true } && tether.State != RopeTetherState.Reeling)
        {
            // 暂停也保留原生接触面的运动限制；只暂停未认证绳力，不关掉切向滑动。
            firstChunk.vel = SurfaceMotion(firstChunk.vel, tether.Config.TipSlideFriction);
            if (_wallSlideTicks > 0) _wallSlideTicks--;
        }
        if (tether is null || tether.State == RopeTetherState.Reeling || !tether.HasCurrentRoute
            || !ReferenceEquals(Tether, tether))
        {
            _angVel *= 0.35f;
            _tipForce = Vector2.zero;
            return;
        }
        // 插墙 / 插生物时朝向由本体固定，不接管。
        if (mode == Weapon.Mode.StuckInWall || mode == Weapon.Mode.StuckInCreature)
        {
            _angVel = 0f;
            return;
        }

        // 压住本体 Free 态的随机翻滚 / 落地强制平放，否则会盖掉我们写的姿态。
        SpinningField?.SetValue(this, false);
        StillCounterField?.SetValue(this, 0);

        var cfg = tether.Config;
        // 尾端受到的同一冲量产生角动量。匀质细杆绕当前支点的惯量用平行轴定理换算。
        float pivot = pivotAtTip ? 0.85f : 0.5f;
        float length = SpearSpriteLength;
        float inertiaPerMass = length * length * (1f / 12f + (pivot - 0.5f) * (pivot - 0.5f));
        var lever = -rotation.normalized * (length * pivot);
        float torque = lever.x * _tipForce.y - lever.y * _tipForce.x;
        _angVel += torque / inertiaPerMass * Mathf.Rad2Deg * (cfg.TorqueScale / 300f);
        _tipForce = Vector2.zero;
        _angVel *= firstChunk.ContactPoint.y < 0 ? 0.76f : 0.88f;
        if (Mathf.Abs(_angVel) < 0.02f) _angVel = 0f;
        _angVel = Mathf.Clamp(_angVel, -25f, 25f);

        var curDir = rotation.sqrMagnitude > 0.001f ? rotation.normalized : Vector2.up;
        if (room is null) return;
        float requested = _angVel;
        var nextDir = LimitRopeRotation(curDir, requested, cfg, out var applied);
        if (Math.Abs(applied) + 0.001f < Math.Abs(requested)) _angVel = applied * 0.35f;
        if ((mode != Weapon.Mode.Free || pivotAtTip) && !ClearLine(firstChunk.pos - nextDir * (SpearSpriteLength * pivot),
            firstChunk.pos + nextDir * (SpearSpriteLength * (1f - pivot)), cfg.Thickness + cfg.WrapPadding + 0.05f)) { _angVel = 0f; return; }
        rotation = nextDir;
        setRotation = new Vector2?(nextDir);     // 最高优先级，压过 SetRandomSpin
        rotationSpeed = 0f;
    }

    private void GuardNativeRopeRotation(RopeTether? tether, int generation, Vector2 previous)
    {
        if (tether is null || !ReferenceEquals(Tether, tether) || tether.Generation != generation
            || tether.RegistrationSuperseded || !tether.IsActive || tether.State == RopeTetherState.Reeling || grabbedBy.Count > 0
            || mode == Weapon.Mode.StuckInWall || mode == Weapon.Mode.StuckInCreature
            || !Finite(previous) || previous.sqrMagnitude < 0.0001f) return;
        bool local = tether.IsLocal;
        if (!local || !ReferenceEquals(Tether, tether) || tether.Generation != generation
            || tether.RegistrationSuperseded || !tether.IsActive) return;
        var start = previous.normalized;
        var next = Finite(rotation) && rotation.sqrMagnitude > 0.0001f ? rotation.normalized : start;
        float cross = start.x * next.y - start.y * next.x;
        float angle = Mathf.Atan2(cross, Vector2.Dot(start, next)) * Mathf.Rad2Deg;
        // 本体可在落地/随机翻滚中请求180度；一次不允许超过守卫的有界90度旋转。
        angle = Mathf.Clamp(angle, -90f, 90f);
        var guarded = LimitRopeRotation(start, angle, tether.Config, out _);
        rotation = guarded;
        setRotation = guarded;
        rotationSpeed = 0f;
    }

    private Vector2 LimitRopeRotation(Vector2 direction, float angle, RopeTetherConfig cfg, out float applied)
    {
        applied = 0f;
        if (angle == 0f || room is null) return direction;
        try
        {
            if (_tipMotionWorld is null || _tipMotionWorld.Room != room)
                _tipMotionWorld = new RoomRopeCollisionWorld(room);
            // 武器尾部仍尊重实体/单向平台；绳索地形开关不能取消真实武器守卫。
            _tipMotionWorld.BeginFrame(_tipMotionConfig, this, _owner, stuckInObject);
            float tailPivot = pivotAtTip ? 0.85f : 0.5f;
            var result = _tipMotionGuard.LimitRotation(_tipMotionWorld, firstChunk.pos, direction, angle,
                SpearSpriteLength * tailPivot, Math.Max(0.1f, cfg.Thickness) + Math.Max(0f, cfg.WrapPadding), out applied, fullShaft: mode == Weapon.Mode.Free && !pivotAtTip);
            if (_tipMotionGuard.Failure.Length == 0 && Math.Abs(applied) + 0.001f < Math.Abs(angle))
                _tailRotationBlocked = true;
            return result;
        }
        catch (Exception ex)
        {
            // 准备查询的异常也不能让物品更新越过保护；保留原方向、不瞬移、不释放连接。
            if (_rotationGuardLogs < 3)
            {
                _rotationGuardLogs++;
                Debug.Log("[RopeSpear] 尾锚旋转已暂停: " + ex.GetType().Name + ": " + ex.Message);
            }
            return direction;
        }
    }

    /// <summary>联机桥在远端发现没有 tether 时调用。</summary>
    internal static void EnsureRemoteFor(PhysicalObject tip, RopeSyncSnapshot snap)
    {
        if (tip is not RopeSpear spear || spear.room is null || spear.slatedForDeletetion
            || spear.abstractPhysicalObject.realizedObject != spear || RopeSyncBridge.IsLocal(tip)
            || !snap.IsValidForRoom(spear.room.abstractRoom.index)
            || (RopeTetherState)snap.State is not (RopeTetherState.Flying or RopeTetherState.Attached
                or RopeTetherState.Reeling or RopeTetherState.Dragging)) return;
        var owner = spear.thrownBy as Player;
        spear._throwHand = -1;
        spear._owner = owner;
        spear.StartTether(owner, remote: true, remoteOrigin: snap.Origin);
    }

    private void StartTether(Player? owner, bool remote = false, Vector2? remoteOrigin = null)
    {
        if (room is null || slatedForDeletetion || remote == RopeSyncBridge.IsLocal(this)) return;
        ClearTether();
        if (Tether is not null || room is null || slatedForDeletetion) return;

        // 关键：F9 的 SlugcatGrab 不会触发 PickedUp（本体只在 pickUpCandidate 流程里调），
        // 所以 _owner 必须在这里落盘，否则 Update 首帧会因 _owner == null 把绳子清掉，
        // 表现为「第一次投掷没绳、捡起来再投才有」。
        if (owner is not null) _owner = owner;
        _ropeHand = _throwHand is 0 or 1 ? 1 - _throwHand : 1;

        _weaponConfig = CreateConfig();
        if (!remote) FitShaft();
        var origin = remote ? remoteOrigin ?? firstChunk.pos : OwnerPos();
        Tether = new RopeTether(room, this, origin, _weaponConfig);
        RopeSpearProductionPolicy.Apply(Tether);
        // 核心库只认「锚点委托」：这里注入矛尾，另一端的 Origin 由 OwnerPos() 给手部坐标。
        Tether.TipAnchor = SpearTailPos;
        Tether.CanCatch = () => _owner != null && _owner.room == room && _owner.FreeHand() >= 0
            && Vector2.Distance(firstChunk.pos, _owner.mainBodyChunk.pos) < 49f
            && ClearLine(firstChunk.pos, _owner.mainBodyChunk.pos, 2f);
        Tether.OwnerHandIndex = (byte)_ropeHand;
        Tether.OwnerBodyChunk = () => _owner is not null && _owner.room == room ? _owner.mainBodyChunk : null;
        Tether.BeforeStateUpdate = UpdateTetherState;
        Tether.BeforeRopeSolve = UpdateTetherPose;
        Tether.ReelStarted += OnReelStarted;
        Tether.Returned += OnReturned;
        Tether.AnchorPulled += OnAnchorPulled;
        Tether.TipForce += OnTipForce;
        Tether.RouteRejected += OnRouteRejected;
        Tether.ConnectionBroken += OnRouteRejected;
        Tether.IsRemote = remote;
        _tetherRemoteIdentity = remote;
        _angVel = 0f;
        _tipForce = Vector2.zero;

        // 远端只创建容器，完整链由 ApplySnapshot 回放，Update 不运行求解。
        var tether = Tether;
        tether.Begin(origin);
        if (!ReferenceEquals(Tether, tether) || !tether.IsActive || room != tether.Room) return;

        _renderer = new RopeRenderer(room, tether);
        room.AddObject(_renderer);
    }

    /// <summary>玩家把矛从墙上拉松：恢复自由物理，之后由 RopeTether.ApplyDrag 拖着走。</summary>
    private void OnAnchorPulled(RopeTether tether)
    {
        if (!ReferenceEquals(Tether, tether)) return;
        _creatureTetherTarget = null;
        _creatureTetherAppendage = null;
        _releasedWallNormal = mode == Weapon.Mode.StuckInWall && Finite(rotation) ? rotation.normalized : Vector2.zero;
        _wallSlideTicks = _releasedWallNormal.sqrMagnitude > 0f ? 3 : 0;
        ReleaseWallStick();
        ChangeMode(Weapon.Mode.Free);
        RestorePhysics();
        firstChunk.vel = SurfaceMotion(firstChunk.vel, tether.Config.TipSlideFriction);
        if (_wallSlideTicks > 0) firstChunk.vel -= _releasedWallNormal * 7f;
        else FitShaft();
        rotationSpeed = 0f;
    }

    private void OnReelStarted(RopeTether tether)
    {
        if (!ReferenceEquals(Tether, tether)) return;
        _creatureTetherTarget = null;
        _creatureTetherAppendage = null;
        _reelingPose = true;
        ReleaseWallStick();
        ChangeMode(Weapon.Mode.Free);
        pivotAtTip = lastPivotAtTip = false;
        ChangeOverlap(false);
        firstChunk.collideWithTerrain = false;
        firstChunk.goThroughFloors = true;
        SetLocalGravity(0f);
        rotationSpeed = 0f;
    }

    private void OnReturned(RopeTether tether)
    {
        if (!ReferenceEquals(Tether, tether)) return;
        bool wasAuto = _autoReel;
        _autoReel = false;
        _pipeMouth = null;
        RestorePhysics();
        TryReturnToHand(allowShortcut: wasAuto);
        if (ReferenceEquals(Tether, tether)) ClearTether();
    }

    private bool TryReturnToHand(bool allowShortcut)
    {
        var owner = _owner;
        if (owner is null || owner.slatedForDeletetion || room is null || slatedForDeletetion
            || (owner.room != room && !(allowShortcut && owner.inShortcut)))
        {
            LogReturnGuard("收回时主人不在同房间且不在管道，保留矛原位置");
            return false;
        }
        int hand = owner.FreeHand();
        if (_throwHand >= 0 && _throwHand < owner.grasps.Length && owner.grasps[_throwHand] is null)
            hand = _throwHand;
        if (hand < 0 || hand >= owner.grasps.Length || grabbedBy.Count > 0)
        {
            LogReturnGuard("收回时没有可用抓握，恢复自由物理");
            return false;
        }
        owner.SlugcatGrab(this, hand);
        var grasp = owner.grasps[hand];
        if (grasp is null || !ReferenceEquals(grasp.grabbed, this) || !grabbedBy.Contains(grasp))
        {
            LogReturnGuard("SlugcatGrab 未建立预期 grasp，保留矛并恢复自由物理");
            return false;
        }
        firstChunk.vel = Vector2.zero;
        // 跨房间但仍在管道时只建立 grasp，运输和坐标迁移完全交给游戏。
        if (owner.room == room && room is not null)
            firstChunk.MoveFromOutsideMyUpdate(evenUpdate, owner.mainBodyChunk.pos);
        return true;
    }

    private void LogReturnGuard(string reason)
    {
        if (_returnGuardLogs >= 3) return;
        _returnGuardLogs++;
        Debug.Log("[RopeSpear] 安全收回边界: " + reason);
    }

    private void BeginAutoReel()
    {
        _entryTick = 0;
        var tether = Tether;
        if (tether is null || !tether.IsLocal) return;
        if (tether.State == RopeTetherState.Reeling)
        {
            _pipeMouth = tether.Origin;
            _autoReel = true;
            return;
        }
        // 状态不对就播不了动画，只在可验证的同房间 / 管道窗口尝试抓握。
        if (tether.State is not (RopeTetherState.Flying or RopeTetherState.Attached
            or RopeTetherState.Dragging))
        {
            AutoReturnToHand();
            return;
        }

        // 这是入口前最后认证外侧锚点，不是精确入口几何；不混用管道内/新房间身体坐标。
        Vector2 mouth = tether.Origin;

        _pipeMouth = mouth;
        tether.Origin = mouth;
        _autoReel = true;
        tether.StartReel(force: true);      // → OnReelStarted：脱墙、切 Reeling 物理
        if (!ReferenceEquals(Tether, tether)) return;
        _autoReel = tether.State == RopeTetherState.Reeling;
        // 受阻连接不能用立即抓握兜底跨墙搬运矛；矛留在原房间。
        if (!_autoReel)
        {
            if (tether.RouteSuspended) { RestorePhysics(); ClearTether(); }
            else AutoReturnToHand();
        }
    }

    /// <summary>无法播放动画时只尝试合法抓握，失败则留在原房间恢复物理。</summary>
    private void AutoReturnToHand()
    {
        var tether = Tether;
        if (tether is null || !tether.IsLocal) return;
        ReleaseWallStick();
        if (mode == Weapon.Mode.StuckInWall || mode == Weapon.Mode.StuckInCreature)
            ChangeMode(Weapon.Mode.Free);
        RestorePhysics();
        TryReturnToHand(allowShortcut: true);
        if (ReferenceEquals(Tether, tether)) ClearTether();
    }

    public override void ChangeMode(Weapon.Mode newMode)
    {
        if (newMode != Weapon.Mode.StuckInWall && newMode != Weapon.Mode.StuckInCreature)
            ReleaseWallStick();
        base.ChangeMode(newMode);
        // 本体只在Update前段刷新pivot，晚于该点的模式切换必须同步真实当前绘制锚点。
        pivotAtTip = newMode == Weapon.Mode.Thrown || newMode == Weapon.Mode.StuckInCreature;
    }

    private void ReleaseWallStick()
    {
        // ChangeMode 只清 stuckInWall，却不清延迟 addPoles；必须先取消待执行的梁注册。
        AddPolesField?.SetValue(this, false);
        if (hasHorizontalBeamState)
        {
            if (room is not null || !stuckInWall.HasValue) resetHorizontalBeamState();
            else hasHorizontalBeamState = false;
        }
        if (mode != Weapon.Mode.StuckInWall) return;
        if (abstractSpear is not null) abstractSpear.stuckInWallCycles = 0;
        firstChunk.collideWithTerrain = true;
    }

    private void RestorePhysics()
    {
        ChangeOverlap(true);
        doNotTumbleAtLowSpeed = false;
        firstChunk.goThroughFloors = false;
        firstChunk.collideWithTerrain = true;
        SetLocalGravity(0.9f);
        _reelingPose = false;
    }

    private readonly System.Collections.Generic.List<RopeCollider> _nearby = new();
    private bool ClearLine(Vector2 a, Vector2 b, float radius)
    {
        if (room == null || !Finite(a) || !Finite(b)) return false;
        if (_tipMotionWorld == null || _tipMotionWorld.Room != room)
            _tipMotionWorld = new RoomRopeCollisionWorld(room);
        _tipMotionWorld.BeginRouteFrame(_tipMotionConfig);
        _nearby.Clear();
        var margin = new Vector2(radius, radius);
        _tipMotionWorld.Query(Vector2.Min(a, b) - margin, Vector2.Max(a, b) + margin, _nearby);
        foreach (var tile in _nearby)
            if (RopeCollisionGeometry.Distance(a, b, tile, out _, out _, out _) < radius) return false;
        return true;
    }

    // BodyChunk 只代表矛的中心。落地、碰墙或切换 pivot 后，尾端可能比中心先进入地形。
    private void FitShaft()
    {
        if (mode != Weapon.Mode.Free && mode != Weapon.Mode.Thrown) return;
        var center = firstChunk.pos;
        float radius = (Tether?.Config ?? _weaponConfig).Thickness + (Tether?.Config ?? _weaponConfig).WrapPadding + 0.015f;
        float arm = SpearSpriteLength * (pivotAtTip ? 0.85f : 0.5f);
        // 原版插墙的矛尖位于墙内，拔出时只允许它沿原方向退出来。
        bool Fits(Vector2 d) => ClearLine(center - d * arm,
            _wallSlideTicks > 0 ? center : center + d * (SpearSpriteLength - arm), radius);
        if (Fits(rotation)) return;
        float angle = Custom.VecToDeg(rotation);
        for (int i = 1; i <= 36; i++)
        {
            var d = Custom.DegToVec(angle + i * 5f);
            if (!Fits(d))
            {
                d = Custom.DegToVec(angle - i * 5f);
                if (!Fits(d)) continue;
            }
            rotation = d;
            setRotation = d;
            rotationSpeed = _angVel = 0f;
            return;
        }
    }

    /// <summary>发射端为持绳手的位置，空手时采用与手臂绘制相同的握绳姿态。</summary>
    private Vector2 OwnerPos()
    {
        var player = _owner ?? (thrownBy as Player);
        if (player is null || player.slatedForDeletetion || player.room != room
            || player.inShortcut || player.enteringShortCut is not null)
            return Tether?.Origin ?? _lastSameRoomOrigin ?? firstChunk.pos;
        _ropeHand = RopeSpearDecoration.SelectRopeHand(player, _ropeHand);
        if (Tether is not null) Tether.OwnerHandIndex = (byte)_ropeHand;
        Vector2 origin = RopeSpearDecoration.ActiveHandPosition(player, _ropeHand);
        // 手的动画偶尔伸进墙里，沿手臂找离手最近且留有绳宽的连接点。
        var shoulder = player.mainBodyChunk.pos;
        float radius = (Tether?.Config ?? _weaponConfig).Thickness + (Tether?.Config ?? _weaponConfig).WrapPadding + 0.08f;
        // 斜坡或贴角时，身体中心也可能没有足够的线宽净空。
        if (!ClearLine(shoulder, shoulder, radius) && player.bodyChunks.Length > 1)
        {
            var hip = player.bodyChunks[1].pos;
            if (Vector2.Distance(hip, shoulder) < 35f && ClearLine(hip, hip, radius)) shoulder = hip;
        }
        if (!ClearLine(shoulder, origin, radius))
        {
            float lo = 0f, hi = 1f;
            for (int k = 0; k < 8; k++)
            {
                float mid = (lo + hi) * 0.5f;
                if (ClearLine(shoulder, Vector2.Lerp(shoulder, origin, mid), radius)) lo = mid;
                else hi = mid;
            }
            origin = Vector2.Lerp(shoulder, origin, lo);
        }
        _lastSameRoomOrigin = origin;
        return origin;
    }

    // Both renderers consume the same certified/interpolated path. In a suspended
    // frame keep the last origin so the hand does not jump to the head.
    internal static bool TryGetDrawingHand(Player player, float timeStacker, out int hand, out Vector2 position)
    {
        foreach (var tether in RopeSyncBridge.ActiveForDrawing)
        {
            if (tether.Tip is not RopeSpear spear || !tether.IsActive || tether.Room != player.room
                || spear.slatedForDeletetion || tether.State == RopeTetherState.Reeling
                || !ReferenceEquals(spear._owner ?? spear.thrownBy as Player, player)) continue;
            int index = tether.OwnerHandIndex;
            if (index < 0 || index > 1 || player.grasps[index] != null) continue;
            var visual = tether.Visual;
            Vector2 origin = tether.Origin;
            if (visual != null && visual.CopySecondaryRenderPath(HandRenderPath, timeStacker) >= 2)
                origin = HandRenderPath[0];
            if (!Finite(origin) || (origin-player.mainBodyChunk.pos).sqrMagnitude > 70f*70f) continue;
            hand = index;
            position = origin;
            return true;
        }
        hand = -1;
        position = default;
        return false;
    }

    /// <summary>找握着这把矛的手；投出后 grasp 已释放时退回空手。</summary>
    private int ResolveThrowHand(Player player)
    {
        for (var i = 0; i < player.grasps.Length; i++)
            if (player.grasps[i]?.grabbed == this) return i;
        return player.FreeHand();
    }

    /// <summary>
    /// 矛尾坐标，即绳子在矛这一端的连接点。本体 Spear 绘制时（Spear.cs:1149/1166）
    /// pivot = firstChunk.pos 位于「从矛尾端算起的 anchorY 处」：Thrown/StuckInCreature = 0.85，
    /// 其余 = 0.5；矛精灵全高 52px（半长 26）。故矛尾 = firstChunk.pos 沿 -rotation 偏移 anchorY*全长。
    ///
    /// 返回真实几何尾部，不做低通；端点平滑会产生连接缝隙并抹掉真实运动。
    /// 绘制使用完整认证几何路线；嵌墙候选暂停显示与受力，不添加视觉接头。
    /// 这里也不参与朝向逻辑 —— 朝向只由 <see cref="ApplyRopeTorque"/> 的力矩决定。
    /// </summary>
    private Vector2 SpearTailPos()
    {
        float anchorY = pivotAtTip ? 0.85f : 0.5f;
        var dir = rotation.sqrMagnitude > 0.001f ? rotation.normalized : Vector2.up;
        return firstChunk.pos - dir * (SpearSpriteLength * anchorY);
    }

    private Vector2 SurfaceMotion(Vector2 motion, float friction)
    {
        var cp = firstChunk.ContactPoint;
        if (cp.x != 0) motion = RopeTipMotionGuard.SurfaceMotion(motion, new Vector2(cp.x, 0f), friction);
        if (cp.y != 0) motion = RopeTipMotionGuard.SurfaceMotion(motion, new Vector2(0f, cp.y), friction);
        if (cp.x == 0 && cp.y == 0 && _wallSlideTicks > 0)
            motion = RopeTipMotionGuard.SurfaceMotion(motion, _releasedWallNormal, friction);
        return motion;
    }

    private void OnTipForce(Vector2 force)
    {
        var tether = Tether;
        if (tether is null || !tether.HasCurrentRoute || !ReferenceEquals(tether, Tether)) return;
        _tipForce += force;
    }

    private void OnRouteRejected(RopeTether tether)
    {
        if (!ReferenceEquals(Tether, tether)) return;
        int generation = tether.Generation;
        var state = tether.State;
        bool suspended = tether.RouteSuspended;
        if (_routeGuardLogs < 3)
        {
            _routeGuardLogs++;
            // 第一方由基础日志通道接入 BepInEx；不再只写可能缺失的 Unity 日志。
            RopeRuntime.WriteLog("绳索安全边界: " +
                      (suspended ? "认证受阻，保留连接" : "结束连接") +
                      " reason=" + (tether.Broken ? tether.BreakReason : tether.LastRouteFailure) +
                      " state=" + state + " mode=" + mode +
                      " clock=" + (room?.game?.clock ?? -1) +
                      " generation=" + generation + " corners=" + tether.CornerCount);
        }
        // 日志接收器也可能重入新连接；旧拒绝回调不能随后覆盖它的武器姿态。
        if (!ReferenceEquals(Tether, tether) || tether.Generation != generation
            || tether.RegistrationSuperseded || tether.State != state || tether.RouteSuspended != suspended) return;
        // 不让Reeling留下零重力、禁地形碰撞；不瞬移或强接穿墙端点。
        RestorePhysics();
        _tipForce = Vector2.zero;
        _angVel *= 0.35f;
        if (!tether.RouteSuspended && !tether.IsActive) ClearTether();
    }

    /// <summary>按 [Tuning] DebugOverlay 实时增删调试层（红点拐点 / 蓝点控制点 / 绿线骨架）。</summary>
    /// <summary>
    /// 渲染器只创建一次，但它自己会在 Update 里 Destroy（换房间 / tether 失效）。
    /// 旧版 Destroy 之后 _renderer 字段仍非 null、不再重建 → 绳子永久消失，
    /// 而调试层是每帧同步的，所以画面上只剩绿线（17:00 实测）。
    /// 这里每帧兜底重建，与 SyncDebugOverlay 同一套策略。
    /// </summary>
    private void SyncRenderer()
    {
        if (Tether is null || room is null || !Tether.IsActive || grabbedBy.Count > 0) return;
        if (_renderer is not null && _renderer.IsAlive) return;
        _renderer = new RopeRenderer(room, Tether);
        room.AddObject(_renderer);
    }

    private void SyncDebugOverlay()
    {
        bool on = ShowDebugOverlay && Tether is not null && room is not null;
        if (on && _debugOverlay is null)
        {
            _debugOverlay = new RopeDebugOverlay(room!, Tether!);
            room!.AddObject(_debugOverlay);
        }
        else if (!on && _debugOverlay is not null)
        {
            _debugOverlay.Destroy();
            _debugOverlay = null;
        }
    }

    private void ClearTether()
    {
        _deferredBegin.Cancel();
        bool wasReeling = _reelingPose;
        var tether = Tether;
        Tether = null;
        if (tether is not null)
        {
            tether.BeforeStateUpdate = null;
            tether.BeforeRopeSolve = null;
            tether.ReelStarted -= OnReelStarted;
            tether.Returned -= OnReturned;
            tether.AnchorPulled -= OnAnchorPulled;
            tether.TipForce -= OnTipForce;
            tether.RouteRejected -= OnRouteRejected;
            tether.ConnectionBroken -= OnRouteRejected;
        }
        _angVel = 0f;
        _tipForce = Vector2.zero;
        if (_renderer is not null)
        {
            _renderer.Destroy();
            _renderer = null;
        }
        _reelingPose = false;
        _autoReel = false;
        _pipeMouth = null;
        _lastSameRoomOrigin = null;
        _releasedWallNormal = Vector2.zero;
        _wallSlideTicks = 0;
        _tailRotationBlocked = false;
        _creatureTetherTarget = null;
        _creatureTetherAppendage = null;
        if (wasReeling) RestorePhysics();
        if (_debugOverlay is not null)
        {
            _debugOverlay.Destroy();
            _debugOverlay = null;
        }
        // Release 的同步通知可能重入 StartTether，不能随后再清掉新实例。
        tether?.ReleaseFromHost();
    }
}
