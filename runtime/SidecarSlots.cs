using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Apocars
{
    // Apocars 0.9.12 exports mesh attachments as separate part files with
    // for_car and slot fields. Their real item prefabs retain their own IDs.
    // For a vanilla donor on that same car, use SUKA's reversible fitted model
    // so the donor's item identity, condition and manual edits stay intact.
    internal sealed class SidecarSlots : MonoBehaviour
    {
        public string vehicle;
        public Transform[] hinges;
        public string[] slots, types;
        private FittedModel[] overlays;

        private sealed class Rule
        {
            public string Id, Vehicle, Slot, Type;
            public string[] Donors;
            public GameObject Frame;
            public float Radius;
            public bool AnyBumper;
        }

        private static readonly Dictionary<Library.Asset, Rule> Rules = new Dictionary<Library.Asset, Rule>();
        private static event Action<string> Changed;

        internal static void Prepare(GameObject root, string id, Dictionary<Dictionary<string, object>, Transform> all)
        {
            // Native SUKA presets take priority. Save just the marker names and
            // references here, so assembly does not depend on file enumeration order.
            var entries = all.Where(e => Json.Str(e.Key, "fitted_node") == null && Json.Arr(e.Key, "variants") == null).ToArray();
            if (entries.Length == 0) return;
            var mounts = root.AddComponent<SidecarSlots>();
            mounts.vehicle = id;
            mounts.hinges = entries.Select(e => e.Value).ToArray();
            mounts.slots = entries.Select(e => Json.Str(e.Key, "node")).ToArray();
            mounts.types = entries.Select(e => Json.Str(e.Key, "kind")).ToArray();
        }

        internal static void Remove(Library.Asset a)
        {
            if (!Rules.TryGetValue(a, out var old)) return;
            Rules.Remove(a);
            Changed?.Invoke(old.Vehicle);
        }

        internal static void Register(Library.Asset a, Dictionary<string, object> spec)
        {
            Remove(a);
            var rule = new Rule
            {
                Id = a.Id, Vehicle = Json.Str(spec, "for_car"), Slot = Json.Str(spec, "slot"),
                Type = Json.Str(spec, "type")
            };
            if (string.IsNullOrEmpty(rule.Vehicle) || string.IsNullOrEmpty(rule.Slot) ||
                string.IsNullOrEmpty(rule.Type)) return;
            string primary = Json.Str(spec, "template");
            if (string.IsNullOrWhiteSpace(primary)) Part.Defaults.TryGetValue(rule.Type, out primary);
            rule.Donors = AttachmentRules.Names(primary, spec);
            rule.AnyBumper = AttachmentRules.AnyBumper(rule.Type, spec);
            if (!rule.AnyBumper && rule.Donors.Length == 0) return;
            foreach (var other in Rules.Values)
            {
                if (!AttachmentRules.MatchesSlot(rule.Vehicle, rule.Slot, rule.Type, other.Vehicle, other.Slot, other.Type)) continue;
                if ((rule.AnyBumper && other.AnyBumper) || (!rule.AnyBumper && !other.AnyBumper &&
                    rule.Donors.Intersect(other.Donors, StringComparer.OrdinalIgnoreCase).Any()))
                    a.Problems.Add($"Overlapping donor assignment with '{other.Id}' on {rule.Vehicle}/{rule.Slot}. First part ID alphabetically wins");
            }
            try
            {
                if (!MakeFrame(a, spec, rule))
                {
                    a.Problems.Add($"No visible mesh for {rule.Vehicle}/{rule.Slot} donor replacement");
                    return;
                }
                Rules.Add(a, rule);
                Changed?.Invoke(rule.Vehicle);
            }
            catch (Exception ex) { a.Problems.Add($"Donor replacement on {rule.Vehicle}/{rule.Slot}: {ex.Message}"); }
        }

        // Copy only visual components and explicit solid shapes. No item FSM,
        // saved prefab, pickup trigger, or second rigidbody goes onto a donor.
        private static bool MakeFrame(Library.Asset a, Dictionary<string, object> spec, Rule rule)
        {
            var root = a.Template.transform;
            var frame = rule.Frame = new GameObject(FittedModel.FrameName);
            frame.SetActive(false);
            frame.transform.SetParent(Garage.Holder, false);
            a.Model.Own(frame);
            var group = new GameObject(a.Id).transform;
            group.SetParent(frame.transform, false);

            Transform Place(Transform t)
            {
                var copy = new GameObject(t.name).transform;
                copy.SetParent(group, false);
                copy.localPosition = root.InverseTransformPoint(t.position);
                copy.localRotation = Quaternion.Inverse(root.rotation) * t.rotation;
                copy.localScale = (root.worldToLocalMatrix * t.localToWorldMatrix).lossyScale;
                return copy;
            }

            Bounds? bounds = null;
            foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                var mesh = renderer.GetComponent<MeshFilter>()?.sharedMesh;
                if (mesh == null || !renderer.enabled) continue;
                var copy = Place(renderer.transform);
                copy.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
                copy.gameObject.AddComponent<MeshRenderer>().sharedMaterials = renderer.sharedMaterials;
                var matrix = root.worldToLocalMatrix * renderer.transform.localToWorldMatrix;
                var box = mesh.bounds;
                var total = bounds ?? new Bounds(matrix.MultiplyPoint3x4(box.center), Vector3.zero);
                for (int corner = 0; corner < 8; corner++)
                {
                    var sign = new Vector3((corner & 1) == 0 ? -1 : 1, (corner & 2) == 0 ? -1 : 1, (corner & 4) == 0 ? -1 : 1);
                    total.Encapsulate(matrix.MultiplyPoint3x4(box.center + Vector3.Scale(sign, box.extents)));
                }
                bounds = total;
            }
            if (!bounds.HasValue) return false;
            var b = bounds.Value;
            // meshparts.py centers the exported mesh, then shifts the marker by
            // its hinge edge. Reconstruct that shift, independent of donor size.
            var fit = Hinges.For(rule.Type);
            if (fit != null)
                group.localPosition = new Vector3(fit.Side, fit.Flush ? fit.Top - b.max.y : 0f,
                    fit.Along - (fit.Edge == Hinges.Edge.Rear ? b.min.z : b.max.z));
            if (rule.Type == "wheel")
                rule.Radius = 0.48f * Mathf.Max(b.size.x, b.size.y, b.size.z);

            var solids = root.Find("colliders");
            if (solids != null && Spec.Entries(spec, "boxes").Any(e => Json.Str(e, "kind") == "solid"))
                foreach (var c in solids.GetComponentsInChildren<Collider>(true))
                {
                    if (c.isTrigger) continue;
                    if (c is BoxCollider box)
                    {
                        var shape = Place(c.transform).gameObject.AddComponent<BoxCollider>();
                        shape.size = box.size;
                        shape.center = box.center;
                    }
                    else if (c is MeshCollider hull && hull.sharedMesh != null)
                    {
                        var shape = Place(c.transform).gameObject.AddComponent<MeshCollider>();
                        shape.convex = true;
                        shape.sharedMesh = hull.sharedMesh;
                    }
                }
            return true;
        }

        private void OnEnable()
        {
            Changed += Refresh;
            Refresh(vehicle);
        }

        private void OnDisable() => Changed -= Refresh;

        private void Refresh(string id)
        {
            if (hinges == null || !string.Equals(vehicle, id, StringComparison.OrdinalIgnoreCase)) return;
            if (overlays == null) overlays = new FittedModel[hinges.Length];
            for (int i = 0; i < hinges.Length; i++)
            {
                if (hinges[i] == null) continue;
                // Order by stable item ID so a fresh export does not change
                // the winner for hand-written packs with overlapping rules.
                var matches = Rules.Values.Where(r =>
                    AttachmentRules.MatchesSlot(vehicle, slots[i], types[i], r.Vehicle, r.Slot, r.Type))
                    .OrderBy(r => r.Id, StringComparer.OrdinalIgnoreCase).ToArray();
                var overlay = overlays[i];
                if (overlay != null)
                {
                    if (overlay.variants != null && overlay.variants.Length == matches.Length &&
                        overlay.variants.Select(v => v.prototype).SequenceEqual(matches.Select(m => m.Frame))) continue;
                    overlay.enabled = false;  // FittedModel.OnDisable restores the original donor.
                    overlay.variants = null;
                }
                if (matches.Length == 0) continue;
                if (overlay == null) overlay = overlays[i] = hinges[i].gameObject.AddComponent<FittedModel>();
                overlay.Configure(types[i], matches.Select(m => new FittedModel.Variant
                {
                    donors = m.Donors,
                    anyBumper = m.AnyBumper,
                    prototype = m.Frame,
                    wheelRadius = m.Radius,
                    authoredPose = true
                }).ToArray());
                overlay.enabled = true;
            }
        }
    }
}
