using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace CarRecolorizator
{
    /// Texture skins. Two sources, both named by one string:
    ///   a path under the "carskins" folder next to the dll ("Rustallion/body.png"), or
    ///   a web link ("https://..."), downloaded once into "webcache" next to the dll.
    /// A skin replaces a part's main texture (or another texture slot in experimental mode).
    internal static class Skins
    {
        public static string Root;                 // full path of the carskins folder, or null when there is none
        public static MonoBehaviour Runner;        // runs the downloads
        public static bool Pending;                // a download finished: parts using it should be painted again

        private const int MaxBytes = 25 * 1024 * 1024;
        private static readonly string[] Ext = { ".png", ".jpg", ".jpeg" };
        private static readonly Dictionary<string, Texture2D> Cache = new Dictionary<string, Texture2D>();
        private static readonly Dictionary<string, List<string>> Lists = new Dictionary<string, List<string>>();
        private static readonly HashSet<string> Downloading = new HashSet<string>();
        private static readonly HashSet<string> Failed = new HashSet<string>();
        private static readonly HashSet<string> Warned = new HashSet<string>();
        private static List<string> folders;

        private static string PluginDir()
        {
            return Plugin.ContentRoot("carskins");
        }

        /// Looks for the carskins folder again (the player may have added it). Textures already loaded stay cached.
        public static void Locate()
        {
            Root = null; folders = null; Lists.Clear();
            try
            {
                foreach (var d in Directory.GetDirectories(PluginDir()))
                    if (string.Equals(Path.GetFileName(d), "carskins", StringComparison.OrdinalIgnoreCase)) { Root = d; break; }
            }
            catch (Exception e) { Plugin.Log.LogWarning("CarRecolorizator: could not look for carskins: " + e.Message); }
        }

        public static bool IsUrl(string s)
        {
            if (string.IsNullOrEmpty(s) || s.Length > 2000) return false;
            s = s.Trim();
            Uri u;
            return Uri.TryCreate(s, UriKind.Absolute, out u) && (u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeHttps);
        }

        public static List<string> Folders()
        {
            if (Root == null) return new List<string>();
            if (folders == null)
            {
                try { folders = Directory.GetDirectories(Root).Select(d => Path.GetFileName(d)).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList(); }
                catch (Exception e) { Plugin.Log.LogWarning("CarRecolorizator: could not list carskins: " + e.Message); folders = new List<string>(); }
            }
            return folders;
        }

        /// Every texture under a skin folder, as paths like "Rustallion/sub/body.png".
        public static List<string> Textures(string folder)
        {
            List<string> list;
            if (Lists.TryGetValue(folder, out list)) return list;
            list = new List<string>();
            try
            {
                string full = Path.Combine(Root, folder);
                foreach (var f in Directory.GetFiles(full, "*", SearchOption.AllDirectories))
                {
                    if (!Ext.Contains(Path.GetExtension(f).ToLowerInvariant())) continue;
                    string inside = f.Substring(full.Length).TrimStart('/', '\\').Replace('\\', '/');
                    list.Add(folder + "/" + inside);
                }
                list.Sort(StringComparer.OrdinalIgnoreCase);
            }
            catch (Exception e) { Plugin.Log.LogWarning("CarRecolorizator: could not list " + folder + ": " + e.Message); }
            Lists[folder] = list;
            return list;
        }

        /// The texture for a skin (path or link), loaded once; null if it isn't there (yet) or can't be read.
        public static Texture2D Load(string skin)
        {
            if (string.IsNullOrEmpty(skin)) return null;
            Texture2D t;
            if (Cache.TryGetValue(skin, out t) && t != null) return t;
            try
            {
                if (IsUrl(skin)) return LoadUrl(skin.Trim());
                if (Root == null) return null;
                string root = Path.GetFullPath(Root);
                string full = Path.GetFullPath(Path.Combine(root, skin.Replace('/', Path.DirectorySeparatorChar)));
                if (!full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || !File.Exists(full)) { Warn(skin, "file not found"); return null; }
                t = Decode(Path.GetFileNameWithoutExtension(full), File.ReadAllBytes(full));
                if (t == null) { Warn(skin, "could not decode the image"); return null; }
                Cache[skin] = t;
                return t;
            }
            catch (Exception e) { Warn(skin, e.Message); return null; }
        }

        // ---- web links ----

        private static string CacheFile(string url)
        {
            using (var sha = SHA1.Create())
            {
                var h = sha.ComputeHash(Encoding.UTF8.GetBytes(url));
                var sb = new StringBuilder();
                foreach (var b in h) sb.Append(b.ToString("x2"));
                return Path.Combine(Path.Combine(PluginDir(), "webcache"), sb.ToString() + ".img");
            }
        }

        private static Texture2D LoadUrl(string url)
        {
            string file = CacheFile(url);
            if (File.Exists(file))
            {
                var t = Decode("web", File.ReadAllBytes(file));
                if (t != null) { Cache[url] = t; return t; }
                Warn(url, "the downloaded file is not a readable image");
                return null;
            }
            if (Plugin.WebOn.Value && Runner != null && !Downloading.Contains(url) && !Failed.Contains(url))
            {
                Downloading.Add(url);
                Runner.StartCoroutine(Fetch(url, file));
            }
            return null;
        }

        private static IEnumerator Fetch(string url, string file)
        {
            byte[] data = null;
            string why = null;
            var req = UnityWebRequest.Get(url);
            req.timeout = 30;
            yield return req.SendWebRequest();
            long code = req.responseCode;
            if (code >= 200 && code < 300 && req.downloadHandler != null) data = req.downloadHandler.data;
            else why = "HTTP " + code;
            req.Dispose();

            if (data != null && (data.Length == 0 || data.Length > MaxBytes)) { data = null; why = "empty or larger than 25 MB"; }
            if (data != null)
            {
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(file));
                    File.WriteAllBytes(file, data);
                    Pending = true;     // the next pass loads it from the cache file
                    Plugin.Log.LogInfo("CarRecolorizator: downloaded skin " + url);
                }
                catch (Exception e) { why = e.Message; data = null; }
            }
            if (data == null) { Failed.Add(url); Warn(url, "download failed (" + why + ")"); }
            Downloading.Remove(url);
        }

        // ---- shared ----

        private static Texture2D Decode(string name, byte[] bytes)
        {
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, true);
            if (!t.LoadImage(bytes)) { UnityEngine.Object.Destroy(t); return null; }
            t.name = name;
            t.anisoLevel = 4;
            if (t.width % 4 == 0 && t.height % 4 == 0)
            {
                try { t.Compress(false); t.Apply(false, true); } catch { }     // about 4x less memory; the pixels stay on the GPU
            }
            return t;
        }

        private static void Warn(string what, string why)
        {
            if (Warned.Add(what)) Plugin.Log.LogWarning("CarRecolorizator: skin '" + what + "': " + why);
        }
    }
}
