using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using ScalerCore.Utilities;
using UnityEngine;

namespace ScalerCore.Handlers.EnemyVisuals
{
    /// <summary>
    /// The Snatcher (the pony). It has no colliders for legs: a suspension casts rays down and
    /// holds the body at leg height, and a walk solver then lays the legs between the hips and
    /// the floor. Both keep their lengths in world meters, read once at spawn, so a scaled one
    /// hovers, or drags its belly with its legs pulled out of their sockets.
    ///
    /// The mesh pivot already sits on the floor, so there is no grounding here.
    /// </summary>
    internal sealed class SnatcherVisualHandler : IEnemyVisualHandler
    {
        // Distances the legs are solved with. They follow the look.
        static readonly string[] WalkFields =
        {
            "legSpringMaxLag", "legSpringTeleportDistance", "maxFootLateralOffset",
            "groundSnapRayDown", "groundSnapRayPastFoot", "groundSnapMaxAdjust", "groundSnapAdjustSpeed",
            "groundSnapContactLeash", "groundSnapIdleSupportLeash", "groundSnapIdleOriginLeash",
            "groundSnapIdlePoseTolerance", "groundSnapIdleVerticalLeash",
            "footPlantHeight", "footPlantReleaseHeight", "stopRetargetLiftHeight", "stopRetargetMaxSpeed",
            "footGroundLockDistance",
        };

        static readonly string[] GaitFields =
        {
            "strideLength", "sideStepStrideLength", "sideStepLateralReach", "sideStepLeadMax", "stepLeadMax",
            "footingMinimumRadius", "footingMaximumInset", "stopSettleFootTolerance", "hoofstepSurfaceClearance",
            "walkBobAmount", "trotBobAmount", "runBobAmount", "gallopBobAmount", "gallopBobReachReserve",
            "sideStepBobAmount", "gallopBodyLowering",
            "jumpLandingHeadClearance", "jumpLandingFrontReach", "jumpLandingNearbyFootingRadius",
        };

        // Distances the body is held up with. They follow the collider, which can be capped.
        static readonly string[] SuspensionFields =
        {
            "extraDropDistance", "footingRecoverySearchDistance", "footingRecoveryDeadZone",
            "footingRecoveryFullForceShortfall",
        };

        static readonly ConditionalWeakTable<BotSystemSpringPoseAnimatorWalk, SnatcherState> _ponies = new();
        static readonly ConditionalWeakTable<EnemySnatcherSuspension, SnatcherState> _holds = new();

        /// <summary>How big this walk solver's pony looks next to a normal one.</summary>
        internal static float LookRatio(BotSystemSpringPoseAnimatorWalk walk) =>
            _ponies.TryGetValue(walk, out var pony) ? pony.Ratio : 1f;

        /// <summary>How much harder this pony's body is to turn than a normal one's.</summary>
        internal static float TurnRatio(EnemySnatcherSuspension hold) =>
            _holds.TryGetValue(hold, out var pony) ? pony.TurnRatio : 1f;

        sealed class Lengths
        {
            internal float[] Live = null!;
            internal float[] Vanilla = null!;
        }

        sealed class SnatcherState
        {
            internal BotSystemSpringPoseAnimator? Spring;
            internal BotSystemSpringPoseAnimatorWalk? Walk;
            internal EnemySnatcherSuspension? Suspension;
            internal float[]? RestDistances;
            internal float Wheelbase;
            internal readonly List<ItemHandler.ScaledField> Look = new();
            internal readonly List<ItemHandler.ScaledField> Body = new();
            internal readonly Dictionary<object, Lengths> Bones = new();
            internal float Ratio = 1f;
            internal Vector3 BodyRatio = Vector3.one;
            internal float UprightTorque;
            internal float TurnRatio = 1f;
        }

        public object? Setup(ScaleController ctrl, EnemyHandler.State state, EnemyParent ep)
        {
            var visuals = ep.GetComponentInChildren<EnemySnatcherVisuals>(true);
            if (visuals == null) return null;

            var pony = new SnatcherState
            {
                Spring     = visuals.poseAnimator,
                Walk       = visuals.walkSystem,
                Suspension = ctrl.GetComponent<EnemySnatcherSuspension>(),
            };
            Collect(pony.Look, visuals, GaitFields);
            if (pony.Walk != null)
            {
                Collect(pony.Look, pony.Walk, WalkFields);
                _ponies.Remove(pony.Walk);
                _ponies.Add(pony.Walk, pony);
            }
            if (pony.Suspension != null)
            {
                Collect(pony.Body, pony.Suspension, SuspensionFields);
                pony.UprightTorque = pony.Suspension.uprightTorque;
                _holds.Remove(pony.Suspension);
                _holds.Add(pony.Suspension, pony);
            }
            return pony;
        }

        public void OnLateUpdate(ScaleController ctrl, EnemyHandler.State state, object? visualState, float ratio)
        {
            if (state.AnimTarget != null)
                state.AnimTarget.localScale = state.AnimOriginalScale * ratio;
            if (visualState is not SnatcherState pony) return;

            Vector3 now = ctrl._t.localScale, full = ctrl.OriginalScale;
            Apply(pony, ratio, new Vector3(now.x / full.x, now.y / full.y, now.z / full.z), EnemyHandler.MassRatio(ctrl));
        }

        public void OnRestore(ScaleController ctrl, EnemyHandler.State state, object? visualState)
        {
            if (state.AnimTarget != null)
                state.AnimTarget.localScale = state.AnimOriginalScale;
            if (visualState is SnatcherState pony)
                Apply(pony, 1f, Vector3.one, 1f);
        }

        static void Apply(SnatcherState pony, float ratio, Vector3 body, float mass)
        {
            ScaleBones(pony, ratio);

            if (!Mathf.Approximately(ratio, pony.Ratio))
                Write(pony.Look, ratio);
            pony.Ratio = ratio;

            if (body == pony.BodyRatio) return;
            pony.BodyRatio = body;
            Write(pony.Body, body.y);
            ScaleSuspension(pony, body);

            // Turning force is capped at a fixed amount. A light pony never reaches the cap, so
            // it got turned all the way back every step, overshot and stood there shaking.
            pony.TurnRatio = body == Vector3.one ? 1f : mass * body.y * body.y;
            if (pony.Suspension != null) pony.Suspension.uprightTorque = pony.UprightTorque * pony.TurnRatio;
        }

        static void ScaleSuspension(SnatcherState pony, Vector3 body)
        {
            var suspension = pony.Suspension;
            if (suspension == null || suspension.restDistances == null) return;
            if (pony.RestDistances == null)
            {
                pony.RestDistances = (float[])suspension.restDistances.Clone();
                pony.Wheelbase = suspension.wheelbase;
            }
            for (int i = 0; i < pony.RestDistances.Length; i++)
                suspension.restDistances[i] = pony.RestDistances[i] * body.y;
            suspension.wheelbase = pony.Wheelbase * body.z;
        }

        static void ScaleBones(SnatcherState pony, float ratio)
        {
            if (pony.Walk != null)
            {
                foreach (var chain in pony.Walk.chains)
                {
                    if (chain?.lenBind == null || !Stretch(pony, chain, chain.lenBind, ratio)) continue;
                    // The solver keeps the sum too. Its own "not summed yet" value makes it redo it.
                    chain.bindTotalLengthCount = -1;
                }
            }
            if (pony.Spring == null) return;
            foreach (var chain in pony.Spring.limbChains.Values)
                if (chain?.lenBind != null) Stretch(pony, chain, chain.lenBind, ratio);
        }

        // The game measures a chain again when it rebuilds one, and that reading already has the
        // current size in it, so a new array is taken back to full size before it is trusted.
        static bool Stretch(SnatcherState pony, object chain, float[] live, float ratio)
        {
            bool known = pony.Bones.TryGetValue(chain, out var bones) && ReferenceEquals(bones.Live, live);
            if (known && Mathf.Approximately(ratio, pony.Ratio)) return false;
            if (!known)
            {
                bones = new Lengths { Live = live, Vanilla = (float[])live.Clone() };
                for (int i = 0; i < live.Length; i++) bones.Vanilla[i] /= pony.Ratio;
                pony.Bones[chain] = bones;
            }
            for (int i = 0; i < live.Length; i++) live[i] = bones!.Vanilla[i] * ratio;
            return true;
        }

        static void Collect(List<ItemHandler.ScaledField> into, MonoBehaviour comp, string[] names)
        {
            foreach (string name in names)
            {
                FieldInfo? field = FieldByName.Find(comp.GetType(), name);
                if (field == null || field.FieldType != typeof(float))
                {
                    Plugin.Log.LogDebug($"[SC]   Snatcher: no {comp.GetType().Name}.{name} on this build");
                    continue;
                }
                into.Add(new ItemHandler.ScaledField { comp = comp, field = field, original = (float)field.GetValue(comp) });
            }
        }

        static void Write(List<ItemHandler.ScaledField> fields, float ratio)
        {
            foreach (var f in fields)
                if (f.comp != null) f.field.SetValue(f.comp, f.original * ratio);
        }
    }
}
