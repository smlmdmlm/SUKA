using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using ES3Internal;
using UnityEngine;
using Row = System.Collections.Generic.Dictionary<string, object>;

namespace Apocars
{
    // One record per mounted prefab. No transforms, object IDs, control flags,
    // timers, global variables, driver state or authored capacities are copied.
    internal static class GarageValues
    {
        private static string Key(string name) =>
            (name ?? "").Replace(" ", "").Replace("_", "").Replace("-", "").ToLowerInvariant();

        private static bool Meter(string fsm, string name)
        {
            switch (Key(name))
            {
                case "liquid": return fsm == "liquidamount";
                case "condition": case "currentcondition": case "itemcondition":
                case "partcondition": case "enginecondition": case "wheelcondition":
                case "durability": case "currentdurability": case "wear":
                case "health": case "currenthealth": case "hp": case "hitpoints":
                case "oillevel": case "oilamount": case "motoroil": case "engineoil":
                case "coolantlevel": case "coolantamount": case "waterlevel":
                case "batterycharge": case "batterylevel":
                case "odometer": case "mileage": return true;
                case "value": case "amount": case "current":
                    return fsm == "condition" || fsm == "durability" || fsm == "health";
                case "oil": return fsm == "oil" || fsm == "oillevel" || fsm == "engine";
                case "charge": return fsm == "battery" || fsm == "batterycharge";
                case "coolant": return fsm == "coolant" || fsm == "radiator";
                default: return false;
            }
        }

        // Stable paths use equal-name sibling ordinals so extra overlays don't
        // change keys. Each installed item owns its own independent record.
        private static string PathTo(Transform node, Transform root)
        {
            if (node == root) return "";
            if (node == null || node.GetComponent<ES3Prefab>() != null || node.CompareTag("vehPart")) return null;
            string parent = PathTo(node.parent, root);
            if (parent == null) return null;
            string name = node.name;
            int index = 0;
            for (int i = 0; i < node.GetSiblingIndex(); i++)
                if (node.parent.GetChild(i).name == name) index++;
            return parent + "/" + name.Length + ":" + name + "#" + index;
        }

        internal static string Fuel(GameObject car)
        {
            var filler = car == null ? null : car.transform.Find("Fuel");
            if (filler == null) return null;
            foreach (var fsm in filler.GetComponents<PlayMakerFSM>())
            {
                if (fsm == null || fsm.FsmName != "LiquidAmount") continue;
                var amount = fsm.FsmVariables?.FindFsmFloat("Liquid");
                if (amount != null) return amount.Value.ToString("0.#", CultureInfo.InvariantCulture) + " L";
            }
            return null;
        }

        internal static string Capture(GameObject go) => Json.Write(Transfer(go, null), false);

        internal static void Apply(GameObject go, string data)
        {
            if (string.IsNullOrEmpty(data) || data == "{}") return;
            var saved = Json.Read(data) as Row ?? throw new FormatException("Invalid stored car values.");
            Transfer(go, saved);
            if (Plugin.Host != null) Plugin.Host.StartCoroutine(AfterStart(go, saved));
        }

        private static IEnumerator AfterStart(GameObject go, Row saved)
        {
            yield return null;
            if (go == null) yield break;
            try { Transfer(go, saved); }
            catch (Exception ex) { Plugin.Log.LogWarning("Garage value refresh: " + ex.Message); }
        }

        private static Row Transfer(GameObject go, Row saved)
        {
            var result = new Row();
            var counts = new Dictionary<string, int>();
            foreach (var fsm in go.GetComponentsInChildren<PlayMakerFSM>(true))
            {
                if (fsm == null || fsm.Fsm == null || fsm.FsmVariables == null) continue;
                string type = Key(fsm.FsmName);
                if (type == "id" || type == "itemname") continue;
                string path = PathTo(fsm.transform, go.transform);
                if (path == null) continue;
                string scope = path + "|" + fsm.FsmName;
                counts.TryGetValue(scope, out int index);
                counts[scope] = index + 1;
                string key = scope + "#" + index;
                var row = saved == null ? new Row() : Json.Obj(saved, key);
                if (row == null) continue;
                var vars = fsm.FsmVariables;
                foreach (var v in vars.FloatVariables)
                {
                    if (v == null || !Meter(type, v.Name)) continue;
                    string k = "f:" + v.Name;
                    float value = saved == null ? v.Value : (float)Json.Num(row, k, double.NaN);
                    if (float.IsNaN(value) || float.IsInfinity(value)) continue;
                    if (saved == null) row[k] = value;
                    else
                    {
                        if (Key(v.Name) == "liquid")
                        {
                            var cap = vars.FindFsmFloat("LiquidCapacity");
                            value = Mathf.Max(value, 0f);
                            if (cap != null && cap.Value > 0) value = Mathf.Min(value, cap.Value);
                        }
                        v.Value = value;
                    }
                }
                foreach (var v in vars.IntVariables)
                {
                    if (v == null || !Meter(type, v.Name)) continue;
                    string k = "i:" + v.Name;
                    if (saved == null) row[k] = v.Value;
                    else if (row.TryGetValue(k, out object n) && n is long i && i >= int.MinValue && i <= int.MaxValue)
                        v.Value = (int)i;
                }
                if (type == "condition")
                    foreach (var v in vars.BoolVariables)
                    {
                        if (v == null || (Key(v.Name) != "broken" && Key(v.Name) != "isbroken")) continue;
                        string k = "b:" + v.Name;
                        if (saved == null) row[k] = v.Value;
                        else if (row.TryGetValue(k, out object b) && b is bool flag) v.Value = flag;
                    }
                if (row.Count > 0) result[key] = row;
            }
            if (saved != null && saved.Count != result.Count)
                Plugin.Log.LogWarning($"Garage: {go.name} matched {result.Count}/{saved.Count} saved value groups.");
            return result;
        }
    }
}
