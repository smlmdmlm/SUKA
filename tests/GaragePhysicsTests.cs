// Standalone. Compile with runtime/GaragePartPhysics.cs and no Unity references.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
namespace UnityEngine
{
    class Joint {}
    class PlayMakerFSM
    {
        public string FsmName="CheckTag", StartState="dispatch", ActiveStateName="vehPart";
        public bool Initialized=true,enabled=true;
        public PlayMakerFSM Fsm=>this;
        public Action onDispatch;
        public string GetState(string state)=>state;
        public void SetState(string state){ActiveStateName=state;onDispatch?.Invoke();}
    }
    class Transform
    {
        public string name="socket";
        public GameObject gameObject=new GameObject();
    }
    class GameObject
    {
        public string tag="vehPartRemoved";
        public Rigidbody body=new Rigidbody();
        public T AddComponent<T>() where T:class,new(){body=new Rigidbody{mass=1};return body as T;}
        public int layer=8;
        public bool activeSelf=true,activeInHierarchy=true;
        public void SetActive(bool active){activeSelf=active;}
    }
    enum RigidbodyConstraints { None, FreezeAll }
    class Rigidbody
    {
        public float mass=70,drag=.3f,angularDrag=.4f;
        public bool isKinematic,useGravity=true,detectCollisions=true;
        public RigidbodyConstraints constraints;
        public void WakeUp() {}
    }
    class MonoBehaviour
    {
        public string name="part";
        public Transform parent=new Transform();
        public PlayMakerFSM check=new PlayMakerFSM();
        public T[] GetComponents<T>() where T:class=>new T[]{check as T};
        public bool isActiveAndEnabled=true, mounted=true;
        public Rigidbody body {get=>gameObject.body;set=>gameObject.body=value;}
        public MonoBehaviour transform=>this;
        public GameObject gameObject=new GameObject {tag="vehPart"};
        public List<IEnumerator> pending=new List<IEnumerator>();
        public bool CompareTag(string s)=>gameObject.tag==s;
        public T GetComponent<T>() where T:class =>body as T;
        public T GetComponentInParent<T>() where T:class,new()=>mounted?new T():null;
        public void Destroy(Rigidbody b){if(b==body)body=null;}
        public void StartCoroutine(IEnumerator r){if(r.MoveNext())pending.Add(r);}
        public void Finish(){foreach(var r in pending)while(r.MoveNext()){} pending.Clear();}
    }
}
namespace NWH.VehiclePhysics2 {class VehicleController : UnityEngine.MonoBehaviour {}}
namespace Apocars
{
    using UnityEngine;
    static class HeldPartContacts { public static void Watch(Transform t){} }
    static class Library {public static int count; public static void QueueRefit(object g,float t)=>count++;}
    class Plugin
    {
        public static MonoBehaviour Host=null;
        public void LogWarning(string s){}
        public static Plugin VerboseLog=new Plugin(),Log=new Plugin();
        public bool Value=>false;
        public void LogInfo(string s){}
    }
    class Test
    {
        static void Check(bool valid,string what){if(!valid)throw new Exception(what);}
        static object Call(GaragePartPhysics p,string name)=>p.GetType().GetMethod(name,
            BindingFlags.Instance|BindingFlags.NonPublic).Invoke(p,null);
        static void Move(GaragePartPhysics p,bool mounted)
        {
            p.parent=mounted?new Transform():null;p.mounted=mounted;
            p.gameObject.tag=mounted?"vehPart":"vehPartRemoved";
            Call(p,"OnTransformParentChanged");
        }
        static void Main()
        {
            var p=new GaragePartPhysics();
            p.Prepare(true,false,new GameObject());
            p.StartCoroutine((IEnumerator)Call(p,"Start"));
            Check(p.body!=null,"premature destruction");
            p.Finish();
            Check(p.body==null,"compound mount");
            Move(p,false);p.Finish();
            Check(p.body.mass==70 && !p.body.isKinematic,"loose body reconstruction");
            p.body.isKinematic=true;
            Move(p,true);Move(p,false);Move(p,true);p.Finish();
            Check(p.body.isKinematic && Library.count==1,"stale job after reattachment");
            p.body.detectCollisions=false;p.body.useGravity=false;
            Move(p,false);p.Finish();
            Check(!p.body.isKinematic && p.body.useGravity && p.body.detectCollisions,"frozen part");
            p=new GaragePartPhysics();
            p.Prepare(false,true,new GameObject());
            Check(!p.body.isKinematic,"dynamic mount");
            p.Prepare(true,false,new GameObject());
            p.StartCoroutine((IEnumerator)Call(p,"Start"));
            Move(p,false);p.Finish();
            Check(p.body!=null && !p.body.isKinematic,"early detachment");
            p=new GaragePartPhysics();
            var socket=p.parent;
            p.Prepare(true,false,new GameObject());
            p.body=null;
            p.gameObject.layer=3;
            var native=new Rigidbody{mass=55};
            p.check.onDispatch=()=>{Check(p.gameObject.tag=="vehPartRemoved","dispatch before tag");p.body=native;};
            Move(p,false);p.gameObject.tag="vehPart";p.Finish();
            Check(p.body==native && p.gameObject.layer==9,"native loose recovery");
            Plugin.Host=new MonoBehaviour();
            p.gameObject.activeSelf=false;
            p.isActiveAndEnabled=false;
            Move(p,true);p.parent=socket;p.gameObject.tag="vehPartRemoved";
            Plugin.Host.Finish();
            Check(p.gameObject.activeSelf && p.gameObject.tag=="vehPart","inactive original mount");
            p.isActiveAndEnabled=true;
            Move(p,true);p.gameObject.tag="vehPartRemoved";Plugin.Host.Finish();
            Check(p.gameObject.tag=="vehPartRemoved","cargo promoted to part");
            p.body=null;
            p.check.onDispatch=()=>Move(p,true);
            Move(p,false);
            var job=Plugin.Host.pending[0];Plugin.Host.pending.Clear();
            while(job.MoveNext()){}
            Check(p.body==null,"stale loose recovery after native remount");
            Plugin.Host=null;
            foreach(string model in new[]{"wheel_2_armored","small_wheel_1","engine","door"})
            {
                p=new GaragePartPhysics{name=model};
                p.gameObject.layer=9;
                p.Prepare(true,false,new GameObject{layer=9});
                Check(p.gameObject.layer==8,"loose layer on initial mount");
                p.body=null;
                p.parent=new Transform{name="Hand"};
                p.gameObject.layer=9;
                p.check.onDispatch=()=>p.body=new Rigidbody{isKinematic=true,useGravity=false};
                Call(p,"OnTransformParentChanged");p.Finish();
                Check(p.gameObject.tag=="vehPartRemoved" && p.check.ActiveStateName=="vehPartRemoved",
                    "stale held tag");
                Check(p.body.isKinematic && !p.body.useGravity,"held grip overridden");
                p.check.onDispatch=()=>throw new Exception("healthy grip replayed");
                Call(p,"OnTransformParentChanged");p.Finish();
                int before=Library.count;
                p.check.ActiveStateName="vehPart";p.body=null;
                Move(p,true);p.Finish();
                Check(p.gameObject.layer==8 && Library.count==before,"healthy mount replayed");
                p.parent=new Transform{name="PhysicsLock"};p.gameObject.tag="vehPartRemoved";
                Call(p,"OnTransformParentChanged");p.Finish();
                Check(p.gameObject.tag=="vehPartRemoved" && p.body==null,"cargo override");
            }
            Console.WriteLine("Passed garage physics lifecycle simulation");
        }
    }
}
