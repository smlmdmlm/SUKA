using System;
using System.IO;
using System.Collections.Generic;
using Row = System.Collections.Generic.Dictionary<string, object>;

namespace Apocars
{
    // One bank is embedded in the current world save. Creative slots are
    // independent portable files. Never deserialize into a live scene object.
    internal sealed class GarageBook
    {
        internal const int Count = 20;
        internal const int Limit = 2 * 1024 * 1024;
        internal sealed class Slot
        {
            internal string label, model, car, looks, photo, fuel;
            internal Row Record() => new Row { ["format"]="SUKA-1", ["name"]=label, ["model"]=model,
                ["vehicle"]=car, ["looks"]=looks, ["preview"]=photo, ["fuel"]=fuel };
            internal static Slot Read(object row)
            {
                string name = Json.Str(row,"name"), model = Json.Str(row,"model"), car = Json.Str(row,"vehicle");
                if (Json.Str(row,"format") != "SUKA-1" || string.IsNullOrWhiteSpace(name) || name.Length > 48 ||
                    string.IsNullOrWhiteSpace(model) || model.Length > 256 || string.IsNullOrEmpty(car))
                    throw new InvalidDataException("Invalid or incompatible garage slot.");
                return new Slot { label=name, model=model, car=car, looks=Json.Str(row,"looks",""),
                    photo=Json.Str(row,"preview",""), fuel=Json.Str(row,"fuel","") };
            }
            internal Slot Renamed(string name)
            {
                var copy = (Slot)MemberwiseClone();
                copy.label = name.Trim();
                if (copy.label.Length == 0 || copy.label.Length > 48) throw new InvalidDataException("Use a name of 1–48 characters.");
                return copy;
            }
        }

        internal readonly Slot[] slots = new Slot[Count];
        internal readonly string[] errors = new string[Count];
        private readonly string[] original = new string[Count];
        private string folder;
        internal static GarageBook Decode(string data)
        {
            var book = new GarageBook();
            if (string.IsNullOrEmpty(data)) return book;
            var rows = Json.Arr(Json.Read(data), "garage1");
            if (rows == null || rows.Count != Count) throw new InvalidDataException("Garage data unreadable. Slots locked.");
            for (int i=0; i<Count; i++) if (rows[i]!=null) book.slots[i]=Slot.Read(rows[i]);
            return book;
        }
        internal string With(int index, Slot replacement)
        {
            var rows = new List<object>();
            for (int i=0; i<Count; i++)
            {
                var slot = i == index ? replacement : slots[i];
                rows.Add(slot?.Record());
            }
            return Json.Write(new Row { ["garage1"]=rows }, false);
        }
        private string FileAt(int i) => Path.Combine(folder,"Slot" + (i+1).ToString("00") + ".suka.json");
        private static string Contents(string file)
        {
            if (!File.Exists(file)) return null;
            if (new FileInfo(file).Length > Limit) throw new InvalidDataException("Preset file exceeds 2 MB.");
            return File.ReadAllText(file);
        }
        internal static GarageBook Creative(string directory)
        {
            var book = new GarageBook { folder=directory };
            Directory.CreateDirectory(directory);
            for (int i=0;i<Count;i++)
            {
                try
                {
                    var text = book.original[i] = Contents(book.FileAt(i));
                    if (text != null) book.slots[i] = Slot.Read(Json.Read(text));
                }
                catch (Exception e) { book.errors[i] = e.Message; }
            }
            return book;
        }
        internal void WriteCreative(int i, Slot slot)
        {
            var file = FileAt(i);
            if (errors[i]!=null || Contents(file)!=original[i]) throw new IOException("Slot file changed. Reopen the garage.");
            string data = null;
            if (slot == null) File.Delete(file);
            else
            {
                data = Json.Write(slot.Record(), false);
                if (System.Text.Encoding.UTF8.GetByteCount(data)>Limit) throw new IOException("Preset exceeds 2 MB.");
                Slot.Read(Json.Read(data));
                string temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    File.WriteAllText(temp,data);
                    if (original[i] == null) File.Move(temp,file);
                    else File.Replace(temp,file,null);
                }
                finally { if (File.Exists(temp)) File.Delete(temp); }
            }
            original[i]=data;
            slots[i]=slot;
        }
    }
}
