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
        var item = Wrap(mod.Replace("Vehicle","vehPart"));
        if (VehicleList.Filter(item,Id,Missing,out _) != item || calls != 1) throw new Exception("Changed item array");
        Console.WriteLine("Vehicle list tests passed");
    }
}
