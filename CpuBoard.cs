using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Diagnostics;

internal sealed class CpuBoard : IDisposable {
    public bool FromRecording;
    readonly object gate=new object();
    readonly Stopwatch clock=Stopwatch.StartNew();
    readonly List<FeatureBook.Ref> learned=new List<FeatureBook.Ref>();
    List<FeatureBook.Ref> personal;
    sealed class Visual {
        public byte[] Vector;
        public Dictionary<string,double> Scores;
    }
    Dictionary<Point,Visual> last=new Dictionary<Point,Visual>();
    PurchaseTrack purchases=new PurchaseTrack();
    sealed class FieldCheck {
        public Point Position;public string Name,Trait,Stage;public int Count;public long At;public byte[] Vector;
    }
    FieldCheck pending;
    readonly UnitHistory history=new UnitHistory();
    RosterIcons icons;
    string[] fight=new string[0];
    long fightAt=-100000;
    FeatureBook book;
    YoloCpu engine;
    HudMap layout;
    string version="",round="";
    bool disposed;
    // Avoid blocking the WPF dispatcher when the game closes during a scan.
    public void Dispose(){
        if(Monitor.TryEnter(gate)){try{Close();}finally{Monitor.Exit(gate);}}
        else ThreadPool.QueueUserWorkItem(_=>{lock(gate)Close();});
    }
    void Close(){disposed=true;if(engine!=null)engine.Dispose();engine=null;Reset();}
    public void Reset(){lock(gate){history.Clear();pending=null;fight=new string[0];fightAt=-100000;last.Clear();learned.Clear();personal=null;purchases=new PurchaseTrack();round="";}}
    // Only the extracted appearance stays in this session. Never queue screenshots.
    void Learn(string name,byte[] vector){
        learned.RemoveAll(f=>PieceFeatures.Score(f.Vector,vector,0,0)>.985);
        learned.Add(new FeatureBook.Ref{Name=name,Vector=vector});
        if(learned.Count>36)learned.RemoveAt(0);
        last.Clear();
    }
    public bool Label(PieceHit hit,string name,Snapshot db){
        if(!Monitor.TryEnter(gate))return false;
        try{
            if(disposed||hit.Vector==null||version!=db.Set+"/"+db.CN+"/"+db.Patch||
                !db.Heroes.Any(h=>h.Cost>0&&h.Name==name))return false;
            Learn(name,hit.Vector);return true;
        }finally{Monitor.Exit(gate);}
    }
    static bool Near(Point p,Point q,int w,int h){
        return Math.Abs(p.X-q.X)<w*.024 && Math.Abs(p.Y-q.Y)<h*.018;
    }
    static bool ColorEvidence(byte[] rgb,int width,int height,Point p,double span,bool enemy){
        int rad=Math.Max(1,(int)Math.Round(height*.005)),length=Math.Max(4,(int)(span*.48));
        for(int y=Math.Max(rad,p.Y-rad);y<=Math.Min(height-1-rad,p.Y+rad);y++){
            int count=0;
            for(int x=Math.Max(0,p.X-length);x<=Math.Min(width-1,p.X+length);x++){
                int j=4*(y*width+x);int b=rgb[j],g=rgb[j+1],r=rgb[j+2];
                bool ok=enemy?r>95&&r>g*2&&r>b*1.45:
                    g>94&&g>r*1.65&&g>b*1.45||b>128&&g>103&&g>r*1.7&&b>r*2&&b<g*2;
                if(!ok)continue;
                int above=j-4*rad*width,below=j+4*rad*width;
                if(rgb[above+1]<95||rgb[below+1]<95)count++;
            }
            if(count>=Math.Max(3,span*.17))return true;
        }
        return false;
    }
    sealed class Box {public Point P;public double Score;public bool Enemy;}
    // Compressed blue HP bars lose saturation across the black dividers.
    // Require a continuous bright center with dark rails on BOTH sides.
    static IEnumerable<Point> CyanBars(byte[] rgb,int w,int h,Rectangle area){
        int above=Math.Max(1,(int)Math.Round(h*.003)),below=Math.Max(2,(int)Math.Round(h*.0045));
        int min=(int)Math.Max(10,w*.019),max=(int)(w*.052);
        for(int y=Math.Max(above,area.Top);y<Math.Min(h-below,area.Bottom);y++){
            int start=-1,count=0,end=-1;
            for(int x=area.Left;x<=area.Right;x++){
                bool ok=false;
                if(x<area.Right){
                    int k=4*(y*w+x),b=rgb[k],g=rgb[k+1],r=rgb[k+2];
                    ok=g>=105&&b>=105&&g>r+32&&b>r+34&&Math.Abs(g-b)<42&&
                        rgb[k+1-4*w*above]<78&&rgb[k+1+4*w*below]<78;
                }
                if(ok){if(start<0)start=x;count++;end=x+1;continue;}
                if(start<0)continue;
                if(x<area.Right&&x==end)continue;
                int span=end-start;
                if(span>=min&&span<=max&&count>=span*.75)yield return new Point((end+start)/2,y);
                start=-1;count=0;
            }
        }
    }
    HashSet<Point> Locate(Bitmap frame,byte[] pixels,HudMap map,VisionMarks marks,Readout r,CancellationToken token){
        int w=frame.Width,h=frame.Height;
        var board=map.Areas[5];var bench=map.Areas[6];
        var arena=board==null?Rectangle.Empty:board.Pixels(w,h);
        var reserve=bench==null?Rectangle.Empty:bench.Pixels(w,h);
        bool standard=board!=null&&Math.Abs(board.Y-.26)<.0001&&Math.Abs(board.H-.379)<.0001;
        if(standard)arena=Rectangle.FromLTRB(arena.Left,(int)(h*.093),arena.Right,arena.Bottom);
        var boxes=new List<Box>();
        engine.Detect(frame,token,(x,y,span,ht,friend,enemy)=>{
            bool red=enemy>friend;double score=Math.Max(enemy,friend);
            if(score<.26||span<w*.019||span>w*.06||ht<h*.012||ht>h*.055)return;
            var p=new Point((int)Math.Round(x),(int)Math.Round(y));
            if(!arena.Contains(p)&&!reserve.Contains(p))return;
            if(!ColorEvidence(pixels,w,h,p,span,red))return;
            boxes.Add(new Box{P=p,Enemy=red,Score=score});
        });
        var seen=new List<Point>();var learnedBars=new HashSet<Point>();
        foreach(var box in boxes.OrderByDescending(z=>z.Score)){
            if(seen.Any(p=>Near(p,box.P,w,h)))continue;
            seen.Add(box.P);
            if(box.Enemy)r.Combatants++;
            else learnedBars.Add(box.P);
        }
        // Count separate detections at separate positions, even for the same hero.
        // The older green detector can recover small bars missed by YOLO.
        var all=learnedBars.ToList();
        var extra=marks.Board.Concat(marks.Bench);
        if(learnedBars.Count>=2&&marks.Board.Count+marks.Bench.Count==0){
            var cyan=CyanBars(pixels,w,h,Rectangle.Union(arena,reserve)).ToArray();
            if(learnedBars.Count(p=>cyan.Any(q=>Near(p,q,w,h)))>=2)extra=extra.Concat(cyan);
        }
        foreach(var p in extra){
            if(!seen.Any(q=>Near(q,p,w,h))&&!all.Any(q=>Near(q,p,w,h)))all.Add(p);
        }
        marks.Board=all.Where(p=>arena.Contains(p)&&!reserve.Contains(p)&&marks.Content[0]).OrderBy(p=>p.Y).ThenBy(p=>p.X).Take(14).ToList();
        marks.Bench=all.Where(p=>reserve.Contains(p)&&marks.Content[1]).OrderBy(p=>p.X).Take(9).ToList();
        return learnedBars;
    }
    static string[] Keys(Snapshot d,TraitRules rules,string name){
        return d.Heroes.Where(h=>h.Cost>0&&h.Name==name).SelectMany(h=>Regex.Split(Regex.Replace(h.Info??"",@"^.*?费\s*",""),@"[,，、\s]+")).Where(rules.Min.ContainsKey).Distinct().ToArray();
    }
    sealed class Match {
        public string Name,Support;public double Sim;
        public double Adjusted { get {return Sim+(Support==""?0:.022);} }
    }
    internal static string Support(Snapshot d,TraitRules rules,Readout r,string name){
        return string.Join("、",Keys(d,rules,name).Where(k=>r.TraitPanel.ContainsKey(k)&&r.TraitPanel[k]>=rules.Min[k]));
    }
    internal static void Verify(PieceHit hit,Snapshot db,Readout r,Dictionary<string,double> scores){
        if(scores.Count==0)return;
        var rules=TraitRules.For(db);
        // Traits can resolve a close visual tie, never invent a visual candidate.
        var best=scores.Values.Max();
        var ranked=scores.Where(q=>q.Value>=best-.12).Select(q=>{
            string support=hit.Reserve?"":Support(db,rules,r,q.Key);
            return new Match{Name=q.Key,Sim=q.Value,Support=support};
        }).OrderByDescending(q=>q.Adjusted).ToArray();
        var top=ranked[0];bool aligned=top.Support!="";
        hit.Candidate=top.Name;hit.Support=top.Support;hit.Similarity=Math.Round(top.Sim,3);
        hit.Gap=Math.Round(ranked.Length>1?top.Adjusted-ranked[1].Adjusted:.12,3);
        bool fighting=!hit.Reserve&&r.InCombat;
        bool strong=hit.Similarity>=(fighting?.795:.745) && hit.Gap>=.055;
        bool corroborated=aligned&&hit.Similarity>=(fighting?.77:.674)&&hit.Gap>=.029;
        if(strong||corroborated)hit.Name=top.Name;
    }
    static void CheckDuplicates(List<PieceHit> hits, Readout r){
        if(r.InCombat)return;
        // An active trait supports an identity only once. For a near tie on a
        // second copy, check its actual appearance against a clear on-board copy.
        // Two independent, strong matches can be different star levels.
        var clear=hits.Where(z=>!z.Reserve&&z.Name!=""&&z.Gap>=.055).ToArray();
        foreach(var weak in hits.Where(z=>!z.Reserve&&z.Support!=""&&z.Similarity>=.674&&(z.Gap<.055||z.Similarity<.745))){
            var peers=clear.Where(z=>z!=weak&&z.Name==weak.Candidate&&
                (weak.Gap<.055||z.Similarity>=.77&&z.Similarity>=weak.Similarity+.04)).ToArray();
            if(peers.Length==0)continue;
            bool alike=peers.Any(z=>PieceFeatures.Similarity(weak.Vector,z.Vector)>=.75);
            weak.Name=alike&&weak.Gap>=.02?weak.Candidate:"";
        }
    }
    // A fast purchase and placement can skip the bench entirely. The new trait and
    // the new on-board appearance must survive the NEXT scan before we learn either.
    bool ConfirmField(List<PieceHit> hits,Readout r,int w,int h,long ms){
        var old=pending;pending=null;
        if(r.Partial)return false;
        if(purchases.FieldIndex>=0){
            var p=hits[purchases.FieldIndex];
            if(!p.Reserve&&p.FromDetector&&p.Name==""&&p.Similarity<.74)
                pending=new FieldCheck{Position=new Point(p.X,p.Y),Vector=p.Vector,Name=purchases.FieldName,
                    Stage=r.Stage,Trait=purchases.FieldTrait,Count=r.TraitPanel[purchases.FieldTrait],At=ms};
        }
        int count;
        if(old==null||!purchases.Stable||r.Stage!=old.Stage||ms-old.At>6500||
            !r.TraitPanel.TryGetValue(old.Trait,out count)||count!=old.Count)return false;
        var same=hits.Where(z=>!z.Reserve&&z.FromDetector&&Near(old.Position,new Point(z.X,z.Y),w,h)).ToArray();
        if(same.Length!=1)return false;
        var hit=same[0];
        if(hit.Name!=""||hit.Similarity>=.74||PieceFeatures.Similarity(hit.Vector,old.Vector)<.80)return false;
        hit.Name=hit.Candidate=old.Name;hit.Support=old.Trait;hit.Proof="购牌、场上新增位置及连续两帧羁绊吻合";
        Learn(hit.Name,hit.Vector);return true;
    }
    public Readout Read(Bitmap frame,HudMap map,Snapshot db,Readout raw,CancellationToken token,byte[] pixels=null){
        lock(gate){
            token.ThrowIfCancellationRequested();
            if(disposed)throw new OperationCanceledException();
            try{
                string current=db.Set+"/"+db.CN+"/"+db.Patch;
                if(layout!=map||version!=current||raw.Stage.StartsWith("1-")&&round!=""&&!round.StartsWith("1-"))Reset();
                if(version!=current)icons=null;
                layout=map;version=current;if(raw.Stage!="")round=raw.Stage;
                if(engine==null)engine=new YoloCpu();
                if(book==null)book=new FeatureBook();
                var r=raw.Copy();r.TraitPanel=new Dictionary<string,int>(raw.TraitPanel);
                var data=pixels??HudReader.Bytes(frame);var seen=new HashSet<Point>();
                var marks=VisionMarks.Inspect(frame,map,db,token,(m,b)=>{
                    seen=Locate(frame,b,map,m,r,token);
                },data,FromRecording);
                book.Panel(frame,data,db,map,r);
                r=marks.Merge(r);r.Mode="YOLOv8 · CPU"+(book.Set==db.Set&&book.LocalCount>0?" · 本地样本 "+book.LocalCount:"");
                if(icons==null||icons.Revision!=IconBank.Revision)icons=new RosterIcons(db);
                var roster=db.Set==book.Set?icons.Read(data,frame.Width,frame.Height):new string[0];
                long ms=clock.ElapsedMilliseconds;
                if(roster.Length>0){fight=roster;fightAt=ms;}
                if(ms-fightAt<75000)r.BattleRoster=fight;
                r.Advanced=marks.Board.Any(p=>p.Y<frame.Height*.23);
                r.Obscured=!r.InCombat&&r.Level>=3&&2*marks.Board.Count<=r.Level;
                if(r.Partial)purchases=new PurchaseTrack();
                else purchases.Observe(db,r,marks,ms);
                var library=db.Set==book.Set?book.Pieces.AsEnumerable():Enumerable.Empty<FeatureBook.Ref>();
                var allowed=new HashSet<string>(db.Heroes.Where(t=>t.Cost>0).Select(t=>t.Name));
                if(personal==null)personal=PersonalBook.Read(db);
                var refs=library.Concat(personal).Concat(learned).Where(q=>allowed.Contains(q.Name)).ToArray();
                r.VisualCatalog=refs.Select(q=>q.Name).Distinct().Count();
                var hits=new List<PieceHit>();
                var currentScores=new Dictionary<Point,Visual>();
                bool changed=false;
                foreach(var p in marks.Board.Concat(marks.Bench)){
                    token.ThrowIfCancellationRequested();
                    bool reserve=hits.Count>=marks.Board.Count;
                    var hit=new PieceHit{X=p.X,Y=p.Y,Reserve=reserve,FromDetector=seen.Contains(p)};
                    var vec=PieceFeatures.Extract(data,frame.Width,frame.Height,p);
                    hit.Vector=vec;
                    // Reuse only an unchanged local appearance, never an old name or trait.
                    // Keep the original vector so many small changes cannot accumulate.
                    Visual visual;
                    if(!last.TryGetValue(p,out visual)||PieceFeatures.Score(vec,visual.Vector,0,0)<.988){
                        var scores=new Dictionary<string,double>();
                        foreach(double scale in new[]{1.0,.90,1.10}){
                            var descriptor=scale==1?vec:PieceFeatures.Extract(data,frame.Width,frame.Height,p,frame.Height*scale);
                            foreach(var f in refs){
                                double s=PieceFeatures.Similarity(descriptor,f.Vector)-(scale==1?0:.012),old;scores.TryGetValue(f.Name,out old);
                                if(s>old)scores[f.Name]=s;
                            }
                        }
                        visual=new Visual{Scores=scores,Vector=vec};
                    }
                    currentScores[p]=visual;
                    Verify(hit,db,r,visual.Scores);
                    // A transaction labels only the newly arrived bench unit. A later
                    // on-board match must independently satisfy the visual thresholds.
                    if(reserve&&purchases.NewName!=""&&hits.Count-marks.Board.Count==purchases.NewIndex&&
                       (hit.Name==""||hit.Name==purchases.NewName)&&hit.FromDetector){
                        hit.Name=hit.Candidate=purchases.NewName;hit.Proof="购买金额和新增备战位置吻合";
                        Learn(hit.Name,vec);changed=true;
                    }
                    hits.Add(hit);
                }
                CheckDuplicates(hits,r);
                history.Apply(hits,r,db,frame.Width,frame.Height,ms);
                if(!ConfirmField(hits,r,frame.Width,frame.Height,ms)&&!changed)last=currentScores;
                r.Locations=hits.ToArray();r.Learned=learned.Count;
                r.Board=hits.Where(q=>!q.Reserve&&q.Name!="").Select(q=>q.Name).ToArray();
                r.Bench=hits.Where(q=>q.Reserve&&q.Name!="").Select(q=>q.Name).ToArray();
                r.MatchedTraits=hits.Count(z=>!z.Reserve&&z.Name!=""&&z.Support!="");
                string state=book.Set!=db.Set?"赛季已变，旧外观库已停用。":marks.Board.Count==0?"未定位己方棋子。":
                    "场上 "+marks.Board.Count+" 枚，确认候选 "+r.Board.Length+" 枚，羁绊印证 "+r.MatchedTraits+" 枚。";
                if(marks.Board.Count>0&&r.Board.Length==0&&!r.Partial)state+="可匹配 "+r.VisualCatalog+" 种外观。点预览标名，或展开伤害统计看参战名单。";
                r.Notice=state+(r.InCombat?"交战中仅见存活单位。":r.Obscured?"可能存在遮挡。":"")+(r.Learned>0?" 本局已学习 "+r.Learned+" 个样本。":"");
                return r;
            }catch(OperationCanceledException){throw;}
            catch(Exception ex){
                var fallback=raw.Copy();fallback.Notice="YOLO 不可用，已退回 OCR。"+ex.GetBaseException().Message;
                return fallback;
            }
        }
    }
}
