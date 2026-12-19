using System;
using System.Collections.Generic;
using ES3Internal;
using HarmonyLib;

namespace Apocars
{
    internal static class PrefabCompatibility
    {
        internal static readonly Dictionary<long, LegacyReferences> Maps = new Dictionary<long, LegacyReferences>();
        private static readonly Dictionary<long, string> Installed = new Dictionary<long, string>();
        private static bool scanned;

        internal static void Patch(Harmony harmony)
        {
            var apply = AccessTools.Method(typeof(ES3Prefab), "ApplyReferences", new[] { typeof(Dictionary<long, long>) });
            if (apply != null) harmony.Patch(apply, prefix: new HarmonyMethod(typeof(PrefabCompatibility), nameof(Translate)));
            else Plugin.Log.LogWarning("Legacy Apocars reference conversion unavailable.");

            // An item-only save need not contain a modded vehicle. ES3 can
            // request a loose part before the vehicle wrapper or sceneLoaded.
            var get = AccessTools.Method(typeof(ES3ReferenceMgrBase), "GetPrefab", new[] { typeof(long), typeof(bool) });
            if (get != null) harmony.Patch(get, postfix: new HarmonyMethod(typeof(PrefabCompatibility), nameof(Resolve)));
            else Plugin.Log.LogWarning("Early ES3 part lookup unavailable.");
        }

        internal static void Discovered(string id)
        {
            foreach (var key in new[] { "vehicle/" + id, "part/" + id })
                Installed[Garage.PrefabId(key)] = key;
        }

        private static void Resolve(ES3ReferenceMgrBase __instance, long __0, ref ES3Prefab __result)
        {
            if (__result != null || Library.Preparing) return;
            try
            {
                if (!scanned) { Library.Scan(); scanned = true; }
                if (!Installed.TryGetValue(__0, out var key)) return;
                if (!Garage.Templates.ContainsKey(key)) Library.EnsureBuilt();
                if (!Garage.Templates.TryGetValue(key, out var root) || root == null) return;
                var prefab = root.GetComponent<ES3Prefab>();
                if (prefab == null || prefab.prefabId != __0) return;
                __instance.AddPrefab(prefab);
                __result = prefab;
            }
            catch (Exception ex) { Plugin.Log.LogWarning("Early template lookup: " + ex.Message); }
        }

        private static void Translate(ES3Prefab __instance, ref Dictionary<long, long> __0)
        {
            if (!Maps.TryGetValue(__instance.prefabId, out var map)) return;
            var converted = map.Translate(__0);
            if (ReferenceEquals(converted, __0)) return;
            if (Plugin.VerboseLog.Value)
                Plugin.Log.LogInfo($"Apocars '{__instance.name}': translated {converted.Count - __0.Count} local references");
            __0 = converted;
        }
    }
}
