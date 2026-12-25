using System;
using System.IO;
using System.Linq;
class SeedBuild {
    static string Get(string dir,string filename,string url) {
        string file=Path.Combine(dir,filename+".txt");
        return File.Exists(file)?File.ReadAllText(file):Db.Request(url);
    }
    static void Main(string[] args){
        var dir=args.Length==0?"work/inspect":args[0];
        var d=Db.Parse(Get(dir,"0",Db.Site),Get(dir,"1",Db.Tencent+"chess.js"),Get(dir,"2",Db.Tencent+"equip.js"));
        Console.WriteLine(d.Summary()+" 名单 "+d.Teams.Count(x=>x.Keys!=null));
        int full=0,n=0;
        foreach(var t in d.Teams){
            try{
                if(!File.Exists(Path.Combine(dir,t.Id+".txt")))System.Threading.Thread.Sleep(1100);
                t.Layout=Formations.ReadGuide(d,t,Get(dir,t.Id,Db.DetailUrl(d,t)));
                if(t.Layout.Early==null||t.Layout.Middle==null)Console.WriteLine("缺少过渡站位 "+t.Name);
                var missing=t.Layout.Final.Pieces.Where(x=>x.Estimated).Select(x=>x.Name).ToArray();
                if(missing.Length==0)full++;else Console.WriteLine("推算 "+t.Name+" "+String.Join(" ",missing));
                n++;
            }catch(Exception e){Console.WriteLine(t.Name+" "+e);if(n==0)throw;}
        }
        Console.WriteLine("有站位 "+n+"  完整匹配 "+full);
        d.Check();if(n==d.Teams.Count)Db.Save("seed.json",Db.Json().Serialize(d));
    }
}
