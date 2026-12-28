using System;
using System.Collections.Generic;
using System.Linq;

// Short-lived, per-game roster. The visible list remains one-to-one with bars.
// Stable composition and transaction evidence are tracked independently so a
// bench purchase can never cast a vote for a different composition.
internal sealed class BoardMemory {
    sealed class View {
        public PieceHit[] Units;
        public string Stage;
        public int? Gold;
        public int Field,Bench;
        public long Time;
        public bool Complete {get{return Units.All(u=>u.Name!="");}}
    }
    View stable,last;
    sealed class RankSeen {
        public PieceHit Piece;
        public int Copies;
        public long Time;
    }
    readonly List<RankSeen> ranks=new List<RankSeen>();
    string notice="",buy="";
    int buyX,buyY;
    long noticeAt,buyAt;
    int width,height;
    string[] roster=new string[0];
    long rosterAt;
    int bars,consecutive;
    string proposed="";
    internal void Clear(){
        last=stable=null;buy=notice=proposed="";ranks.Clear();
        roster=new string[0];bars=consecutive=0;noticeAt=buyAt=rosterAt=0;
    }
    bool SameSpot(PieceHit a,PieceHit b){return UnitHistory.Close(a,b,width,height);}
    bool SameView(View a,View b){
        return a!=null&&b.Time-a.Time<=5000&&a.Field==b.Field&&a.Bench==b.Bench&&
            a.Units.All(u=>b.Units.Any(q=>u.Name==q.Name&&SameSpot(u,q)));
    }
    bool Repeated(string key,int required){
        consecutive=key==proposed?Math.Min(4,consecutive+1):1;
        proposed=key;return consecutive>=required;
    }
    void CheckRoster(View current,Readout r){
        var names=current.Units.Where(p=>!p.Reserve&&p.Name!="").Select(p=>p.Name).OrderBy(n=>n,StringComparer.Ordinal).ToArray();
        bool same=bars==current.Field&&names.SequenceEqual(roster);
        bool recent=bars>0&&current.Time-rosterAt<=12000;
        if(names.Length==0){
            string traits=TraitRules.Show(r.TraitPanel);
            if(current.Field==0||traits==""||recent){
                proposed="";consecutive=0;
                r.Verifying=recent||current.Field==0&&traits!="";
            }else r.Verifying=!Repeated("traits/"+current.Field+"/"+traits,2);
            return;
        }
        bool weakStart=!recent&&names.Length==1&&current.Field>1;
        if(!same&&(recent||weakStart)){
            string signature=current.Field+"/"+String.Join("/",names);
            // Loss of some names without a matching change in bar count is
            // often a tooltip. Do not immediately rank the surviving subset.
            bool incomplete=recent&&names.Length<roster.Length&&current.Field>=bars&&!names.Except(roster).Any();
            if(!Repeated(signature,incomplete?4:2)){
                r.RosterVote=recent&&!incomplete&&names.Except(roster).Any();
                r.Verifying=true;return;
            }
        }
        bars=current.Field;roster=names;rosterAt=current.Time;proposed="";consecutive=0;
    }
    // Star confirmation is per unit. A second transaction elsewhere on the
    // bench, or a missing bar during the merge flash, need not reset it.
    void RecordRanks(View now,List<string> notes){
        ranks.RemoveAll(t=>now.Time-t.Time>6500||now.Units.Any(q=>
            q.Name!=""&&q.Name!=t.Piece.Name&&SameSpot(q,t.Piece)));
        if(now.Stage=="")return;
        foreach(var p in now.Units.Where(q=>q.Name!=""&&q.Stars>0)){
            int copies=now.Units.Count(q=>q.Name==p.Name);
            var prior=ranks.FirstOrDefault(t=>t.Piece.Name==p.Name&&SameSpot(t.Piece,p));
            if(prior!=null){
                if(prior.Piece.Stars+1==p.Stars&&copies<prior.Copies)
                    notes.Add(p.Name+"升至 "+p.Stars+" 星");
                ranks.Remove(prior);
            }
            ranks.Add(new RankSeen{Piece=p,Copies=copies,Time=now.Time});
        }
        if(ranks.Count>46)ranks.RemoveRange(0,ranks.Count-46);
    }
    void RecordChanges(View old,View now,Snapshot db,List<string> notes){
        if(old==null||now.Time-old.Time>6500||old.Stage==""||old.Stage!=now.Stage)return;
        foreach(string name in now.Units.Where(x=>x.Name!="").Select(x=>x.Name).Distinct()){
            var from=old.Units.Where(q=>q.Name==name).ToArray();
            var to=now.Units.Where(q=>q.Name==name).ToArray();
            var left=from.Where(q=>!to.Any(z=>SameSpot(z,q))).ToArray();
            var arrived=to.Where(q=>!from.Any(z=>SameSpot(z,q))).ToArray();
            if(left.Length==1&&arrived.Length==1){
                if(left[0].Reserve!=arrived[0].Reserve)
                    notes.Add(name+(left[0].Reserve?"上场":"退回备战席"));
                else if(!left[0].Reserve)notes.Add(name+"换位");
            }
        }
        // Only a single missing named piece, no other moves, a matching
        // gold increase and two stable post-sale views support a possible sale.
        if(old.Units.Length!=now.Units.Length+1||!old.Complete||!now.Complete||!old.Gold.HasValue||!now.Gold.HasValue||last.Gold!=now.Gold||
            !now.Units.All(q=>old.Units.Any(z=>z.Name==q.Name&&SameSpot(z,q))))return;
        var removed=old.Units.Where(z=>!now.Units.Any(q=>SameSpot(z,q))).ToArray();
        if(removed.Length!=1||removed[0].Stars!=1||notes.Count>0)return;
        var unit=removed[0];
        if(db.Heroes.Any(h=>h.Name==unit.Name&&h.Cost>0&&h.Cost==now.Gold-old.Gold))
            notes.Add("疑似出售 "+unit.Name);
    }
    internal void Observe(List<PieceHit> hits,Readout r,Snapshot db,PurchaseTrack track,int w,int h,long ms){
        width=w;height=h;
        // Do not retain the WPF preview, screenshot, vectors or shop contents.
        var current=new View{Stage=r.Stage,Gold=r.Gold,Time=ms,
            Field=hits.Count(x=>!x.Reserve),Bench=hits.Count(x=>x.Reserve),
            Units=hits.Select(x=>new PieceHit{Name=x.Name,Reserve=x.Reserve,X=x.X,Y=x.Y,Stars=x.Stars}).ToArray()};
        CheckRoster(current,r);
        if(last!=null&&current.Stage!=last.Stage){stable=last=null;buy=notice="";ranks.Clear();}
        if(current.Field==0){stable=null;last=current;buy="";return;}
        var notes=new List<string>();
        RecordRanks(current,notes);
        if(buy!=""&&ms>buyAt&&ms-buyAt<=5000&&hits.Any(p=>p.Name==buy&&p.Reserve&&p.FromDetector&&
            Math.Abs(p.X-buyX)<w*.019&&Math.Abs(p.Y-buyY)<h*.03))notes.Add("购入 "+buy);
        buy="";
        if(track.NewName!=""&&track.NewIndex>=0&&track.VerifiedSlot>=0){
            var target=hits.Where(p=>p.Reserve).ElementAtOrDefault(track.NewIndex);
            if(target!=null&&target.FromDetector&&target.Name==track.NewName){
                buy=target.Name;buyX=target.X;buyY=target.Y;buyAt=ms;
            }
        }
        if(SameView(last,current)){
            RecordChanges(stable,current,db,notes);
            stable=current;
        }
        if(notes.Count>0){notice=String.Join("、",notes.Distinct().Take(4));noticeAt=ms;}
        if(ms-noticeAt<=8500)r.BoardEvent=notice;
        last=current;
    }
}
