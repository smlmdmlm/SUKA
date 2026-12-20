// Small scene doubles for FittedBinding.cs. No Unity engine or game data is needed.
// Clones start without nested managed fields, even if a particular engine copies them.
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Apocars;

namespace UnityEngine
{
    class Object
    {
        public bool destroyed;
        public static void Destroy(Object obj) { obj.destroyed = true; }
    }
    enum HideFlags { DontSaveInBuild = 1, DontSaveInEditor = 2 }
    class Mesh : Object { }
    class Collider : Object
    {
        public GameObject gameObject;
        public bool isTrigger, enabled = true;
        public HideFlags hideFlags;
    }
    class MeshCollider : Collider { public Mesh sharedMesh; }

    class Transform
    {
        public GameObject gameObject;
        public Transform parent;
        public string name => gameObject.name;
        public readonly List<Transform> children = new List<Transform>();
        public int childCount => children.Count;
        public Transform GetChild(int i) => children[i];
        public Transform Find(string n) => children.FirstOrDefault(x => x.name == n);
        public T GetComponent<T>() where T : class => gameObject.component as T;
        public bool CompareTag(string s) => gameObject.tag == s;
    }

    class GameObject
    {
        public int layer;
        public string name, tag;
        public Transform transform;
        internal FittedModel component;
        public GameObject(string n, GameObject parent = null)
        {
            name = n;
            transform = new Transform { gameObject = this, parent = parent?.transform };
            parent?.transform.children.Add(transform);
        }

        public T AddComponent<T>() where T : FittedModelStub, new()
        {
            var c = new T { transform = transform };
            component = c as FittedModel;
            return c;
        }
        public IEnumerable<T> GetComponentsInChildren<T>(bool inactive) where T : class =>
            transform.children.Select(t => t.GetComponent<T>()).Where(c => c != null);
    }
}

namespace Apocars
{
    static class Garage { public static Dictionary<string, GameObject> Templates = new Dictionary<string, GameObject>(); }
    static class Part
    {
        public static bool IsVanilla(string s) => AttachmentRules.IsStockBumper(s, false, _ => false);
        public static Collider AddLookShape(GameObject item, Collider shape, object owner) =>
            new MeshCollider { gameObject = item, isTrigger = true, sharedMesh = new Mesh() };
    }
    static class Plugin
    {
        internal static class VerboseLog { public const bool Value = true; }
        internal static class Log
        {
            public static void LogInfo(string message) { }
            public static void LogWarning(string message) => throw new Exception(message);
        }
    }

    public class FittedModelStub
    {
        internal Transform transform;
        internal string name => transform.name;
        internal bool enabled;
    }

    public sealed partial class FittedModel : FittedModelStub
    {
        internal sealed class Variant : DonorGroup { internal string model; }
        private Variant selected;
        internal bool wheel, seat, hinged, bumper, lever;
        internal float nextCheck = 2;
        internal void CheckBumperTargets(GameObject item)
        {
            if (!bumper) throw new Exception("missing bumper flag");
            var native = new Collider { gameObject = item };
            var helpers = Enumerable.Range(0, 3).Select(i =>
                new Collider { gameObject = new GameObject("shape" + i, item) }).ToArray();
            for (int pass = 0; pass < 2; ++pass)
            {
                FitBumperTargets(item, helpers);
                var targets = bumperTargets.ToArray();
                if (targets.Length != 3 || targets.Any(t => t.collider.gameObject != item || !t.collider.isTrigger)
                    || helpers.Any(c => c.gameObject.layer != 2 || !c.enabled))
                    throw new Exception("incorrect bumper target or layer");
                ClearBumperTargets();
                if (!native.enabled || native.destroyed || bumperTargets.Count != 0 ||
                    targets.Any(t => !t.collider.destroyed || t.collider.enabled || !t.mesh.destroyed))
                    throw new Exception("stale bumper target after removal");
            }
        }
        internal string Pick() => FindPart() == null ? null : selected.model;
    }
}

class FittedBindingTests
{
    static void Check(bool success, string message)
    {
        if (!success) throw new Exception(message);
    }

    static void Main(string[] args)
    {
        var joint = new GameObject("hinge_gearlever_Joint");
        var lever = joint.AddComponent<FittedModel>();
        lever.lever = true;
        lever.variants = new[] { new FittedModel.Variant { model="Shift", donors=new[] { "gearlever_1" } } };
        new GameObject("gearlever_1", joint) { tag="vehPart" };
        Check(lever.Pick() == null, "must wait for nested socket");
        var socket = new GameObject("hinge_gearlever", joint);
        new GameObject("gearlever_1(Clone)99", socket) { tag="vehPart" };
        Check(lever.Pick() == "Shift", "gear socket donor");
        socket.transform.children.Clear();
        Check(lever.Pick() == null, "lever removed");
        var entries = args.Length == 0 ? new[] {
            "hinge_wheel_FL|wheel_2|Fit_wheel|wheel_2(Clone)1",
            "hinge_seat_driver|duke_seat_front|Fit_seat|duke_seat_front(Clone)2",
            "hinge_door_L|junker_door_FL|Fit_door|junker_door_FL(Clone)3",
            "hinge_bumper_front|*|Fit_front|bumper_1(Clone)4"
        } : System.IO.File.ReadAllLines(args[0]);
        var old = new GameObject("sampleCar(Clone)2072");
        var template = new GameObject("sampleCar");
        var fresh = new GameObject(old.name);
        foreach (var row in entries)
        {
            var r = row.Split('|');
            var source = new GameObject(r[0], template).AddComponent<FittedModel>();
            source.bumper = r[0].StartsWith("hinge_bumper");
            source.wheel = r[0].StartsWith("hinge_wheel");
            source.hinged = r[0].StartsWith("hinge_door");
            source.seat = r[0].StartsWith("hinge_seat");
            source.variants = new[] { new FittedModel.Variant {
                model = r[2], donors = new[] { r[1] }, anyBumper = r[1] == "*" } };
            var mount = new GameObject(r[0], old);
            var controller = mount.AddComponent<FittedModel>();
            new GameObject("stock helper", mount);
            new GameObject(r[3], mount) { tag = "vehPart" };
            Check(controller.Pick() == null, "must retry before registration");
            new GameObject(r[0], fresh);
        }
        Garage.Templates["vehicle/sampleCar"] = template;
        foreach (var row in entries)
        {
            var r = row.Split('|');
            var live = old.transform.Find(r[0]).GetComponent<FittedModel>();
            var source = template.transform.Find(r[0]).GetComponent<FittedModel>();
            Check(live.Pick() == r[2], "clone mismatch " + r[0]);
            Check(live.bumper == source.bumper && live.wheel == source.wheel && live.seat == source.seat && live.hinged == source.hinged, "flags");
            var child = live.transform.children[1];
            live.transform.children.Remove(child);
            Check(live.Pick() == null, "detach");
            var target = fresh.transform.Find(r[0]);
            target.children.Add(child);
            child.parent = target;
            source.variants = new[] { new FittedModel.Variant { model = "new", donors = source.variants[0].donors,
                anyBumper = source.variants[0].anyBumper }, new FittedModel.Variant { model = "alternate",
                donors = new[] { "bumper_12", "bumper_14" } } };
            Check(live.variants[0].model == r[2], "pending car lost old choices");
        }
        FittedModel.RebindVehicle(fresh);
        foreach (var slot in fresh.transform.children)
        {
            var live = slot.GetComponent<FittedModel>();
            Check(live.enabled && live.Pick() == "new", "hot export " + slot.name);
            if (!slot.name.StartsWith("hinge_bumper")) continue;
            live.CheckBumperTargets(slot.children[0].gameObject);
            slot.children[0].gameObject.name = "bumper_14(Clone)123";
            Check(live.Pick() == "alternate", "exact variant over wildcard");
            slot.children[0].gameObject.name = "other_mod(Clone)123";
            Check(live.Pick() == null, "custom donor");
        }
        Console.WriteLine($"Passed {entries.Length} fitted mounts with missing clone data, delayed templates, detach and hot export");
    }
}
