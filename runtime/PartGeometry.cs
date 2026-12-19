// Adapted from the supplied Apocars 0.7.16 build by Maxim Loginov. See LICENSE.
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;
using Doc = System.Collections.Generic.Dictionary<string, object>;

namespace Apocars
{
    internal static partial class Part
    {
        private static Bounds? Measure(Transform model, HashSet<string> helpers)
        {
            Bounds? measured = null;
            foreach (var filter in model.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh == null || helpers.Contains(filter.name)) continue;
                var m = model.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                var bounds = filter.sharedMesh.bounds;
                for (int i = 0; i < 8; ++i)
                {
                    var corner = bounds.center + Vector3.Scale(bounds.extents,
                        new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    var p = m.MultiplyPoint3x4(corner);
                    var current = measured ?? new Bounds(p, Vector3.zero);
                    current.Encapsulate(p);
                    measured = current;
                }
            }
            return measured;
        }

        private static Transform Child(Transform parent, string name, int layer)
        {
            var t = new GameObject(name) { layer = layer }.transform;
            t.SetParent(parent, false);
            return t;
        }

        private static void Shapes(GameObject part, string type, List<Doc> boxes, Bounds bounds,
                                   bool keepRoot, Gltf glb, Assembler.Result res)
        {
            var solids = part.transform.Find("colliders") ?? Child(part.transform, "colliders", 8);
            Transform locks = null;
            int solidCount = 0;
            var hidden = new HashSet<GameObject>();
            foreach (var box in boxes)
            {
                string kind = Json.Str(box, "kind"), name = Json.Str(box, "node");
                bool trigger = kind == "physlock";
                if (!trigger && kind != "solid" && kind != "collision_source") continue;
                var source = glb.Nodes.FirstOrDefault(n => n.Name == name)?.Object;
                if (source == null) { res.Problems.Add($"{kind}: no object '{name}'"); continue; }
                if (kind == "collision_source") { hidden.Add(source); continue; }
                if (trigger && locks == null)
                {
                    locks = part.transform.Find("PhysicsLock") ?? Child(part.transform, "PhysicsLock", 18);
                    foreach (var old in locks.GetComponents<BoxCollider>()) Object.DestroyImmediate(old);
                }
                var shape = trigger ? Child(locks, "lock_" + locks.childCount, 18) : Child(solids, "collider", 8);
                var t = source.transform;
                shape.SetPositionAndRotation(t.position, t.rotation);
                var mesh = source.GetComponent<MeshFilter>()?.sharedMesh;
                var scale = t.lossyScale;
                if (!trigger && mesh != null && Json.Bool(box, "mesh"))
                {
                    shape.localScale = scale;
                    var convex = shape.gameObject.AddComponent<MeshCollider>();
                    convex.convex = true;
                    convex.sharedMesh = Assembler.Inflated(mesh, (float)Json.Num(box, "inflate", 0.02));
                    glb.Own(convex.sharedMesh);
                }
                else
                {
                    var cube = shape.gameObject.AddComponent<BoxCollider>();
                    cube.isTrigger = trigger;
                    var size = mesh != null ? mesh.bounds : new Bounds(Vector3.zero, 2 * Vector3.one);
                    cube.center = Vector3.Scale(size.center, scale);
                    cube.size = Vector3.Scale(size.size, new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z)));
                }
                if (!trigger) solidCount++;
                // Apocars 0.9.12 omitted hidden=false when the visible mesh also supplies collision.
                if (trigger || Json.Bool(box, "hidden")) hidden.Add(source);
            }
            foreach (var source in hidden)
            {
                if (source.GetComponent<MeshRenderer>() is MeshRenderer r) Object.DestroyImmediate(r);
                if (source.GetComponent<MeshFilter>() is MeshFilter filter) Object.DestroyImmediate(filter);
            }

            var root = keepRoot ? part.GetComponent<Collider>() : null;
            if (root != null)
            {
                root.isTrigger = false;
                Vector3 size = solidCount > 0 ? Vector3.one * 0.01f : bounds.size;
                if (root is BoxCollider box) { box.center = bounds.center; box.size = size; }
                if (root is MeshCollider hull)
                {
                    hull.convex = true;
                    hull.sharedMesh = solidCount == 0 && type == "wheel"
                        ? ShapeMesh.Tyre(bounds.center, size) : ShapeMesh.Box(bounds.center, size);
                    glb.Own(hull.sharedMesh);
                }
                if (solidCount == 0) return;
                part.AddComponent<OffWhenFitted>();
            }
            else if (solidCount == 0)
            {
                var fallback = Child(solids, "collider", 8).gameObject.AddComponent<BoxCollider>();
                fallback.center = bounds.center;
                fallback.size = bounds.size;
            }
            // Game interaction raycasts need colliders on the item root, even
            // while physical collisions are disabled by the attachment FSM.
            foreach (var shape in solids.GetComponentsInChildren<Collider>(true))
                if (!shape.isTrigger) AddLookShape(part, shape, glb);
        }

        internal static Collider AddLookShape(GameObject part, Collider shape, Gltf glb)
        {
            var m = part.transform.worldToLocalMatrix * shape.transform.localToWorldMatrix;
            Mesh source;
            if (shape is BoxCollider box)
            {
                if (Quaternion.Angle(m.rotation, Quaternion.identity) < 0.5f)
                {
                    var trigger = part.AddComponent<BoxCollider>();
                    trigger.isTrigger = true;
                    trigger.center = m.MultiplyPoint3x4(box.center);
                    var size = Vector3.Scale(box.size, m.lossyScale);
                    trigger.size = new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z)) + Vector3.one * 0.02f;
                    return trigger;
                }
                source = ShapeMesh.Box(box.center, box.size);
            }
            else if (shape is MeshCollider hull && hull.sharedMesh != null) source = Object.Instantiate(hull.sharedMesh);
            else return null;
            var vertices = source.vertices;
            for (int i = 0; i < vertices.Length; ++i) vertices[i] = m.MultiplyPoint3x4(vertices[i]);
            source.vertices = vertices;
            source.RecalculateBounds();
            var mesh = Assembler.Inflated(source, 0.01f);
            Object.DestroyImmediate(source);
            glb?.Own(mesh);
            var look = part.AddComponent<MeshCollider>();
            look.convex = true;
            look.isTrigger = true;
            look.sharedMesh = mesh;
            return look;
        }

        // NWH reads the wheel mesh from the part root. Keep each submesh's material.
        private static void WheelLook(GameObject part, GameObject model, Gltf glb, Assembler.Result res)
        {
            var combine = new List<CombineInstance>();
            var materials = new List<Material>();
            int vertices = 0;
            var renderers = model.GetComponentsInChildren<MeshRenderer>(true);
            foreach (var renderer in renderers)
            {
                var mesh = renderer.GetComponent<MeshFilter>()?.sharedMesh;
                if (!renderer.enabled || mesh == null) continue;
                var matrix = part.transform.worldToLocalMatrix * renderer.transform.localToWorldMatrix;
                var slots = renderer.sharedMaterials;
                for (int i = 0; i < mesh.subMeshCount; ++i)
                {
                    combine.Add(new CombineInstance { mesh = mesh, subMeshIndex = i, transform = matrix });
                    materials.Add(i < slots.Length ? slots[i] : renderer.sharedMaterial);
                    vertices += mesh.vertexCount;
                }
            }
            if (combine.Count == 0) { res.Problems.Add("wheel: no mesh to draw"); return; }
            var wheel = new Mesh { name = part.name + " wheel" };
            glb.Own(wheel);
            if (vertices > 65000) wheel.indexFormat = IndexFormat.UInt32;
            wheel.CombineMeshes(combine.ToArray(), false, true);
            wheel.RecalculateBounds();
            foreach (var r in renderers)
            {
                var filter = r.GetComponent<MeshFilter>();
                Object.DestroyImmediate(r);
                if (filter != null) Object.DestroyImmediate(filter);
            }
            (part.GetComponent<MeshFilter>() ?? part.AddComponent<MeshFilter>()).sharedMesh = wheel;
            (part.GetComponent<MeshRenderer>() ?? part.AddComponent<MeshRenderer>()).sharedMaterials = materials.ToArray();
            if (materials.Count > 1) part.AddComponent<WheelHub>();
        }
    }
}
