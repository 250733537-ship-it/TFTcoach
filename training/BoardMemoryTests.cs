using System;
using System.Collections.Generic;
using System.Linq;

// Deterministic clocks and synthetic descriptors. No game, account, screen or network.
internal static class BoardMemoryTests {
    const string A="卢锡安",B="艾希";
    static readonly byte[] a=Pattern(0),b=Pattern(3);
    static byte[] Pattern(int feature){
        var v=new byte[PieceFeatures.Length];
        for(int i=feature;i<v.Length;i+=12)v[i]=210;
        return v;
    }
    static void Check(bool ok,string label){
        if(!ok)throw new Exception("Board memory: "+label);
        Console.WriteLine("OK "+label);
    }
    static PieceHit Unit(int x,string name,bool bench=false,int badge=1,bool unknown=false){
        return new PieceHit{X=x,Y=bench?540:350,FromDetector=true,Reserve=bench,Badge=badge,
            Name=unknown?"":name,Vector=name==A?a:b,Similarity=unknown?0:.92};
    }
    static PieceHit Weak(){
        var u=Unit(420,B,false,1,true);u.Candidate=u.Prediction=B;
        u.Similarity=.71;u.Gap=.04;u.Confidence=.26;u.Lead=.064;return u;
    }
    sealed class Game {
        readonly Snapshot db;
        readonly UnitHistory history=new UnitHistory();
        public int Gold=20;
        public long Time;
        public int Width=1440;
        public string Stage="3-3";
        public PurchaseTrack Trade=new PurchaseTrack();
        public bool Combat,Draft,Panel;
        public Game(Snapshot d){db=d;}
        public Readout See(params PieceHit[] hits){
            Time+=1000;
            var r=new Readout{Gold=Gold,Stage=Stage,Locations=hits,Combatants=Combat?3:0};
            if(Draft)r.Augments=new[]{"a","b","c"};
            if(Panel)r.TraitPanel["海之歌"]=3;
            var board=hits.ToList();
            history.Apply(board,r,db,Width,810,Time);
            history.Observe(board,r,db,Trade,Time);
            r.Board=hits.Where(x=>!x.Reserve&&x.Name!="").Select(x=>x.Name).ToArray();
            r.Bench=hits.Where(x=>x.Reserve&&x.Name!="").Select(x=>x.Name).ToArray();
            r.BoardCount=hits.Count(x=>!x.Reserve);
            Trade=new PurchaseTrack();
            return r;
        }
    }
    static void Identity(Snapshot db){
        var data=new[]{new FeatureBook.Ref{Name=A,Vector=a},new FeatureBook.Ref{Name=B,Vector=b}};
        var model=new IdentityModel(data);
        Check(model.Classes==2&&model.Predict(a).Name==A&&model.Predict(b).Name==B&&model.Predict(a).Lead>.25,"classifier separates two labelled patterns");
        Check(new IdentityModel(data.Take(1)).Predict(a)==null&&model.Predict(new byte[3])==null,"no guess from a single class or broken input");
        var g=new Game(db);
        Check(g.See(Weak()).Board.Length==0,"weak classification waits");
        var repeated=g.See(Weak());
        Check(repeated.Classified==1&&repeated.Board.Single()==B&&repeated.Locations[0].Votes==2,"classifier and template agree twice");
        g=new Game(db);
        var rival=Weak();rival.Prediction=A;rival.Confidence=.95;rival.Lead=.4;
        var noise=Weak();noise.FromDetector=false;
        Check(g.See(rival).Board.Length==0&&g.See(noise).Board.Length==0&&g.See(Weak()).Board.Length==0,"conflicting model and missing detection cannot seed votes");
        g=new Game(db);var extra=Weak();extra.Confidence=.5;extra.Lead=.15;
        var one=g.See(extra,Unit(730,B));
        Check(one.Board.Length==1&&one.Classified==0,"rejected duplicate excluded from counters");
    }
    static void Tracking(Snapshot db){
        var g=new Game(db);
        g.See(Unit(420,A),Unit(710,B));g.See(Unit(420,A),Unit(710,B));
        var swap=g.See(Unit(420,B,false,1,true),Unit(710,A,false,1,true));
        Check(swap.Board.SequenceEqual(new[]{B,A})&&swap.Tracked==2&&!swap.Verifying,"swap follows appearances, roster unchanged");
        var next=g.See(Unit(420,B),Unit(710,A));
        Check(next.BoardEvent.Contains(A+"换位")&&next.BoardEvent.Contains(B+"换位"),"move event after two settled views");
        g=new Game(db);g.See(Unit(420,A));
        var tie=g.See(Unit(600,A,false,1,true),Unit(800,A,false,1,true));
        Check(tie.Board.Length==0,"no cloning a track into ambiguous destinations");
        g=new Game(db);g.See(Unit(420,A));g.See(Unit(420,B));
        Check(g.See(Unit(420,A,false,1,true)).Board.Length==0,"occupied spot retires old identity");
        g=new Game(db);g.See(Unit(420,A));
        var blocked=Unit(420,A,false,1,true);blocked.Vector=null;
        Check(g.See(blocked).Board.Length==0&&g.See().Board.Length==0,"no invisible units under obstruction");
        Check(g.See(Unit(420,A,false,1,true)).Tracked==1,"return after two missed observations");
        g.See();g.See();g.See();
        Check(g.See(Unit(420,A,false,1,true)).Board.Length==0,"discard after third miss");
        g=new Game(db);g.See(Unit(420,A));
        for(int i=0;i<12;i++)g.See(Unit(420,A,false,1,true));
        Check(g.See(Unit(420,A,false,1,true)).Board.Length==0,"recoveries never extend the twelve second anchor");
        foreach(string reason in new[]{"combat","draft","late","resize"}){
            g=new Game(db);g.See(Unit(420,A));
            if(reason=="late")g.Time+=6000;
            else if(reason=="resize")g.Width=1600;
            else{g.Combat=reason=="combat";g.Draft=!g.Combat;g.See(Unit(420,A));g.Combat=g.Draft=false;}
            Check(g.See(Unit(420,A,false,1,true)).Board.Length==0,"clear continuity on "+reason);
        }
        g=new Game(db);g.See(Unit(420,A),Unit(710,B));
        var missing=g.See(Unit(420,A));
        Check(missing.Verifying&&missing.Board.SequenceEqual(new[]{A})&&!g.See(Unit(420,A),Unit(710,B)).Verifying,"one lost unit pauses only until it returns");
        g=new Game(db);g.Panel=true;
        Check(g.See(Unit(420,A,false,1,true)).Verifying&&!g.See(Unit(420,A,false,1,true)).Verifying,"trait-only evidence must repeat");
    }
    static void Transactions(Snapshot db){
        var g=new Game(db);
        g.See(Unit(420,A));g.See(Unit(420,A));
        g.Trade=new PurchaseTrack{NewName=B,NewIndex=0,VerifiedSlot=2};
        var paid=g.See(Unit(420,A),Unit(710,B,true));
        Check(!paid.Verifying&&paid.BoardEvent==""&&paid.Board.Single()==A,"bench purchase never changes the active roster");
        Check(g.See(Unit(420,A),Unit(710,B,true)).BoardEvent=="购入 "+B,"purchase confirmed in next view");
        var up=g.See(Unit(420,A),Unit(670,B,false,1,true));
        Check(up.Tracked==1&&up.Verifying&&up.Board.Last()==B,"transfer one bench identity to field");
        Check(g.See(Unit(420,A),Unit(670,B)).BoardEvent==B+"上场","promotion recorded");
        g.See(Unit(420,A),Unit(710,B,true));var down=g.See(Unit(420,A),Unit(710,B,true));
        Check(down.BoardEvent==B+"退回备战席","return to bench recorded");
        g.Stage="3-4";Check(g.See(Unit(420,A),Unit(710,B,true)).BoardEvent=="","events stay within the same round");
        foreach(string mode in new[]{"sale","wrong-cost","gold-glitch","unknown","new-stage"}){
            g=new Game(db);
            for(int i=0;i<2;i++)g.See(Unit(420,A),Unit(710,B,true,mode=="unknown"?0:1));
            g.Gold=mode=="wrong-cost"?21:22;
            if(mode=="new-stage")g.Stage="3-4";
            g.See(Unit(420,A));if(mode=="gold-glitch")g.Gold=20;
            Check(g.See(Unit(420,A)).BoardEvent==(mode=="sale"?"疑似出售 "+B:""),"sale guard "+mode);
        }
        for(int rank=2;rank<=3;rank++){
            g=new Game(db);
            for(int i=0;i<2;i++)g.See(Unit(420,A,false,rank-1),Unit(710,A,true,rank-1),Unit(800,B));
            var flash=g.See(Unit(420,A,false,rank),Unit(800,B));
            Check(flash.BoardEvent==""&&flash.Locations[0].Stars==0,"one badge cannot confirm star "+rank);
            g.See(Unit(800,B));g.See(Unit(420,A,false,rank),Unit(800,B),Unit(900,B,true));
            var merged=g.See(Unit(420,A,false,rank),Unit(800,B));
            Check(merged.Locations[0].Stars==rank&&merged.BoardEvent==A+"升至 "+rank+" 星","merge flash and unrelated bench change "+rank);
        }
        g=new Game(db);
        for(int i=0;i<2;i++)g.See(Unit(420,A));
        g.See(Unit(420,A,false,2));
        Check(g.See(Unit(420,A,false,2)).BoardEvent=="","badge alone never announces a merge");
    }
    static void Directions(Snapshot db){
        var teams=new[]{A,B}.Select(s=>new Team{Id=s,Name=s,Units=new[]{s},Plan="8级"}).ToList();
        var d=new Snapshot{Set=db.Set,CN=db.CN,Patch=db.Patch,Heroes=db.Heroes,Teams=teams};
        var g=new Game(d);var history=new LineupHistory();
        var first=g.See(Unit(420,A));first.Shop=new[]{B};
        Check(LiveAdvice.Calculate(d,null,first,history,true,1000).Goal==teams[0],"field wins over shop");
        var changed=g.See(Unit(420,B));var wait=LiveAdvice.Calculate(d,null,changed,history,true,2000);
        Check(wait.Goal==teams[0]&&wait.Held&&!wait.CanAsk&&LiveAdvice.Question(d,changed,wait)=="","pending change pauses DSH");
        Check(LiveAdvice.Calculate(d,null,changed,history,false,2200).Goal==teams[0],"repaint cannot confirm a pivot");
        Check(LiveAdvice.Calculate(d,null,g.See(Unit(420,B)),history,true,3000).Goal==teams[1],"two consistent field changes confirm without a third frame");
        Check(LiveAdvice.Calculate(d,null,new Readout{Verifying=true},history,true,34000).Goal==null,"stale recommendation expires even during verification");
        history.Clear();LiveAdvice.Calculate(d,null,first,history,true,1000);d.Patch="next";
        Check(LiveAdvice.Calculate(d,null,new Readout(),history,true,1100).Goal==null,"recommendations isolated by data revision");
        g=new Game(d);g.See(Unit(420,A,false,2),Unit(710,B,true,3));
        var ranked=g.See(Unit(420,A,false,2),Unit(710,B,true,3));
        var question=LiveAdvice.Question(d,ranked,LiveAdvice.Calculate(d,null,ranked));
        Check(question.Contains(A+" 2★")&&!question.Contains(B+" 3★"),"only verified field stars in coaching context");
        ranked.BoardCount=null;
        Check(!ranked.UnitSummary().Contains("★"),"manual roster never inherits automatic badges");
        g=new Game(d);g.See(Unit(420,A,false,3),Unit(710,B,true));
        var protectedField=g.See(Unit(420,A,false,3),Unit(710,B,true));
        Check(protectedField.FieldRank(A)==3&&!LiveAdvice.Calculate(d,teams[1],protectedField).Action.Contains("试换"),"do not recommend swapping out a verified three-star unit");
        var early=new Snapshot{Set=d.Set,CN=d.CN,Patch=d.Patch,Heroes=new List<Entry>(d.Heroes){new Entry{Name="高费牌",Cost=5}}};
        var mix=new Team{Id="mix",Units=new[]{A,"高费牌"},Plan="9级"};
        var action=LiveAdvice.Calculate(early,mix,new Readout{Level=5}).Action;
        Check(action.Contains(A)&&!action.Contains("高费牌"),"level filter covers every early pickup, including the second card");
    }
    internal static void Run(Snapshot db){
        Identity(db);Tracking(db);Transactions(db);Directions(db);
    }
}
