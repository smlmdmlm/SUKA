using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Apocars
{
    // Built into the car as permanent geometry. GetParent in the native door
    // FSMs rotates the pivot. The outer frame keeps the author's axis intact
    // when DoorClose resets the pivot to identity.
    internal static class FixedDoor
    {
        internal static bool TryBuild(Dictionary<string, object> spec, Vector3 position, Quaternion rotation,
            Gltf glb, Transform car, List<string> problems)
        {
            string kind = Json.Str(spec, "kind");
            if (!Json.Bool(spec, "fixed") || (kind != "door" && kind != "hood" && kind != "trunk")) return false;
            string marker = Json.Str(spec, "node"), key = Json.Str(spec, "fitted_node");
            var branch = glb.Nodes.FirstOrDefault(n => n.Name == key);
            if (branch?.Object == null || branch.Parent?.Name != marker || branch.Mesh >= 0)
            {
                problems.Add($"Fixed {kind} '{marker}': expected a fitted group below the pivot, skipped");
                return true;
            }

            // First work in model space. The template can still have the donor
            // car's world position, so only move the frame under it afterwards.
            Transform frame = NewChild("fixed_" + marker, car.parent);
            frame.localPosition = position;
            frame.localRotation = rotation;
            Transform pivot = NewChild("pivot", frame);
            Transform group = branch.Object.transform;
            group.SetParent(pivot, true);
            FittedModel.ClaimBranch(branch);
            FittedModel.ApplyPose(group, spec, position, rotation, problems);

            // The game sends 'useDoor' to the object hit by its raycast. Put
            // every solid on the FSM owner, even for multiple helper meshes.
            Bounds? visual = null;
            var boxes = new List<Bounds>();
            foreach (var mesh in group.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mesh.sharedMesh == null) continue;
                var b = InPivotSpace(pivot, mesh);
                if (mesh.name.StartsWith("collider_", StringComparison.OrdinalIgnoreCase))
                {
                    boxes.Add(b);
                    var renderer = mesh.GetComponent<MeshRenderer>();
                    if (renderer != null) Object.DestroyImmediate(renderer);
                    Object.DestroyImmediate(mesh);
                    continue;
                }
                mesh.gameObject.layer = 8;
                if (visual.HasValue) b.Encapsulate(visual.Value);
                visual = b;
            }
            if (!visual.HasValue)
            {
                problems.Add($"Fixed {kind} '{key}': no visible mesh, skipped");
                Object.DestroyImmediate(frame.gameObject);
                return true;
            }
            if (boxes.Count == 0) boxes.Add(visual.Value);

            var centre = visual.Value.center;
            bool lid = kind != "door";
            var motion = rotation * Vector3.Cross(lid ? Vector3.right : Vector3.up, centre);
            float angle = FixedDoorSpec.Angle((float)Json.Num(spec, "open_angle"), lid, position.x, position.z,
                motion.x, motion.y, motion.z);
            var doc = Vanilla.Doc("Rustcargo");
            var leaf = FixedDoorSpec.FromRustcargo(doc, lid, angle);
            Transform door;
            if (leaf == null)
            {
                problems.Add($"Fixed {kind} '{key}': no Rustcargo door FSMs available, left closed");
                door = NewChild("door", pivot);
            }
            else
            {
                var rb = new Rebuild();
                door = rb.Create(rb.Load("Rustcargo", doc), leaf, pivot).transform;
                rb.Apply();
                problems.AddRange(rb.Problems);
            }
            door.localPosition = centre;
            door.localRotation = Quaternion.identity;
            door.localScale = Vector3.one;
            group.SetParent(door, false);
            group.localPosition -= centre;
            foreach (var box in boxes)
            {
                var solid = door.gameObject.AddComponent<BoxCollider>();
                solid.center = box.center - centre;
                solid.size = Vector3.Max(box.size, Vector3.one * 0.01f);
            }
            frame.SetParent(car, false);
            return true;
        }

        private static Transform NewChild(string name, Transform parent)
        {
            var child = new GameObject(name) { layer = 8 };
            child.transform.SetParent(parent, false);
            return child.transform;
        }

        private static Bounds InPivotSpace(Transform pivot, MeshFilter mesh)
        {
            var matrix = pivot.worldToLocalMatrix * mesh.transform.localToWorldMatrix;
            var b = mesh.sharedMesh.bounds;
            var result = new Bounds(matrix.MultiplyPoint3x4(b.center), Vector3.zero);
            for (int i = 0; i < 8; ++i)
                result.Encapsulate(matrix.MultiplyPoint3x4(new Vector3(
                    (i & 1) == 0 ? b.min.x : b.max.x,
                    (i & 2) == 0 ? b.min.y : b.max.y,
                    (i & 4) == 0 ? b.min.z : b.max.z)));
            return result;
        }
    }
}
