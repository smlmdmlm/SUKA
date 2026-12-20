using System.Collections.Generic;
using UnityEngine;
using NWH.VehiclePhysics2;

namespace Apocars
{
    // One observer on the hand. Only a held vehicle part needs a proximity
    // query. Leave the game's grip, ground, interaction and attachment triggers alone.
    internal sealed class HeldPartContacts : MonoBehaviour
    {
        private static Transform player;
        private static HeldPartContacts hand;
        private Transform item;
        private readonly List<Collider> solids = new List<Collider>();
        private readonly List<(Collider part, Collider car)> ignored = new List<(Collider, Collider)>();
        private Collider[] hits = new Collider[96];

        internal static void Discover()
        {
            if (hand != null && hand.isActiveAndEnabled) return;
            var go = GameObject.FindWithTag("Player");
            if (go == null || go.transform == player) return;
            player = go.transform;
            foreach (var t in player.GetComponentsInChildren<Transform>(true))
                if (t.name == "Hand") Watch(t);
            var view = Camera.main;
            if (view != null && !view.transform.IsChildOf(player))
                foreach (var t in view.transform.GetComponentsInChildren<Transform>(true))
                    if (t.name == "Hand") Watch(t);
        }

        internal static void Watch(Transform t)
        {
            var watcher = t.GetComponent<HeldPartContacts>();
            hand = watcher != null ? watcher : t.gameObject.AddComponent<HeldPartContacts>();
        }

        private void OnEnable() => Refresh();
        private void OnTransformChildrenChanged() { if (isActiveAndEnabled) Refresh(); }
        private void OnDisable() => Release();

        private void Refresh()
        {
            Release();
            foreach (Transform child in transform)
            {
                if (!child.CompareTag("vehPart") && child.tag != "vehPartRemoved") continue;
                item = child;
                child.GetComponentsInChildren(true, solids);
                break;
            }
        }

        private void Release()
        {
            foreach (var pair in ignored)
                if (pair.part != null && pair.car != null && pair.part.gameObject.activeInHierarchy &&
                    pair.car.gameObject.activeInHierarchy)
                    Physics.IgnoreCollision(pair.part, pair.car, false);
            ignored.Clear();
            solids.Clear();
            item = null;
        }

        private static bool Solid(Collider c) => c != null && c.enabled && !c.isTrigger && c.gameObject.activeInHierarchy;

        private void FixedUpdate()
        {
            if (item == null || item.parent != transform)
            {
                if (ignored.Count > 0) Release();
                return;
            }
            var box = new Bounds();
            bool found = false;
            foreach (var c in solids)
            {
                if (!Solid(c) || !c.transform.IsChildOf(item)) continue;
                if (found) box.Encapsulate(c.bounds);
                else { box = c.bounds; found = true; }
            }
            if (!found) return;
            int n;
            while (true)
            {
                n = Physics.OverlapBoxNonAlloc(box.center, box.extents + Vector3.one * .35f,
                    hits, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
                if (n < hits.Length || hits.Length >= 768) break;
                hits = new Collider[hits.Length * 2];
            }
            for (int i = 0; i < n; i++)
            {
                var other = hits[i];
                hits[i] = null;
                if (!Solid(other) || other.transform.IsChildOf(item)) continue;
                var body = other.attachedRigidbody;
                if (body == null || body.GetComponent<VehicleController>() == null) continue;
                foreach (var c in solids)
                {
                    if (!Solid(c) || !c.transform.IsChildOf(item) || Physics.GetIgnoreCollision(c, other)) continue;
                    Physics.IgnoreCollision(c, other, true);
                    if (ignored.Count == 0 && Plugin.VerboseLog.Value)
                        Plugin.Log.LogInfo($"Held part {item.name}: shielding contact with {body.name}");
                    ignored.Add((c, other));
                }
            }
        }
    }
}
