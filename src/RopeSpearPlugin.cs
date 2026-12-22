using System;
using System.IO;
using System.Reflection;
using BepInEx;
using BepInEx.Logging;
using Fisobs.Core;
using UnityEngine;

namespace Tuanzi.RopeSpear;

/// <summary>
/// 第一方绳矛内容与可选网络适配。通用绳索由独立 RopeBase.dll 提供。
/// 只使用基础库的模组无需启用绳矛内容、Fisobs 或 Rain Meadow。
/// </summary>
[BepInPlugin(ModId, ModName, Version)]
[BepInDependency("henpemaz.rainmeadow", BepInDependency.DependencyFlags.SoftDependency)]
public sealed class RopeSpearPlugin : BaseUnityPlugin
{
    public const string ModId = "tuanzi.ropespear";
    public const string ModName = "RopeSpear";
    public const string Version = "0.3.11";

    private static bool contentRegistered;
    private bool _enabled;
    private On.RainWorld.hook_OnModsInit? _contentInit;
    private IDisposable? _remoteFactory;
    private Action<string>? _logSink;

    public static RopeSpearPlugin Instance { get; private set; } = null!;

    /// <summary>供静态工具类写日志（BaseUnityPlugin.Logger 是 protected）。</summary>
    public static ManualLogSource Log { get; private set; } = null!;

    public void OnEnable()
    {
        if (_enabled) return;
        _enabled = true;
        Instance = this;
        Log = Logger;
        _logSink = message => Log.LogInfo(message);
        RopeRuntime.LogSink += _logSink;
        // 模块标识随构建变化，便于确认游戏实际加载的版本，而不只比对磁盘 DLL。
        Log.LogInfo("Bounded sag / terrain winch / Meadow EntityData; build=" + typeof(RopeSpearPlugin).Module.ModuleVersionId + "; base=" + typeof(RopeTether).Module.ModuleVersionId);
        _remoteFactory = RopeSyncBridge.RegisterRemoteFactory((tip, snapshot) =>
        {
            if (tip is not RopeSpear) return false;
            RopeSpear.EnsureRemoteFor(tip, snapshot);
            return RopeSyncBridge.TryGet(tip, out var tether) && tether != null;
        });
        _contentInit = Extras.WrapInit(RegisterContent);
        On.RainWorld.OnModsInit += _contentInit;
        // 单独挂一个 hook 注册 Remix 配置页，和 PreInput 完全一致的写法：
        // SetRegisteredOI 必须在本体 OnModsInit **之后**才成功（Remix 要先为该 mod
        // 预注册默认 OI），Extras.WrapInit 的时机不确定，不能赌。
        On.RainWorldGame.Update += CleanupTethers;
        On.PlayerGraphics.DrawSprites += DrawRopeHand;
        MeadowCompat.TryInstall();
    }

    public void OnDisable()
    {
        if (!_enabled) return;
        _enabled = false;
        if (_contentInit != null) On.RainWorld.OnModsInit -= _contentInit;
        _contentInit = null;
        On.RainWorldGame.Update -= CleanupTethers;
        On.PlayerGraphics.DrawSprites -= DrawRopeHand;
        _remoteFactory?.Dispose();
        _remoteFactory = null;
        if (_logSink != null) RopeRuntime.LogSink -= _logSink;
        _logSink = null;
        // 不释放其他作者的共享连接；内容物品及会话卸载仍走自身生命周期。
    }

    private static void DrawRopeHand(On.PlayerGraphics.orig_DrawSprites orig, PlayerGraphics self,
        RoomCamera.SpriteLeaser leaser, RoomCamera camera, float t, Vector2 camPos)
    {
        // 闲置手被原版收回并隐藏。只在绘制期间借用原版手臂，不写入下一帧的物理状态。
        if (self.owner is Player player && !player.inShortcut && player.grasps?.Length >= 2
            && self.hands?.Length >= 2 && !player.slatedForDeletetion)
        {
            bool active = RopeSpear.TryGetDrawingHand(player, Mathf.Clamp01(t), out int index, out Vector2 position);
            if (!active)
            {
                index = player.grasps[0]?.grabbed is RopeSpear ? 1 :
                    player.grasps[1]?.grabbed is RopeSpear ? 0 : -1;
                if (index >= 0)
                    position = RopeSpearDecoration.RestHand(player, index, Mathf.Clamp01(t));
            }
            if (index >= 0 && player.grasps[index] == null && self.hands[index] is { } hand
                && (active || hand.mode == Limb.Mode.Retracted))
            {
                var old = hand.pos;
                var last = hand.lastPos;
                var mode = hand.mode;
                try
                {
                    hand.pos = hand.lastPos = position;
                    hand.mode = Limb.Mode.HuntAbsolutePosition;
                    orig(self,leaser,camera,t,camPos);
                }
                finally { hand.pos=old; hand.lastPos=last; hand.mode=mode; }
                return;
            }
        }
        orig(self,leaser,camera,t,camPos);
    }

    private static void CleanupTethers(On.RainWorldGame.orig_Update orig, RainWorldGame self)
    {
        orig(self);
        RopeRuntime.Cleanup();
    }

    private static void RegisterContent(RainWorld rainWorld)
    {
        if (contentRegistered) return;
        contentRegistered = true;
        EnsureIconLoaded();
        RopeSpearAppearance.RegisterTexture();
        Content.Register(new RopeSpearFisob());
    }

    /// <summary>Fisobs 需要名为 "icon_" + Type.value 的 atlas；本体没自动加载时手动补上。</summary>
    private static void EnsureIconLoaded()
    {
        const string atlasName = "icon_RopeSpear";
        if (Futile.atlasManager.DoesContainElementWithName(atlasName)) return;

        var pluginDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
        var modDir = pluginDir is null ? null : Directory.GetParent(pluginDir)?.FullName;
        if (modDir is null) return;

        var iconPath = Path.Combine(modDir, "assets", atlasName + ".png");
        if (!File.Exists(iconPath)) return;

        var texture = new Texture2D(2, 2, TextureFormat.ARGB32, false);
        ImageConversion.LoadImage(texture, File.ReadAllBytes(iconPath), false);
        texture.filterMode = FilterMode.Point;
        Futile.atlasManager.LoadAtlasFromTexture(atlasName, texture, false);
    }
}
