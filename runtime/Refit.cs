using System;
using System.Collections.Generic;
using NWH.VehiclePhysics2;
using UnityEngine;

namespace Apocars
{
    internal static partial class Library
    {
        private static readonly Dictionary<GameObject, float> Refits = new Dictionary<GameObject, float>();

        internal static void QueueRefit(GameObject go, float delay) => Refits[go] = Time.time + delay;

        private static void ProcessRefits()
        {
            if (Refits.Count == 0) return;
            float now = Time.time;
            // Group a car and its parts in the same pass, even when individual
            // Start callbacks were spread over several frames of a save load.
            List<GameObject> ready = null;
            foreach (var job in Refits)
                if (job.Key == null || job.Value <= now) (ready ??= new List<GameObject>()).Add(job.Key);
            if (ready == null) return;
            var done = new HashSet<GameObject>();
            foreach (var go in ready)
            {
                if (!Refits.Remove(go) || go == null || !go.activeInHierarchy) continue;
                try
                {
                    bool car = go.GetComponent<VehicleController>() != null;
                    if (!car)
                    {
                        if (!go.CompareTag("vehPart") || go.transform.parent == null) continue;
                        var owner = go.GetComponentInParent<VehicleController>();
                        if (owner == null || Refits.ContainsKey(owner.gameObject)) continue;
                    }
                    if (car)
                    {
                        try { FittedModel.RebindVehicle(go); }
                        catch (Exception ex) { Plugin.Log.LogWarning($"Fitted GLB {go.name}: {ex.Message}"); }
                    }
                    int lookups = 0, fitted = 0;
                    var fsms = go.GetComponentsInChildren<PlayMakerFSM>(true);
                    if (car)
                    {
                        foreach (var f in fsms)
                        {
                            if (f == null || f.Fsm == null || !f.Fsm.Initialized ||
                                !f.FsmName.StartsWith("get", StringComparison.OrdinalIgnoreCase) ||
                                OnPart(f.transform, go.transform)) continue;
                            var state = f.Fsm.ActiveStateName;
                            if (string.IsNullOrEmpty(state) || state == "wait") continue;
                            try { f.Fsm.SetState(state); lookups++; }
                            catch (Exception ex) { Plugin.Log.LogWarning($"Refit lookup {f.FsmName}: {ex.Message}"); }
                        }
                    }
                    foreach (var f in fsms)
                    {
                        if (f == null || f.FsmName != "CheckTag" || !f.CompareTag("vehPart") ||
                            f.Fsm == null || f.Fsm.GetState("vehPart") == null || !done.Add(f.gameObject)) continue;
                        Refits.Remove(f.gameObject);
                        if (f.GetComponent<GaragePartPhysics>() != null &&
                            f.Fsm.ActiveStateName == "vehPart" && f.GetComponent<Rigidbody>() == null) continue;
                        try { f.Fsm.SetState("vehPart"); fitted++; }
                        catch (Exception ex) { Plugin.Log.LogWarning($"Refit '{f.name}': {ex.Message}"); }
                    }
                    if (Plugin.VerboseLog.Value && (fitted > 0 || lookups > 0))
                        Plugin.Log.LogInfo($"Refit '{go.name}': {fitted} part(s), {lookups} refreshed lookup(s)");
                }
                catch (Exception ex) { Plugin.Log.LogWarning("Refit: " + ex.Message); }
            }
        }

        private static bool OnPart(Transform t, Transform root)
        {
            for (; t != null && t != root; t = t.parent)
                if (t.CompareTag("vehPart")) return true;
            return false;
        }
    }
}
