using System;
using System.Collections.Generic;

namespace Apocars
{
    // Unity copies these values from the inactive prefab. A fallback is
    // deliberately separate from an exact list, so order never masks a match.
    [Serializable]
    internal class DonorGroup
    {
        public string[] donors;
        public bool anyBumper;
    }

    internal static class AttachmentRules
    {
        internal static bool AnyBumper(string kind, object spec, bool legacy = true) =>
            kind == "bumper" && Json.Bool(spec, "any_bumper",
                legacy && Json.Arr(spec, "donors") == null && Json.Arr(spec, "variants") == null);

        internal static string[] Names(string primary, object spec)
        {
            var names = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            void Add(string name)
            {
                if (!string.IsNullOrWhiteSpace(name) && seen.Add(name.Trim())) names.Add(name.Trim());
            }
            Add(primary);
            var extra = Json.Arr(spec, "donors");
            if (extra != null) foreach (var name in extra) Add(name as string);
            return names.ToArray();
        }

        internal static bool MatchesSlot(string car, string node, string kind, string targetCar, string targetSlot, string targetType) =>
            !string.IsNullOrEmpty(node) && node == targetSlot &&
            string.Equals(car, targetCar, StringComparison.OrdinalIgnoreCase) &&
            (kind == "window" ? "windshield" : kind) == targetType;

        // A stock item can be called "bumper_1(Clone)234" after saving.
        // Match whole names, avoiding substring allocations for exact matches.
        internal static int Select(string item, DonorGroup[] groups, Func<string, bool> vanilla)
        {
            if (string.IsNullOrEmpty(item) || groups == null) return -1;
            int cut = item.IndexOf("(Clone)", StringComparison.Ordinal);
            int start = 0, end = cut >= 0 ? cut : item.Length;
            while (start < end && char.IsWhiteSpace(item[start])) start++;
            while (end > start && char.IsWhiteSpace(item[end - 1])) end--;
            if (start == end) return -1;
            int fallback = -1;
            for (int i = 0; i < groups.Length; ++i)
            {
                var group = groups[i];
                if (group == null) continue;
                if (group.anyBumper)
                {
                    if (fallback < 0) fallback = i;
                    continue;
                }
                if (group.donors == null) continue;
                foreach (string donor in group.donors)
                    if (donor != null && donor.Length == end - start &&
                        string.Compare(item, start, donor, 0, donor.Length, StringComparison.OrdinalIgnoreCase) == 0)
                        return i;
            }
            // Stock bumpers pass the game's hinge ID check. Never overwrite
            // an independent custom part with the catch-all fitted model.
            return fallback >= 0 && vanilla(item.Substring(start, end - start)) ? fallback : -1;
        }
    }

    // The chassis and its sidecars are written as separate GLB/Lua pairs.
    // Wait for the same pair on consecutive polls before rebuilding anything.
    internal struct ExportWatch
    {
        private (DateTime lua, DateTime model) committed, observed;
        private bool settling;

        internal void Commit((DateTime lua, DateTime model) stamp)
        {
            committed = stamp;
            settling = false;
        }

        internal bool Ready((DateTime lua, DateTime model) stamp)
        {
            if (stamp == committed) { settling = false; return false; }
            if (settling && stamp == observed) return true;
            observed = stamp;
            settling = true;
            return false;
        }
    }
}
