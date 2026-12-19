using System;
using System.Collections.Generic;
using Apocars;

internal static class AttachmentTests
{
    private static void Check(bool result, string label)
    {
        if (!result) throw new Exception("Attachment assertion failed: " + label);
    }

    internal static void Run()
    {
        bool Cold(string name) => AttachmentRules.IsStockBumper(name, false, _ => false);
        var fallback = new[] { new DonorGroup { anyBumper = true } };
        foreach (var id in new[] { "bumper_1(Clone)2096", "bumper_2(Clone)2097", "BUMPER_16(Clone)2531",
            "poloska_bumper_2", "rustallion_bumper_rear", "junker_bumper_front", "duke_bumper" })
            Check(AttachmentRules.Select(id, fallback, Cold) == 0, "cold bumper catalogue " + id);
        Check(!Cold("bumper_17") && !Cold("bumper_1_custom"), "no custom prefix match");
        Check(!AttachmentRules.IsStockBumper("bumper_1", true, _ => true), "custom registration wins");
        Check(AttachmentRules.IsStockBumper("future_bumper", false, _ => true), "live game fallback");
        var spec = new Dictionary<string, object>();
        Check(AttachmentRules.AnyBumper("bumper", spec), "old bumper export");
        Check(!AttachmentRules.AnyBumper("door", spec), "other types remain exact");
        spec["any_bumper"] = false;
        Check(!AttachmentRules.AnyBumper("bumper", spec), "explicit donor only");

        bool Vanilla(string name) => name == "duke_bumper" || name == "bumper_1";
        bool Accept(string part, bool any) => AttachmentRules.Select(part, new[]
        {
            new DonorGroup { donors = new[] { "bumper_1" }, anyBumper = any }
        }, Vanilla) == 0;
        Check(Accept(" BUMPER_1 (Clone) (3)", false), "exact clone");
        Check(!Accept("bumper_10(Clone)", false), "no prefix matches");
        Check(Accept("duke_bumper(Clone) 87", true), "another stock bumper");
        Check(!Accept("duke_bumper", false), "opt out");
        Check(!Accept("mod_bumper(Clone)", true), "keep real custom items");

        var groupSpec = new Dictionary<string, object>
        {
            ["donors"] = new List<object> { "bumper_3", "BUMPER_2", "bumper_4 ", "", 0L }
        };
        var names = AttachmentRules.Names("bumper_2", groupSpec);
        Check(names.Length == 3 && names[2] == "bumper_4", "trim and deduplicate donor group");
        Check(!AttachmentRules.AnyBumper("bumper", groupSpec), "donor groups default to exact");
        Check(!AttachmentRules.AnyBumper("bumper", null, false), "variant default exact");
        var variants = new[]
        {
            new DonorGroup { donors = new[] { "bumper_1" }, anyBumper = true },
            new DonorGroup { donors = names },
            new DonorGroup { donors = new[] { "bumper_1" } },
            new DonorGroup { donors = new[] { "bumper_5" } }
        };
        int Pick(string name) => AttachmentRules.Select(name, variants, Vanilla);
        Check(Pick("bumper_1(Clone)422") == 2, "exact match beats earlier wildcard");
        Check(Pick("bumper_2") == 1 && Pick("bumper_3(Clone)") == 1 && Pick("BUMPER_4") == 1,
            "three donors map to the same custom mesh");
        Check(Pick("bumper_5") == 3, "third distinct custom mesh");
        Check(Pick("duke_bumper(Clone) 55") == 0, "remaining vanilla bumper uses fallback");
        Check(Pick("custom_bumper") == -1 && Pick("") == -1, "custom or empty leaves stock appearance");
        variants[0].anyBumper = false;
        Check(Pick("duke_bumper") == -1, "disabled wildcard");
        Check(Pick("bumper_1") == 0, "first exact wins ambiguous hand-authored duplicate");
        Check(AttachmentRules.Select("bumper_1", null, Vanilla) == -1, "unloaded presets");

        bool Slot(string car, string slot, string type) =>
            AttachmentRules.MatchesSlot("Truck", "A_L", "window", car, slot, type);
        Check(Slot("truck", "A_L", "windshield"), "part ID alias");
        Check(!Slot("Truck", "A_R", "windshield"), "other marker");
        Check(!Slot("Truck", "A_L", "bumper"), "different part");
        Check(!Slot("Other", "A_L", "windshield"), "other car");

        var watch = new ExportWatch();
        DateTime a = new DateTime(100), b = new DateTime(200), c = new DateTime(300);
        watch.Commit((a,b));
        Check(!watch.Ready((a,b)), "no export");
        Check(!watch.Ready((b,b)), "first changed file");
        Check(!watch.Ready((b,c)), "second changed file");
        Check(watch.Ready((b,c)), "stable pair");
        watch.Commit((b,c));
        Check(!watch.Ready((a,c)) && watch.Ready((a,c)), "older Lua timestamp");
        Check(!watch.Ready((b,c)), "change canceled");
        Check(!watch.Ready((a,c)), "fresh debounce");
        Console.WriteLine("Attachment matching and hot export tests passed");
    }
}
