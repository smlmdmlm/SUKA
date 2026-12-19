using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace CarRecolorizator
{
    // One approved pose per vehicle instance, attachment path and relative GLB.
    // Packs contain only placement data. Selecting a file still goes through Models.Get.
    internal sealed class Placements
    {
        private readonly Dictionary<string,string> rows = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        private static string Key(string part, string file) => part + "\t" + file.Replace('\\','/');
        internal int Count => rows.Count;
        internal IEnumerable<string> Lines => rows.Values.OrderBy(x => x, StringComparer.Ordinal);
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        internal bool Add(string line)
        {
            var f = line.Split('\t');
            if (f.Length != 11 || f[0] != "pose" || !f[1].StartsWith("@") ||
                !f[2].EndsWith(".glb", StringComparison.OrdinalIgnoreCase) || (f[10] != "0" && f[10] != "1")) return false;
            for (int i = 3; i <= 9; i++)
            {
                if (!float.TryParse(f[i], NumberStyles.Float, Inv, out float value) ||
                    float.IsNaN(value) || float.IsInfinity(value) || Math.Abs(value) > 10000 ||
                    (i == 3 && (value <= 0 || value > 100))) return false;
            }
            rows[Key(f[1], f[2])] = line;
            return true;
        }

        internal void Remember(string part, Models.Spec s)
        {
            if (string.IsNullOrEmpty(s.path)) return;
            var values = new[] { s.size,s.rx,s.ry,s.rz,s.px,s.py,s.pz };
            Add("pose\t" + Key(part,s.path) + "\t" + string.Join("\t", values.Select(v => v.ToString("R", Inv))) + (s.fileScale ? "\t1" : "\t0"));
        }

        internal bool Lookup(string part, string file, out Models.Spec pose)
        {
            pose = default;
            if (!rows.TryGetValue(Key(part,file), out var line)) return false;
            var f = line.Split('\t');
            float N(int i) => float.Parse(f[i], Inv);
            pose = new Models.Spec { path=file, size=N(3), rx=N(4), ry=N(5), rz=N(6),
                px=N(7), py=N(8), pz=N(9), fileScale=f[10]=="1" };
            return true;
        }

        internal void ReadPacks(string folder, string model)
        {
            rows.Clear();
            if (string.IsNullOrEmpty(folder)) return;
            try
            {
                foreach (var file in Directory.GetFiles(folder, "*.sukaposes").OrderBy(x => x, StringComparer.Ordinal))
                {
                    if (new FileInfo(file).Length > 4194304) continue;
                    using (var input = File.OpenText(file))
                    {
                        if (input.ReadLine() != "SUKA1\t" + model) continue;
                        string row;
                        while ((row = input.ReadLine()) != null) Add(row);
                    }
                }
            }
            catch (Exception ex) { Plugin.Log.LogWarning("Reading placements: " + ex.Message); }
        }

        internal string Export(string folder, string model)
        {
            string slug = new string(model.Where(c => char.IsLetterOrDigit(c) || c == '_').Take(60).ToArray());
            string file = "SUKA_" + slug + "_" + DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fff", Inv) + ".sukaposes";
            using (var output = new StreamWriter(new FileStream(Path.Combine(folder,file), FileMode.CreateNew, FileAccess.Write)))
            {
                output.WriteLine("SUKA1\t" + model);
                foreach (var row in Lines) output.WriteLine(row);
            }
            return file;
        }
    }
}
