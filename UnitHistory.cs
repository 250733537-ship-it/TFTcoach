using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

// Short-lived continuity between two preparation frames. Never accepts a shop name
// as a board identity. The previous piece must have been visible and identified.
internal sealed class UnitHistory {
    PieceHit[] prior=new PieceHit[0];
    long at=-1;
    int width,height;
    public void Clear(){prior=new PieceHit[0];at=-1;}
    static bool Close(PieceHit a,PieceHit b,int w,int h){
        return a.Reserve==b.Reserve&&Math.Abs(a.X-b.X)<w*.019&&Math.Abs(a.Y-b.Y)<h*.030;
    }
    public void Apply(List<PieceHit> now,Readout r,Snapshot d,int w,int h,long ms){
        if(r.Partial||now.Count==0){Clear();return;}
        if(at>=0&&ms-at<=12500&&width==w&&height==h){
            var missing=prior.Where(q=>!now.Any(z=>Close(q,z,w,h))).ToArray();
            var added=now.Where(q=>!prior.Any(z=>Close(q,z,w,h))).ToArray();
            var unique=missing.Length==1&&added.Length==1;
            var rules=TraitRules.For(d);
            foreach(var item in now.Where(t=>t.Name==""&&t.Vector!=null)){
                PieceHit old=null;
                if(unique&&item==added[0])old=missing[0];
                else old=prior.FirstOrDefault(p=>Close(p,item,w,h));
                if(old==null||old.Name==""||old.Vector==null)continue;
                bool moved=!Close(old,item,w,h);
                var baseVector=old.Anchor??old.Vector;
                double match=PieceFeatures.Similarity(item.Vector,baseVector);
                string support=item.Reserve?"":CpuBoard.Support(d,rules,r,old.Name);
                // Low margins require a matching active trait and a unique source and destination.
                if(match<(moved?(support!=""?.675:.742):.785))continue;
                if(item.Candidate!=""&&item.Candidate!=old.Name&&item.Similarity>=match+.02)continue;
                if(moved&&now.Any(z=>z!=item&&z.Vector!=null&&PieceFeatures.Similarity(z.Vector,baseVector)>match+.035))continue;
                item.Name=old.Name;item.Support=support;item.Anchor=baseVector;
                item.Proof=moved?(old.Reserve&&!item.Reserve?"从备战席上场":"换位后外观吻合"):"与前帧外观吻合";
                item.Candidate=item.Name;item.Similarity=Math.Round(match,3);
                item.Gap=0;
            }
        }
        prior=now.Select(t=>new PieceHit{X=t.X,Y=t.Y,Reserve=t.Reserve,Name=t.Name,
            Anchor=t.Anchor,Vector=t.Vector}).ToArray();width=w;height=h;at=ms;
    }
}

// Never receives raw frames. Only an explicit click on a confirmed name may write.
internal static class PersonalBook {
    const int Limit=96;
    static string FileName {get{return Path.Combine(Db.Root,"piece-looks.v1");}}
    static string Version(Snapshot db){return "v1/"+db.Set+"/"+db.CN+"/"+db.Patch;}
    public static bool Exists {get{return File.Exists(FileName);}}
    public static void Clear(){File.Delete(FileName);}
    public static List<FeatureBook.Ref> Read(Snapshot db){
        var ls=new List<FeatureBook.Ref>();
        if(!Exists)return ls;
        try{
            if(new FileInfo(FileName).Length>350000)return ls;
            using(var input=new StreamReader(FileName,Encoding.UTF8)){
                if(input.ReadLine()!=Version(db))return ls;
                for(int i=0;i<Limit;i++){
                    string line=input.ReadLine();if(line==null)break;
                    var fields=line.Split('\t');
                    if(fields.Length!=2||!db.Heroes.Any(h=>h.Cost>0&&h.Name==fields[0]))continue;
                    var vector=Convert.FromBase64String(fields[1]);
                    if(vector.Length==PieceFeatures.Length)ls.Add(new FeatureBook.Ref{Name=fields[0],Vector=vector});
                }
            }
        }catch(IOException){ls.Clear();}catch(FormatException){ls.Clear();}catch(UnauthorizedAccessException){ls.Clear();}
        return ls;
    }
    public static void Save(Snapshot db,string name,byte[] vector){
        if(vector==null||vector.Length!=PieceFeatures.Length||!db.Heroes.Any(h=>h.Cost>0&&h.Name==name))
            throw new ArgumentException("没有有效的英雄或外观。");
        var ls=Read(db);
        ls.RemoveAll(x=>PieceFeatures.Score(x.Vector,vector,0,0)>.985);
        while(ls.Count(x=>x.Name==name)>=2)ls.Remove(ls.First(x=>x.Name==name));
        if(ls.Count>=Limit)ls.RemoveAt(0);
        ls.Add(new FeatureBook.Ref{Name=name,Vector=vector});
        var temp=FileName+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            using(var output=new StreamWriter(temp,false,new UTF8Encoding(false))){
                output.WriteLine(Version(db));
                foreach(var v in ls)output.WriteLine(v.Name+"\t"+Convert.ToBase64String(v.Vector));
            }
            if(Exists)File.Replace(temp,FileName,null);else File.Move(temp,FileName);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
}
