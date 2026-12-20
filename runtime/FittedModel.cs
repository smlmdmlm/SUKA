using System;
using System.Collections.Generic;
using System.Linq;
using ES3Internal;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Apocars
{
    // One controller per hinge, regardless of the number of models. Only
    // the selected variant may own an overlay and suppress stock renderers.
    public sealed partial class FittedModel : MonoBehaviour
    {
        internal const string FrameName = "Apocars fitted model";

        internal sealed class Variant : DonorGroup
        {
            public GameObject prototype;
            public float wheelRadius;
            public bool wheelHubPose, flipWheel;
            public Vector3 hubAxis;
            public int smokeMask;
            public Vector3[] smokeOffsets;
            public string sleepCushion;
            public bool followLamp, authoredPose;
        }

        public bool wheel, seat, hinged, bumper, lever;
        private Variant selected;
        private string donor => part != null ? part.name : name;
        private ExhaustSmoke smoke;

        internal void Configure(string kind, Variant[] choices)
        {
            Restore();
            variants = choices;
            bumper = kind == "bumper";
            wheel = kind == "wheel";
            seat = kind == "seat";
            lever = kind == "gearlever";
            hinged = kind == "door" || kind == "hood" || kind == "trunk";
            nextCheck = 0f;
        }

        // Lua stores the entire closed pose in car coordinates. Replace the GLB
        // group's local transform once, keeping the children (including helpers)
        // in their original group coordinates. Never multiply both placements.
        internal static bool ApplyPose(Transform group, Dictionary<string, object> spec,
            Vector3 marker, Quaternion hingeRotation, List<string> problems)
        {
            var p = Json.Arr(spec, "fitted_pos");
            var r = Json.Arr(spec, "fitted_rot");
            var s = Json.Arr(spec, "fitted_scale");
            if (p == null && r == null && s == null) return false;
            if (p?.Count == 3 && r?.Count == 4 && s?.Count == 3 &&
                p.Concat(r).Concat(s).All(v => v is double || v is long || v is int))
            {
                var pos = Rebuild.V3(p);
                var rot = Rebuild.Q(r);
                var scale = Rebuild.V3(s);
                if (pos.sqrMagnitude < float.PositiveInfinity && scale.sqrMagnitude < float.PositiveInfinity &&
                    Mathf.Abs(scale.x) > 1e-6f && Mathf.Abs(scale.y) > 1e-6f && Mathf.Abs(scale.z) > 1e-6f &&
                    Mathf.Abs(Quaternion.Dot(rot, rot) - 1f) < 0.001f)
                {
                    var inv = Quaternion.Inverse(hingeRotation);
                    group.localPosition = inv * (pos - marker);
                    group.localRotation = inv * rot.normalized;
                    group.localScale = scale;
                    if (Plugin.VerboseLog.Value)
                        Plugin.Log.LogInfo($"{group.name}: Blender pose, car position {pos}, scale {scale}");
                    return true;
                }
            }
            problems.Add($"{group.name}: invalid fitted pose, using GLB placement");
            return false;
        }

        // The GLB hierarchy is still intact when each fitted group is claimed.
        // Visit just that branch, avoiding native IsChildOf calls on the whole car
        // once per preset. Keep node metadata for marker and collider resolution.
        internal static void ClaimBranch(Gltf.Node node)
        {
            node.Object = null;
            foreach (var child in node.Children) ClaimBranch(child);
        }

        internal static void Prepare(Transform hinge, Dictionary<string, object> spec,
            Vector3 marker, Gltf glb, Transform holder, List<string> problems)
        {
            string kind = Json.Str(spec, "kind"), node = Json.Str(spec, "node");
            var choices = new List<Variant>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool fallback = false;

            void Add(Dictionary<string, object> model, bool legacy)
            {
                var choice = BuildVariant(hinge, kind, node, model, legacy, marker, glb, holder, problems);
                if (choice == null) return;
                if (choice.anyBumper)
                {
                    if (fallback) { problems.Add($"{node}: duplicate bumper fallback, keeping the first"); return; }
                    fallback = true;
                }
                else foreach (string item in choice.donors)
                    if (!seen.Add(item)) problems.Add($"{node}: duplicate donor '{item}', keeping the first match");
                choices.Add(choice);
            }

            if (Json.Str(spec, "fitted_node") != null) Add(spec, true);
            foreach (var variant in Spec.Entries(spec, "variants")) Add(variant, false);
            if (choices.Count == 0) return;
            var controller = hinge.gameObject.AddComponent<FittedModel>();
            controller.vehicleId = hinge.parent.name;
            controller.Configure(kind, choices.ToArray());
        }

        private static Variant BuildVariant(Transform hinge, string kind, string node, Dictionary<string, object> spec,
            bool legacy, Vector3 marker, Gltf glb, Transform holder, List<string> problems)
        {
            string key = Json.Str(spec, "fitted_node");
            var root = glb.Nodes.FirstOrDefault(n => n.Name == key);
            if (root?.Object == null || root.Parent?.Name != node || root.Mesh >= 0)
            {
                problems.Add($"Invalid fitted group '{key}' on {hinge.name}, skipped");
                return null;
            }

            bool any = AttachmentRules.AnyBumper(kind, spec, legacy);
            var names = AttachmentRules.Names(Json.Str(spec, "donor"), spec);
            if (!any && names.Length == 0)
            {
                ClaimBranch(root);
                problems.Add($"{key}: no donors specified, skipped");
                return null;
            }

            // Keep the hierarchy in the vehicle GLB but outside both the body and
            // the cloned car. The preview is authored at the closed hinge / resting hub.
            var group = root.Object;
            var frame = new GameObject(FrameName);
            frame.SetActive(false);
            frame.transform.SetParent(holder, false);
            frame.transform.localPosition = marker;
            frame.transform.localRotation = hinge.localRotation;
            glb.Own(frame);
            group.transform.SetParent(frame.transform, true);
            ClaimBranch(root);

            int visible = 0, helpers = 0;
            foreach (var mf in group.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!mf.name.StartsWith("collider_", StringComparison.OrdinalIgnoreCase))
                {
                    if (mf.sharedMesh != null) visible++;
                    continue;
                }
                var renderer = mf.GetComponent<MeshRenderer>();
                if (renderer != null) Object.DestroyImmediate(renderer);
                try { if (kind != "gearlever") { AddShape(mf); helpers++; } }
                catch (Exception ex) { problems.Add($"{key}/{mf.name}: {ex.Message}"); }
                Object.DestroyImmediate(mf);
            }
            if (visible == 0) { problems.Add($"{key}: no visible mesh, skipped"); return null; }
            var rule = new Variant
            {
                prototype = frame,
                authoredPose = ApplyPose(group.transform, spec, marker, hinge.localRotation, problems),
                donors = names,
                anyBumper = any
            };
            if (kind == "exhaust")
            {
                for (int i = 0; i < 6; i++)
                {
                    var offset = Json.Arr(spec, "smoke_" + (i + 1));
                    if (offset == null) continue;
                    if (offset.Count != 3 || !offset.All(n => n is double || n is long || n is int))
                    {
                        problems.Add($"{key}: invalid smoke outlet {i + 1}");
                        continue;
                    }
                    if (rule.smokeOffsets == null) rule.smokeOffsets = new Vector3[6];
                    rule.smokeOffsets[i] = Rebuild.V3(offset);
                    rule.smokeMask |= 1 << i;
                }
            }
            if (kind == "seat") rule.sleepCushion = Json.Str(spec, "sleep_cushion");
            if (kind == "wheel")
            {
                rule.wheelHubPose = Json.Bool(spec, "wheel_hub_pose");
                rule.hubAxis = hinge.localRotation * Vector3.right;
                rule.flipWheel = Json.Bool(spec, "wheel_flip");
                double radius = Json.Num(spec, "wheel_radius");
                if (radius >= 0.01 && radius <= 10) rule.wheelRadius = (float)radius;
                else if (spec.ContainsKey("wheel_radius")) problems.Add($"{key}: invalid wheel radius, using vanilla");
            }
            if (kind == "headlight" && Json.Bool(spec, "follow_light"))
                rule.followLamp = LampLens.Prepare(group, glb, problems);
            if (Plugin.VerboseLog.Value)
                Plugin.Log.LogInfo($"{hinge.name}: {(any ? "any vanilla bumper" : string.Join(", ", names))} -> {key}, {helpers} collision helpers");
            return rule;
        }

        // Adapted from the supplied CarRecolorizator collision helpers. Here the
        // original GLB hierarchy carries the transform for both mesh and shape.
        private static bool BoxCorners(Vector3[] points, Bounds bounds)
        {
            int mask = 0;
            foreach (var point in points)
            {
                int corner = 0;
                for (int i = 0; i < 3; i++)
                {
                    float epsilon = bounds.size[i] * 0.00001f;
                    if (Mathf.Abs(point[i] - bounds.max[i]) <= epsilon) corner |= 1 << i;
                    else if (Mathf.Abs(point[i] - bounds.min[i]) > epsilon) return false;
                }
                mask |= 1 << corner;
            }
            return mask == 255;
        }

        private static bool Solid(Vector3[] points)
        {
            if (points.Length < 4) return false;
            Vector3 a = points[0], axis = Vector3.zero, normal = Vector3.zero;
            foreach (var p in points)
                if ((p-a).sqrMagnitude > axis.sqrMagnitude) axis = p-a;
            foreach (var p in points)
            {
                var cross = Vector3.Cross(axis, p-a);
                if (cross.sqrMagnitude > normal.sqrMagnitude) normal = cross;
            }
            float epsilon = normal.magnitude * axis.magnitude * 0.000001f;
            foreach (var p in points)
                if (Mathf.Abs(Vector3.Dot(normal, p-a)) > epsilon) return true;
            return false;
        }

        internal static void AddShape(MeshFilter mf)
        {
            var mesh = mf.sharedMesh;
            var vertices = mesh.vertices;
            if (mesh.triangles.Length < 12 || !Solid(vertices))
                throw new ArgumentException("skipping helper without solid volume");
            if (BoxCorners(vertices, mesh.bounds))
            {
                var box = mf.gameObject.AddComponent<BoxCollider>();
                box.center = mesh.bounds.center;
                box.size = mesh.bounds.size;
                return;
            }
            var hull = mf.gameObject.AddComponent<MeshCollider>();
            try
            {
                hull.convex = true;
                hull.sharedMesh = mesh;
                if (hull.sharedMesh == null) throw new ArgumentException("convex mesh rejected");
            }
            catch { Object.DestroyImmediate(hull); throw; }
        }

        private Transform part, host;
        private GameObject instance;
        private readonly List<MeshRenderer> hidden = new List<MeshRenderer>();
        private readonly List<Collider> disabled = new List<Collider>();
        private MeshRenderer[] visibleMeshes;
        private Collider[] helpers;
        private readonly List<Collider> candidates = new List<Collider>();
        private LampState lamp;
        private SeatSleep sleep;
        private float nextCheck;

        // Stop at other items and physics bodies. A pre-existing manual model
        // takes precedence, including a replacement on a wheel hub.
        private bool Collect(Transform t)
        {
            string nodeName = t.name;
            if (t != host && (nodeName == FrameName || t.GetComponent<Rigidbody>() != null || t.CompareTag("vehPart") ||
                nodeName.Contains("(Clone)") || t.GetComponent<ES3Prefab>() != null)) return true;
            if (nodeName == "mm_model" || nodeName == "mm_collision") return false;
            var mr = t.GetComponent<MeshRenderer>();
            var mesh = mr != null ? t.GetComponent<MeshFilter>()?.sharedMesh : null;
            if (mesh != null)
            {
                if (mr.forceRenderingOff || mesh.name.StartsWith("mm ", StringComparison.Ordinal) ||
                    t.Find("mm_model") != null || t.Find("mm_collision") != null) return false;
                hidden.Add(mr);
            }
            if (!wheel)
                for (int i = 0, count = t.childCount; i < count; i++)
                    if (!Collect(t.GetChild(i))) return false;
            return true;
        }

        private void Solids(Transform t, List<Collider> result)
        {
            foreach (var c in t.GetComponents<Collider>())
                if (c.enabled && !c.isTrigger && !(seat && t == host && c is SphereCollider) && (c is BoxCollider || c is SphereCollider ||
                    c is CapsuleCollider || c is MeshCollider)) result.Add(c);
            foreach (Transform child in t)
            {
                if (child.GetComponent<Renderer>() != null || child.GetComponent<Rigidbody>() != null ||
                    child.CompareTag("vehPart") || child.name == FrameName || child.name == "mm_collision") continue;
                Solids(child, result);
            }
        }

        // A door's colliders branch is often a sibling of its visible mesh.
        // Never climb to the car, cross into another item, or suppress the grip sphere.
        private void DoorSolids(Transform t)
        {
            if (t != host)
            {
                string nodeName = t.name;
                if (nodeName == FrameName || nodeName == "mm_collision" || nodeName == "mm_model" ||
                    nodeName.Contains("(Clone)") || t.GetComponent<Rigidbody>() != null ||
                    t.GetComponent<ES3Prefab>() != null) return;
                foreach (var f in t.GetComponents<PlayMakerFSM>())
                    if (f != null && f.FsmName == "ID") return;
            }

            foreach (var c in t.GetComponents<Collider>())
            {
                if (HingeTarget.Owns(c) || c == null || c.isTrigger || (t == host && c is SphereCollider)) continue;
                if (Plugin.VerboseLog.Value && instance == null)
                    Plugin.Log.LogInfo($"{donor}: stock {c.GetType().Name} on {t.name}, layer {t.gameObject.layer}, enabled {c.enabled}");
                if (c is BoxCollider || c is MeshCollider || c is CapsuleCollider || c is SphereCollider)
                    candidates.Add(c);
            }
            for (int i = 0, count = t.childCount; i < count; i++) DoorSolids(t.GetChild(i));
        }

        private void SyncDoorSolids()
        {
            if (!hinged || helpers == null || helpers.Length == 0 || part == null ||
                part.parent != Socket || !part.CompareTag("vehPart") || instance == null) return;
            foreach (var c in candidates)
            {
                if (c == null || !c.enabled || c.isTrigger || !c.transform.IsChildOf(host)) continue;
                if (!disabled.Contains(c)) disabled.Add(c);
                c.enabled = false;
            }
        }

        // A vanilla FSM can turn its own solids back on after a load or a swing.
        private void FixedUpdate()
        {
            if (hinged && candidates.Count != 0) SyncDoorSolids();
            if (wheel && controller != null && instance != null && part != null && part.parent == Socket)
                SyncWheel();
        }

        private void Attach(Transform found)
        {
            var target = wheel ? transform.Find("wheel_hub") : found;
            if (target == null) { Trace("waiting for wheel hub", found.name); return; }
            if (selected.prototype == null) { Trace("model prototype unavailable", found.name); return; }
            // A save loader can recreate transient children. Discard only our own
            // old frame before collecting the game's renderers and solids.
            for (int i = target.childCount - 1; i >= 0; i--)
            {
                var old = target.GetChild(i);
                if (old.name != FrameName) continue;
                old.gameObject.SetActive(false);
                Object.Destroy(old.gameObject);
            }
            host = target;
            hidden.Clear();
            bool collected = Collect(host);
            if (!collected || hidden.Count == 0 || (!selected.followLamp && !hidden.Exists(r => r.enabled && r.gameObject.activeInHierarchy)))
            {
                Trace(!collected ? "manual replacement or hidden stock mesh" :
                    hidden.Count == 0 ? "waiting for stock mesh" : "waiting for visible renderer", found.name);
                hidden.Clear();
                host = null;
                return;
            }
            part = found;
            candidates.Clear();
            if (!bumper && selected.prototype.GetComponentInChildren<Collider>(true) != null)
            {
                if (hinged) DoorSolids(host);
                else foreach (var renderer in hidden) Solids(renderer.transform, candidates);
            }

            instance = Object.Instantiate(selected.prototype, host, false);
            instance.name = FrameName;
            instance.hideFlags = HideFlags.DontSaveInBuild | HideFlags.DontSaveInEditor;
            visibleMeshes = instance.GetComponentsInChildren<MeshRenderer>(true);
            Align();
            int layer = hidden[0].gameObject.layer;
            foreach (var t in instance.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
            helpers = instance.GetComponentsInChildren<Collider>(true);
            var shapes = helpers;
            var originals = candidates;
            if (shapes.Length > 0)
            {
                if (bumper) FitBumperTargets(host.gameObject, shapes);
                else if (originals.Count == 0)
                {
                    // Mesh render layers can be in the wheel ground mask. Never
                    // let orphan fitted solids act as ground for their own car.
                    foreach (var shape in shapes)
                        if (!shape.isTrigger && (shape.gameObject.layer == 0 || shape.gameObject.layer == 14))
                            shape.gameObject.layer = 8;
                    Plugin.Log.LogWarning($"{donor}: adding fitted collision without a local vanilla solid to replace");
                    if (hinged && Plugin.VerboseLog.Value)
                        foreach (var c in host.GetComponentsInChildren<Collider>(true))
                            if (!c.transform.IsChildOf(instance.transform))
                                Plugin.Log.LogInfo($"{donor}: retained {c.GetType().Name} at {c.transform.parent?.name}/{c.name}, trigger {c.isTrigger}, enabled {c.enabled}");
                }
                else
                {
                    foreach (var c in shapes)
                    {
                        c.gameObject.layer = originals[0].gameObject.layer;
                        c.sharedMaterial = originals[0].sharedMaterial;
                    }
                    if (hinged) SyncDoorSolids();
                    else foreach (var c in originals) { disabled.Add(c); c.enabled = false; }
                    if (Plugin.VerboseLog.Value)
                        Plugin.Log.LogInfo($"{donor}: {shapes.Length} fitted shapes, {originals.Count} stock solids found, {disabled.Count} suppressed");
                }
            }
            foreach (var r in hidden) r.forceRenderingOff = true;
            if (selected.followLamp) lamp = new LampState(transform, part, instance, hidden);
            if (selected.smokeMask != 0 && selected.smokeOffsets != null && instance.transform.childCount > 0)
                smoke = new ExhaustSmoke(host, instance.transform.GetChild(0), selected.smokeOffsets, selected.smokeMask);
            if (seat) sleep = SeatSleep.Bind(host, instance.transform, selected.sleepCushion);
            instance.SetActive(true);
            if (Plugin.VerboseLog.Value)
                Trace("applied " + (instance.transform.childCount > 0 ? instance.transform.GetChild(0).name : FrameName)
                    + $" ({visibleMeshes.Length} renderers)", found.name);
            if (wheel && selected.wheelRadius > 0)
            {
                controller = GetComponent<NWH.WheelController3D.WheelController>();
                if (controller == null) Plugin.Log.LogWarning($"{name}: no wheel controller, using stock radius");
                else SyncWheel();
            }
            lamp?.Update();
        }

        private void Align()
        {
            // Cancel the vanilla part's centre offset, retaining its opening
            // rotation. Wheels already follow a moving hub at the wheel centre.
            var s = host.localScale;
            if (Mathf.Abs(s.x * s.y * s.z) < 1e-8f) return;
            var inv = new Vector3(1f / s.x, 1f / s.y, 1f / s.z);
            if (wheel) inv *= CarRecolorizator.StanceWheel.ScaleFor(host);
            // The authored frame follows the pivot even if a game FSM or HingeSlot
            // moves the donor. Keep the donor itself intact for interaction and saving.
            var offset = wheel ? Vector3.zero : selected.authoredPose ? host.InverseTransformPoint(Socket.position)
                : Vector3.Scale(Quaternion.Inverse(part.localRotation) * (-part.localPosition), inv);
            var t = instance.transform;
            if (t.localScale != inv) t.localScale = inv;
            if (t.localPosition != offset) t.localPosition = offset;
            // In the export each rim faces out in car space. ApplyPose has
            // already taken the vanilla hinge turn out of that pose. Only undo
            // an extra hub reversal. Spin and steering remain game-controlled.
            bool reverse = wheel && selected.flipWheel;
            if (wheel && selected.wheelHubPose && transform.parent != null &&
                Vector3.Dot(host.right, transform.parent.TransformDirection(selected.hubAxis)) < 0f)
                reverse = !reverse;
            var rotation = reverse ? Quaternion.Euler(0f, 180f, 0f) : Quaternion.identity;
            if (t.localRotation != rotation) t.localRotation = rotation;
        }

        private NWH.WheelController3D.WheelController controller;
        private WheelRadiusState radiusState;

        private void SyncWheel()
        {
            if (controller != null && radiusState.Apply(CarRecolorizator.StanceWheel.Read(controller), selected.wheelRadius))
            {
                // NWH's setter rebuilds both contact meshes and updates inertia.
                CarRecolorizator.StanceWheel.Write(controller, selected.wheelRadius);
                if (Plugin.VerboseLog.Value)
                    Plugin.Log.LogInfo($"{name}: fitted {donor} radius {controller.Radius:F4} m");
            }
        }

        private void ResetWheel()
        {
            if (controller != null)
            {
                float current = CarRecolorizator.StanceWheel.Read(controller);
                float restored = radiusState.Restore(current, selected.wheelRadius);
                if (restored != current) CarRecolorizator.StanceWheel.Write(controller, restored);
            }
            controller = null;
            radiusState = default;
        }

        internal void Restore()
        {
            ClearBumperTargets();
            smoke?.Restore();
            smoke = null;
            sleep?.Restore();
            sleep = null;
            ResetWheel();
            if (instance != null)
            {
                instance.SetActive(false);
                Object.Destroy(instance);
            }
            foreach (var r in hidden)
                if (r != null && r.transform.Find("mm_model") == null) r.forceRenderingOff = false;
            foreach (var c in disabled) if (c != null) c.enabled = true;
            hidden.Clear();
            disabled.Clear();
            candidates.Clear();
            helpers = null;
            lamp = null;
            visibleMeshes = null;
            instance = null;
            host = part = null;
            selected = null;
            lastStatus = lastItem = null;
        }

        private void OnDisable() => Restore();

        private void OnTransformChildrenChanged()
        {
            if (part != null && part.parent != Socket) Restore();
            nextCheck = 0f;
        }

        private void LateUpdate()
        {
            // Empty slots poll for tag changes, even without a child-change event.
            // Skip native object checks between polls only for truly empty slots.
            // A destroyed Unity wrapper still needs to reach Restore below.
            float now = Time.unscaledTime;
            if (ReferenceEquals(instance, null) && hidden.Count == 0 && now < nextCheck) return;
            if (instance != null && part != null && host != null && part.parent == Socket &&
                part.CompareTag("vehPart"))
            {
                // Keep the pivot on the marker as a door swings or a hinge repositions the part.
                if (!wheel) Align();
                smoke?.Sync();
                sleep?.Sync();
                lamp?.Update();
                if (now < nextCheck) return;
                if (Match(part.name) != selected) { Restore(); return; }
                nextCheck = now + 0.2f;
                bool manual = false, drawing = selected.followLamp;
                foreach (var r in hidden)
                {
                    if (r == null || r.transform.Find("mm_model") != null) { manual = true; break; }
                    if (r.enabled && r.gameObject.activeInHierarchy) drawing = true;
                }
                var mesh = wheel ? host.GetComponent<MeshFilter>()?.sharedMesh : null;
                if (manual || (wheel && (mesh == null || mesh.name.StartsWith("mm ", StringComparison.Ordinal))))
                {
                    Restore();
                    return;
                }
                if (wheel) Align();
                foreach (var r in hidden) if (!r.forceRenderingOff) r.forceRenderingOff = true;
                if (hinged && helpers.Length > 0)
                {
                    if (candidates.Count == 0 || candidates.Exists(c => c == null))
                    {
                        candidates.Clear();
                        DoorSolids(host);
                    }
                    SyncDoorSolids();
                }
                else foreach (var c in disabled) if (c != null && c.enabled) c.enabled = false;
                foreach (var r in visibleMeshes) if (r != null && r.enabled != drawing) r.enabled = drawing;
                return;
            }
            if (hidden.Count != 0 || instance != null) Restore();
            if (now < nextCheck) return;
            nextCheck = now + 0.2f;
            var found = FindPart();
            if (found == null) return;
            try { Attach(found); }
            catch (Exception ex)
            {
                Restore();
                Plugin.Log.LogWarning($"Fitted GLB {name} for {found.name}: {ex}");
                enabled = false;
            }
        }
    }
}
