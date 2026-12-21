using Fisobs.Core;
using Fisobs.Items;
using Fisobs.Properties;
using Fisobs.Sandbox;

namespace Tuanzi.RopeSpear;

/// <summary>
/// 内容注册。第三方若只想用绳索 API、不想往游戏里加物品，完全可以不注册本类。
/// 若要做自己的绳索武器，照抄本文件换掉类型即可。
/// </summary>
public sealed class RopeSpearFisob : Fisob
{
    public static readonly AbstractPhysicalObject.AbstractObjectType RopeSpearType = new(nameof(RopeSpear), true);
    public static readonly MultiplayerUnlocks.SandboxUnlockID RopeSpearUnlock = new(nameof(RopeSpear), true);

    private static readonly RopeSpearProperties PropertiesTemplate = new();

    public RopeSpearFisob() : base(RopeSpearType)
    {
        Icon = new RopeSpearIcon();
        SandboxPerformanceCost = new SandboxPerformanceCost(0.2f, 0f);
        RegisterUnlock(RopeSpearUnlock, MultiplayerUnlocks.SandboxUnlockID.Slugcat, 0);
    }

    public override AbstractPhysicalObject Parse(World world, EntitySaveData entitySaveData, SandboxUnlock? unlock)
        => RopeSpearAbstract.FromSaveData(world, entitySaveData);

    public override ItemProperties Properties(PhysicalObject forObject) => PropertiesTemplate;
}
