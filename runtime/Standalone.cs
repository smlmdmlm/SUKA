using System;
using System.Collections.Generic;
using System.IO;
using BepInEx.Bootstrap;

namespace Apocars
{
    internal static class Standalone
    {
        public const string Marker = "apocars.standalone";

        // Some legacy packs shipped a private Apocars DLL without the
        // standalone marker. Check the loaded plugins once per folder scan.
        public static HashSet<string> Owners()
        {
            var directories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var shared = typeof(Standalone).Assembly;
            foreach (var plugin in Chainloader.PluginInfos.Values)
            {
                if (plugin?.Instance == null || string.IsNullOrEmpty(plugin.Location)) continue;
                try
                {
                    var assembly = plugin.Instance.GetType().Assembly;
                    if (assembly != shared && assembly.GetType("Apocars.Standalone") != null)
                        directories.Add(Path.GetDirectoryName(Path.GetFullPath(plugin.Location)));
                }
                catch (Exception ex) { Plugin.Log.LogWarning($"Standalone check for {plugin.Location}: {ex.Message}"); }
            }
            return directories;
        }
    }
}
