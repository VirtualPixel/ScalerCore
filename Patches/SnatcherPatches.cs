using HarmonyLib;
using ScalerCore.Handlers.EnemyVisuals;

namespace ScalerCore.Patches
{
    /// <summary>
    /// The sole height comes out of the hoof's own space, where the size is divided away, and
    /// then gets used in world meters. On a small pony every hoof was held a hand over the
    /// floor, no leg counted as standing, and it went down on its belly.
    /// </summary>
    [HarmonyPatch(typeof(BotSystemSpringPoseAnimatorWalk), nameof(BotSystemSpringPoseAnimatorWalk.FootSoleLift))]
    internal static class SnatcherSoleLiftPatch
    {
        static void Postfix(BotSystemSpringPoseAnimatorWalk __instance, ref float __result) =>
            __result *= SnatcherVisualHandler.LookRatio(__instance);
    }

    /// <summary>Rearing, kicks and punches turn the body with their own fixed amounts.</summary>
    [HarmonyPatch(typeof(EnemySnatcherSuspension), nameof(EnemySnatcherSuspension.OverrideBodyPitch))]
    internal static class SnatcherBodyPitchPatch
    {
        static void Prefix(EnemySnatcherSuspension __instance, ref float _torque) =>
            _torque *= SnatcherVisualHandler.TurnRatio(__instance);
    }
}
