using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using ES3Internal;

namespace Apocars
{
    // Optional Apocaspawner 2.0.10 integration. Its Catalog filters parented
    // vehicles unless the exact GameObject is in RegisteredTemplates._sources.
    internal static class SpawnerBridge
    {
        private static MethodInfo invalidate;
        private static FieldInfo sources, ids;
        private static bool dirty = true;
        private static bool warned;

        internal static void Changed() => dirty = true;

        // Start after BepInEx has loaded all plugins. No hard assembly reference.
        internal static void Install()
        {
            try
            {
                Type type = null;
                foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
                    if (assembly.GetName().Name == "Apocaspawner")
                    {
                        type = assembly.GetType("Apocaspawner.RegisteredTemplates", false);
                        if (type != null) break;
                    }
                if (type == null) return;
                const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
                sources = type.GetField("_sources", fields);
                ids = type.GetField("_prefabIds", fields);
                var ctor = type.GetConstructor(fields, null, Type.EmptyTypes, null);
                var catalog = type.Assembly.GetType("Apocaspawner.Catalog");
                var reset = catalog?.GetMethod("Invalidate", BindingFlags.Static | BindingFlags.Public |
                    BindingFlags.NonPublic, null, Type.EmptyTypes, null);
                if (sources?.FieldType != typeof(HashSet<GameObject>) || ids?.FieldType != typeof(HashSet<long>) ||
                    ctor == null || reset == null)
                {
                    Plugin.Log.LogWarning("Apocaspawner API differs. Using ES3 registration only.");
                    return;
                }
                new Harmony(Plugin.Guid + ".catalog").Patch(ctor,
                    postfix: new HarmonyMethod(typeof(SpawnerBridge), nameof(IncludeTemplates)));
                invalidate = reset;
                dirty = true;
                Plugin.Log.LogInfo("Apocaspawner template bridge active.");
            }
            catch (Exception ex) { Warn(ex); }
        }

        private static void IncludeTemplates(object __instance)
        {
            try
            {
                if (!Library.Preparing) Garage.Reregister();
                var set = (HashSet<GameObject>)sources.GetValue(__instance);
                var known = (HashSet<long>)ids.GetValue(__instance);
                int added = 0, vehicles = 0;
                foreach (var pair in Garage.Templates)
                {
                    var go = pair.Value;
                    if (go == null) continue;
                    var prefab = go.GetComponent<ES3Prefab>();
                    if (prefab == null || prefab.prefabId == 0) continue;
                    if (set.Add(go)) added++;
                    known.Add(prefab.prefabId);
                    if (pair.Key.StartsWith("vehicle/", StringComparison.Ordinal)) vehicles++;
                }
                Plugin.Log.LogInfo($"Apocaspawner: supplied {vehicles} SUKA vehicle templates, {added} missing sources added including parts.");
            }
            catch (Exception ex) { Warn(ex); }
        }

        internal static void Tick()
        {
            if (!dirty || Library.Preparing) return;
            try
            {
                if (dirty && invalidate != null) invalidate.Invoke(null, null);
            }
            catch (Exception ex) { Warn(ex); }
            finally { dirty = false; }
        }

        private static void Warn(Exception e)
        {
            if (warned) return;
            warned = true;
            Plugin.Log.LogWarning("Spawner registration: " + e);
        }
    }
}
