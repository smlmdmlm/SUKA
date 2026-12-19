using NWH.VehiclePhysics2;
using UnityEngine;

namespace CarRecolorizator
{
    internal partial class Recolorizator
    {
        // A window can have an unpaid preview and a locked camera. Let it
        // close normally before replacing its renderer or parent vehicle.
        internal bool IsEditing(GameObject target)
        {
            return open && car != null && (car.gameObject == target || target.transform.IsChildOf(car.transform));
        }

        // A chassis swap creates a new Unity instance. Transfer the exact
        // paint record before the old object disappears, even in a row of
        // identical cars where the ordinary position fallback is ambiguous.
        internal void Replaced(GameObject old, GameObject copy)
        {
            var before = old.GetComponent<VehicleController>();
            if (before == null) return;
            var after = copy.GetComponent<VehicleController>();
            if (after == null) return;
            if (car == before) car = after;
            int id = before.GetInstanceID();
            if (!states.TryGetValue(id, out var state)) return;
            var record = ToRec(state);

            record.pos = copy.transform.position;
            var current = FromRec(record);
            current.UpdateId(Store.Es3Key(copy));
            int next = after.GetInstanceID();
            states[next] = current;
            live[next] = after;
            ReleaseStance(state);
            states.Remove(id);
            live.Remove(id);
            dirty = true;
            nextSweep = 0f;
        }
    }
}
