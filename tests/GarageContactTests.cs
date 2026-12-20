// Standalone test of HeldPartContacts with simulated Unity collision pairs.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
namespace NWH.VehiclePhysics2 { class VehicleController {} }
namespace UnityEngine
{
    struct Vector3
    {
        public static Vector3 one=>default;
        public static Vector3 operator +(Vector3 a,Vector3 b)=>default;
        public static Vector3 operator *(Vector3 a,float b)=>default;
    }
    struct Bounds { public Vector3 center=>default; public Vector3 extents=>default; public void Encapsulate(Bounds b){} }
    struct Quaternion { public static Quaternion identity=>default; }
    enum QueryTriggerInteraction { Ignore }
    class GameObject
    {
        public bool activeInHierarchy=true;
        public Transform transform=>null;
        public static GameObject FindWithTag(string tag)=>null;
        public T AddComponent<T>() where T:new()=>new T();
    }
    class Camera {public static Camera main=>null; public Transform transform=>null;}
    class Transform:IEnumerable
    {
        public string name="Hand",tag="vehPartRemoved";
        public Transform parent {get;set;}
        public GameObject gameObject=new GameObject();
        public List<Transform> children=new List<Transform>();
        public List<Collider> shapes=new List<Collider>();
        public bool IsChildOf(Transform t)=>this==t || parent==t;
        public bool CompareTag(string s)=>s==tag;
        public T GetComponent<T>()=>default;
        public T[] GetComponentsInChildren<T>(bool inactive)=>Array.Empty<T>();
        public void GetComponentsInChildren(bool inactive,List<Collider> result)=>result.AddRange(shapes);
        public IEnumerator GetEnumerator()=>children.GetEnumerator();
    }
    class MonoBehaviour {public Transform transform=new Transform();public bool isActiveAndEnabled=true;}
    class Rigidbody
    {
        public string name="car";
        public bool vehicle=true;
        public T GetComponent<T>() where T:new()=>vehicle?new T():default;
    }
    class Collider
    {
        public bool enabled=true,isTrigger=false;
        public Transform transform=new Transform();
        public GameObject gameObject=new GameObject();
        public Bounds bounds=>default;
        public Rigidbody attachedRigidbody=new Rigidbody();
    }
    static class Physics
    {
        public static HashSet<(Collider,Collider)> skip=new HashSet<(Collider,Collider)>();
        public static Collider[] nearby;
        public static int queries;
        public static int OverlapBoxNonAlloc(Vector3 c,Vector3 e,Collider[] hits,Quaternion q,int mask,QueryTriggerInteraction trigger)
        { queries++;nearby.CopyTo(hits,0);return nearby.Length; }
        public static bool GetIgnoreCollision(Collider a, Collider b)=>skip.Contains((a,b));
        public static void IgnoreCollision(Collider a,Collider b,bool ignore)
        { if(ignore)skip.Add((a,b));else skip.Remove((a,b)); }
    }
}
namespace Apocars
{
    class Plugin
    {
        public static Plugin Log=new Plugin(),VerboseLog=new Plugin();
        public bool Value=>false;
        public void LogInfo(string s){}
    }
    static class ContactsTest
    {
        static void Main()
        {
            var guard=new HeldPartContacts();
            void Call(string method)=>typeof(HeldPartContacts).GetMethod(method,
                BindingFlags.NonPublic|BindingFlags.Instance).Invoke(guard,null);
            var held=new Transform{parent=guard.transform};
            var engine=new Collider{transform=held};
            held.shapes.Add(engine);
            held.shapes.Add(new Collider{isTrigger=true,transform=held});
            var car=new Collider();
            var existing=new Collider();
            Physics.nearby=new[]{car,existing,engine,new Collider{isTrigger=true},
                new Collider{attachedRigidbody=null},new Collider{attachedRigidbody=new Rigidbody{vehicle=false}}};
            Physics.skip.Add((engine,existing));
            Call("FixedUpdate");
            if(Physics.queries!=0)throw new Exception("idle scan");
            guard.transform.children.Add(held);
            Call("OnTransformChildrenChanged");
            Call("FixedUpdate");Call("FixedUpdate");
            if(Physics.skip.Count!=2 || !Physics.skip.Contains((engine,car)))throw new Exception("contact filter");
            guard.transform.children.Clear();held.parent=null;
            Call("OnTransformChildrenChanged");
            if(Physics.skip.Count!=1 || !Physics.skip.Contains((engine,existing)))throw new Exception("unbalanced release");
            Console.WriteLine("Passed held engine contact isolation, trigger, ground and release checks");
        }
    }
}
