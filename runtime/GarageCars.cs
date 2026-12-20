using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ES3Internal;
using NWH.VehiclePhysics2;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Apocars
{
    // Store a recipe, not a Unity hierarchy. Scene IDs are never copied. The game
    // creates fresh items on recall and its usual ES3 lists own them from then on.
    internal static partial class GarageCars
    {
        internal static Bounds Dimensions(string data)
        {
            var r = Read(data);
            return new Bounds(r.center,r.size);
        }
        internal static string Model(string data) => Read(data).entries[0].model;

        private static GameObject Template(Entry e)
        {
            bool car = e.owner < 0;
            string key = (car ? "vehicle/" : "part/") + e.model;
            if (!Garage.Templates.TryGetValue(key, out var template) ||
                template == null || template.GetComponent<ES3Prefab>()?.prefabId != e.prefab)
                Vanilla.Prefabs.TryGetValue(e.model, out template);
            Need(template != null && template.GetComponent<ES3Prefab>()?.prefabId == e.prefab &&
                 (car ? template.GetComponent<VehicleController>() != null :
                  template.GetComponent<VehicleController>() == null &&
                  template.GetComponents<PlayMakerFSM>().Any(f => f != null && f.FsmName == "CheckTag")),
                 "Missing or incompatible vehicle/part: " + e.model);
            return template;
        }

        // Match only the original name and duplicate ordinal, never sibling index
        // alone (a new export might insert unrelated helpers) or untrusted paths.
        private static Step[] PathTo(Transform node, Transform owner)
        {
            var steps = new List<Step>();
            while (node != owner)
            {
                var parent = node.parent;
                var step = new Step { name = node.name };
                for (int i = 0; i < node.GetSiblingIndex(); i++)
                    if (parent.GetChild(i).name == node.name) step.ordinal++;
                steps.Add(step);
                node = parent;
            }
            steps.Reverse();
            return steps.ToArray();
        }

        private static Transform Mount(Transform owner, Entry e)
        {
            foreach (var step in e.mount)
            {
                int index = 0;
                Transform next = null;
                foreach (Transform child in owner)
                    if (child.name == step.name && index++ == step.ordinal) { next = child; break; }
                Need(next != null && next.GetComponent<ES3Prefab>() == null, "Mount unavailable: " + step.name);
                owner = next;
            }
            Need(InductionParts.Contains(e.model) || owner.name.StartsWith("hinge_", StringComparison.OrdinalIgnoreCase) ||
                owner.GetComponents<PlayMakerFSM>().Any(f => f != null && f.FsmName == "vehPart_Attach"),
                "Unsupported attachment on " + owner.name + ". Remove " + e.model + " first.");
            return owner;
        }

        private static void CheckParked(GameObject car)
        {
            Need(car != null && car.activeInHierarchy && car.transform.parent == null &&
                car.GetComponent<VehicleController>() != null, "Select a parked, detached vehicle.");
            var body = car.GetComponent<Rigidbody>();
            Need(body != null && body.velocity.sqrMagnitude < .25f && body.angularVelocity.sqrMagnitude < .25f,
                "Stop the vehicle first.");
            var camera = Camera.main;
            Need(camera == null || !camera.transform.IsChildOf(car.transform), "Exit the vehicle first.");
            foreach (var t in car.GetComponentsInChildren<Transform>(true))
            {
                Need(!t.CompareTag("Player"), "Exit the vehicle first.");
                if (t != car.transform)
                    Need(t.GetComponent<VehicleController>() == null, "Detach the other vehicle first.");
            }
            foreach (var joint in Object.FindObjectsOfType<Joint>())
                if (joint.connectedBody != null)
                    Need(joint.transform.IsChildOf(car.transform) == joint.connectedBody.transform.IsChildOf(car.transform),
                        "Disconnect the tow hitch or other external joints first.");
        }

        private static List<GameObject> Members(GameObject car)
        {
            CheckParked(car);
            var members = new List<GameObject> { car };
            foreach (var t in car.GetComponentsInChildren<Transform>(true))
            {
                if (t == car.transform) continue;
                if (t.CompareTag("vehPart")) members.Add(t.gameObject);
                else Need(t.GetComponent<ES3Prefab>() == null, "Unload loose cargo: " + t.name);
            }
            Need(members.Count <= MaxEntries, "Too many parts on this vehicle.");
            return members;
        }

        private static Bounds LocalBounds(GameObject car)
        {
            var root = car.transform;
            var bounds = new Bounds(Vector3.zero, new Vector3(1f, 1f, 1f));
            foreach (var c in car.GetComponentsInChildren<Collider>())
            {
                if (!c.enabled || c.isTrigger) continue;
                // World AABBs can be empty, stale or at (0,0,0) while a
                // vehicle is spawning. Always measure in the collider's own space.
                Bounds b;
                if (c is BoxCollider box) b = new Bounds(box.center,box.size);
                else if (c is MeshCollider mesh && mesh.sharedMesh != null) b = mesh.sharedMesh.bounds;
                else if (c is SphereCollider sphere) b = new Bounds(sphere.center,Vector3.one*(2*sphere.radius));
                else if (c is CapsuleCollider cap)
                {
                    Vector3 size = Vector3.one*(2*cap.radius);
                    size[cap.direction] = Mathf.Max(size[cap.direction],cap.height);
                    b = new Bounds(cap.center,size);
                }
                else continue;
                if (!(b.size.sqrMagnitude > 0)) continue;
                var m = root.worldToLocalMatrix * c.transform.localToWorldMatrix;
                var piece = new Bounds(m.MultiplyPoint3x4(b.center),Vector3.zero);
                for (int i = 0; i < 8; ++i)
                    piece.Encapsulate(m.MultiplyPoint3x4(new Vector3((i & 1) == 0 ? b.min.x : b.max.x,
                        (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z)));
                if (Usable(piece.center,piece.size)) bounds.Encapsulate(piece);
                else Plugin.Log.LogWarning("Garage ignored invalid collider bounds on " + c.name);
            }
            foreach (var wheel in car.GetComponentsInChildren<NWH.WheelController3D.WheelController>())
            {
                var hub = root.InverseTransformPoint(wheel.transform.position);
                var bottom = hub - Vector3.up * (wheel.spring.maxLength + wheel.Radius);
                if (bottom.sqrMagnitude < 2500) bounds.Encapsulate(bottom);
            }
            return bounds;
        }

        internal static string Capture(GameObject car)
        {
            var members = Members(car);
            var entries = new Entry[members.Count];
            for (int i = 0; i < entries.Length; i++)
            {
                var go = members[i];
                var prefab = go.GetComponent<ES3Prefab>();
                Need(prefab != null && prefab.prefabId != 0, "Cannot identify " + go.name);
                var cut = go.name.IndexOf("(Clone)", StringComparison.Ordinal);
                var t = go.transform;
                var e = entries[i] = new Entry {
                    model = cut < 0 ? go.name : go.name.Substring(0, cut),
                    prefab = prefab.prefabId, owner = -1, state = GarageValues.Capture(go)
                };
                if (i == 0) continue;
                for (int j = i - 1; j >= 0; j--)
                    if (t.parent.IsChildOf(members[j].transform)) { e.owner = j; break; }
                Need(e.owner >= 0, "Unrecognized attachment: " + e.model);
                e.mount = PathTo(t.parent, members[e.owner].transform);
                e.position = t.localPosition;
                e.rotation = t.localRotation;
                var attachedBody = go.GetComponent<Rigidbody>();
                e.noBody = attachedBody == null;
                e.dynamicBody = attachedBody != null && !attachedBody.isKinematic;
            }
            var b = LocalBounds(car);
            var data = Encode(new Recipe { format=1, entries=entries, center=b.center, size=b.size });
            var check = Read(data);
            Validate(check);
            for (int i=0; i<entries.Length; ++i)
                Need(check.entries[i].prefab == entries[i].prefab && check.entries[i].state == entries[i].state,
                    "Could not verify part values. Vehicle left in place.");
            if (Plugin.VerboseLog.Value) Plugin.Log.LogInfo($"Garage captured {entries.Length-1} installed parts on {car.name}");
            return data;
        }

        private static GameObject[] Validate(Recipe recipe)
        {
            var templates = recipe.entries.Select(Template).ToArray();
            var mounts = new HashSet<(int, Transform)>();
            for (int i = 1; i < templates.Length; i++)
            {
                var e = recipe.entries[i];
                var hinge = Mount(templates[e.owner].transform, e);
                Need(mounts.Add((e.owner, hinge)), "Multiple parts on the same mount.");
            }
            return templates;
        }

        private static IList WorldList(string name)
        {
            var go = GameObject.Find("NewGO_ArrayList");
            var list = go?.GetComponents<PlayMakerArrayListProxy>().FirstOrDefault(p => p.referenceName == name)?.arrayList;
            Need(list != null && !list.IsReadOnly && !list.IsFixedSize, "World list unavailable: " + name);
            return list;
        }

        private static void Unlist(IList list, GameObject go)
        {
            for (int i = list.Count - 1; i >= 0; --i)
                if (ReferenceEquals(list[i], go)) list.RemoveAt(i);
        }

        internal static GameObject Spawn(string data, Vector3 position, Quaternion rotation)
        {
            var recipe = Read(data);
            var templates = Validate(recipe);
            var cars = WorldList("ArrayList_Cars");
            var items = WorldList("ArrayList_Items");
            var made = new List<GameObject>();
            try
            {
                for (int i = 0; i < templates.Length; i++)
                {
                    var e = recipe.entries[i];
                    var parent = i == 0 ? Garage.Holder : Mount(made[e.owner].transform, e);
                    var go = Object.Instantiate(templates[i], parent, false);
                    made.Add(go);
                    go.name = Garage.NewName(templates[i]);
                    if (i == 0)
                    {
                        go.SetActive(false);
                        go.transform.SetParent(null, false);
                        go.transform.SetPositionAndRotation(position, rotation);
                        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go,
                            UnityEngine.SceneManagement.SceneManager.GetActiveScene());
                        continue;
                    }
                    go.tag = "vehPart";
                    go.transform.localPosition = e.position;
                    go.transform.localRotation = e.rotation;
                    go.AddComponent<GaragePartPhysics>().Prepare(e.noBody, e.dynamicBody, templates[i]);
                    go.SetActive(true);
                }
                made[0].SetActive(true);
                for (int i = 0; i < made.Count; i++)
                {
                    var go = made[i];
                    var entry = recipe.entries[i];
                    Need(go != null && (i == 0 || (go.activeSelf && go.CompareTag("vehPart") &&
                        go.transform.parent == Mount(made[entry.owner].transform, entry))),
                        "Garage could not restore " + entry.model + ". Slot retained.");
                    var list = i == 0 ? cars : items;
                    if (!list.Contains(go)) list.Add(go);
                    GarageValues.Apply(go, recipe.entries[i].state);
                }
                if (Plugin.VerboseLog.Value) Plugin.Log.LogInfo($"Garage restored {made.Count-1}/{recipe.entries.Length-1} recorded parts on {made[0].name}");
                Library.QueueRefit(made[0], .35f);
                return made[0];
            }
            catch
            {
                for (int i = made.Count-1; i >= 0; --i)
                {
                    var go = made[i];
                    Unlist(i == 0 ? cars : items, go);
                    if (go == null) continue;
                    go.SetActive(false);
                    Object.Destroy(go);
                }
                throw;
            }
        }

        internal static void Rollback(GameObject car) => Discard(car, false);
        internal static void Remove(GameObject car) => Discard(car, true);

        private static void Discard(GameObject car, bool verify)
        {
            if (car == null && !verify) return;
            var cars = WorldList("ArrayList_Cars");
            var items = WorldList("ArrayList_Items");
            if (verify)
            {
                var members = Members(car);
                Need(cars.Contains(car), "This vehicle is not registered in the current world.");
                foreach (var item in items)
                    if (item is GameObject go && go != null && go.transform.IsChildOf(car.transform))
                        Need(members.Contains(go), "Unload loose cargo: " + go.name);
            }
            // No mutation until the whole operation has passed preflight.
            for (int i = items.Count - 1; i >= 0; --i)
                if (items[i] is GameObject go && go != null && go.transform.IsChildOf(car.transform))
                    items.RemoveAt(i);
            Unlist(cars, car);
            car.SetActive(false);
            Object.Destroy(car);
        }
    }
}
