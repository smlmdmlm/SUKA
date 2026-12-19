using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Apocars;

class FixedDoorTests
{
    static void Check(bool success, string label)
    {
        if (!success) throw new Exception(label);
    }

    static double[] Rotation(Dictionary<string, object> leaf, string fsm)
    {
        var tween = FsmEdit.Actions(leaf, fsm).Single(a => a.Type == "iTweenRotateTo");
        return Json.Arr(tween.Var("vectorRotation"), "value").Select(x => Json.ToDouble(x)).ToArray();
    }

    static void Main(string[] args)
    {
        Check(FixedDoorSpec.Angle(0, false, -1, -3, 0, 0, -.5f) == 89, "left rear leaf");
        Check(FixedDoorSpec.Angle(0, false, 1, -3, 0, 0, .5f) == -89, "right rear leaf");
        Check(FixedDoorSpec.Angle(0, false, 1, 0, -.5f, 0, 0) == -89, "right cab leaf");
        Check(FixedDoorSpec.Angle(0, true, 0, 1, 0, -.5f, 0) == -89, "hood");
        Check(FixedDoorSpec.Angle(0, true, 0, -1, 0, .5f, 0) == 89, "trunk");
        Check(FixedDoorSpec.Angle(-44, false, -1, -3, 0, 0, -.5f) == -44, "explicit override");
        Check(FixedDoorSpec.FromRustcargo(null, false, 89) == null, "missing donor");
        Console.WriteLine("Fixed door angles and missing donor passed.");
        if (args.Length != 1) return;
        var doc = (Dictionary<string, object>)Json.Read(File.ReadAllText(args[0]));
        var before = Json.Write(doc, false);
        foreach (bool lid in new[] { false, true })
        {
            var leaf = FixedDoorSpec.FromRustcargo(doc, lid, -57);
            Check(leaf != null, "Rustcargo donor");
            Check(Json.Str(leaf, "tag") == "Untagged" && Json.Num(leaf, "layer") == 8, "interaction layer");
            Check(Json.Arr(leaf, "components").Count == 2 && !leaf.ContainsKey("children"), "FSMs only");
            Check(Rotation(leaf, "DoorOpen").SequenceEqual(lid ?
                new double[] { -57, 0, 0 } : new double[] { 0, -57, 0 }), "opening axis");
            Check(Rotation(leaf, "DoorClose").All(a => a == 0), "returns to rest");
            foreach (string fsm in new[] { "DoorOpen", "DoorClose" })
            {
                var actions = FsmEdit.Actions(leaf, fsm).ToList();
                Check(actions.Any(a => a.Type == "GetParent") && actions.Any(a => a.Type == "EnableFSM"), "native hinge and toggle");
                Check(Json.Arr(actions[0].Fsm, "globalTransitions").Any(t =>
                    Json.Str(Json.Obj(t, "fsmEvent"), "name") == "useDoor"), "useDoor event");
            }
        }
        Check(Json.Write(doc, false) == before, "cached donor changed");
        Console.WriteLine("Rustcargo donor, native interactions, rotations and isolation passed.");
    }
}
