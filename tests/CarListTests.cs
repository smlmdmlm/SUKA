using System;
using System.Collections.Generic;
using System.Text;
using Apocars;

internal static class CarListTests
{
    static byte[] Wrap(string entries) => Encoding.UTF8.GetBytes(
        "{\"objs\":null,\"arrays\":null,\"obj\":null,\"array\":[" + entries + "]}");

    public static void Run()
    {
        const string mod = "{\"__type\":\"GameObject\",\"es3Prefab\":{\"prefabId\":\"42\",\"refs\":{\"1\":\"2\"}}," +
                           "\"tag\":\"Vehicle\",\"name\":\"test(Clone)17\"}";
        const string stock = "{\"tag\":\"Vehicle\",\"name\":\"Poloska\",\"es3Prefab\":{\"prefabId\":\"11\"}," +
                             "\"__type\":\"GameObject\",\"unknown\":\"[}\\\"x\"}";
        long Id(string name) => name == "vehicle/test" ? 42L : 99L;
        int calls = 0;
        bool Missing(long id, string name)
        {
            if (id != 42 || name != "test") throw new Exception("Unrelated prefab lookup");
            calls++;
            return true;
        }
        var original = Wrap(string.Join(",", mod,stock,mod,"null",stock,mod));
        var copy = (byte[])original.Clone();
        var result = VehicleList.Filter(original, Id, Missing, out var skipped);
        var expected = Wrap(stock+",null,"+stock);
        if (calls != 1 || skipped.Count != 3 || !result.AsSpan().SequenceEqual(expected) ||
            !original.AsSpan().SequenceEqual(copy)) throw new Exception("Incorrect vehicle filtering");
        if (VehicleList.Filter(original,Id,(id,n)=>false,out _) != original) throw new Exception("No-op allocated a copy");
        // Simulate a first load where one vehicle appears twice, a second
        // model is missing and vanilla records are interleaved.
        var absent = mod.Replace("test(Clone)", "absent(Clone)").Replace("42", "99");
        var mixed = Wrap(string.Join(",", mod, stock, absent, mod));
        int preparations = 0;
        var delayed = VehicleList.WhenReady(() => { preparations++; return false; }, Missing);
        if (VehicleList.Filter(mixed, Id, delayed, out skipped) != mixed || skipped != null ||
            preparations != 1 || calls != 1) throw new Exception("Removed vehicles before registry was ready");
        var registry = new HashSet<long>();
        var cold = VehicleList.WhenReady(() => registry.Add(42), (id,n) => !registry.Contains(id));
        result = VehicleList.Filter(mixed, Id, cold, out skipped);
        if (skipped?.Count != 1 || skipped[0] != "absent" ||
            !result.AsSpan().SequenceEqual(Wrap(string.Join(",", mod, stock, mod))))
            throw new Exception("Did not build before first car load");
        var unused = VehicleList.WhenReady(() => throw new Exception("Built for a non-mod list"), Missing);
        VehicleList.Filter(Wrap(stock), Id, unused, out _);
        var item = Wrap(mod.Replace("Vehicle","vehPart"));
        VehicleList.Filter(item, Id, unused, out _);
        if (VehicleList.Filter(item,Id,Missing,out _) != item || calls != 1) throw new Exception("Changed item array");
        Console.WriteLine("Vehicle list tests passed");
    }
}
