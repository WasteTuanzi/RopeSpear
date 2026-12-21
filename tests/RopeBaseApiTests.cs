using System;
using System.Collections.Generic;
using System.Linq;
using Tuanzi.RopeSpear;
using UnityEngine;

// 调用离线工程链接的新基础库代码；Room、身体位置与原生更新回调由测试显式维护。
// 不执行真实 Unity/Rain World 调度，不代表实机物品、绘制或联机生命周期验收。
internal static class RopeBaseApiTests
{
    internal static IEnumerable<(string Name, Action Run)> Cases
    {
        get
        {
            yield return ("base-remote-factory-priority-registration-order", FactoryPriorityRegistrationOrder);
            yield return ("base-remote-factory-dispose-idempotent", FactoryDisposeIdempotent);
            yield return ("base-remote-factory-callback-unregister-list", FactoryCallbackUnregisterList);
            yield return ("base-remote-repeat-reentrant-apply-single-instance", RepeatReentrantApplySingleInstance);
            yield return ("base-remote-authority-switch-no-old-snapshot", AuthoritySwitchNoOldSnapshot);
            yield return ("base-remote-factory-exception-isolation", FactoryExceptionIsolation);
            yield return ("base-remote-legacy-requested-fallback", LegacyRequestedFallback);
            yield return ("base-runtime-no-log-sink-safe", RuntimeNoLogSinkSafe);
            yield return ("base-runtime-log-exception-core-unaffected", RuntimeLogExceptionCoreUnaffected);
            yield return ("base-runtime-cleanup-invalid-objects", RuntimeCleanupInvalidObjects);
            yield return ("base-handle-draw-false-begin-update-dispose", HandleDrawFalseLifecycle);
            yield return ("base-handle-dispose-callback-idempotent", HandleDisposeCallbackIdempotent);
            yield return ("base-handle-same-tip-replacement-retains-current", HandleSameTipReplacementRetainsCurrent);
            yield return ("base-handle-object-update-reentry-guard", HandleObjectUpdateReentryGuard);
            yield return ("base-handle-object-update-exception-resets-guard", HandleObjectUpdateExceptionResetsGuard);
            yield return ("base-handle-object-update-reel-checkpoint", HandleObjectUpdateReelCheckpoint);
            yield return ("base-handle-object-update-checkpoint-new-generation", HandleCheckpointNewGeneration);
            yield return ("base-handle-object-update-checkpoint-same-tip-replacement", HandleCheckpointSameTipReplacement);
            yield return ("base-handle-object-update-remote-no-checkpoint", HandleRemoteNoCheckpoint);
            yield return ("base-host-release-idempotent-terminal-reentry", ReleaseIdempotentTerminalReentry);
            yield return ("base-break-handle-dispose-keeps-following-subscribers", BreakDisposeKeepsSubscribers);
            yield return ("base-return-handle-dispose-keeps-following-subscribers", ReturnDisposeKeepsSubscribers);
            yield return ("base-config-default-instances-independent", DefaultConfigsIndependent);
            yield return ("base-config-clone-values-independent-refresh", ConfigCloneValuesIndependentRefresh);
            yield return ("base-production-stretch-legacy-nonzero-ignored", ProductionStretchLegacyIgnored);
            yield return ("base-production-huge-stretch-never-breaks", ProductionHugeStretchNeverBreaks);
            yield return ("base-production-no-break-lifecycle-still-ends", ProductionLifecycleStillEnds);
            yield return ("base-production-initial-route-failure-forced-retention", ProductionInitialFailureForcedRetention);
            yield return ("base-handle-initial-suspension-keeps-lifecycle", HandleInitialSuspensionLifecycle);
            yield return ("base-default-initial-budget-fail-fast", DefaultInitialBudgetFailFast);
        }
    }

    private static void FactoryPriorityRegistrationOrder()
    {
        using var h = new Harness(remote: true);
        var room = new Room(12, 12); var tip = Tip(room); var calls = new List<string>();
        h.Factory((_, _) => { calls.Add("low"); return false; }, -10);
        h.Factory((_, _) => { calls.Add("equal-first"); return false; }, 10);
        h.Factory((_, _) => { calls.Add("equal-second"); return false; }, 10);
        h.Factory((_, _) => { calls.Add("highest"); return false; }, 30);
        RopeTether? created = null;
        h.Factory((po, snap) => { calls.Add("creator"); created = h.Tether(po, snap.Origin); return true; }, 0);
        h.Factory((_, _) => { calls.Add("after-creator"); return false; }, 0);
        int fallback = 0; RopeSyncBridge.RemoteRequested = (_, _) => fallback++;
        var snapshot = Snapshot(room);
        RopeSyncBridge.ApplyRemote(tip, snapshot);
        Check(calls.SequenceEqual(new[] { "highest", "equal-first", "equal-second", "creator" }),
            "工厂必须按降序优先级、同级注册顺序执行，成功创建后停止");
        Check(fallback == 0 && created != null && created.IsRemote, "工厂成功后仍调用旧fallback或未标记远端");
        Replay(created!, snapshot, "工厂创建实例");
    }

    private static void FactoryDisposeIdempotent()
    {
        using var h = new Harness(remote: true);
        var room = new Room(12, 12); int disposedCalls = 0, liveCalls = 0;
        var removed = h.Factory((_, _) => { disposedCalls++; return false; }, 100);
        removed.Dispose(); removed.Dispose();
        h.Factory((po, snap) => { liveCalls++; h.Tether(po, snap.Origin); return true; });
        RopeSyncBridge.ApplyRemote(Tip(room), Snapshot(room));
        Check(disposedCalls == 0 && liveCalls == 1, "重复Dispose未稳定注销，或影响其他模组注册");
    }

    private static void FactoryCallbackUnregisterList()
    {
        using var h = new Harness(remote: true);
        var room = new Room(12, 12); var calls = new List<string>();
        IDisposable? self = null, removed = null;
        self = h.Factory((_, _) =>
        {
            calls.Add("self"); self!.Dispose(); self.Dispose(); removed!.Dispose();
            h.Factory((_, _) => { calls.Add("late"); return false; }, 15);
            return false;
        }, 30);
        removed = h.Factory((_, _) => { calls.Add("removed"); return false; }, 20);
        h.Factory((po, snap) => { calls.Add("creator"); h.Tether(po, snap.Origin); return false; }, 0);
        RopeSyncBridge.ApplyRemote(Tip(room), Snapshot(room));
        Check(calls.SequenceEqual(new[] { "self", "creator" }),
            "回调注销不能破坏枚举；被注销项不执行，新注册项不得进入当前列表快照");
        calls.Clear();
        RopeSyncBridge.ApplyRemote(Tip(room), Snapshot(room));
        Check(calls.SequenceEqual(new[] { "late", "creator" }), "回调修改注册表未正确作用于下一次懒创建");
    }

    private static void RepeatReentrantApplySingleInstance()
    {
        using var h = new Harness(remote: true);
        var room = new Room(12, 12); var tip = Tip(room); var snapshot = Snapshot(room);
        int calls = 0, fallback = 0; RopeTether? created = null;
        RopeSyncBridge.RemoteRequested = (_, _) => fallback++;
        h.Factory((po, snap) =>
        {
            calls++;
            RopeSyncBridge.ApplyRemote(po, snap);
            Check(!RopeSyncBridge.TryGet(po, out _), "创建前重入ApplyRemote又调用工厂");
            created = h.Tether(po, snap.Origin);
            RopeSyncBridge.ApplyRemote(po, snap);
            return true;
        });
        RopeSyncBridge.ApplyRemote(tip, snapshot);
        var rope = created!.Rope; var visual = created.Visual;
        for (int i = 0; i < 5; i++)
        {
            snapshot = Snapshot(room, new Vector2(40 + i, 50), new Vector2(150 + i, 50));
            RopeSyncBridge.ApplyRemote(tip, snapshot);
            Check(RopeSyncBridge.TryGet(tip, out var current) && ReferenceEquals(current, created),
                "重复ApplyRemote替换了已存在实例");
            Check(ReferenceEquals(created.Rope, rope) && ReferenceEquals(created.Visual, visual), "重复快照重建回放容器");
            Replay(created, snapshot, "重复回放");
        }
        Check(calls == 1 && fallback == 0, "重复或重入ApplyRemote重复懒创建");
    }

    private static void AuthoritySwitchNoOldSnapshot()
    {
        foreach (bool legacy in new[] { false, true })
        {
            using var h = new Harness(remote: true);
            var room = new Room(12, 12); var tip = Tip(room);
            var localOrigin = new Vector2(40, 80); var snapshot = Snapshot(room);
            bool local = false; RopeTether? created = null; int later = 0;
            RopeSyncBridge.IsLocalOverride = _ => local;
            void BecomeLocal(PhysicalObject po)
            {
                local = true;
                created = h.Tether(po, localOrigin);
                created.Begin(localOrigin);
            }
            if (legacy) RopeSyncBridge.RemoteRequested = (po, _) => BecomeLocal(po);
            else
            {
                h.Factory((po, _) => { BecomeLocal(po); return true; }, 10);
                h.Factory((_, _) => { later++; return false; }, 0);
            }
            RopeSyncBridge.ApplyRemote(tip, snapshot);
            Check(created is { IsLocal: true, IsRemote: false, IsActive: true },
                "工厂/fallback切换本机权威后仍应用旧远端标记 legacy=" + legacy);
            Check(created!.Visual is { IsValid: true, IsReplay: false }, "本地认证被旧远端回放覆盖");
            Point(created.Origin, localOrigin, "切换权威保留本地起点");
            Check(later == 0, "权威切换后仍执行下一模组工厂");
            RopeSyncBridge.ApplyRemote(tip, snapshot);
            Point(created.Origin, localOrigin, "本地权威拒绝后续远端快照");
        }
    }

    private static void FactoryExceptionIsolation()
    {
        foreach (bool createsBeforeThrow in new[] { false, true })
        {
            using var h = new Harness(remote: true);
            var room = new Room(12, 12); var tip = Tip(room);
            int later = 0; RopeTether? created = null; var logs = new List<string>();
            RopeRuntime.LogSink = logs.Add;
            h.Factory((po, snap) =>
            {
                if (createsBeforeThrow) created = h.Tether(po, snap.Origin);
                throw new InvalidOperationException("离线工厂故意抛错");
            }, 10);
            h.Factory((po, snap) => { later++; created = h.Tether(po, snap.Origin); return true; }, 0);
            var snapshot = Snapshot(room);
            RopeSyncBridge.ApplyRemote(tip, snapshot);
            Check(logs.Count == 1 && later == (createsBeforeThrow ? 0 : 1),
                "工厂异常未隔离，或已注册实例后仍继续创建");
            Check(logs[0].Contains("remote factory failed") && logs[0].Contains(nameof(InvalidOperationException)),
                "工厂异常诊断缺少来源或异常类型");
            Replay(created!, snapshot, "抛错后的核心回放");
        }
    }

    private static void LegacyRequestedFallback()
    {
        foreach (string mode in new[] { "legacy-only", "declined", "handled-no-instance", "registered" })
        {
            using var h = new Harness(remote: true);
            var room = new Room(12, 12); var tip = Tip(room);
            int fallback = 0, factoryCalls = 0; RopeTether? created = null;
            Action<PhysicalObject, RopeSyncSnapshot> legacy = (po, snap) =>
            { fallback++; created = h.Tether(po, snap.Origin); };
            RopeSyncBridge.RemoteRequested = legacy;
            if (mode != "legacy-only")
                h.Factory((po, snap) =>
                {
                    factoryCalls++;
                    if (mode == "registered") created = h.Tether(po, snap.Origin);
                    return mode != "declined";
                });
            var snapshot = Snapshot(room);
            RopeSyncBridge.ApplyRemote(tip, snapshot);
            RopeSyncBridge.ApplyRemote(tip, snapshot);
            Check(fallback == (mode == "registered" ? 0 : 1), "旧RemoteRequested懒创建兼容失效 mode=" + mode);
            Check(factoryCalls == (mode == "legacy-only" ? 0 : 1), "工厂/fallback重复调用 mode=" + mode);
            Check(ReferenceEquals(RopeSyncBridge.RemoteRequested, legacy), "注册式工厂覆盖了其他模组旧委托");
            Replay(created!, snapshot, "旧fallback兼容 mode=" + mode);
        }
    }

    private static void RuntimeNoLogSinkSafe()
    {
        using var h = new Harness(remote: true);
        RopeRuntime.LogSink = null;
        RopeRuntime.WriteLog("无宿主日志的离线诊断");
        var room = new Room(12, 12); var tip = Tip(room); RopeTether? created = null;
        h.Factory((_, _) => throw new InvalidOperationException("无日志接收器"), 10);
        h.Factory((po, snap) => { created = h.Tether(po, snap.Origin); return true; });
        var snapshot = Snapshot(room); RopeSyncBridge.ApplyRemote(tip, snapshot);
        Replay(created!, snapshot, "无日志工厂异常隔离");
        Profile(room);
        tip.slatedForDeletetion = true; RopeRuntime.Cleanup(); RopeRuntime.Cleanup();
        Check(!created!.IsActive && !RopeSyncBridge.TryGet(tip, out _), "无日志宿主不能清理连接");
    }

    private static void RuntimeLogExceptionCoreUnaffected()
    {
        using var h = new Harness(remote: true);
        int first = 0, last = 0;
        RopeRuntime.LogSink = _ => { first++; throw new InvalidOperationException("日志接收器故意抛错"); };
        RopeRuntime.LogSink += _ => last++;
        var room = new Room(12, 12); var tip = Tip(room); RopeTether? created = null;
        h.Factory((_, _) => throw new InvalidOperationException("触发诊断"), 10);
        h.Factory((po, snap) => { created = h.Tether(po, snap.Origin); return true; });
        var snapshot = Snapshot(room); RopeSyncBridge.ApplyRemote(tip, snapshot);
        Replay(created!, snapshot, "日志抛错后继续创建");
        Profile(room);
        Check(first == 2 && last == 2, "工厂/性能日志未触发，或前接收器抛错阻止后接收器");
        tip.slatedForDeletetion = true; RopeRuntime.Cleanup();
        Check(!RopeSyncBridge.TryGet(tip, out _), "日志异常影响核心清理");
    }

    private static void RuntimeCleanupInvalidObjects()
    {
        foreach (string reason in new[] { "deleted", "different-room", "abstracted", "different-realization" })
        {
            using var h = new Harness(); var room = new Room(12, 12);
            var invalid = h.Handle(Tip(room), new Vector2(30, 30)); invalid.Begin(invalid.Tether.Origin);
            var live = h.Handle(Tip(room), new Vector2(30, 30)); live.Begin(live.Tether.Origin);
            var tether = invalid.Tether; int terminal = 0;
            h.Listen((source, snap) =>
            {
                if (!ReferenceEquals(source, tether) || snap.State != (byte)RopeTetherState.Idle) return;
                terminal++; RopeRuntime.Cleanup();
            });
            if (reason == "deleted") tether.Tip.slatedForDeletetion = true;
            else if (reason == "different-room") tether.Tip.room = new Room(12, 12);
            else if (reason == "abstracted") tether.Tip.abstractPhysicalObject.realizedObject = null;
            else tether.Tip.abstractPhysicalObject.realizedObject = Tip(room);
            RopeRuntime.Cleanup(); RopeRuntime.Cleanup();
            Check(terminal == 1 && !tether.IsActive && !RopeSyncBridge.TryGet(tether.Tip, out _),
                "Cleanup/回调重入未幂等清理失效对象 reason=" + reason);
            Check(live.Tether.IsActive && RopeSyncBridge.TryGet(live.Tether.Tip, out var current)
                && ReferenceEquals(current, live.Tether), "Cleanup清除了合法连接");
        }
    }

    private static void HandleDrawFalseLifecycle()
    {
        using var h = new Harness(); var room = new Room(12, 12); var tip = Tip(room);
        var handle = h.Handle(tip, new Vector2(30, 30)); var tether = handle.Tether;
        Check(!handle.IsDisposed && !tether.IsActive && RopeSyncBridge.TryGet(tip, out var current)
            && ReferenceEquals(current, tether), "draw:false构造未注册独立连接");
        Check(room.testObjects.Count == 0, "draw:false构造仍注册绘制对象");
        Check(handle.Begin(tether.Origin) && tether.Visual is { IsValid: true }, "句柄Begin未激活认证路线");
        tip.firstChunk.HardSetPosition(new Vector2(145, 30)); room.game.clock++;
        Check(handle.Update(false), "合法Update丢失活动连接");
        Point(tether.Rope!.B, tip.firstChunk.pos, "句柄Update提交端点");
        int generation = tether.Generation;
        RopeRuntime.Cleanup();
        Check(tether.Generation == generation, "Cleanup推进了合法连接模拟");
        handle.Dispose(); int disposedGeneration = tether.Generation; handle.Dispose();
        Check(handle.IsDisposed && !tether.IsActive && !RopeSyncBridge.TryGet(tip, out _), "Dispose未完整释放");
        Check(tether.Generation == disposedGeneration && room.testObjects.Count == 0, "Dispose不幂等或draw:false隐式建图");
        Throws<ObjectDisposedException>(() => { _ = handle.Tether; }, "已释放Tether访问");
        Throws<ObjectDisposedException>(() => handle.Begin(Vector2.zero), "已释放Begin");
        Throws<ObjectDisposedException>(() => handle.Update(false), "已释放Update");
        Throws<ObjectDisposedException>(() => handle.UpdateObject(false, false, () => { }), "已释放UpdateObject");
    }

    private static void HandleDisposeCallbackIdempotent()
    {
        using var h = new Harness(); var room = new Room(12, 12);
        var handle = h.Handle(Tip(room), new Vector2(30, 30)); handle.Begin(handle.Tether.Origin);
        var tether = handle.Tether; int terminal = 0;
        h.Listen((source, snap) =>
        {
            if (!ReferenceEquals(source, tether) || snap.State != (byte)RopeTetherState.Idle) return;
            terminal++;
            Check(handle.IsDisposed, "终态回调执行前宿主未清引用");
            handle.Dispose();
            Throws<ObjectDisposedException>(() => handle.Update(false), "终态回调不能推进已释放宿主");
        });
        handle.Dispose(); handle.Dispose();
        Check(terminal == 1 && !RopeSyncBridge.TryGet(tether.Tip, out _), "Dispose回调重入重复发布或残留注册");
    }

    private static void HandleSameTipReplacementRetainsCurrent()
    {
        foreach (string action in new[] { "dispose", "update", "object-update" })
        {
            using var h = new Harness(); var room = new Room(12, 12); var tip = Tip(room);
            var old = h.Handle(tip, new Vector2(30, 30)); old.Begin(old.Tether.Origin);
            var replacement = h.Handle(tip, new Vector2(40, 50)); replacement.Begin(replacement.Tether.Origin);
            var next = replacement.Tether; int terminal = 0, objectCalls = 0;
            h.Listen((_, snap) => { if (snap.State == (byte)RopeTetherState.Idle) terminal++; });
            if (action == "dispose") old.Dispose();
            else if (action == "update") Check(!old.Update(false), "旧句柄Update应报告失去所有权");
            else Check(!old.UpdateObject(false, false, () => objectCalls++), "旧句柄UpdateObject应报告失去所有权");
            old.Dispose();
            Check(old.IsDisposed && !replacement.IsDisposed && next.IsActive, "旧宿主清理掉同Tip新宿主");
            Check(terminal == 0 && objectCalls == 0, "被替换旧宿主发布终态或执行原生更新");
            Check(RopeSyncBridge.TryGet(tip, out var current) && ReferenceEquals(current, next), "旧Dispose注销新实例");
            room.game.clock++; Check(replacement.Update(false), "新宿主在旧清理后不能更新");
        }
    }

    private static void HandleObjectUpdateReentryGuard()
    {
        using var h = new Harness(); var room = new Room(12, 12);
        var handle = h.Handle(Tip(room), new Vector2(30, 30)); handle.Begin(handle.Tether.Origin);
        int outer = 0, inner = 0, solved = 0;
        handle.Tether.BeforeRopeSolve = () => solved++;
        room.game.clock++;
        Check(handle.UpdateObject(false, false, () =>
        {
            outer++;
            Throws<InvalidOperationException>(() => handle.UpdateObject(false, false, () => inner++), "递归UpdateObject");
        }), "捕获递归错误后正常更新失败");
        Check(outer == 1 && inner == 0 && solved == 1, "递归原生更新执行了或外层重复推进");
        room.game.clock++;
        Check(handle.UpdateObject(false, false, () => outer++), "递归保护标记未在finally复位");
        Check(outer == 2 && solved == 2, "下一次更新未正常推进一次");
        Throws<ArgumentNullException>(() => handle.UpdateObject(false, false, null!), "空原生更新委托");
    }

    private static void HandleObjectUpdateExceptionResetsGuard()
    {
        using var h = new Harness(); var room = new Room(12, 12);
        var handle = h.Handle(Tip(room), new Vector2(30, 30)); handle.Begin(handle.Tether.Origin);
        int solved = 0; handle.Tether.BeforeRopeSolve = () => solved++;
        var expected = new ApplicationException("原生更新故意抛错");
        var actual = Throws<ApplicationException>(() => handle.UpdateObject(false, false, () => throw expected), "原生更新异常");
        Check(ReferenceEquals(actual, expected) && solved == 0, "异常被吞或异常后仍推进绳索");
        room.game.clock++;
        Check(handle.UpdateObject(false, false, () => { }) && solved == 1, "异常路径未复位重入保护");
    }

    private static void HandleObjectUpdateReelCheckpoint()
    {
        foreach (string action in new[] { "normal", "throw", "reject" })
        {
            using var h = new Harness(); var room = new Room(12, 12);
            var handle = h.Handle(Tip(room), new Vector2(30, 30)); handle.Begin(handle.Tether.Origin);
            var tether = handle.Tether; tether.StartReel(force: true);
            Check(tether.State == RopeTetherState.Reeling, "checkpoint夹具未进入收回");
            var chunk = tether.Tip.firstChunk; var position = chunk.pos; var velocity = new Vector2(-11, 0);
            chunk.vel = velocity; int calls = 0;
            void NativeUpdate()
            {
                calls++;
                Point(chunk.vel, Vector2.zero, "checkpoint暂停重复速度积分");
                Check(chunk.setPos.HasValue, "checkpoint未固定认证身体位置");
                Point(chunk.setPos!.Value, position, "checkpoint待提交位置");
                // 模拟消费setPos及第三方扰动，不调用真实BodyChunk.Update。
                chunk.pos = new Vector2(100, 30); chunk.vel = new Vector2(-40, 0); chunk.setPos = null;
                if (action == "throw") throw new ApplicationException("checkpoint异常路径");
                if (action == "reject") room.SetTile(4, 1, Room.Tile.TerrainType.Solid);
            }
            room.game.clock++;
            if (action == "throw")
            {
                Throws<ApplicationException>(() => handle.UpdateObject(false, false, NativeUpdate), "checkpoint原生异常");
                Point(chunk.pos, position, "异常finally恢复已认证身体位置");
                Point(chunk.vel, velocity, "异常finally恢复收回速度");
                Check(handle.UpdateObject(false, false, () => { }), "checkpoint异常后保护标记未复位");
                Point(chunk.pos, position + velocity, "异常恢复后仍只沿路线推进一次");
            }
            else if (action == "reject")
            {
                Check(!handle.UpdateObject(false, false, NativeUpdate) && !tether.IsActive, "障碍插入未拒绝收回");
                Point(chunk.pos, position, "认证失败不得保留原生更新越过障碍的位置");
                Point(chunk.vel, velocity, "认证失败保留先前速度");
            }
            else
            {
                Check(handle.UpdateObject(false, false, NativeUpdate), "正常checkpoint收回失效");
                Point(chunk.pos, position + velocity, "本体/绳索不能叠加两次位移");
            }
            Check(calls == 1 && !chunk.setPos.HasValue, "原生更新次数异常或遗留待移动位置");
        }
    }

    private static void HandleCheckpointNewGeneration()
    {
        foreach (bool dispose in new[] { false, true })
        {
            using var h = new Harness(); var room = new Room(12, 12);
            var handle = h.Handle(Tip(room), new Vector2(30, 30)); handle.Begin(handle.Tether.Origin);
            var tether = handle.Tether; tether.StartReel(force: true); int generation = tether.Generation;
            var chunk = tether.Tip.firstChunk; var nextPosition = new Vector2(100, 80); var velocity = new Vector2(3, 4);
            room.game.clock++;
            bool active = handle.UpdateObject(false, false, () =>
            {
                chunk.pos = nextPosition; chunk.vel = velocity; chunk.setPos = null;
                if (dispose) handle.Dispose(); else tether.Begin(new Vector2(30, 80));
            });
            Point(chunk.pos, nextPosition, "旧checkpoint不得回滚新一代/已释放身体");
            Point(chunk.vel, velocity, "旧checkpoint不得覆盖新一代/已释放速度");
            Check(tether.Generation != generation && active == !dispose, "回调新生命周期结果错误");
            Check(handle.IsDisposed == dispose, "UpdateObject回调释放未保全宿主状态");
        }
    }

    private static void HandleCheckpointSameTipReplacement()
    {
        using var h = new Harness(); var room = new Room(12, 12); var tip = Tip(room);
        var old = h.Handle(tip, new Vector2(30, 30)); old.Begin(old.Tether.Origin); old.Tether.StartReel(force: true);
        RopeHandle? replacement = null; var position = new Vector2(100, 80); var velocity = new Vector2(3, 4);
        room.game.clock++;
        bool active = old.UpdateObject(false, false, () =>
        {
            tip.firstChunk.pos = position; tip.firstChunk.vel = velocity; tip.firstChunk.setPos = null;
            replacement = h.Handle(tip, new Vector2(30, 80)); replacement.Begin(replacement.Tether.Origin);
        });
        Check(!active && old.IsDisposed && replacement is { IsDisposed: false }, "原生回调替换未撤销旧宿主");
        Check(RopeSyncBridge.TryGet(tip, out var current) && ReferenceEquals(current, replacement!.Tether),
            "旧UpdateObject清理注销替换实例");
        Point(tip.firstChunk.pos, position, "旧收回checkpoint不得回滚同Tip替换实例的身体位置");
        Point(tip.firstChunk.vel, velocity, "旧收回checkpoint不得覆盖替换实例速度");
        Point(replacement!.Tether.Rope!.B, tip.firstChunk.pos, "替换实例认证端点必须仍等于实际身体位置");
    }

    private static void HandleRemoteNoCheckpoint()
    {
        using var h = new Harness(remote: true); var room = new Room(12, 12); var tip = Tip(room);
        var handle = h.Handle(tip, new Vector2(30, 30)); var snapshot = Snapshot(room);
        snapshot.State = (byte)RopeTetherState.Reeling; snapshot.ReelProgress = 0.5f;
        RopeSyncBridge.ApplyRemote(tip, snapshot);
        var position = new Vector2(130, 40); var velocity = new Vector2(2, 3); tip.firstChunk.vel = velocity;
        Check(handle.UpdateObject(false, true, () =>
        {
            Check(!tip.firstChunk.setPos.HasValue, "远端回放误固定本机身体位置");
            Point(tip.firstChunk.vel, velocity, "远端不暂停原生积分");
            tip.firstChunk.pos = position;
        }), "远端句柄原生更新后丢失回放");
        Point(tip.firstChunk.pos, position, "远端不回滚本机身体");
        Replay(handle.Tether, snapshot, "远端原生更新不修改快照形状");
    }

    private static void ProductionStretchLegacyIgnored()
    {
        using var h = new Harness(); var room = new Room(12, 12); var cfg = Config();
        cfg.MaxLength = 20f; cfg.BreakOver = 1f; cfg.BreakGraceTicks = 1;
        RopeSpearProductionPolicy.IgnoreLegacyStretchOptions(cfg);
        Check(cfg.BreakOver == 0f && cfg.BreakGraceTicks == 1, "第一方刷新明确忽略旧阈值而不是偷偷更换阈值/grace");
        // 同一个生产helper由真实RopeSpear.StartTether调用；第三方子类/刷新又写非零也不能启用。
        cfg.BreakOver = 1f; cfg.RefreshFromOptions = c => { c.BreakOver = 1f; c.BreakGraceTicks = 1; };
        var handle = h.Handle(Tip(room), new Vector2(30, 30), cfg); var tether = handle.Tether;
        RopeSpearProductionPolicy.Apply(tether); handle.Begin(tether.Origin); int broken = 0;
        tether.ConnectionBroken += _ => broken++;
        for (int i = 0; i < 120; i++) { room.game.clock++; handle.Update(false); }
        Check(cfg.BreakOver == 1f && tether.IsActive && !tether.Broken && broken == 0 && tether.SevereStretchTicks == 0,
            "旧非零值或实时刷新重新启用了第一方断裂");
        // 不删除基础API显式启用的旧能力，既有断裂/Release多播回归仍保留。
        var baseHandle = h.Handle(Tip(room), new Vector2(30, 30), cfg.Clone());
        baseHandle.Begin(baseHandle.Tether.Origin); room.game.clock++; baseHandle.Update(false);
        Check(baseHandle.Tether.Broken && !baseHandle.Tether.IsActive, "第一方禁止策略污染基础API可选断裂");
    }

    private static void ProductionHugeStretchNeverBreaks()
    {
        using var h = new Harness(); var room = new Room(12, 12); var cfg = Config(); cfg.MaxLength = 20;
        cfg.BreakOver = 1f; cfg.BreakGraceTicks = 1;
        var tip = Tip(room); tip.firstChunk.HardSetPosition(new Vector2(1000000, 30));
        var handle = h.Handle(tip, new Vector2(30, 30), cfg); var tether = handle.Tether;
        RopeSpearProductionPolicy.Apply(tether); Check(handle.Begin(tether.Origin), "巨超长合法直线不能因材料长度拒绝初始化");
        for (int i = 0; i < 8; i++) { room.game.clock++; handle.Update(false); }
        Check(tether.IsActive && tether.HasCurrentRoute && !tether.Broken && tether.SevereStretchTicks == 0,
            "巨超长触发自动断裂");
        cfg.KeepConnectionOnRouteFailure = true; cfg.RouteMaxColliderTests = 0;
        for (int i = 0; i < 8; i++) { room.game.clock++; handle.Update(false); }
        Check(tether.IsActive && tether.RouteSuspended && !tether.Broken && tether.SevereStretchTicks == 0,
            "无证书时通过直距下界重新启用了超长自动断裂");
    }

    private static void ProductionLifecycleStillEnds()
    {
        foreach (string mode in new[] { "destroy", "different-room", "invalid-config" })
        {
            using var h = new Harness(); var room = new Room(12, 12);
            var handle = h.Handle(Tip(room), new Vector2(30, 30)); var tether = handle.Tether;
            RopeSpearProductionPolicy.Apply(tether); handle.Begin(tether.Origin);
            if (mode == "destroy") tether.Tip.slatedForDeletetion = true;
            else if (mode == "different-room") tether.Tip.room = new Room(12, 12);
            else tether.Config.MaxLength = float.NaN;
            room.game.clock++; handle.Update(false);
            Check(!tether.IsActive && !tether.Broken, "不自动断裂不能取消必要生命周期终止 mode=" + mode);
        }
    }

    private static void ProductionInitialFailureForcedRetention()
    {
        foreach (bool budgetFailure in new[] { false, true })
        {
            using var h = new Harness(); var room = new Room(12, 12); var cfg = Config();
            cfg.MaxLength = 10f; cfg.BreakOver = 1f; cfg.BreakGraceTicks = 1;
            cfg.KeepConnectionOnRouteFailure = false;
            cfg.RefreshFromOptions = c => { c.KeepConnectionOnRouteFailure = false; c.BreakOver = 1f; c.BreakGraceTicks = 1; };
            var tip = Tip(room);
            if (budgetFailure) cfg.RouteMaxColliderTests = 0;
            else { room.SetTile(4, 1, Room.Tile.TerrainType.Solid); tip.firstChunk.HardSetPosition(new Vector2(90, 30)); }
            var handle = h.Handle(tip, new Vector2(30, 30), cfg); var tether = handle.Tether;
            RopeSpearProductionPolicy.Apply(tether);
            int snapshots = 0, rejected = 0, broken = 0;
            h.Listen((source, _) => { if (ReferenceEquals(source, tether)) snapshots++; });
            tether.RouteRejected += _ => rejected++; tether.ConnectionBroken += _ => broken++;
            var position = tip.firstChunk.pos; tip.firstChunk.vel = new Vector2(9, 3);
            Check(handle.Begin(tether.Origin) && tether.RouteSuspended && tether.Visual is { IsValid: false, CanDraw: false },
                "第一方初次合法地形/预算失败未强制保留连接");
            int generation = tether.Generation; var rope = tether.Rope; var visual = tether.Visual;
            for (int i = 0; i < 120; i++)
            {
                room.game.clock++; Check(handle.Update(false), "第一方初次失败重试丢失宿主活动状态");
            }
            Check(!cfg.KeepConnectionOnRouteFailure && cfg.BreakOver == 1f && tether.IsActive && tether.RouteSuspended
                && !tether.HasCurrentRoute && !tether.Broken && broken == 0 && rejected == 1 && snapshots == 0
                && tether.SevereStretchTicks == 0 && tether.RopeLength == 0f,
                "旧值/刷新委托关闭第一方保留、按次数/超长断开或发布未认证形状");
            Point(tip.firstChunk.pos, position, "第一方初始暂停不搬身体");
            Point(tip.firstChunk.vel, new Vector2(9, 3), "第一方初始暂停不施力");
            cfg.RouteMaxColliderTests = 8192; cfg.MaxLength = 1000f;
            tether.Origin = new Vector2(32, 50); tip.firstChunk.HardSetPosition(new Vector2(55, 50));
            room.game.clock++; Check(handle.Update(false), "第一方初次失败不能恢复");
            Check(tether.HasCurrentRoute && !tether.RouteSuspended && generation == tether.Generation
                && ReferenceEquals(rope, tether.Rope) && ReferenceEquals(visual, tether.Visual)
                && snapshots == 1 && rejected == 1, "第一方恢复不保留同代身份或重复发布");
            Point(tether.Rope!.A, tether.Origin, "第一方恢复真实起点"); Point(tether.Rope.B, tip.firstChunk.pos, "第一方恢复真实末端");
        }
    }

    private static void HandleInitialSuspensionLifecycle()
    {
        using var h = new Harness(); var room = new Room(12, 12); var cfg = Config();
        cfg.KeepConnectionOnRouteFailure = true; cfg.RouteMaxColliderTests = 0;
        var handle = h.Handle(Tip(room), new Vector2(30, 30), cfg); var tether = handle.Tether;
        int active = 0, terminal = 0;
        h.Listen((source, snapshot) =>
        {
            if (!ReferenceEquals(source, tether)) return;
            if (snapshot.State == (byte)RopeTetherState.Idle) terminal++; else active++;
        });
        Check(handle.Begin(tether.Origin) && !handle.IsDisposed && tether.IsActive && tether.RouteSuspended,
            "基础句柄把保留策略初次预算失败误报为终止");
        int generation = tether.Generation;
        RopeRuntime.Cleanup(); room.game.clock++;
        Check(handle.Update(false) && !handle.IsDisposed && tether.Generation == generation
            && active == 0 && terminal == 0 && tether.CaptureSnapshot().ParticlePositions.Length == 0,
            "Cleanup/Update清除了无证书合法连接或发送假快照");
        handle.Dispose(); handle.Dispose();
        Check(handle.IsDisposed && !tether.IsActive && terminal == 1 && active == 0
            && !RopeSyncBridge.TryGet(tether.Tip, out _), "初始暂停连接显式生命周期释放不完整或重复发布");
    }

    private static void DefaultInitialBudgetFailFast()
    {
        using var h = new Harness(); var room = new Room(12, 12);
        var handle = h.Handle(Tip(room), new Vector2(30, 30), useDefaultConfig: true); var tether = handle.Tether;
        Check(!tether.Config.KeepConnectionOnRouteFailure, "基础默认配置被保留策略污染");
        tether.Config.RouteMaxColliderTests = 0; int terminal = 0, rejected = 0;
        h.Listen((source, snapshot) =>
        {
            if (!ReferenceEquals(source, tether)) return;
            Check(snapshot.State == (byte)RopeTetherState.Idle && snapshot.ParticlePositions.Length == 0,
                "基础默认初次失败发布活动形状"); terminal++;
        });
        tether.RouteRejected += _ => rejected++;
        Check(!handle.Begin(tether.Origin) && !tether.IsActive && !tether.RouteSuspended
            && terminal == 1 && rejected == 1 && tether.TerminationReason == "BudgetExceeded"
            && !RopeSyncBridge.TryGet(tether.Tip, out _), "真实基础默认初次失败不再fail-fast");
    }

    private static void DefaultConfigsIndependent()
    {
        using var h = new Harness(); var room = new Room(12, 12);
        var first = h.Handle(Tip(room), new Vector2(30, 30), useDefaultConfig: true);
        var second = h.Handle(Tip(room), new Vector2(30, 30), useDefaultConfig: true);
        Check(!ReferenceEquals(first.Tether.Config, second.Tether.Config), "默认句柄共享配置实例");
        float initial = second.Tether.Config.MaxLength;
        first.Tether.Config.MaxLength = 777f;
        Check(second.Tether.Config.MaxLength == initial, "一个默认配置污染另一连接");
        Check(first.Tether.Config.RefreshFromOptions == null && second.Tether.Config.RefreshFromOptions == null,
            "基础库默认配置绑定了内容插件刷新入口");
    }

    private static void ConfigCloneValuesIndependentRefresh()
    {
        using var h = new Harness(); var room = new Room(12, 12);
        var original = Config(); original.SecondarySpacing = 17f; original.SecondaryExtraPoints = 33;
        original.KeepConnectionOnRouteFailure = true; original.BreakGraceTicks = 9;
        original.RopeColor = new Color(0.1f, 0.2f, 0.3f, 0.4f);
        original.RefreshFromOptions = config => config.MaxLength += 7f;
        var left = original.Clone(); var right = original.Clone();
        Check(!ReferenceEquals(left, original) && !ReferenceEquals(right, original) && !ReferenceEquals(left, right),
            "Clone没有生成独立配置实例");
        foreach (var field in typeof(RopeTetherConfig).GetFields())
            Check(Equals(field.GetValue(original), field.GetValue(left)), "Clone未保留公开配置字段 " + field.Name);
        left.SecondarySpacing = 25f; left.SecondaryExtraPoints = 8; left.BreakGraceTicks = 2;
        left.KeepConnectionOnRouteFailure = false; left.RopeColor.r = 0.9f;
        Check(original.SecondarySpacing == 17f && right.SecondaryExtraPoints == 33 && original.BreakGraceTicks == 9
            && right.KeepConnectionOnRouteFailure && original.RopeColor.r == 0.1f && right.RopeColor.r == 0.1f,
            "Clone的数值、开关或值类型颜色修改跨实例污染");
        var first = h.Handle(Tip(room), new Vector2(30, 30), left);
        var second = h.Handle(Tip(room), new Vector2(30, 30), right);
        Check(ReferenceEquals(first.Tether.Config, left) && ReferenceEquals(second.Tether.Config, right),
            "宿主未使用第三方传入的独立配置");
        first.Begin(first.Tether.Origin); second.Begin(second.Tether.Origin);
        room.game.clock++; Check(first.Update(false), "克隆配置更新失败");
        Check(left.MaxLength == 1007f && right.MaxLength == 1000f && original.MaxLength == 1000f,
            "RefreshFromOptions刷新了其他克隆或源配置");
        left.RefreshFromOptions = null;
        Check(right.RefreshFromOptions != null && original.RefreshFromOptions != null, "更换克隆刷新委托污染其他配置");
    }

    private static void ReleaseIdempotentTerminalReentry()
    {
        using var h = new Harness(); var room = new Room(12, 12);
        var tether = h.Tether(Tip(room), new Vector2(30, 30)); tether.Begin(tether.Origin);
        int terminal = 0;
        h.Listen((t, snapshot) =>
        {
            if (snapshot.State != (byte)RopeTetherState.Idle) return;
            terminal++;
            t.ReleaseFromHost(); // 自动宿主清理不能重复加代数；显式Release旧语义另有回归保留。
        });
        int previous = tether.Generation; tether.ReleaseFromHost();
        Check(terminal == 1 && tether.Generation == previous + 1, "自动终态清理改变代数或重复发布");
        tether.ReleaseFromHost(); Check(tether.Generation == previous + 1, "重复自动宿主清理不是幂等的");
        tether.Begin(new Vector2(40, 30)); Check(tether.IsActive, "自动清理阻止了合法新代Begin");
        tether.ReleaseFromHost(); Check(terminal == 2, "新代不能正常再次释放");
    }

    private static void BreakDisposeKeepsSubscribers()
    {
        using var h = new Harness(); var room = new Room(12, 12); var cfg = Config();
        cfg.MaxLength = 20; cfg.BreakOver = 10; cfg.BreakGraceTicks = 1;
        var handle = h.Handle(Tip(room), new Vector2(30, 30), cfg); var tether = handle.Tether;
        Check(handle.Begin(tether.Origin), "断裂夹具初始化失败");
        int early = 0, late = 0;
        tether.ConnectionBroken += _ => { early++; handle.Dispose(); };
        tether.ConnectionBroken += t => { late++; Check(t.Broken, "后续断裂观察者看不到终态"); };
        room.game.clock++; handle.Update(false);
        Check(early == 1 && late == 1 && handle.IsDisposed, "默认宿主清理吞掉后续断裂订阅者");
    }

    private static void ReturnDisposeKeepsSubscribers()
    {
        using var h = new Harness(); var room = new Room(12, 12); var cfg = Config(); cfg.ReelSpeed = 1000;
        var handle = h.Handle(Tip(room), new Vector2(30, 30), cfg); var tether = handle.Tether;
        Check(handle.Begin(tether.Origin), "返回夹具初始化失败");
        int early = 0, late = 0;
        tether.Returned += _ => { early++; handle.Dispose(); };
        tether.Returned += t => { late++; Check(t.State == RopeTetherState.Returned, "返回终态被改写"); };
        tether.StartReel(force: true); room.game.clock++; handle.Update(false);
        Check(early == 1 && late == 1 && handle.IsDisposed, "默认宿主清理吞掉后续返回订阅者");
    }

    private static PhysicalObject Tip(Room room) => new(new BodyChunk(new Vector2(140, 30), 2f)) { room = room };

    private static RopeTetherConfig Config() => new()
    {
        Thickness = 0.6f, MaxLength = 1000f, PayoutSpeed = 0f, ReelSpeed = 11f,
        PullReleaseOver = 1000f, BreakOver = 0f, EnableProfiling = false, SecondaryPhysics = false,
        RouteMaxNodes = 128, RouteMaxOperations = 1024, RouteMaxColliderTests = 8192
    };

    private static RopeSyncSnapshot Snapshot(Room room, Vector2? origin = null, Vector2? end = null)
    {
        var a = origin ?? new Vector2(30, 30); var b = end ?? new Vector2(140, 30);
        var path = new Vector2[8];
        for (int i = 0; i < path.Length; i++) path[i] = a + (b - a) * (i / 7f);
        path[0] = a; path[7] = b;
        var snapshot = new RopeSyncSnapshot
        {
            State = (byte)RopeTetherState.Flying, AnchorKind = (byte)RopeAnchorKind.None,
            RoomIndex = room.abstractRoom.index, Origin = a, ParticlePositions = path,
            AttachPos = Vector2.zero, PaidOutLength = Vector2.Distance(a, b), ReelProgress = 1f,
            HandIndex = 255, AnchorChunkIndex = -1
        };
        Check(snapshot.IsValidForRoom(room.abstractRoom.index), "远端快照夹具必须满足八点协议");
        return snapshot;
    }

    private static void Replay(RopeTether tether, RopeSyncSnapshot snapshot, string label)
    {
        Check(tether.IsRemote && tether.IsActive && tether.State == (RopeTetherState)snapshot.State
            && tether.Visual is { IsReplay: true, IsValid: false, CanDraw: true, WorldQueries: 0 },
            label + "：远端未保持纯回放状态");
        Point(tether.Origin, snapshot.ParticlePositions[0], label + "起点");
        var actual = tether.Visual!.CapturePositions();
        Check(actual.Length == snapshot.ParticlePositions.Length, label + "节点数量");
        for (int i = 0; i < actual.Length; i++) Point(actual[i], snapshot.ParticlePositions[i], label + "节点" + i);
        Check(tether.PaidOutLength == snapshot.PaidOutLength && tether.ReelProgress == snapshot.ReelProgress,
            label + "：回放改变材料长度或进度");
    }

    private static void Profile(Room room)
    {
        var config = Config(); config.EnableProfiling = true;
        var visual = new SoftRopeVisual(32); var origin = new Vector2(30, 30); var end = new Vector2(140, 30);
        visual.SnapTo(origin, end);
        for (int i = 0; i < 200; i++) { room.game.clock++; visual.Step(room, origin, end, 110f, config); }
        Check(visual.IsValid && visual.Count == 2, "诊断接收器影响了真实几何门面求解");
        Point(visual.Point(0), origin, "诊断后门面起点"); Point(visual.Point(1), end, "诊断后门面终点");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("RopeBaseApiTests：" + message);
    }

    private static void Point(Vector2 actual, Vector2 expected, string label) =>
        Check(float.IsFinite(actual.x) && float.IsFinite(actual.y)
            && Math.Abs(actual.x - expected.x) <= 0.0001f && Math.Abs(actual.y - expected.y) <= 0.0001f,
            $"{label}；实际={actual}，期望={expected}");

    private static T Throws<T>(Action run, string label) where T : Exception
    {
        try { run(); }
        catch (T exception) { return exception; }
        throw new InvalidOperationException("RopeBaseApiTests：" + label + "应抛出" + typeof(T).Name);
    }

    private sealed class Harness : IDisposable
    {
        private readonly Func<PhysicalObject, bool>? _oldLocal = RopeSyncBridge.IsLocalOverride;
        private readonly Action<PhysicalObject, RopeSyncSnapshot>? _oldSink = RopeSyncBridge.DataSink;
        private readonly Action<PhysicalObject, RopeSyncSnapshot>? _oldRequested = RopeSyncBridge.RemoteRequested;
        private readonly Action<string>? _oldLog = RopeRuntime.LogSink;
        private readonly List<IDisposable> _factories = new();
        private readonly List<RopeHandle> _handles = new();
        private readonly List<RopeTether> _tethers = new();
        private readonly List<Action<RopeTether, RopeSyncSnapshot>> _listeners = new();

        internal Harness(bool remote = false)
        {
            RopeSyncBridge.IsLocalOverride = _ => !remote;
            RopeSyncBridge.DataSink = null; RopeSyncBridge.RemoteRequested = null; RopeRuntime.LogSink = null;
        }

        internal IDisposable Factory(Func<PhysicalObject, RopeSyncSnapshot, bool> factory, int priority = 0)
        {
            var registration = RopeSyncBridge.RegisterRemoteFactory(factory, priority);
            _factories.Add(registration);
            return registration;
        }

        internal RopeTether Tether(PhysicalObject tip, Vector2 origin)
        {
            var tether = new RopeTether(tip.room!, tip, origin, Config());
            _tethers.Add(tether);
            return tether;
        }

        internal RopeHandle Handle(PhysicalObject tip, Vector2 origin, RopeTetherConfig? config = null,
            bool useDefaultConfig = false)
        {
            var handle = new RopeHandle(tip.room!, tip, origin, useDefaultConfig ? null : config ?? Config(), draw: false);
            _handles.Add(handle); _tethers.Add(handle.Tether);
            return handle;
        }

        internal void Listen(Action<RopeTether, RopeSyncSnapshot> listener)
        {
            _listeners.Add(listener); RopeSyncBridge.SnapshotChanged += listener;
        }

        public void Dispose()
        {
            try
            {
                foreach (var listener in _listeners) RopeSyncBridge.SnapshotChanged -= listener;
                foreach (var factory in _factories) factory.Dispose();
                // 清理期间强制非本机，不触发本测试或既有观察者的终态重入。
                RopeSyncBridge.IsLocalOverride = _ => false;
                RopeSyncBridge.DataSink = null; RopeSyncBridge.RemoteRequested = null; RopeRuntime.LogSink = null;
                for (int i = _handles.Count - 1; i >= 0; i--) _handles[i].Dispose();
                for (int i = _tethers.Count - 1; i >= 0; i--) _tethers[i].Release();
            }
            finally
            {
                RopeSyncBridge.IsLocalOverride = _oldLocal;
                RopeSyncBridge.DataSink = _oldSink;
                RopeSyncBridge.RemoteRequested = _oldRequested;
                RopeRuntime.LogSink = _oldLog;
            }
        }
    }
}
