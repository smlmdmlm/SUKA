using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NWH.VehiclePhysics2;
using UnityEngine;

namespace CarRecolorizator
{
    internal static partial class Store
    {
        // Use the ordinary paint codec in memory. A garage copy must not inherit
        // another object's Easy Save IDs, previous IDs, or matching coordinates.
        internal static string WriteGarageRecord(CarRec record)
        {
            var portable = new CarRec { model = record.model, mats = record.mats, decor = record.decor,
                                        stance = record.stance, poses = record.poses };
            string text = Format(new[] { portable });
            ValidateGarageLooks(text);
            return text;
        }

        internal static void ValidateGarageLooks(string text)
        {
            if (!string.IsNullOrEmpty(text)) ReadGarageRecord(text);
        }

        private static void LocalAsset(string path, bool skin = false)
        {
            // Validate both Windows and Unix separators, even for imported builds.
            if (string.IsNullOrEmpty(path) || path.Contains(":") || path.Any(char.IsControl) ||
                path.Replace('\\','/').Split('/').Any(s => s.Length == 0 || s.TrimEnd(' ', '.').Length == 0))
                throw new InvalidDataException("Garage builds require local files in carmodels or carskins. Remove web skins first.");
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (skin ? (ext != ".png" && ext != ".jpg" && ext != ".jpeg") : ext != ".glb")
                throw new InvalidDataException("Unsupported model or skin in garage build.");
        }

        internal static CarRec ReadGarageRecord(string text)
        {
            if (string.IsNullOrEmpty(text) || text.Length > 4194304 ||
                !text.StartsWith("CarPaint\t1\ncar\t-\t", StringComparison.Ordinal))
                throw new InvalidDataException("Invalid garage paint header or size.");
            var rows = new List<CarRec>();
            Parse(text, rows, out int bad, out var invalid);
            if (bad != 0 || rows.Count != 1 || string.IsNullOrWhiteSpace(rows[0].model) ||
                rows[0].previousIds.Count != 0 || rows[0].exactOnly)
                throw new InvalidDataException("Damaged garage paint record.");
            var rec = rows[0];
            foreach (var m in rec.mats)
            {
                if (m.model != null) LocalAsset(m.model);
                if (m.skin != null) LocalAsset(m.skin, true);
            }
            foreach (var d in rec.decor) LocalAsset(d.path);
            foreach (var pose in rec.poses.Lines) LocalAsset(pose.Split('\t')[2]);
            return rec;
        }
    }

    internal partial class Recolorizator
    {
        internal string CaptureLooks(GameObject target)
        {
            var vc = target.GetComponent<VehicleController>();
            if (vc == null) return "";
            if (vc == car && pending.Count != 0)
                throw new InvalidOperationException("Apply or cancel pending painter changes first.");
            int id = vc.GetInstanceID();
            if (!states.ContainsKey(id) && stored.Count != 0) BindStored();
            if (!states.TryGetValue(id, out var state)) return "";
            return Store.WriteGarageRecord(ToRec(state));
        }

        internal void RestoreLooks(GameObject target, string data)
        {
            if (string.IsNullOrEmpty(data)) return;
            var vc = target.GetComponent<VehicleController>();
            var rec = Store.ReadGarageRecord(data);
            if (vc == null || !SameModel(rec.model, Model(vc)))
                throw new InvalidDataException("The saved paint belongs to a different vehicle.");
            Bind(vc, rec, "garage slot");
            nextSweep = 0f;
        }

        // Called after the car has left the world list, before deferred Destroy.
        // Keep a historical ID match for older saves. Never give a parked build
        // to an unrelated car that happens to be the same model or parked nearby.
        internal void ForgetLooks(GameObject target)
        {
            if (target == null) return;
            var vc = target.GetComponent<VehicleController>();
            if (vc == null) return;
            int id = vc.GetInstanceID();
            if (!states.TryGetValue(id, out var state)) return;
            states.Remove(id);
            live.Remove(id);
            uniqueCandidates.Remove(id);
            dirty = true;
            if (state.key != null && (state.paid.Count != 0 || state.decorPaid.Count != 0 ||
                state.savedStance.Active || state.poses.Count != 0))
            {
                var history = ToRec(state);
                history.exactOnly = true;
                stored.RemoveAll(x => x.key == history.key && SameModel(x.model, history.model));
                stored.Add(history);
            }
            ReleaseStance(state);
        }
    }
}
