using System;
using System.Collections.Generic;
using Apocars;
using Dict = System.Collections.Generic.Dictionary<string, object>;

public static class TuningTests
{
    private static void Check(bool ok)
    {
        if (!ok) throw new Exception("Tuning assertion failed");
    }

    public static void Main()
    {
        CarListTests.Run();
        var legacy = new LegacyReferences(11);
        legacy.Add(11, 101);
        legacy.Add(12, 102);
        legacy.Add(13, 103);
        legacy.Add(13, 104);
        var saved = new Dictionary<long, long> { [11] = 1001, [12] = 1002, [13] = 1003, [14] = 1004 };
        var migrated = legacy.Translate(saved);
        Check(saved.Count == 4 && migrated.Count == 6);
        Check(migrated[101] == 1001 && migrated[102] == 1002 && migrated[14] == 1004);
        Check(!migrated.ContainsKey(103) && !migrated.ContainsKey(104));
        Check(ReferenceEquals(migrated, legacy.Translate(migrated)));
        saved.Remove(11);
        Check(ReferenceEquals(saved, legacy.Translate(saved)));
        Console.WriteLine("Legacy save reference translation passed");
        AttachmentTests.Run();
        var problems = new List<string>();
        var donor = new Dict { ["brakes"] = new Dict { ["maxTorque"] = 900.0, ["actuationTime"] = 0.3 } };
        var fields = (Dict)Json.Clone(donor);
        var spec = new Dict();
        foreach (double value in new[] { 0.0, -1.0, double.NaN, double.PositiveInfinity, 100001.0, 4200.0 })
        {
            spec["brake_torque"] = value;
            VehicleTuning.SetBrakes(fields, spec, problems);
            Check(Json.Num(Json.Obj(fields, "brakes"), "maxTorque") == (value == 4200 ? 4200 : 900));
        }
        Check(problems.Count == 4);
        Check(Json.Num(Json.Obj(fields, "brakes"), "actuationTime") == 0.3);
        Check(Json.Num(Json.Obj(donor, "brakes"), "maxTorque") == 900);
        VehicleTuning.SetBrakes(new Dict(), spec, problems);
        Check(problems.Count == 5);
        VehicleTuning.SetBrakes(fields, new Dict(), problems);
        Check(Json.Num(Json.Obj(fields, "brakes"), "maxTorque") == 4200);
        var state = new WheelRadiusState();
        Check(!state.Apply(.3f, 0));
        Check(!state.Apply(.3f, float.NaN));
        Check(state.Apply(.3f,.2755f));
        Check(!state.Apply(.2755f,.2755f));
        Check(state.Restore(.2755f,.2755f) == .3f);
        Check(state.Restore(.2755f,.2755f) == .2755f);
        Check(state.Apply(.3f,.286f));
        Check(state.Restore(.32f,.286f) == .32f);
        Check(state.Apply(.3f,.286f));
        Check(state.Apply(.31f,.286f));
        Check(state.Restore(.286f,.286f) == .31f);
        Check(state.Apply(.33f,.4f));
        Check(state.Apply(.4f,.55f));
        Check(state.Apply(.55f,.46f));
        Check(state.Restore(.46f,.46f) == .33f);
        Console.WriteLine("Brake and wheel state tests passed");
    }
}
