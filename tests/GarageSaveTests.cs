// Compile with runtime/GarageSave.cs alone. PlayMaker and ES3 scene doubles
// exercise load/save isolation without writing to a game installation.
using System;
using System.Collections.Generic;
using System.Reflection;
using Apocars;
using ES3PlayMaker;
using HarmonyLib;
using UnityEngine.SceneManagement;

namespace UnityEngine.SceneManagement
{
    class Scene { public string name = "Game"; public bool isLoaded = true; }
    static class SceneManager
    {
        public static event Action<Scene> sceneUnloaded;
        public static Scene scene = new Scene();
        public static Scene GetSceneByName(string name) => scene;
        public static void Leave() { scene.isLoaded = false; sceneUnloaded(scene); }
    }
}
namespace Apocars
{
    class Plugin
    {
        public static Plugin Log = new Plugin();
        public void LogInfo(string message) {}
        public void LogWarning(string message) {}
        public void LogError(string message) {}
    }
}
namespace HarmonyLib
{
    class HarmonyMethod
    {
        public MethodInfo target;
        public HarmonyMethod(Type type, string method) =>
            target = type.GetMethod(method, BindingFlags.NonPublic | BindingFlags.Static);
    }
    class AccessTools { public static Type DeclaredMethod(Type t, string name, Type[] args) => t; }
    class Harmony
    {
        private Dictionary<Type, MethodInfo> hooks = new Dictionary<Type, MethodInfo>();
        public void Patch(Type t, HarmonyMethod postfix) => hooks.Add(t, postfix.target);
        public void Enter(object action) => hooks[action.GetType()].Invoke(null, new[] {action});
    }
}
class ES3File
{
    public Dictionary<string, object> keys = new Dictionary<string, object>();
    public bool KeyExists(string k) => keys.ContainsKey(k);
    public T Load<T>(string k) => (T)keys[k];
    public void Save<T>(string k, T v) => keys[k] = v;
}
static class ES3
{
    public static bool KeyExists(string k, ES3File f) => f.KeyExists(k);
    public static T Load<T>(string k, ES3File f) => f.Load<T>(k);
    public static void Save<T>(string k, T value, ES3File f) => f.Save(k, value);
}
namespace ES3PlayMaker
{
    class ActionBase
    {
        public class FsmString { public string Value = "newGOArray_Cars"; }
        public FsmString key = new FsmString();
        public ES3File es3File;
        public ES3File GetSettings() => es3File;
    }
    class Load : ActionBase {}
    class Save : ActionBase {}
    class ES3FileLoad : ActionBase {}
    class ES3FileSave : ActionBase {}
}
class TestGarage
{
    static void Check(bool success, string title)
    {
        if (!success) throw new Exception(title);
        Console.WriteLine("Passed " + title);
    }
    static void Main()
    {
        var harmony = new Harmony();
        GarageSave.Patch(harmony);
        var a = new ES3File();
        var b = new ES3File();
        var old = new ES3File();
        string payload = "{\"slots\":[\"Žlté auto\"]}";
        Check(GarageSave.Ready && GarageSave.Data == null, "new game");
        harmony.Enter(new Save { es3File = old });
        Check(old.keys.Count == 0, "untouched save");
        GarageSave.Data = payload;
        harmony.Enter(new Save { es3File = a });
        GarageSave.Data = "different";
        harmony.Enter(new ES3FileSave { es3File = b });
        int initial = GarageSave.Generation;
        harmony.Enter(new Load { es3File = a });
        Check(GarageSave.Data == payload && GarageSave.Generation > initial, "older save restored");
        var other = new Load { es3File = b };
        other.key.Value = "newGOArray_Items";
        harmony.Enter(other);
        Check(GarageSave.Data == payload, "item loads ignored");
        GarageSave.Data = null;
        harmony.Enter(new Save { es3File = a });
        harmony.Enter(new ES3FileLoad { es3File = b });
        Check(GarageSave.Data == "different", "second slot preserved");
        harmony.Enter(new Load { es3File = a });
        Check(GarageSave.Data == null, "last car retrieved");
        GarageSave.Data = payload;
        harmony.Enter(new Load { es3File = old });
        Check(GarageSave.Data == null, "legacy save isolation");
        a.keys["SUKA_VirtualGarage_v1"] = "!";
        harmony.Enter(new Load { es3File = a });
        harmony.Enter(new Save { es3File = a });
        Check(!GarageSave.Ready && (string)a.keys["SUKA_VirtualGarage_v1"] == "!", "malformed garage preserved");
        harmony.Enter(new Load { es3File = b });
        SceneManager.Leave();
        Check(!GarageSave.Ready && GarageSave.Data == null, "menu clears slots");
    }
}
