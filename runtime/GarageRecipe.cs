using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;
using Row = System.Collections.Generic.Dictionary<string, object>;

namespace Apocars
{
    internal static partial class GarageCars
    {
        [Serializable] private sealed class Recipe
        {
            public int format;
            public Vector3 size, center;
            public Entry[] entries;
        }

        [Serializable] private sealed class Entry
        {
            public string model, state;
            public long prefab;
            public int owner;
            public Step[] mount;
            public Vector3 position;
            public Quaternion rotation;
            public bool noBody, dynamicBody;
        }

        [Serializable] private struct Step
        {
            public string name;
            public int ordinal;
        }

        // These vanilla parts can use dedicated sockets without vehPart_Attach.
        private static readonly HashSet<string> InductionParts = new HashSet<string>(StringComparer.Ordinal)
        {
            "supercharger_1",
            "supercharger_2",
            "supercharger_3",
            "supercharger_4",
            "supercharger_5",
            "supercharger_6",
            "supercharger_7",
            "supercharger_8",
            "turbo_bigbrutus",
            "turbo_doubletrouble",
            "turbo_littlebee",
            "turbo_triplethreat",
            "turbo_warwhistle"
        };

        private const int MaxEntries = 129;
        private static void Need(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private static Recipe Read(string data)
        {
            Need(!string.IsNullOrEmpty(data) && data.Length <= 4000000, "Invalid garage record size.");
            var row = Json.Read(data);
            Need(Json.Num(row,"format") == 1, "Unknown garage snapshot version.");
            var list = Json.Arr(row,"entries");
            Need(list != null && list.Count > 0 && list.Count <= MaxEntries, "Invalid garage part count.");
            var r = new Recipe { format=1, center=Vector(row,"center"), size=Vector(row,"size"), entries=new Entry[list.Count] };
            Need(Usable(r.center,r.size) && r.size.x>0 && r.size.y>0 && r.size.z>0,
                $"Invalid garage dimensions {r.size} around {r.center}.");
            for (int i=0;i<list.Count;i++)
            {
                var obj = list[i];
                Need(long.TryParse(Json.Str(obj,"prefab"),NumberStyles.Integer,CultureInfo.InvariantCulture,out long id)
                    && id!=0, $"Invalid prefab ID in garage entry {i}.");
                var e = r.entries[i] = new Entry { model=Json.Str(obj,"model"), state=Json.Str(obj,"state",""),
                    prefab=id, owner=checked((int)Json.Num(obj,"owner",-2)), noBody=Json.Bool(obj,"noBody"), dynamicBody=Json.Bool(obj,"dynamicBody") };
                Need(!string.IsNullOrEmpty(e.model) && e.model.Length<=256 &&
                    (i==0 ? e.owner==-1 : e.owner>=0 && e.owner<i), $"Invalid garage entry {i}.");
                if(i==0) continue;
                var steps=Json.Arr(obj,"mount");
                Need(steps!=null && steps.Count>0 && steps.Count<=32,"Invalid mount for "+e.model);
                e.mount=steps.Select(x=>new Step {name=Json.Str(x,"name"),ordinal=checked((int)Json.Num(x,"ordinal"))}).ToArray();
                var q=Vector(obj,"rotation");
                e.rotation=new Quaternion(q.x,q.y,q.z,(float)Json.Num(Json.Obj(obj,"rotation"),"w",double.NaN));
                e.position=Vector(obj,"position");
                Need(e.position.sqrMagnitude<100 && Mathf.Abs(1f-Quaternion.Dot(e.rotation,e.rotation))<.001f,
                    "Invalid placement for "+e.model);
            }
            return r;
        }

        private static bool Usable(Vector3 center,Vector3 size) =>
            center.sqrMagnitude < 2500 && size.sqrMagnitude < 10000;
        private static Vector3 Vector(object row,string key)
        {
            var v=Json.Obj(row,key);
            return new Vector3((float)Json.Num(v,"x",double.NaN),(float)Json.Num(v,"y",double.NaN),
                (float)Json.Num(v,"z",double.NaN));
        }
        private static Row XYZ(Vector3 v) => new Row { ["x"]=v.x, ["y"]=v.y, ["z"]=v.z };
        // Use explicit fields instead of relying on the game's Unity serializer
        // to retain private plugin types. Keep prefab IDs as exact 64-bit values.
        private static string Encode(Recipe recipe)
        {
            var entries=new List<Row>();
            foreach(var e in recipe.entries)
            {
                var q=e.rotation;
                entries.Add(new Row { ["model"]=e.model, ["state"]=e.state, ["owner"]=e.owner,
                    ["prefab"]=e.prefab, ["noBody"]=e.noBody, ["dynamicBody"]=e.dynamicBody, ["position"]=XYZ(e.position),
                    ["rotation"]=new Row { ["x"]=q.x, ["y"]=q.y, ["z"]=q.z, ["w"]=q.w },
                    ["mount"]=e.mount?.Select(m=>new Row { ["name"]=m.name, ["ordinal"]=m.ordinal }).ToList() });
            }
            return Json.Write(new Row { ["format"]=recipe.format, ["entries"]=entries,
                ["center"]=XYZ(recipe.center), ["size"]=XYZ(recipe.size) }, false);
        }
    }
}
