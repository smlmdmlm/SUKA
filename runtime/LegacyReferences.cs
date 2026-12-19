using System.Collections.Generic;

namespace Apocars
{
    // One map per prefab, rebuilt when its authored hierarchy changes. The
    // old path grammar could collapse "x#1" and a second sibling named "x".
    // Never guess which scene object a collision belonged to.
    internal sealed class LegacyReferences
    {
        private readonly Dictionary<long, long> ids = new Dictionary<long, long>();
        internal readonly long Root;

        internal LegacyReferences(long root) { Root = root; }

        internal void Add(long legacy, long current)
        {
            if (ids.ContainsKey(legacy)) ids[legacy] = 0;
            else ids.Add(legacy, current);
        }

        // ES3 passes a temporary dictionary to ApplyReferences. Return the
        // original instance on ordinary SUKA loads, and a copy only for a
        // confirmed older Apocars map. Never change scene IDs or file bytes.
        internal Dictionary<long, long> Translate(Dictionary<long, long> saved)
        {
            if (saved == null || !saved.ContainsKey(Root) ||
                !ids.TryGetValue(Root, out long currentRoot) || currentRoot == 0 ||
                saved.ContainsKey(currentRoot)) return saved;
            var result = new Dictionary<long, long>(saved);
            foreach (var pair in saved)
                if (ids.TryGetValue(pair.Key, out long key) && key != 0 && !result.ContainsKey(key))
                    result.Add(key, pair.Value);
            return result;
        }
    }
}
