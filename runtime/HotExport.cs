using System;
using System.Collections.Generic;
using System.Linq;
using ES3Internal;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Apocars
{
    // Registered templates live under an inactive holder and never run Start.
    // The delay lets the game's separate item list finish attaching to the car.
    // This also runs when the file watcher is disabled, without a periodic world scan.
    internal sealed class RefitOnLoad : MonoBehaviour
    {
        [NonSerialized] internal bool Rebuilt;
        private void Start() => Library.QueueRefit(gameObject, Rebuilt ? 0.3f : 1.5f);
    }

    internal static partial class Library
    {
        internal static Func<GameObject, bool> BeingEdited;
        internal static Action<GameObject, GameObject> OnReplaced;

        private sealed class Delayed
        {
            public long Id;
            public GameObject Template;
            public Gltf Model;
            public bool Blocked;
        }

        // A second export while occupied supersedes the first. Keep only the
        // resources still used by that instance until it leaves the scene or swaps.
        private static readonly Dictionary<GameObject, Delayed> Pending = new Dictionary<GameObject, Delayed>();
        private static readonly HashSet<Gltf> Retained = new HashSet<Gltf>();

        private static void Retire(Gltf model, long prefabId)
        {
            if (model == null) return;
            foreach (var job in Pending.Values)
                if (job.Id == prefabId && job.Model == null)
                {
                    job.Model = model;
                    Retained.Add(model);
                }
            if (!Retained.Contains(model)) model.Unload();
        }

        private static bool Busy(GameObject go)
        {
            if (!go.activeInHierarchy || BeingEdited?.Invoke(go) == true) return true;
            // Do not replace a part in the player's hand or on a vehicle in use.
            for (var t = go.transform; t != null; t = t.parent)
                if (t.CompareTag("Player")) return true;
            var root = go.GetComponentInParent<NWH.VehiclePhysics2.VehicleController>();
            foreach (var t in (root != null ? root.gameObject : go).GetComponentsInChildren<Transform>(true))
                if (t.CompareTag("Player")) return true;
            return false;
        }

        private static void Respawn(long prefabId, GameObject template, ref int swapped, ref int waiting)
        {
            foreach (var marker in Object.FindObjectsOfType<RefitOnLoad>(true))
            {
                if (marker == null || marker.transform.IsChildOf(Garage.Holder) ||
                    marker.GetComponent<ES3Prefab>()?.prefabId != prefabId) continue;
                var go = marker.gameObject;
                if (!Pending.TryGetValue(go, out var job))
                    Pending[go] = job = new Delayed { Id = prefabId };
                job.Template = template;
                job.Blocked = false;
                if (!Busy(go))
                {
                    if (Swap(go, template))
                    {
                        Pending.Remove(go);
                        swapped++;
                        continue;
                    }
                    // If a populated hinge disappeared, retry on the next export.
                    job.Blocked = true;
                }
                waiting++;
            }
        }

        private static void ProcessPending()
        {
            if (Pending.Count > 0)
                foreach (var entry in Pending.ToArray())
                {
                    var go = entry.Key;
                    var job = entry.Value;
                    if (go == null) { Pending.Remove(go); continue; }
                    if (job.Blocked || job.Template == null || Busy(go)) continue;
                    if (Swap(go, job.Template)) Pending.Remove(go);
                    else job.Blocked = true;
                }
            if (Retained.Count > 0)
                foreach (var model in Retained.ToArray())
                    if (!Pending.Values.Any(job => job.Model == model))
                    {
                        Retained.Remove(model);
                        model.Unload();
                    }
        }

        // Match using SUKA's own stable prefab-local identities. This handles
        // duplicate names and names containing slashes. Never take apart a live
        // item subtree (a crate on a door, for instance).
        private static List<(Transform item, Transform from, Transform to)> Transfers(GameObject old, GameObject copy)
        {
            var source = old.GetComponent<ES3Prefab>();
            var targets = new Dictionary<long, Transform>();
            foreach (var pair in copy.GetComponent<ES3Prefab>().localRefs)
                if (pair.Key is Transform t && t != null) targets[pair.Value] = t;
            var moves = new List<(Transform, Transform, Transform)>();
            void Walk(Transform node)
            {
                foreach (Transform child in node)
                {
                    if (child.name == FittedModel.FrameName) continue;
                    if (!child.CompareTag("vehPart") && child.GetComponent<ES3Prefab>() == null)
                    {
                        Walk(child);
                        continue;
                    }
                    if (!targets.TryGetValue(source.Get(node), out var parent))
                        throw new InvalidOperationException($"cannot move '{child.name}', missing mount '{node.name}'");
                    moves.Add((child, node, parent));
                }
            }
            Walk(old.transform);
            return moves;
        }

        private static bool Swap(GameObject old, GameObject template)
        {
            GameObject copy = null;
            List<(Transform item, Transform from, Transform to)> moves = null;
            try
            {
                // Configure under the inactive holder, so CheckTag sees the
                // correct parent, tag and rigidbody on its first active frame.
                copy = Object.Instantiate(template, Garage.Holder, false);
                copy.SetActive(false);
                copy.name = old.name;
                copy.tag = old.tag;
                copy.layer = old.layer;
                copy.GetComponent<RefitOnLoad>().Rebuilt = true;
                moves = Transfers(old, copy);
                var body = old.GetComponent<Rigidbody>();
                var next = copy.GetComponent<Rigidbody>();
                if (body == null && next != null) Object.DestroyImmediate(next);
                var t = old.transform;
                var target = copy.transform;
                target.SetParent(t.parent, false);
                if (t.parent == null && copy.scene != old.scene)
                    SceneManager.MoveGameObjectToScene(copy, old.scene);
                target.localPosition = t.localPosition;
                target.localRotation = t.localRotation;
                target.localScale = t.localScale;
                target.SetSiblingIndex(t.GetSiblingIndex());
                copy.SetActive(true);
                if (body != null && next != null && !next.isKinematic)
                {
                    next.velocity = body.velocity;
                    next.angularVelocity = body.angularVelocity;
                }
                int kept = CopyFsmValues(old, copy);

                // Destroy temporary fitted frames and restore the original
                // renderers, colliders and wheel radius before moving anything.
                t.parent?.GetComponent<FittedModel>()?.Restore();
                foreach (var rule in old.GetComponentsInChildren<FittedModel>(true)) rule.Restore();
                foreach (var move in moves) move.item.SetParent(move.to, false);

                if (copy.GetComponent<NWH.VehiclePhysics2.VehicleController>() != null)
                    Garage.ReplaceInCarList(old, copy);
                else Garage.ReplaceInList("ArrayList_Items", old, copy);

                // Destroy is deferred. Unparent immediately so a car hot-reloaded
                // later this same frame cannot carry both old and new copies.
                try { OnReplaced?.Invoke(old, copy); }
                catch (Exception ex) { Plugin.Log.LogWarning("Paint transfer: " + ex.Message); }
                old.SetActive(false);
                t.SetParent(null, true);
                Object.Destroy(old);
                if (Plugin.VerboseLog.Value)
                    Plugin.Log.LogInfo($"Respawned '{copy.name}', kept {moves.Count} mounted item(s) and {kept} FSM values");
                return true;
            }
            catch (Exception ex)
            {
                if (moves != null)
                    foreach (var move in moves)
                        if (move.item != null && move.item.parent == move.to) move.item.SetParent(move.from, false);
                if (copy != null) { copy.SetActive(false); Object.Destroy(copy); }
                Plugin.Log.LogWarning($"Hot export kept '{old.name}' in place. {ex.Message}. Fix the export and try again.");
                return false;
            }
        }

        // Copy scalar state and vectors, never references back into the old
        // hierarchy. Authored item type, display name and tank capacity come
        // from the new build.
        private static int CopyFsmValues(GameObject old, GameObject copy)
        {
            int kept = 0;
            var targets = new Dictionary<long, PlayMakerFSM>();
            foreach (var pair in copy.GetComponent<ES3Prefab>().localRefs)
                if (pair.Key is PlayMakerFSM f && f != null) targets[pair.Value] = f;
            foreach (var pair in old.GetComponent<ES3Prefab>().localRefs)
            {
                if (!(pair.Key is PlayMakerFSM src) || src == null ||
                    !targets.TryGetValue(pair.Value, out var dst) || src.FsmName != dst.FsmName ||
                    src.FsmName == "ID" || src.FsmName == "ItemName") continue;
                try
                {
                    var a = src.FsmVariables;
                    var b = dst.FsmVariables;
                    if (a == null || b == null) continue;
                    foreach (var x in a.FloatVariables)
                    {
                        var y = b.FindFsmFloat(x.Name);
                        if (y == null || x.Name == "LiquidCapacity") continue;
                        var cap = x.Name == "Liquid" ? b.FindFsmFloat("LiquidCapacity") : null;
                        y.Value = cap != null ? Mathf.Min(x.Value, cap.Value) : x.Value;
                        kept++;
                    }
                    foreach (var x in a.IntVariables)
                    {
                        var y = b.FindFsmInt(x.Name);
                        if (y != null) { y.Value = x.Value; kept++; }
                    }
                    foreach (var x in a.BoolVariables)
                    {
                        var y = b.FindFsmBool(x.Name);
                        if (y != null) { y.Value = x.Value; kept++; }
                    }
                    foreach (var x in a.StringVariables)
                    {
                        var y = b.FindFsmString(x.Name);
                        if (y != null) { y.Value = x.Value; kept++; }
                    }
                    foreach (var x in a.Vector3Variables)
                    {
                        var y = b.FindFsmVector3(x.Name);
                        if (y != null) { y.Value = x.Value; kept++; }
                    }
                }
                catch (Exception ex) { Plugin.Log.LogWarning($"Hot export '{src.FsmName}' state: {ex.Message}"); }
            }
            return kept;
        }
    }
}
