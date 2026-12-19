using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace CarRecolorizator
{
    /// Texture opacity. A shader multiplies texture by colour, so "less texture" is a copy of the texture blended toward
    /// white: the colour then shows through more. One copy is kept per painted part (the "owner") and rebuilt when the
    /// amount changes; copies nobody asks for any more are freed.
    internal static class Fade
    {
        private class Entry { public Texture src; public int pct = -1; public Texture2D tex; public float at, used; }

        private static readonly Dictionary<string, Entry> Made = new Dictionary<string, Entry>();
        private static readonly Dictionary<Texture, Color32[]> Source = new Dictionary<Texture, Color32[]>();   // pixels of a source texture, read once
        private static Color32[] scratch;

        /// True when a rebuild was postponed (dragging the slider): the caller applies again a moment later.
        public static bool Pending;

        /// Says the owner's copy is still in use.
        public static void Keep(string owner)
        {
            Entry e;
            if (Made.TryGetValue(owner, out e)) e.used = Time.realtimeSinceStartup;
        }

        /// Frees copies that have not been kept for a while.
        public static void Prune()
        {
            float now = Time.realtimeSinceStartup;
            foreach (var k in Made.Keys.ToList())
            {
                var e = Made[k];
                if (now - e.used < 8f) continue;
                if (e.tex != null) UnityEngine.Object.Destroy(e.tex);
                Made.Remove(k);
            }
            if (Source.Count > 6) Source.Clear();
        }

        public static Texture Get(string owner, Texture src, float opacity)
        {
            int pct = Mathf.Clamp(Mathf.RoundToInt(opacity * 100f), 1, 99);
            float now = Time.realtimeSinceStartup;
            Entry e;
            Made.TryGetValue(owner, out e);
            if (e != null) e.used = now;
            bool same = e != null && e.tex != null && e.src == src;
            if (same && e.pct == pct) return e.tex;
            if (same && now - e.at < 0.12f) { Pending = true; return e.tex; }   // at most ~8 rebuilds a second

            try
            {
                var px = Pixels(src);
                if (px == null) return src;
                int w = src.width, h = src.height;
                if (e == null) { e = new Entry(); Made[owner] = e; }
                e.used = now;
                if (e.tex == null || e.tex.width != w || e.tex.height != h)
                {
                    if (e.tex != null) UnityEngine.Object.Destroy(e.tex);
                    e.tex = new Texture2D(w, h, TextureFormat.RGBA32, true);
                    e.tex.wrapMode = src.wrapMode;
                    e.tex.filterMode = src.filterMode;
                    e.tex.anisoLevel = Mathf.Max(src.anisoLevel, 4);
                    e.tex.name = src.name + " (faded)";
                }
                if (scratch == null || scratch.Length != px.Length) scratch = new Color32[px.Length];
                int keep = pct;
                for (int i = 0; i < px.Length; i++)
                {
                    Color32 c = px[i];
                    scratch[i] = new Color32((byte)(255 - (255 - c.r) * keep / 100), (byte)(255 - (255 - c.g) * keep / 100), (byte)(255 - (255 - c.b) * keep / 100), c.a);
                }
                e.tex.SetPixels32(scratch);
                e.tex.Apply(true);
                e.src = src; e.pct = pct; e.at = now;
                return e.tex;
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning("CarRecolorizator: texture opacity failed for '" + src.name + "': " + ex.Message);
                return src;
            }
        }

        /// The texture's pixels. Game textures can't be read directly, so they go through a render texture.
        private static Color32[] Pixels(Texture src)
        {
            Color32[] px;
            if (Source.TryGetValue(src, out px)) return px;
            var t2 = src as Texture2D;
            if (t2 != null && t2.isReadable && t2.format == TextureFormat.RGBA32)
            {
                px = t2.GetPixels32();
            }
            else
            {
                int w = src.width, h = src.height;
                var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32);
                var prev = RenderTexture.active;
                var tmp = new Texture2D(w, h, TextureFormat.RGBA32, false);
                try
                {
                    Graphics.Blit(src, rt);
                    RenderTexture.active = rt;
                    tmp.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                    px = tmp.GetPixels32();
                }
                finally
                {
                    RenderTexture.active = prev;
                    RenderTexture.ReleaseTemporary(rt);
                    UnityEngine.Object.Destroy(tmp);
                }
            }
            Source[src] = px;
            return px;
        }
    }
}
