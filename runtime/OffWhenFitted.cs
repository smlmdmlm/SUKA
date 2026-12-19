// Adapted from Apocars 0.7.16 by Maxim Loginov. See LICENSE.
using UnityEngine;

namespace Apocars
{
    // Root interaction triggers stay available while the part is attached.
    public sealed class OffWhenFitted : MonoBehaviour
    {
        private bool? fitted;
        private float next;

        private void Update()
        {
            if (Time.time < next) return;
            next = Time.time + 0.2f;
            bool attached = CompareTag("vehPart");
            if (fitted == attached) return;
            fitted = attached;
            var solids = transform.Find("colliders");
            if (solids == null) return;
            foreach (var c in solids.GetComponentsInChildren<Collider>(true))
                if (!c.isTrigger) c.enabled = !attached;
        }
    }
}
