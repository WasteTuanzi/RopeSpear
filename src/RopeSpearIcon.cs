using Fisobs.Core;
using UnityEngine;

namespace Tuanzi.RopeSpear;

public sealed class RopeSpearIcon : Icon
{
    public override int Data(AbstractPhysicalObject apo) => 0;
    public override Color SpriteColor(int data) => Color.white;
    public override string SpriteName(int data) => "icon_RopeSpear";
}
