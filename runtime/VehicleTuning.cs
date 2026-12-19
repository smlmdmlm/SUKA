using System;
using System.Collections.Generic;

namespace Apocars
{
    // Called on the cloned vehicle specification before Rebuild deserializes NWH.
    internal static class VehicleTuning
    {
        internal static void SetBrakes(Dictionary<string, object> fields, Dictionary<string, object> spec, List<string> problems)
        {
            if (!spec.ContainsKey("brake_torque")) return;
            double torque = Json.Num(spec, "brake_torque", -1);
            if (torque == 0) return;
            if (!(torque > 0 && torque <= 100000))
            {
                problems.Add("brake_torque must be 0 (game default) or up to 100000 Nm per wheel");
                return;
            }
            var brakes = Json.Obj(fields, "brakes");
            if (brakes == null || !brakes.ContainsKey("maxTorque"))
            {
                problems.Add("Cannot find NWH brakes.maxTorque. Keeping the stock brakes");
                return;
            }
            brakes["maxTorque"] = torque;
        }
    }

    // One instance per matching attachment. The donor FSM can run again after a
    // load, and can write the next donor's size before the old wheel detaches.
    internal struct WheelRadiusState
    {
        private float original, previousTarget;
        private bool applied;

        internal bool Apply(float current, float target)
        {
            if (!(target >= 0.01f && target <= 10f && current > 0 && current < float.PositiveInfinity)
                || Math.Abs(current - target) < 0.00001f) return false;
            // A slider can change the target repeatedly before removal.
            if (!applied || Math.Abs(current - previousTarget) >= 0.00001f) original = current;
            previousTarget = target;
            applied = true;
            return true;
        }

        internal float Restore(float current, float target)
        {
            bool owned = applied && Math.Abs(current - target) < 0.00001f;
            applied = false;
            return owned ? original : current;
        }
    }
}
