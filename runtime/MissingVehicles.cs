using System;
using ES3Internal;
using ES3Types;
using HarmonyLib;

namespace Apocars
{
    internal static class MissingVehicles
    {
        internal static void Patch(Harmony harmony)
        {
            // ES3File.Load<T> passes the decrypted value of a single cached key
            // to this non-generic method. Never edit ES3File.cache or the file on disk.
            var target = AccessTools.Method(typeof(ES3), "Deserialize",
                new[] { typeof(ES3Type), typeof(byte[]), typeof(ES3Settings) });
            if (target == null) throw new MissingMethodException("ES3.Deserialize(ES3Type, byte[], ES3Settings)");
            harmony.Patch(target, prefix: new HarmonyMethod(typeof(MissingVehicles), nameof(BeforeRead)));
            Plugin.Log.LogInfo("Missing vehicle protection enabled for cached ES3 car lists.");
        }

        private static void BeforeRead(ES3Type __0, ref byte[] __1)
        {
            if (__0?.type != typeof(ES3PlayMaker.PMDataWrapper)) return;
            try
            {
                ES3ReferenceMgrBase mgr = null;
                bool Missing(long id, string asset)
                {
                    if (mgr == null) mgr = ES3ReferenceMgrBase.Current;
                    if (mgr == null)
                    {
                        Plugin.Log.LogWarning("No active Easy Save manager. Vehicle records left unchanged.");
                        return false;
                    }
                    if (mgr.GetPrefab(id, true) != null) return false;
                    // If the car was built but a new scene manager has not
                    // registered it yet, repair registration rather than skip it.
                    if (Garage.Templates.TryGetValue("vehicle/" + asset, out var template) && template != null)
                    {
                        var prefab = template.GetComponent<ES3Prefab>();
                        if (prefab != null && prefab.prefabId == id)
                        {
                            mgr.AddPrefab(prefab);
                            if (mgr.GetPrefab(id, true) != null) return false;
                        }
                    }
                    return true;
                }
                bool Prepare()
                {
                    if (Library.EnsureBuilt()) return true;
                    Plugin.Log.LogWarning("Vehicle templates are not ready. Passing the original car list to ES3. " +
                        "If any cars are missing, quit without saving.");
                    return false;
                }
                var filtered = VehicleList.Filter(__1, Garage.PrefabId,
                    VehicleList.WhenReady(Prepare, Missing), out var skipped);
                if (skipped != null)
                {
                    __1 = filtered;
                    Plugin.Log.LogWarning($"Skipped {skipped.Count} unavailable Apocars vehicle(s) on load: " +
                        string.Join(", ", skipped) + ". Saving will omit them. Quit without saving to reinstall them.");
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("Could not check the vehicle list. Using original ES3 data: " + e.Message);
            }
        }
    }
}
