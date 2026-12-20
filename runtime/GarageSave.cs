using System;
using System.Text;
using HarmonyLib;
using UnityEngine.SceneManagement;

namespace Apocars
{
    // Store survival slots beside the game's vehicle list. In particular, do
    // not write directly to disk while PlayMaker is building a cached ES3 save.
    // Reloading an older save restores its car list and its own garage together.
    internal static class GarageSave
    {
        private const string Cars = "newGOArray_Cars";
        private const string Key = "SUKA_VirtualGarage_v1";
        private static bool installed, blocked;
        internal static event Action VehicleListLoaded;
        internal static int Generation { get; private set; }
        internal static string Data { get; set; }
        internal static bool Ready => installed && !blocked && SceneManager.GetSceneByName("Game").isLoaded;

        // Leave the persistence hooks active when the UI is disabled. A player
        // may save to a new slot while their existing garage is inaccessible.
        internal static void Patch(Harmony harmony)
        {
            if (installed) return;
            void Hook(Type action, string callback)
            {
                var enter = AccessTools.DeclaredMethod(action, "Enter", Type.EmptyTypes);
                if (enter == null) throw new MissingMethodException(action.FullName, "Enter");
                harmony.Patch(enter, postfix: new HarmonyMethod(typeof(GarageSave), callback));
            }
            Hook(typeof(ES3PlayMaker.Load), nameof(Loaded));
            Hook(typeof(ES3PlayMaker.Save), nameof(Saved));
            Hook(typeof(ES3PlayMaker.ES3FileLoad), nameof(FileLoaded));
            Hook(typeof(ES3PlayMaker.ES3FileSave), nameof(FileSaved));
            SceneManager.sceneUnloaded += s => { if (s.name == "Game") Reset(); };
            installed = true;
        }

        private static void Reset()
        {
            Data = null;
            blocked = false;
            Generation++;
        }

        private static void Loaded(ES3PlayMaker.Load __instance)
        {
            if (!installed || __instance.key.Value != Cars) return;
            Read(() => {
                var settings = __instance.GetSettings();
                return ES3.KeyExists(Key, settings) ? ES3.Load<string>(Key, settings) : null;
            });
        }

        private static void FileLoaded(ES3PlayMaker.ES3FileLoad __instance)
        {
            if (!installed || __instance.key.Value != Cars) return;
            Read(() => {
                var file = __instance.es3File;
                return file.KeyExists(Key) ? file.Load<string>(Key) : null;
            });
        }

        private static void Read(Func<string> read)
        {
            Reset();
            try { VehicleListLoaded?.Invoke(); }
            catch (Exception ex) { Plugin.Log.LogWarning("Legacy paint recovery unavailable: " + ex.Message); }
            try
            {
                string raw = read();
                if (!string.IsNullOrEmpty(raw))
                    Data = new UTF8Encoding(false, true).GetString(Convert.FromBase64String(raw));
                Plugin.Log.LogInfo("Garage: restored vehicle save context, generation " + Generation);
            }
            catch (Exception ex)
            {
                // A failed read must never become an empty overwrite.
                blocked = true;
                Plugin.Log.LogError("Garage: cannot read slots. Leaving saved key untouched. " + ex);
            }
        }

        private static void Saved(ES3PlayMaker.Save __instance)
        {
            if (!installed || blocked || __instance.key.Value != Cars) return;
            var settings = __instance.GetSettings();
            Write(() => ES3.KeyExists(Key, settings), value => ES3.Save<string>(Key, value, settings));
        }

        private static void FileSaved(ES3PlayMaker.ES3FileSave __instance)
        {
            if (!installed || blocked || __instance.key.Value != Cars) return;
            var file = __instance.es3File;
            Write(() => file.KeyExists(Key), value => file.Save<string>(Key, value));
        }

        private static void Write(Func<bool> exists, Action<string> write)
        {
            // Saving over a used slot after taking the last vehicle must also
            // clear its previous garage. Omit the key on untouched saves.
            if (string.IsNullOrEmpty(Data) && !exists()) return;
            try
            {
                write(Convert.ToBase64String(Encoding.UTF8.GetBytes(Data ?? "")));
                Plugin.Log.LogInfo("Garage: saved slots with vehicle list.");
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError("Garage: failed to save slots with vehicle list. " + ex);
                throw;
            }
        }
    }
}
