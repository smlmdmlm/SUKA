// Adapted from the supplied Apocars 0.7.16 build by Maxim Loginov. See LICENSE.
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;
using Doc = System.Collections.Generic.Dictionary<string, object>;

namespace Apocars
{
    // A real, removable world item. SUKA's fitted-model system is separate and
    // may use this template's appearance on a stock donor in a specific slot.
    internal static partial class Part
    {
        internal static readonly Dictionary<string, string> Defaults = new Dictionary<string, string>
        {
            ["door"] = "door_car_1_L", ["hood"] = "hood_1", ["trunk"] = "trunk_1", ["bumper"] = "bumper_1",
            ["seat"] = "poloska_seat_front", ["steeringwheel"] = "steeringwheel_1", ["gearlever"] = "gearlever_1",
            ["radio"] = "radio_car", ["windshield"] = "windshield_1_glass", ["roofrack"] = "roofrack_small",
            ["exhaust"] = "exhaust_single", ["wheel"] = "wheel_2", ["radiator"] = "radiator_medium",
            ["headlight"] = "Headlight", ["attachable"] = "metal_plate_1", ["engine"] = "1.2L I4 59HP 87Nm Gasoline"
        };
        private static readonly Dictionary<string, GameObject> Templates =
            new Dictionary<string, GameObject>(StringComparer.OrdinalIgnoreCase);

        private static bool InGame(string name) => Vanilla.Prefabs.ContainsKey(name);

        public static bool IsVanilla(string name) => !string.IsNullOrEmpty(name) &&
            AttachmentRules.IsStockBumper(name, Templates.ContainsKey(name), InGame);

        public static void Registered(Library.Asset a, GameObject template)
        {
            Templates.TryGetValue(a.Id, out var previous);
            Templates[a.Id] = template;
            if (Library.Preparing && previous == null) return;
            foreach (var proxy in Object.FindObjectsOfType<PlayMakerArrayListProxy>())
            {
                if (proxy.referenceName != "ItemList" || proxy.arrayList == null) continue;
                if (previous != null)
                    while (proxy.arrayList.Contains(previous)) proxy.arrayList.Remove(previous);
                if (!proxy.arrayList.Contains(template)) proxy.arrayList.Add(template);
            }
        }

        // ItemList can be created long after the vehicle templates on a scene change.
        public static void Fill(PlayMakerArrayListProxy proxy)
        {
            if (proxy.referenceName != "ItemList" || proxy.arrayList == null) return;
            foreach (var template in Templates.Values)
                if (template != null && !proxy.arrayList.Contains(template)) proxy.arrayList.Add(template);
        }

        public static Assembler.Result Build(string id, Doc spec, Gltf glb, Transform holder)
        {
            var res = new Assembler.Result();
            string type = Json.Str(spec, "type", "attachable");
            Defaults.TryGetValue(type, out string fallback);
            string donor = Json.Str(spec, "template");
            if (string.IsNullOrEmpty(donor)) donor = fallback;
            var doc = donor == null ? null : Vanilla.Doc(donor);
            if (Json.Obj(doc, "root") == null)
            {
                res.Problems.Add($"no vanilla part '{donor}' to build a '{type}' from");
                return res;
            }

            // Always edit a deep copy. A second part using this donor must see stock FSMs.
            var snapshot = (Doc)Json.Clone(doc);
            var root = Json.Obj(snapshot, "root");
            var firstSolid = StripDonor(root);
            string name = Json.Str(spec, "name", id);
            EnsureFsm(root, "ItemName", "Headlight", res);
            EnsureFsm(root, "Colliders", "door_car_1_L", res);
            var label = FsmEdit.Variable(root, "ItemName", "stringVariables", "ItemName");
            if (label != null) label["value"] = name;
            foreach (var action in FsmEdit.Actions(root, "ItemName"))
            {
                if (action.State != "over" || action.Type != "UiTextSetText") continue;
                if (!(action.GetString("text") ?? "").Contains("Grip:")) action.SetString("text", name);
            }
            var partId = FsmEdit.Variable(root, "ID", "stringVariables", "ID");
            if (partId != null) partId["value"] = type;
            if (Json.Arr(spec, "open") is List<object> open && open.Count == 3)
            {
                var angle = Spec.Vec(open, Vector3.zero);
                foreach (var action in FsmEdit.Actions(root, "DoorOpen"))
                    if (action.Type == "iTweenRotateTo") action.SetVector3("vectorRotation", angle.x, angle.y, angle.z);
            }
            var model = glb.Build(holder, "model");
            GameObject part = null;
            try
            {
                var boxes = Spec.Entries(spec, "boxes");
                var helpers = new HashSet<string>(boxes.Where(b => Json.Str(b, "kind") == "physlock" ||
                    Json.Str(b, "kind") == "collision_source" ||
                    Json.Bool(b, "hidden")).Select(b => Json.Str(b, "node")));
                var bounds = Measure(model.transform, helpers);
                if (!bounds.HasValue) throw new FormatException("part has no visible mesh");
                if (type == "wheel") SetWheel(root, spec, bounds.Value.size, name);
                float mass = SetMass(root, spec, type);
                var rebuild = new Rebuild();
                part = rebuild.Create(rebuild.Load(donor, snapshot), root, holder);
                rebuild.Apply();
                res.Problems.AddRange(rebuild.Problems);
                part.name = id;
                model.transform.SetParent(part.transform, false);
                foreach (var t in model.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 0;
                Shapes(part, type, boxes, bounds.Value, firstSolid, glb, res);
                var rule = Hinges.FromSpec(spec.TryGetValue("fit", out var fit) ? fit : true, type);
                if (rule != null) part.AddComponent<HingedPart>().swing = rule.Swing.ToString().ToLowerInvariant();
                if (mass > 0 && part.GetComponent<Rigidbody>() is Rigidbody body) body.mass = mass;
                if (type == "wheel") WheelLook(part, model, glb, res);
                res.Root = part;
                return res;
            }
            catch
            {
                if (part != null) Object.Destroy(part);
                if (model != null && model.transform.parent == holder) Object.Destroy(model);
                throw;
            }
        }

        private static void EnsureFsm(Doc root, string name, string donor, Assembler.Result res)
        {
            bool Matches(object c) => Json.Str(Json.Obj(Json.Obj(c, "fields"), "fsm"), "name") == name;
            var parts = Json.Arr(root, "components");
            if (parts == null || parts.Any(Matches)) return;
            var extra = Json.Arr(Json.Obj(Vanilla.Doc(donor), "root"), "components")?.FirstOrDefault(Matches);
            if (extra != null) parts.Add(Json.Clone(extra));
            else res.Problems.Add($"no {name} FSM to borrow from {donor}");
        }

        private static bool StripDonor(Doc root)
        {
            void StripMeshes(Doc node)
            {
                Json.Arr(node, "components")?.RemoveAll(c =>
                    (Json.Str(c, "$type") ?? "").StartsWith("UnityEngine.MeshFilter,") ||
                    (Json.Str(c, "$type") ?? "").StartsWith("UnityEngine.MeshRenderer,"));
                foreach (var child in Spec.Entries(node, "children")) StripMeshes(child);
            }
            StripMeshes(root);
            Json.Arr(root, "children")?.RemoveAll(c => Json.Str(c, "name") == "model");
            var shapes = Spec.Entries(root, "children").FirstOrDefault(c => Json.Str(c, "name") == "colliders");
            Json.Arr(shapes, "children")?.Clear();
            // The first collider is addressed directly by certain donor FSMs.
            var components = Json.Arr(root, "components");
            var keep = components?.FirstOrDefault(c => (Json.Str(c, "$type") ?? "").Contains("Collider,"));
            string type = Json.Str(keep, "$type", "");
            if (Json.Bool(Json.Obj(keep, "props"), "isTrigger") ||
                !(type.StartsWith("UnityEngine.BoxCollider,") || type.StartsWith("UnityEngine.MeshCollider,"))) keep = null;
            components?.RemoveAll(c => c != keep && new[] { "BoxCollider", "MeshCollider", "CapsuleCollider" }
                .Any(t => (Json.Str(c, "$type") ?? "").StartsWith("UnityEngine." + t + ",")));
            return keep != null;
        }

        private static float SetMass(Doc root, Doc spec, string type)
        {
            float mass = (float)Json.Num(spec, "mass");
            if (!(mass > 0)) return 0;
            mass = Mathf.Clamp(mass, 0.1f, 100000f);
            float original = 0;
            foreach (var component in Spec.Entries(root, "components"))
                if (Json.Str(component, "$type", "").StartsWith("UnityEngine.Rigidbody,") &&
                    Json.Obj(component, "props") is Doc props)
                {
                    original = (float)Json.Num(props, "mass");
                    props["mass"] = (double)mass;
                }
            foreach (var fsm in new[] { "CheckTag", "Condition" })
                foreach (var action in FsmEdit.Actions(root, fsm))
                {
                    if (action.Type != "SetProperty") continue;
                    var prop = action.Var("targetProperty");
                    var value = Json.Obj(prop, "FloatParameter");
                    if (value == null || Json.Bool(value, "useVariable")) continue;
                    if (fsm == "CheckTag" && Json.Str(prop, "PropertyName") == "mass")
                    {
                        original = (float)Json.Num(value, "value", original);
                        value["value"] = (double)mass;
                    }
                    if (fsm == "Condition" && type == "wheel" && original > 0 && Json.Str(prop, "PropertyName") == "Mass")
                        value["value"] = Json.Num(value, "value") * mass / original;
                }
            return mass;
        }

        private static void SetWheel(Doc root, Doc spec, Vector3 size, string name)
        {
            float radius = Mathf.Max(size.x, size.y, size.z) * 0.48f;
            float width = Mathf.Min(size.x, size.y, size.z) * 0.95f;
            float grip = Mathf.Clamp((float)Json.Num(spec, "grip", 0.9), 0.05f, 5f);
            foreach (var action in FsmEdit.Actions(root, "Condition"))
            {
                if (action.Type != "SetProperty") continue;
                var prop = action.Var("targetProperty");
                var value = Json.Obj(prop, "FloatParameter");
                if (value == null || Json.Bool(value, "useVariable")) continue;
                bool broken = action.State == "broken";
                switch (Json.Str(prop, "PropertyName"))
                {
                    case "Radius": value["value"] = (double)(broken ? radius * 0.6f : radius); break;
                    case "Width": if (!broken) value["value"] = (double)width; break;
                    case "forwardFriction.grip":
                        if (broken) break;
                        if (spec.ContainsKey("grip")) value["value"] = (double)grip;
                        else grip = (float)Json.Num(value, "value", grip);
                        break;
                }
            }
            foreach (var action in FsmEdit.Actions(root, "ItemName"))
                if (action.Type == "UiTextSetText" && (action.GetString("text") ?? "").Contains("Grip:"))
                    action.SetString("text", $"{name} / Grip: {Math.Round(grip, 2)}");
        }
    }
}
