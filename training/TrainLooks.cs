using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Text;
using System.Drawing;
using System.Reflection;

// Compile against the deployed WPF assembly. Only read images in the training split.
// Usage: TrainLooks <manifest> <1440x810 png folder> <output bin>
class TrainLooks {
    static void Main(string[] args){
        var db=Db.Read();
        var extract=typeof(Db).Assembly.GetType("PieceFeatures").GetMethod("Extract");
        var examples=new List<KeyValuePair<string,byte[]>>();
        var rows=File.ReadAllLines(args[0],Encoding.UTF8).Where(line=>!line.StartsWith("#")&&line.Trim()!="").Select(line=>line.Split(' ')).ToArray();
        if(rows.GroupBy(line=>line[1]).Any(g=>g.Count()!=1))throw new InvalidDataException("Split overlap");
        foreach(var row in rows.Where(line=>line[0]=="train")){
            using(var frame=LiveEngine.Import(Path.Combine(args[1],"f1440_"+row[1]+".png"))){
                if(frame.Width!=1440||frame.Height!=810)throw new InvalidDataException();
                var pixels=HudReader.Bytes(frame);
                foreach(var entry in row.Skip(2)){
                    var f=entry.Split(',');var p=new Point(int.Parse(f[0].TrimStart('b')),int.Parse(f[1]));
                    if(!db.Heroes.Any(h=>h.Name==f[2]&&h.Cost>0)||p.X<34||p.X>=1406||p.Y<1||p.Y>710)throw new InvalidDataException(entry);
                    var vec=(byte[])extract.Invoke(null,new object[]{pixels,1440,810,p,0d});
                    examples.Add(new KeyValuePair<string,byte[]>(f[2],vec));
                }
            }
        }
        using(var w=new BinaryWriter(File.Create(args[2]),Encoding.UTF8)){
            w.Write("local-looks-v1");w.Write(db.Set);w.Write(examples.Count);
            foreach(var x in examples){w.Write(x.Key);w.Write(x.Value);}
        }
        Console.WriteLine("{0} vectors, {1} heroes",examples.Count,examples.Select(q=>q.Key).Distinct().Count());
    }
}
