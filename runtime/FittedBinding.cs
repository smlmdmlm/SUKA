using System;
using UnityEngine;

namespace Apocars
{
    // Unity can create a vehicle through ES3, a spawner or a hot export. Keep
    // the variant arrays on the inactive template. Live hinges only read them.
    // The chosen variant, overlays and stock renderer state belong to each copy.
    public sealed partial class FittedModel
    {
        // The shift joint is a direct vehicle child, but its socket owns the item.
        private Transform Socket => lever ? transform.Find("hinge_gearlever") : transform;
        public string vehicleId;
        [NonSerialized] internal Variant[] variants;

        private static string AssetId(string name)
        {
            int cut = name.IndexOf("(Clone)", StringComparison.Ordinal);
            return (cut < 0 ? name : name.Substring(0, cut)).Trim();
        }

        internal bool BindTemplate()
        {
            if (variants != null && variants.Length != 0) return true;
            var car = transform.parent;
            if (car == null) return false;
            string id = string.IsNullOrEmpty(vehicleId) ? AssetId(car.name) : vehicleId;
            if (!Garage.Templates.TryGetValue("vehicle/" + id, out var template) || template == null) return false;
            var mount = template.transform.Find(name);
            var source = mount != null ? mount.GetComponent<FittedModel>() : null;
            if (source == null || source.variants == null || source.variants.Length == 0) return false;
            vehicleId = id;
            bumper = source.bumper;
            wheel = source.wheel;
            seat = source.seat;
            lever = source.lever;
            hinged = source.hinged;
            variants = source.variants;
            return true;
        }

        // Refit also covers a loader that omitted or disabled a component.
        // Match direct vehicle children only, never hinges on a nested item.
        internal static void RebindVehicle(GameObject car)
        {
            string key = "vehicle/" + AssetId(car.name);
            if (!Garage.Templates.TryGetValue(key, out var template) || template == null || template == car) return;
            int expected = 0, bound = 0;
            foreach (var source in template.GetComponentsInChildren<FittedModel>(true))
            {
                if (source.transform.parent != template.transform || source.variants == null) continue;
                expected++;
                var mount = car.transform.Find(source.name);
                if (mount == null) continue;
                var live = mount.GetComponent<FittedModel>() ?? mount.gameObject.AddComponent<FittedModel>();
                if (!live.BindTemplate()) continue;
                live.enabled = true;
                live.nextCheck = 0f;
                bound++;
            }
            if (expected == 0) return;
            if (bound < expected) Plugin.Log.LogWarning($"Fitted GLB {car.name}: only {bound}/{expected} mounts bound");
            else if (Plugin.VerboseLog.Value) Plugin.Log.LogInfo($"Fitted GLB {car.name}: {bound}/{expected} mounts bound");
        }

        private Variant Match(string item)
        {
            int index = AttachmentRules.Select(item, variants, Part.IsVanilla);
            return index < 0 ? null : variants[index];
        }

        private string lastStatus, lastItem;

        private void Trace(string status, string item = null)
        {
            if (!Plugin.VerboseLog.Value || (status == lastStatus && item == lastItem)) return;
            lastStatus = status;
            lastItem = item;
            Plugin.Log.LogInfo($"Fitted GLB {transform.parent?.name}/{name}: {item ?? "-"} {status}");
        }

        private Transform FindPart()
        {
            if (!BindTemplate()) { Trace("waiting for template rules"); return null; }
            var hinge = Socket;
            if (hinge == null) return null;
            string unmatched = null;
            for (int i = 0, count = hinge.childCount; i < count; i++)
            {
                var child = hinge.GetChild(i);
                if (!child.CompareTag("vehPart")) continue;
                unmatched = child.name;
                selected = Match(unmatched);
                if (selected != null) return child;
            }
            if (unmatched != null) Trace("no matching donor", unmatched);
            else { lastStatus = null; lastItem = null; }
            return null;
        }
    }
}
