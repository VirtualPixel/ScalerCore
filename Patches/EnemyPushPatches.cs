using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using ScalerCore.Handlers;
using UnityEngine;

namespace ScalerCore.Patches
{
    /// <summary>Duck, Elsa and Hidden hand in their own jump strength for a moment.</summary>
    [HarmonyPatch]
    internal static class EnemyJumpOverridePatch
    {
        static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(EnemyJump), nameof(EnemyJump.GapJumpOverride));
            yield return AccessTools.Method(typeof(EnemyJump), nameof(EnemyJump.StuckJumpOverride));
            yield return AccessTools.Method(typeof(EnemyJump), nameof(EnemyJump.SurfaceJumpOverride));
        }

        static void Prefix(EnemyJump __instance, ref float __1, ref float __2)
        {
            Enemy enemy = __instance.enemy;
            if (enemy == null || !enemy.HasRigidbody) return;
            float ratio = EnemyHandler.MassRatio(enemy.Rigidbody.GetComponent<ScaleController>());
            __1 *= ratio;
            __2 *= ratio;
        }
    }

    /// <summary>
    /// Hops, lunges and bites that push the body with a number written into the code. The push
    /// follows the weight, so the leap is as long as it always was at any size.
    /// </summary>
    [HarmonyPatch]
    internal static class EnemyPushPatch
    {
        static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(EnemyTumbler), nameof(EnemyTumbler.StateTumble));
            yield return AccessTools.Method(typeof(EnemyTumbler), nameof(EnemyTumbler.HopLogic));
            yield return AccessTools.Method(typeof(EnemyTick), nameof(EnemyTick.StateTumble));
            yield return AccessTools.Method(typeof(EnemyHeadGrabber), nameof(EnemyHeadGrabber.StateGrabHead));
            yield return AccessTools.Method(typeof(EnemyHeadGrabberAnim), nameof(EnemyHeadGrabberAnim.EventAttackSwipe));
            yield return AccessTools.Method(typeof(EnemyHeadGrabberAnim), nameof(EnemyHeadGrabberAnim.EventDropkickStart));
            yield return AccessTools.Method(typeof(EnemyHeadGrabberAnim), nameof(EnemyHeadGrabberAnim.EventDropkickHit));
            yield return AccessTools.Method(typeof(EnemyHeadGrabberAnim), nameof(EnemyHeadGrabberAnim.EventReleaseHeadEnd));
            yield return AccessTools.Method(typeof(EnemyHeadAnimationSystem), nameof(EnemyHeadAnimationSystem.PlayChaseBiteImpact));
            yield return AccessTools.Method(typeof(EnemyHeadAnimationSystem), nameof(EnemyHeadAnimationSystem.IdleBiteImpact));
            yield return AccessTools.Method(typeof(EnemyHeadAnimationSystem), nameof(EnemyHeadAnimationSystem.IdleBiteDone));
        }

        static void Push(Rigidbody body, Vector3 force, ForceMode mode) =>
            body.AddForce(force * EnemyHandler.MassRatio(body.GetComponent<ScaleController>()), mode);

        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var vanilla = AccessTools.Method(typeof(Rigidbody), nameof(Rigidbody.AddForce), new[] { typeof(Vector3), typeof(ForceMode) });
            var ours = AccessTools.Method(typeof(EnemyPushPatch), nameof(Push));
            int swapped = 0;
            foreach (var code in instructions)
            {
                if (code.Calls(vanilla))
                {
                    code.opcode = OpCodes.Call;
                    code.operand = ours;
                    swapped++;
                }
                yield return code;
            }
            if (swapped == 0)
                Plugin.Log.LogWarning($"[SC] no push found in {original.DeclaringType?.Name}.{original.Name}, scaled ones leap by weight");
        }
    }
}
