using System;
using System.Security.Permissions;
using UnityEngine;

#pragma warning disable CS0618
[assembly: SecurityPermission(SecurityAction.RequestMinimum, SkipVerification = true)]
#pragma warning restore CS0618

namespace Tuanzi.RopeSpear;

internal static class Extras
{
    private static bool initialized;

    internal static On.RainWorld.hook_OnModsInit WrapInit(Action<RainWorld> initialize)
    {
        return (orig, self) =>
        {
            orig(self);
            if (initialized) return;
            try
            {
                initialized = true;
                initialize(self);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }
        };
    }
}
