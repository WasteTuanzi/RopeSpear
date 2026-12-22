using System.Globalization;
using Fisobs.Core;

namespace Tuanzi.RopeSpear;

/// <summary>绳索状态是运行时状态，不写进存档；这里只按基类约定保存插墙周期。</summary>
public class RopeSpearAbstract : AbstractSpear
{
    public RopeSpearAbstract(World world, WorldCoordinate pos, EntityID id)
        : base(world, null, pos, id, false)
    {
        type = RopeSpearFisob.RopeSpearType;
    }

    public override void Realize()
    {
        realizedObject ??= new StandardRopeSpear(this, world);
        base.Realize();
    }

    public override string ToString()
    {
        var customData = string.Format(CultureInfo.InvariantCulture, "{0}", stuckInWallCycles);
        return EntitySaveData.CreateFrom(this, customData).ToString(this);
    }

    public static RopeSpearAbstract FromSaveData(World world, EntitySaveData entitySaveData)
    {
        var apo = new RopeSpearAbstract(world, entitySaveData.Pos, entitySaveData.ID);
        var data = entitySaveData.CustomData.Split(';');
        if (data.Length > 0 && int.TryParse(data[0], NumberStyles.Any, CultureInfo.InvariantCulture, out var cycles))
            apo.stuckInWallCycles = cycles;

        if (entitySaveData.UnrecognizedAttributeCount > 0)
        {
            apo.unrecognizedAttributes = new string[entitySaveData.UnrecognizedAttributeCount];
            for (var i = 0; i < entitySaveData.UnrecognizedAttributeCount; i++)
                apo.unrecognizedAttributes[i] = entitySaveData.UnrecognizedAttribute(i);
        }
        return apo;
    }
}
