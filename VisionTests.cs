using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

class VisionTests{
    static void Check(bool ok,string label){if(!ok)throw new Exception(label);Console.WriteLine("OK "+label);}
    public static Bitmap Sample(int index){
        var screen=new Bitmap(1600,900,PixelFormat.Format32bppRgb);
        using(var g=Graphics.FromImage(screen))
        using(var f=new Font("Microsoft YaHei UI",32,FontStyle.Bold,GraphicsUnit.Pixel)){
            g.Clear(Color.FromArgb(27,38,58));
            g.DrawString("商店  伊泽瑞尔   薇恩   烬",f,Brushes.White,510,840);
            if(index==2)return screen;
            g.DrawString(index==0?"安妮":"金克丝",f,Brushes.White,468,391);
            g.DrawString(index==0?"艾希":"塔里克",f,Brushes.White,820,476);
            g.DrawString(index==0?"盖伦":"拉克丝",f,Brushes.White,680,633);
            g.DrawString(index==0?"暴风大剑":"无尽之刃",f,Brushes.Gold,47,390);
            g.DrawString("拳套",f,Brushes.Gold,47,520);
        }
        return screen;
    }
    static string Text(Readout x){return String.Join(" ",x.Board)+" | "+String.Join(" ",x.Bench)+" | "+String.Join(" ",x.Items);}
    static void PurchaseChecks(Snapshot db){
        var hero=db.Heroes.First(h=>h.Cost>=1&&h.Cost<=3);
        foreach(string mode in new[]{"buy","wrong-gold","reroll","round","delay","no-bench"}){
            var oldFrame=new Readout{Gold=31,Stage="3-2",Slots=new[]{hero.Name,"安妮","艾希","盖伦","塔里克"}};
            var newFrame=new Readout{Gold=31-hero.Cost,Stage="3-2",Slots=new[]{null,"安妮","艾希","盖伦","塔里克"},Shop=new[]{"安妮","艾希","盖伦","塔里克"}};
            if(mode=="wrong-gold")newFrame.Gold--;
            if(mode=="reroll")newFrame.Slots[2]="伊泽瑞尔";
            if(mode=="round")newFrame.Stage="3-3";
            var before=new VisionMarks{Width=1440,Height=810};
            var after=new VisionMarks{Width=1440,Height=810};
            if(mode!="no-bench"){after.Bench.Add(new Point(860,532));after.Faces.Add(new[]{100,40,50});}
            var track=new PurchaseTrack();track.Observe(db,oldFrame,before,1000);
            track.Observe(db,newFrame,after,mode=="delay"?22000:6300);
            bool applied=track.Apply(newFrame);
            Check(mode=="buy"?applied&&newFrame.Bench.SequenceEqual(new[]{hero.Name}):!applied,"shop evidence "+mode);
        }
    }
    static int Main(){
        try{
            Db.Root=Directory.GetCurrentDirectory();var d=Db.Read();
            Check(VisionHost.Installed,"vision files");PurchaseChecks(d);
            Check(new CardLoad{Free=3000}.Hold(false)!=""&&new CardLoad{Free=1099}.Hold(true)!=""&&new CardLoad{Free=5000,Busy=98}.Hold(true)!="","resource gates");
            bool realSample=File.Exists("work/vlm/other-season.png");
            if(realSample)using(var game=LiveEngine.Import("work/vlm/other-season.png")){
                foreach(int width in new[]{1920,1440,1366}){
                    using(var scaled=HudReader.Resize(game,width)){
                        var sw=Stopwatch.StartNew();var marks=VisionMarks.Inspect(scaled,new HudMap(),d,CancellationToken.None);
                        Console.WriteLine("width "+width+" in "+sw.ElapsedMilliseconds+"ms | "+marks.Board.Count+" / "+marks.Bench.Count+" | "+string.Join(" ",marks.Items));
                        Check(marks.Board.Count==4&&marks.Bench.Count==3&&marks.Items.SequenceEqual(new[]{"装备拆卸器","拳套","装备重铸器"}),"public screenshot "+width);
                        if(width==1440)Check(marks.Worn.Length==3,"worn separate "+string.Join(" ",marks.Worn));
                    }
                }
            }
            if(Environment.GetCommandLineArgs().Contains("--marks"))return 0;
            if(Environment.GetCommandLineArgs().Contains("--pipeline")&&realSample){
                using(var sample=LiveEngine.Import("work/vlm/other-season.png"))using(var local=new VisionSession(15)){
                    var frameMap=new HudMap();
                    for(int i=0;i<5;i++){
                        var x=Task.Run(()=>LiveEngine.Process(sample,"sample",frameMap,d,null,"",CancellationToken.None,local)).GetAwaiter().GetResult();
                        var r=x.Data;Console.WriteLine(x.Elapsed+"ms "+r.Summary()+" "+r.UnitSummary()+" items "+String.Join(",",r.Items)+" worn "+String.Join(",",r.Worn)+" shop "+String.Join(",",r.Shop)+" "+r.Notice);
                        var prompt=LiveAdvice.Question(d,r,LiveAdvice.Calculate(d,d.Teams.First(),r));
                        Check(r.BoardCount==4&&r.BenchCount==3&&r.Items.Length==3&&prompt.Contains("已穿戴")&&prompt.Contains("拳套")&&prompt.Contains("约 4 个")&&!prompt.Contains("data:image"),"DSH text only");
                        if(i==1)Check(x.Elapsed<1200,"cooldown");
                    }
                    local.Suspend();Check(!local.Host.Running,"unload after pause");
                }
                return 0;
            }
            var map=new HudMap();map.Areas[7]=new Roi(.009,.354,.171,.421);int start=CardLoad.Read().Used,peak=start;var watch=Stopwatch.StartNew();bool done=false;
            var monitor=Task.Run(()=>{while(!Volatile.Read(ref done)){peak=Math.Max(peak,CardLoad.Read().Used);Thread.Sleep(30);}});
            try{
                using(var host=new VisionHost()){
                    var cfg=host.Open(CancellationToken.None);
                    Console.WriteLine("ready "+watch.ElapsedMilliseconds+"ms, memory "+(CardLoad.Read().Used-start)+"MiB");
                    foreach(int i in new[]{0,1,0,3,2}){
                        if(i==3&&!realSample)continue;
                        using(var sample=i==3?LiveEngine.Import("work/vlm/other-season.png"):Sample(i)){
                            var regions=i==3?new HudMap():map;
                            var marks=VisionMarks.Inspect(sample,regions,d,CancellationToken.None);
                            if(!marks.Content.Any(b=>b)){Console.WriteLine("empty region skipped");continue;}
                            using(var board=VisionSession.Panels(sample,regions,marks)){
                            watch.Restart();
                            var result=marks.Merge(LocalSight.Scan(cfg,host.Key,board,d,new Readout(),CancellationToken.None,true,marks));
                            Console.WriteLine("input "+i+" "+watch.ElapsedMilliseconds+"ms "+Text(result)+"  host "+host.Resident+" MiB");
                            if(i==0)Check(result.Board.Contains("艾希")&&result.Bench.Contains("盖伦")&&result.Items.Contains("暴风大剑"),"named fixture A");
                            if(i==1)Check(result.Board.Contains("金克丝")&&result.Bench.Contains("拉克丝")&&result.Items.Contains("无尽之刃"),"named fixture B");}
                        }
                    }
                }
            }finally{Volatile.Write(ref done,true);monitor.Wait();}
            Thread.Sleep(1000);Console.WriteLine("GPU MiB baseline "+start+" peak "+peak+" delta "+(peak-start)+" released "+CardLoad.Read().Used);
            return 0;
        }catch(Exception e){Console.WriteLine(e);return 1;}
    }
}
