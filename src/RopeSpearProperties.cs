using Fisobs.Properties;

namespace Tuanzi.RopeSpear;

public sealed class RopeSpearProperties : ItemProperties
{
    public override void Throwable(Player player, ref bool throwable) => throwable = true;
    public override void LethalWeapon(Scavenger scav, ref bool isLethal) => isLethal = true;
    public override void ScavCollectScore(Scavenger scav, ref int score) => score = 6;
    public override void ScavWeaponPickupScore(Scavenger scav, ref int score) => score = 8;
    public override void ScavWeaponUseScore(Scavenger scav, ref int score) => score = 8;
}
