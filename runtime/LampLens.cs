using System.Collections.Generic;
using UnityEngine;

namespace Apocars
{
    // Only on fitted geometry. The game still owns the switch, beam, battery and damage.
    internal sealed class LampLens : MonoBehaviour
    {
        public Material[] off, on;

        internal static bool Emitting(Material m)
        {
            if (m == null || !m.HasProperty("_EmissionColor") || !m.IsKeywordEnabled("_EMISSION")) return false;
            var c = m.GetColor("_EmissionColor");
            return c.r > 0.001f || c.g > 0.001f || c.b > 0.001f;
        }

        internal static bool Prepare(GameObject group, Gltf glb, List<string> problems)
        {
            int count = 0;
            foreach (var renderer in group.GetComponentsInChildren<MeshRenderer>(true))
            {
                var off = renderer.sharedMaterials;
                var on = (Material[])off.Clone();
                bool changed = false;
                for (int i = 0; i < off.Length; i++)
                {
                    var src = off[i];
                    if (!Emitting(src) || !Gltf.Ours.Contains(src)) continue;
                    // Clone once per template. Never change a shared game material.
                    var dark = new Material(src) { name = src.name + " (off)" };
                    glb.Own(dark);
                    dark.DisableKeyword("_EMISSION");
                    dark.SetColor("_EmissionColor", Color.black);
                    off[i] = dark;
                    var map = src.HasProperty("_EmissionMap") ? src.GetTexture("_EmissionMap") : null;
                    if (map != null)
                    {
                        var lit = new Material(src) { name = src.name + " (on)" };
                        glb.Own(lit);
                        lit.mainTexture = map;
                        lit.color = Color.white;
                        on[i] = lit;
                    }
                    changed = true;
                }
                if (!changed) continue;
                var lens = renderer.gameObject.AddComponent<LampLens>();
                lens.off = off;
                lens.on = on;
                renderer.sharedMaterials = off;
                count++;
            }
            if (count == 0) problems.Add($"{group.name}: no custom emissive material for follow_light");
            return count > 0;
        }

        internal void Show(bool lit)
        {
            var r = GetComponent<MeshRenderer>();
            if (r != null) r.sharedMaterials = lit ? on : off;
        }
    }

    internal sealed class LampState
    {
        private readonly Transform hinge, donor;
        private readonly LampLens[] lenses;
        private readonly List<MeshRenderer> stock;
        private readonly List<Light> beams = new List<Light>();
        private readonly List<Material> sampledMaterials = new List<Material>();
        private bool? last;
        private float refresh, nextSample;

        internal LampState(Transform hinge, Transform donor, GameObject model, List<MeshRenderer> stock)
        {
            this.hinge = hinge;
            this.donor = donor;
            this.stock = stock;
            lenses = model.GetComponentsInChildren<LampLens>(true);
        }

        private void FindLights(Transform node)
        {
            if (node != hinge && node != donor)
            {
                string nodeName = node.name;
                if (nodeName == FittedModel.FrameName || nodeName == "mm_model" ||
                    nodeName.Contains("(Clone)") || node.GetComponent<Rigidbody>() != null) return;
            }
            var light = node.GetComponent<Light>();
            if (light != null) beams.Add(light);
            for (int i = 0, count = node.childCount; i < count; i++) FindLights(node.GetChild(i));
        }

        internal void Update()
        {
            float now = Time.unscaledTime;
            if (now < nextSample) return;
            nextSample = now + 0.05f;
            if (now >= refresh)
            {
                refresh = now + 1f;
                beams.Clear();
                FindLights(hinge);
            }
            bool lit = false;
            if (beams.Count > 0)
            {
                foreach (var b in beams)
                    if (b != null && b.isActiveAndEnabled && b.intensity > 0.001f && b.range > 0f)
                    { lit = true; break; }
            }
            else
            {
                // Some donors only toggle an emissive stock lens.
                foreach (var r in stock)
                {
                    if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                    // Refresh the contents each sample to detect stock material swaps,
                    // while reusing the list instead of allocating an array at 20 Hz.
                    r.GetSharedMaterials(sampledMaterials);
                    foreach (var mat in sampledMaterials)
                        if (LampLens.Emitting(mat)) { lit = true; break; }
                    if (lit) break;
                }
            }
            if (last == lit) return;
            last = lit;
            foreach (var lens in lenses) if (lens != null) lens.Show(lit);
            if (Plugin.VerboseLog.Value)
                Plugin.Log.LogInfo($"Headlight {hinge.name}/{donor.name}: {(lit ? "ON" : "OFF")}, {beams.Count} native lights, {lenses.Length} lens renderers");
        }
    }
}
