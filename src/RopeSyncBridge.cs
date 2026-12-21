using System;
using System.Collections.Generic;
using UnityEngine;

namespace Tuanzi.RopeSpear;

/// <summary>
/// 基础库与联机适配之间的通道；RopeBase.dll 不引用 RainMeadow 或绳矛内容类型。
/// 强类型网络传输由内容程序集的可选兼容层提供。
///
/// 联机层（Compat.MeadowBridge）注入 <see cref="IsLocalOverride"/> 与
/// <see cref="DataSink"/>，其余逻辑全在核心库内，第三方模组无需关心。
/// </summary>
public static class RopeSyncBridge
{
    private static readonly Dictionary<PhysicalObject, RopeTether> Active = new();
    private static readonly HashSet<PhysicalObject> RemoteCreating = new();
    private static readonly Stack<List<RopeTether>> PruneBuffers = new();
    private static readonly HashSet<RopeTether> PruneReleasing = new();
    private static readonly List<RemoteFactoryRegistration> RemoteFactories = new();

    /// <summary>
    /// 注册内容模组自己的远端实例工厂。优先级高者先执行，同优先级按注册顺序；
    /// 只有不存在实例时调用，创建成功即停止。返回句柄在模组卸载时 Dispose。
    /// 回调返回 true 表示已处理，但仍必须实际注册一个 tether；基础库不依赖某种武器。
    /// </summary>
    public static IDisposable RegisterRemoteFactory(Func<PhysicalObject, RopeSyncSnapshot, bool> factory, int priority = 0)
    {
        if (factory == null) throw new ArgumentNullException(nameof(factory));
        var registration = new RemoteFactoryRegistration(factory, priority);
        int index = 0;
        while (index < RemoteFactories.Count && RemoteFactories[index].Priority >= priority) index++;
        RemoteFactories.Insert(index, registration);
        return registration;
    }

    private sealed class RemoteFactoryRegistration : IDisposable
    {
        internal readonly Func<PhysicalObject, RopeSyncSnapshot, bool> Factory;
        internal readonly int Priority;
        internal bool Disposed;
        internal RemoteFactoryRegistration(Func<PhysicalObject, RopeSyncSnapshot, bool> factory, int priority)
        { Factory = factory; Priority = priority; }
        public void Dispose()
        {
            if (Disposed) return;
            Disposed = true;
            RemoteFactories.Remove(this);
        }
    }

    /// <summary>判断物体是否由本机模拟。未安装联机模组时恒为 true。</summary>
    public static Func<PhysicalObject, bool>? IsLocalOverride;

    /// <summary>联机层用来把快照写进 OnlineEntity 的 EntityData。</summary>
    public static Action<PhysicalObject, RopeSyncSnapshot>? DataSink;
    internal static Func<bool>? TransportActive;

    /// <summary>远端收到快照、但本地还没有 tether 实例时，交给上层懒创建。</summary>
    public static Action<PhysicalObject, RopeSyncSnapshot>? RemoteRequested;

    public static event Action<RopeTether, RopeSyncSnapshot>? SnapshotChanged;

    public static bool IsLocal(PhysicalObject po) => IsLocalOverride?.Invoke(po) ?? true;

    public static IEnumerable<RopeTether> All => new List<RopeTether>(Active.Values);
    internal static Dictionary<PhysicalObject, RopeTether>.ValueCollection ActiveForDrawing => Active.Values;

    /// <summary>房间不再更新时也能移除已销毁/抽象化/换房间的物体，避免静态表保活。</summary>
    internal static void PruneStale()
    {
        if (Active.Count == 0) return;
        var entries = PruneBuffers.Count > 0 ? PruneBuffers.Pop() : new List<RopeTether>();
        try
        {
            entries.AddRange(Active.Values);
            foreach (var tether in entries)
            {
                if (!Active.TryGetValue(tether.Tip, out var current) || !ReferenceEquals(current, tether)
                    || !(tether.Tip.slatedForDeletetion || tether.Tip.room != tether.Room
                        || tether.Tip.abstractPhysicalObject.realizedObject != tether.Tip)
                    || !PruneReleasing.Add(tether)) continue;
                try
                {
                    // Release 广播发生在 Unregister 前；回调再次清理时不能重复释放当前实例。
                    tether.Release();
                }
                finally
                {
                    PruneReleasing.Remove(tether);
                }
            }
        }
        finally
        {
            // 重入使用另一个快照缓冲，外层枚举完成前不归还当前缓冲。
            entries.Clear();
            PruneBuffers.Push(entries);
        }
    }

    public static bool TryGet(PhysicalObject tip, out RopeTether? tether) => Active.TryGetValue(tip, out tether);

    internal static void Register(RopeTether tether)
    {
        if (Active.TryGetValue(tether.Tip, out var previous) && !ReferenceEquals(previous, tether))
        {
            // 实例内generation不会因另一条绳Begin而变化，必须另外撤销旧通知身份。
            previous.RegistrationSuperseded = true;
            previous.SnapshotRevision++;
        }
        tether.RegistrationSuperseded = false;
        Active[tether.Tip] = tether;
    }

    private static bool CanNotify(RopeTether tether) => !tether.RegistrationSuperseded
        && (!Active.TryGetValue(tether.Tip, out var current) || ReferenceEquals(current, tether));

    internal static void Unregister(RopeTether tether)
    {
        if (Active.TryGetValue(tether.Tip, out var current) && ReferenceEquals(current, tether))
            Active.Remove(tether.Tip);
    }

    /// <summary>第三方在非逐帧路径上改变了绳索状态时，可主动广播一次快照。</summary>
    public static void RaiseSnapshotChanged(RopeTether tether)
    {
        if (((DataSink == null || TransportActive?.Invoke() == false) && SnapshotChanged == null) || !CanNotify(tether)) return;
        int generation = tether.Generation;
        if (!tether.IsLocal || tether.Generation != generation || !CanNotify(tether)) return;
        long revision = ++tether.SnapshotRevision;
        var snap = tether.CaptureSnapshot();
        var sinks = DataSink;
        if (sinks != null)
        {
            foreach (var callback in sinks.GetInvocationList())
            {
                if (tether.Generation != generation || tether.SnapshotRevision != revision || !CanNotify(tether)) return;
                ((Action<PhysicalObject, RopeSyncSnapshot>)callback)(tether.Tip, snap);
            }
        }
        // 嵌套通知已经发布更新状态时，不向后续观察者补发旧活动快照。
        if (tether.Generation != generation || tether.SnapshotRevision != revision || !CanNotify(tether)) return;
        var handlers = SnapshotChanged;
        if (handlers == null) return;
        foreach (var callback in handlers.GetInvocationList())
        {
            if (tether.Generation != generation || tether.SnapshotRevision != revision || !CanNotify(tether)) return;
            ((Action<RopeTether, RopeSyncSnapshot>)callback)(tether, snap);
        }
    }

    /// <summary>联机层在远端回放状态时调用。找不到 tether 就请求上层懒创建。</summary>
    public static void ApplyRemote(PhysicalObject tip, RopeSyncSnapshot snap)
    {
        if (IsLocal(tip) || tip.room is null || !snap.IsValidForRoom(tip.room.abstractRoom.index)) return;
        if (TryGet(tip, out var tether) && tether is not null)
        {
            tether.IsRemote = true;
            tether.ApplySnapshot(snap);
            return;
        }
        var state = (RopeTetherState)snap.State;
        if (state is not (RopeTetherState.Flying or RopeTetherState.Attached
            or RopeTetherState.Reeling or RopeTetherState.Dragging)
            || tip.room is null || snap.RoomIndex != tip.room.abstractRoom.index
            || !RemoteCreating.Add(tip)) return;
        try
        {
            // 工厂只在懒创建路径复制列表，不增加逐 tick 的模拟分配；允许回调注销或注册工厂。
            var factories = RemoteFactories.ToArray();
            foreach (var registration in factories)
            {
                if (registration.Disposed) continue;
                if (TryGet(tip, out tether) && tether is not null) break;
                if (IsLocal(tip) || tip.room == null || !snap.IsValidForRoom(tip.room.abstractRoom.index)) return;
                bool handled;
                try { handled = registration.Factory(tip, snap); }
                catch (Exception ex)
                {
                    RopeRuntime.WriteLog("remote factory failed: " + ex.GetType().Name + ": " + ex.Message);
                    handled = false;
                }
                if (TryGet(tip, out tether) && tether is not null) break;
                if (handled) RopeRuntime.WriteLog("remote factory reported handled without registering a tether; trying next factory");
            }
            // 保留旧委托字段与旧调用方兼容；注册式工厂优先，不覆盖其他模组的单个委托。
            if (!TryGet(tip, out tether) || tether == null) RemoteRequested?.Invoke(tip, snap);
            if (IsLocal(tip) || tip.room == null || !snap.IsValidForRoom(tip.room.abstractRoom.index)) return;
            if (TryGet(tip, out tether) && tether is not null)
            {
                tether.IsRemote = true;
                tether.ApplySnapshot(snap);
            }
        }
        finally
        {
            RemoteCreating.Remove(tip);
        }
    }
}
