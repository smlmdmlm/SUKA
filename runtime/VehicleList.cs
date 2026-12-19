using System;
using System.Collections.Generic;
using System.Globalization;

namespace Apocars
{
    internal static class VehicleList
    {
        // The check runs once per matching wrapper, never for vanilla-only or
        // item lists. A delayed registry is not evidence that a mod was removed.
        internal static Func<long, string, bool> WhenReady(Func<bool> prepare,
            Func<long, string, bool> unavailable)
        {
            bool? ready = null;
            return (id, asset) => (ready ??= prepare()) && unavailable(id, asset);
        }

        // PMDataWrapper is used by many PlayMaker actions. Only accept the
        // standalone array of serialized vehicles used by newGOArray_Cars.
        internal static byte[] Filter(byte[] bytes, Func<string, long> prefabId,
            Func<long, string, bool> unavailable, out List<string> skipped)
        {
            skipped = null;
            if (bytes == null || bytes.Length < 64) return bytes;
            int start = bytes[0] == 239 && bytes[1] == 187 && bytes[2] == 191 ? 3 : 0;
            var wrapper = new SaveSlice(bytes, start, bytes.Length);
            if (wrapper.First != '{' || wrapper.Field("objs").Text() != "null" ||
                wrapper.Field("arrays").Text() != "null" || wrapper.Field("obj").Text() != "null") return bytes;
            // Reject other arrays (notably the much larger items list) before walking them.
            var head = wrapper.Field("array", tail: true);
            if (head.First != '[') return bytes;
            var first = new SaveSlice(bytes, head.Start+1, head.End);
            if (first.First == '{')
            {
                string firstTag = first.Field("tag").Text();
                if (firstTag != null && firstTag != "Vehicle") return bytes;
            }
            var cars = head.Items(out var array);
            var candidates = new List<(int index, long id, string asset)>();
            for (int i = 0; i < cars.Count; i++)
            {
                var car = cars[i];
                if (car.First != '{')
                {
                    if (car.Text() == "null") continue;
                    return bytes;
                }
                car.VehicleFields(out var type, out var prefab, out var tag, out var savedName);
                if (type.Text() != "GameObject") return bytes;
                if (prefab.First != '{') continue; // preserve reference-only entries
                if (tag.Text() != "Vehicle") return bytes;
                string name = savedName.Text();
                if (string.IsNullOrEmpty(name) || !long.TryParse(prefab.Field("prefabId").Text(),
                    NumberStyles.None, CultureInfo.InvariantCulture, out long id)) continue;
                int clone = name.IndexOf("(Clone)", StringComparison.Ordinal);
                string asset = clone > 0 ? name.Substring(0, clone) : name;
                if (id == prefabId("vehicle/" + asset)) candidates.Add((i, id, asset));
            }
            if (candidates.Count == 0) return bytes;
            var missing = new Dictionary<long, bool>();
            List<string> removed = null;
            // Compact kept slices in one pass, even when many copies of one
            // missing vehicle alternate with surviving records.
            int read = 0, write = 0;
            foreach (var c in candidates)
            {
                if (!missing.TryGetValue(c.id, out bool skip))
                    missing[c.id] = skip = unavailable(c.id, c.asset);
                if (!skip) continue;
                if (removed == null) removed = new List<string>();
                removed.Add(c.asset);
                while (read < c.index) cars[write++] = cars[read++];
                read++;
            }
            if (removed == null) return bytes;
            while (read < cars.Count) cars[write++] = cars[read++];
            cars.RemoveRange(write, cars.Count - write);
            skipped = removed;
            return array.ReplaceItems(cars);
        }
    }
}
