using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

// Build with build.ps1 -VideoTrainer. Use the production feature extractor and
// resolver. Test inputs are annotated positions, not full-frame detection tests.
internal static class TrainVideoLooks {
    sealed class Example {
        public string Split,Image,Hero,Source,Hash;
        public int X,Y,Height;
        public byte[] Vector;
    }
    static Example Parse(string line,Snapshot db){
        var a=line.Split('\t');
        if(a.Length!=8||!new[]{"train","test","alternate"}.Contains(a[0])||
            Path.GetFileName(a[1])!=a[1]||a[1].IndexOfAny(Path.GetInvalidFileNameChars())>=0||
            !(a[6].StartsWith("https://")||a[6].StartsWith("local://"))||
            db.Heroes.Count(h=>h.Cost>0&&h.Name==a[5])!=1)throw new InvalidDataException(line);
        return new Example{Split=a[0],Image=a[1],X=int.Parse(a[2]),Y=int.Parse(a[3]),
            Height=int.Parse(a[4]),Hero=a[5],Source=a[6],Hash=a[7]};
    }
    static void Extract(string folder,IEnumerable<Example> rows){
        foreach(var group in rows.GroupBy(x=>x.Image,StringComparer.OrdinalIgnoreCase)){
            var file=Path.Combine(folder,group.Key);
            string hash;
            using(var sha=SHA256.Create())
            using(var stream=File.OpenRead(file))
                hash=BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","").ToLowerInvariant();
            if(group.Any(x=>hash!=x.Hash)||group.GroupBy(x=>new{x.X,x.Y}).Any(g=>g.Count()>1))
                throw new InvalidDataException("Image or annotation mismatch: "+group.Key);
            using(var frame=LiveEngine.Import(file)){
                var pixels=HudReader.Bytes(frame);
                foreach(var x in group){
                    double unit=x.Height/540d;
                    if(x.Height<240||x.Height>9000||x.X<23*unit||x.X+23*unit>=frame.Width||
                        x.Y<0||x.Y+66*unit>=frame.Height)throw new InvalidDataException(group.Key+" "+x.Hero+" clipped");
                    x.Vector=PieceFeatures.Extract(pixels,frame.Width,frame.Height,new Point(x.X,x.Y),x.Height);
                    if(x.Vector.Count(b=>b>15)<100)throw new InvalidDataException(group.Key+" empty descriptor");
                }
            }
        }
    }
    static void Evaluate(Example[] holdout,Snapshot db,FeatureBook.Ref[] trained){
        var allowed=new HashSet<string>(db.Heroes.Where(h=>h.Cost>0).Select(h=>h.Name));
        var manual=PersonalBook.Read(db);
        var baseline=new FeatureBook().Pieces.Concat(manual).Where(h=>allowed.Contains(h.Name)).ToArray();
        var saved=new AutoLooks(db);
        Console.WriteLine("split\tfile\ttruth\tbest_video\tscore\tgap\told\tnew");
        foreach(var ex in holdout){
            var view=new Readout();
            var hit=new PieceHit{FromDetector=true,Vector=ex.Vector};
            var primary=baseline.GroupBy(p=>p.Name).ToDictionary(g=>g.Key,g=>g.Max(p=>PieceFeatures.Similarity(ex.Vector,p.Vector)));
            CpuBoard.Verify(hit,db,view,primary);
            saved.Match(hit,db,view,primary);
            string old=hit.Name;
            if(old==""||!manual.Any(f=>f.Name==old))saved.MatchVideo(hit,db,view,trained,baseline);
            var top=trained.GroupBy(p=>p.Name).Select(g=>new{Name=g.Key,S=g.Max(p=>PieceFeatures.Shape(ex.Vector,p.Vector))})
                .OrderByDescending(p=>p.S).ToArray();
            double rival=baseline.Where(q=>q.Name!=top[0].Name).Select(q=>PieceFeatures.Shape(ex.Vector,q.Vector)).Concat(top.Skip(1).Select(p=>p.S)).DefaultIfEmpty().Max();
            Console.WriteLine("{0}\t{1}\t{2}\t{3}\t{4:F3}\t{5:F3}\t{6}\t{7}",ex.Split,ex.Image,ex.Hero,
                top[0].Name,top[0].S,top[0].S-rival,old==""?"-":old,hit.Name==""?"-":hit.Name);
        }
    }
    static int Main(string[] args){
        try {
            if(args.Length!=3&&args.Length!=4)throw new ArgumentException("TrainVideoLooks <S19-video.tsv> <images> <new pack> [local.tsv]");
            var db=Db.Read();
            if(db.Set!=19||new FeatureBook().Set!=19)throw new InvalidDataException("Requires the S19 roster.");
            var lines=File.ReadLines(args[0],Encoding.UTF8);
            if(args.Length==4)lines=lines.Concat(File.ReadLines(args[3],Encoding.UTF8));
            var rows=lines.Where(l=>l.Length>0&&l[0]!='#').Select(l=>Parse(l,db)).ToArray();
            var train=rows.Where(x=>x.Split=="train").ToArray();
            var other=rows.Where(x=>x.Split!="train").ToArray();
            if(train.Length<1||train.Length>128||rows.GroupBy(x=>x.Hash).Any(g=>g.Select(x=>x.Split).Distinct().Count()>1||g.Select(x=>x.Image).Distinct().Count()>1)
               ||other.Any(x=>train.Any(t=>t.Source==x.Source)!=(x.Split=="alternate")))
                throw new InvalidDataException("Check split, source overlap or count.");
            Extract(args[1],train);
            var refs=train.Select(x=>new FeatureBook.Ref{Name=x.Hero,Vector=x.Vector}).ToArray();
            Extract(args[1],other);
            Evaluate(other,db,refs);
            // Never truncate an existing pack or write validation images into the pack.
            using(var output=new BinaryWriter(File.Open(args[2],FileMode.CreateNew,FileAccess.Write),Encoding.UTF8)){
                output.Write("local-looks-v1");output.Write(db.Set);output.Write(refs.Length);
                foreach(var item in refs){output.Write(item.Name);output.Write(item.Vector);}
            }
            Console.WriteLine("Saved {0} vectors for {1} heroes from {2} videos",refs.Length,
                train.Select(q=>q.Hero).Distinct().Count(),train.Select(q=>q.Source).Distinct().Count());
            return 0;
        }catch(Exception error){Console.Error.WriteLine(error.Message);return 1;}
    }
}
