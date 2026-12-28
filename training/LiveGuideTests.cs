using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;

static class LiveGuideTests {
    static void Check(bool ok,string why){
        if(!ok)throw new Exception("Guide: "+why);
        Console.WriteLine("OK "+why);
    }
    static Team Option(string name,string trait,string hero,string item){
        return new Team{Id=name,Name=name,Plan="快速升级 8 标准",Traits=new[]{"6 "+trait},
            Units=new[]{hero,"安妮","塔里克","卢锡安"},Items=new Dictionary<string,List<string>>{{hero,new List<string>{item}}}};
    }
    static void Fit(Snapshot d){
        var left=Option("物理","主宰","艾希","无尽之刃");
        var right=Option("法系","海之歌","塔莉垭","蓝霸符");
        left.Top4=60;right.Top4=50;d.Teams=new List<Team>{left,right};
        var r=new Readout{Board=new[]{"塔里克","安妮"},Shop=right.Units,Bench=right.Units,Stage="3-2",Gold=40,Level=6,Hp=78};
        Func<Lineup> top=()=>Lineup.Rank(d,r.Board,new Dictionary<string,int>(),r)[0];
        var baseline=top();
        Check(baseline.Team==left,"board tie broken by stats, ignores shop and bench");
        r.Augments=new[]{"小小福袋","海之歌之冕","团队建设"};
        Check(top().Score==baseline.Score&&top().Team==left,"offered crest is not an acquired crest");
        r.Augments=new string[0];r.Chosen=new[]{"小小福袋","未知卡"};
        Check(top().Score==baseline.Score,"generic loot and unknown picks create no phantom benefit");
        r.Items=new[]{"女神之泪"};
        Check(!top().GearFit.Contains("可合"),"no two-tear recipe from one tear");
        r.Items=new[]{"女神之泪","女神之泪"};
        Check(top().Team==right&&top().GearFit.Contains("可合蓝霸符"),"real craft resolves a board tie");
        double craft=top().Score;r.Items=new[]{"蓝霸符"};
        Check(top().Team==right&&top().Score>craft,"finished core beats a craft");
        r.Items=new string[0];r.Chosen=new[]{"海之歌之冕"};
        var crest=top();
        Check(crest.Team==right&&crest.HexFit.Contains("海之歌之冕"),"confirmed crest resolves the same tie");
        r.Items=new[]{"海之歌纹章"};
        Check(top().Score==crest.Score,"granted emblem not counted twice");
        r.Items=new[]{"蓝霸符"};
        var combined=LiveAdvice.Calculate(d,null,r);
        Check(combined.Goal==right&&combined.Match.Score>crest.Score&&combined.Why.Contains("蓝霸符")&&combined.Why.Contains("海之歌之冕"),"joint recommendation lists gear and augment evidence");
        Check(JevReview.Turn(r,combined).Context.Contains("海之歌之冕")&&LiveAdvice.Question(d,r,combined).Contains("已选海克斯 海之歌之冕"),"Jev and DSH see only confirmed picks");
        Check(LiveAdvice.Calculate(d,left,r).Goal==left,"pin overrides gear and augments");
        r.Board=new string[0];
        Check(LiveAdvice.Calculate(d,null,r).Goal==null,"no target from loot or augments alone");
        r.Board=new[]{"塔莉垭"};r.BoardCount=1;r.Items=new string[0];
        r.Locations=new[]{new PieceHit{Name="塔莉垭",Worn=new[]{"蓝霸符"}}};r.Worn=new[]{"蓝霸符"};
        Check(top().GearFit.Contains("塔莉垭已穿蓝霸符"),"confirmed wearer matches target");
        r.Locations[0].Reserve=true;
        Check(top().GearFit=="","bench wearer excluded");
        r.Board=new[]{"塔里克","安妮"};r.Locations=new PieceHit[0];r.Worn=r.Chosen=new string[0];
        var hist=new LineupHistory();
        var first=LiveAdvice.Calculate(d,null,r,hist,true,0);r.Chosen=new[]{"海之歌之冕"};
        var second=LiveAdvice.Calculate(d,null,r,hist,true,1000);var third=LiveAdvice.Calculate(d,null,r,hist,true,2000);
        Check(first.Goal==left&&second.Held&&second.Goal==left&&third.Goal==right,"two observations required to pivot on new evidence");
    }
    static void Picks(Snapshot d){
        var m=new AugmentMemory();
        var offer=new Readout{Stage="2-1",Augments=new[]{"纵深","小小福袋","海之歌之冕"},
            AugmentImage=new AugmentScan{Offers=new[]{new[]{new[]{1f,0f,0f}},new[]{new[]{0f,1f,0f}},new[]{new[]{0f,0f,1f}}}}};
        var board=new Readout{Stage="2-1",AugmentImage=new AugmentScan{Count=1,Badge=new[]{new[]{0f,0f,1f}}}};
        m.Observe(d,offer,0);m.Observe(d,board,1000);m.Observe(d,offer,2000);
        m.Observe(d,new Readout{Stage="2-1"},2400);
        Check(m.Confirming,"do not pivot on an empty badge strip after closing a draft");
        Check(!m.Observe(d,board,3000)&&m.Confirming&&m.Names.Length==0,"board peek cannot count as a selection");
        Check(m.Observe(d,board,4000)&&m.Names.Single()=="海之歌之冕","two matching new badges confirm one choice");
        board.AugmentImage.Count=2;m.Observe(d,board,4100);
        board.AugmentImage.Count=1;m.Observe(d,board,4200);
        offer.Stage=board.Stage="3-2";m.Observe(d,offer,4300);
        board.AugmentImage.Count=2;board.AugmentImage.Badge=new[]{new[]{1f,0f,0f}};
        m.Observe(d,board,4400);
        Check(m.Observe(d,board,4500)&&m.Names.Last()=="纵深","a single false extra badge cannot block the next real selection");
        m.Edit(new[]{"小小福袋"});m.Observe(d,offer,5000);m.Observe(d,board,6000);m.Observe(d,board,7000);
        Check(m.Names.Single()=="小小福袋","manual correction takes precedence");
        m.Observe(d,new Readout{Stage="1-2"},8000);
        Check(m.Names.Length==0,"fresh match clears choices");
        m.Validate(d);m.Edit(new[]{"纵深"});m.Validate(new Snapshot{Set=20,CN="next"});
        Check(m.Names.Length==0,"new database version clears choices");
        m.Clear();m.Observe(d,offer,0);board.AugmentImage.Badge=new[]{new[]{.83f,.80f,.02f}};
        m.Observe(d,board,1000);m.Observe(d,board,2000);
        Check(m.Names.Length==0,"ambiguous icon ignored");
        m.Observe(d,offer,3000);board.AugmentImage.Count=2;board.AugmentImage.Badge=new[]{new[]{1f,0f,0f}};
        m.Observe(d,board,51000);m.Observe(d,board,52000);
        Check(m.Names.Length==0,"old draft cannot explain a late badge");
    }
    static void Pace(){
        var pace=new CoachPace();
        var t=new Team{Id="a",Name="样例"};
        var a=new LiveAdvice{Goal=t,Plan="存钱",Action="留艾希",Equip="待确认"};
        var r=new Readout{Stage="3-2",Level=6,Gold=45,Hp=70};
        Func<long,CoachPage> view=now=>pace.Update(CoachPage.From(r,a,false),now,false);
        var one=view(0);a.Action="留塔莉垭";
        Check(view(1000)==one&&view(4999)==one&&view(5000).Steps[1]=="留塔莉垭","five-second readable dwell without queuing old suggestions");
        r.Stage="3-3";a.Plan="搜三次";a.Rolls=3;
        Check(view(5100).Rolls==3,"new round immediate");
        a.Plan="搜一次";a.Rolls=1;r.Gold=40;
        Check(view(5200).Rolls==1,"revoked search budget immediate");
        r.Verifying=true;a.Held=true;var last=view(5300);
        Check(pace.Checking&&last.Playing&&view(8400).Mode=="核对中","mark a short read gap then expire old actions");
        r.Advanced=true;
        Check(view(8500).Mode=="战斗中","combat interrupts stale actions");
        r.Advanced=false;r.Augments=new[]{"A","B","C"};var draft=view(8600);
        r.Augments[0]="D";
        Check(draft.Mode=="三选一"&&view(8700).Options=="D|B|C","draft and reroll interrupt immediately");
        pace.Clear();Check(pace.Shown==null&&!pace.Checking,"stop clears visible recommendation");
    }
    internal static void Run(){
        string cache=Db.Cache;
        try{
            Db.Cache=Path.Combine(Db.Root,"no-cache.json");var db=Db.Read();
            Fit(db);Picks(db);Pace();
        }finally{Db.Cache=cache;}
    }
}
