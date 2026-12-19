using UnityEngine;
using NWH.WheelController3D;

namespace CarRecolorizator
{
    internal static partial class Models
    {
        // A ray may hit a fitted rim nested under the hub or the wheel item
        // beside it. Store changes on the persistent hub in both cases.
        internal static Renderer WheelTarget(Renderer hit, Transform car)
        {
            for (var t = hit.transform; t != null && t != car; t = t.parent)
            {
                if (t.name == "wheel_hub") return t.GetComponent<MeshRenderer>() ?? hit;
                if (t.GetComponent<WheelController>() == null) continue;
                var hub = t.Find("wheel_hub");
                if (hub != null) return hub.GetComponent<MeshRenderer>() ?? hit;
            }
            return hit;
        }

        private sealed class ManualRadius
        {
            private WheelController controller;
            private Apocars.WheelRadiusState state;
            private float target;

            internal void Sync(Renderer hub, Mesh mesh)
            {
                if (controller == null) controller = hub.GetComponentInParent<WheelController>();
                if (controller == null || mesh == null) return;
                // Hub-local X is the axle. Use the finished GLB after its
                // rotation, authored scale and the painter's size adjustment.
                var size = mesh.bounds.size;
                var scale = hub.transform.lossyScale / StanceWheel.ScaleFor(hub.transform);
                float radius = Mathf.Max(Mathf.Abs(size.y * scale.y), Mathf.Abs(size.z * scale.z)) * 0.5f;
                if (!(radius >= 0.01f && radius <= 10f)) { Reset(); return; }
                if (state.Apply(CarRecolorizator.StanceWheel.Read(controller), radius)) CarRecolorizator.StanceWheel.Write(controller, radius);
                target = radius;
            }

            internal void Reset()
            {
                if (controller != null)
                {
                    float current = CarRecolorizator.StanceWheel.Read(controller);
                    float original = state.Restore(current, target);
                    if (current != original) CarRecolorizator.StanceWheel.Write(controller, original);
                }
                state = default;
                controller = null;
            }
        }
    }
}
