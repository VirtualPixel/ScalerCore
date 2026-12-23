using System.Collections.Generic;
using ScalerCore.Handlers.EnemyVisuals;
using UnityEngine;

namespace ScalerCore.Handlers
{
    /// <summary>
    /// A grown enemy meets the level with a body of its normal size, so it fits every door and
    /// room it fit before. Players, items and everything else still meet the big one.
    /// </summary>
    internal sealed class EnemyLevelBody
    {
        sealed class Part
        {
            internal Collider Big = null!, Core = null!;
            internal LayerMask BigExcluded;
        }

        readonly Transform _body;
        readonly EnemyRigidbody _enemyRb;
        readonly Transform _holder;
        // The point both bodies share, in the body's own space: the bottom of the colliders,
        // or the middle for one that floats.
        readonly float _anchor;
        readonly List<Part> _parts = new();
        // Doors too: an open one leaves less room than its frame, and the Clown jammed his arms in it.
        readonly int _level = LayerMask.GetMask("Default", "PhysGrabObjectHinge");
        Vector3 _scale;
        bool _split;

        /// <summary>
        /// Tumbler gets around by throwing himself and Animal by bouncing off things. Both get
        /// through doors big, and lose their footing on a second body.
        /// </summary>
        internal static bool Suits(Enemy enemy) =>
            enemy.GetComponent<EnemyTumbler>() == null && enemy.GetComponent<EnemyAnimal>() == null;

        internal EnemyLevelBody(ScaleController ctrl, EnemyHandler.State state)
        {
            _body = ctrl._t;
            _enemyRb = state.EnemyRb;
            _anchor = state.Hovers ? 0f : -state.BodyHeight / ctrl.OriginalScale.y;
            _holder = new GameObject("Level Body").transform;
            _holder.SetParent(_body, false);
            // Switched off ones too, that's where Elsa keeps her mad body.
            foreach (var big in _body.GetComponentsInChildren<Collider>(true))
            {
                if (big.isTrigger || big.GetComponent<PhysGrabObjectCollider>() == null) continue;
                var core = Copy(big);
                if (core == null) continue;
                core.sharedMaterial = big.sharedMaterial;
                core.excludeLayers = ~_level;
                core.enabled = false;
                _parts.Add(new Part { Big = big, Core = core, BigExcluded = big.excludeLayers });
            }
        }

        /// <summary>Follow the body's size, and lie on the big one while knocked over or held.</summary>
        internal void Sync(ScaleController ctrl)
        {
            Vector3 scale = VisualGrounding.BodyScale(ctrl);
            if (scale != _scale)
            {
                _scale = scale;
                _holder.localScale = new Vector3(1f / scale.x, 1f / scale.y, 1f / scale.z);
                _holder.localPosition = new Vector3(0f, _anchor * (1f - 1f / scale.y), 0f);
            }

            bool limp = _enemyRb.grabbed || _enemyRb.enemy.IsStunned();
            // Getting the big body back inside a wall would fire it across the room.
            bool split = !limp || (_split && !HasRoom());
            foreach (var part in _parts)
            {
                if (part.Big == null) { part.Core.enabled = false; continue; }
                Follow(part);
                part.Core.enabled = split && part.Big.enabled && part.Big.gameObject.activeInHierarchy;
                if (split != _split)
                    part.Big.excludeLayers = split ? part.BigExcluded | _level : part.BigExcluded;
            }
            _split = split;
        }

        internal void Remove()
        {
            foreach (var part in _parts)
                if (part.Big != null) part.Big.excludeLayers = part.BigExcluded;
            if (_holder != null) Object.Destroy(_holder.gameObject);
        }

        bool HasRoom()
        {
            foreach (var part in _parts)
            {
                if (part.Big == null || !part.Big.enabled || !part.Big.gameObject.activeInHierarchy) continue;
                Bounds b = part.Big.bounds;
                // The floor it stands on doesn't count.
                Vector3 lift = Vector3.up * (b.extents.y * 0.15f);
                if (Physics.CheckBox(b.center + lift, b.extents * 0.85f, Quaternion.identity, _level, QueryTriggerInteraction.Ignore)) return false;
            }
            return true;
        }

        void Follow(Part part)
        {
            Transform big = part.Big.transform, core = part.Core.transform;
            Vector3 at = Vector3.zero, scale = Vector3.one;
            Quaternion turn = Quaternion.identity;
            for (Transform t = big; t != null && t != _body; t = t.parent)
            {
                at = t.localPosition + t.localRotation * Vector3.Scale(t.localScale, at);
                turn = t.localRotation * turn;
                scale = Vector3.Scale(t.localScale, scale);
            }
            // Writing a pose wakes the physics up, so only when it moved.
            if (core.localPosition != at || core.localRotation != turn) core.SetLocalPositionAndRotation(at, turn);
            if (core.localScale != scale) core.localScale = scale;
        }

        Collider? Copy(Collider big)
        {
            var go = new GameObject(big.name) { layer = big.gameObject.layer, tag = big.tag };
            go.transform.SetParent(_holder, false);
            switch (big)
            {
                case BoxCollider from:
                    var box = go.AddComponent<BoxCollider>();
                    box.center = from.center; box.size = from.size;
                    return box;
                case SphereCollider from:
                    var ball = go.AddComponent<SphereCollider>();
                    ball.center = from.center; ball.radius = from.radius;
                    return ball;
                case CapsuleCollider from:
                    var pill = go.AddComponent<CapsuleCollider>();
                    pill.center = from.center; pill.radius = from.radius;
                    pill.height = from.height; pill.direction = from.direction;
                    return pill;
                case MeshCollider from:
                    var mesh = go.AddComponent<MeshCollider>();
                    mesh.convex = from.convex; mesh.sharedMesh = from.sharedMesh;
                    return mesh;
                default:
                    Object.Destroy(go);
                    return null;
            }
        }
    }
}
