using System;
using System.Collections.Generic;
using System.Globalization;
using ES3Internal;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Apocars
{
    // Easy Save uses a prefab-local ID to find the corresponding object on a
    // newly instantiated car. The scene manager owns the per-instance IDs.
    internal static class VehicleReferences
    {
        internal static ES3RefIdDictionary Build(string key, Transform root)
        {
            var refs = new ES3RefIdDictionary();
            var used = new HashSet<long>();
            string prefix = "local/v1/" + key + "/";

            long OldId(string path) => Garage.PrefabId(key + "|" + path);
            var aliases = new LegacyReferences(OldId(""));
            void Record(Object obj, string path, string oldPath)
            {
                long id = Garage.PrefabId(prefix + path);
                if (id == 0 || !used.Add(id))
                    throw new InvalidOperationException($"Duplicate or invalid local ID for {key} at {path}");
                refs.Add(obj, id);
                aliases.Add(OldId(oldPath), id);
            }

            // Length prefixes distinguish names containing '/' or '#'. Count
            // only equal names/types so an unrelated new child cannot renumber
            // all later hinges. Never use a Unity instance ID or clone suffix.
            string Segment(Dictionary<string, int> counts, string name, out string oldName)
            {
                counts.TryGetValue(name, out int index);
                counts[name] = index + 1;
                oldName = index == 0 ? name : name + "#" + index.ToString(CultureInfo.InvariantCulture);
                return name.Length.ToString(CultureInfo.InvariantCulture) + ":" + name + "#" +
                       index.ToString(CultureInfo.InvariantCulture);
            }

            void Visit(Transform node, string path, string oldPath)
            {
                Record(node.gameObject, path + "/go", oldPath);
                Record(node, path + "/transform", oldPath + ":" + node.GetType().FullName);
                var types = new Dictionary<string, int>(StringComparer.Ordinal);
                foreach (var component in node.GetComponents<Component>())
                {
                    if (component == null || component is Transform) continue;
                    string segment = Segment(types, component.GetType().FullName, out string oldType);
                    Record(component, path + "/component/" + segment, oldPath + ":" + oldType);
                }
                var names = new Dictionary<string, int>(StringComparer.Ordinal);
                foreach (Transform child in node)
                {
                    string segment = Segment(names, child.name, out string oldName);
                    Visit(child, path + "/child/" + segment, oldPath + "/" + oldName);
                }
            }

            // Run once on the final, inactive template. This includes inactive
            // mount points but excludes world items and per-player overlays.
            Visit(root, "root", "");
            PrefabCompatibility.Maps[Garage.PrefabId(key)] = aliases;
            return refs;
        }
    }

    // Only installed when VerboseLog is enabled at template build time.
    // Read the cloned dictionary without assigning IDs or modifying the save.
    internal sealed class AttachmentTrace : MonoBehaviour
    {
        private string previous;
        private float nextCheck;

        private void LateUpdate()
        {
            if (!Plugin.VerboseLog.Value || Time.unscaledTime < nextCheck) return;
            nextCheck = Time.unscaledTime + 2f;
            try
            {
                var prefab = GetComponent<ES3Prefab>();
                var refs = prefab.localRefs;
                int total = 0, mapped = 0, registered = 0;
                var manager = ES3ReferenceMgrBase.Current;
                var fitted = new List<string>();
                foreach (Transform hinge in transform)
                {
                    if (!hinge.name.StartsWith("hinge_", StringComparison.Ordinal)) continue;
                    total++;
                    if (refs != null && refs.ContainsKey(hinge) && refs.ContainsKey(hinge.gameObject)) mapped++;
                    long sceneId = manager == null ? -1L : manager.Get(hinge);
                    if (sceneId >= 0) registered++;
                    foreach (Transform item in hinge)
                    {
                        if (!item.CompareTag("vehPart")) continue;
                        fitted.Add($"{hinge.name}[{sceneId}]={item.name}");
                    }
                }
                string state = $"{name} [{GetInstanceID()}]: local refs {refs?.Count ?? 0}, mapped hinges {mapped}/{total}, scene IDs {registered}/{total}, " +
                    "fitted " + (fitted.Count == 0 ? "(none)" : string.Join(", ", fitted));
                if (state == previous) return;
                previous = state;
                if (mapped != total || refs == null || !refs.ContainsKey(transform))
                    Plugin.Log.LogWarning("ES3 clone mapping incomplete: " + state);
                else Plugin.Log.LogInfo("ES3 clone: " + state);
            }
            catch (Exception ex)
            {
                enabled = false;
                Plugin.Log.LogWarning("Attachment diagnostics stopped: " + ex.Message);
            }
        }
    }
}
