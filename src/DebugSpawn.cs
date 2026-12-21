using System;
using System.Reflection;
using BepInEx.Configuration;
using UnityEngine;

namespace Tuanzi.RopeSpear;

/// <summary>
/// 测试用：按一个键直接在手里生成一把绳索矛，省掉去沙盒物品栏翻找。
/// 默认只在 Sandbox 生效，避免正常游戏误触；按键与范围都能在
/// BepInEx/config/tuanzi.ropespear.cfg 里改。
///
/// 生成流程照抄 RedFlameSlugcat 的自定义矛生成：
/// AddEntity → 注册 RainMeadow（可选）→ RealizeInRoom → SlugcatGrab。
/// </summary>
internal static class DebugSpawn
{
    private static ConfigEntry<string>? _keyConfig;
    private static ConfigEntry<bool>? _sandboxOnly;
    private static ConfigEntry<bool>? _enabled;
    private static KeyCode _key = KeyCode.F9;
    private static Action<AbstractPhysicalObject>? _registerOnline;
    private static bool _registerLookedUp;
    private static int _lastSpawnFrame = -1;
    private static bool _installed;

    internal static void Install(ConfigFile config)
    {
        if (_installed) return;
        _enabled = config.Bind("Debug", "SpawnEnabled", true,
            "允许按 SpawnKey 生成测试用绳索矛（发布前可关掉）");
        _keyConfig = config.Bind("Debug", "SpawnKey", "F9",
            "生成绳索矛的按键，写 UnityEngine.KeyCode 的名字，例如 F9 / K / Insert");
        _sandboxOnly = config.Bind("Debug", "SandboxOnly", true,
            "为 true 时只在竞技场 Sandbox 生效；联机测试可临时改成 false");

        ParseKey();
        _keyConfig.SettingChanged += OnKeyChanged;
        On.RainWorldGame.Update += RainWorldGame_Update;
        _installed = true;
    }

    internal static void Uninstall()
    {
        if (!_installed) return;
        _installed = false;
        On.RainWorldGame.Update -= RainWorldGame_Update;
        if (_keyConfig != null) _keyConfig.SettingChanged -= OnKeyChanged;
    }

    private static void OnKeyChanged(object? sender, EventArgs args) => ParseKey();

    private static void ParseKey()
    {
        if (_keyConfig is null) return;
        if (Enum.TryParse(_keyConfig.Value, true, out KeyCode parsed) && parsed != KeyCode.None)
            _key = parsed;
    }

    private static void RainWorldGame_Update(On.RainWorldGame.orig_Update orig, RainWorldGame self)
    {
        orig(self);

        if (_enabled is null || !_enabled.Value) return;
        if (_lastSpawnFrame == Time.frameCount) return;
        if (!UnityEngine.Input.GetKeyDown(_key)) return;
        if (_sandboxOnly is not null && _sandboxOnly.Value && self.session is not SandboxGameSession) return;

        Player? player = null;
        foreach (var cam in self.cameras)
        {
            if (cam?.followAbstractCreature?.realizedObject is Player p && p.room is not null)
            {
                player = p;
                break;
            }
        }
        if (player is null) return;

        _lastSpawnFrame = Time.frameCount;
        Spawn(player);
    }

    private static void Spawn(Player player)
    {
        var room = player.room;
        if (room is null) return;

        try
        {
            var coord = room.GetWorldCoordinate(player.firstChunk.pos);
            var apo = new RopeSpearAbstract(room.world, coord, room.game.GetNewID());
            room.abstractRoom.AddEntity(apo);
            RegisterOnline(apo);
            apo.RealizeInRoom();

            if (apo.realizedObject is not RopeSpear spear)
            {
                RopeSpearPlugin.Log?.LogWarning("[RopeSpear] 生成失败：realizedObject 不是 RopeSpear");
                return;
            }

            int hand = player.FreeHand();
            if (hand >= 0)
            {
                player.SlugcatGrab(spear, hand);
            }
            else
            {
                // 双手都占着就丢在脚边，仍能捡起来测
                spear.firstChunk.HardSetPosition(player.mainBodyChunk.pos + Vector2.up * 12f);
                spear.firstChunk.vel = Vector2.up * 2f;
            }

            room.PlaySound(SoundID.Slugcat_Swallow_Item, player.mainBodyChunk);
            RopeSpearPlugin.Log?.LogInfo(
                $"[RopeSpear] 已生成绳索矛（按键 {_key}，hand={hand}）—— 投出后按拾取键收回");
        }
        catch (Exception ex)
        {
            RopeSpearPlugin.Log?.LogError($"[RopeSpear] 生成绳索矛失败: {ex}");
        }
    }

    /// <summary>
    /// 按需反射注册到 RainMeadow.OnlinePhysicalObject.RegisterPhysicalObject(apo)。
    /// 不注册的话联机时自定义矛本身不会被同步，绳索状态也就无从挂靠。
    /// 单机 / 未安装 Rain Meadow 时静默跳过。
    /// </summary>
    private static void RegisterOnline(AbstractPhysicalObject apo)
    {
        if (!_registerLookedUp)
        {
            _registerLookedUp = true;
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                var type = asm.GetType("RainMeadow.OnlinePhysicalObject", false);
                if (type is null) continue;
                var method = type.GetMethod("RegisterPhysicalObject",
                    BindingFlags.Public | BindingFlags.Static, null,
                    new[] { typeof(AbstractPhysicalObject) }, null);
                if (method is null) break;
                _registerOnline = obj => method.Invoke(null, new object[] { obj });
                break;
            }
        }
        if (_registerOnline is null) return;
        try { _registerOnline(apo); }
        catch (Exception ex) { RopeSpearPlugin.Log?.LogWarning($"[RopeSpear] RainMeadow 注册跳过: {ex.Message}"); }
    }
}
