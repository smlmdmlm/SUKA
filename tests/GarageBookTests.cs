using System;
using System.IO;
using System.Linq;
using Apocars;
using Slot = Apocars.GarageBook.Slot;
class GarageBookTests
{
    static void Check(bool ok,string message) { if(!ok) throw new Exception(message);Console.WriteLine("Passed "+message); }
    static void Main()
    {
        var b=GarageBook.Decode(null);
        string data=null;
        for(int i=0;i<20;i++)
        {
            var slot=new Slot { label="Žlté auto "+i, model="kiri86", car="{\"id\":8509692317415034412}",
                looks="CarPaint\t1\nmodel\texhausts/test.glb\n",photo=new string('a',57600),fuel="11 L" };
            data=b.With(i,slot);
            b=GarageBook.Decode(data);
        }
        Check(b.slots.Count(x=>x!=null)==20 && b.slots[19].label=="Žlté auto 19", "20 survival slots");
        var before=data;
        var after=GarageBook.Decode(b.With(10,null));
        Check(after.slots.Count(x=>x!=null)==19 && after.slots[10]==null &&
            GarageBook.Decode(before).slots[10].model=="kiri86","consume exactly one survival slot and reload older save");
        var dir=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
        try {
            var c=GarageBook.Creative(dir);
            c.WriteCreative(0,b.slots[0]);
            c.WriteCreative(0,c.slots[0].Renamed("Marcel"));
            var loaded=GarageBook.Creative(dir);
            Check(loaded.slots[0].label=="Marcel" && loaded.slots[0].car==b.slots[0].car &&
                loaded.slots[0].looks==b.slots[0].looks, "rename, import and data fidelity");
            loaded.WriteCreative(0,null);
            Check(GarageBook.Creative(dir).slots[0]==null,"creative delete");
            File.WriteAllText(Path.Combine(dir,"Slot01.suka.json"),"garbage");
            bool caught=false;
            try { c.WriteCreative(0,b.slots[0]); } catch(IOException) { caught=true; }
            Check(caught && GarageBook.Creative(dir).errors[0]!=null,"preserve malformed external edits");
            Check(GarageBook.Decode(before).slots[0].label!="Marcel","survival unaffected by creative changes");
        } finally {Directory.Delete(dir,true);}
    }
}
