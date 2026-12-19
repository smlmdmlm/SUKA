using System.Collections.Generic;
using UnityEngine;

namespace Apocars
{
    // These are children of the donor's PlayMaker-controlled "exhaust" object.
    // Move only their origins, including while inactive. Preserve emission and rotation.
    internal sealed class ExhaustSmoke
    {
        private readonly Transform group;
        private readonly List<(Transform emitter, Vector3 original, Vector3 offset)> outlets =
            new List<(Transform, Vector3, Vector3)>();

        internal ExhaustSmoke(Transform donor, Transform fittedGroup, Vector3[] offsets, int mask)
        {
            group = fittedGroup;
            for (int i = 0; i < offsets.Length; i++)
            {
                if ((mask & (1 << i)) == 0) continue;
                string path = "exhaust/ExhaustSmoke" + (i == 0 ? "" : $" ({i})");
                var emitter = donor.Find(path);
                if (emitter == null)
                {
                    Plugin.Log.LogWarning($"{donor.name}: missing {path}, skipped outlet {i + 1}");
                    continue;
                }
                outlets.Add((emitter, emitter.localPosition, offsets[i]));
            }
            Sync();
        }

        internal void Sync()
        {
            if (group == null) return;
            foreach (var outlet in outlets)
            {
                var t = outlet.emitter;
                if (t == null) continue;
                var parent = t.parent;
                if (parent == null) continue;
                var p = parent.InverseTransformPoint(group.TransformPoint(outlet.offset));
                if (p.sqrMagnitude < float.PositiveInfinity && t.localPosition != p) t.localPosition = p;
            }
        }

        internal void Restore()
        {
            foreach (var outlet in outlets)
                if (outlet.emitter != null) outlet.emitter.localPosition = outlet.original;
        }
    }
}
