using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using BepInEx;
using UnityEngine;

namespace CarRecolorizator
{
    public class PropC { public string n; public float r, g, b, a; }
    public class PropF { public string n; public float v; }
    public class PropV { public string n; public float x, y, z, w; }

    public class MatRec
    {
        public string name;         // what the look is for: a material name, or "@path#slot" for one part only
        public bool flat;
        public float opacity = 1f;  // how much of the texture shows
        public string skin;         // texture path under carskins, or a web link
        public string skinProp;     // which texture slot the skin goes on (null: the main one)
        public string model;        // model swap: .glb path under carmodels (only on "@path#slot" looks)
        public int modelRot;        // half turns about X (1), Y (2), Z (4)
        public float modelScale = 1f;
        public bool fileScale;
        public string modelBase;    // name of the game's own mesh (to repair a part that lost it)
        public float modelRx, modelRy, modelRz, modelPx, modelPy, modelPz;   // turn in degrees, move in metres
        public List<PropC> colors = new List<PropC>();
        public List<PropF> floats = new List<PropF>();
        public List<PropV> vecs = new List<PropV>();
    }

    public class DecorRec { public bool mirror; public string path; public float px, py, pz, rx, ry, rz, size = 1f; }

    public class CarRec
    {
        internal bool exactOnly; // Garage history may reconnect by save ID only.
        internal List<string> previousIds = new List<string>();
        internal AxleStance stance;
        internal Placements poses = new Placements();
        public List<DecorRec> decor = new List<DecorRec>();   // models added to the car (Car decoration)
        public string key;          // Easy Save reference id of the car ("es3:123") when the game gives it one
        public string model;        // prefab name without (Clone) and its counter
        public Vector3 pos;         // last known position: the fallback way to recognise the car after a load
        public List<MatRec> mats = new List<MatRec>();
    }

    /// Our paint file (BepInEx/config/CarRecolorizator.txt, plain tab-separated text we read ourselves) and the car identity lookup.
    ///   CarPaint 1
    ///   car  <key or ->  <model>  <x> <y> <z>
    ///   decor <glb path> <x> <y> <z> <turn x> <turn y> <turn z> <size> [mirrorX]      (a model added to the car, in the car's axes)
///   mat  <material name or @part path>  <flat 0|1>
    ///   opacity <0..1> | skin <path or link> [<texture property>] | model <glb path> <old turn bits> <size> <rx> <ry> <rz> <px> <py> <pz> <game mesh name> [fileScale] | col <prop> <r> <g> <b> <a> | flt <prop> <v> | vec <prop> <x> <y> <z> <w>
    ///   (every line after "mat" belongs to that mat)
    internal static partial class Store
    {
        internal static bool LegacyCandidate(CarRec row) =>
            !row.exactOnly && string.IsNullOrEmpty(row.key) && row.previousIds.Count == 0;
        private static string Dir { get { return Paths.ConfigPath; } }
        public static string FilePath { get { return Path.Combine(Dir, "CarRecolorizator.txt"); } }
        private static string LegacyPath { get { return Path.Combine(Dir, "CarPaint.txt"); } }   // the name this mod had before

        private static string F(float v) { return v.ToString("R", CultureInfo.InvariantCulture); }
        private static Stance ParseAxle(string[] f, int i) => new Stance {
            lift=P(f[i]), spring=P(f[i+1]), size=P(f[i+2]), offset=P(f[i+3]), camber=P(f[i+4]) };
        private static string AxleText(Stance s) =>
            "\t" + F(s.lift) + "\t" + F(s.spring) + "\t" + F(s.size) + "\t" + F(s.offset) + "\t" + F(s.camber);

        private static float P(string s)
        {
            float value = float.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);
            if (float.IsNaN(value) || float.IsInfinity(value)) throw new FormatException("Invalid paint value");
            return value;
        }

        private static string Recovery => Path.Combine(Dir, "CarRecolorizator.recovered.txt");
        private static string destination;
        private static bool readOnly;
        private static string lastSaved;
        private static void Parse(string text, List<CarRec> cars, out int bad, out List<int> invalid)
        {
            CarRec car = null; MatRec mat = null;
            bad = 0;
            int lineNumber = 0;
            invalid = new List<int>();
            foreach (var raw in text.Split('\n'))
            {
                lineNumber++;
                string line = raw.TrimEnd('\r');
                if (string.IsNullOrWhiteSpace(line)) continue;
                int before = bad;
                var f = line.Split('\t');
                try
                {
                    switch (f[0])
                    {
                        case "CarPaint":
                            if (f.Length < 2 || f[1] != "1") bad++;
                            break;
                        case "car":
                            car = null; mat = null;
                            car = new CarRec { key = f[1] == "-" ? null : f[1], model = f[2], pos = new Vector3(P(f[3]), P(f[4]), P(f[5])) };
                            cars.Add(car); mat = null;
                            break;
                        case "parked":
                            if (car == null || car.key == null) bad++;
                            else car.exactOnly = true;
                            break;
                        case "alias":
                            if (car == null || !f[1].StartsWith("es3:") || !long.TryParse(f[1].Substring(4), out long oldId) || oldId <= 0) bad++;
                            else if (car.previousIds.Count < 32 && !car.previousIds.Contains(f[1])) car.previousIds.Add(f[1]);
                            break;
                        case "stance":
                            if (car == null || (f.Length != 6 && f.Length != 11)) { bad++; break; }
                            var front = ParseAxle(f, 1);
                            var rear = f.Length == 6 ? front : ParseAxle(f, 6);
                            if (front.Valid && rear.Valid) car.stance = new AxleStance { front=front, rear=rear };
                            else bad++;
                            break;
                        case "pose":
                            if (car == null || !car.poses.Add(line)) bad++;
                            break;
                        case "decor":
                            if (car == null) { bad++; break; }
                            car.decor.Add(new DecorRec { path = f[1], px = P(f[2]), py = P(f[3]), pz = P(f[4]), rx = P(f[5]), ry = P(f[6]), rz = P(f[7]), mirror = f.Length > 9 && f[9] == "1", size = f.Length > 8 ? P(f[8]) : 1f });
                            break;
                        case "mat":
                            mat = null;
                            if (car == null) { bad++; break; }
                            mat = new MatRec { name = f[1], flat = f[2] == "1" };
                            if (mat.flat) mat.opacity = 0f;
                            car.mats.Add(mat);
                            break;
                        case "opacity":
                            if (mat == null) { bad++; break; }
                            mat.opacity = P(f[1]);
                            break;
                        case "skin":
                            if (mat == null) { bad++; break; }
                            mat.skin = f[1];
                            if (f.Length > 2 && f[2].Length > 0) mat.skinProp = f[2];
                            break;
                        case "model":
                            if (mat == null) { bad++; break; }
                            mat.model = f[1] == "-" ? null : f[1];
                            mat.modelRot = f.Length > 2 ? int.Parse(f[2], NumberStyles.Integer, CultureInfo.InvariantCulture) : 0;
                            mat.modelScale = f.Length > 3 ? P(f[3]) : 1f;
                            if (f.Length > 9) { mat.modelRx = P(f[4]); mat.modelRy = P(f[5]); mat.modelRz = P(f[6]); mat.modelPx = P(f[7]); mat.modelPy = P(f[8]); mat.modelPz = P(f[9]); }
                            if (f.Length > 10 && f[10].Length > 0) mat.modelBase = f[10];
                            mat.fileScale = f.Length > 11 && f[11] == "raw";
                            break;
                        case "col":
                            if (mat == null) { bad++; break; }
                            mat.colors.Add(new PropC { n = f[1], r = P(f[2]), g = P(f[3]), b = P(f[4]), a = P(f[5]) });
                            break;
                        case "flt":
                            if (mat == null) { bad++; break; }
                            mat.floats.Add(new PropF { n = f[1], v = P(f[2]) });
                            break;
                        case "vec":
                            if (mat == null) { bad++; break; }
                            mat.vecs.Add(new PropV { n = f[1], x = P(f[2]), y = P(f[3]), z = P(f[4]), w = P(f[5]) });
                            break;
                        default: bad++; break;
                    }
                }
                catch { bad++; }
                if (bad != before && invalid.Count < 10) invalid.Add(lineNumber);
            }
        }

        private static string Format(IEnumerable<CarRec> cars)
        {
            var sb = new StringBuilder("CarPaint\t1\n");
            foreach (var c in cars)
            {
                sb.Append("car\t").Append(c.key ?? "-").Append('\t').Append(c.model).Append('\t')
                  .Append(F(c.pos.x)).Append('\t').Append(F(c.pos.y)).Append('\t').Append(F(c.pos.z)).Append('\n');
                if (c.exactOnly) sb.Append("parked\n");
                foreach (var id in c.previousIds) sb.Append("alias\t").Append(id).Append('\n');
                if (c.stance.Active)
                {
                    sb.Append("stance").Append(AxleText(c.stance.front));
                    if (!c.stance.front.Equals(c.stance.rear)) sb.Append(AxleText(c.stance.rear));
                    sb.Append('\n');
                }
                foreach (var pose in c.poses.Lines) sb.Append(pose).Append('\n');
                foreach (var d in c.decor)
                    sb.Append("decor\t").Append(d.path).Append('\t').Append(F(d.px)).Append('\t').Append(F(d.py)).Append('\t').Append(F(d.pz))
                      .Append('\t').Append(F(d.rx)).Append('\t').Append(F(d.ry)).Append('\t').Append(F(d.rz)).Append('\t').Append(F(d.size)).Append(d.mirror ? "\t1" : "").Append('\n');
                foreach (var m in c.mats)
                {
                    sb.Append("mat\t").Append(m.name).Append('\t').Append(m.flat ? "1" : "0").Append('\n');
                    if (!m.flat && m.opacity < 0.995f) sb.Append("opacity\t").Append(F(m.opacity)).Append('\n');
                    if (m.skin != null) sb.Append("skin\t").Append(m.skin).Append('\t').Append(m.skinProp ?? "").Append('\n');
                    if (m.model != null)
                        sb.Append("model\t").Append(m.model).Append('\t').Append(m.modelRot).Append('\t').Append(F(m.modelScale))
                      .Append('\t').Append(F(m.modelRx)).Append('\t').Append(F(m.modelRy)).Append('\t').Append(F(m.modelRz))
                      .Append('\t').Append(F(m.modelPx)).Append('\t').Append(F(m.modelPy)).Append('\t').Append(F(m.modelPz))
                      .Append('\t').Append(m.modelBase ?? "").Append(m.fileScale ? "\traw" : "").Append('\n');
                    foreach (var k in m.colors)
                        sb.Append("col\t").Append(k.n).Append('\t').Append(F(k.r)).Append('\t').Append(F(k.g)).Append('\t').Append(F(k.b)).Append('\t').Append(F(k.a)).Append('\n');
                    foreach (var k in m.floats)
                        sb.Append("flt\t").Append(k.n).Append('\t').Append(F(k.v)).Append('\n');
                    foreach (var k in m.vecs)
                        sb.Append("vec\t").Append(k.n).Append('\t').Append(F(k.x)).Append('\t').Append(F(k.y)).Append('\t').Append(F(k.z)).Append('\t').Append(F(k.w)).Append('\n');
                }
            }
            return sb.ToString();
        }

        public static List<CarRec> Load()
        {
            readOnly = false;
            lastSaved = null;
            var cars = new List<CarRec>();
            destination = File.Exists(Recovery) ? Recovery : FilePath;
            string path = File.Exists(destination) ? destination : LegacyPath;
            try
            {
                if (!File.Exists(path)) { Plugin.Log.LogInfo("CarRecolorizator: no paint file yet (" + FilePath + ")"); return cars; }
                string text = File.ReadAllText(path);
                if (path == destination) lastSaved = text;
                Parse(text, cars, out int bad, out var invalid);
                if (bad != 0)
                {
                    readOnly = path == Recovery;
                    destination = Recovery;
                    lastSaved = null;
                    Plugin.Log.LogWarning($"Unreadable paint lines {string.Join(", ", invalid)} in {path}. " +
                        (readOnly ? "Recovery file damaged. Writes stopped." :
                         "Keeping the original untouched. Valid records and new edits will be saved in " + Recovery));
                }
                Plugin.Log.LogInfo("CarRecolorizator: read " + cars.Count + " painted car(s) from " + path + (bad > 0 ? " (" + bad + " bad line(s))" : ""));
            }
            catch (Exception e) { readOnly = true; Plugin.Log.LogWarning("CarRecolorizator: read only, could not read " + path + ": " + e.Message); }
            return cars;
        }

        public static bool Save(List<CarRec> cars)
        {
            if (readOnly) return false;
            string path = destination ?? FilePath;
            try
            {
                string text = Format(cars);
                if (text == lastSaved || (cars.Count == 0 && lastSaved == null)) return true;
                string tmp = path + ".tmp";
                File.WriteAllText(tmp, text);
                if (File.Exists(path)) File.Replace(tmp, path, path + ".bak");
                else File.Move(tmp, path);
                lastSaved = text;
                return true;
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("CarRecolorizator: could not write " + path + ": " + e.Message);
                return false;
            }
        }

        // ---- Easy Save reference id of a scene object (looked up by reflection so a missing API can't break the build) ----

        private static bool es3Init;
        private static PropertyInfo es3Current;
        private static MethodInfo es3Get;

        private static Type FindType(string full)
        {
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                try { var t = asm.GetType(full, false); if (t != null) return t; } catch { }
            }
            return null;
        }

        /// "es3:<id>" for an object the game's Easy Save knows, else null.
        public static string Es3Key(GameObject go)
        {
            try
            {
                if (!es3Init)
                {
                    es3Init = true;
                    var t = FindType("ES3Internal.ES3ReferenceMgrBase");
                    if (t != null)
                    {
                        es3Current = t.GetProperty("Current", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy);
                        foreach (var m in t.GetMethods(BindingFlags.Public | BindingFlags.Instance))
                        {
                            var ps = m.GetParameters();
                            if (m.Name == "Get" && ps.Length == 1 && ps[0].ParameterType == typeof(UnityEngine.Object) && m.ReturnType == typeof(long)) es3Get = m;
                        }
                    }
                    Plugin.Log.LogInfo("CarRecolorizator: Easy Save lookup " + (es3Current != null && es3Get != null ? "available" : "NOT available (position matching only)"));
                }
                if (es3Current == null || es3Get == null || go == null) return null;
                var mgr = es3Current.GetValue(null, null);
                if (mgr == null) return null;
                long id = (long)es3Get.Invoke(mgr, new object[] { go });
                return id > 0 ? "es3:" + id : null;
            }
            catch { return null; }
        }
    }
}
