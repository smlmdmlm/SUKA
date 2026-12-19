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
            record.GetType().GetField("key").SetValue(record, "es3:272");
            Check(Save(records) && File.ReadAllText(path) == data.Replace("es3:271", "es3:272"),
                  "paint, skin, model size, pose and decoration round trip");
            Check(File.ReadAllText(path + ".bak") == data, "paint backup");
            var bad = data + "col\tbad\n";
            File.WriteAllText(path, bad);
            Check(!Save(Load()) && File.ReadAllText(path) == bad, "damaged paint file is not overwritten");
        }
        finally { temp.Delete(true); }
    }
}
