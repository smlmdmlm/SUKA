using System;
using UnityEngine;

namespace Apocars
{
    // The donor's colliders/sleepTrigger is a layer-specific interaction box.
    // Keep that exact object, its layer and its activation under PlayMaker control.
    internal sealed class SeatSleep
    {
        private readonly BoxCollider trigger;
        private readonly Vector3 stockCenter, stockSize;
        private readonly Transform cushion;
        private readonly Bounds localBounds;
        private readonly Transform frame;
        private Vector3 lastPosition, lastScale;
        private Quaternion lastRotation;

        private SeatSleep(BoxCollider box, Transform fitted, Transform source, Bounds bounds)
        {
            trigger = box;
            stockCenter = box.center;
            stockSize = box.size;
            cushion = source;
            localBounds = bounds;
            frame = fitted;
        }

        // Mesh and collider bounds in world space are empty on inactive objects.
        // Project local bounds into the native trigger axes instead, even on a slope.
        private static Bounds Project(Transform target, Transform source, Bounds bounds)
        {
            var m = target.worldToLocalMatrix * source.localToWorldMatrix;
            var x = m.MultiplyVector(Vector3.right * bounds.size.x);
            var y = m.MultiplyVector(Vector3.up * bounds.size.y);
            var z = m.MultiplyVector(Vector3.forward * bounds.size.z);
            Vector3 Abs(Vector3 v) => new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));
            return new Bounds(m.MultiplyPoint3x4(bounds.center), Abs(x) + Abs(y) + Abs(z));
        }

        internal static SeatSleep Bind(Transform donor, Transform frame, string preferred)
        {
            var target = donor.Find("colliders/sleepTrigger");
            if (target == null) return null;
            var box = target.GetComponent<BoxCollider>();
            if (box == null || !box.isTrigger) return null;

            Transform best = null;
            Bounds local = default;
            int priority = 0;
            float area = 0f;
            void Consider(Transform t, Bounds bounds, bool solid)
            {
                var size = Project(target, t, bounds).size;
                if (!(size.x > 0.001f && size.z > 0.001f && size.sqrMagnitude < float.PositiveInfinity)) return;
                bool exact = !string.IsNullOrEmpty(preferred) && t.name == preferred;
                bool named = t.name.IndexOf("cushion", StringComparison.OrdinalIgnoreCase) >= 0;
                // Don't place an inferred zone on the roof of a one-piece seat.
                if (!exact && !named && size.y >= Mathf.Min(size.x, size.z)) return;
                int rank = exact ? 5 : named ? (solid ? 4 : 3) : solid ? 2 : 1;
                float footprint = size.x * size.z;
                if (rank < priority || (rank == priority && footprint <= area)) return;
                best = t;
                local = bounds;
                priority = rank;
                area = footprint;
            }
            foreach (var c in frame.GetComponentsInChildren<Collider>(true))
            {
                if (c is BoxCollider bc) Consider(c.transform, new Bounds(bc.center, bc.size), true);
                else if (c is MeshCollider mc && mc.sharedMesh != null) Consider(c.transform, mc.sharedMesh.bounds, true);
            }
            foreach (var mf in frame.GetComponentsInChildren<MeshFilter>(true))
                if (mf.sharedMesh != null) Consider(mf.transform, mf.sharedMesh.bounds, false);
            if (best == null)
            {
                if (Plugin.VerboseLog.Value) Plugin.Log.LogInfo($"{donor.name}: no cushion found, retained original sleep trigger");
                return null;
            }
            var result = new SeatSleep(box, frame, best, local);
            result.Sync(true);
            if (Plugin.VerboseLog.Value)
                Plugin.Log.LogInfo($"{donor.name}: sleepTrigger on {best.name}, layer {box.gameObject.layer}, center {box.center}, size {box.size}");
            return result;
        }

        internal void Sync(bool force = false)
        {
            if (trigger == null || frame == null || cushion == null) return;
            if (!force && lastPosition == frame.localPosition && lastScale == frame.localScale &&
                lastRotation == frame.localRotation) return;
            var b = Project(trigger.transform, cushion, localBounds);
            var size = new Vector3(Mathf.Min(stockSize.x, b.size.x), stockSize.y, Mathf.Min(stockSize.z, b.size.z));
            var center = new Vector3(b.center.x, b.max.y + size.y * 0.45f, b.center.z);
            if (!(center.sqrMagnitude < float.PositiveInfinity && size.x > 0 && size.z > 0)) return;
            trigger.size = size;
            trigger.center = center;
            lastPosition = frame.localPosition;
            lastScale = frame.localScale;
            lastRotation = frame.localRotation;
        }

        internal void Restore()
        {
            if (trigger == null) return;
            trigger.size = stockSize;
            trigger.center = stockCenter;
        }
    }
}
