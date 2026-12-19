// Adapted from Apocars 0.7.16 by Maxim Loginov. See LICENSE.
using UnityEngine;

namespace Apocars
{
    // The game copies the root wheel mesh onto the hub. Wait for that copy
    // before assigning the material array of a multi-material custom wheel.
    public sealed class WheelHub : MonoBehaviour
    {
        private Transform fitted;
        private float next;

        private void Update()
        {
            if (Time.time < next) return;
            next = Time.time + 0.25f;
            var parent = CompareTag("vehPart") ? transform.parent : null;
            if (parent == null) { fitted = null; return; }
            if (parent == fitted) return;
            var hub = parent.Find("wheel_hub");
            if (hub == null || hub.GetComponent<MeshFilter>()?.sharedMesh != GetComponent<MeshFilter>()?.sharedMesh) return;
            var target = hub.GetComponent<MeshRenderer>();
            var source = GetComponent<MeshRenderer>();
            if (target == null || source == null) return;
            target.sharedMaterials = source.sharedMaterials;
            fitted = parent;
        }
    }
}
