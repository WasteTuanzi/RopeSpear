using System;
using System.Reflection;
using UnityEngine;

namespace Tuanzi.RopeSpear;

/// <summary>
/// 联机层的**加载闸门**。本文件（以及主插件）对 RainMeadow 零类型引用：
/// 只有检测到 Rain Meadow 程序集确实已加载时，才通过反射加载
/// <c>Tuanzi.RopeSpear.Compat.MeadowBridge</c> 并调用 Install()。
///
/// 这样单机 / 未装 Rain Meadow 的环境永远不会触碰派生自 RainMeadow 的类型，
/// 不会出现 FileNotFoundException。联机支持因此是**本体内置**的，不需要额外 DLL。
/// </summary>
internal static class MeadowCompat
{
    private const string BridgeTypeName = "Tuanzi.RopeSpear.Compat.MeadowBridge";

    internal static void TryInstall()
    {
        bool rainMeadowLoaded = false;
        foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
        {
            if (!string.Equals(asm.GetName().Name, "Rain Meadow", StringComparison.Ordinal)) continue;
            rainMeadowLoaded = true;
            break;
        }
        if (!rainMeadowLoaded) return;

        try
        {
            var bridge = typeof(MeadowCompat).Assembly.GetType(BridgeTypeName, false);
            var install = bridge?.GetMethod("Install", BindingFlags.Public | BindingFlags.Static);
            if (install is null) return;
            install.Invoke(null, null);
        }
        catch (Exception ex)
        {
            Debug.LogException(ex);
        }
    }
}
