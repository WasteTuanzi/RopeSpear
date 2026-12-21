using System;
using Tuanzi.RopeSpear;
using UnityEngine;

namespace RopeBaseExample;

/// <summary>
/// 任意 PhysicalObject 的组合式绳索适配示例，不注册沙盒物品或安装全局 hook。
/// 内容作者在自己的物品更新中驱动本类，并负责插入模式、拾取和返回抓握。
/// </summary>
public sealed class ExampleRopeAttachment : IDisposable
{
    private readonly RopeHandle _handle;
    public RopeTether Tether => _handle.Tether;

    public ExampleRopeAttachment(PhysicalObject tip, Vector2 origin, Func<Vector2>? actualTipAnchor = null)
    {
        if (tip.room == null) throw new ArgumentException("物品尚未进入房间。", nameof(tip));
        var config = new RopeTetherConfig
        {
            MaxLength = 600f,
            PayoutSpeed = 1400f,
            ReelSpeed = 20f,
            Thickness = 1.2f,
            SecondaryGravity = 0.3f,
            SecondaryDamping = 0.92f,
            SecondaryMaxSag = 55f,
            KeepConnectionOnRouteFailure = true,
            // 示例不按超长终止连接；必要生命周期与非法输入清理仍保留。
            BreakOver = 0f,
            RopeColor = new Color(0.8f, 0.7f, 0.4f)
        };
        _handle = new RopeHandle(tip.room, tip, origin, config);
        Tether.TipAnchor = actualTipAnchor;
        // 必须在物品最终投掷位置和朝向已提交后创建本适配器。
        if (!_handle.Begin(origin)) _handle.Dispose();
    }

    public bool IsDisposed => _handle.IsDisposed;

    /// <summary>包住物品的 base.Update；原生姿态处理也应放入回调，随后才求解绳路。</summary>
    public bool UpdateObject(bool eu, bool recallPressed, Vector2 origin, Action originalObjectUpdate)
    {
        if (IsDisposed) { originalObjectUpdate(); return false; }
        if (Tether.State != RopeTetherState.Reeling) Tether.Origin = origin;
        return _handle.UpdateObject(eu, recallPressed, originalObjectUpdate);
    }

    /// <summary>真实物品已插墙后通知绳索；不替代物品自身的插入与脱附逻辑。</summary>
    public void AttachToTerrain(Vector2 actualAnchor)
    {
        if (!IsDisposed) Tether.AttachToTerrain(actualAnchor);
    }

    public void Dispose() => _handle.Dispose();
}
