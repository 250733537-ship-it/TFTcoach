using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

// Separate from bundled packs and explicit corrections. At most one bench and
// one board descriptor per hero. No video, bitmap, account or shop history.
internal sealed class AutoLooks {
    internal sealed class Sample {
        public string Name,Identity;
        public bool Bench;
        public byte[] Vector;
    }
    const int Limit=192;
    static readonly object gate=new object();
    static string FileName {get{return Path.Combine(Db.Root,"auto-looks.v1");}}
    static string Identity(Entry h){return h.Key+"/"+h.Icon;}
    static Entry Find(Snapshot db,string name){
        var heroes=db.Heroes.Where(h=>h.Cost>0&&h.Name==name&&!String.IsNullOrEmpty(h.Key)).Take(2).ToArray();
        return heroes.Length==1?heroes[0]:null;
    }
    List<Sample> samples;
    public int Count {get{return samples.Count;}}
    internal IEnumerable<FeatureBook.Ref> References(){
        return samples.Select(s=>new FeatureBook.Ref{Name=s.Name,Vector=s.Vector});
    }
    public bool HasBench(string name,byte[] vector){
        return samples.Any(s=>s.Name==name&&s.Bench&&PieceFeatures.Similarity(s.Vector,vector)>=.80);
    }
    public string[] Names {get{return samples.Select(s=>s.Name).Distinct().OrderBy(x=>x).ToArray();}}
    public AutoLooks(Snapshot db){lock(gate)samples=Read(db);}
    static List<Sample> Read(Snapshot db){
        var empty=new List<Sample>();
        try{
            if(!File.Exists(FileName)||new FileInfo(FileName).Length>512*1024)return empty;
            using(var f=new BinaryReader(File.OpenRead(FileName),Encoding.UTF8)){
                if(f.ReadString()!="auto-looks-v1"||f.ReadInt32()!=db.Set)return empty;
                int count=f.ReadInt32();
                if(count<0||count>Limit)return empty;
                var result=new List<Sample>();
                for(int i=0;i<count;i++){
                    var s=new Sample{Name=f.ReadString(),Identity=f.ReadString(),Bench=f.ReadBoolean(),
                        Vector=f.ReadBytes(PieceFeatures.Length)};
                    if(s.Vector.Length!=PieceFeatures.Length||s.Name.Length>60||s.Identity.Length>240)return empty;
                    var hero=Find(db,s.Name);
                    if(hero!=null&&Identity(hero)==s.Identity)result.Add(s);
                }
                return f.BaseStream.Position==f.BaseStream.Length?result:empty;
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}catch(FormatException){}catch(ArgumentException){}
        return empty;
    }
    static void Write(Snapshot db,List<Sample> list){
        string path=FileName,temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            using(var f=new BinaryWriter(File.Open(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None),Encoding.UTF8)){
                f.Write("auto-looks-v1");f.Write(db.Set);f.Write(list.Count);
                foreach(var s in list){f.Write(s.Name);f.Write(s.Identity);f.Write(s.Bench);f.Write(s.Vector);}
            }
            if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
    public static void Forget(Snapshot db,string name){
        lock(gate){
            if(name==null){File.Delete(FileName);return;}
            var list=Read(db);
            if(list.RemoveAll(s=>s.Name==name)==0)return;
            if(list.Count==0)File.Delete(FileName);else Write(db,list);
        }
    }
    internal bool Store(Snapshot db,string name,bool bench,byte[] vector){
        var hero=Find(db,name);
        if(hero==null||db.Set<1||vector==null||vector.Length!=PieceFeatures.Length||vector.Count(b=>b>15)<100)return false;
        lock(gate){
            var next=Read(db);
            // Explicit user labels and already confirmed examples have priority.
            if(PersonalBook.Read(db).Any(x=>x.Name!=name&&PieceFeatures.Similarity(x.Vector,vector)>.86))return false;
            if(next.Any(s=>s.Name==name&&s.Bench==bench||
                s.Name!=name&&PieceFeatures.Similarity(s.Vector,vector)>.88))return false;
            if(next.Count>=Limit)next.RemoveAt(0);
            next.Add(new Sample{Name=name,Identity=Identity(hero),Bench=bench,Vector=vector});
            Write(db,next);
            samples=next;return true;
        }
    }
    // Fallback for unresolved positions only. A saved name has to win visually
    // against both the regular catalog and all other automatic exemplars.
    internal void Match(PieceHit hit,Snapshot db,Readout r,Dictionary<string,double> primary){
        if(samples.Count==0||hit.Name!=""||!hit.FromDetector||r.Partial&&!hit.Reserve||hit.Vector==null)return;
        string name="";double best=0,other=0;
        foreach(var sample in samples){
            double score=PieceFeatures.Similarity(hit.Vector,sample.Vector);
            if(score>best){
                if(name!=sample.Name)other=best;
                name=sample.Name;best=score;
            }else if(sample.Name!=name&&score>other)other=score;
        }
        if(best<.81)return;
        foreach(var pair in primary)if(pair.Key!=name)other=Math.Max(other,pair.Value);
        string support=hit.Reserve?"":CpuBoard.Support(db,TraitRules.For(db),r,name);
        bool aligned=support!="";
        if(best<(aligned?.81:.82)||best-other<(aligned?.055:.065))return;
        hit.Automatic=true;
        hit.Name=hit.Candidate=name;hit.Support=support;hit.Similarity=Math.Round(best,3);
        hit.Gap=Math.Round(best-other,3);hit.Proof="自动学习的本机外观";
    }
    // Keep video scores out of the original colour cache. A weak, near-tied
    // colour guess can be corrected only with a much stronger shape match.
    internal void MatchVideo(PieceHit hit,Snapshot db,Readout r,FeatureBook.Ref[] videos,FeatureBook.Ref[] regular){
        if(hit.Automatic||!hit.FromDetector||hit.Vector==null||r.Draft||r.Partial&&!hit.Reserve)return;
        bool weak=hit.Name!="";
        if(weak&&(hit.Proof!=""||hit.Gap>=.06||hit.Similarity>=.80||hit.Candidate!=hit.Name))return;
        string winner="";double first=0,second=0;
        foreach(var v in videos){
            double score=PieceFeatures.Shape(hit.Vector,v.Vector);
            if(score>first){
                if(winner!=v.Name)second=first;
                winner=v.Name;first=score;
            }else if(winner!=v.Name)second=Math.Max(second,score);
        }
        if(first<.705||first-second<.04)return;
        string traits=hit.Reserve?"":CpuBoard.Support(db,TraitRules.For(db),r,winner);
        if(weak&&(first<.85||winner==hit.Name))return;
        double margin=weak?.11:traits==""?.053:.04;
        if(first<(traits==""?.73:.705)||first-second<margin)return;
        // Compare like with like. The main matcher uses colour, so recompute
        // its competitors' shape scores only for a promising new candidate.
        foreach(var f in regular)if(f.Name!=winner){
            second=Math.Max(second,PieceFeatures.Shape(hit.Vector,f.Vector));
            if(first-second<margin)return;
        }
        foreach(var f in samples)if(f.Name!=winner){
            second=Math.Max(second,PieceFeatures.Shape(hit.Vector,f.Vector));
            if(first-second<margin)return;
        }
        hit.Automatic=true;hit.Name=hit.Candidate=winner;hit.Support=traits;
        hit.Similarity=Math.Round(first,3);hit.Gap=Math.Round(first-second,3);
        hit.Proof="视频补样外观"+(traits==""?"":"与羁绊吻合");
    }
    // A shared trait alone must not create a weaker duplicate.
    internal static void CheckCopies(List<PieceHit> hits){
        foreach(var candidate in hits.Where(p=>p.Automatic&&p.Name!="")){
            var rival=hits.FirstOrDefault(p=>p!=candidate&&p.Reserve==candidate.Reserve&&p.Name==candidate.Name&&
                (!p.Automatic||p.Similarity>candidate.Similarity+.035));
            if(rival==null)continue;
            if(candidate.Similarity>=.88&&rival.Vector!=null&&PieceFeatures.Similarity(candidate.Vector,rival.Vector)>=.80)continue;
            candidate.Name="";candidate.Proof="重复候选，暂未确认";
        }
    }
}
