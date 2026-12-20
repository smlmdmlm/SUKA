// Compile with runtime/SpawnerBridge.cs and pass the actual Apocaspawner.dll.
// Test the actual constructor signature and source fields with scene doubles.
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using Apocars;
namespace UnityEngine {
    public class GameObject {
        public ES3Internal.ES3Prefab prefab;
        public T GetComponent<T>() where T:class => prefab as T;
    }
    public static class Time { public static float unscaledTime; }
}
namespace ES3Internal { public class ES3Prefab { public long prefabId; } }
namespace HarmonyLib {
    class HarmonyMethod {
        public MethodInfo target;
        public HarmonyMethod(Type t,string n) {target=t.GetMethod(n,BindingFlags.NonPublic|BindingFlags.Static);}
    }
    class Harmony {
        public Harmony(string id){}
        public static MethodInfo callback;
        public void Patch(ConstructorInfo c,HarmonyMethod postfix) {callback=postfix.target;}
    }
}
namespace Apocars {
    static class Library { public static bool Preparing => false; }
    class Plugin {
        public const string Guid="tests";
        public static Plugin Log=new Plugin();
        public void LogInfo(string s)=>Console.WriteLine(s);
        public void LogWarning(string s)=>throw new Exception(s);
    }
    class Garage {
        public static Dictionary<string,GameObject> Templates=new Dictionary<string,GameObject>();
        public static int scans; public static bool Reregister(){scans++;return false;}
    }
}
class Test {
    static int refresh;
    static void Clear() => refresh++;
    static void Check(bool ok){if(!ok)throw new Exception("Spawner bridge regression");}
    static void Main(string[] args){
        AppDomain.CurrentDomain.AssemblyResolve += (_,e) => e.Name.StartsWith("UnityEngine.CoreModule,") ? typeof(GameObject).Assembly : null;
        Assembly.LoadFrom(System.IO.Path.GetFullPath(args[0]));
        SpawnerBridge.Install();
        var callback=HarmonyLib.Harmony.callback;
        Check(callback!=null);
        var t=callback.DeclaringType;
        var flags=BindingFlags.NonPublic|BindingFlags.Static;
        var type=((FieldInfo)t.GetField("sources",flags).GetValue(null)).DeclaringType;
        var obj=System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(type);
        var set=new HashSet<GameObject>(); var ids=new HashSet<long>();
        foreach(var f in type.GetFields(BindingFlags.Instance|BindingFlags.NonPublic)){
            if(f.Name=="_sources")f.SetValue(obj,set);
            if(f.Name=="_prefabIds")f.SetValue(obj,ids);
        }
        for(int i=1;i<=12;i++){
            var go=new GameObject{prefab=new ES3Internal.ES3Prefab{prefabId=i}};
            Garage.Templates["vehicle/"+i]=go;
            if(i<=4)set.Add(go);
        }
        callback.Invoke(null,new[]{obj});callback.Invoke(null,new[]{obj});
        Check(set.Count==12 && ids.Count==12);
        t.GetField("invalidate",flags).SetValue(null,typeof(Test).GetMethod("Clear",flags));
        SpawnerBridge.Tick();Time.unscaledTime=600;SpawnerBridge.Tick();Check(refresh==1 && Garage.scans==2);
        SpawnerBridge.Changed();SpawnerBridge.Tick();Check(refresh==2);
        Console.WriteLine("Passed 4 to 12 sources, duplicate scan, catalog refresh");
    }
}
