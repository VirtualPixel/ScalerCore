using HarmonyLib;
using ScalerCore.Handlers.EnemyVisuals;
using UnityEngine;

namespace ScalerCore.Patches
{
    /// <summary>
    /// "Does it fit here?" for a grown enemy. Walls only meet its normal size, so that is the
    /// size that has to fit. Only the parts walls can touch count: grown wide but not tall, the
    /// one that stops players reaches into the floor, and a mad Elsa never found room to change.
    /// </summary>
    [HarmonyPatch(typeof(SemiFunc), nameof(SemiFunc.EnemyPhysObjectBoundingBoxCheck))]
    internal static class EnemyRoomCheckPatch
    {
        static bool Prefix(Vector3 _currentPosition, Vector3 _checkPosition, Rigidbody _rigidbody,
            bool _checkDefault, float _boundsScale, ref bool __result)
        {
            var ctrl = _rigidbody.GetComponent<ScaleController>();
            if (ctrl == null || !ctrl.IsScaled || ctrl._options.Factor <= 1f) return true;

            Bounds bounds = default;
            foreach (var part in _rigidbody.GetComponentsInChildren<Collider>())
            {
                if (part.isTrigger || !part.enabled || part.GetComponent<PhysGrabObjectCollider>() == null) continue;
                if (bounds.size == Vector3.zero) bounds = part.bounds;
                else bounds.Encapsulate(part.bounds);
            }
            if (bounds.size == Vector3.zero) return true;

            Vector3 at = _rigidbody.transform.position, scale = VisualGrounding.BodyScale(ctrl);
            float side = Mathf.Max(scale.x, scale.z), floor = bounds.min.y;
            Vector3 size = new(bounds.size.x / side, bounds.size.y / scale.y, bounds.size.z / side);
            Vector3 center = new(at.x + (bounds.center.x - at.x) / side, floor + size.y / 2f, at.z + (bounds.center.z - at.z) / side);

            int mask = SemiFunc.LayerMaskGetPhysGrabObject();
            if (_checkDefault) mask |= LayerMask.GetMask("Default");
            __result = false;
            foreach (var hit in Physics.OverlapBox(center + _checkPosition - _currentPosition, size * (_boundsScale / 2f), Quaternion.identity, mask))
                if (hit.GetComponentInParent<Rigidbody>() != _rigidbody) { __result = true; break; }
            return false;
        }
    }
}
