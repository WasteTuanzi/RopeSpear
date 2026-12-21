using RainMeadow;
using UnityEngine;

namespace Tuanzi.RopeSpear.Compat;

/// <summary>
/// 联机桥实现。**只在 Rain Meadow 已加载时**由 <see cref="MeadowCompat"/> 反射调用，
/// 所以这里的强类型引用不会污染没装联机模组的单机环境。
///
/// 同步策略：owner 权威模拟，绳索快照经 OnlineEntity.EntityData 自动 delta 广播；
/// 远端把快照回放到本地 tether（只更新折线与视觉，不施加物理）。
/// 状态字段见 <see cref="RopeTetherData.State"/>。
/// </summary>
public static class MeadowBridge
{
    private static bool installed;

    public static void Install()
    {
        if (installed) return;

        // 雨甸 0.1.17.1 在 OnModsInit 扫描引用其程序集的 OnlineState 派生类型。


        RopeSyncBridge.IsLocalOverride = po => OnlineManager.lobby is null || po.IsLocal(out _);

        RopeSyncBridge.TransportActive = () => OnlineManager.lobby != null;
        RopeSyncBridge.DataSink = (tip, snap) =>
        {
            if (OnlineManager.lobby is null) return;
            if (!tip.abstractPhysicalObject.GetOnlineObject(out var opo) || opo is null || !opo.isMine) return;

            if (!opo.TryGetData<RopeTetherData>(out var data))
                data = opo.AddData(new RopeTetherData());
            data.Snapshot = snap;
        };

        // 内容各自通过 RegisterRemoteFactory 注册，不覆盖其他模组的远端工厂。

        installed = true;
        Debug.Log("[RopeSpear] Rain Meadow bridge installed (EntityData state sync)");
    }
}
