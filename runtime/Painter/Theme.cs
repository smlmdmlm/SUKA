using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace CarRecolorizator
{
    /// How the window looks: a colour theme, a font and a text size, built into a GUISkin once and rebuilt when one of them
    /// changes. The values live here while the window is open and are written to the config when it closes (so dragging the
    /// size slider doesn't write the file at every step). The skin is only put on for our own window.
    internal static class Theme
    {
        public static readonly string[] Names = { "Black", "White", "Mint", "Crimson", "Sky blue" };
        public const string DefaultName = "Black";          // dark mode

        public static string ThemeName = DefaultName;
        public static string FontName = "";                 // "" = the game's own font
        public static int FontSize;                         // 0 = as it is
        public static int WindowOpacity = 75;
        public static int WinW = 550, WinH = 550;
        public static Color Text = Color.white;

        private class Pal { public Color win, panel, btn, hover, active, text, accent, border, field, track; }

        private static Pal PalOf(string name)
        {
            Func<float, float, float, Color> c = (r, g, b) => new Color(r, g, b, 1f);
            switch (name)
            {
                case "White":
                    return new Pal { win = c(.95f, .95f, .96f), panel = c(1f, 1f, 1f), btn = c(.88f, .88f, .90f), hover = c(.80f, .80f, .84f), active = c(.72f, .72f, .77f),
                        text = c(.10f, .10f, .12f), accent = c(.15f, .15f, .18f), border = c(.65f, .65f, .70f), field = c(1f, 1f, 1f), track = c(.78f, .78f, .82f) };
                case "Mint":
                    return new Pal { win = c(.90f, .97f, .93f), panel = c(.95f, .99f, .97f), btn = c(.74f, .91f, .83f), hover = c(.63f, .86f, .75f), active = c(.52f, .80f, .67f),
                        text = c(.07f, .22f, .16f), accent = c(.18f, .65f, .48f), border = c(.50f, .75f, .63f), field = c(.97f, 1f, .98f), track = c(.70f, .87f, .78f) };
                case "Crimson":
                    return new Pal { win = c(.16f, .05f, .08f), panel = c(.22f, .08f, .12f), btn = c(.40f, .12f, .18f), hover = c(.53f, .16f, .24f), active = c(.66f, .20f, .30f),
                        text = c(.98f, .88f, .90f), accent = c(.90f, .23f, .32f), border = c(.55f, .18f, .26f), field = c(.10f, .03f, .05f), track = c(.34f, .11f, .16f) };
                case "Sky blue":
                    return new Pal { win = c(.89f, .95f, .99f), panel = c(.95f, .98f, 1f), btn = c(.73f, .86f, .95f), hover = c(.61f, .80f, .93f), active = c(.50f, .73f, .90f),
                        text = c(.06f, .18f, .28f), accent = c(.17f, .56f, .84f), border = c(.50f, .70f, .85f), field = c(.97f, .99f, 1f), track = c(.68f, .82f, .92f) };
                default:    // Black
                    return new Pal { win = c(.08f, .08f, .09f), panel = c(.12f, .12f, .13f), btn = c(.18f, .18f, .20f), hover = c(.26f, .26f, .29f), active = c(.34f, .34f, .38f),
                        text = c(.92f, .92f, .93f), accent = c(.95f, .95f, .95f), border = c(.28f, .28f, .30f), field = c(.05f, .05f, .06f), track = c(.22f, .22f, .24f) };
            }
        }

        /// Width factor for fixed-width labels: they grow with the text size so bigger text isn't cut off.
        public static float Scale { get { return FontSize > 0 ? Mathf.Clamp(FontSize / 13f, 0.8f, 2.2f) : 1f; } }

        // ---------- config ----------

        public static void Load()
        {
            ThemeName = Array.IndexOf(Names, Plugin.ThemeName.Value) >= 0 ? Plugin.ThemeName.Value : DefaultName;
            FontName = Plugin.FontName.Value ?? "";
            FontSize = Mathf.Clamp(Plugin.FontSize.Value, 0, 40);
            WindowOpacity = Plugin.WindowOpacity.Value;
            WinW = Plugin.WinW.Value; WinH = Plugin.WinH.Value;
            dirty = true;
        }

        /// Writes what changed to the config file (only then).
        public static void Persist()
        {
            if (Plugin.ThemeName.Value != ThemeName) Plugin.ThemeName.Value = ThemeName;
            if (Plugin.FontName.Value != FontName) Plugin.FontName.Value = FontName;
            if (Plugin.FontSize.Value != FontSize) Plugin.FontSize.Value = FontSize;
            if (Plugin.WindowOpacity.Value != WindowOpacity) Plugin.WindowOpacity.Value = WindowOpacity;
            if (Plugin.WinW.Value != WinW) Plugin.WinW.Value = WinW;
            if (Plugin.WinH.Value != WinH) Plugin.WinH.Value = WinH;
        }

        // ---------- the skin ----------

        private static GUISkin skin;
        private static bool dirty = true;
        private static readonly Dictionary<string, Texture2D> Tex = new Dictionary<string, Texture2D>();
        private static readonly Dictionary<string, Font> Fonts = new Dictionary<string, Font>();

        public static void Invalidate() { dirty = true; }

        public static GUISkin Skin(GUISkin baseSkin)
        {
            if (skin == null || dirty)
            {
                try { Build(baseSkin); }
                catch (Exception e) { Plugin.Log.LogWarning("CarRecolorizator: could not build the theme: " + e.Message); skin = null; dirty = false; }
            }
            return skin != null ? skin : baseSkin;
        }

        private static Texture2D Box(Color fill, Color edge)
        {
            string key = ColorUtility.ToHtmlStringRGBA(fill) + ColorUtility.ToHtmlStringRGBA(edge);
            Texture2D t;
            if (Tex.TryGetValue(key, out t) && t != null) return t;
            t = new Texture2D(6, 6, TextureFormat.RGBA32, false);
            for (int y = 0; y < 6; y++)
                for (int x = 0; x < 6; x++)
                    t.SetPixel(x, y, (x == 0 || y == 0 || x == 5 || y == 5) ? edge : fill);
            t.filterMode = FilterMode.Point;
            t.hideFlags = HideFlags.HideAndDontSave;
            t.Apply();
            Tex[key] = t;
            return t;
        }

        private static void TextColors(GUIStyle st, Color text)
        {
            st.normal.textColor = text; st.hover.textColor = text; st.active.textColor = text; st.focused.textColor = text;
            st.onNormal.textColor = text; st.onHover.textColor = text; st.onActive.textColor = text; st.onFocused.textColor = text;
        }

        private static void Paint(GUIStyle st, Texture2D n, Texture2D h, Texture2D a, Color text, bool flatBorder)
        {
            st.normal.background = n; st.hover.background = h; st.active.background = a; st.focused.background = n;
            st.onNormal.background = n; st.onHover.background = h; st.onActive.background = a; st.onFocused.background = n;
            if (flatBorder) st.border = new RectOffset(2, 2, 2, 2);
            TextColors(st, text);
        }

        private static void Build(GUISkin baseSkin)
        {
            dirty = false;
            var p = PalOf(ThemeName);
            Text = p.text;
            if (skin != null) UnityEngine.Object.Destroy(skin);
            skin = UnityEngine.Object.Instantiate(baseSkin);
            skin.hideFlags = HideFlags.HideAndDontSave;

            p.win.a = WindowOpacity / 100f;
            Paint(skin.window, Box(p.win, p.border), Box(p.win, p.border), Box(p.win, p.border), p.text, true);
            Paint(skin.box, Box(p.panel, p.border), Box(p.panel, p.border), Box(p.panel, p.border), p.text, true);
            Paint(skin.button, Box(p.btn, p.border), Box(p.hover, p.border), Box(p.active, p.accent), p.text, true);
            Paint(skin.textField, Box(p.field, p.border), Box(p.field, p.accent), Box(p.field, p.accent), p.text, true);
            Paint(skin.textArea, Box(p.field, p.border), Box(p.field, p.accent), Box(p.field, p.accent), p.text, true);
            TextColors(skin.label, p.text);
            TextColors(skin.toggle, p.text);

            // sliders: a plain track and an accent coloured thumb (their sizes stay the skin's own)
            Paint(skin.horizontalSlider, Box(p.track, p.border), Box(p.track, p.border), Box(p.track, p.border), p.text, false);
            Paint(skin.horizontalSliderThumb, Box(p.accent, p.accent), Box(p.accent, p.accent), Box(p.accent, p.accent), p.text, false);
            Paint(skin.verticalScrollbar, Box(p.track, p.track), Box(p.track, p.track), Box(p.track, p.track), p.text, false);
            Paint(skin.verticalScrollbarThumb, Box(p.active, p.accent), Box(p.accent, p.accent), Box(p.accent, p.accent), p.text, false);
            Paint(skin.horizontalScrollbar, Box(p.track, p.track), Box(p.track, p.track), Box(p.track, p.track), p.text, false);
            Paint(skin.horizontalScrollbarThumb, Box(p.active, p.accent), Box(p.accent, p.accent), Box(p.accent, p.accent), p.text, false);

            // font and size: 0 / "" leave the game's own
            var font = FontOf(FontName);
            if (font != null) skin.font = font;
            if (FontSize > 0)
                foreach (var st in new[] { skin.label, skin.button, skin.toggle, skin.textField, skin.textArea, skin.box, skin.window })
                    st.fontSize = FontSize;
        }

        // ---------- fonts ----------

        private static string[] installed;

        public static string[] Installed()
        {
            if (installed == null)
            {
                try { installed = Font.GetOSInstalledFontNames().OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToArray(); }
                catch (Exception) { installed = new string[0]; }
            }
            return installed;
        }

        private static readonly string[] Common =
        {
            "Arial", "Segoe UI", "Calibri", "Verdana", "Tahoma", "Trebuchet MS", "Consolas", "Courier New", "Lucida Console",
            "Georgia", "Times New Roman", "Cambria", "Candara", "Comic Sans MS", "Impact",
        };

        /// The usual fonts that are installed on this computer.
        public static List<string> Curated()
        {
            var have = Installed();
            var list = new List<string>();
            foreach (var want in Common)
            {
                var hit = have.FirstOrDefault(n => string.Equals(n, want, StringComparison.OrdinalIgnoreCase));
                if (hit != null) list.Add(hit);
            }
            return list;
        }

        private static Font FontOf(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            try
            {
                Font f;
                if (Fonts.TryGetValue(name, out f) && f != null) return f;
                f = Font.CreateDynamicFontFromOSFont(name, 13);
                Fonts[name] = f;
                return f;
            }
            catch (Exception e) { Plugin.Log.LogWarning("CarRecolorizator: font '" + name + "': " + e.Message); return null; }
        }
    }
}
