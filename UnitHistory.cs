using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

// Tracks have an absolute deadline measured from the last independent visual
// confirmation. Neither a recovered label nor its current crop renews that anchor.
internal sealed class UnitHistory {
    sealed class Track {
        public PieceHit Last;
        public long Seen,Confirmed;
        public int Missed,Reads;
    }
    sealed class Link {
        public PieceHit Unit;
        public Track Old;
        public bool Moved,Masked;
        public double Match,Rank;
    }
    List<Track> tracks=new List<Track>();
    PieceHit[] previous=new PieceHit[0];
    readonly BoardMemory memory=new BoardMemory();
    long at=-1;
    int width,height;
    public void Clear(){
        tracks.Clear();previous=new PieceHit[0];at=-1;memory.Clear();
    }
    internal static bool Close(PieceHit a,PieceHit b,int w,int h){
        return a.Reserve==b.Reserve&&Math.Abs(a.X-b.X)<w*.019&&Math.Abs(a.Y-b.Y)<h*.030;
    }
    static PieceHit SnapshotHit(PieceHit p){
        return new PieceHit{X=p.X,Y=p.Y,Reserve=p.Reserve,Name=p.Name,Automatic=p.Automatic,
            Anchor=p.Anchor,Vector=p.Vector,Badge=p.Badge,Stars=p.Stars,Votes=p.Votes,
            Prediction=p.Prediction,Confidence=p.Confidence,Lead=p.Lead,Candidate=p.Candidate};
    }
    // A classifier is independent of the shop. Its margin is a relative model
    // score, not a probability. Require the template to agree on the name.
    void Classify(PieceHit p){
        if(!p.FromDetector||p.UnderPanel||p.Name!=""||p.Vector==null||p.Prediction==""||
           p.Prediction!=p.Candidate||p.Lead<.033||p.Confidence<.19||
           p.Similarity<.65||p.Gap<.012)return;
        var prev=previous.FirstOrDefault(q=>Close(p,q,width,height)&&q.Vector!=null&&
            q.Prediction==p.Prediction&&q.Candidate==p.Candidate&&q.Votes>0);
        bool again=prev!=null&&PieceFeatures.Similarity(p.Vector,prev.Vector)>=.79;
        p.Votes=again?Math.Min(3,prev.Votes+1):1;
        bool strong=p.Confidence>=.32&&p.Lead>=.08&&p.Similarity>=.69&&p.Gap>=.035;
        bool corroborated=p.Votes>=2&&p.Confidence>=.22&&p.Lead>=.045&&
            (p.Support!=""&&p.Similarity>=.655||p.Similarity>=.695&&p.Gap>=.027);
        if(!strong&&!corroborated)return;
        p.Name=p.Candidate;p.Automatic=p.Classified=true;
        p.Proof=again?"连续外观与轻量分类一致":"轻量分类与外观一致";
    }
    Link Compare(Track t,PieceHit p,long ms){
        var q=t.Last;
        bool same=Close(p,q,width,height);
        if(q.Name==""||q.Vector==null||ms-t.Confirmed>12000||ms-t.Seen>6500)return null;
        if(p.Name!=""&&p.Name!=q.Name)return null;
        if(!same&&(!p.FromDetector||t.Missed>1||p.UnderPanel))return null;
        var anchor=q.Anchor??q.Vector;
        double match=PieceFeatures.Similarity(p.Vector,anchor);
        bool masked=false;
        if(p.Name==""){
            // A moved piece must win on its own appearance. Matching traits
            // alone do not link it to a vacant square or a sold bench copy.
            bool aligned=p.Candidate==q.Name&&p.Support!="";
            bool firm=match>=(q.Automatic?.83:same?.785:aligned?.735:.77);
            masked=!firm&&same&&p.FromDetector&&!p.Reserve&&t.Reads>=2&&t.Missed==0&&
                ms-t.Confirmed<3800&&p.Similarity<.735&&
                (p.UnderPanel&&match>=.44&&Math.Abs(p.X-q.X)<=width*.005&&Math.Abs(p.Y-q.Y)<=height*.009&&
                 p.Badge>0&&p.Badge==q.Stars&&PieceFeatures.Upper(p.Vector,anchor)>=.76||
                 match>=.61&&p.Candidate==q.Name&&PieceFeatures.Upper(p.Vector,anchor)>=.85);
            if(!firm&&!masked)return null;
            if(p.Candidate!=""&&p.Candidate!=q.Name&&p.Similarity>=match+.02&&!masked)return null;
            if(p.Prediction!=""&&p.Prediction!=q.Name&&p.Confidence>.32&&p.Lead>.085&&match<.84&&
               !(same&&p.Candidate==q.Name&&p.Similarity>=.79))return null;
            if(t.Missed>0&&match<.82)return null;
        }else if(!same&&match<.68)return null;
        return new Link{Unit=p,Old=t,Match=match,Moved=!same,Masked=masked,
            Rank=match+(same?.025:0)+(p.Name!=""?.15:0)-t.Missed*.018};
    }
    void LinkUnits(List<PieceHit> now,Readout r,Snapshot db,long ms){
        var options=new List<Link>();
        foreach(var p in now.Where(x=>x.Vector!=null)){
            foreach(var t in tracks){
                var link=Compare(t,p,ms);
                if(link!=null)options.Add(link);
            }
        }
        var used=new HashSet<Track>();var assigned=new Dictionary<PieceHit,Track>();
        foreach(var link in options.OrderByDescending(x=>x.Rank)){
            var item=link.Unit;var track=link.Old;var old=track.Last;
            if(used.Contains(track)||assigned.ContainsKey(item))continue;
            if(item.Name==""){
                // Two equally good destinations or two different identities
                // are ambiguous. Never let one previous piece fill two slots.
                if(options.Any(o=>o!=link&&o.Rank>=link.Rank-.035&&
                    (o.Unit==item&&o.Old.Last.Name!=old.Name||o.Old==track&&o.Unit!=item)))continue;
                item.Name=item.Candidate=old.Name;item.Automatic=old.Automatic;
                item.Anchor=old.Anchor??old.Vector;item.Recovered=true;
                item.Support=item.Reserve?"":CpuBoard.Support(db,TraitRules.For(db),r,old.Name);
                item.Similarity=Math.Round(link.Match,3);item.Gap=0;
                item.Proof=link.Masked?"局部遮挡，沿用同位上半身匹配":link.Moved?(old.Reserve&&!item.Reserve?"从备战席上场":!old.Reserve&&item.Reserve?"退回备战席":"换位后外观吻合"):
                    track.Missed>0?"遮挡后重新匹配":"多帧外观吻合";
            }
            if(item.Badge>0&&old.Badge==item.Badge&&track.Missed==0)item.Stars=item.Badge;
            used.Add(track);assigned[item]=track;
        }
        AutoLooks.CheckCopies(now);
        r.Classified=now.Count(x=>x.Classified&&x.Name!="");
        var next=new List<Track>();
        foreach(var item in now.Where(p=>p.Name!=""&&p.Vector!=null)){
            Track t;
            if(!assigned.TryGetValue(item,out t))t=new Track();
            if(!item.Recovered){t.Confirmed=ms;t.Reads=Math.Min(3,t.Reads+1);}
            else r.Tracked++;
            t.Seen=ms;t.Missed=0;t.Last=SnapshotHit(item);next.Add(t);
        }
        // Never retain a track whose position is now occupied by a new
        // confirmed unit. Keep at most two missing observations and no images.
        foreach(var t in tracks.Where(x=>!used.Contains(x)&&x.Missed<2&&ms-x.Seen<=5500)){
            if(now.Any(p=>p.Name!=""&&Close(p,t.Last,width,height)))continue;
            t.Missed++;next.Add(t);
        }
        tracks=next.Take(46).ToList();
    }
    public void Apply(List<PieceHit> now,Readout r,Snapshot db,int w,int h,long ms){
        if(r.Partial||r.Draft){Clear();return;}
        if(at>=0&&(ms<=at||ms-at>6500||width!=w||height!=h))Clear();
        width=w;height=h;at=ms;
        foreach(var item in now)Classify(item);
        LinkUnits(now,r,db,ms);
        previous=now.Select(SnapshotHit).ToArray();
    }
    internal void Observe(List<PieceHit> hits,Readout r,Snapshot db,PurchaseTrack purchases,long ms){
        if(!r.Partial&&!r.Draft)memory.Observe(hits,r,db,purchases,width,height,ms);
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
