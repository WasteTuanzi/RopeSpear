using System;
using System.Collections.Generic;
using System.Linq;
using Tuanzi.RopeSpear;
using UnityEngine;

// 执行真实链接的门面、状态机和桥接代码；Room/BodyChunk 只是显式维护的数据。
// 姿态、模式和物理恢复使用委托模拟，不验证真实 Spear 或 Unity 的更新生命周期。
internal static class RopeRouteRuntimeTests
{
    internal static IEnumerable<(string Name, Action Run)> Cases
    {
        get
        {
            yield return ("runtime-local-begin-certified-publication", LocalBeginCertifiedPublication);
            yield return ("runtime-local-begin-cross-wall-terminal", LocalBeginCrossWallTerminal);
            yield return ("runtime-initial-wall-endpoint-suspended-recover", InitialWallEndpointRecover);
            yield return ("runtime-initial-budget-suspended-real-endpoints-recover", InitialBudgetRecover);
            yield return ("runtime-initial-default-budget-terminal", InitialDefaultBudgetTerminal);
            yield return ("runtime-initial-invalid-inputs-terminal", InitialInvalidInputsTerminal);
            yield return ("runtime-initial-reject-release-begin-replacement-reentry", InitialRejectedReentry);
            yield return ("runtime-initial-reject-recovery-stops-stale-multicast", InitialRejectedRecoveryReentry);
            yield return ("runtime-initial-begin-external-delegate-reentry", InitialBeginDelegateReentry);
            yield return ("runtime-initial-begin-samples-after-owner-authority", InitialBeginSamplesAfterDelegates);
            yield return ("runtime-initial-recovery-preserves-later-certified-history", InitialRecoveryPreservesHistory);
            yield return ("runtime-endpoint-cross-wall-rejected-terminal", EndpointCrossWallRejectedTerminal);
            yield return ("runtime-facade-replay-next-step-rejects-seed", FacadeReplayNextStepRejectsSeed);
            yield return ("runtime-frozen-two-nodes-eight-point-protocol", FrozenTwoNodesEightPointProtocol);
            yield return ("runtime-frozen-shape-no-tightening", FrozenShapeNoTightening);
            yield return ("runtime-render-complete-no-topology-interpolation", RenderCompleteNoTopologyInterpolation);
            yield return ("runtime-remote-wall-replay-zero-query", RemoteWallReplayZeroQuery);
            yield return ("runtime-remote-count-change-retains-containers", RemoteCountChangeRetainsContainers);
            yield return ("runtime-snapshot-origin-committed-shape", SnapshotOriginCommittedShape);
            yield return ("runtime-reel-frozen-arc-pivot-delegates", ReelFrozenArcPivotDelegates);
            yield return ("runtime-reel-insert-obstacle-restores-simulated-flags", ReelInsertObstacleRestoresSimulatedFlags);
            yield return ("runtime-snapshot-callback-begin-generation", SnapshotCallbackBeginGeneration);
            yield return ("runtime-snapshot-callback-release-generation", SnapshotCallbackReleaseGeneration);
            yield return ("runtime-release-terminal-callback-begin-same-instance", ReleaseTerminalCallbackBeginSameInstance);
            yield return ("runtime-release-terminal-callback-new-instance", ReleaseTerminalCallbackNewInstance);
            yield return ("runtime-reject-callback-begin-generation", RejectCallbackBeginGeneration);
            yield return ("runtime-reject-callback-release-generation", RejectCallbackReleaseGeneration);
            yield return ("runtime-reject-terminal-begin-skips-stale-callback", RejectTerminalBeginSkipsStaleCallback);
            yield return ("runtime-before-solve-begin-generation", BeforeSolveBeginGeneration);
            yield return ("runtime-illegal-snapshot-no-state-change", IllegalSnapshotNoStateChange);
            yield return ("runtime-illegal-snapshot-no-lazy-create", IllegalSnapshotNoLazyCreate);
            yield return ("runtime-frozen-budget-restoration-recertifies", FrozenBudgetRestorationRecertifies);
            yield return ("runtime-frozen-query-version-change-rollback", FrozenQueryVersionChangeRollback);
            yield return ("runtime-profiling-log-data-only", ProfilingLogDataOnly);
            yield return ("runtime-tip-anchor-callback-reentry", TipAnchorCallbackReentry);
            yield return ("runtime-owner-callback-reentry", OwnerCallbackReentry);
            yield return ("runtime-returned-terminal-restart-skips-stale-event", ReturnedTerminalRestart);
            yield return ("runtime-snapshot-revision-no-stale-notification", SnapshotRevisionNoStaleNotification);
            yield return ("runtime-start-reel-current-tip-cross-wall", StartReelCurrentTipCrossWall);
            yield return ("runtime-reel-actual-anchor-failure-rolls-back", ReelActualAnchorFailureRollsBack);
            yield return ("runtime-facade-active-zero-allocation", FacadeActiveZeroAllocation);
            yield return ("runtime-object-point-callback-reentry", ObjectPointCallbackReentry);
            yield return ("runtime-snapshot-replacement-no-stale-notification", SnapshotReplacementNoStaleNotification);
            yield return ("runtime-snapshot-superseded-no-publication", SnapshotSupersededNoPublication);
            yield return ("runtime-deferred-begin-committed-pose", DeferredBeginCommittedPose);
            yield return ("runtime-deferred-begin-cancel-reentry", DeferredBeginCancelReentry);
            yield return ("runtime-reel-body-update-checkpoint", ReelBodyUpdateCheckpoint);
            yield return ("runtime-multicast-sink-no-stale-notification", MulticastSinkNoStaleNotification);
            yield return ("runtime-attached-point-start-reel-state-handoff", AttachedPointStartReelStateHandoff);
            yield return ("runtime-complete-reel-authority-reentry", CompleteReelAuthorityReentry);
            yield return ("runtime-suspended-endpoints-no-draw-force-snapshot-recover", SuspendedEndpointsRecover);
            yield return ("runtime-suspended-start-reel-recover-history", SuspendedStartReelRecover);
            yield return ("runtime-suspended-budget-recover-and-invalid-begin", SuspendedBudgetAndInvalidBegin);
            yield return ("runtime-stretch-threshold-grace-reset-clock", StretchThresholdGraceReset);
            yield return ("runtime-stretch-complete-route-and-budget-reset", StretchCompleteRouteAndBudgetReset);
            yield return ("runtime-suspended-reel-restores-physics-recover", SuspendedReelRestoresPhysics);
            yield return ("runtime-force-callback-current-certificate-reentry", ForceCallbackCurrentCertificate);
            yield return ("runtime-suspended-stretch-lower-bound-break", SuspendedStretchLowerBound);
            yield return ("runtime-suspended-and-break-multicast-reentry", SuspendedAndBreakReentry);
            yield return ("runtime-update-lock-before-external-callbacks", UpdateLockBeforeCallbacks);
            yield return ("runtime-update-lock-final-snapshot-callback", SnapshotUpdateLock);
            yield return ("runtime-tip-surface-normal-keeps-tangent", TipSurfaceNormalKeepsTangent);
            yield return ("runtime-tip-rotation-full-arc-finite-block", TipRotationFullArc);
            yield return ("runtime-tip-platform-real-radius-start-side", TipPlatformRealRadiusStartSide);
            yield return ("runtime-tip-platform-interior-arc-blocks", TipPlatformInteriorArcBlocks);
            yield return ("runtime-tip-zero-angle-no-world-access", TipZeroAngleNoWorldAccess);
            yield return ("runtime-tip-world-exception-conservative-state", TipWorldExceptionConservativeState);
            yield return ("runtime-tip-invalid-pose-and-geometry", TipInvalidPoseAndGeometry);
            yield return ("runtime-tip-version-change-before-commit", TipVersionChangeBeforeCommit);
            yield return ("runtime-tip-query-collider-budget-bound", TipQueryColliderBudgetBound);
            yield return ("runtime-tip-room-query-cell-budget", TipRoomQueryCellBudget);
            yield return ("runtime-retreat-last-span-not-player-budget", RetreatLastSpanAndBudget);
            yield return ("runtime-retreat-no-contact-normal-motion-old-route", RetreatEligibility);
            yield return ("runtime-retreat-final-anchor-rollback-history", RetreatFinalAnchorRollback);
            yield return ("runtime-retreat-final-world-failure-rollback", RetreatFinalWorldRollback);
            yield return ("runtime-retreat-illegal-body-current-tail-refused", RetreatIllegalBodyCurrentTail);
            yield return ("runtime-retreat-generation-state-reentry", RetreatGenerationReentry);
            yield return ("runtime-retreat-world-reentry-no-old-move", RetreatWorldReentry);
            yield return ("runtime-retreat-anchor-authority-recursive-budget", RetreatRecursiveBudget);
            yield return ("runtime-retreat-body-tail-full-sweep", RetreatBodyTailSweep);
            yield return ("runtime-retreat-illegal-start-conservative", RetreatIllegalStart);
            yield return ("runtime-retreat-oneway-real-start-side", RetreatOneWaySide);
            yield return ("runtime-retreat-exception-version-budgets", RetreatExceptionVersionBudgets);
            yield return ("runtime-retreat-real-tail-float-nonassociative", RetreatRealTailFloat);
            yield return ("runtime-retreat-tail-endpoint-envelope-certified", RetreatTailEndpointEnvelope);
        }
    }

    private static RopeTether RetreatFixture(Harness h, out Room room)
    {
        room = ReelRoom(); var cfg = Config(); cfg.KeepConnectionOnRouteFailure = true;
        var path = ReelPath(); var tether = h.Create(room, path[^1], path[0], cfg);
        RopeSpearProductionPolicy.Apply(tether);
        tether.Begin(path[0]);
        Check(tether.Rope!.SetFrozenPositions(path, cfg), "回退夹具初始合法绕墙形状");
        tether.Rope.Update(path[0], path[^1], cfg, tether.PaidOutLength);
        tether.AttachFromTip(); tether.DetachAnchor(); cfg.MaxLength = 20f;
        Check(tether.HasCurrentRoute && tether.CornerCount > 0, "回退必须有当前真实固定角路线");
        return tether;
    }

    private static RoomRopeCollisionWorld RetreatWorld(Room room)
    {
        var world = new RoomRopeCollisionWorld(room);
        world.BeginFrame(new RopeTetherConfig { CreatureCollision = false, CollisionLevel = 1f }, null, null, null);
        return world;
    }

    private static void RetreatLastSpanAndBudget()
    {
        using var h = new Harness(); var tether = RetreatFixture(h, out var room);
        var chunk = tether.Tip.firstChunk; var body = chunk.pos; var rope = tether.Rope!;
        var previous = rope.Visual.Point(rope.Visual.Count - 2);
        var towardCorner = (previous - body).normalized;
        var towardOwner = (tether.Origin - body).normalized;
        Check(Vector2.Dot(towardCorner, towardOwner) < 0.99f, "末span与直指玩家的反例未成立");
        var owner = new PhysicalObject(new BodyChunk(tether.Origin, 3f)) { room = room };
        owner.firstChunk.vel = new Vector2(7, 2); var ownerPos = owner.firstChunk.pos;
        tether.OwnerBodyChunk = () => owner.firstChunk;
        chunk.vel = new Vector2(3, 2); var velocity = chunk.vel; var paid = tether.PaidOutLength;
        var guard = new RopeTipMotionGuard(); var world = RetreatWorld(room);
        Check(tether.TryCornerRetreat(world, guard, 0.8f, new Vector2(1, 0), false), "合法几像素回退未发生：" + tether.LastRetreatFailure);
        Point(chunk.pos, body + towardCorner * 3f, "沿真实末span回退", 0.0001f);
        Point(rope.B, chunk.pos, "小回退后实际尾部再认证");
        Point(chunk.vel, velocity, "不伪造离墙速度"); Point(owner.firstChunk.pos, ownerPos, "不移动owner");
        Point(owner.firstChunk.vel, new Vector2(7, 2), "小回退不施加owner力");
        Check(tether.State == RopeTetherState.Dragging && tether.ReelProgress == 1f && tether.PaidOutLength == paid
            && ReferenceEquals(tether.Rope, rope) && tether.HasCurrentRoute && chunk.collideWithTerrain && !chunk.goThroughFloors,
            "回退不能变成持续Reeling、换核心、关地形或改放线");
        var after = chunk.pos; int queries = guard.Queries;
        Check(!tether.TryCornerRetreat(world, guard, 0.8f, new Vector2(1, 0), false), "同tick重复回退消费两轮预算");
        Point(chunk.pos, after, "同tick最多3px"); Check(guard.Queries == queries, "同tick不得再查询");
    }

    private static void RetreatRealTailFloat()
    {
        using var h = new Harness(); var room = new Room(20, 12);
        room.SetTile(4, 2, Room.Tile.TerrainType.Solid);
        var cfg = Config(); cfg.KeepConnectionOnRouteFailure = true;
        var body = new Vector2(259.1795f, 30f); var offset = new Vector2(24.7312f, 0f);
        var tail = body - offset;
        var path = new[] { new Vector2(30, 30), new Vector2(70, 75), new Vector2(110, 75), tail };
        var tether = h.Create(room, body, path[0], cfg); var chunk = tether.Tip.firstChunk;
        tether.TipAnchor = () => chunk.pos - offset;
        RopeSpearProductionPolicy.Apply(tether); tether.Begin(path[0]);
        Check(tether.Rope!.SetFrozenPositions(path, cfg), "浮点尾锚反例必须先拥有合法绕墙形状");
        tether.Rope.Update(path[0], tail, cfg, tether.PaidOutLength);
        tether.AttachFromTip(); tether.DetachAnchor(); cfg.MaxLength = 20f;
        var travel = (tether.Visual!.Point(tether.Visual.Count - 2) - tail).normalized * 3f;
        var predicted = tail + travel; var actual = body + travel - offset;
        Check(!predicted.Equals(actual) && RopeTipMotionGuard.TailEndpointCovered(predicted, actual),
            "必须命中center+travel-offset与oldTail+travel的真实浮点非结合，且误差在认证包络内");
        var guard = new RopeTipMotionGuard();
        Check(tether.TryCornerRetreat(RetreatWorld(room), guard, 0.8f, new Vector2(1, 0), false),
            "合法非整数真实尾锚回退不得按逐位预测终点拒绝：" + tether.LastRetreatFailure);
        Point(chunk.pos, body + travel, "不改变请求的小回退");
        Point(tether.Rope.B, chunk.pos - offset, "最终权威尾端必须精确真实值，不能使用预测点");
        Check(tether.HasCurrentRoute && guard.Queries == 1, "浮点补偿不能新增查询或冒用旧端点证书");
    }

    private static void RetreatTailEndpointEnvelope()
    {
        var body = new Vector2(100, 100); var tail = new Vector2(100, 74); var travel = new Vector2(3, 0);
        var predicted = tail + travel; var guard = new RopeTipMotionGuard();
        var obstacle = new RopeCollider(predicted + new Vector2(0, 0.101f), predicted + new Vector2(0, 0.101f), 0.0005f);
        Check(guard.AcceptTranslation(new TipWorld(obstacle), body, 0.1f, tail, 0.1f, travel),
            "反例原始尾锚路径应合法，否则没有证明余量确实参与认证");
        Check(!guard.AcceptTranslation(new TipWorld(obstacle), body, 0.1f, tail, 0.1f, travel,
            RopeTipMotionGuard.TailTranslationPadding) && guard.Failure == "Blocked",
            "预测点合法但余量包络触墙时必须拒绝，不能只是放宽终点比较");
        Check(!RopeTipMotionGuard.TailEndpointCovered(predicted, predicted + new Vector2(0, 0.002f))
            && !RopeTipMotionGuard.TailEndpointCovered(predicted, new Vector2(float.NaN, 0)),
            "超包络或非法真实尾锚仍必须拒绝");
    }

    private static void RetreatEligibility()
    {
        foreach (string mode in new[] { "no-contact", "moving", "old-route", "attached", "straight" })
        {
            using var h = new Harness(); var tether = RetreatFixture(h, out var room);
            var chunk = tether.Tip.firstChunk;
            if (mode == "moving") chunk.lastPos = chunk.pos + tether.Rope!.DirectionToTip() * 2f;
            if (mode == "old-route") chunk.pos += new Vector2(0, 10);
            if (mode == "attached") tether.AttachFromTip();
            if (mode == "straight")
            {
                tether.Release(); chunk.HardSetPosition(new Vector2(150, 110));
                tether.Begin(new Vector2(30, 110)); tether.Config.MaxLength = 20f;
            }
            var before = chunk.pos; var guard = new RopeTipMotionGuard();
            Check(!tether.TryCornerRetreat(RetreatWorld(room), guard, 0.8f,
                mode == "no-contact" ? Vector2.zero : new Vector2(1, 0), false), "不具备明确贴角证据也回退 mode=" + mode);
            Point(chunk.pos, before, "不回拉正常运动/失效旧路线/附着/无角"); Check(guard.Queries == 0, "不适用回退不耗宽相");
        }
    }

    private static void RetreatFinalAnchorRollback()
    {
        using var h = new Harness(); var tether = RetreatFixture(h, out var room);
        var chunk = tether.Tip.firstChunk; var position = chunk.pos;
        chunk.vel = new Vector2(2, 4); chunk.setPos = position; chunk.lastPos = position; chunk.lastLastPos = position - new Vector2(1, 1);
        var previous = chunk.lastPos; var history = chunk.lastLastPos; var path = tether.Visual!.CapturePositions();
        tether.TipAnchor = () => chunk.pos.x == position.x && chunk.pos.y == position.y ? chunk.pos : chunk.pos + new Vector2(0, 25);
        Check(!tether.TryCornerRetreat(RetreatWorld(room), new RopeTipMotionGuard(), 0.8f, new Vector2(1, 0), false),
            "第三方锚点不等于验收平移的实际尾部不能提交");
        Point(chunk.pos, position, "真实端点失败恢复body"); Point(chunk.vel, new Vector2(2, 4), "恢复速度");
        Point(chunk.lastPos, previous, "恢复上一帧位置"); Point(chunk.lastLastPos, history, "恢复历史位置");
        Point(chunk.setPos!.Value, position, "恢复setPos"); Path(tether.Visual!.CapturePositions(), path, "恢复同核心历史路线", 0.0001f);
        Check(tether.HasCurrentRoute && tether.State == RopeTetherState.Dragging, "安全回滚后不能误入收回或丢原证书");
    }

    private static void RetreatFinalWorldRollback()
    {
        foreach (bool exception in new[] { false, true })
        {
            using var h = new Harness(); var tether = RetreatFixture(h, out _);
            var chunk = tether.Tip.firstChunk; var body = chunk.pos; var previous = chunk.lastPos; var history = chunk.lastLastPos;
            chunk.vel = new Vector2(2, 5); chunk.setPos = body; var path = tether.Visual!.CapturePositions();
            // 真实移动、真实端点认证之后，第六次版本读取失败，必须回滚全部同代身体历史。
            var world = exception ? new TipWorld { ThrowOnVersionRead = 6 } : new TipWorld { ChangeOnVersionRead = 6 };
            Check(!tether.TryCornerRetreat(world, new RopeTipMotionGuard(), 0.8f, new Vector2(1, 0), false), "最终世界失败不得提交已移动身体");
            Check(world.VersionReads == 6 && tether.LastRetreatFailure == (exception ? nameof(InvalidOperationException) : "GeometryChanged"),
                "必须命中移动后的最终版本验收，不是提前拒绝");
            Point(chunk.pos, body, "最终世界失败回滚body"); Point(chunk.vel, new Vector2(2, 5), "最终世界失败回滚速度");
            Point(chunk.lastPos, previous, "最终失败回滚lastPos"); Point(chunk.lastLastPos, history, "最终失败回滚lastLastPos");
            Point(chunk.setPos!.Value, body, "最终失败回滚setPos"); Path(tether.Visual!.CapturePositions(), path, "同核心恢复旧权威路线", 0.0001f);
            Check(tether.HasCurrentRoute, "恢复合法端点后需要重新认证而非用旧布尔证书");
        }
    }

    private static void RetreatIllegalBodyCurrentTail()
    {
        using var h = new Harness(); var tether = RetreatFixture(h, out _);
        var chunk = tether.Tip.firstChunk; var tail = chunk.pos; var offset = new Vector2(0, 20);
        chunk.HardSetPosition(tail + offset); tether.TipAnchor = () => chunk.pos - offset;
        Check(tether.HasCurrentRoute, "身体非法反例仍拥有合法当前尾端路线");
        var body = chunk.pos; var guard = new RopeTipMotionGuard(); var wall = new RopeCollider(body, body, 0.3f);
        Check(!tether.TryCornerRetreat(new TipWorld(wall), guard, 0.8f, new Vector2(1, 0), false)
            && tether.LastRetreatFailure == "InvalidStart", "有尾端证书不能掩盖身体起点非法");
        Point(chunk.pos, body, "起点非法拒绝而非强行沿旧路线救出"); Point(tether.Rope!.B, tail, "不篡改合法尾端证书");
    }

    private static void RetreatGenerationReentry()
    {
        foreach (string mode in new[] { "restart", "replace", "attach" })
        {
            using var h = new Harness(); var tether = RetreatFixture(h, out var room);
            var chunk = tether.Tip.firstChunk; var before = chunk.pos; bool armed = true; RopeTether? replacement = null;
            tether.TipAnchor = () =>
            {
                if (armed && (chunk.pos.x != before.x || chunk.pos.y != before.y))
                {
                    armed = false;
                    if (mode == "attach") tether.AttachToTerrain(chunk.pos, rayTrace: false);
                    else
                    {
                        chunk.HardSetPosition(new Vector2(170, 150)); chunk.vel = new Vector2(6, 7); chunk.setPos = new Vector2(171, 150);
                        if (mode == "restart") tether.Begin(new Vector2(30, 150));
                        else
                        {
                            replacement = h.CreateForTip(room, tether.Tip, new Vector2(30, 150), Config(), false);
                            replacement.Begin(replacement.Origin);
                        }
                    }
                }
                return chunk.pos;
            };
            Check(!tether.TryCornerRetreat(RetreatWorld(room), new RopeTipMotionGuard(), 0.8f, new Vector2(1, 0), false),
                "回调新代/状态后不能提交旧回退");
            Check(!armed, "必须在真实小平移之后触发重入反例");
            if (mode == "attach") Check(tether.State == RopeTetherState.Attached && chunk.pos.x != before.x, "不得回滚回调新附着状态身体");
            else
            {
                Point(chunk.pos, new Vector2(170, 150), "不覆盖回调新身体"); Point(chunk.vel, new Vector2(6, 7), "不覆盖新代速度");
                Point(chunk.setPos!.Value, new Vector2(171, 150), "不覆盖新代setPos");
                Check(RopeSyncBridge.TryGet(tether.Tip, out var current) && ReferenceEquals(current, replacement ?? tether)
                    && current!.HasCurrentRoute, "旧回退不得覆盖新实例证书");
            }
        }
    }

    private static void RetreatWorldReentry()
    {
        using var h = new Harness(); var tether = RetreatFixture(h, out var room);
        var chunk = tether.Tip.firstChunk; var world = new TipWorld();
        world.OnQuery = () => { chunk.HardSetPosition(new Vector2(170, 150)); chunk.vel = new Vector2(8, 9); tether.Begin(new Vector2(30, 150)); };
        Check(!tether.TryCornerRetreat(world, new RopeTipMotionGuard(), 0.8f, new Vector2(1, 0), false), "世界查询重入后不得搬旧代身体");
        Point(chunk.pos, new Vector2(170, 150), "世界回调新代位置"); Point(chunk.vel, new Vector2(8, 9), "世界回调新代速度");
        Check(tether.HasCurrentRoute, "世界重入的新路线证书保留");
    }

    private static void RetreatRecursiveBudget()
    {
        foreach (string phase in new[] { "anchor", "authority" })
        {
            using var h = new Harness(); var tether = RetreatFixture(h, out var room);
            var guard = new RopeTipMotionGuard(); var world = RetreatWorld(room); bool armed = true; int nested = 0;
            void Reenter()
            {
                if (!armed) return;
                armed = false; nested++;
                Check(!tether.TryCornerRetreat(world, guard, 0.8f, new Vector2(1, 0), false), "递归入口必须在首次锚点/权限回调前上锁");
            }
            if (phase == "anchor") tether.TipAnchor = () => { Reenter(); return tether.Tip.firstChunk.pos; };
            else RopeSyncBridge.IsLocalOverride = _ => { Reenter(); return true; };
            Check(tether.TryCornerRetreat(world, guard, 0.8f, new Vector2(1, 0), false) && nested == 1,
                "嵌套回退不得耗第二次宽相或破坏外层回退 phase=" + phase);
            Check(guard.Queries == 1, "重入不得洗掉同tick一次宽相预算");
        }
    }

    private static void RetreatBodyTailSweep()
    {
        var body = new Vector2(100, 100); var tail = new Vector2(100, 74); var travel = new Vector2(3, 0);
        var guard = new RopeTipMotionGuard();
        Check(guard.AcceptTranslation(new TipWorld(), body, 0.1f, tail, 0.1f, travel), "空地合法3px平移");
        foreach (var center in new[] { body + travel * 0.5f, tail + travel * 0.5f })
        {
            var wall = new RopeCollider(center, center, 0.2f);
            Check(!guard.AcceptTranslation(new TipWorld(wall), body, 0.1f, tail, 0.1f, travel)
                && guard.Failure == "Blocked", "两端都合法但中间有墙必须被连续身体/尾锚扫掠拒绝");
        }
        Check(!guard.AcceptTranslation(new TipWorld(), body, 2f, tail, 0.8f, new Vector2(3.01f, 0))
            && guard.Queries == 0, "绝不允许超出3px的小回退预算");
    }

    private static void RetreatIllegalStart()
    {
        var body = new Vector2(100, 100); var tail = new Vector2(100, 74); var guard = new RopeTipMotionGuard();
        foreach (var center in new[] { body, tail })
        {
            var wall = new RopeCollider(center, center, 0.2f);
            Check(!guard.AcceptTranslation(new TipWorld(wall), body, 0.1f, tail, 0.1f, new Vector2(3, 0))
                && guard.Failure == "InvalidStart", "身体/尾锚起点非法即使终点已离墙也保守拒绝");
        }
    }

    private static void RetreatOneWaySide()
    {
        var platform = new RopeCollider(new[] { new Vector2(90, 100), new Vector2(110, 100) }, true);
        var guard = new RopeTipMotionGuard(); var world = new TipWorld(platform);
        Check(!guard.AcceptTranslation(world, new Vector2(100, 101), 1f, new Vector2(120, 110), 1f, new Vector2(0, -3))
            && guard.Failure == "Blocked", "真实上侧的身体圆不得借回退穿过平台");
        Check(!guard.AcceptTranslation(world, new Vector2(120, 110), 1f, new Vector2(100, 101), 1f, new Vector2(0, -3)),
            "真实上侧的尾锚也不能下穿");
        Check(guard.AcceptTranslation(world, new Vector2(100, 99), 1f, new Vector2(120, 110), 1f, new Vector2(0, 3)),
            "真实下侧仍允许上穿，不把平台变成全向墙");
    }

    private static void RetreatExceptionVersionBudgets()
    {
        var body = new Vector2(100, 100); var tail = new Vector2(100, 74); var travel = new Vector2(3, 0); var guard = new RopeTipMotionGuard();
        foreach (var world in new[] { new TipWorld { ThrowOnQuery = true }, new TipWorld { ThrowOnVersionRead = 1 },
            new TipWorld { ChangeVersionOnQuery = true }, new TipWorld { ChangeOnVersionRead = 3 } })
            Check(!guard.AcceptTranslation(world, body, 2f, tail, 0.8f, travel) && guard.Queries <= 1
                && guard.Failure.Length != 0, "异常/版本变化不得接受平移");
        var far = new RopeCollider(new Vector2(-1000, -1000), new Vector2(-1000, -1000), 1f);
        Check(guard.AcceptTranslation(new TipWorld(Enumerable.Repeat(far, 256).ToArray()), body, 2f, tail, 0.8f, travel)
            && guard.ColliderTests == RopeTipMotionGuard.MaxTranslationColliderTests, "256碰撞体仍在4×256几何预算内");
        Check(!guard.AcceptTranslation(new TipWorld(Enumerable.Repeat(far, 257).ToArray()), body, 2f, tail, 0.8f, travel)
            && guard.Failure == "BudgetExceeded" && guard.ColliderTests == 0, "超过碰撞体预算在几何前拒绝");
        var roomWorld = RetreatWorld(new Room(3000, 12));
        Check(!guard.AcceptTranslation(roomWorld, body, 2f, tail, 0.8f, travel) && guard.Failure == "BudgetExceeded"
            && guard.Queries == 0 && roomWorld.QueryCalls == 0, "大房间预算拒绝不得开始新查询");
    }

    private static void SuspendedEndpointsRecover()
    {
        using var h = new Harness(); var room = WallRoom(); var cfg = Config(); cfg.KeepConnectionOnRouteFailure = true;
        var tether = h.Create(room, new Vector2(50, 70), new Vector2(30, 70), cfg);
        tether.Begin(tether.Origin); tether.AttachFromTip(); tether.DetachAnchor();
        var rope = tether.Rope; var visual = tether.Visual!; var history = visual.CapturePositions(); int generation = tether.Generation;
        int rejected = 0, forces = 0;
        tether.RouteRejected += t => { rejected++; Check(t.RouteSuspended && t.IsActive, "暂停通知误报终止"); };
        tether.TipForce += _ => forces++;
        h.Snapshots.Clear(); tether.Tip.firstChunk.HardSetPosition(new Vector2(150, 70));
        for (int i = 0; i < 4; i++) { room.game.clock++; tether.Update(false, false); }
        Check(tether.IsActive && tether.RouteSuspended && !tether.Broken && rejected == 1 && forces == 0,
            "短绳受阻直接断裂、重复通知或施力");
        Check(tether.Generation == generation && ReferenceEquals(rope, tether.Rope) && ReferenceEquals(visual, tether.Visual), "暂停丢弃同代历史容器");
        Path(visual.CapturePositions(), history, "暂停不能伪造当前跨墙端点");
        Check(!visual.IsValid && !visual.CanDraw && !tether.HasCurrentRoute
            && visual.CopyRenderPath(new Vector2[128], 1, 1, 1) == 0, "失效历史仍绘制或冒充证书");
        Check(h.Snapshots.Count == 0 && tether.CaptureSnapshot().ParticlePositions.Length == 0, "暂停广播旧端点或伪造释放");
        Check(RopeSyncBridge.TryGet(tether.Tip, out var current) && ReferenceEquals(current, tether), "暂停注销连接");
        tether.Tip.firstChunk.HardSetPosition(new Vector2(55, 70)); room.game.clock++; tether.Update(false, false);
        Check(!tether.RouteSuspended && tether.IsActive && tether.HasCurrentRoute && tether.Generation == generation
            && tether.LastRouteFailure == "None" && h.Snapshots.Count == 1, "合法端点返回后没有同代恢复认证");
        Point(tether.Rope!.B, tether.Tip.firstChunk.pos, "恢复后的真实末端");
    }

    private static void SuspendedStartReelRecover()
    {
        using var h = new Harness(); var room = WallRoom(); var cfg = Config(); cfg.KeepConnectionOnRouteFailure = true;
        var tether = h.Create(room, new Vector2(50, 70), new Vector2(30, 70), cfg);
        tether.Begin(tether.Origin); tether.AttachFromTip(); int generation = tether.Generation, started = 0;
        var rope = tether.Rope; tether.ReelStarted += _ => started++;
        tether.Tip.firstChunk.HardSetPosition(new Vector2(150, 70)); tether.StartReel();
        Check(tether.IsActive && tether.RouteSuspended && tether.State == RopeTetherState.Attached && started == 0,
            "受阻StartReel脱墙或丢连接");
        Point(tether.Tip.firstChunk.pos, new Vector2(150, 70), "受阻不能沿旧端点瞬移收回");
        tether.Tip.firstChunk.HardSetPosition(new Vector2(55, 70)); tether.StartReel();
        Check(!tether.RouteSuspended && tether.State == RopeTetherState.Reeling && started == 1
            && generation == tether.Generation && ReferenceEquals(rope, tether.Rope), "StartReel未恢复同代历史");
    }

    private static void SuspendedBudgetAndInvalidBegin()
    {
        using var h = new Harness(); var room = new Room(12, 12); var cfg = Config(); cfg.KeepConnectionOnRouteFailure = true;
        var tether = h.Create(room, new Vector2(100, 30), new Vector2(30, 30), cfg); tether.Begin(tether.Origin);
        int generation = tether.Generation; cfg.RouteMaxColliderTests = 0;
        room.game.clock++; tether.Update(false, false);
        Check(tether.RouteSuspended && tether.IsActive && !tether.Broken && tether.LastRouteFailure == "BudgetExceeded", "预算失效被当成断绳");
        cfg.RouteMaxColliderTests = 8192; room.game.clock++; tether.Update(false, false);
        Check(tether.HasCurrentRoute && !tether.RouteSuspended && generation == tether.Generation, "预算恢复后未重新认证历史");
        var failFast = cfg.Clone(); failFast.KeepConnectionOnRouteFailure = false;
        var bad = h.Create(WallRoom(), new Vector2(150, 70), new Vector2(30, 70), failFast); h.Snapshots.Clear();
        bad.Begin(bad.Origin); TerminalOnly(h, bad, "基础默认初次穿墙仍fail-fast");
        Check(!bad.Broken && bad.TerminationReason == "InvalidSeed", "初始化安全终止被当作断裂");
        var nonFinite = h.Create(room, new Vector2(float.NaN, 30), new Vector2(30, 30), cfg); h.Snapshots.Clear();
        nonFinite.Begin(nonFinite.Origin); TerminalOnly(h, nonFinite, "非有限初始化");
        Check(!nonFinite.Broken, "非有限端点被当作超长断裂");
    }

    private static void StretchThresholdGraceReset()
    {
        using var h = new Harness(); var room = new Room(12, 12); var cfg = Config();
        cfg.MaxLength = 40f; cfg.BreakOver = 30f; cfg.BreakGraceTicks = 3;
        var tether = h.Create(room, new Vector2(100, 30), new Vector2(30, 30), cfg); tether.Begin(tether.Origin);
        for (int i = 0; i < 3; i++) { room.game.clock++; tether.Update(false, false); }
        Check(tether.IsActive && tether.SevereStretchTicks == 0, "等于严重阈值应保持连接");
        tether.Tip.firstChunk.HardSetPosition(new Vector2(101, 30)); room.game.clock++;
        tether.Update(false, false); tether.Update(false, false);
        Check(tether.IsActive && tether.SevereStretchTicks == 1, "同tick重复Update提前耗尽grace");
        room.game.clock++; tether.Update(false, false); Check(tether.SevereStretchTicks == 2, "严重拉长未连续计数");
        tether.Tip.firstChunk.HardSetPosition(new Vector2(100, 30)); room.game.clock++; tether.Update(false, false);
        Check(tether.SevereStretchTicks == 0, "恢复到阈值后grace未重置");
        int broken = 0; tether.ConnectionBroken += t => { broken++; Check(t.Broken && !t.IsActive, "断裂事件早于终态"); };
        h.Snapshots.Clear(); tether.Tip.firstChunk.HardSetPosition(new Vector2(101, 30));
        for (int i = 0; i < 3; i++) { room.game.clock++; tether.Update(false, false); }
        Check(broken == 1 && tether.Broken && !tether.IsActive && tether.BreakReason == "SevereStretch", "完整长度减min放线未断裂");
        Check(h.Snapshots.Count(s => !Active(s)) == 1, "真实断裂重复发布终态");
        room.game.clock++; tether.Update(false, false); Check(broken == 1, "断裂事件重复触发");
        tether.Begin(new Vector2(40, 30)); Check(!tether.Broken && tether.BreakReason == "None" && tether.SevereStretchTicks == 0, "Begin继承旧断裂");
    }

    private static void StretchCompleteRouteAndBudgetReset()
    {
        using var h = new Harness(); var room = ReelRoom(); var cfg = Config(); cfg.KeepConnectionOnRouteFailure = true;
        var path = ReelPath(); var tether = h.Create(room, path[^1], path[0], cfg); tether.Begin(path[0]);
        Check(tether.Rope!.SetFrozenPositions(path, cfg), "完整长度夹具未认证");
        tether.Rope.Update(path[0], path[^1], cfg, tether.PaidOutLength);
        tether.AttachFromTip(); float total = tether.RopeLength, direct = Vector2.Distance(path[0], path[^1]);
        Check(total > direct + 1f, "完整长度夹具缺少绕墙长度");
        cfg.MaxLength = 10f; cfg.BreakOver = (total + direct) * 0.5f - cfg.MaxLength; cfg.BreakGraceTicks = 2;
        room.game.clock++; tether.Update(false, false);
        Check(tether.IsActive && tether.SevereStretchTicks == 1, "严重阈值使用了直距而不是完整已认证长度");
        cfg.RouteMaxColliderTests = 0; room.game.clock++; tether.Update(false, false);
        Check(tether.IsActive && tether.RouteSuspended && !tether.Broken && tether.SevereStretchTicks == 0,
            "预算失败拿旧完整长度累计断绳而不是有限直距下界");
        cfg.RouteMaxColliderTests = 8192; room.game.clock++; tether.Update(false, false);
        Check(tether.IsActive && !tether.RouteSuspended && tether.SevereStretchTicks == 1, "预算恢复未重置并重新开始grace");
        room.game.clock++; tether.Update(false, false); Check(tether.Broken && !tether.IsActive, "恢复后的完整路线严重超长未断裂");
    }

    private static void SuspendedReelRestoresPhysics()
    {
        using var h = new Harness(); var room = new Room(12, 12); var cfg = Config(); cfg.KeepConnectionOnRouteFailure = true;
        var tether = h.Create(room, new Vector2(100, 30), new Vector2(30, 30), cfg); tether.Begin(tether.Origin);
        tether.ReelStarted += t => { t.Tip.firstChunk.collideWithTerrain = false; t.Tip.firstChunk.goThroughFloors = true; };
        tether.RouteRejected += t => { t.Tip.firstChunk.collideWithTerrain = true; t.Tip.firstChunk.goThroughFloors = false; };
        tether.StartReel(force: true); var position = tether.Tip.firstChunk.pos; int generation = tether.Generation;
        cfg.RouteMaxColliderTests = 0; room.game.clock++; tether.Update(false, false);
        Check(tether.RouteSuspended && tether.IsActive && tether.State == RopeTetherState.Dragging
            && tether.Tip.firstChunk.collideWithTerrain && !tether.Tip.firstChunk.goThroughFloors, "受阻收回遗留禁碰撞物理");
        Point(tether.Tip.firstChunk.pos, position, "失败冻结前缀不能先推进身体");
        cfg.RouteMaxColliderTests = 8192; room.game.clock++; tether.Update(false, false);
        Check(tether.HasCurrentRoute && generation == tether.Generation && tether.State == RopeTetherState.Dragging, "受阻收回未恢复普通连接认证");
    }

    private static void ForceCallbackCurrentCertificate()
    {
        foreach (string action in new[] { "move-endpoint", "replace", "restart" })
        {
            using var h = new Harness(); var room = new Room(12, 12); var cfg = Config(); cfg.KeepConnectionOnRouteFailure = true;
            var tether = h.Create(room, new Vector2(100, 30), new Vector2(30, 30), cfg);
            tether.Begin(tether.Origin); tether.AttachFromTip(); tether.DetachAnchor();
            tether.Tip.firstChunk.HardSetPosition(new Vector2(120, 30)); int early = 0, late = 0;
            tether.TipForce += _ =>
            {
                early++; Check(tether.HasCurrentRoute, "外力回调消费失效旧端点证书");
                if (action == "move-endpoint") tether.Tip.firstChunk.HardSetPosition(new Vector2(130, 30));
                else if (action == "restart") tether.Begin(new Vector2(40, 30));
                else h.CreateForTip(room, tether.Tip, new Vector2(40, 30), cfg, false).Begin(new Vector2(40, 30));
            };
            tether.TipForce += _ => late++;
            room.game.clock++; tether.Update(false, false);
            Check(early == 1 && late == 0, "外力前订阅者更改当前证书后仍发送旧外力 action=" + action);
            Point(tether.Tip.firstChunk.vel, Vector2.zero, "失效外力不得施加到新连接或新位置");
        }
    }

    private static void SuspendedStretchLowerBound()
    {
        using var h = new Harness(); var room = WallRoom(); var cfg = Config();
        cfg.KeepConnectionOnRouteFailure = true; cfg.MaxLength = 10; cfg.BreakOver = 30; cfg.BreakGraceTicks = 3;
        var tether = h.Create(room, new Vector2(50, 70), new Vector2(30, 70), cfg); tether.Begin(tether.Origin);
        tether.Tip.firstChunk.HardSetPosition(new Vector2(150, 70)); int broken = 0; tether.ConnectionBroken += _ => broken++;
        for (int i = 1; i <= 3; i++)
        {
            room.game.clock++; tether.Update(false, false);
            Check(i == 3 ? tether.Broken && !tether.IsActive : tether.RouteSuspended && tether.IsActive,
                "同房间直距下界严重拉长的grace错误 tick=" + i);
        }
        Check(broken == 1, "受阻期严重拉长未真实断裂");
    }

    private static void SuspendedAndBreakReentry()
    {
        foreach (bool breaking in new[] { false, true })
        foreach (string action in new[] { "restart", "replace" })
        {
            using var h = new Harness(); var room = WallRoom(); var cfg = Config(); cfg.KeepConnectionOnRouteFailure = true;
            cfg.BreakOver = breaking ? 1f : 500f; cfg.BreakGraceTicks = 1;
            var tether = h.Create(room, new Vector2(50, 70), new Vector2(30, 70), cfg); tether.Begin(tether.Origin);
            int late = 0; RopeTether? next = null;
            void Restart(RopeTether t)
            {
                t.Tip.firstChunk.HardSetPosition(new Vector2(50, 90));
                next = action == "restart" ? t : h.CreateForTip(room, t.Tip, new Vector2(30, 90), cfg, false);
                next.Begin(new Vector2(30, 90));
            }
            if (breaking) { tether.ConnectionBroken += Restart; tether.ConnectionBroken += _ => late++; }
            else { tether.RouteRejected += Restart; tether.RouteRejected += _ => late++; }
            tether.Tip.firstChunk.HardSetPosition(new Vector2(150, 70)); room.game.clock++; tether.Update(false, false);
            Check(next is { IsActive: true } && next.HasCurrentRoute && !next.Broken && late == 0,
                "旧暂停/断裂多播影响新连接 break=" + breaking + " action=" + action);
            Check(RopeSyncBridge.TryGet(tether.Tip, out var current) && ReferenceEquals(current, next), "重入新连接被注销");
        }
    }

    private static void UpdateLockBeforeCallbacks()
    {
        foreach (bool authority in new[] { false, true })
        {
            using var h = new Harness(); var room = new Room(12, 12);
            var tether = h.Create(room, new Vector2(100, 30), new Vector2(30, 30)); tether.Begin(tether.Origin);
            int calls = 0, states = 0; bool armed = true;
            tether.BeforeStateUpdate = () => states++;
            void Reenter()
            {
                calls++;
                if (armed) { armed = false; tether.Update(false, false); }
            }
            if (authority) RopeSyncBridge.IsLocalOverride = _ => { Reenter(); return true; };
            else tether.Config.RefreshFromOptions = _ => Reenter();
            h.Snapshots.Clear(); room.game.clock++; tether.Update(false, false);
            Check(!armed && calls >= 1 && states == 1 && h.Snapshots.Count == 1 && tether.HasCurrentRoute, "权限/配置回调前未锁更新入口");
        }
    }

    private static void SnapshotUpdateLock()
    {
        using var h = new Harness(); var room = new Room(12, 12);
        var tether = h.Create(room, new Vector2(100, 30), new Vector2(30, 30)); tether.Begin(tether.Origin);
        int states = 0; bool armed = true; tether.BeforeStateUpdate = () => states++;
        RopeSyncBridge.DataSink = (_, _) =>
        {
            if (armed) { armed = false; tether.Update(false, false); }
        };
        h.Snapshots.Clear(); room.game.clock++; tether.Update(false, false);
        Check(!armed && states == 1 && h.Snapshots.Count == 1, "最终快照外部回调不在更新入口锁内");
    }

    private static void TipSurfaceNormalKeepsTangent()
    {
        Point(RopeTipMotionGuard.SurfaceMotion(new Vector2(4, 8), new Vector2(1, 0), 0f), new Vector2(0, 8), "进墙法向删除而切向张力保留");
        Point(RopeTipMotionGuard.SurfaceMotion(new Vector2(-4, 8), new Vector2(1, 0), 0.25f), new Vector2(-4, 6), "离墙速度不削掉，摩擦只衰减切向");
        Point(RopeTipMotionGuard.SurfaceMotion(new Vector2(8, -4), new Vector2(0, -1), 0.25f), new Vector2(6, 0), "地面法向符号");
        Point(RopeTipMotionGuard.SurfaceMotion(new Vector2(float.NaN, 1), Vector2.zero, 0f), Vector2.zero, "非有限张力保守清零");
    }

    private static void TipRotationFullArc()
    {
        var guard = new RopeTipMotionGuard(); var free = new TipWorld();
        var center = new Vector2(100, 100); var start = new Vector2(1, 0);
        var complete = guard.LimitRotation(free, center, start, 25f, 26f, 0.2f, out var angle);
        Near(angle, 25f, "无障碍旋转完整应用"); Near(complete.magnitude, 1f, "朝向保持单位向量");
        // 薄角在旋转弧中间，旧尾与新尾都不重叠；只检查新尾会漏掉它。
        double middle = 12.5 * Math.PI / 180d;
        var point = center - new Vector2((float)Math.Cos(middle), (float)Math.Sin(middle)) * 26f;
        var blocked = new TipWorld(new RopeCollider(point, point, 0.08f));
        var limited = guard.LimitRotation(blocked, center, start, 25f, 26f, 0.2f, out angle);
        Check(angle > 0f && angle < 12.5f && float.IsFinite(limited.x) && float.IsFinite(limited.y), "旋转弧中段薄角未截断有限角度");
        var nose = center + new Vector2((float)Math.Cos(middle), (float)Math.Sin(middle)) * 18f;
        guard.LimitRotation(new TipWorld(new RopeCollider(nose,nose,0.08f)),center,start,25f,26f,0.2f,out angle,true);
        Check(angle>0f && angle<12.5f,"partial turn before nose contact");
        guard.LimitRotation(free, center, start, float.NaN, 26f, 0.2f, out angle); Near(angle, 0f, "非有限角速度拒绝");
        var changing = new TipWorld { ChangeVersionOnQuery = true };
        var unchanged = guard.LimitRotation(changing, center, start, 25f, 26f, 0.2f, out angle);
        Near(angle, 0f, "世界版本变化不能应用旧旋转验收"); Point(unchanged, start, "版本变化保留原朝向");
    }

    private static void TipPlatformRealRadiusStartSide()
    {
        var platform = new RopeCollider(new[] { new Vector2(0, 100), new Vector2(200, 100) }, oneWay: true);
        var world = new TipWorld(platform); var guard = new RopeTipMotionGuard();
        double initial = 20d * Math.PI / 180d;
        var start = new Vector2((float)Math.Cos(initial), (float)Math.Sin(initial));
        var center = new Vector2(100, 100f + 1.82f + 26f * start.y);
        var oldTail = center - start * 26f;
        Near(oldTail.y, 101.82f, "真实半径上侧初始尾部合法");
        // 独立三角函数给出终点穿平台及首次接触角，不复用 guard/Allowed/SweepBlocked 的结果。
        double requestedTailY = center.y - 26d * Math.Sin(45d * Math.PI / 180d);
        Check(requestedTailY < 93d && requestedTailY > 92d, "反例终点应在平台下方");
        double firstContact = Math.Asin((center.y - 100d - 1.8d) / 26d) * 180d / Math.PI - 20d;
        var limited = guard.LimitRotation(world, center, start, 25f, 26f, 1.8f, out var angle);
        Check(angle > 0f && angle <= firstContact + 0.001d && angle < 0.1f, "弓高膨胀不得误跳过上侧平台");
        Check((center - limited * 26f).y >= 101.8f, "已应用前缀不能穿过真实半径边界");
        Check(guard.Queries == 1 && guard.ColliderTests <= 13 && guard.Failure.Length == 0, "平台截断应有有界认证而非异常降级");
        Console.WriteLine($"  上侧平台反例：请求25°，实际应用={angle:F6}°，独立首次接触={firstContact:F6}°；终点尾部y={requestedTailY:F4}");

        var belowCenter = new Vector2(100, 100f - 1.82f + 26f * start.y);
        var passed = guard.LimitRotation(world, belowCenter, start, -25f, 26f, 1.8f, out angle);
        Near(angle, -25f, "初始下侧允许向上自由穿平台");
        Check((belowCenter - passed * 26f).y > 101.8f, "向上穿越的独立终点应到达平台上侧");
        Check(guard.Queries == 1 && guard.ColliderTests == 1 && guard.Failure.Length == 0, "下侧不能被弓高外包络拦住");
    }

    private static void TipPlatformInteriorArcBlocks()
    {
        var platform = new RopeCollider(new[] { new Vector2(0, 100), new Vector2(200, 100) }, oneWay: true);
        var guard = new RopeTipMotionGuard(); var world = new TipWorld(platform);
        float diagonal = (float)Math.Sqrt(0.5d);
        var start = new Vector2(diagonal, diagonal); var center = new Vector2(100, 125);
        Check(125d - 26d * Math.Sin(Math.PI / 4d) > 101.8d
            && 125d - 26d * Math.Sin(3d * Math.PI / 4d) > 101.8d
            && 125d - 26d < 100d, "完整弧反例两端安全而中间穿平台");
        var limited = guard.LimitRotation(world, center, start, 90f, 26f, 1.8f, out var angle);
        double firstContact = Math.Asin((125d - 101.8d) / 26d) * 180d / Math.PI - 45d;
        Check(angle > 0f && angle <= firstContact && angle < 45f, "两端在上侧也必须截断内部下穿弧");
        for (int i = 0; i <= 128; i++)
        {
            double orientation = (45d + angle * i / 128d) * Math.PI / 180d;
            Check(125d - 26d * Math.Sin(orientation) >= 101.8d, "独立检查已应用完整弧不能穿平台");
        }
        Near(limited.magnitude, 1f, "完整弧截断朝向仍归一");
        Check(guard.ColliderTests <= 13 && guard.Failure.Length == 0, "完整弧认证有界");
    }

    private static void TipZeroAngleNoWorldAccess()
    {
        var guard = new RopeTipMotionGuard(); var world = new TipWorld { ThrowOnVersionRead = 1, ThrowOnQuery = true };
        var start = new Vector2(3, 4);
        var unchanged = guard.LimitRotation(world, new Vector2(100, 100), start, 0f, 26f, 1.8f, out var angle);
        Point(unchanged, new Vector2(0.6f, 0.8f), "零角返回原归一朝向"); Near(angle, 0f, "零角不应用旋转");
        Check(world.VersionReads == 0 && world.QueryCalls == 0 && guard.Queries == 0
            && guard.ColliderTests == 0 && guard.ReservedRoomQueryCells == 0 && guard.Failure.Length == 0, "零角不得读取任何世界接口");
    }

    private static void TipWorldExceptionConservativeState()
    {
        using var h = new Harness(); var room = new Room(12, 12);
        var tether = h.Create(room, new Vector2(100, 100), new Vector2(30, 100)); tether.Begin(tether.Origin);
        var chunk = tether.Tip.firstChunk; var position = chunk.pos; chunk.vel = new Vector2(3, 7);
        chunk.setPos = new Vector2(101, 101); int generation = tether.Generation, snapshots = h.Snapshots.Count;
        bool terrain = chunk.collideWithTerrain, floors = chunk.goThroughFloors;
        var rope = tether.Rope; var guard = new RopeTipMotionGuard();
        int beforeLogs = RopeSpearPlugin.Log.Messages.Count;
        // 这是直接守卫边界测试，不冒充真实 Spear.Update 的 Unity 生命周期覆盖。
        for (int i = 0; i < 20; i++)
        {
            var world = i % 4 == 0 ? new TipWorld { ThrowOnQuery = true }
                : new TipWorld { ThrowOnVersionRead = i % 4 };
            var unchanged = guard.LimitRotation(world, position, new Vector2(3, 4), 25f, 26f, 1.8f, out var angle);
            Point(unchanged, new Vector2(0.6f, 0.8f), "getter/Query异常返回原归一朝向"); Near(angle, 0f, "异常不接受候选姿态");
            Check(guard.Failure == nameof(InvalidOperationException) && guard.Queries <= 1 && guard.ColliderTests == 0,
                "getter/Query异常可观察且不进行额外几何认证");
        }
        Check(RopeSpearPlugin.Log.Messages.Count - beforeLogs <= 4, "异常诊断必须有限限流");
        Point(chunk.pos, position, "世界异常不能搬动物品"); Point(chunk.vel, new Vector2(3, 7), "世界异常不能删除速度");
        Point(chunk.setPos!.Value, new Vector2(101, 101), "世界异常不能改计划姿态");
        Check(chunk.collideWithTerrain == terrain && chunk.goThroughFloors == floors && tether.Generation == generation
            && ReferenceEquals(tether.Rope, rope) && tether.IsActive && h.Snapshots.Count == snapshots
            && RopeSyncBridge.TryGet(tether.Tip, out var current) && ReferenceEquals(current, tether), "世界异常不能改变物理标志或连接");
        guard.LimitRotation(new TipWorld(), position, Vector2.up, 25f, 26f, 1.8f, out var restored);
        Near(restored, 25f, "异常后下一请求能恢复认证"); Check(guard.Failure.Length == 0 && guard.Queries == 1, "统计及失败原因按请求复位");
    }

    private static void TipInvalidPoseAndGeometry()
    {
        var guard = new RopeTipMotionGuard(); var center = new Vector2(100, 100);
        foreach (var collider in new[]
        {
            null!, new RopeCollider(new[] { new Vector2(0, 0) }),
            new RopeCollider(new[] { new Vector2(float.NaN, 0), Vector2.up }),
            new RopeCollider(Vector2.zero, Vector2.zero, -1f),
            new RopeCollider(new Vector2(float.NaN, 0), Vector2.zero, 1f)
        })
        {
            var unchanged = guard.LimitRotation(new TipWorld(collider), center, new Vector2(3, 4), 25f, 26f, 1.8f, out var angle);
            Point(unchanged, new Vector2(0.6f, 0.8f), "非法几何必须保留原归一姿态"); Near(angle, 0f, "非法几何不能提交二分角");
            Check(guard.Failure == "InvalidCollider" && guard.Queries == 1 && guard.ColliderTests == 1, "非法几何不得用预算循环掩盖失败");
        }
        foreach (var direction in new[] { Vector2.zero, new Vector2(float.NaN, 0), new Vector2(float.PositiveInfinity, 1) })
        {
            var result = guard.LimitRotation(new TipWorld(), center, direction, 25f, 26f, 1.8f, out var angle);
            Check(float.IsFinite(result.x) && float.IsFinite(result.y) && result.magnitude > 0.99f
                && guard.Failure == "InvalidInput" && guard.Queries == 0 && angle == 0f, "非法朝向不能产生非法输出");
        }
        var huge = new Vector2(float.MaxValue, float.MaxValue);
        var normalized = guard.LimitRotation(new TipWorld { ThrowOnQuery = true }, center, huge, 25f, 26f, 1.8f, out var zero);
        Near(normalized.magnitude, 1f, "有限极大朝向仍能安全归一"); Near(zero, 0f, "极大朝向世界失败保留原姿态");
        var invalidCenter = guard.LimitRotation(new TipWorld(), new Vector2(float.NaN, 100), new Vector2(3, 4), 25f, 26f, 1.8f, out zero);
        Point(invalidCenter, new Vector2(0.6f, 0.8f), "非法中心保留原归一朝向");
        Check(zero == 0f && guard.Queries == 0 && guard.Failure == "InvalidInput", "非法中心不得查询世界");
    }

    private static void TipVersionChangeBeforeCommit()
    {
        var guard = new RopeTipMotionGuard(); var start = new Vector2(3, 4);
        foreach (var world in new[] { new TipWorld { ChangeVersionOnQuery = true }, new TipWorld { ChangeOnVersionRead = 3 } })
        {
            var unchanged = guard.LimitRotation(world, new Vector2(100, 100), start, 25f, 26f, 1.8f, out var angle);
            Point(unchanged, new Vector2(0.6f, 0.8f), "提交前版本变化撤销候选"); Near(angle, 0f, "版本变化应用角为零");
            Check(guard.Failure == "GeometryChanged" && guard.Queries == 1, "版本拒绝必须可观察且只有一次宽相");
        }
    }

    private static void TipQueryColliderBudgetBound()
    {
        var guard = new RopeTipMotionGuard(); var center = new Vector2(100, 100); var start = new Vector2(1, 0);
        var far = new RopeCollider(new Vector2(-1000, -1000), new Vector2(-1000, -1000), 0.1f);
        var colliders = Enumerable.Repeat(far, 256).ToArray();
        colliders[^1] = new RopeCollider(new Vector2(74, 100), new Vector2(74, 100), 0.1f);
        var unchanged = guard.LimitRotation(new TipWorld(colliders), center, start, 25f, 26f, 1.8f, out var angle);
        Point(unchanged, start, "起点阻挡不能应用未认证旋转"); Near(angle, 0f, "起点阻挡返回零角");
        Check(guard.Queries == 1 && guard.ColliderTests == 13 * 256 && guard.Failure.Length == 0, "完整请求加十二次二分最多13×256次几何测试");
        guard.LimitRotation(new TipWorld(Enumerable.Repeat(far, 257).ToArray()), center, start, 25f, 26f, 1.8f, out angle);
        Check(angle == 0f && guard.Queries == 1 && guard.ColliderTests == 0 && guard.Failure == "BudgetExceeded", "超过256碰撞体必须在几何前拒绝");
    }

    private static void TipRoomQueryCellBudget()
    {
        var cfg = Config(); var guard = new RopeTipMotionGuard();
        foreach (int width in new[] { 2046, 2047 })
        {
            var world = new RoomRopeCollisionWorld(new Room(width, 12)); world.BeginFrame(cfg, null, null, null);
            // y 包络跨且只跨两行，独立预算成本为 2×(width+2)×2。
            var unchanged = guard.LimitRotation(world, new Vector2(100, 100), new Vector2(1, 0), 25f, 26f, 1.8f, out var angle);
            int expected = 2 * (width + 2) * 2;
            if (expected <= 8192)
                Check(angle == 25f && guard.Queries == 1 && world.QueryCalls == 1 && guard.ReservedRoomQueryCells == expected
                    && guard.Failure.Length == 0, "等于8192预算仍允许新Room查询");
            else
            {
                Point(unchanged, new Vector2(1, 0), "超宽Room查询保留原朝向");
                Check(angle == 0f && guard.Queries == 0 && world.QueryCalls == 0 && world.TileChecks == 0
                    && guard.ColliderTests == 0 && guard.Failure == "BudgetExceeded", "超过8192预估格预算必须在新查询前拒绝");
            }
        }
        var fresh = new RoomRopeCollisionWorld(new Room(3000, 12)); fresh.BeginFrame(cfg, null, null, null);
        guard.LimitRotation(fresh, new Vector2(100, 100), Vector2.up, 0f, 26f, 1.8f, out var zero);
        Check(zero == 0f && fresh.QueryCalls == 0 && fresh.TileChecks == 0 && guard.ReservedRoomQueryCells == 0,
            "零角巨大Room不触发版本校验或查询预算");
    }

    private sealed class TipWorld : IRopeCollisionWorld, IRopeWorldState
    {
        private readonly RopeCollider[] _colliders;
        private long _version;
        internal bool ChangeVersionOnQuery, ThrowOnQuery;
        internal Action? OnQuery;
        internal int ThrowOnVersionRead, ChangeOnVersionRead, VersionReads, QueryCalls;
        public long GeometryVersion
        {
            get
            {
                VersionReads++;
                if (VersionReads == ThrowOnVersionRead) throw new InvalidOperationException("测试世界版本异常");
                if (VersionReads == ChangeOnVersionRead) _version++;
                return _version;
            }
        }
        public bool HasDynamicColliders => false;
        internal TipWorld(params RopeCollider[] colliders) => _colliders = colliders;
        public void Query(Vector2 min, Vector2 max, List<RopeCollider> result)
        {
            QueryCalls++;
            result.AddRange(_colliders);
            OnQuery?.Invoke();
            if (ThrowOnQuery) throw new InvalidOperationException("测试世界查询异常");
            if (ChangeVersionOnQuery) _version++;
        }
        public void BeginSubstep(float from, float to) { }
        public void FreezeMotion() { }
    }

    private static void CompleteReelAuthorityReentry()
    {
        foreach (string action in new[] { "normal", "restart", "release-restart" })
        {
            using var h = new Harness(); var room = new Room(12, 12);
            var tether = h.Create(room, new Vector2(140, 30), new Vector2(30, 30));
            tether.Begin(tether.Origin); tether.StartReel(force: true);
            int generation = tether.Generation; bool armed = action != "normal";
            RopeSyncBridge.IsLocalOverride = _ =>
            {
                if (armed)
                {
                    armed = false;
                    if (action == "release-restart") tether.Release();
                    tether.Begin(new Vector2(40, 30));
                    tether.StartReel(force: true);
                }
                return true;
            };
            tether.CompleteReel();
            RopeSyncBridge.IsLocalOverride = _ => true;
            room.game.clock++; tether.Update(false, false);
            if (action == "normal")
                Check(tether.State == RopeTetherState.Returned, "正常立即收回未在当前更新完成");
            else
            {
                Check(!armed && tether.Generation != generation, "完成收回反例未真正重启同实例");
                Check(tether.IsActive && tether.State == RopeTetherState.Reeling && tether.CaptureSnapshot().ReelProgress > 0f,
                    "旧CompleteReel权限回调返回后收完了新一代绳索 action=" + action);
                Check(tether.Tip.firstChunk.pos.x > tether.Origin.x + 50f, "新绳被旧收回请求瞬间移到起点");
            }
        }
    }

    private static void MulticastSinkNoStaleNotification()
    {
        foreach (string action in new[] { "release", "restart", "replace", "replace-release" })
        foreach (bool terminal in new[] { false, true })
        {
            using var h = new Harness(); var room = new Room(12, 12);
            var old = h.Create(room, new Vector2(100, 30), new Vector2(30, 30)); old.Begin(old.Origin);
            bool armed = true;
            RopeSyncBridge.DataSink = (_, s) =>
            {
                if (!armed || Active(s) == terminal) return;
                armed = false;
                if (action == "release") old.Release();
                else if (action == "restart") old.Begin(new Vector2(40, 50));
                else
                {
                    var replacement = h.CreateForTip(room, old.Tip, new Vector2(40, 50), Config(), false);
                    replacement.Begin(replacement.Origin);
                    if (action == "replace-release") replacement.Release();
                }
            };
            var late = new List<RopeSyncSnapshot>();
            RopeSyncBridge.DataSink += (_, s) => late.Add(s);
            if (terminal) old.Release(); else RopeSyncBridge.RaiseSnapshotChanged(old);
            Check(!armed && late.Count == (action == "replace-release" ? 2 : 1),
                "同步接收器前订阅者重入后向后订阅者补旧快照 action=" + action + " terminal=" + terminal);
            if (action == "release") Check(!Active(late[0]), "释放后补发旧活动快照");
            else
            {
                Check(Active(late[0]), "新连接活动快照未送达后续同步接收器");
                Point(late[0].Origin, new Vector2(40, 50), "后续同步接收器只能收到新连接起点");
                if (action == "replace-release") Check(!Active(late[1]), "新实例终态顺序错误");
            }
        }
    }

    private static void AttachedPointStartReelStateHandoff()
    {
        foreach (string phase in new[] { "attached-point", "before-solve" })
        {
            using var h = new Harness(); var room = new Room(12, 12);
            room.SetTile(4, 2, Room.Tile.TerrainType.Solid);
            float pivot = 0.85f;
            var body = new Vector2(90, 78); var tail = body - Vector2.up * (52f * pivot);
            var origin = new Vector2(30, tail.y);
            var tether = h.Create(room, body, origin);
            tether.TipAnchor = () => tether.Tip.firstChunk.pos - Vector2.up * (52f * pivot);
            tether.Begin(origin);
            var target = new PhysicalObject(new BodyChunk(body, 2f)) { room = room };
            bool start = false;
            void Start()
            {
                if (start) { start = false; tether.StartReel(); }
            }
            tether.AttachToObjectPoint(target, () =>
            {
                if (phase == "attached-point") Start();
                return tether.TipAnchor();
            });
            if (phase == "before-solve") tether.BeforeRopeSolve = Start;
            tether.ReelStarted += _ => pivot = 0.5f;
            start = true; room.game.clock++; tether.Update(false, false);
            Check(!start && tether.State == RopeTetherState.Reeling && tether.Visual!.IsValid,
                "回调进入收回后仍按普通端点求解，误拒绝pivot位移 phase=" + phase);
            Point(tether.Rope!.B, tail, "状态交接这一tick应保留已冻结路线");
            Point(tether.AttachPos, tail, "不能把回调返回的新pivot坐标写成旧附着点");
            room.game.clock++; tether.Update(false, false);
            Check(tether.State == RopeTetherState.Reeling && tether.Visual!.IsValid,
                "状态交接下一tick未按冻结路线继续收回");
            Point(tether.Rope!.B, tether.TipAnchor(), "下一tick收回真实尾部补偿新pivot");
        }
    }

    private static void DeferredBeginCommittedPose()
    {
        using var h = new Harness(); var room = new Room(12, 12);
        room.SetTile(5, 1, Room.Tile.TerrainType.Solid);
        var origin = new Vector2(30, 65); var oldBody = new Vector2(110, 65);
        // 旧竖直朝向的尾部在实体中；正确向右姿态/待提交新位置都在实体上方。
        var immediate = h.Create(room, oldBody, origin);
        immediate.TipAnchor = () => immediate.Tip.firstChunk.pos - Vector2.up * (52f * 0.85f);
        immediate.Begin(origin);
        Check(!immediate.IsActive && immediate.LastRouteFailure == "InvalidSeed", "旧姿态误拒绝反例未成立");
        var tether = h.Create(room, oldBody, origin); var direction = Vector2.up;
        tether.Tip.firstChunk.setPos = new Vector2(130, 65);
        tether.TipAnchor = () => tether.Tip.firstChunk.pos - direction * (52f * 0.85f);
        var deferred = new RopeDeferredBegin(); h.Snapshots.Clear();
        deferred.Queue(() => tether.Begin(origin));
        Check(!tether.IsActive && h.Snapshots.Count == 0, "投掷排队时提前按旧姿态认证");
        // 显式模拟位置/朝向已提交，执行真实生产延后入口；不模拟整个Weapon.Update。
        tether.Tip.firstChunk.HardSetPosition(tether.Tip.firstChunk.setPos!.Value);
        tether.Tip.firstChunk.setPos = null; direction = new Vector2(1, 0);
        deferred.CompleteBodyUpdate();
        Check(tether.IsActive && tether.Visual!.IsValid && h.Snapshots.Count == 1, "已提交合法投掷姿态仍无法建绳");
        Point(tether.Rope!.B, new Vector2(130, 65) - new Vector2(1, 0) * (52f * 0.85f), "首次认证使用新姿态尾部");
        deferred.CompleteBodyUpdate();
        Check(h.Snapshots.Count == 1, "待建绳请求未一次消费");
        foreach (var throwDirection in new[] { new Vector2(1, 0), new Vector2(-1, 0), new Vector2(0, 1), new Vector2(0, -1) })
        foreach (bool scheduledPosition in new[] { false, true })
        {
            var nextBody = new Vector2(180, 160); var nextOrigin = new Vector2(140, 160);
            var shot = h.Create(room, scheduledPosition ? new Vector2(170, 160) : nextBody, nextOrigin);
            var pose = Vector2.up;
            shot.TipAnchor = () => shot.Tip.firstChunk.pos - pose * (52f * 0.85f);
            if (scheduledPosition) shot.Tip.firstChunk.setPos = nextBody;
            deferred.Queue(() => shot.Begin(nextOrigin));
            Check(!shot.IsActive, "四向投掷在位置/朝向提交前建绳");
            if (scheduledPosition)
            {
                shot.Tip.firstChunk.HardSetPosition(shot.Tip.firstChunk.setPos!.Value);
                shot.Tip.firstChunk.setPos = null;
            }
            pose = throwDirection; deferred.CompleteBodyUpdate();
            Check(shot.IsActive && shot.Visual!.IsValid, "四向投掷提交后认证失败");
            Point(shot.Rope!.B, nextBody - throwDirection * (52f * 0.85f), "四向投掷真实尾部");
        }
    }

    private static void DeferredBeginCancelReentry()
    {
        var deferred = new RopeDeferredBegin(); int calls = 0;
        deferred.Queue(() => calls++); deferred.Cancel(); deferred.CompleteBodyUpdate();
        Check(calls == 0, "拾取/清理后仍执行待建绳请求");
        deferred.Queue(() => calls += 10); deferred.Queue(() => calls++); deferred.CompleteBodyUpdate();
        Check(calls == 1, "新投掷没有覆盖旧待建绳请求");
        deferred.Queue(() => { calls++; deferred.Queue(() => calls++); });
        deferred.CompleteBodyUpdate(); Check(calls == 2, "完成回调应只消费当前请求");
        deferred.CompleteBodyUpdate(); Check(calls == 3, "完成回调排队的新请求被清除");
    }

    private static void ReelBodyUpdateCheckpoint()
    {
        foreach (string action in new[] { "reject", "normal", "restart", "replace", "release" })
        {
            using var h = new Harness(); var room = new Room(12, 12);
            var tether = h.Create(room, new Vector2(140, 30), new Vector2(30, 30));
            tether.Begin(tether.Origin); tether.StartReel(force: true);
            var chunk = tether.Tip.firstChunk; var position = chunk.pos; var velocity = new Vector2(-11, 0);
            chunk.vel = velocity;
            var checkpoint = new RopeReelBodyCheckpoint(tether);
            Check(chunk.vel.sqrMagnitude == 0f && chunk.setPos.HasValue, "收回本体积分未被暂停");
            Point(chunk.setPos!.Value, position, "本体固定在上一认证身体位置");
            // 显式模拟本体消费setPos及第三方位置扰动，不执行游戏BodyChunk.Update。
            chunk.pos = new Vector2(100, 30); chunk.vel = new Vector2(-40, 0); chunk.setPos = null;
            RopeTether? current = tether;
            if (action == "restart") tether.Begin(new Vector2(30, 80));
            else if (action == "replace")
            {
                current = h.CreateForTip(room, tether.Tip, new Vector2(30, 80), Config(), false);
                current.Begin(current.Origin);
            }
            else if (action == "release") { tether.Release(); current = null; }
            checkpoint.Restore(current);
            if (action is "restart" or "replace" or "release")
            {
                Point(chunk.pos, new Vector2(100, 30), "旧收回checkpoint不能回滚重入的新生命周期");
                Point(chunk.vel, new Vector2(-40, 0), "旧checkpoint不能覆盖新生命周期速度");
                continue;
            }
            Point(chunk.pos, position, "本体更新后恢复上一认证位置");
            Point(chunk.vel, velocity, "本体更新后恢复收回速度");
            Check(!chunk.setPos.HasValue, "不遗留下一tick待移动的位置");
            if (action == "reject") room.SetTile(4, 1, Room.Tile.TerrainType.Solid);
            room.game.clock++; tether.Update(false, false);
            if (action == "reject")
            {
                Check(!tether.IsActive && tether.LastRouteFailure != "None", "地形改变未拒绝冻结路线");
                Point(chunk.pos, position, "验收失败不能留下base.Update先行移入实体的位置");
                Point(chunk.vel, velocity, "验收失败保留先前速度");
            }
            else
            {
                Check(tether.IsActive && tether.State == RopeTetherState.Reeling && tether.Visual!.IsValid,
                    "暂停重复积分后合法收回失效");
                Point(chunk.pos, position + velocity, "每tick只沿认证冻结路线前进一次");
                for (int i = 0; i < 128; i++) new RopeReelBodyCheckpoint(tether).Restore(tether);
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 2048; i++) new RopeReelBodyCheckpoint(tether).Restore(tether);
                Check(GC.GetAllocatedBytesForCurrentThread() == before, "收回身体checkpoint逐tick产生分配");
            }
        }
    }

    private static void ObjectPointCallbackReentry()
    {
        foreach (string action in new[] { "release", "restart", "reel", "delete-target", "move-target", "remote", "normal" })
        {
            using var h = new Harness(); var room = new Room(12, 12);
            var tether = h.Create(room, new Vector2(100, 30), new Vector2(30, 30));
            tether.Begin(tether.Origin); h.Snapshots.Clear();
            var target = new PhysicalObject(new BodyChunk(new Vector2(100, 30), 2f)) { room = room };
            int attached = 0; tether.Attached += _ => attached++;
            tether.AttachToObjectPoint(target, () =>
            {
                if (action == "release") tether.Release();
                else if (action == "restart") tether.Begin(new Vector2(40, 80));
                else if (action == "reel") tether.StartReel(force: true);
                else if (action == "delete-target") target.slatedForDeletetion = true;
                else if (action == "move-target") target.room = new Room(12, 12);
                else if (action == "remote") tether.IsRemote = true;
                return target.firstChunk.pos;
            });
            if (action == "normal")
                Check(attached == 1 && tether.State == RopeTetherState.Attached && tether.AnchorKind == RopeAnchorKind.BodyChunk,
                    "正常附肢附着被拒绝");
            else
            {
                Check(attached == 0 && tether.AnchorKind == RopeAnchorKind.None,
                    "附着点回调之后提交了失效附着 action=" + action);
                if (action == "release") TerminalOnly(h, tether, "附着点回调释放");
                else if (action == "reel") Check(tether.State == RopeTetherState.Reeling && tether.Visual!.IsValid,
                    "附着点回调收回被旧附着覆盖");
                else Check(tether.State == RopeTetherState.Flying && tether.Visual!.IsValid,
                    "附着点回调后覆盖或破坏原状态 action=" + action);
                if (action == "restart") Point(tether.Rope!.A, new Vector2(40, 80), "附着点回调重启起点");
                Check(h.Snapshots.All(s => s.State != (byte)RopeTetherState.Attached),
                    "附着点回调发布了过期Attached action=" + action);
            }
        }
    }

    private static void SnapshotReplacementNoStaleNotification()
    {
        foreach (bool fromSink in new[] { false, true })
        foreach (bool terminal in new[] { false, true })
        foreach (bool releaseReplacement in new[] { false, true })
        {
            using var h = new Harness(); var room = new Room(12, 12);
            var old = h.Create(room, new Vector2(100, 30), new Vector2(30, 30));
            old.Begin(old.Origin); h.Snapshots.Clear();
            RopeTether? replacement = null;
            void Replace(RopeTether source, RopeSyncSnapshot snapshot)
            {
                if (!ReferenceEquals(source, old) || Active(snapshot) == terminal || replacement is not null) return;
                replacement = h.CreateForTip(room, old.Tip, new Vector2(40, 30), Config(), false);
                replacement.Begin(replacement.Origin);
                if (releaseReplacement) replacement.Release();
            }
            if (fromSink) RopeSyncBridge.DataSink = (_, s) => Replace(old, s);
            else h.Listen(Replace);
            var late = new List<(RopeTether Tether, RopeSyncSnapshot Snapshot)>();
            h.Listen((t, s) => late.Add((t, s)));
            if (terminal) old.Release();
            else RopeSyncBridge.RaiseSnapshotChanged(old);
            Check(replacement is not null, "替换实例反例未触发");
            Check(late.Count == (releaseReplacement ? 2 : 1) && late.All(s => ReferenceEquals(s.Tether, replacement)),
                "新实例发布后向后续观察者补发旧实例通知 sink=" + fromSink + " terminal=" + terminal);
            Check(Active(late[0].Snapshot) && (!releaseReplacement || !Active(late[1].Snapshot)),
                "新实例活动/终态通知顺序错误");
            if (!releaseReplacement)
                Check(RopeSyncBridge.TryGet(old.Tip, out var current) && ReferenceEquals(current, replacement),
                    "旧实例释放注销了替换实例");
            else Check(!RopeSyncBridge.TryGet(old.Tip, out _), "新实例显式释放后仍注册");
        }
    }

    private static void SnapshotSupersededNoPublication()
    {
        foreach (bool releaseReplacement in new[] { false, true })
        {
            using var h = new Harness(); var room = new Room(12, 12);
            var old = h.Create(room, new Vector2(100, 30), new Vector2(30, 30)); old.Begin(old.Origin);
            var replacement = h.CreateForTip(room, old.Tip, new Vector2(40, 30), Config(), false);
            replacement.Begin(replacement.Origin);
            if (releaseReplacement) replacement.Release();
            h.Snapshots.Clear(); int sinkCalls = 0;
            RopeSyncBridge.DataSink = (_, _) => sinkCalls++;
            RopeSyncBridge.RaiseSnapshotChanged(old); old.Release();
            Check(sinkCalls == 0 && h.Snapshots.Count == 0, "被替换旧实例仍向同步端发送状态");
            // 同一旧对象显式Begin后重新成为权威，不能永久禁用其后续正常通知。
            old.Begin(new Vector2(50, 30));
            Check(sinkCalls == 1 && h.Snapshots.Count == 1 && Active(h.Snapshots[0]), "重新注册后正常通知未恢复");
            Check(RopeSyncBridge.TryGet(old.Tip, out var current) && ReferenceEquals(current, old), "显式重新Begin未恢复注册");
        }
    }

    private static void TipAnchorCallbackReentry()
    {
        foreach (string phase in new[] { "begin", "update", "start-reel", "reeling" })
        foreach (bool restart in new[] { false, true })
        {
            using var h = new Harness(); var room = new Room(12, 12);
            var tether = h.Create(room, new Vector2(100, 30), new Vector2(30, 30));
            tether.Begin(tether.Origin);
            if (phase == "reeling") tether.StartReel(force: true);
            bool armed = true;
            var nextOrigin = new Vector2(40, 80); var nextTip = new Vector2(140, 80);
            tether.TipAnchor = () =>
            {
                var point = tether.Tip.firstChunk.pos;
                if (armed)
                {
                    armed = false;
                    if (restart)
                    {
                        tether.Tip.firstChunk.HardSetPosition(nextTip);
                        tether.Begin(nextOrigin);
                    }
                    else tether.Release();
                }
                return point;
            };
            if (phase == "begin") tether.Begin(new Vector2(30, 40));
            else if (phase == "start-reel") tether.StartReel(force: true);
            else { room.game.clock++; tether.Update(false, false); }
            Check(!armed, "锚点重入测试未采样phase=" + phase);
            if (restart)
            {
                Check(tether.IsActive && tether.Visual!.IsValid && tether.State == RopeTetherState.Flying,
                    "锚点重启被旧流程覆盖phase=" + phase);
                Point(tether.Rope!.A, nextOrigin, "锚点重启起点phase=" + phase);
                Point(tether.Rope.B, nextTip, "锚点重启终点phase=" + phase);
                Check(RopeSyncBridge.TryGet(tether.Tip, out var current) && ReferenceEquals(current, tether), "锚点重启失去注册");
            }
            else Check(!tether.IsActive && tether.Rope is null && tether.Visual is null, "锚点释放被复活phase=" + phase);
        }
    }

    private static void OwnerCallbackReentry()
    {
        foreach (bool begin in new[] { false, true })
        foreach (bool restart in new[] { false, true })
        {
            using var h = new Harness(); var room = new Room(12, 12);
            var tether = h.Create(room, new Vector2(100, 30), new Vector2(30, 30));
            tether.Begin(tether.Origin);
            bool armed = true;
            tether.OwnerBodyChunk = () =>
            {
                if (armed)
                {
                    armed = false;
                    if (restart) tether.Begin(new Vector2(40, 50));
                    else tether.Release();
                }
                return null;
            };
            if (begin) tether.Begin(new Vector2(20, 30));
            else { room.game.clock++; tether.Update(false, false); }
            Check(!armed, "Owner重入未执行");
            if (restart)
            {
                Check(tether.IsActive && tether.Visual!.IsValid, "Owner重启被覆盖");
                Point(tether.Rope!.A, new Vector2(40, 50), "Owner重启起点");
            }
            else Check(!tether.IsActive && tether.Visual is null, "Owner释放被旧流程复活");
        }
    }

    private static void ReturnedTerminalRestart()
    {
        using var h = new Harness(); var room = new Room(12, 12);
        var cfg = Config(); cfg.ReelSpeed = 200;
        var tether = h.Create(room, new Vector2(100, 30), new Vector2(30, 30), cfg);
        tether.Begin(tether.Origin); tether.StartReel(force: true);
        int returned = 0; tether.Returned += _ => returned++;
        bool restart = true;
        h.Listen((t, s) =>
        {
            if (!restart || s.State != (byte)RopeTetherState.Returned) return;
            restart = false;
            t.Tip.firstChunk.HardSetPosition(new Vector2(140, 80));
            t.Begin(new Vector2(40, 80));
        });
        room.game.clock++; tether.Update(false, false);
        Check(!restart && returned == 0 && tether.IsActive && tether.Visual!.IsValid, "旧Returned事件清理新一代连接");
        Point(tether.Rope!.A, new Vector2(40, 80), "Returned终态重启起点");
        Check(RopeSyncBridge.TryGet(tether.Tip, out var current) && ReferenceEquals(current, tether), "Returned重启注销新连接");
    }

    private static void SnapshotRevisionNoStaleNotification()
    {
        using (var h = new Harness())
        {
            var room = new Room(12, 12);
            var tether = h.Create(room, new Vector2(100, 30), new Vector2(30, 30));
            bool release = true;
            RopeSyncBridge.DataSink = (_, s) =>
            {
                if (release && Active(s)) { release = false; tether.Release(); }
            };
            tether.Begin(tether.Origin);
            Check(!tether.IsActive && h.Snapshots.Count == 1 && !Active(h.Snapshots[0]),
                "DataSink重入Release后向事件观察者补发旧Flying");
        }
        using (var h = new Harness())
        {
            var room = new Room(12, 12);
            var tether = h.Create(room, new Vector2(100, 30), new Vector2(30, 30));
            bool release = true;
            h.Listen((t, s) => { if (release && Active(s)) { release = false; t.Release(); } });
            var late = new List<RopeSyncSnapshot>(); h.Listen((_, s) => late.Add(s));
            tether.Begin(tether.Origin);
            Check(!tether.IsActive && late.Count == 1 && !Active(late[0]), "事件前订阅者释放后向后订阅者补发旧Flying");
        }
    }

    private static void StartReelCurrentTipCrossWall()
    {
        using var h = new Harness(); var room = WallRoom();
        var tether = h.Create(room, new Vector2(50, 70), new Vector2(30, 70));
        tether.Begin(tether.Origin); int started = 0; tether.ReelStarted += _ => started++;
        tether.Tip.firstChunk.HardSetPosition(new Vector2(150, 70));
        tether.StartReel(force: true);
        Check(!tether.IsActive && started == 0 && tether.LastRouteFailure == "EndpointMotionBlocked",
            "收回前未采样当前跨墙端点，沿旧合法路线隔墙拉回");
        Point(tether.Tip.firstChunk.pos, new Vector2(150, 70), "拒绝收回不偷偷搬动矛");
    }

    private static void ReelActualAnchorFailureRollsBack()
    {
        using var h = new Harness(); var room = new Room(12, 12);
        var tether = h.Create(room, new Vector2(100, 30), new Vector2(30, 30));
        tether.Begin(tether.Origin); tether.StartReel(force: true);
        var old = tether.Tip.firstChunk.pos; var velocity = new Vector2(3, 4); tether.Tip.firstChunk.vel = velocity;
        int samples = 0;
        tether.TipAnchor = () => ++samples == 2 ? new Vector2(float.NaN, 30) : tether.Tip.firstChunk.pos;
        int rejected = 0; tether.RouteRejected += _ => rejected++;
        room.game.clock++; tether.Update(false, false);
        Check(rejected == 1 && !tether.IsActive, "收回真实锚点失败未结束");
        Point(tether.Tip.firstChunk.pos, old, "实际锚点二次认证失败恢复原位置");
        Point(tether.Tip.firstChunk.vel, velocity, "实际锚点二次认证失败恢复原速度");
    }

    private static void FacadeActiveZeroAllocation()
    {
        var room = new Room(12, 12); var cfg = Config(); var visual = new SoftRopeVisual(32);
        var a = new Vector2(30, 30); var b = new Vector2(150, 30); var output = new Vector2[2];
        visual.SnapTo(a, b);
        for (int i = 0; i < 128; i++)
        {
            room.game.clock++; var shift = new Vector2(i % 2, 0);
            visual.Step(room, a + shift, b + shift, 120, cfg); visual.CopyRenderPath(output, 1, 0.5f, 0.6f);
        }
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 2048; i++)
        {
            room.game.clock++; var shift = new Vector2(i % 2, 0);
            visual.Step(room, a + shift, b + shift, 120, cfg); visual.CopyRenderPath(output, 1, 0.5f, 0.6f);
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Check(allocated == 0 && visual.IsValid && visual.Count == 2, "活动门面/路线复制分配=" + allocated);
        Console.WriteLine("  活动门面2048步预热后新增线程分配=0；不含Unity网格、游戏或联机消费者");
    }

    private static RopeTetherConfig Config() => new()
    {
        Thickness = 0.6f, MaxLength = 1000f, PayoutSpeed = 0f,
        ReelSpeed = 11f, PullReleaseOver = 1000f, EnableProfiling = false,
        RouteMaxNodes = 128, RouteMaxOperations = 1024, RouteMaxColliderTests = 8192
    };

    private static Room WallRoom()
    {
        var room = new Room(12, 12);
        room.abstractRoom.index = 7;
        for (int y = 0; y < room.TileHeight; y++) room.SetTile(4, y, Room.Tile.TerrainType.Solid);
        return room;
    }

    private static Room ReelRoom()
    {
        var room = new Room(12, 12);
        room.abstractRoom.index = 9;
        room.SetTile(4, 2, Room.Tile.TerrainType.Solid);
        return room;
    }

    private static Vector2[] ReelPath() => new[]
    {
        new Vector2(30, 30), new Vector2(70, 75),
        new Vector2(110, 75), new Vector2(150, 30)
    };

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("RopeRouteRuntimeTests：" + message);
    }

    private static void Point(Vector2 actual, Vector2 expected, string label, float tolerance = 0f) =>
        Check(float.IsFinite(actual.x) && float.IsFinite(actual.y)
            && Math.Abs(actual.x - expected.x) <= tolerance && Math.Abs(actual.y - expected.y) <= tolerance,
            $"{label}；实际={actual}，期望={expected}");

    private static void Near(float actual, float expected, string label, float tolerance = 0.001f) =>
        Check(float.IsFinite(actual) && Math.Abs(actual - expected) <= tolerance,
            $"{label}；实际={actual}，期望={expected}");

    private static void Path(IReadOnlyList<Vector2> actual, IReadOnlyList<Vector2> expected, string label,
        float tolerance = 0f)
    {
        Check(actual.Count == expected.Count, label + " 节点数变化");
        for (int i = 0; i < expected.Count; i++) Point(actual[i], expected[i], label + " 节点" + i, tolerance);
    }

    private static void ThrowsArgument(Action run, string label)
    {
        try { run(); }
        catch (ArgumentException) { return; }
        throw new InvalidOperationException(label + " 应拒绝非法输入");
    }

    private static bool Active(RopeSyncSnapshot snapshot) => (RopeTetherState)snapshot.State is
        RopeTetherState.Flying or RopeTetherState.Attached or RopeTetherState.Reeling or RopeTetherState.Dragging;

    private static void TerminalOnly(Harness h, RopeTether tether, string label)
    {
        Check(h.Snapshots.Count == 1, label + " 只能发布一次释放终态");
        var snapshot = h.Snapshots[0];
        Check(!Active(snapshot) && snapshot.State == (byte)RopeTetherState.Idle
            && snapshot.ParticlePositions.Length == 0 && snapshot.AnchorKind == (byte)RopeAnchorKind.None,
            label + " 发布了活动形状或残留锚点");
        Check(!tether.IsActive && tether.Visual is null && tether.Rope is null,
            label + " 未立即结束连接");
        Check(!RopeSyncBridge.TryGet(tether.Tip, out _), label + " 未注销桥接实例");
    }

    private static void InitialSuspendedSafety(Harness h, RopeTether tether, string label)
    {
        Check(tether.IsActive && tether.RouteSuspended && !tether.HasCurrentRoute && !tether.Broken
            && tether.Visual is { IsValid: false, CanDraw: false, IsReplay: false }, label + "：无证书连接未安全暂停");
        Check(tether.RopeLength == 0f && tether.CornerCount == 0 && tether.ReelProgress == 1f,
            label + "：初始失败伪造弧长、固定角或收回进度");
        Check(tether.Visual!.CopyRenderPath(new Vector2[128], 8, 1f, 1f) == 0
            && tether.Visual.CopySecondaryRenderPath(new Vector2[256]) == 0,
            label + "：暂停容器仍输出非法绘制形状");
        Check(h.Snapshots.Count == 0 && tether.CaptureSnapshot().ParticlePositions.Length == 0
            && tether.TerminationReason == "None", label + "：暂停发送旧形状或伪造释放终态");
        Check(RopeSyncBridge.TryGet(tether.Tip, out var current) && ReferenceEquals(current, tether),
            label + "：暂停注销了连接");
    }

    private static void InitialWallEndpointRecover()
    {
        foreach (string mode in new[] { "tip-in-wall", "origin-in-wall", "cross-wall" })
        {
            using var h = new Harness(); var room = WallRoom(); var cfg = Config();
            cfg.KeepConnectionOnRouteFailure = true; cfg.MaxLength = 10f; cfg.BreakOver = 1f; cfg.BreakGraceTicks = 1;
            var origin = mode == "origin-in-wall" ? new Vector2(90, 70) : new Vector2(30, 70);
            var tip = mode == "tip-in-wall" ? new Vector2(90, 70) : new Vector2(150, 70);
            var tether = h.Create(room, tip, origin, cfg); var chunk = tether.Tip.firstChunk;
            var owner = new PhysicalObject(new BodyChunk(new Vector2(30, 70), 3f)) { room = room };
            owner.firstChunk.vel = new Vector2(7, 2); chunk.vel = new Vector2(9, 3);
            tether.OwnerBodyChunk = () => owner.firstChunk;
            int rejected = 0, forces = 0, reels = 0;
            tether.RouteRejected += t => { rejected++; Check(t.RouteSuspended && t.IsActive, "初始地形拒绝未保留活动连接"); };
            tether.TipForce += _ => forces++; tether.ReelStarted += _ => reels++;
            tether.Begin(origin); int generation = tether.Generation;
            var rope = tether.Rope; var visual = tether.Visual;
            InitialSuspendedSafety(h, tether, mode);
            tether.AttachFromTip();
            for (int i = 0; i < 8; i++) { room.game.clock++; tether.Update(false, true); }
            tether.DetachAnchor(); tether.StartReel(force: true);
            for (int i = 0; i < 8; i++) { room.game.clock++; tether.Update(false, false); }
            InitialSuspendedSafety(h, tether, mode + "重复失败");
            Check(rejected == 1 && forces == 0 && reels == 0 && tether.SevereStretchTicks == 0
                && tether.State == RopeTetherState.Dragging, "初始暂停按失败次数/超长断开、施力或冻结回收");
            Point(chunk.pos, tip, "初始认证失败不搬身体"); Point(chunk.vel, new Vector2(9, 3), "初始暂停不刹车/拖拽");
            Point(owner.firstChunk.pos, new Vector2(30, 70), "初始暂停不搬owner");
            Point(owner.firstChunk.vel, new Vector2(7, 2), "初始暂停不施加张力");
            Check(chunk.collideWithTerrain && !chunk.goThroughFloors, "无证书连接不能关闭普通身体碰撞");
            cfg.MaxLength = 1000f; cfg.BreakOver = 0f;
            tether.Origin = new Vector2(32, 90); chunk.HardSetPosition(new Vector2(55, 90));
            room.game.clock++; tether.Update(false, false);
            Check(tether.HasCurrentRoute && !tether.RouteSuspended && tether.LastRouteFailure == "None"
                && generation == tether.Generation && ReferenceEquals(rope, tether.Rope) && ReferenceEquals(visual, tether.Visual)
                && h.Snapshots.Count == 1 && Active(h.Snapshots[0]), "离墙后未按真实端点同代恢复");
            Point(tether.Rope!.A, tether.Origin, "恢复真实起点"); Point(tether.Rope.B, chunk.pos, "恢复真实末端");
            Check(tether.RopeLength > 0f && reels == 0, "恢复不能借机伪造收回");
        }
    }

    private static void InitialBudgetRecover()
    {
        foreach (bool operationBudget in new[] { false, true })
        {
            using var h = new Harness(); var room = new Room(12, 12); var cfg = Config();
            cfg.KeepConnectionOnRouteFailure = true;
            if (operationBudget) cfg.RouteMaxOperations = 0; else cfg.RouteMaxColliderTests = 0;
            var tether = h.Create(room, new Vector2(100, 30), new Vector2(30, 30), cfg);
            int rejected = 0; tether.RouteRejected += _ => rejected++;
            tether.Begin(tether.Origin); int generation = tether.Generation;
            InitialSuspendedSafety(h, tether, "初次预算失败");
            Check(tether.LastRouteFailure == "BudgetExceeded" && rejected == 1, "初次预算失败原因或通知错误");
            var rope = tether.Rope; var visual = tether.Visual;
            tether.Origin = new Vector2(40, 80); tether.Tip.firstChunk.HardSetPosition(new Vector2(140, 80));
            room.game.clock++; tether.Update(false, false); InitialSuspendedSafety(h, tether, "预算仍不足");
            cfg.RouteMaxOperations = 1024; cfg.RouteMaxColliderTests = 8192;
            room.game.clock++; tether.Update(false, false);
            Check(tether.HasCurrentRoute && !tether.RouteSuspended && generation == tether.Generation
                && ReferenceEquals(rope, tether.Rope) && ReferenceEquals(visual, tether.Visual)
                && rejected == 1 && h.Snapshots.Count == 1, "预算恢复未同代认证当前端点或重复发布");
            Point(tether.Rope!.A, tether.Origin, "预算恢复不能用初始旧起点");
            Point(tether.Rope.B, tether.Tip.firstChunk.pos, "预算恢复不能用初始旧末端");
        }
    }

    private static void InitialDefaultBudgetTerminal()
    {
        using var h = new Harness(); var room = new Room(12, 12); var cfg = Config(); cfg.RouteMaxColliderTests = 0;
        var tether = h.Create(room, new Vector2(100, 30), new Vector2(30, 30), cfg);
        int rejected = 0; tether.RouteRejected += t => { rejected++; Check(!t.IsActive, "基础默认仍应先释放再通知"); };
        tether.Begin(tether.Origin); TerminalOnly(h, tether, "基础默认初次预算失败");
        Check(rejected == 1 && !tether.RouteSuspended && !tether.Broken
            && tether.TerminationReason == "BudgetExceeded", "基础默认fail-fast语义改变");
    }

    private static void InitialInvalidInputsTerminal()
    {
        foreach (string mode in new[] { "nan-origin", "infinite-origin", "nan-tip", "infinite-tip", "distance-overflow", "material", "deleted", "different-room" })
        {
            using var h = new Harness(); var room = new Room(12, 12); var cfg = Config(); cfg.KeepConnectionOnRouteFailure = true;
            var origin = new Vector2(30, 30); var end = new Vector2(100, 30);
            if (mode == "nan-origin") origin.x = float.NaN;
            if (mode == "infinite-origin") origin.x = float.PositiveInfinity;
            if (mode == "nan-tip") end.y = float.NaN;
            if (mode == "infinite-tip") end.y = float.NegativeInfinity;
            if (mode == "distance-overflow") { origin.x = -float.MaxValue; end.x = float.MaxValue; }
            if (mode == "material") cfg.MaxLength = float.NaN;
            var tether = h.Create(room, end, origin, cfg); RopeSpearProductionPolicy.Apply(tether);
            if (mode == "deleted") tether.Tip.slatedForDeletetion = true;
            if (mode == "different-room") tether.Tip.room = new Room(12, 12);
            int rejected = 0; tether.RouteRejected += _ => rejected++;
            tether.Begin(origin); TerminalOnly(h, tether, "初次非法输入" + mode);
            Check(rejected == 1 && !tether.RouteSuspended && !tether.Broken
                && tether.TerminationReason == (mode == "distance-overflow" ? "NonFinite" : "InvalidInitialization"),
                "配置或第一方强制保留策略吞掉非法输入/lifecycle终止 mode=" + mode);
        }
    }

    private static void InitialRejectedReentry()
    {
        foreach (string action in new[] { "release", "restart", "replace" })
        {
            using var h = new Harness(); var room = WallRoom(); var cfg = Config(); cfg.KeepConnectionOnRouteFailure = true;
            var tether = h.Create(room, new Vector2(90, 70), new Vector2(30, 70), cfg);
            int early = 0, late = 0; RopeTether? next = null;
            tether.RouteRejected += t =>
            {
                early++; Check(t.RouteSuspended && t.IsActive, "初次拒绝回调未观察暂停状态");
                if (action == "release") { t.Release(); return; }
                t.Tip.firstChunk.HardSetPosition(new Vector2(50, 90));
                next = action == "restart" ? t : h.CreateForTip(room, t.Tip, new Vector2(30, 90), cfg, false);
                next.Begin(new Vector2(30, 90));
            };
            tether.RouteRejected += _ => { late++; tether.Release(); };
            tether.Begin(tether.Origin);
            Check(early == 1 && late == 0 && h.Snapshots.Count == 1, "旧初次拒绝栈重复发布或多播影响新状态 action=" + action);
            if (action == "release") TerminalOnly(h, tether, "初次暂停事件显式Release");
            else
            {
                Check(next is { IsActive: true, RouteSuspended: false } && next.HasCurrentRoute
                    && next.LastRouteFailure == "None" && Active(h.Snapshots[0]), "旧初次失败覆盖新Begin/替换");
                Check(RopeSyncBridge.TryGet(tether.Tip, out var current) && ReferenceEquals(current, next), "旧初次失败注销新连接");
                Point(next!.Rope!.A, new Vector2(30, 90), "新代起点"); Point(next.Rope.B, new Vector2(50, 90), "新代真实末端");
            }
        }
    }

    private static void InitialRejectedRecoveryReentry()
    {
        using var h = new Harness(); var room = WallRoom(); var cfg = Config(); cfg.KeepConnectionOnRouteFailure = true;
        var tether = h.Create(room, new Vector2(90, 70), new Vector2(30, 70), cfg); int early = 0, late = 0;
        tether.RouteRejected += t =>
        {
            early++; t.Tip.firstChunk.HardSetPosition(new Vector2(50, 70)); room.game.clock++; t.Update(false, false);
        };
        tether.RouteRejected += _ => { late++; tether.Release(); };
        tether.Begin(tether.Origin);
        Check(early == 1 && late == 0 && tether.HasCurrentRoute && !tether.RouteSuspended
            && h.Snapshots.Count == 1 && Active(h.Snapshots[0]), "同代重入恢复后仍发送过期暂停事件/重复发布");
    }

    private static void InitialBeginDelegateReentry()
    {
        foreach (string phase in new[] { "owner", "authority", "tip" })
        foreach (string action in new[] { "release", "restart", "replace", "replay" })
        {
            using var h = new Harness(); var room = new Room(12, 12);
            var tether = h.Create(room, new Vector2(100, 30), new Vector2(30, 30)); tether.Begin(tether.Origin);
            h.Snapshots.Clear(); bool armed = true; RopeTether? next = null;
            var origin = new Vector2(40, 110); var end = new Vector2(140, 110);
            void Reenter()
            {
                if (!armed) return; armed = false;
                if (action == "release") { tether.Release(); return; }
                if (action == "replay")
                {
                    tether.IsRemote = true; tether.ApplySnapshot(Snapshot(room, Line(origin, end, 8))); return;
                }
                tether.Tip.firstChunk.HardSetPosition(end);
                next = action == "restart" ? tether : h.CreateForTip(room, tether.Tip, origin, Config(), false);
                next.Begin(origin);
            }
            if (phase == "owner") tether.OwnerBodyChunk = () => { Reenter(); return null; };
            if (phase == "authority") RopeSyncBridge.IsLocalOverride = _ => { Reenter(); return true; };
            if (phase == "tip") tether.TipAnchor = () => { var old = tether.Tip.firstChunk.pos; Reenter(); return old; };
            tether.Begin(new Vector2(30, 50)); Check(!armed, "初次Begin外部委托反例未执行");
            if (action == "release") TerminalOnly(h, tether, "初次Begin委托Release " + phase);
            else if (action == "replay")
            {
                Check(tether.IsRemote && tether.Visual is { IsReplay: true, IsValid: false }
                    && h.Snapshots.Count == 0, "初次Begin旧栈覆盖同代回放状态 " + phase);
                Point(tether.Rope!.A, origin, "保留回放起点"); Point(tether.Rope.B, end, "保留回放末端");
            }
            else
            {
                Check(next != null && next.HasCurrentRoute && h.Snapshots.Count == 1,
                    "初次Begin旧栈覆盖新状态/重复发布 " + phase + action);
                Point(next!.Rope!.A, origin, "委托重入新起点"); Point(next.Rope.B, end, "委托重入新末端");
                Check(RopeSyncBridge.TryGet(tether.Tip, out var current) && ReferenceEquals(current, next), "委托重入失去新注册");
            }
        }
    }

    private static void InitialBeginSamplesAfterDelegates()
    {
        foreach (bool authority in new[] { false, true })
        {
            using var h = new Harness(); var room = new Room(12, 12);
            var tether = h.Create(room, new Vector2(100, 30), new Vector2(30, 30)); bool armed = true;
            var end = new Vector2(150, 30);
            void Move() { if (armed) { armed = false; tether.Tip.firstChunk.HardSetPosition(end); } }
            if (authority) RopeSyncBridge.IsLocalOverride = _ => { Move(); return true; };
            else tether.OwnerBodyChunk = () => { Move(); return null; };
            tether.Begin(tether.Origin);
            Check(!armed && tether.HasCurrentRoute && h.Snapshots.Count == 1, "owner/权限移动身体后仍认证发布旧锚点");
            Point(tether.Rope!.B, end, "初次Begin取委托完成后的真实末端");
            Point(h.Snapshots[0].ParticlePositions[^1], end, "初次快照取真实末端");
        }
    }

    private static void InitialRecoveryPreservesHistory()
    {
        using var h = new Harness(); var room = WallRoom(); var cfg = Config(); cfg.KeepConnectionOnRouteFailure = true;
        var tether = h.Create(room, new Vector2(90, 70), new Vector2(30, 70), cfg); tether.Begin(tether.Origin);
        tether.Tip.firstChunk.HardSetPosition(new Vector2(50, 70)); room.game.clock++; tether.Update(false, false);
        Check(tether.HasCurrentRoute, "初次离墙恢复夹具未认证");
        var history = tether.Visual!.CapturePositions(); h.Snapshots.Clear();
        tether.Tip.firstChunk.HardSetPosition(new Vector2(150, 70)); room.game.clock++; tether.Update(false, false);
        Check(tether.RouteSuspended && !tether.HasCurrentRoute && tether.LastRouteFailure == "EndpointMotionBlocked", "恢复后未保留端点扫掠安全约束");
        tether.Origin = new Vector2(130, 70);
        for (int i = 0; i < 3; i++) { room.game.clock++; tether.Update(false, false); }
        Check(tether.RouteSuspended && !tether.HasCurrentRoute && !tether.Visual.CanDraw && h.Snapshots.Count == 0,
            "已认证历史失败后被初次重试分支洗成墙另一侧直线");
        Path(tether.Visual.CapturePositions(), history, "已认证连接后续失败不丢历史");
    }

    private static void LocalBeginCertifiedPublication()
    {
        using var h = new Harness();
        var room = new Room(12, 12);
        room.abstractRoom.index = 3;
        var origin = new Vector2(30, 30);
        var tether = h.Create(room, new Vector2(150, 30), origin);
        tether.Begin(origin);
        Check(tether.IsActive && tether.Visual is { IsValid: true, IsReplay: false, CanDraw: true },
            "合法 Begin 必须先认证再活动");
        Check(h.Snapshots.Count == 1 && Active(h.Snapshots[0]), "合法 Begin 没有活动快照");
        Check(tether.Visual!.Count == 2 && h.Snapshots[0].ParticlePositions.Length == 8,
            "实际路线两点与八点发送协议混用");
        Point(h.Snapshots[0].Origin, origin, "Begin 快照起点");
        for (int i = 1; i <= 4; i++)
        {
            tether.Origin = origin + new Vector2(i, 0);
            tether.Tip.firstChunk.HardSetPosition(new Vector2(150 + i, 30));
            room.game.clock++;
            tether.Update(false, false);
        }
        Check(h.Snapshots.Count == 5, "活动 tick 应各发布一次认证形状");
        foreach (var snapshot in h.Snapshots)
            Check(snapshot.IsValidForRoom(3) && snapshot.ParticlePositions.Length >= 8,
                "本地发布不满足协议");
    }

    private static void LocalBeginCrossWallTerminal()
    {
        using var h = new Harness();
        var room = WallRoom();
        var tether = h.Create(room, new Vector2(150, 70), new Vector2(30, 70));
        int rejected = 0;
        tether.RouteRejected += t => { rejected++; Check(!t.IsActive, "拒绝回调前连接未结束"); };
        tether.Begin(new Vector2(30, 70));
        TerminalOnly(h, tether, "穿墙种子 Begin");
        Check(rejected == 1 && tether.LastRouteFailure == "InvalidSeed", "穿墙种子拒绝原因或事件错误");
    }

    private static void EndpointCrossWallRejectedTerminal()
    {
        using var h = new Harness();
        var room = WallRoom();
        var tether = h.Create(room, new Vector2(50, 70), new Vector2(30, 50));
        tether.Begin(tether.Origin);
        var visual = tether.Visual!;
        var before = visual.CapturePositions();
        int rejected = 0;
        tether.RouteRejected += _ => rejected++;
        h.Snapshots.Clear();
        tether.Origin = new Vector2(130, 50);
        tether.Tip.firstChunk.HardSetPosition(new Vector2(150, 70));
        room.game.clock++;
        tether.Update(false, false);
        TerminalOnly(h, tether, "端点同时跨整墙");
        Check(rejected == 1 && tether.LastRouteFailure == "EndpointMotionBlocked", "跨墙未报告端点运动拒绝");
        Check(!visual.CanDraw && !visual.IsValid && !visual.IsReplay, "旧 Visual 仍允许绘制失败路线");
        Path(visual.CapturePositions(), before, "失败保留旧路径但撤销认证");
        Check(visual.CopyRenderPath(new Vector2[128], 8, 0.5f, 0.6f) == 0, "失败旧路线仍输出绘制点");
    }

    private static void FacadeReplayNextStepRejectsSeed()
    {
        var room = WallRoom();
        var cfg = Config();
        var a = new Vector2(30, 70); var b = new Vector2(150, 70);
        var rope = new TerrainRope(room, a, b, cfg);
        var path = new[] { a, b };
        rope.SetPositions(a, b, path);
        Check(rope.Visual is { IsReplay: true, IsValid: false, CanDraw: true }, "SetPositions 冒充本地认证");
        Path(rope.Visual.CapturePositions(), path, "纯回放实际两点");
        rope.Update(a, b, cfg, 120);
        Check(!rope.Visual.IsValid && !rope.Visual.IsReplay && !rope.Visual.CanDraw
            && rope.Visual.RouteFailure == "InvalidSeed" && rope.Visual.WorldQueries > 0,
            "回放后的本地 Step 未重新认证穿墙种子");
    }

    private static void FrozenTwoNodesEightPointProtocol()
    {
        var room = new Room(12, 12); var cfg = Config();
        var a = new Vector2(30, 30); var b = new Vector2(150, 30);
        var rope = new TerrainRope(room, a, b, cfg);
        var frozen = new[] { a, b };
        Check(rope.SetFrozenPositions(frozen, cfg), "两点冻结形状被旧协议下限拒绝");
        Check(rope.Visual.IsValid && !rope.Visual.IsReplay && rope.Visual.Count == 2,
            "冻结认证不得补入协议点或变成回放");
        Path(rope.Visual.CapturePositions(), frozen, "实际冻结两点");
        var snapshot = Snapshot(room, rope.Visual.CaptureSnapshotPositions());
        Check(snapshot.ParticlePositions.Length == 8 && snapshot.IsValidForRoom(room.abstractRoom.index),
            "发送快照未补足八点");
        Point(snapshot.ParticlePositions[0], a, "协议起点");
        Point(snapshot.ParticlePositions[^1], b, "协议终点");
        for (int i = 0; i < 8; i++) Point(snapshot.ParticlePositions[i], a + (b - a) * (i / 7f), "协议共线补点", 0.00002f);
        snapshot.ParticlePositions = frozen;
        Check(!snapshot.IsValidForRoom(room.abstractRoom.index), "接收协议被偷偷放宽为两点");
        frozen[0] = new Vector2(999, 999);
        Point(rope.A, a, "冻结输入必须复制");
    }

    private static void FrozenShapeNoTightening()
    {
        var room = new Room(12, 12); var cfg = Config();
        var path = new[] { new Vector2(20, 20), new Vector2(40, 70), new Vector2(60, 30),
            new Vector2(60, 30), new Vector2(90, 80), new Vector2(140, 20) };
        var rope = new TerrainRope(room, path[0], path[^1], cfg);
        Check(rope.SetFrozenPositions(path, cfg), "空地合法冻结折线被拒绝");
        Path(rope.Visual.CapturePositions(), path, "冻结不能做局部收紧或删重复点");
        Check(rope.Visual.Tightenings == 0 && rope.Rope.bends.Count == path.Length - 2,
            "冻结验证偷偷收紧或遗漏本体绕点");
        for (int i = 1; i < path.Length - 1; i++) Point(rope.Rope.bends[i - 1].pos, path[i], "本体绕点同步");
        var invalid = path.ToArray(); invalid[2].x = float.NaN;
        Check(!rope.SetFrozenPositions(invalid, cfg) && !rope.Visual.CanDraw, "非有限冻结未撤销认证");
        Path(rope.Visual.CapturePositions(), path, "非法冻结不得提交候选节点");
    }

    private static void RenderCompleteNoTopologyInterpolation()
    {
        var room = new Room(20, 20); var cfg = Config();
        var rope = new TerrainRope(room, new Vector2(20, 20), new Vector2(140, 20), cfg);
        foreach (int count in new[] { 2, 128, 4, 9 })
        {
            var path = new Vector2[count];
            for (int i = 0; i < count; i++) path[i] = new Vector2(20 + i * 2, 30 + (i % 3) * 10);
            rope.SetPositions(path[0], path[^1], path);
            var output = new Vector2[count + 1]; output[^1] = new Vector2(-99, -99);
            foreach (int subdivisions in new[] { 1, 4, 16 })
            foreach (float time in new[] { 0f, 0.5f, 1f })
            {
                Check(rope.Visual.CopyRenderPath(output, subdivisions, time, 0.6f) == count,
                    "绘制产生细分点或截断完整路线");
                Path(output.Take(count).ToArray(), path, "不同拓扑不做索引插值");
                for (int i = 0; i < count; i++) Point(rope.Visual.Interpolated(i, time), path[i], "路线点不可时间插值");
                Point(output[^1], new Vector2(-99, -99), "绘制不能写过完整路线");
            }
            ThrowsArgument(() => rope.Visual.CopyRenderPath(new Vector2[count - 1], 1, 1, 0.6f), "不足绘制缓冲");
            var protocol = rope.Visual.CaptureSnapshotPositions();
            int extra = Math.Max(8, count) - count;
            Point(protocol[0], path[0], "协议保留首节点");
            for (int i = 1; i < count; i++) Point(protocol[i + extra], path[i], "协议保留全部角及次序");
            Check(rope.Rope.bends.Count == count - 2, "本体数据容器截掉路线节点");
            Near(rope.Rope.totalLength, Length(path), "本体长度必须累计完整路线");
            ThrowsArgument(() => rope.SetPositions(path[0] + new Vector2(1, 0), path[^1], path), "门面不能补起点接头");
            ThrowsArgument(() => rope.SetPositions(path[0], path[^1] + new Vector2(1, 0), path), "门面不能补终点接头");
            Path(rope.Visual.CapturePositions(), path, "非法门面端点不改旧路线");
        }
    }

    private static void RemoteWallReplayZeroQuery()
    {
        using var h = new Harness(remote: true);
        var room = WallRoom(); var origin = new Vector2(30, 70);
        var tether = h.Create(room, new Vector2(50, 40), origin, remote: true);
        tether.Begin(origin);
        Check(tether.Visual is { CanDraw: false, IsValid: false, IsReplay: false, WorldQueries: 0 },
            "远端 Begin 不能执行初始认证或绘制未获证容器");
        var snapshot = Snapshot(room, Line(origin, new Vector2(150, 70), 8));
        var body = tether.Tip.firstChunk.pos;
        RopeSyncBridge.ApplyRemote(tether.Tip, snapshot);
        Check(tether.Visual is { CanDraw: true, IsValid: false, IsReplay: true },
            "远端墙中形状必须回放，不冒充地形认证");
        var before = tether.Visual!.CapturePositions();
        for (int i = 0; i < 5; i++) { room.game.clock++; tether.Update(false, true); }
        Path(tether.Visual.CapturePositions(), before, "远端 Update 不求解路线");
        Point(tether.Tip.firstChunk.pos, body, "远端不能搬动本地身体块");
        Check(tether.Visual.WorldQueries == 0 && tether.Visual.ColliderTests == 0
            && tether.Visual.TerrainTileChecks == 0 && tether.Visual.TerrainShapeBuilds == 0,
            "远端回放不应查询或构建地形");
        Check(h.Snapshots.Count == 0, "远端回放不应发布本地状态");
    }

    private static void RemoteCountChangeRetainsContainers()
    {
        using var h = new Harness(remote: true);
        var room = WallRoom(); var cfg = Config(); cfg.VisualSegments = 37;
        var tether = h.Create(room, new Vector2(50, 40), new Vector2(30, 70), cfg, remote: true);
        tether.ApplySnapshot(Snapshot(room, Line(new Vector2(30, 70), new Vector2(150, 70), 8)));
        var rope = tether.Rope!; var visual = tether.Visual!; var container = rope.Rope;
        foreach (int count in new[] { 128, 9, 8, 64 })
        {
            var path = Line(new Vector2(30, 70), new Vector2(150, 70), count);
            tether.ApplySnapshot(Snapshot(room, path));
            Check(ReferenceEquals(tether.Rope, rope) && ReferenceEquals(tether.Visual, visual)
                && ReferenceEquals(tether.Rope!.Rope, container), "远端点数改变重建了门面或本体容器");
            Check(cfg.VisualSegments == 37 && visual.Count == count && container.bends.Count == count - 2,
                "远端点数覆盖配置或绕点丢失");
            Path(visual.CapturePositions(), path, "远端完整点数切换");
            Check(visual.WorldQueries == 0 && visual.TerrainTileChecks == 0, "远端点数切换执行本地查询");
        }
    }

    private static void SnapshotOriginCommittedShape()
    {
        using var h = new Harness();
        var room = new Room(12, 12); var original = new Vector2(30, 30);
        var tether = h.Create(room, new Vector2(150, 30), original);
        tether.Begin(original);
        tether.Origin = new Vector2(40, 45);
        tether.AttachToTerrain(new Vector2(150, 30), rayTrace: false);
        var snapshot = h.Snapshots[^1];
        Point(snapshot.Origin, original, "状态事件快照必须取已提交形状起点");
        Point(snapshot.ParticlePositions[0], snapshot.Origin, "发送起点与形状不能有接头");
        Point(tether.Origin, new Vector2(40, 45), "捕获快照不应改业务起点");
        var receiver = h.Create(room, new Vector2(5, 5), Vector2.zero, remote: true);
        snapshot.Origin = new Vector2(222, 222);
        receiver.ApplySnapshot(snapshot);
        Point(receiver.Origin, original, "旧 Origin 落后时以形状起点为权威");
        Point(receiver.Rope!.A, original, "远端本体起点来自形状");
        Point(receiver.Rope.B, snapshot.ParticlePositions[^1], "远端末端不接本地矛位置");
        Point(receiver.CaptureSnapshot().Origin, original, "远端再次捕获沿用形状起点");
        Path(receiver.Visual!.CapturePositions(), snapshot.ParticlePositions, "远端不偷偷加接头");
    }

    private static void ReelFrozenArcPivotDelegates()
    {
        using var h = new Harness();
        var room = ReelRoom(); var cfg = Config(); var frozen = ReelPath();
        Vector2 direction = Vector2.up;
        float pivot = 0.85f;
        var tether = h.Create(room, frozen[^1] + direction * (52f * pivot), frozen[0], cfg);
        tether.TipAnchor = () => tether.Tip.firstChunk.pos - direction * (52f * pivot);
        tether.Begin(frozen[0]);
        // 浮点 pivot 运算后的实际尾部才是端点，不把理想坐标当成真实连接点。
        frozen[^1] = tether.TipAnchor();
        Check(tether.Rope!.SetFrozenPositions(frozen, cfg), "绕墙冻结路径必须先认证");
        Path(tether.Visual!.CapturePositions(), frozen, "冻结认证不得自行收紧自由输入");
        // 普通活动路线先转为真实固定墙角，再验证收回全过程原样保留该路线。
        // 旧(70,75)/(110,75)是合法自由输入点，不是本轮可保留的活动挂点。
        tether.Rope.Update(frozen[0], frozen[^1], cfg, tether.PaidOutLength);
        Check(tether.Visual.IsValid && tether.Visual.Count == 4, "收回夹具未形成固定墙角路线");
        Check(tether.Visual.TryGetWallVertex(1, out var left) && left.x == 80 && left.y == 60
            && tether.Visual.TryGetWallVertex(2, out var right) && right.x == 100 && right.y == 60,
            "收回夹具拐点没有真实原始墙角身份");
        float clearance = cfg.Thickness + cfg.WrapPadding + 0.02f;
        Point(tether.Visual.Point(1), new Vector2(80 - clearance, 60 + clearance), "收回左固定墙角", 0.00002f);
        Point(tether.Visual.Point(2), new Vector2(100 + clearance, 60 + clearance), "收回右固定墙角", 0.00002f);
        frozen = tether.Visual.CapturePositions();
        tether.AttachFromTip();
        float total = Length(frozen), paidOut = tether.PaidOutLength;
        int reelStarted = 0, solved = 0, returned = 0;
        tether.ReelStarted += t =>
        {
            reelStarted++;
            Path(t.Visual!.CapturePositions(), frozen, "模式 pivot 改变前冻结完整路线");
            pivot = 0.5f;
        };
        tether.BeforeRopeSolve = () =>
        {
            solved++;
            if (tether.ReelDirection.sqrMagnitude > 0.001f) direction = tether.ReelDirection;
        };
        tether.Returned += t => { returned++; Check(t.State == RopeTetherState.Returned, "返回事件应见 Returned"); };
        tether.StartReel();
        Check(reelStarted == 1 && tether.State == RopeTetherState.Reeling, "未进入收回或重复触发姿态");
        bool crossedCorner = false;
        for (int tick = 1; tick <= (int)Math.Ceiling(total / cfg.ReelSpeed); tick++)
        {
            tether.Origin = new Vector2(200, 200);
            room.game.clock++;
            tether.Update(false, false);
            float remaining = Math.Max(0, total - tick * cfg.ReelSpeed);
            var expected = PrefixAt(frozen, remaining);
            Point(tether.TipAnchor(), expected[^1], "模式/朝向变更后真实尾部精确沿冻结弧长", 0.0001f);
            Point(tether.Origin, frozen[0], "收回发射端必须冻结");
            if (remaining == 0)
            {
                Check(!tether.IsActive && tether.State == RopeTetherState.Returned && returned == 1,
                    "弧长归零没有结束并触发返回事件");
                break;
            }
            Check(tether.Visual is { IsValid: true, IsReplay: false }, "收回必须验证冻结形状而非回放");
            Path(tether.Visual!.CapturePositions(), expected, "每 tick 从原始路线裁短保全角", 0.0001f);
            Point(tether.Rope!.B, tether.TipAnchor(), "认证终点与模拟真实尾部一致");
            Near(tether.RopeLength, remaining, "不可每帧对已缩短路径再次套进度");
            Near(tether.ReelProgress, remaining / total, "进度必须使用原始总弧长", 0.00001f);
            Near(tether.PaidOutLength, paidOut * remaining / total, "放线按原始进度减少");
            Check(tether.Visual.Tightenings == 0 && tether.Visual.Count == frozen.Length,
                "冻结收回不应删角、均匀采样或缩减节点数组");
            crossedCorner |= expected[^1].x <= frozen[2].x;
        }
        Check(crossedCorner && solved > 2, "冻结测试必须经过转角及多个 tick");
        Check(h.Snapshots[^1].State == (byte)RopeTetherState.Returned
            && h.Snapshots[^1].ParticlePositions.Length == 0, "返回只发送终态而非残留活动形状");
    }

    private static void ReelInsertObstacleRestoresSimulatedFlags()
    {
        using var h = new Harness();
        var room = ReelRoom(); var cfg = Config(); var path = ReelPath();
        var tether = h.Create(room, path[^1], path[0], cfg);
        tether.Begin(path[0]);
        Check(tether.Rope!.SetFrozenPositions(path, cfg), "障碍插入前绕墙路线未认证");
        tether.AttachFromTip();
        float simulatedGravity = 0.9f;
        bool simulatedOverlap = true, simulatedPose = false;
        tether.ReelStarted += t =>
        {
            simulatedGravity = 0f; simulatedOverlap = false; simulatedPose = true;
            t.Tip.firstChunk.collideWithTerrain = false;
            t.Tip.firstChunk.goThroughFloors = true;
        };
        tether.BeforeRopeSolve = () =>
        {
            Check(simulatedPose, "求解前模拟收回姿态已丢失");
            tether.Tip.firstChunk.collideWithTerrain = false;
        };
        int rejected = 0;
        tether.RouteRejected += t =>
        {
            rejected++;
            Check(!t.IsActive && t.Visual is null, "拒绝事件必须在释放连接之后");
            simulatedGravity = 0.9f; simulatedOverlap = true; simulatedPose = false;
            t.Tip.firstChunk.collideWithTerrain = true;
            t.Tip.firstChunk.goThroughFloors = false;
        };
        tether.StartReel();
        room.game.clock++;
        tether.Update(false, false);
        Check(simulatedGravity == 0f && !simulatedOverlap && !tether.Tip.firstChunk.collideWithTerrain,
            "合法收回未保持模拟物理标志");
        var oldVisual = tether.Visual!; var before = oldVisual.CapturePositions();
        h.Snapshots.Clear();
        room.SetTile(2, 2, Room.Tile.TerrainType.Solid);
        room.game.clock++;
        tether.Update(false, false);
        TerminalOnly(h, tether, "收回期间下一 tick 插入障碍");
        Check(rejected == 1 && tether.LastRouteFailure != "None", "冻结认证失败未立即触发拒绝事件");
        Check(simulatedGravity == 0.9f && simulatedOverlap && !simulatedPose
            && tether.Tip.firstChunk.collideWithTerrain && !tether.Tip.firstChunk.goThroughFloors,
            "拒绝返回前没有恢复模拟重力、碰撞和姿态标志");
        Check(!oldVisual.CanDraw, "失败后旧冻结 Visual 仍可绘制");
        Path(oldVisual.CapturePositions(), before, "失败不提交候选收回路线");
    }

    private static void SnapshotCallbackBeginGeneration()
    {
        using var h = new Harness(); var room = new Room(12, 12);
        var tether = h.Create(room, new Vector2(100, 30), new Vector2(30, 30));
        tether.Begin(tether.Origin); h.Snapshots.Clear();
        bool restarted = false;
        var nextOrigin = new Vector2(40, 80); var nextTip = new Vector2(140, 80);
        h.Listen((t, snapshot) =>
        {
            if (!ReferenceEquals(t, tether) || !Active(snapshot) || restarted) return;
            restarted = true;
            tether.Tip.firstChunk.HardSetPosition(nextTip);
            tether.Begin(nextOrigin);
        });
        room.game.clock++;
        tether.Update(false, false);
        Check(restarted && tether.State == RopeTetherState.Flying && tether.Visual!.IsValid,
            "快照回调 Begin 被旧 tick 覆盖");
        Point(tether.Rope!.A, nextOrigin, "重入 Begin 新起点");
        Point(tether.Rope.B, nextTip, "重入 Begin 新终点");
        Check(h.Snapshots.Count == 2, "重入 Begin 应仅包含旧已提交快照和新 Begin 快照");
        Point(h.Snapshots[^1].Origin, nextOrigin, "最后发布必须是新 generation");
        Check(RopeSyncBridge.TryGet(tether.Tip, out var current) && ReferenceEquals(current, tether),
            "重入 Begin 丢失桥接注册");
        room.game.clock++; tether.Update(false, false);
        Point(tether.Rope.A, nextOrigin, "下一 tick 不得恢复旧起点");
    }

    private static void SnapshotCallbackReleaseGeneration()
    {
        using var h = new Harness(); var room = new Room(12, 12);
        var tether = h.Create(room, new Vector2(100, 30), new Vector2(30, 30));
        tether.Begin(tether.Origin); h.Snapshots.Clear();
        h.Listen((t, snapshot) => { if (ReferenceEquals(t, tether) && Active(snapshot)) tether.Release(); });
        room.game.clock++; tether.Update(false, false);
        Check(h.Snapshots.Count == 2 && Active(h.Snapshots[0]) && !Active(h.Snapshots[1]),
            "快照回调 Release 后旧 tick 再发布活动形状");
        Check(!tether.IsActive && tether.Visual is null && !RopeSyncBridge.TryGet(tether.Tip, out _),
            "快照回调 Release 未稳定清理");
        room.game.clock++; tether.Update(false, false);
        Check(h.Snapshots.Count == 2, "释放后的 Update 仍发布状态");
    }

    private static void ReleaseTerminalCallbackBeginSameInstance()
    {
        using var h = new Harness(); var room = new Room(12, 12);
        var tether = h.Create(room, new Vector2(100, 30), new Vector2(30, 30));
        tether.Begin(tether.Origin); h.Snapshots.Clear(); bool restarted = false;
        var next = new Vector2(40, 50);
        h.Listen((t, snapshot) =>
        {
            if (!ReferenceEquals(t, tether) || Active(snapshot) || restarted) return;
            restarted = true;
            tether.Tip.firstChunk.HardSetPosition(new Vector2(140, 50));
            tether.Begin(next);
        });
        tether.Release();
        Check(restarted && tether.IsActive && tether.Visual!.IsValid, "释放回调新 Begin 状态被旧 Release 清掉");
        Check(RopeSyncBridge.TryGet(tether.Tip, out var current) && ReferenceEquals(current, tether),
            "旧 Release 的 Unregister 移除了同实例新 generation 注册");
        Check(h.Snapshots.Count == 2 && !Active(h.Snapshots[0]) && Active(h.Snapshots[1]),
            "释放回调 Begin 的终态/活动快照顺序错误");
        Point(tether.Rope!.A, next, "终态重入的新路线");
    }

    private static void ReleaseTerminalCallbackNewInstance()
    {
        using var h = new Harness(); var room = new Room(12, 12);
        var old = h.Create(room, new Vector2(100, 30), new Vector2(30, 30));
        old.Begin(old.Origin); h.Snapshots.Clear(); RopeTether? replacement = null;
        h.Listen((t, snapshot) =>
        {
            if (!ReferenceEquals(t, old) || Active(snapshot) || replacement is not null) return;
            replacement = h.CreateForTip(room, old.Tip, new Vector2(40, 30), Config(), false);
            replacement.Begin(replacement.Origin);
        });
        old.Release();
        Check(replacement is { IsActive: true } && !old.IsActive, "释放通知未保全新实例");
        Check(RopeSyncBridge.TryGet(old.Tip, out var current) && ReferenceEquals(current, replacement),
            "旧实例 Unregister 不应移除同 Tip 的新实例");
        Check(h.Snapshots.Count == 2 && !Active(h.Snapshots[0]) && Active(h.Snapshots[1]),
            "同 Tip 替换实例的发布顺序错误");
    }

    private static void RejectCallbackBeginGeneration()
    {
        using var h = new Harness(); var room = WallRoom();
        var tether = h.Create(room, new Vector2(50, 70), new Vector2(30, 50));
        tether.Begin(tether.Origin); h.Snapshots.Clear(); int rejected = 0;
        tether.RouteRejected += t =>
        {
            rejected++;
            Check(!t.IsActive, "拒绝回调应先看到释放状态");
            t.Tip.firstChunk.HardSetPosition(new Vector2(50, 90));
            t.Begin(new Vector2(30, 90));
        };
        tether.Origin = new Vector2(130, 50);
        tether.Tip.firstChunk.HardSetPosition(new Vector2(150, 70));
        room.game.clock++; tether.Update(false, false);
        Check(rejected == 1 && tether.State == RopeTetherState.Flying && tether.Visual!.IsValid,
            "拒绝回调 Begin 被旧失败分支覆盖");
        Check(h.Snapshots.Count == 1 && !Active(h.Snapshots[0]),
            "旧失败 tick 只能发布释放终态，不能代替新 generation 发布活动 tick");
        Point(tether.Rope!.A, new Vector2(30, 90), "拒绝重启新起点");
        Check(RopeSyncBridge.TryGet(tether.Tip, out var current) && ReferenceEquals(current, tether),
            "拒绝重启未稳定注册");
        room.game.clock++; tether.Update(false, false);
        Check(h.Snapshots.Count == 2 && Active(h.Snapshots[1]), "拒绝重启下一 tick 未发布新认证形状");
        Check(rejected == 1 && tether.LastRouteFailure == "None", "新 generation 继承了旧拒绝");
    }

    private static void RejectCallbackReleaseGeneration()
    {
        using var h = new Harness(); var room = WallRoom();
        var tether = h.Create(room, new Vector2(150, 70), new Vector2(30, 70));
        int rejected = 0;
        tether.RouteRejected += t => { rejected++; t.Release(); };
        tether.Begin(tether.Origin);
        Check(rejected == 1 && !tether.IsActive && tether.Visual is null, "Reject 回调 Release 导致状态复活");
        Check(h.Snapshots.Count == 2 && h.Snapshots.All(s => !Active(s) && s.ParticlePositions.Length == 0),
            "两次显式释放不得产生任何活动快照");
        Check(!RopeSyncBridge.TryGet(tether.Tip, out _), "Reject 回调 Release 残留注册");
    }

    private static void RejectTerminalBeginSkipsStaleCallback()
    {
        using var h = new Harness(); var room = WallRoom();
        var tether = h.Create(room, new Vector2(50, 70), new Vector2(30, 50));
        tether.Begin(tether.Origin); h.Snapshots.Clear();
        int rejected = 0; bool restarted = false;
        tether.RouteRejected += t => { rejected++; t.Release(); };
        h.Listen((t, snapshot) =>
        {
            if (!ReferenceEquals(t, tether) || Active(snapshot) || restarted) return;
            restarted = true;
            t.Tip.firstChunk.HardSetPosition(new Vector2(50, 90));
            t.Begin(new Vector2(30, 90));
        });
        tether.Origin = new Vector2(130, 50);
        tether.Tip.firstChunk.HardSetPosition(new Vector2(150, 70));
        room.game.clock++; tether.Update(false, false);
        Check(restarted && rejected == 0 && tether.IsActive && tether.Visual!.IsValid,
            "终态通知已 Begin 后，旧 RouteRejected 回调清掉了新连接");
        Check(RopeSyncBridge.TryGet(tether.Tip, out var current) && ReferenceEquals(current, tether),
            "拒绝终态中的新 Begin 被旧 Release 注销");
        Check(h.Snapshots.Count == 1 && !Active(h.Snapshots[0]),
            "旧拒绝 tick 在重入后仍发布新活动状态");
        room.game.clock++; tether.Update(false, false);
        Check(h.Snapshots.Count == 2 && Active(h.Snapshots[1]) && rejected == 0,
            "终态重启下一 tick 未保持新连接");
    }

    private static void BeforeSolveBeginGeneration()
    {
        using var h = new Harness(); var room = new Room(12, 12);
        var tether = h.Create(room, new Vector2(100, 30), new Vector2(30, 30));
        tether.Begin(tether.Origin); h.Snapshots.Clear(); bool restarted = false;
        tether.BeforeRopeSolve = () =>
        {
            if (restarted) return;
            restarted = true;
            tether.Tip.firstChunk.HardSetPosition(new Vector2(150, 80));
            tether.Begin(new Vector2(40, 80));
        };
        room.game.clock++; tether.Update(false, false);
        Check(restarted && tether.Visual!.IsValid && tether.State == RopeTetherState.Flying,
            "求解前重入 Begin 未保全新状态");
        Point(tether.Rope!.A, new Vector2(40, 80), "求解前新 generation 起点");
        Point(tether.Rope.B, new Vector2(150, 80), "求解前新 generation 终点");
        Check(h.Snapshots.Count == 0, "旧 Update 不得替新 generation 发布未完成的 tick");
        room.game.clock++; tether.Update(false, false);
        Check(h.Snapshots.Count == 1 && Active(h.Snapshots[0]), "新 generation 下一 tick 应正常发布");
    }

    private static void IllegalSnapshotNoStateChange()
    {
        using var h = new Harness(remote: true); var room = WallRoom();
        var tether = h.Create(room, new Vector2(50, 20), new Vector2(30, 70), remote: true);
        var valid = Snapshot(room, Line(new Vector2(30, 70), new Vector2(150, 70), 8));
        valid.State = (byte)RopeTetherState.Attached;
        valid.AnchorKind = (byte)RopeAnchorKind.Terrain;
        valid.AttachPos = new Vector2(150, 70); valid.HasAttach = true; valid.HandIndex = 1;
        tether.ApplySnapshot(valid);
        var baseline = tether.CaptureSnapshot(); var visual = tether.Visual; var rope = tether.Rope;
        foreach (var bad in IllegalSnapshots(valid))
        {
            Check(!bad.IsValidForRoom(room.abstractRoom.index), "非法快照用例构造错误");
            tether.ApplySnapshot(bad);
            RopeSyncBridge.ApplyRemote(tether.Tip, bad);
            Check(ReferenceEquals(tether.Visual, visual) && ReferenceEquals(tether.Rope, rope),
                "非法快照改变容器身份");
            var actual = tether.CaptureSnapshot();
            Check(actual.State == baseline.State && actual.AnchorKind == baseline.AnchorKind
                && actual.HandIndex == baseline.HandIndex && actual.HasAttach == baseline.HasAttach
                && actual.RoomIndex == baseline.RoomIndex, "非法快照改变状态、锚点或手索引");
            Point(actual.Origin, baseline.Origin, "非法快照改变起点");
            Point(actual.AttachPos, baseline.AttachPos, "非法快照改变附着点");
            Near(actual.PaidOutLength, baseline.PaidOutLength, "非法快照改变放线", 0);
            Near(actual.ReelProgress, baseline.ReelProgress, "非法快照改变进度", 0);
            Path(actual.ParticlePositions, baseline.ParticlePositions, "非法快照改变完整路线");
            Check(tether.IsActive && visual!.IsReplay && !visual.IsValid && visual.WorldQueries == 0,
                "非法快照改变回放身份或执行认证");
            Check(RopeSyncBridge.TryGet(tether.Tip, out var current) && ReferenceEquals(current, tether),
                "非法终态注销了合法接收方");
        }
    }

    private static void IllegalSnapshotNoLazyCreate()
    {
        using var h = new Harness(remote: true); var room = WallRoom();
        var tip = new PhysicalObject(new BodyChunk(new Vector2(30, 70), 2f)) { room = room };
        int requested = 0; RopeSyncBridge.RemoteRequested = (_, _) => requested++;
        var valid = Snapshot(room, Line(new Vector2(30, 70), new Vector2(150, 70), 8));
        foreach (var bad in IllegalSnapshots(valid)) RopeSyncBridge.ApplyRemote(tip, bad);
        Check(requested == 0 && !RopeSyncBridge.TryGet(tip, out _), "非法快照触发远端懒创建");
    }

    private static IEnumerable<RopeSyncSnapshot> IllegalSnapshots(RopeSyncSnapshot valid)
    {
        var bad = valid; bad.RoomIndex++; yield return bad;
        bad = valid; bad.State = 255; yield return bad;
        bad = valid; bad.AnchorKind = 255; yield return bad;
        bad = valid; bad.Origin.x = float.NaN; yield return bad;
        bad = valid; bad.AttachPos.y = float.PositiveInfinity; yield return bad;
        bad = valid; bad.PaidOutLength = -1; yield return bad;
        bad = valid; bad.PaidOutLength = float.PositiveInfinity; yield return bad;
        bad = valid; bad.ReelProgress = -0.1f; yield return bad;
        bad = valid; bad.ReelProgress = 1.1f; yield return bad;
        bad = valid; bad.ReelProgress = float.NaN; yield return bad;
        foreach (int count in new[] { 0, 2, 7, 129 })
        {
            bad = valid; bad.ParticlePositions = new Vector2[count]; yield return bad;
        }
        bad = valid; bad.ParticlePositions = null!; yield return bad;
        bad = valid; bad.ParticlePositions = valid.ParticlePositions.ToArray();
        bad.ParticlePositions[3].x = float.NegativeInfinity; yield return bad;
        foreach (var state in new[] { RopeTetherState.Idle, RopeTetherState.Returned })
        {
            bad = valid; bad.State = (byte)state; bad.ParticlePositions = Array.Empty<Vector2>();
            bad.RoomIndex++; yield return bad;
        }
    }

    private static RopeRouteSettings Settings() => new()
    {
        Radius = 0.8f, MaxNodes = 128, MaxOperations = 1024, MaxColliderTests = 8192
    };

    private static void FrozenBudgetRestorationRecertifies()
    {
        var world = new MutableWorld(); var core = new RopeRouteCore(); var settings = Settings();
        var original = new[] { new Vector2(20, 20), new Vector2(140, 20) };
        var candidate = new[] { original[0], new Vector2(40, 70), new Vector2(90, 60), original[^1] };
        Check(core.CertifyShape(world, original, settings), "预算测试初始认证失败");
        settings.MaxOperations = 1;
        Check(!core.CertifyShape(world, candidate, settings) && core.Failure == RopeRouteFailure.BudgetExceeded
            && !core.IsValid, "冻结预算耗尽未拒绝");
        Path(core.Path, original, "冻结预算失败应事务回滚");
        settings.MaxOperations = 1024;
        long before = world.QueryCalls;
        Check(core.CertifyShape(world, candidate, settings) && core.IsValid && !core.IsSleeping,
            "预算恢复后不能重新验收");
        Check(world.QueryCalls > before && core.WorldQueries == candidate.Length - 1 && core.Tightenings == 0,
            "预算恢复不能复用失败证书或偷偷收紧");
        Path(core.Path, candidate, "预算恢复完整提交冻结形状");
        settings.MaxNodes = 2;
        Check(!core.CertifyShape(world, candidate, settings) && core.Failure == RopeRouteFailure.BudgetExceeded,
            "冻结节点预算不能靠截断满足");
        Path(core.Path, candidate, "节点预算失败仍保留所有角");
    }

    private static void FrozenQueryVersionChangeRollback()
    {
        var world = new MutableWorld(); var core = new RopeRouteCore(); var settings = Settings();
        var original = new[] { new Vector2(20, 20), new Vector2(140, 20) };
        Check(core.CertifyShape(world, original, settings), "版本测试初始认证失败");
        var candidate = new[] { original[0], new Vector2(40, 70), new Vector2(90, 60), original[^1] };
        world.ChangeOnQuery = world.QueryCalls + 2;
        Check(!core.CertifyShape(world, candidate, settings) && core.Failure == RopeRouteFailure.GeometryChanged
            && !core.IsValid, "认证中途版本变化仍提交候选");
        Path(core.Path, original, "查询中版本变化应回滚");
        world.ChangeOnQuery = -1;
        Check(core.CertifyShape(world, candidate, settings) && core.WorldQueries > 0 && core.IsValid,
            "中途版本变化后不能恢复完整认证");
        Path(core.Path, candidate, "版本稳定后提交候选");
    }

    private static void ProfilingLogDataOnly()
    {
        var room = new Room(12, 12); room.abstractRoom.name = "离线日志桩";
        var cfg = Config(); cfg.EnableProfiling = true;
        var visual = new SoftRopeVisual(32);
        var a = new Vector2(30, 30); var b = new Vector2(150, 30);
        visual.SnapTo(a, b);
        int before = RopeSpearPlugin.Log.Messages.Count;
        try
        {
            for (int i = 0; i < 200; i++) { room.game.clock++; visual.Step(room, a, b, 120, cfg); }
            Check(RopeSpearPlugin.Log.Messages.Count == before + 1, "200 样本未收集一条日志");
            string message = RopeSpearPlugin.Log.Messages[^1];
            Check(message.Contains("mode=geometric") && message.Contains("room=离线日志桩")
                && message.Contains("nodes=2") && message.Contains("valid=True"), "几何诊断日志字段不完整");
        }
        finally
        {
            RopeSpearPlugin.Log.Messages.RemoveRange(before, RopeSpearPlugin.Log.Messages.Count - before);
        }
    }

    private static RopeSyncSnapshot Snapshot(Room room, Vector2[] path) => new()
    {
        State = (byte)RopeTetherState.Flying, AnchorKind = (byte)RopeAnchorKind.None,
        Origin = path[0], RoomIndex = room.abstractRoom.index, ParticlePositions = path,
        AttachPos = Vector2.zero, PaidOutLength = Length(path), ReelProgress = 1f, HandIndex = 255,
        AnchorChunkIndex = -1
    };

    private static Vector2[] Line(Vector2 a, Vector2 b, int count)
    {
        var result = new Vector2[count];
        for (int i = 0; i < count; i++) result[i] = a + (b - a) * (i / (float)(count - 1));
        result[0] = a; result[^1] = b;
        return result;
    }

    private static float Length(IReadOnlyList<Vector2> path)
    {
        double length = 0;
        for (int i = 1; i < path.Count; i++)
        {
            double x = (double)path[i].x - path[i - 1].x, y = (double)path[i].y - path[i - 1].y;
            length += Math.Sqrt(x * x + y * y);
        }
        return (float)length;
    }

    private static Vector2[] PrefixAt(Vector2[] original, float remaining)
    {
        var expected = new Vector2[original.Length];
        Vector2 end = original[0]; double walked = 0; int cut = 1;
        for (; cut < original.Length && remaining > 0; cut++)
        {
            double x = (double)original[cut].x - original[cut - 1].x;
            double y = (double)original[cut].y - original[cut - 1].y;
            double segment = Math.Sqrt(x * x + y * y);
            if (walked + segment >= remaining)
            {
                end = original[cut - 1] + (original[cut] - original[cut - 1]) * (float)((remaining - walked) / segment);
                break;
            }
            walked += segment;
        }
        for (int i = 0; i < expected.Length; i++) expected[i] = remaining > 0 && i < cut ? original[i] : end;
        return expected;
    }

    private sealed class MutableWorld : IRopeCollisionWorld, IRopeWorldState
    {
        internal long QueryCalls, ChangeOnQuery = -1;
        public long GeometryVersion { get; private set; }
        public bool HasDynamicColliders => false;
        public void Query(Vector2 min, Vector2 max, List<RopeCollider> result)
        {
            QueryCalls++;
            if (QueryCalls == ChangeOnQuery) GeometryVersion++;
        }
        public void BeginSubstep(float from, float to) { }
        public void FreezeMotion() { }
    }

    private sealed class Harness : IDisposable
    {
        private readonly Func<PhysicalObject, bool>? _oldLocal = RopeSyncBridge.IsLocalOverride;
        private readonly Action<PhysicalObject, RopeSyncSnapshot>? _oldSink = RopeSyncBridge.DataSink;
        private readonly Action<PhysicalObject, RopeSyncSnapshot>? _oldRequested = RopeSyncBridge.RemoteRequested;
        private readonly List<RopeTether> _created = new();
        private readonly List<Action<RopeTether, RopeSyncSnapshot>> _listeners = new();
        internal readonly List<RopeSyncSnapshot> Snapshots = new();

        internal Harness(bool remote = false)
        {
            RopeSyncBridge.IsLocalOverride = _ => !remote;
            RopeSyncBridge.DataSink = null;
            RopeSyncBridge.RemoteRequested = null;
            Listen((tether, snapshot) =>
            {
                if (!_created.Contains(tether)) return;
                if (Active(snapshot))
                {
                    Check(tether.Visual is { IsValid: true, IsReplay: false, CanDraw: true },
                        "本地活动发布必须已有认证形状");
                    Check(snapshot.ParticlePositions.Length >= 8 && snapshot.ParticlePositions.Length <= 128
                        && snapshot.IsValidForRoom(tether.Room.abstractRoom.index), "本地活动发布违反快照协议");
                    Point(snapshot.Origin, snapshot.ParticlePositions[0], "发布起点必须与形状一致");
                }
                Snapshots.Add(snapshot);
            });
        }

        internal RopeTether Create(Room room, Vector2 position, Vector2 origin,
            RopeTetherConfig? cfg = null, bool remote = false)
        {
            var tip = new PhysicalObject(new BodyChunk(position, 2f)) { room = room };
            return CreateForTip(room, tip, origin, cfg ?? Config(), remote);
        }

        internal RopeTether CreateForTip(Room room, PhysicalObject tip, Vector2 origin,
            RopeTetherConfig cfg, bool remote)
        {
            var tether = new RopeTether(room, tip, origin, cfg) { IsRemote = remote };
            _created.Add(tether);
            return tether;
        }

        internal void Listen(Action<RopeTether, RopeSyncSnapshot> listener)
        {
            _listeners.Add(listener);
            RopeSyncBridge.SnapshotChanged += listener;
        }

        public void Dispose()
        {
            foreach (var listener in _listeners) RopeSyncBridge.SnapshotChanged -= listener;
            RopeSyncBridge.DataSink = null;
            RopeSyncBridge.RemoteRequested = null;
            try
            {
                foreach (var tether in _created) tether.Release();
            }
            finally
            {
                RopeSyncBridge.IsLocalOverride = _oldLocal;
                RopeSyncBridge.DataSink = _oldSink;
                RopeSyncBridge.RemoteRequested = _oldRequested;
            }
        }
    }
}
