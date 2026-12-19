// Offline integration test. Runs the built plugin's filter with a simulated
// prefab registry. Never invokes Unity or writes to the input file.
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Collections.Generic;
using System.Text;
using System.Diagnostics;
using System.Text.Json;

class MissingVehicleTest
{
    delegate byte[] FilterDelegate(byte[] input, Func<string,long> hash,
        Func<long,string,bool> missing, out List<string> skipped);
    static void Check(bool ok, string detail)
    {
        if (!ok) throw new Exception(detail);
    }
    static string[] Records(byte[] value)
    {
        using var doc = JsonDocument.Parse(value);
        return doc.RootElement.GetProperty("array").EnumerateArray().Select(v=>v.GetRawText()).ToArray();
    }
    static string Name(string record)
    {
        using var doc = JsonDocument.Parse(record);
        return doc.RootElement.GetProperty("name").GetString().Split('(')[0];
    }
    static byte[] Payload(string save, string key)
    {
        // Whole ES3 files aren't JSON. Only these individual wrappers are.
        int i = save.IndexOf("\n\t\"" + key + "\"", StringComparison.Ordinal);
        Check(i >= 0, "missing " + key);
        int start = save.IndexOf('{', save.IndexOf("\"value\"",i,StringComparison.Ordinal));
        int end = save.IndexOf("\n\t},", start, StringComparison.Ordinal);
        return Encoding.UTF8.GetBytes(save.Substring(start,end-start).TrimEnd());
    }
    static void Main(string[] args)
    {
        var dir = Path.GetFullPath(args[1]);
        AppDomain.CurrentDomain.AssemblyResolve += (s,e) => {
            var path = Path.Combine(dir,new AssemblyName(e.Name).Name+".dll");
            return File.Exists(path) ? Assembly.LoadFrom(path) : null;
        };
        var plugin = Assembly.LoadFrom(Path.GetFullPath(args[0]));
        var hash = plugin.GetType("Apocars.Garage").GetMethod("PrefabId").CreateDelegate<Func<string,long>>();
        var filter = plugin.GetType("Apocars.VehicleList").GetMethod("Filter",
            BindingFlags.Static|BindingFlags.NonPublic).CreateDelegate<FilterDelegate>();
        var save = File.ReadAllText(args[2]);
        var payload = Payload(save, "newGOArray_Cars");
        var copy = payload.ToArray();
        var items = Payload(save, "newGOArray_Items");
        var original = Records(payload);
        var mods = args.Skip(3).ToArray();
        Check(mods.Length > 0 && mods.Length < 16,"Pass distinct Apocars IDs from the save");
        var known = new HashSet<string>();
        var result = filter(payload, hash, (id,name)=>{known.Add(name); return false;},out var skipped);
        Check(result == payload && skipped == null && known.SetEquals(mods), "Unexpected mod list or no-op changed bytes");
        Check(filter(items,hash,(id,name)=>throw new Exception("item lookup"),out _) == items,"Changed items");
        var timer = Stopwatch.StartNew();
        for (int mask=0;mask < 1<<mods.Length;mask++)
        {
            var removed = mods.Where((_,i)=>(mask & (1<<i))!=0).ToArray();
            result = filter(payload, hash, (id,name)=>removed.Contains(name),out skipped);
            timer.Stop();
            var expected = original.Where(x=>!removed.Contains(Name(x))).ToArray();
            Check(Records(result).SequenceEqual(expected),"Retained record changed at mask " + mask);
            Check(copy.SequenceEqual(payload), "Cache was mutated");
            Check(filter(result,hash,(id,name)=>removed.Contains(name),out _) == result, "Not idempotent");
            if (mask==0) Console.WriteLine("Original: " + string.Join(", ",original.Select(Name)));
            if (mask==7) Console.WriteLine("Without first three mods: " + string.Join(", ",expected.Select(Name)));
            timer.Start();
        }
        timer.Stop();
        Console.WriteLine($"{1<<mods.Length} combinations passed. Mean filter time {timer.Elapsed.TotalMilliseconds/(1<<mods.Length):F3} ms.");
        byte[] ArrayOf(params string[] records) => Encoding.UTF8.GetBytes("{\"objs\":null,\"arrays\":null,\"obj\":null,\"array\":["+string.Join(",",records)+"]}");
        string first = original.First(x=>Name(x)==mods[0]);
        var duplicates = ArrayOf(first,first);
        int lookups=0;
        result = filter(duplicates, hash, (id,name)=>{lookups++;return true;},out skipped);
        Check(lookups==1 && skipped.Count==2 && Records(result).Length==0,"duplicate or empty result");
        var impostor=ArrayOf(first.Replace(mods[0]+"(Clone)", "unrelated(Clone)"));
        Check(filter(impostor,hash,(id,name)=>true,out _) == impostor,"did not verify prefab ID");
        var malformed=duplicates.Take(duplicates.Length-7).ToArray();
        try { Check(filter(malformed,hash,(id,name)=>true,out _)==malformed,"changed malformed input"); }
        catch (FormatException) { }
        Console.WriteLine("Duplicate instances, unknown prefab, malformed payload and item isolation passed.");
    }
}
