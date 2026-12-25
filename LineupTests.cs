using System;
using System.Linq;
using System.IO;
using System.Drawing;
using System.Collections.Generic;
using System.Threading;
using Windows.Globalization;
using Windows.Media.Ocr;
class LineupTests {
    static void Check(bool ok,string name){if(!ok)throw new Exception(name);Console.WriteLine("OK "+name);}
    static int Main(){
        try{
            if(Environment.GetCommandLineArgs().Contains("--current"))Db.Cache=Path.Combine(Directory.GetCurrentDirectory(),"stats-v2.json");
            var db=Db.Read();var rules=TraitRules.For(db);
            Check(rules.Min.Count==49&&rules.Min["海之歌"]==3,"S19 official minimums");
            if(File.Exists("work/trait/race.json")){
                var fetched=TraitRules.Parse(db,File.ReadAllText("work/trait/race.json"),File.ReadAllText("work/trait/job.json"));
                Check(fetched.Min.Count==rules.Min.Count&&rules.Min.All(x=>fetched.Min[x.Key]==x.Value),"embedded thresholds match national data");
            }
            var a=db.Teams.First(t=>t.Name=="主宰 艾希");
            var b=db.Teams.First(t=>t.Name=="古典乐 烬");
            var board=new Readout{Board=new[]{"艾希","塔里克","扎克","安妮"},Gold=33,Stage="3-2"};
            var second=new Readout{Board=b.Units,Stage="3-2"};
            var loose=new Readout{Shop=a.Units.Take(5).ToArray(),Bench=b.Units,Items=new[]{"暴风大剑"},BoardCount=4};
            var start=LiveAdvice.Calculate(db,null,board);
            Check(start.Goal==a&&start.TraitText.Contains("3 海之歌")&&start.TraitText.Contains("3 主宰"),"board and derived traits "+start.Why);
            Check(LiveAdvice.Calculate(db,null,loose).Goal==null,"shop/bench/items or counts alone have no target");
            Check(LiveAdvice.Calculate(db,b,loose).Goal==b,"pin is explicit");
            var identical=rules.Inferred(db,new[]{"艾希","艾希","塔里克"});
            Check(!identical.ContainsKey("海之歌")&&!identical.ContainsKey("迅击鼓手"),"duplicate does not activate a trait");
            bool invalid;
            var partial=new Readout{TraitPanel=rules.Manual("3海之歌 2主宰",out invalid)};
            Check(!invalid&&LiveAdvice.Calculate(db,null,partial).Goal!=null,"partial visual readout via trait panel");
            Check(rules.Manual("3 海之歌 2 主宰",out invalid).Count==2&&!invalid,"spaced counts");
            Check(rules.Manual("2海之歌",out invalid).Count==0&&invalid,"inactive trait rejected");
            var side=new Readout{TraitPanel=rules.Manual("4古典乐 2安可 2法师 3爵士乐",out invalid)};
            Check(LiveAdvice.Calculate(db,null,side).Goal==b,"trait panel alone selects "+b.Name);
            foreach(var t in db.Teams){
                var current=board.Copy();current.Shop=t.Units.Take(5).ToArray();current.Bench=t.Units;current.Items=t.Items.Values.SelectMany(y=>y).ToArray();
                var plan=LiveAdvice.Calculate(db,null,current);
                if(plan.Goal!=start.Goal||plan.Alternate!=start.Alternate||plan.Why!=start.Why)throw new Exception("unstable "+t.Name);
                var question=LiveAdvice.Question(db,current,plan);
                current.Shop=current.Shop.Skip(1).ToArray();var after=LiveAdvice.Calculate(db,null,current);
                if(after.Goal!=a||LiveAdvice.Question(db,current,after)!=question)throw new Exception("shop affected DSH");
            }
            Check(true,"same board across "+db.Teams.Count+" shops, purchases, inventory and bench changes");
            var hist=new LineupHistory();
            Func<Readout,int,LiveAdvice> observe=(r,time)=>LiveAdvice.Calculate(db,null,r,hist,true,time);
            Check(observe(board,1).Goal==a,"initial match");
            var wait=observe(loose,5000);
            Check(wait.Goal==a&&wait.Held&&!wait.CanAsk,"missed frame holds, DSH paused");
            Check(observe(second,10000).Goal==a,"1 frame does not pivot");
            Check(LiveAdvice.Calculate(db,null,second,hist,false,11000).Goal==a,"UI repaint cannot confirm");
            Check(observe(board,15000).Goal==a,"noisy evidence recovers");
            Check(observe(second,20000).Goal==a&&observe(second,25000).Goal==b,"2 frames confirm new direction");
            Check(observe(loose,56000).Goal==null,"drop stale recommendation");
            hist.Clear();observe(board,10);
            Check(observe(second,36000).Goal==null&&observe(second,41000).Goal==b,"slow sampling needs two frames");
            observe(board,57000);hist.Clear();Check(observe(loose,58000).Goal==null,"no previous match leakage");
            foreach(int width in new[]{1366,1600,1920,2560}){
                using(var sample=HudReader.Sample(db,width)){
                    var r=HudReader.Recognize(sample,new HudMap(),db,CancellationToken.None).GetAwaiter().GetResult();
                    Console.WriteLine("OCR "+width+" "+TraitRules.Show(r.TraitPanel));
                    Check(r.TraitPanel.Count>=2&&LiveAdvice.Calculate(db,null,r).Goal!=null,"OCR traits from sample");
                }
            }
            if(File.Exists("work/trait/test.png")){
                var sampleRules=new TraitRules{Min=new Dictionary<string,int>{{"迅捷射手",2},{"护卫",2},{"日蚀骑士",2},{"花仙子",3},{"永恒之森",3}}};
                using(var screen=LiveEngine.Import("work/trait/test.png")){
                    var engine=OcrEngine.TryCreateFromLanguage(new Language("zh-CN"));
                    var panel=sampleRules.ReadPanel(screen,new HudMap().Areas[8],engine,CancellationToken.None).GetAwaiter().GetResult();
                    Console.WriteLine("panel "+TraitRules.Show(panel));
                    Check(panel.ContainsKey("护卫")&&panel["护卫"]==2&&panel.ContainsKey("日蚀骑士")&&panel["日蚀骑士"]==2,"panel title and recovered count");
                    var active=sampleRules.Active(db,new Readout{TraitPanel=panel});
                    Check(active.Count==3&&!active.ContainsKey("永恒之森"),"public fixture active only "+TraitRules.Show(active));
                }
            }
            return 0;
        }catch(Exception e){Console.WriteLine(e);return 1;}
    }
}
