using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Apocars
{
    /// The assets Apocars builds: every <id>.lua (with its .glb) in a mod's "apocars" folder (BepInEx/plugins/<mod>/apocars),
    /// or, for a standalone mod Apocars was built into, its own folder only. Built when a game's vehicles are loaded
    /// (before the game loads its save, so saved copies find them), rebuilt and respawned when their files change.
    internal static partial class Library
    {
        public const string FolderName = "apocars";

        public sealed class Asset
        {
            public string Id, Mod, Lua, Glb, Kind;
            public bool Ignored;
            public ExportWatch Watch;
            public GameObject Template;
            public Gltf Model;
            public List<string> Problems = new List<string>();
            public string Error;
        }

        public static readonly Dictionary<string, Asset> All = new Dictionary<string, Asset>(StringComparer.OrdinalIgnoreCase);
        private static bool _built;
        internal static bool Preparing { get; private set; }

        // On a cold start the game's vehicle prefabs can arrive AFTER sceneLoaded.
        // Refresh the negative vanilla lookup and build synchronously if ES3 beats
        // the next Update. Never classify cars as absent mid-build.
        internal static bool EnsureBuilt(bool sceneChanged = false)
        {
            if (Preparing) return false;
            if (sceneChanged) _built = false;
            if (_built) return true;
            Preparing = true;
            try
            {
                Vanilla.Forget();
                if (!Vanilla.Ready) return false;
                BuildAll();
                Spawning.Refresh();
                _built = true;
                return true;
            }
            finally { Preparing = false; }
        }

        /// Set by a standalone build: only this folder is read.
        public static string OnlyFolder = null;

        public static IEnumerable<string> Folders()
        {
            if (OnlyFolder != null) { if (Directory.Exists(OnlyFolder)) yield return OnlyFolder; yield break; }
            if (!Directory.Exists(BepInEx.Paths.PluginPath)) yield break;
            var owners = Standalone.Owners();
            foreach (var mod in Directory.GetDirectories(BepInEx.Paths.PluginPath))
            {
                if (File.Exists(Path.Combine(mod, Standalone.Marker)) || owners.Contains(Path.GetFullPath(mod))) continue; // a standalone Apocars mod reads its own
                string d = Path.Combine(mod, FolderName);
                if (Directory.Exists(d)) yield return d;
            }
        }

        private static readonly HashSet<string> DuplicateWarnings = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public static void Scan()
        {
            foreach (var dir in Folders())
                foreach (var lua in Directory.EnumerateFiles(dir, "*.lua", SearchOption.AllDirectories))
                {
                    if (Path.GetFileName(Path.GetDirectoryName(lua)) == "lib") continue; // shared Lua, not an asset
                    string id = Path.GetFileNameWithoutExtension(lua);
                    if (All.TryGetValue(id, out var have) && !string.Equals(have.Lua, lua, StringComparison.OrdinalIgnoreCase))
                    {
                        if (DuplicateWarnings.Add(lua)) Plugin.Log.LogWarning($"Two assets named '{id}': {have.Lua} and {lua}; the first is kept.");
                        continue;
                    }
                    if (have != null) continue;
                    PrefabCompatibility.Discovered(id);
                    All[id] = new Asset { Id = id, Lua = lua, Mod = Path.GetFileName(Path.GetDirectoryName(dir)) };
                }
        }

        /// In a game with the vanilla vehicles loaded: build everything not built yet.
        private static void BuildAll()
        {
            Scan();
            bool attempted = false;
            foreach (var a in All.Values)
            {
                // Retry a failed first build on the next scene. Donor bundles
                // can finish loading later than the skeleton car.
                if (a.Ignored || a.Template != null) continue;
                attempted = true;
                Build(a, respawn: false);
            }
            if (attempted)
            {
                int ok = All.Values.Count(a => a.Template != null);
                int failed = All.Values.Count(a => a.Error != null);
                Plugin.Log.LogInfo($"Assets: {ok} built" + (failed > 0 ? $", {failed} failed (see above)" : "") + ".");
            }
        }

        // A GLB and Lua file may be rewritten in either order. Compare them separately so
        // replacing the older file or restoring a backup is detected on the next poll.
        private static (DateTime lua, DateTime model) StampOf(Asset a) =>
            (File.Exists(a.Lua) ? File.GetLastWriteTimeUtc(a.Lua) : DateTime.MinValue,
             File.Exists(a.Glb) ? File.GetLastWriteTimeUtc(a.Glb) : DateTime.MinValue);

        public static void Build(Asset a, bool respawn)
        {
            var started = Time.realtimeSinceStartup;
            a.Watch.Commit(StampOf(a));
            a.Error = null;
            a.Ignored = false;
            Dictionary<string, object> spec;
            Gltf glb;
            try
            {
                spec = Spec.Load(a.Lua);
                string kind = Json.Str(spec, "kind", "vehicle");
                if (a.Template != null && a.Kind != kind)
                    throw new FormatException("cannot change the kind of an existing asset during hot export");
                a.Kind = kind;
                if (kind != "vehicle" && kind != "part")
                {
                    // Watch the Lua file for changes, but ignore unknown asset kinds.
                    a.Ignored = true;
                    a.Glb = null;
                    a.Watch.Commit(StampOf(a));
                    return;
                }
                string model = Json.Str(spec, "model", a.Id + ".glb");
                a.Glb = Path.Combine(Path.GetDirectoryName(a.Lua), model);
                a.Watch.Commit(StampOf(a));
                if (!File.Exists(a.Glb)) throw new FileNotFoundException("no model " + model);
                glb = Gltf.Load(a.Glb);
            }
            catch (Exception e)
            {
                a.Error = e.Message;
                Plugin.Log.LogError($"Asset '{a.Id}': {e.Message} (the previous version stays)");
                return;
            }

            Assembler.Result res;
            try
            {
                res = a.Kind == "part" ? Part.Build(a.Id, spec, glb, Garage.Holder)
                                       : Assembler.Build(a.Id, spec, glb, Garage.Holder);
            }
            catch (Exception e)
            {
                glb.Unload();
                a.Error = e.Message;
                Plugin.Log.LogError($"Asset '{a.Id}': build failed: {e}");
                return;
            }
            if (res.Root == null)
            {
                glb.Unload();
                a.Error = string.Join("; ", res.Problems);
                Plugin.Log.LogError($"Asset '{a.Id}': not built: {a.Error}");
                return;
            }

            var old = a.Template;
            var oldModel = a.Model;
            res.Root.name = a.Id;
            a.Template = res.Root;
            a.Model = glb;
            a.Problems = res.Problems.Concat(glb.Problems).Distinct().ToList();
            string key = a.Kind + "/" + a.Id;
            long id = Garage.PrefabId(key);
            if (old != null) Garage.Unregister(old);
            Garage.Register(key, res.Root);
            res.Root.AddComponent<RefitOnLoad>();
            if (a.Kind == "part")
            {
                Part.Registered(a, res.Root);
                SidecarSlots.Register(a, spec);
            }
            Spawning.Registered(a, spec, res.Root);                 // the spawn lists the asset asked for

            int swapped = 0, waiting = 0;
            if (respawn) Respawn(id, res.Root, ref swapped, ref waiting);
            if (oldModel != null) Retire(oldModel, id);
            if (old != null) Object.Destroy(old);

            float ms = (Time.realtimeSinceStartup - started) * 1000f;
            Report(a, ms);
            Plugin.Log.LogInfo($"Asset '{a.Id}' ({a.Kind}) built in {ms:0} ms" + (a.Problems.Count > 0 ? $", {a.Problems.Count} problem(s) -> BepInEx/Apocars-{a.Id}.txt" : "") +
                               (respawn ? $"; {swapped} copy(ies) respawned" + (waiting > 0 ? $", {waiting} pending (occupied, inactive or changed mounts)" : "") : "") + ".");
        }

        private static void Report(Asset a, float ms)
        {
            try
            {
                var lines = new List<string> { $"{a.Id} ({a.Kind}) from {a.Lua}, built in {ms:0} ms.", $"{a.Problems.Count} problem(s):" };
                lines.AddRange(a.Problems);
                File.WriteAllLines(Path.Combine(BepInEx.Paths.BepInExRootPath, $"Apocars-{a.Id}.txt"), lines);
            }
            catch { }
        }

        // ------------------------------------------------------------------ hot export

        private static float _nextCheck, _nextDiscovery;

        public static void Tick()
        {
            ProcessRefits();
            if (Time.unscaledTime < _nextCheck) return;
            _nextCheck = Time.unscaledTime + 1f;
            if (!_built) return;
            if (Plugin.HotExport.Value)
            {
                if (Time.unscaledTime >= _nextDiscovery)
                {
                    _nextDiscovery = Time.unscaledTime + 5f;
                    Scan();
                }

                // Wait for two matching polls before replacing a live template. The
                // exporter writes an entire group of independent part files and the
                // chassis. Replace parts before the chassis in the same batch.
                List<Asset> changed = null;
                foreach (var a in All.Values)
                {
                    var stamp = StampOf(a);
                    if (!a.Watch.Ready(stamp)) continue;
                    if (stamp.lua == DateTime.MinValue)
                    {
                        // A released sidecar is no longer a fit rule. Keep the actual
                        // item template registered for any loose or saved copies.
                        if (a.Kind == "part" && stamp.model == DateTime.MinValue) SidecarSlots.Remove(a);
                        a.Watch.Commit(stamp);
                        continue;
                    }
                    (changed ??= new List<Asset>()).Add(a);
                }
                if (changed != null)
                    foreach (var a in changed.OrderBy(a => a.Kind == "vehicle" ? 1 : 0))
                        Build(a, respawn: a.Template != null);
            }
            ProcessPending();
        }

        public static Asset Find(string id) => All.TryGetValue(id ?? "", out var a) ? a : null;
    }
}
