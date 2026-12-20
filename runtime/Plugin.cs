using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using UnityEngine;

namespace Apocars
{
    [BepInPlugin(Guid, Name, Version)]
    [BepInDependency(ApocasetterGuid, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(CarRecolorizator.Plugin.StandaloneGuid, BepInDependency.DependencyFlags.SoftDependency)]
    public class Plugin : BaseUnityPlugin
    {
#if STANDALONE
        // filled in by the Blender add-on's Build (same lengths): QQQQ... a hash of the mod's name, NNNN... its name
        public const string Guid = "com.apocalypter.apocars.mod.QQQQQQQQQQQQQQQQ";
        public const string Name = "NNNNNNNNNNNNNNNNNNNNNNNNNNNNNNNNNNNNNNNN";
        public static string DisplayName => Name.TrimEnd(' ');
#else
        public const string Guid = "com.apocalypter.apocars";
        public const string Name = "SUKA (Apocars fork)";
        public static string DisplayName => Name;
#endif
        /// What Easy Save prefab ids are made from: the same in the lib and every mod built from it, so a car saved with
        /// one loads with the other.
        public const string PrefabSalt = "com.apocalypter.apocars";
        public const string Version = "0.10.4";
        private const string ApocasetterGuid = "com.denis.apocalypter.apocasetter";

        internal static ManualLogSource Log;
        internal static ConfigEntry<bool> DumpVanilla;
        internal static ConfigEntry<bool> VerboseLog, HingeTargets;
        internal static ConfigEntry<string> RebuildVanilla;
        internal static ConfigEntry<string> SpawnAsset;
        internal static ConfigEntry<bool> HotExport;
        internal static Runner Host;

        private void Awake()
        {
            Log = Logger;
#if STANDALONE
            Library.OnlyFolder = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Info.Location) ?? "", Library.FolderName);
#endif
            Config.Bind("General", "Apocasetter", true, "Show in the Apocasetter Mods menu.");
            HingeTargets = Config.Bind("General", "HingeTargets", true,
                "Fit a broad interaction box to removable doors, hoods and trunks on SUKA cars. Restart after changing.");
            VerboseLog = Config.Bind("General", "VerboseLog", false, "Extra detail in the log.");
            DumpVanilla = Config.Bind("Tools", "DumpVanilla", false,
                "In a loaded game: writes every vanilla vehicle and car part, with all their components and FSMs, to BepInEx/Apocars-vanilla. Switches itself off when done.");

            RebuildVanilla = Config.Bind("Tools", "RebuildVanilla", "",
                "Test: the name of a dumped vanilla vehicle (Poloska, Junker...): it is rebuilt from scratch out of its dump and spawned in front of you. Clears itself.");
            SpawnAsset = Config.Bind("Tools", "Spawn", "",
                "The id of a SUKA vehicle or part: a copy is spawned in front of you. Clears itself.");
            HotExport = Config.Bind("General", "HotExport", true,
                "Rebuild an asset when its .lua or .glb changes (the Blender add-on's Hot Export) and respawn its copies in place.");
            // Eager build if possible. Late-loading vehicle bundles get retries below.
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += (s, m) =>
            {
                try { Library.EnsureBuilt(sceneChanged: true); } catch (Exception e) { Log.LogError("Building assets failed: " + e); }
                SpawnerBridge.Changed();
                Garage.Reregister();
            };

            try { PrefabCompatibility.Patch(new HarmonyLib.Harmony(Info.Metadata.GUID)); }
            catch (Exception e) { Log.LogError("Apocars save compatibility: " + e); }

            try { MissingVehicles.Patch(new HarmonyLib.Harmony(Info.Metadata.GUID)); }
            catch (Exception e) { Log.LogError("Missing vehicle protection unavailable: " + e); }

            try { Spawning.Patch(new HarmonyLib.Harmony(Info.Metadata.GUID)); } catch (Exception e) { Log.LogError("Spawn lists: " + e); }

            // the game destroys plugin objects on scene loads: per-frame work lives on our own object
            var go = new GameObject("Apocars");
            DontDestroyOnLoad(go);
            go.hideFlags = HideFlags.HideAndDontSave;
            Host = go.AddComponent<Runner>();
#if !STANDALONE
            try { GarageSave.Patch(new HarmonyLib.Harmony(Info.Metadata.GUID + ".garage")); }
            catch (Exception e) { Log.LogError("Virtual garage storage unavailable: " + e); }
            try { CarRecolorizator.Plugin.Start(go, Config, Log); }
            catch (Exception e) { Log.LogError("Could not start the integrated painter: " + e); }
#endif
#if STANDALONE
            Log.LogInfo($"{DisplayName}: built with SUKA {Version}, reads {Library.OnlyFolder}.");
#else
            Log.LogInfo($"{Name} {Version} loaded.");
#endif
        }

        internal class Runner : MonoBehaviour
        {
            private float _next, _nextBuild;
            private void Start() => SpawnerBridge.Install();

            private void Update()
            {
                // Initial discovery must also run on new games and with HotExport off.
                if (Time.unscaledTime >= _nextBuild)
                {
                    _nextBuild = Time.unscaledTime + 1f;
#if !STANDALONE
                    HeldPartContacts.Discover();
#endif
                    try { Library.EnsureBuilt(); }
                    catch (Exception e)
                    {
                        _nextBuild += 9f;
                        Log.LogError("Building assets failed: " + e);
                    }
                }
                try { Library.Tick(); } catch (Exception e) { Log.LogError("Hot export: " + e); }
                SpawnerBridge.Tick();
                if (Time.unscaledTime < _next) return;
                _next = Time.unscaledTime + 0.5f;
                if (!string.IsNullOrEmpty(RebuildVanilla.Value))
                {
                    string name = RebuildVanilla.Value.Trim();
                    RebuildVanilla.Value = "";
                    try { Garage.RebuildVanilla(name); } catch (Exception e) { Log.LogError("Rebuild failed: " + e); }
                }
                if (!string.IsNullOrEmpty(SpawnAsset.Value))
                {
                    string id = SpawnAsset.Value.Trim();
                    SpawnAsset.Value = "";
                    var a = Library.Find(id);
                    if (a?.Template == null) Log.LogWarning($"Spawn: no built asset '{id}'" + (a?.Error != null ? $" ({a.Error})" : ""));
                    else { var copy = Garage.SpawnInFront(a.Template); Log.LogInfo($"Spawned '{id}' at {copy.transform.position}."); }
                }
                if (DumpVanilla.Value && !Dumper.Running)
                {
                    DumpVanilla.Value = false;
                    StartCoroutine(Dumper.Run());
                }
            }
        }
    }
}
