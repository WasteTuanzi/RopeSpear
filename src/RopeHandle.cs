using System;
using UnityEngine;

namespace Tuanzi.RopeSpear;

/// <summary>
/// 为自定义 PhysicalObject 提供一次创建、更新与释放的通用宿主。
/// 不注册物品、不安装全局 hook、不控制玩家抓握或具体武器的插入模式。
/// 回调及配置只属于当前实例；同一物体只能有一个已注册的当前连接。
/// </summary>
public sealed class RopeHandle : IDisposable
{
    private RopeTether? _tether;
    private RopeRenderer? _renderer;
    private bool _insideObjectUpdate;

    public RopeHandle(Room room, PhysicalObject tip, Vector2 origin, RopeTetherConfig? config = null, bool draw = true)
    {
        if (room == null) throw new ArgumentNullException(nameof(room));
        if (tip == null) throw new ArgumentNullException(nameof(tip));
        if (tip.room != room) throw new ArgumentException("绳头必须在创建连接的同一个房间。", nameof(tip));
        _tether = new RopeTether(room, tip, origin, config);
        if (draw)
        {
            _renderer = new RopeRenderer(room, _tether);
            room.AddObject(_renderer);
        }
    }

    public bool IsDisposed => _tether == null;
    public RopeTether Tether => _tether ?? throw new ObjectDisposedException(nameof(RopeHandle));

    /// <summary>在最终投掷姿态已提交后开始；true 表示连接活动，不等于当前路线已有证书。开启受阻保留时初次认证可暂停，待 Update 恢复；检查 HasCurrentRoute 再使用当前几何。</summary>
    public bool Begin(Vector2 origin)
    {
        var tether = Tether;
        if (!OwnsLiveObject(tether)) { Dispose(); return false; }
        tether.Begin(origin);
        return ReferenceEquals(_tether, tether) && tether.IsActive;
    }

    /// <summary>在物品自身更新及最终姿态提交后调用一次。返回是否仍有活动连接，不自动销毁物品。</summary>
    public bool Update(bool eu, bool recallPressed = false)
    {
        var tether = Tether;
        if (!OwnsLiveObject(tether)) { Dispose(); return false; }
        EnsureRenderer(tether);
        tether.Update(eu, recallPressed);
        return ReferenceEquals(_tether, tether) && tether.IsActive;
    }

    /// <summary>
    /// 包住物品原生 Update：已在收回时恢复同一代认证身体位置，防止原生积分和绳路移动叠加。
    /// 实际插墙/插生物释放、碰撞开关和返回抓握仍由物品适配负责。
    /// </summary>
    public bool UpdateObject(bool eu, bool recallPressed, Action objectUpdate)
    {
        if (objectUpdate == null) throw new ArgumentNullException(nameof(objectUpdate));
        if (_insideObjectUpdate) throw new InvalidOperationException("不能递归推进同一 RopeHandle 的物品更新。");
        var tether = Tether;
        if (!OwnsLiveObject(tether)) { Dispose(); return false; }
        _insideObjectUpdate = true;
        try
        {
            var checkpoint = tether.State == RopeTetherState.Reeling && tether.IsLocal
                ? new RopeReelBodyCheckpoint(tether) : default;
            try { objectUpdate(); }
            finally
            {
                // 同一 tip 已注册给另一个实例时，旧宿主不能回滚新物品姿态。
                if (ReferenceEquals(_tether, tether) && OwnsLiveObject(tether)) checkpoint.Restore(_tether);
            }
            if (!ReferenceEquals(_tether, tether)) return false;
            return Update(eu, recallPressed);
        }
        finally { _insideObjectUpdate = false; }
    }

    private static bool OwnsLiveObject(RopeTether tether) => !tether.Tip.slatedForDeletetion
        && tether.Tip.room == tether.Room && tether.Tip.abstractPhysicalObject.realizedObject == tether.Tip
        && RopeSyncBridge.TryGet(tether.Tip, out var current) && ReferenceEquals(current, tether);

    private void EnsureRenderer(RopeTether tether)
    {
        if (_renderer == null || _renderer.IsAlive || !tether.IsActive) return;
        var renderer = new RopeRenderer(tether.Room, tether);
        _renderer = renderer;
        tether.Room.AddObject(renderer);
    }

    /// <summary>幂等释放所属连接和绘制。先清宿主引用，终态回调不能继续推进已经释放的宿主。</summary>
    public void Dispose()
    {
        var tether = _tether;
        if (tether == null) return;
        _tether = null;
        var renderer = _renderer;
        _renderer = null;
        renderer?.Destroy();
        tether.ReleaseFromHost();
    }
}
