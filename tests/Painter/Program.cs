// Run in a separate process with the release plugin and local game libraries.
// All reads and writes by the paint store are redirected to a disposable directory.
using System;
using System.IO;
using System.Reflection;
using System.Collections;

class PainterRegression
{
    static void Check(bool ok, string detail)
    {
        if (!ok) throw new Exception(detail);
        Console.WriteLine("Passed " + detail);
    }

    static void Main(string[] args)
    {
        if (args.Length != 2) throw new ArgumentException("Pass the built Apocars.dll and game folder");
        var pluginPath = Path.GetFullPath(args[0]);
        var folders = new[] { Path.GetDirectoryName(pluginPath), Path.Combine(args[1], "BepInEx/core"),
                             Path.Combine(args[1], "Apocalypter_Data/Managed") };
        AppDomain.CurrentDomain.AssemblyResolve += (_, request) =>
        {
            foreach (var folder in folders)
            {
                string path = Path.Combine(folder, new AssemblyName(request.Name).Name + ".dll");
                if (File.Exists(path)) return Assembly.LoadFrom(path);
            }
            return null;
        };
        var plugin = Assembly.LoadFrom(pluginPath);
        var bep = Assembly.LoadFrom(Path.Combine(folders[1], "BepInEx.dll"));
        var temp = Directory.CreateTempSubdirectory("suka-paint-");
        try
        {
            var paths = bep.GetType("BepInEx.Paths", true);
            paths.GetProperty("ConfigPath").SetValue(null, temp.FullName);
            paths.GetProperty("PluginPath").SetValue(null, temp.FullName);
            var bridge = plugin.GetType("CarRecolorizator.Plugin", true);
            var logger = Activator.CreateInstance(bep.GetType("BepInEx.Logging.ManualLogSource"), "SUKA test");
            bridge.GetField("Log", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, logger);
            var configType = bep.GetType("BepInEx.Configuration.ConfigFile", true);
            string cfgPath = Path.Combine(temp.FullName, "test.cfg");
            var cfg = Activator.CreateInstance(configType, cfgPath, false);
            var flags = BindingFlags.Static | BindingFlags.NonPublic;
            bridge.GetMethod("Bind", flags).Invoke(null, new object[] { cfg });
            object Setting(string name)
            {
                var setting = bridge.GetField(name, flags).GetValue(null);
                return setting.GetType().GetProperty("Value").GetValue(setting);
            }
            Check(Setting("Hotkey").ToString() == "PageUp" && !(bool)Setting("ModelsOn"), "painter defaults");
            var editor = bridge.GetField("ModelsOn", flags).GetValue(null);
            editor.GetType().GetProperty("Value").SetValue(editor, true);
            Check((bool)Setting("ModelsOn") && File.ReadAllText(cfgPath).Contains("EnableGlbEditor = true"), "manual editor opt-in");
            var helper = plugin.GetType("CarRecolorizator.Models", true).GetMethod("IsHelper", BindingFlags.NonPublic | BindingFlags.Static);
            bool Marked(string name) => (bool)helper.Invoke(null, new object[] {name});
            Check(Marked("collider_exhaust") && Marked("COLLIDER_box.001") &&
                  !Marked("exhaust") && !Marked("my_collider_mesh") && !Marked("Cube"), "only named collision helpers");
            var store = plugin.GetType("CarRecolorizator.Store", true);
            var path = (string)store.GetProperty("FilePath").GetValue(null);
            Check(path == Path.Combine(temp.FullName, "CarRecolorizator.txt"), "paint store isolation");
            IList Load() => (IList)store.GetMethod("Load").Invoke(null, null);
            bool Save(IList cars) => (bool)store.GetMethod("Save").Invoke(null, new object[] { cars });
            string data = "CarPaint\t1\ncar\tes3:271\tcarrier\t0\t1\t2\n" +
                "decor\tdecorations/mirror.glb\t1\t2\t3\t0\t0\t0\t1\t1\n" +
                "mat\t@hinge_bumper_front/bumper_1#0\t0\nskin\ttest/red.png\t_MainTex\n" +
                "model\tbumpers/manual.glb\t0\t1.5\t0\t90\t0\t1\t2\t3\tbumper\traw\n" +
                "col\t_Color\t1\t0\t0\t1\n";
            File.WriteAllText(path, data);
            var records = Load();
            Check(records.Count == 1, "original 1.1.2 record load");
            var record = records[0];
            var fallback = store.GetMethod("LegacyCandidate",BindingFlags.Static|BindingFlags.NonPublic);
            bool Legacy(object row) => (bool)fallback.Invoke(null,new object[]{row});
            Check(!Legacy(record), "known car ID cannot transfer via model or proximity");
            Check(Legacy(Activator.CreateInstance(record.GetType())), "anonymous legacy record supported");
            var decor = (IList)record.GetType().GetField("decor").GetValue(record);
            Check((bool)decor[0].GetType().GetField("mirror").GetValue(decor[0]), "decoration mirror flag restored");
            record.GetType().GetField("key").SetValue(record, "es3:272");
            Check(Save(records) && File.ReadAllText(path) == data.Replace("es3:271", "es3:272"),
                  "paint, skin, model size, pose and decoration round trip");
            Check(File.ReadAllText(path + ".bak") == data, "paint backup");
            const BindingFlags privateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
            string stanceOnly = "CarPaint\t1\ncar\tes3:271\tcarrier\t0\t1\t2\nstance\t-7.5\t45\t20\t5\t-6\n";
            File.WriteAllText(path, stanceOnly);
            Check(Save(Load()) && File.ReadAllText(path) == stanceOnly, "stance-only vehicle round trip");
            var split = stanceOnly.TrimEnd() + "\t5\t-10\t-5\t2\t3\n";
            File.WriteAllText(path, split);
            Check(Save(Load()) && File.ReadAllText(path) == split, "independent front and rear stance round trip");
            string poses = "alias\tes3:101\nstance\t-5\t30\t12\t4\t-3\n";
            for (int i=0; i<10; i++) poses += $"pose\t@hinge_exhaust#0\texhausts/model{i}.glb\t1.2\t0\t90\t0\t{i}\t0\t0\t1\n";
            data = data.Replace("decor\t", poses + "decor\t");
            var bad = data + "col\tbad\n";
            File.WriteAllText(path, bad);
            var recovered = Load();
            var carKey = recovered[0].GetType().GetField("key");
            carKey.SetValue(recovered[0], null);
            Check(!Legacy(recovered[0]), "alias prevents fallback even without primary ID");
            carKey.SetValue(recovered[0], "es3:800");
            Check(Save(recovered) && File.ReadAllText(path) == bad, "damaged paint file is not overwritten");
            var again = Load();
            Check(again.Count == 1 && (string)carKey.GetValue(again[0]) == "es3:800", "recovery file survives restart");
            Check(File.ReadAllText(Path.Combine(temp.FullName, "CarRecolorizator.recovered.txt")) ==
                data.Replace("es3:271", "es3:800"), "preserve valid paint, decoration and GLB pose");
            // The garage codec is independent of the painter's active file / recovery state.
            var writeGarage = store.GetMethod("WriteGarageRecord",flags);
            var readGarage = store.GetMethod("ReadGarageRecord",flags);
            string packed = (string)writeGarage.Invoke(null, new object[]{again[0]});
            Check(!packed.Contains("es3:") && packed.Contains("stance\t") && packed.Contains("decor\t") &&
                packed.Contains("pose\t") && packed.Contains("skin\t") && packed.Contains("model\t"),
                "portable garage look contains approved styling but no previous save IDs");
            var unpacked = readGarage.Invoke(null,new object[]{packed});
            Check((string)writeGarage.Invoke(null,new object[]{unpacked})==packed, "garage look round trip");
            foreach (var broken in new [] {packed + packed, packed + "alias\tes3:123\n",
                packed.Replace("test/red.png","https://example.test/skin.png"),
                packed.Replace("bumpers/manual.glb","../outside.glb"),
                packed.Replace("decorations/mirror.glb",@"..\outside.glb"),
                packed.Replace("exhausts/model0.glb","C:/outside.glb")})
            {
                try { readGarage.Invoke(null,new object[]{broken}); throw new Exception("accepted unsafe look"); }
                catch (TargetInvocationException e) when (e.InnerException is InvalidDataException) {}
            }
            Check(Save(again) && File.ReadAllText(path)==bad, "rejected garage imports leave recovery target intact");
            var exact = again[0].GetType().GetField("exactOnly", privateInstance);
            exact.SetValue(again[0],true);
            Check(Save(again) && (bool)exact.GetValue(Load()[0]),"parked paint uses ID-only restoration");
            object bank = again[0].GetType().GetField("poses", privateInstance).GetValue(again[0]);
            var type = bank.GetType();
            var pack = (string)type.GetMethod("Export",privateInstance).Invoke(bank,new object[]{temp.FullName, "carrier"});
            Check(!File.ReadAllText(Path.Combine(temp.FullName,pack)).Contains("es3:"),"export has no save IDs");
            var copy = Activator.CreateInstance(type);
            void Read(string car) => type.GetMethod("ReadPacks",privateInstance).Invoke(copy,new object[]{temp.FullName,car});
            Read("other");
            Check((int)type.GetProperty("Count",privateInstance).GetValue(copy)==0,"other cars excluded");
            Read("carrier");
            for (int i=0; i<10; i++)
            {
                object[] pick={"@hinge_exhaust#0",$"exhausts/model{i}.glb",null};
                if (!(bool)type.GetMethod("Lookup",privateInstance).Invoke(copy,pick) ||
                    (float)pick[2].GetType().GetField("px").GetValue(pick[2]) != i) throw new Exception("preset mismatch");
            }
            Check((int)type.GetProperty("Count",privateInstance).GetValue(copy)==10,"ten exported exhaust placements reloaded");
        }
        finally { temp.Delete(true); }
    }
}
