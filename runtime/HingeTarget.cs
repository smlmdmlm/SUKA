using UnityEngine;
using System.Collections.Generic;

namespace Apocars
{
    // Keep the raycast target on the moving item, like Rustcargo's DoorOpen owner.
    // Do not move the socket, edit PlayMaker, or take ownership of the removal grip.
    public sealed class HingeTarget : MonoBehaviour
    {
        private static readonly HashSet<Collider> targets = new HashSet<Collider>();
        internal static bool Owns(Collider c) => targets.Contains(c);
        private Transform item;
        private BoxCollider target;
        private float next;

        private void Clear()
        {
            if (!ReferenceEquals(target, null)) targets.Remove(target);
            if (target != null) { target.enabled = false; Destroy(target); }
            item = null;
            target = null;
        }
        private void OnDisable() => Clear();
        private void OnTransformChildrenChanged()
        {
            if (item == null || item.parent != transform) Clear();
            next = 0f;
        }
        private void LateUpdate()
        {
            if (item != null && (item.parent != transform || !item.CompareTag("vehPart"))) Clear();
            if (Time.unscaledTime < next) return;
            next = Time.unscaledTime + 0.25f;
            if (item == null)
            {
                Clear();
                foreach (Transform t in transform)
                    if (t.CompareTag("vehPart")) { item = t; break; }
            }
            if (item == null) return;
            var bounds = Hinges.Measure(item, true);
            if (!bounds.HasValue) { Clear(); return; }
            if (target == null)
            {
                if (!ReferenceEquals(target, null)) targets.Remove(target);
                target = item.gameObject.AddComponent<BoxCollider>();
                target.hideFlags = HideFlags.DontSave;
                targets.Add(target);
            }
            var b = bounds.Value;
            var size = Vector3.Max(b.size + Vector3.one * .006f, Vector3.one * .025f);
            if (target.center != b.center) target.center = b.center;
            if (target.size != size) target.size = size;
            // Preserve cut-outs and lightweight authored contact shapes.
            var frame = item.Find(FittedModel.FrameName);
            bool trigger = frame != null && frame.GetComponentInChildren<Collider>() != null;
            if (target.isTrigger != trigger) target.isTrigger = trigger;
            if (!target.enabled) target.enabled = true;
        }
    }
}
