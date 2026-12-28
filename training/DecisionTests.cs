using System;
using System.IO;
using System.Drawing;
using System.Linq;
using System.Collections.Generic;

static class DecisionTests {
    static void Check(bool ok,string why){
        if(!ok)throw new Exception("Decision: "+why);
        Console.WriteLine("OK "+why);
    }
    static Team Target(){
        return new Team{Id="decision",Name="教学用例",Plan="快速升级 8 标准",Traits=new string[0],
            Units=new[]{"艾希","安妮","卢锡安","梅尔"},Items=new Dictionary<string,List<string>>{
                {"艾希",new List<string>{"无尽之刃","鬼索的狂暴之刃","最后的轻语"}},
                {"安妮",new List<string>{"狂徒铠甲"}},{"梅尔",new List<string>{"蓝霸符"}}}};
    }
    static PieceHit Unit(string name,int star,params string[] worn){
        return new PieceHit{Name=name,Stars=star,Worn=worn,FromDetector=true};
    }
    static Readout Board(params PieceHit[] units){
        return new Readout{Board=units.Select(p=>p.Name).ToArray(),BoardCount=units.Length,
            Locations=units,BenchCount=0,Worn=units.SelectMany(p=>p.Worn).ToArray(),Level=7,Gold=91,Xp=8,NextXp=60,Stage="4-1"};
    }
    static LiveAdvice Plan(Snapshot d,Readout r,params string[] bag){
        var a=new LiveAdvice();r.Items=bag;Tactics.Build(d,Target(),r,a);return a;
    }
    static void Equipment(Snapshot d){
        var r=Board(Unit("艾希",1),Unit("安妮",2),Unit("梅尔",1));
        var a=Plan(d,r,"暴风大剑","拳套","反曲之弓","无用大棒","女神之泪","女神之泪");
        Check(a.GearMove.Contains("无尽之刃")&&a.Equip.Contains("蓝霸符")&&a.Equip.Contains("鬼索")&&
            !a.Equip.Contains("最后的轻语")&&a.Equip.Split('\n').Length==3,"three crafts spend each component at most once");
        a=Plan(d,r,"女神之泪");
        Check(!a.GearReady&&a.GearMove.Contains("补女神之泪")&&!a.Equip.Contains("→"),"one tear is not two");
        a=Plan(d,r,"无尽之刃","暴风大剑","拳套");
        Check(a.GearMove.Contains("现成无尽之刃")&&!a.Equip.Contains("→ 无尽之刃"),"use completed item once before crafting");
        r.Hp=22;
        a=Plan(d,r,"暴风大剑","拳套","巨人腰带","巨人腰带");
        Check(a.GearMove.Contains("给安妮")&&a.Priority==LiveAdvice.Step.Gear,"urgent front line has first equipment priority");
        r=Board(Unit("金克丝",1),Unit("安妮",1));
        a=Plan(d,r,"暴风大剑","拳套");
        Check(a.GearMove.Contains("金克丝先带")&&a.GearMove.Contains("转给艾希"),"temporary compatible holder and final owner");
        r=Board(Unit("艾希",2,"无尽之刃","红霸符","破防者"),Unit("安妮",1,"窃贼手套"));
        a=Plan(d,r,"反曲之弓","无用大棒","狂徒铠甲");
        Check(!a.GearReady&&!a.Equip.Contains("给艾希")&&!a.Equip.Contains("给安妮"),"full slots and thieves gloves excluded");
        r=Board(Unit("艾希",1,"暴风大剑"),Unit("安妮",1));
        a=Plan(d,r,"拳套");
        Check(!a.GearReady&&r.Equipped().Contains("艾希"),"worn component is not inventory");
        r.Board=new[]{"金克丝","安妮"};
        Check(r.Equipped()=="","manual change invalidates old icon attribution");
        r=Board(Unit("艾希",1),Unit("金克丝",1,"无尽之刃"));
        a=Plan(d,r,"装备拆卸器","暴风大剑","拳套");
        Check(a.GearMove.Contains("拆卸器")&&a.GearMove.Contains("转给艾希")&&!a.Equip.Contains("→ 无尽之刃"),"transfer an existing item instead of recrafting");
        r=Board(Unit("艾希",1),Unit("金克丝",1,"无尽之刃","海之歌纹章"));
        a=Plan(d,r,"装备拆卸器");
        Check(!a.GearReady&&a.Equip.Contains("纹章羁绊"),"protect an emblem when removing other equipment");
        r=Board(Unit("艾希",1));r.Worn=new[]{"无尽之刃"};
        a=Plan(d,r,"暴风大剑","拳套");
        Check(!a.GearReady&&a.Equip.Contains("核对归属"),"unassigned icon never implies ownership");
    }
    static void Economy(Snapshot d){
        var r=Board(Unit("艾希",1),Unit("安妮",1));
        var a=Plan(d,r);
        Check(a.EconomyMove=="升 8 级"&&a.Plan.Contains("余 39 金")&&a.Rolls==5,"upgrade cost and bounded follow-up search");
        r.Xp=9;
        Check(Plan(d,r).Plan.Contains("52 金"),"XP purchases rounded to four");
        r.Xp=null;
        Check(Plan(d,r).EconomyMove=="存钱"&&Plan(d,r).Rolls==0,"unknown XP blocks upgrade cost");
        r.Gold=null;r.Hp=20;
        Check(Plan(d,r).Plan.Contains("金币未读清")&&Plan(d,r).Rolls==0,"no guessed gold");
        r.Bench=new[]{"艾希"};r.BenchCount=1;
        var extra=Unit("艾希",1);extra.Reserve=true;
        r.Locations=r.Locations.Concat(new[]{extra}).ToArray();
        bool safe=true;
        for(int g=0;g<100;g++){
            r.Gold=g;a=Plan(d,r);
            safe&=a.Rolls==Math.Min(5,Math.Max(g-2,0)/2)&&(a.Rolls==0||2*a.Rolls+2+a.Reserve<=g);
        }
        Check(safe&&a.Action.Contains("第三张")&&!a.Action.Contains("是否差"),"low HP reserves the pair purchase at all 100 balances");
        extra.Stars=0;
        Check(!Plan(d,r).Action.Contains("第三张"),"unread star is not a confirmed one-star pair");
        r.Bench=new[]{"卢锡安"};
        Check(Plan(d,r).Priority==LiveAdvice.Step.Field,"fill an available slot first");
        r.Level=8;r.Gold=3;r.Hp=85;
        Check(Plan(d,r).Plan.Contains("先存到")&&Plan(d,r).Rolls==0,"no roll below reserve");
        r.Verifying=true;
        Check(LiveAdvice.Calculate(d,Target(),r).Action=="","hold advice during roster verification");
    }
    static void Draft(Snapshot d){
        var book=AugmentBook.For(d);
        Check(book.Match("成吨的属性")==""&&book.Match("成吨的属性",2)=="成吨的属性"&&
            book.Match("成吨的属性！")=="成吨的属性！"&&book.Match("成吨的属性！",2)=="","do not confuse gold and prismatic names");
        Check(book.Match("Drop ll")=="Drop II"&&book.Match("杖之工匠 Ⅱ")=="杖之工匠 II","Roman numeral OCR variants");
        var prep=Board(Unit("艾希",1));prep.Bench=new[]{"艾希"};prep.Gold=26;prep.Shop=new[]{"梅尔"};
        var raw=new Readout{Stage="4-2",Augments=new[]{"暴击符文","团队建设","清晰头脑"},Obscured=true};
        var ctx=AugmentGuide.Context(raw,prep,16);
        var p=book.Rank(d,Target(),ctx,ctx.Augments);
        Check(ctx.PrepStage=="4-1"&&ctx.Shop.Length==0&&raw.Board.Length==0&&prep.Shop.Length==1,"recent preparation is separate from live card titles");
        Check(p[0].Slot==1&&p[0].Reason.Contains("艾希")&&p.First(x=>x.Slot==0).Reason.Contains("34 金")&&p[2].Reason.Contains("备战席"),
            "pair, interest, and bench affect the three reasons");
        raw.Hp=17;raw.Gold=13;ctx=AugmentGuide.Context(raw,prep,4);
        Check(ctx.Hp==17&&ctx.Gold==13&&prep.Gold==26,"current manual fields override older evidence");
        Check(AugmentGuide.Context(raw,prep,106).PrepStage=="","expired preparation ignored");
        raw.Stage="2-1";Check(AugmentGuide.Context(raw,prep,3).PrepStage=="","previous game ignored on stage reset");
        p=book.Rank(d,Target(),raw,new[]{"纵深","","团队建设"});
        Check(p.Count==2&&p.Any(x=>x.Slot==2)&&AugmentGuide.Summary(p).Contains("核对"),"incomplete draft preserves right slot without a recommendation");
        var plus=book.Rank(d,null,new Readout{Gold=27},new[]{"暴击符文+","蘑菇大礼包 II","新纪元+"});
        Check(plus.Count==3&&plus.First(x=>x.Slot==0).Reason.Contains("41 金")&&plus.First(x=>x.Slot==1).Reason.Contains("11 个")&&
            plus.First(x=>x.Slot==2).Reason.Contains("8经验"),"read upgraded augment values from current catalogue");
    }
    static void Badge(Graphics g,int center){
        using(var line=new SolidBrush(Color.FromArgb(159,130,56)))
        using(var face=new Font("Arial",28,FontStyle.Bold,GraphicsUnit.Pixel))
        using(var centerText=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center}){
            g.FillRectangle(line,2382,center-24,60,2);g.FillRectangle(line,2382,center+22,60,2);
            g.DrawString("14",face,Brushes.White,2412,center,centerText);
        }
    }
    static void Health(Snapshot d){
        HudGlyphs.Prepare(d);
        using(var bmp=new Bitmap(2560,1440))
        using(var g=Graphics.FromImage(bmp)){
            g.Clear(Color.Black);g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            g.DrawString("43",SystemFonts.DefaultFont,Brushes.White,2402,271);
            Check(!HudGlyphs.OwnHealth(bmp,false).HasValue,"ignore unframed player list numbers");
            Badge(g,912);Check(HudGlyphs.OwnHealth(bmp,false)==14,"read a single large health badge");
            Badge(g,505);Check(!HudGlyphs.OwnHealth(bmp,false).HasValue,"ignore ambiguous health badges");
        }
        Check(!new HudMap{AutoHealth=false}.Copy().AutoHealth,"health detection can be disabled independently");
    }
    internal static void Run(){
        string cache=Db.Cache;
        try{
            Db.Cache=Path.Combine(Db.Root,"no-cache.json");var d=Db.Read();
            Equipment(d);Economy(d);Draft(d);Health(d);
        }finally{Db.Cache=cache;}
    }
}
