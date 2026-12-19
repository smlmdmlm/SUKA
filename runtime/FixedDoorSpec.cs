using System;
using System.Collections.Generic;
using System.Linq;

namespace Apocars
{
    // Rustcargo's cargo leaves have two interaction FSMs, with no attachment or
    // item behaviour. Both sides use the same actions, with opposite Y angles.
    internal static class FixedDoorSpec
    {
        private static Dictionary<string, object> Child(object node, string name) =>
            Json.Arr(node, "children")?.OfType<Dictionary<string, object>>()
                .FirstOrDefault(c => Json.Str(c, "name") == name);

        internal static Dictionary<string, object> FromRustcargo(Dictionary<string, object> doc,
            bool lid, float degrees)
        {
            var parts = Child(Json.Obj(doc, "root"), "parts");
            foreach (string side in new[] { "L", "R" })
            {
                var original = Child(Child(parts, "door_hinge_" + side), "door " + side);
                if (original == null) continue;
                // Keep exactly the two FSMs. Never change cached donor data, import
                // the container mesh or copy an attachment FSM into this branch.
                var leaf = (Dictionary<string, object>)Json.Clone(original);
                leaf.Remove("children");
                var components = Json.Arr(leaf, "components");
                if (components == null) continue;
                components.RemoveAll(c =>
                {
                    if (!Json.Str(c, "$type", "").StartsWith("PlayMakerFSM,", StringComparison.Ordinal)) return true;
                    string name = Json.Str(Json.Obj(Json.Obj(c, "fields"), "fsm"), "name");
                    return name != "DoorOpen" && name != "DoorClose";
                });
                if (components.Count != 2) continue;
                var open = Rotation(leaf, "DoorOpen");
                if (open == null || Rotation(leaf, "DoorClose") == null) continue;
                open["value"] = new List<object> { lid ? degrees : 0f, lid ? 0f : degrees, 0f };
                leaf["tag"] = "Untagged";
                leaf["layer"] = 8;
                leaf["active"] = true;
                return leaf;
            }
            return null;
        }

        private static Dictionary<string, object> Rotation(Dictionary<string, object> leaf, string name) =>
            FsmEdit.Actions(leaf, name).FirstOrDefault(a => a.Type == "iTweenRotateTo")?.Var("vectorRotation");

        // For a positive rotation, how does the centre of the leaf start moving?
        // Choose the sign that takes a door away from the car, or lifts a lid.
        internal static float Angle(float requested, bool lid, float x, float z, float dx, float dy, float dz)
        {
            if (!float.IsNaN(requested) && !float.IsInfinity(requested) && requested != 0f)
                return Math.Max(-179f, Math.Min(179f, requested));
            float gain = lid && Math.Abs(dy) > 0.001f ? dy :
                Math.Abs(dx) > Math.Abs(dz) ? (x < 0f ? -dx : dx) : (z > 0f ? dz : -dz);
            return gain < 0f ? -89f : 89f;
        }
    }
}
