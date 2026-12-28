using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Diagnostics;
using System.Collections.Generic;
partial class Desk {
    // Explicit, developer-only offline render. No desktop capture.
    static void Paint(FrameworkElement root,string file,int width,int height){
        root.Measure(new Size(width,height));root.Arrange(new Rect(0,0,width,height));root.UpdateLayout();
        if(file==null)return;
        var bmp=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
        var v=new DrawingVisual();using(var dc=v.RenderOpen()){
            dc.DrawRectangle(ColorOf(Ink),null,new Rect(0,0,width,height));

        }
        bmp.Render(v);bmp.Render(root);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));
        using(var f=File.Create("work/"+file+".png"))png.Save(f);
    }
    static string Usage(string name){
        GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();
        using(var p=Process.GetCurrentProcess()){
            return String.Format("{0}: decoded {1}, managed {2:F2} MiB, resident {3:F2} MiB",name,IconBank.Count,GC.GetTotalMemory(false)/1048576d,p.WorkingSet64/1048576d);
        }
    }
    public void Preview(){
        Directory.CreateDirectory("work");
        var root=(FrameworkElement)Content;
        var log=new List<string>();
        Paint(root,"view0",1220,810);log.Add(Usage("home"));
        Paint(root,"compact",965,550);
        var st=boards[selected.Id];
        Paint(Box(Details(selected,st,true),14),"pinned",357,522);
        st.Active=Array.FindIndex(st.Stages,b=>b!=null);
        if(st.Active<0)throw new Exception(selected.Name+" 缺少可用站位");
        Redraw(selected,st);Paint(root,st.Active==0?"early":"first-available",1220,810);
        for(int p=1;p<5;p++){
            Go(p);Paint(root,"view"+p,1220,810);
        }
        foreach(SettingTab section in Enum.GetValues(typeof(SettingTab))){
            OpenSettings(section);
            Paint(root,"settings-"+section,1220,810);
            Paint(root,"small-"+section,955,548);
        }
        Go(5);Paint(root,"standby",1220,810);
        if(db.Set==19&&AugmentBook.For(db).Cards.Count>0){
            var sea=db.Teams.FirstOrDefault(t=>t.Units.Contains("塔莉垭")&&t.Units.Contains("格雷福斯"));
            if(sea!=null){
                var ex=new Readout{Augments=new[]{"纵深","小小福袋","团队建设"},Obscured=true,Mode="模拟示例"};
                var draft=LiveAdvice.Calculate(db,sea,ex);
                Paint(Box(DraftPanel(draft,ex,true),12),"augment",350,395);
                CompareAugments(sea,ex);
                var test=new Readout{Stage="4-2",Level=7,Xp=8,NextXp=60,Gold=91,BoardCount=7,Mode="模拟示例",
                    Board=new[]{"俄洛伊","扎克","布隆","塔里克","雷克顿","辛德拉","悠米"},TraitPanel=new Dictionary<string,int>{{"海之歌",5}}};
                test.Hp=68;test.Items=new[]{"无用大棒","拳套","女神之泪"};
                string hint=frameHint.Text;
                frameHint.Text="教学示例  ·  备战阶段\n开始采集后，这里显示你的游戏画面。";
                latest=new ScanFrame{Data=test};Recompute(true);EditPicks(null);
                if(advice.Goal!=sea||advice.Match==null||advice.Match.GearFit==""||advice.Match.HexFit=="")
                    throw new Exception("海克斯、装备与场上棋子匹配失败");
                Paint(root,"tactics",1220,810);
                Paint(BuildOverlayBody(),"turn-mini",388,386);miniGuide=null;overlayRecord=null;overlayAI=null;
                Paint(root,"turn-small",955,548);
                ToggleDetails(true);Paint(root,"turn-details",1220,810);ToggleDetails(true,1);ToggleDetails(true,2);ToggleDetails(false);
                frameHint.Text=hint;EndLive();
                if(used.Chosen.Length>0||pace.Shown.Goal!=null)throw new Exception("上局选择未清空");
            }
        }
        if(Environment.GetCommandLineArgs().Contains("--check-cpu")){
            if(!YoloCpu.Installed)throw new Exception("CPU detector missing");
            SelectVisionForSession(4);SyncControls();
            using(var cpu=new VisionSession(5,true)){
                using(var sample=HudReader.Sample(db)){
                    VisionSession.Trial(sample,db,true);
                    var first=System.Threading.Tasks.Task.Run(()=>LiveEngine.Process(sample,"模拟测试",new HudMap(),db,null,"",System.Threading.CancellationToken.None,cpu)).GetAwaiter().GetResult();
                    Accept(first);Paint(root,"bars",1220,810);
                    log.Add("CPU "+used.UnitSummary()+" "+used.Notice+" / "+used.Locations.Count(x=>x.FromDetector)+" YOLO");
                    if(cpu.Host.Running||used.BoardCount!=4||used.BenchCount!=2||used.Board.Length+used.Bench.Length!=0||!used.Locations.Any(x=>x.FromDetector))throw new Exception(log.Last());
                }
                if(File.Exists("probe.png"))using(var sample=LiveEngine.Import("probe.png")){
                    cpu.Forget();
                    var frame=System.Threading.Tasks.Task.Run(()=>LiveEngine.Process(sample,"导入图片",new HudMap(),db,null,"",System.Threading.CancellationToken.None,cpu)).GetAwaiter().GetResult();
                    Accept(frame);Paint(root,"yolo",1220,810);Paint(root,"yolo-small",965,565);
                    Paint(DetectionView(),"piece-labels",1160,750);
                    log.Add("CPU "+used.UnitSummary()+" "+used.Notice);
                    if(cpu.Host.Running||!used.Mode.Contains("YOLO")||used.Locations.Length==0)throw new Exception(log.Last());
                }
                EndLive();
            }
        }
        if(Environment.GetCommandLineArgs().Contains("--check-vision")){
            using(var sample=HudReader.Sample(db))using(var local=new VisionSession(15)){
                VisionSession.Trial(sample,db);
                var sampleMap=new HudMap();
                Func<ScanFrame> analyze=()=>System.Threading.Tasks.Task.Run(()=>LiveEngine.Process(sample,"模拟测试",sampleMap,db,null,"",System.Threading.CancellationToken.None,local)).GetAwaiter().GetResult();
                var first=analyze();Accept(first);Paint(root,"vision",1220,810);
                var second=analyze();
                log.Add("Qwen "+first.Elapsed+"ms, OCR+icons "+second.Elapsed+"ms, "+used.UnitSummary()+" "+string.Join(" ",used.Items)+" "+used.Notice);
                if(!local.Host.Running||used.Board.Length<1||used.Bench.Length!=1||used.Items.Length!=2||second.Data.Board.Length!=used.Board.Length)
                    throw new Exception(log.Last());
                EndLive();
            }
        }
        using(var bmp=HudReader.Sample(db)){
            var data=System.Threading.Tasks.Task.Run(()=>LiveEngine.Process(bmp,"模拟测试",new HudMap(),db,null,"",System.Threading.CancellationToken.None)).GetAwaiter().GetResult();
            Accept(data);Paint(root,"live",1220,810);Paint(root,"small-live",965,565);
            if(used.Stage!="3-2"||used.Gold!=46||used.Level!=6||used.Shop.Length==0)throw new Exception("OCR simulation failed");
            edits[3].Text="29";edits[5].Text=String.Join(" ",selected.Units.Take(3));edits[7].Text="暴风大剑 拳套";
            Paint(root,"correction",1220,810);
            if(used.Hp!=29||used.Board.Length!=3||advice==null)throw new Exception("manual input failed");
            var before=advice.Goal;
            var question=Signature();
            edits[4].Text=string.Join(" ",db.Teams.Last().Units.Take(5));
            if(advice.Goal!=before||Signature()!=question)throw new Exception("shop changed the recommendation or DSH trigger");
            edits[8].Text="3海之歌 2主宰";
            if(db.Set==19&&!advice.TraitText.Contains("3 海之歌"))throw new Exception("manual trait update failed");
            EndLive();if(latest!=null||frameView.Source!=null||used.HasSignal())throw new Exception("clear failed");
        }
        var missing=db.Heroes.Concat(db.Gear).Where(h=>IconBank.Get(h)==null).Select(x=>x.Name).ToArray();
        if(missing.Length!=0)throw new Exception("Missing icons "+String.Join(",",missing));
        log.Add(Usage("catalogs"));
        Go(0);query.Text=db.Teams[0].Units[0];if(rows.Items.Count==0)throw new Exception("搜索失败");
        query.Text="";Go(4);Go(3);Go(0);
        for(int j=0;j<3;j++){
            foreach(var t in db.Teams){
                selected=t;ShowTeam();
                for(int k=0;k<3;k++){
                    var state=boards[t.Id];
                    if(state.Stages[k]==null){
                        if(k==2||t.Layout!=null&&(k==0?t.Layout.Early:t.Layout.Middle)!=null)
                            throw new Exception(t.Name+" 缺少站位 "+k);
                        // Newly synced teams can lack early and mid examples until first opened online.
                        if(state.Stages[2]==null||!state.Stages[2].Valid())throw new Exception(t.Name+" 本地站位缺失");
                        continue;
                    }
                    state.Active=k;Redraw(t,state);Paint(root,null,1220,810);
                }
            }
            log.Add(Usage("round "+(j+1)));
        }
        File.WriteAllLines("work/preview.log",log);
    }
}

