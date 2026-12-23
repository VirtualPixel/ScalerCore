using UnityEngine;
using UnityEngine.Animations;

namespace ScalerCore.Handlers.EnemyVisuals
{
    /// <summary>
    /// Keeps a scaled enemy mesh standing where its body stands.
    ///
    /// A body rests on its own collider, so the bottom of that collider is the floor, whatever
    /// the mesh is doing. At full size the mesh pivot sits some distance above that floor, and
    /// scaled it has to sit that distance times the scale above it. The body does part of the
    /// job by itself: a shrunken collider settles lower and takes the mesh along, a grown one
    /// stands taller, a capped one stays put. What is left over is the lift.
    ///
    /// The floor used to be read off the lowest renderer, or off a marker on the soles, and the
    /// body's own share was not taken out. That put Trudge a meter and a half into the ground
    /// at double size and most shrunken enemies in it up to the knees.
    /// </summary>
    internal sealed class VisualGrounding
    {
        GroundingTrack _x, _y, _z;

        /// <summary>How far the body sits above the bottom of its colliders, at full size.</summary>
        internal static float BodyHeight(Transform body)
        {
            float bottom = float.MaxValue;
            foreach (var col in body.GetComponentsInChildren<Collider>())
            {
                // The player blocker shares the body but never touches the ground.
                if (col.isTrigger || !col.enabled || col.GetComponent<PhysGrabObjectCollider>() == null) continue;
                bottom = Mathf.Min(bottom, col.bounds.min.y);
            }
            return bottom < float.MaxValue ? body.position.y - bottom : 0f;
        }

        /// <summary>
        /// Where the mesh pivot belongs, asked of whatever moves the mesh and not of the mesh.
        /// Right after a spawn or a teleport the mesh is still a frame behind its body, and
        /// a height read off it then left Rugrat hanging meters up in the air.
        /// </summary>
        internal static Vector3 PivotRest(Transform mesh, Transform root)
        {
            for (Transform t = mesh; t != null && t != root; t = t.parent)
            {
                Vector3? at = null;
                if (t.TryGetComponent(out ParentConstraint pin) && pin.sourceCount > 0 && pin.GetSource(0).sourceTransform != null)
                    at = pin.GetSource(0).sourceTransform.TransformPoint(pin.GetTranslationOffset(0));
                else if (t.TryGetComponent(out SmoothConstraint smooth) && smooth.targetTransform != null)
                    at = smooth.targetTransform.position;
                else if (t.TryGetComponent(out EnemyValuableThrowerAnim rugrat))
                    at = rugrat.followTarget.position;
                else if (t.TryGetComponent(out EnemyBowtieAnim bowtie))
                    at = bowtie.followTarget.position;
                if (at.HasValue) return at.Value + (mesh.position - t.position);
            }
            return mesh.position;
        }

        internal void Apply(ScaleController ctrl, EnemyHandler.State state, float ratio)
        {
            var mesh = state.AnimTarget;
            if (mesh == null) return;

            Vector3 local = mesh.localPosition;
            local = new Vector3(_x.Rest(local.x), _y.Rest(local.y), _z.Rest(local.z));
            var parent = mesh.parent;
            Vector3 rest = parent != null ? parent.TransformPoint(local) : local;

            // Along the body's own up, so a knocked over one keeps its mesh on it.
            Transform body = ctrl._t;
            Vector3 up = body.up;
            float overBody = Vector3.Dot(rest - body.position, up);
            float bodyScale = BodyScale(ctrl).y;

            float lift = GroundingTrack.Lift(state.PivotHeight, state.BodyHeight, overBody, ratio, state.Hovers ? 1f : bodyScale);
            Vector3 target = rest + up * lift;
            Vector3 nudge = (parent != null ? parent.InverseTransformPoint(target) : target) - local;
            mesh.localPosition = new Vector3(_x.Put(nudge.x), _y.Put(nudge.y), _z.Put(nudge.z));
        }

        internal static Vector3 BodyScale(ScaleController ctrl)
        {
            Vector3 now = ctrl._t.localScale, full = ctrl.OriginalScale;
            return new Vector3(now.x / full.x, now.y / full.y, now.z / full.z);
        }

        /// <summary>
        /// Size the mesh. One that hangs under the body already gets the body's share of the
        /// scale, and giving it the whole of it again made those enemies tiny or huge.
        /// </summary>
        internal static void ScaleMesh(ScaleController ctrl, EnemyHandler.State state, float ratio)
        {
            if (state.AnimTarget == null) return;
            Vector3 scale = state.AnimOriginalScale * ratio;
            if (state.MeshInBody)
            {
                Vector3 body = BodyScale(ctrl);
                scale = new Vector3(scale.x / body.x, scale.y / body.y, scale.z / body.z);
            }
            state.AnimTarget.localScale = scale;
        }

        /// <summary>Put the mesh back where the game last had it, if our nudge is still there.</summary>
        internal void Restore(Transform? mesh)
        {
            if (mesh == null) return;
            Vector3 pos = mesh.localPosition;
            if (_x.TryRelease(pos.x, out float x)) pos.x = x;
            if (_y.TryRelease(pos.y, out float y)) pos.y = y;
            if (_z.TryRelease(pos.z, out float z)) pos.z = z;
            mesh.localPosition = pos;
        }
    }
}
