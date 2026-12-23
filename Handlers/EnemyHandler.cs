using ScalerCore.Utilities;
using System.Collections.Generic;
using UnityEngine;

namespace ScalerCore.Handlers
{
    /// <summary>
    /// Enemy-specific scaling logic.
    /// All enemy-specific fields live in EnemyHandler.State, stored on ctrl.HandlerState.
    /// State is created ONCE in Setup and NEVER cleared or recreated.
    /// </summary>
    internal class EnemyHandler : IScaleHandler
    {

        /// <summary>
        /// Holds all enemy-specific component references and saved originals.
        /// Created once in Setup, stored on ScaleController.HandlerState, never cleared.
        /// </summary>
        internal sealed class State
        {
            // Components
            internal EnemyRigidbody EnemyRb = null!;
            internal EnemyNavMeshAgent? NavAgent;

            // Visual
            internal Transform? AnimTarget;
            // The mesh hangs somewhere under the body, so the body's scale is already in it.
            internal bool MeshInBody;
            // Held up by its follow target instead of standing, so its body doesn't settle.
            internal bool Hovers;
            // Body above the bottom of its colliders, at full size.
            internal float BodyHeight;
            // Mesh pivot above the bottom of the colliders, at full size.
            internal float PivotHeight;
            // The visual handler has run since the last restore.
            internal bool VisualsScaled;
            // What a grown one meets the level with, null while it isn't grown.
            internal EnemyLevelBody? LevelBody;
            internal bool? WantsLevelBody;
            internal Vector3 AnimOriginalScale;
            internal Vector3 AnimOriginalLocalPos;
            internal EnemyBombThrowerHead? BtHead;
            internal Vector3 BtHeadOriginalScale;

            // Rigidbody original local position (for mesh Y compensation)
            internal Vector3 RbOriginalLocalPos;

            // Vision origin held at its vanilla offset from the body while grown.
            internal Transform? VisionTransform;
            internal Vector3 VisionLocalOffset;
            // Where the eye sat at setup, where the animation has it now, and where we left it.
            internal Vector3 EyeStart, EyeAnimated, EyeHeld;

            // Saved originals
            internal float OriginalDefaultSpeed;
            internal float OriginalAgentRadius;
            internal float OriginalSpeedChase;
            internal float OriginalSpeedIdle;
            internal float OriginalRotSpeedChase;
            internal float OriginalRotSpeedIdle;
            internal float OriginalCustomGravity;
            internal GrabForce? OriginalGrabForce;

            // Attack/reach decision distances scaled with the body (see ReachFields)
            internal List<ItemHandler.ScaledField>? ScaledReachFields;
            // Reach-envelope marker transforms scaled with the body (see ReachAreaFields)
            internal Transform[]? ReachAreaTransforms;
            internal Vector3[]? ReachAreaOriginalScales;
            internal GrabForce? MiniGrabForce;

            // Tracking
            internal bool OriginalsCaptured;

            // Per-enemy visual scaling strategy
            internal IEnemyVisualHandler? VisualHandler;
            internal object? VisualState;
        }

        /// <summary>
        /// Find the visual root (AnimTarget), cache NavMeshAgent, EnemyRigidbody, and BombThrowerHead.
        /// Called from ScaleController.Start() via the handler interface.
        /// Creates the State once and stores it on ctrl.HandlerState.
        /// </summary>
        public void Setup(ScaleController ctrl)
        {
            var ep = ctrl.GetComponentInParent<EnemyParent>();
            if (ep == null) return;

            var state = new State();

            // Find the visual root: the GO with the most renderers that has an
            // Animator (or BotSystemSpringPoseAnimator) and is NOT on the EnemyRigidbody GO.
            // Walk up to the highest ancestor under EnemyParent that covers more renderers
            // (catches siblings like Cleanup's separate body mesh).
            Transform? bestVisual = null;
            int bestRenderers = 0;

            void CheckVisualGO(GameObject go)
            {
                if (go.GetComponent<EnemyRigidbody>() != null) return;
                if (go.GetComponentInChildren<Renderer>() == null) return;
                // Skip IK look-at targets (Animator with no controller)
                var anim = go.GetComponent<Animator>();
                if (anim != null && anim.runtimeAnimatorController == null) return;
                int renderers = go.GetComponentsInChildren<Renderer>().Length;
                if (renderers > bestRenderers) { bestRenderers = renderers; bestVisual = go.transform; }
            }

            foreach (var anim in ep.GetComponentsInChildren<Animator>())
                CheckVisualGO(anim.gameObject);
            foreach (var bssa in ep.GetComponentsInChildren<BotSystemSpringPoseAnimator>())
                CheckVisualGO(bssa.gameObject);

            // Walk up: if parent covers more renderers (sibling meshes), adopt it.
            // Stop at EnemyParent, if parent has sibling Animator GOs (independent rigs),
            // or if a sibling has EnemyRigidbody (scaling the parent would cascade to the
            // physics body, causing double-scaling, HeartHugger, Shadow/Loom hit this).
            while (bestVisual != null
                   && bestVisual.parent != null
                   && bestVisual.parent != ep.transform
                   && bestVisual.parent != ctrl._t)
            {
                int current = bestVisual.GetComponentsInChildren<Renderer>().Length;
                int parent  = bestVisual.parent.GetComponentsInChildren<Renderer>().Length;
                if (parent <= current) break;
                bool stopWalkUp = false;
                foreach (Transform sib in bestVisual.parent)
                {
                    if (sib == bestVisual) continue;
                    var a = sib.GetComponent<Animator>();
                    if (a != null && a.runtimeAnimatorController != null) { stopWalkUp = true; break; }
                    if (sib.GetComponent<EnemyRigidbody>() != null) { stopWalkUp = true; break; }
                }
                if (stopWalkUp) break;
                bestVisual = bestVisual.parent;
            }

            // Fallback: direct children with renderers (spring-animated enemies with no Animator)
            if (bestVisual == null)
            {
                foreach (Transform child in ep.transform)
                {
                    if (child == ctrl._t) continue;
                    if (child.GetComponent<EnemyRigidbody>() != null) continue;
                    if (child.GetComponent<Rigidbody>() != null) continue;
                    int r = child.GetComponentsInChildren<Renderer>().Length;
                    if (r > bestRenderers) { bestRenderers = r; bestVisual = child; }
                }
            }

            // Never a container with the body in it: the body has its own scale, and Tick got
            // both. Go down to the biggest branch beside it, or into the body if that is where
            // the mesh is.
            while (bestVisual != null && ctrl._t.IsChildOf(bestVisual))
            {
                Transform? branch = null;
                int most = 0;
                foreach (Transform child in bestVisual)
                {
                    int r = child.GetComponentsInChildren<Renderer>().Length;
                    if (r > most) { most = r; branch = child; }
                }
                bestVisual = branch;
            }

            if (bestVisual != null)
            {
                state.AnimTarget           = bestVisual;
                state.AnimOriginalScale    = state.AnimTarget.localScale;
                state.AnimOriginalLocalPos = state.AnimTarget.localPosition;
            }
            state.MeshInBody = state.AnimTarget != null && state.AnimTarget.IsChildOf(ctrl._t);
            state.BodyHeight = EnemyVisuals.VisualGrounding.BodyHeight(ctrl._t);
            if (state.AnimTarget != null)
                state.PivotHeight = state.BodyHeight + Vector3.Dot(
                    EnemyVisuals.VisualGrounding.PivotRest(state.AnimTarget, ep.transform) - ctrl._t.position, ctrl._t.up);
            state.NavAgent  = ep.GetComponentInChildren<EnemyNavMeshAgent>();
            state.EnemyRb   = ctrl.GetComponent<EnemyRigidbody>();
            state.Hovers    = !state.EnemyRb.gravity;

            // BombThrower: track the throwable head (has its own Rigidbody).
            var headComp = ep.GetComponentInChildren<EnemyBombThrowerHead>(includeInactive: true);
            if (headComp != null)
            {
                state.BtHead = headComp;
                state.BtHeadOriginalScale = headComp.transform.localScale;
            }

            // PhysGrabObject is on the same GO for enemies.
            ctrl._physGrabObject = ctrl.GetComponent<PhysGrabObject>();

            state.RbOriginalLocalPos = ctrl._t.localPosition;

            // Keep a grown enemy's vision origin at its vanilla offset from the body, so a
            // tall enemy whose mesh head clips the ceiling can still see out (the vision
            // raycasts/overlap test all start at VisionTransform.position).
            var vision = ep.GetComponentInChildren<EnemyVision>();
            if (vision != null && vision.VisionTransform != null)
            {
                state.VisionTransform = vision.VisionTransform;
                state.EyeStart = state.EyeAnimated = state.EyeHeld = vision.VisionTransform.localPosition;
                state.VisionLocalOffset =
                    Quaternion.Inverse(ctrl._t.rotation) * (vision.VisionTransform.position - ctrl._t.position);
            }

            // Resolve per-enemy visual handler by internal name.
            string enemyName = EnemyVisualRegistry.ExtractEnemyName(ep);
            state.VisualHandler = EnemyVisualRegistry.Resolve(enemyName);
            state.VisualState = state.VisualHandler.Setup(ctrl, state, ep);
            Plugin.Log.LogDebug($"[SC]   visualHandler={state.VisualHandler.GetType().Name} for '{enemyName}'");

            ctrl.HandlerState = state;
        }

        /// <summary>
        /// NavMesh speed/radius + grab force + follow force scaling at shrink time.
        /// </summary>
        // Enemy AI measures "close enough to attack" against fixed distances while
        // the body scales, so a grown Loom's huge collider keeps players outside
        // its vanilla 3m reach check (it can never attack) and a shrunk one slaps
        // at distances its tiny arms don't cover. These are the per-enemy decision
        // fields worth scaling; checked against the decompile per game update.
        static readonly string[] ReachFields =
        {
            "handMoveDistance", "slapDistance",   // EnemyShadow (Loom)
            // EnemySnatcher
            "frontPunchRange", "backKickSenseDistance", "backKickApproachDistance", "tongueAttackRange",
            "chasePlayerDistance", "defensiveAttackRange", "jumpLandHurtRadius",
            "frontPunchHoofRadius", "backKickHoofRadius",
        };

        // Jump pushes are fixed amounts too, so a boss hopped lower than a normal one and got
        // stuck on stairs, and a small one shot up to the ceiling.
        static readonly string[] JumpFields =
        {
            nameof(EnemyJump.surfaceJumpForceUp), nameof(EnemyJump.surfaceJumpForceSide),
            nameof(EnemyJump.stuckJumpForceUp), nameof(EnemyJump.stuckJumpForceSide),
            nameof(EnemyJump.gapJumpForceUp), nameof(EnemyJump.gapJumpForceForward),
        };

        static float ScaledMass(ScaleController ctrl) =>
            Mathf.Clamp(ctrl._originalMass * ctrl._options.Factor, 0.5f, ctrl._options.MassCap);

        /// <summary>How heavy it is now next to its normal self, 1 when it is not scaled.</summary>
        internal static float MassRatio(ScaleController? ctrl)
        {
            if (ctrl == null || !ctrl.IsScaled || ctrl._options.PreserveMass || ctrl._originalMass <= 0f) return 1f;
            return ScaledMass(ctrl) / ctrl._originalMass;
        }

        static void ScaleReachFields(ScaleController ctrl, State state)
        {
            if (state.ScaledReachFields != null) return;   // rescale: keep first originals
            var root = ctrl.GetComponentInParent<EnemyParent>();
            if (root == null) return;
            var scaled = new List<ItemHandler.ScaledField>();
            foreach (var mb in root.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (mb == null) continue;
                var type = mb.GetType();
                bool jump = mb is EnemyJump;
                float f = jump ? MassRatio(ctrl) : ctrl._options.Factor;
                foreach (var name in jump ? JumpFields : ReachFields)
                {
                    var fi = type.GetField(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                    if (fi == null || fi.FieldType != typeof(float)) continue;
                    float orig = (float)fi.GetValue(mb);
                    scaled.Add(new ItemHandler.ScaledField { comp = mb, field = fi, original = orig });
                    fi.SetValue(mb, orig * f);
                    Plugin.Log.LogDebug($"[SC]   reachField {type.Name}.{name} {orig:F2} -> {orig * f:F2}");
                }
            }
            if (scaled.Count > 0) state.ScaledReachFields = scaled;
        }

        // Reach ENVELOPES, not distances: EnemyShadow clamps its wrists to a box
        // built from a marker transform's localScale (UpdateHandPositionTo), and
        // localScale never inherits an ancestor scale. Without scaling these, a
        // grown Loom's hands stay penned in the vanilla envelope, so they can
        // never get within HandsInPositionToSlap's tolerance of a player that
        // the scaled handMoveDistance told her to attack, she reaches and reaches
        // and the slap never fires.
        static readonly string[] ReachAreaFields =
        {
            "handArea", "handAreaUnder", "handAreaUnderSlapReady",   // EnemyShadow (Loom)
        };

        static void ScaleReachAreas(ScaleController ctrl, State state)
        {
            if (state.ReachAreaTransforms != null) return;   // rescale: keep first originals
            var root = ctrl.GetComponentInParent<EnemyParent>();
            if (root == null) return;
            float f = ctrl._options.Factor;
            var areas = new List<Transform>();
            var originals = new List<Vector3>();
            foreach (var mb in root.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (mb == null) continue;
                var type = mb.GetType();
                foreach (var name in ReachAreaFields)
                {
                    var fi = type.GetField(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                    if (fi == null || fi.FieldType != typeof(Transform)) continue;
                    var t = fi.GetValue(mb) as Transform;
                    if (t == null) continue;
                    areas.Add(t);
                    originals.Add(t.localScale);
                    t.localScale = t.localScale * f;
                    Plugin.Log.LogDebug($"[SC]   reachArea {type.Name}.{name} {originals[originals.Count - 1]} -> {t.localScale}");
                }
            }
            if (areas.Count > 0)
            {
                state.ReachAreaTransforms = areas.ToArray();
                state.ReachAreaOriginalScales = originals.ToArray();
            }
        }

        public void OnScale(ScaleController ctrl)
        {
            var state = (State?)ctrl.HandlerState;
            if (state == null) return;

            ScaleReachFields(ctrl, state);
            ScaleReachAreas(ctrl, state);

            if (state.NavAgent != null)
            {
                state.OriginalDefaultSpeed = state.NavAgent.DefaultSpeed;
                state.NavAgent.DefaultSpeed = state.OriginalDefaultSpeed * ctrl._options.SpeedFactor;
                var agent = state.NavAgent.Agent;
                if (agent != null)
                {
                    agent.speed  *= ctrl._options.SpeedFactor;
                    state.OriginalAgentRadius = agent.radius;
                    // Nav factor: the pathing footprint can be held narrower than the
                    // body (EnemyNavRadiusFactorCap) so a wide enemy still fits doorways;
                    // otherwise it tracks the physical/width factor.
                    agent.radius *= ctrl.NavRadiusFactor;
                    Plugin.Log.LogDebug($"[SC]   navSpeed {state.OriginalDefaultSpeed:F2} → {state.NavAgent.DefaultSpeed:F2}  radius {state.OriginalAgentRadius:F2} → {agent.radius:F2}");
                }
            }

            if (state.EnemyRb != null)
            {
                // Scale grab force proportionally. Tiny enemies are easy to grab,
                // giant enemies are harder. Factor < 1 reduces, factor > 1 increases.
                state.OriginalGrabForce = state.EnemyRb.grabForceNeeded;
                state.MiniGrabForce = ScriptableObject.CreateInstance<GrabForce>();
                float origAmount = state.OriginalGrabForce != null ? state.OriginalGrabForce.amount : 0f;
                state.MiniGrabForce.amount = origAmount * ctrl._options.Factor;
                state.EnemyRb.grabForceNeeded = state.MiniGrabForce;

                // Scale PhysFollowPosition/Rotation speeds proportionally to size.
                state.OriginalSpeedChase    = state.EnemyRb.positionSpeedChase;
                state.OriginalSpeedIdle     = state.EnemyRb.positionSpeedIdle;
                state.OriginalRotSpeedChase = state.EnemyRb.rotationSpeedChase;
                state.OriginalRotSpeedIdle  = state.EnemyRb.rotationSpeedIdle;
                float ff = ctrl._options.Factor * ctrl._options.Factor;
                // A grown one gets the push its weight asks for. More than that and it overshoots
                // and shakes.
                float push = ctrl._options.Factor > 1f ? MassRatio(ctrl) : ff;
                state.EnemyRb.positionSpeedChase = state.OriginalSpeedChase * push;
                state.EnemyRb.positionSpeedIdle  = state.OriginalSpeedIdle  * push;
                state.EnemyRb.rotationSpeedChase = state.OriginalRotSpeedChase * ff;
                state.EnemyRb.rotationSpeedIdle  = state.OriginalRotSpeedIdle  * ff;

                // A plain force, so a light one was slammed down and a heavy one floated.
                state.OriginalCustomGravity = state.EnemyRb.customGravity;
                state.EnemyRb.customGravity = state.OriginalCustomGravity * MassRatio(ctrl);

                Plugin.Log.LogDebug($"[SC]   grabForce {origAmount:F2} → {state.MiniGrabForce.amount:F2}");
                Plugin.Log.LogDebug($"[SC]   posSpeedChase {state.OriginalSpeedChase:F2} → {state.EnemyRb.positionSpeedChase:F2}  posSpeedIdle {state.OriginalSpeedIdle:F2} → {state.EnemyRb.positionSpeedIdle:F2}");
            }

            state.OriginalsCaptured = true;
        }

        /// <summary>
        /// NavMesh restore + grab force + follow force restore at expand time.
        /// When isBonk is true, also Warps the agent to its current position.
        /// </summary>
        public void OnRestore(ScaleController ctrl, bool isBonk)
        {
            var state = (State?)ctrl.HandlerState;
            if (state == null) return;

            ItemHandler.OnRestoreFields(state.ScaledReachFields);
            state.ScaledReachFields = null;

            if (state.ReachAreaTransforms != null)
            {
                for (int i = 0; i < state.ReachAreaTransforms.Length; i++)
                {
                    var t = state.ReachAreaTransforms[i];
                    if (t != null) t.localScale = state.ReachAreaOriginalScales![i];
                }
                state.ReachAreaTransforms = null;
                state.ReachAreaOriginalScales = null;
            }

            if (state.NavAgent != null)
            {
                var agentBefore = state.NavAgent.Agent;
                Plugin.Log.LogDebug($"[SC]   EXPAND{(isBonk ? "(bonk)" : "")} navSpeed {(agentBefore != null ? agentBefore.speed.ToString("F2") : "N/A")} → {state.OriginalDefaultSpeed:F2}  radius {(agentBefore != null ? agentBefore.radius.ToString("F2") : "N/A")} → {state.OriginalAgentRadius:F2}");
                state.NavAgent.DefaultSpeed = state.OriginalDefaultSpeed;
                var agent = state.NavAgent.Agent;
                if (agent != null)
                {
                    agent.speed      = state.OriginalDefaultSpeed;
                    agent.radius     = state.OriginalAgentRadius;
                    if (isBonk && agent.isOnNavMesh)
                        agent.Warp(agent.nextPosition);
                }
            }

            if (state.EnemyRb != null)
            {
                Plugin.Log.LogDebug($"[SC]   EXPAND{(isBonk ? "(bonk)" : "")} posSpeedChase {state.EnemyRb.positionSpeedChase:F2} → {state.OriginalSpeedChase:F2}  posSpeedIdle {state.EnemyRb.positionSpeedIdle:F2} → {state.OriginalSpeedIdle:F2}");
                if (state.OriginalGrabForce != null) state.EnemyRb.grabForceNeeded = state.OriginalGrabForce;
                if (state.MiniGrabForce != null) { Object.Destroy(state.MiniGrabForce); state.MiniGrabForce = null; }
                state.EnemyRb.positionSpeedChase = state.OriginalSpeedChase;
                state.EnemyRb.positionSpeedIdle  = state.OriginalSpeedIdle;
                state.EnemyRb.rotationSpeedChase = state.OriginalRotSpeedChase;
                state.EnemyRb.rotationSpeedIdle  = state.OriginalRotSpeedIdle;
                state.EnemyRb.customGravity      = state.OriginalCustomGravity;
            }

            // Visual handler restore, only after the transition animation completes.
            // During _transitioning, OnLateUpdate still runs and manages the visual.
            // Calling OnRestore mid-transition would reset localPosition and flicker.
            // Exception: bonk is instant, restore immediately so the mesh doesn't
            // stay stuck at shrunken scale (especially with HandlerOwnsScale).
            if (isBonk || !ctrl._transitioning)
                RestoreVisuals(ctrl, state);
        }

        // Elsa's eye goes up a meter and a half when she turns big, so what the animation adds
        // counts on top of where it started.
        static void HoldEye(ScaleController ctrl, State state, Transform eye)
        {
            if (eye.localPosition != state.EyeHeld) state.EyeAnimated = eye.localPosition;
            Quaternion turn = eye.parent != null ? eye.parent.rotation : Quaternion.identity;
            eye.position = ctrl._t.position + ctrl._t.rotation * state.VisionLocalOffset
                         + turn * (state.EyeAnimated - state.EyeStart);
            state.EyeHeld = eye.localPosition;
        }

        static void RestoreVisuals(ScaleController ctrl, State state)
        {
            if (state.VisionTransform != null && state.VisionTransform.localPosition == state.EyeHeld)
                state.VisionTransform.localPosition = state.EyeHeld = state.EyeAnimated;
            state.VisualsScaled = false;
            state.LevelBody?.Remove();
            state.LevelBody = null;
            state.VisualHandler?.OnRestore(ctrl, state, state.VisualState);
        }

        /// <summary>
        /// Per-frame mass enforcement + grab boost for shrunken enemies.
        /// Called from Update() on host when IsScaled.
        /// </summary>
        public void OnUpdate(ScaleController ctrl)
        {
            // Game code overrides rb.mass (EnemyRigidbody.stunMassOverride, etc.).
            // Re-enforce our target mass every frame while shrunken.
            if (ctrl._rb != null && !ctrl._options.PreserveMass)
            {
                float wanted = ScaledMass(ctrl);
                if (Mathf.Abs(ctrl._rb.mass - wanted) > 0.001f)
                    ctrl._rb.mass = wanted;
            }

            // Boost grab spring while held so it overcomes follow forces on shrunken enemies.
            if (ctrl._options.Factor < 1f
                && ctrl._physGrabObject != null
                && ctrl._physGrabObject.playerGrabbing.Count > 0)
                ctrl._physGrabObject.OverrideMinGrabStrength(5f, 0.1f);
        }

        /// <summary>
        /// Delegate visual scaling to per-enemy visual handler each LateUpdate.
        /// </summary>
        public void OnLateUpdate(ScaleController ctrl)
        {
            var state = (State?)ctrl.HandlerState;
            if (state == null) return;
            if (ctrl.OriginalScale.x == 0f) return;
            if (!ctrl.IsScaled && !ctrl._transitioning)
            {
                // The way back to full size just ended. The last step lands on the target
                // without another pass here, so without this it stayed a percent off for good.
                if (state.VisualsScaled) RestoreVisuals(ctrl, state);
                return;
            }
            state.VisualsScaled = true;
            // Use _animScale for ratio, it tracks intended scale even when
            // HandlerOwnsScale is true and _t.localScale isn't being updated.
            float ratio = ctrl._animScale.x / ctrl.OriginalScale.x;

            if (ctrl._options.Factor > 1f && (state.WantsLevelBody ??= EnemyLevelBody.Suits(state.EnemyRb.enemy)))
            {
                state.LevelBody ??= new EnemyLevelBody(ctrl, state);
                state.LevelBody.Sync(ctrl);
            }

            if (state.VisualHandler != null)
                state.VisualHandler.OnLateUpdate(ctrl, state, state.VisualState, ratio);

            // Hold the vision origin at its vanilla position when grown (so the eye point
            // doesn't ride up into a ceiling). Grow-only; shrinking leaves it alone.
            if (state.VisionTransform != null && ctrl._options.Factor > 1f)
                HoldEye(ctrl, state, state.VisionTransform);
        }

        /// <summary>
        /// Delegate visual restore to per-enemy visual handler on destroy.
        /// </summary>
        public void OnDestroy(ScaleController ctrl)
        {
            var state = (State?)ctrl.HandlerState;
            if (state == null) return;

            RestoreVisuals(ctrl, state);
        }
    }
}
