using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;

partial class Desk {
    DockPanel liveRoot;
    Button liveRun,liveClear,liveSnap,liveSample,liveAsk,calibrate,liveTop,forgetLooks;
    static readonly int[] Intervals={2,3,5,10,20};
    ComboBox liveType,liveRate,visionChoice;
    CheckBox trackChoice,autoText;
    VisionSession activeVision;
    bool BuiltIn { get{return visionChoice.SelectedIndex==1||visionChoice.SelectedIndex==2;} }
    bool Detector { get{return visionChoice.SelectedIndex==4;} }
    LiveTurn inference=new LiveTurn();
    readonly System.Diagnostics.Stopwatch liveClock=System.Diagnostics.Stopwatch.StartNew();
    CancellationTokenSource coachJob;
    void CancelCoach(){askVersion++;if(coachJob!=null){coachJob.Cancel();inference.Cancel();}aiText.Text="";}
    bool PrepareVision(bool sample,out Settings external,out VisionSession session){
        external=null;session=null;
        if(Detector){
            if(!YoloCpu.Installed){State("缺少 detector 目录的 CPU 运行库，请检查文件或选择仅 OCR。",true);return false;}
            session=activeVision=new VisionSession(Intervals[liveRate.SelectedIndex],true);
            return true;
        }
        if(sample&&!BuiltIn)return true;
        if(BuiltIn){
            if(!VisionHost.Installed){State("未找到 vision 目录下的本机模型，可改选仅 OCR。",true);return false;}
            session=activeVision=new VisionSession(visionChoice.SelectedIndex==1?15:30);
        }else if(visionChoice.SelectedIndex==3){
            try{LocalSight.Address(pref);external=pref;}
            catch(Exception ex){State(ex.Message,true);return false;}
        }
        return true;
    }
    DateTime lastQuestion=DateTime.MinValue;string lastSignature="";
    TextBlock liveState,liveDetail,frameHint,editHint,aiText,aiNote;
    Image frameView;
    TextBox[] edits;
    StackPanel feedback,overlayBody;
    Window overlay;
    HudMap regions=HudMap.Load();
    ScanFrame latest;
    CancellationTokenSource stream,stillJob;
    int runNumber,askVersion;
    bool importing,asking,closing,overlayOnce;

    Readout used;LiveAdvice advice;
    readonly LineupHistory lineup=new LineupHistory();
    string liveMessage="未采集";
    static ComboBox SelectList(string[] labels,int index,int width){
        return new ComboBox{ItemsSource=labels,SelectedIndex=index,Width=width,Height=31,Padding=new Thickness(6,3,5,3),Margin=new Thickness(0,0,8,0),VerticalContentAlignment=VerticalAlignment.Center,FontSize=13};
    }
    static CheckBox Toggle(string label,bool isOn){
        return new CheckBox{Content=label,IsChecked=isOn,Foreground=ColorOf(White),VerticalContentAlignment=VerticalAlignment.Center,FontSize=13,Margin=new Thickness(0,0,14,0)};
    }
    static StackPanel FieldBox(string name,TextBox input){
        var panel=new StackPanel{Margin=new Thickness(0,0,8,4)};
        panel.Children.Add(Label(name,12,Grey));input.FontSize=13;input.Padding=new Thickness(6,5,6,5);panel.Children.Add(input);return panel;
    }
    void BuildLive(){
        liveRoot=new DockPanel();
        var toolbar=new DockPanel();
        liveType=SelectList(new[]{"自动匹配游戏窗口","云顶独立客户端","英雄联盟对局"},0,160);
        liveRate=SelectList(Intervals.Select(s=>"每 "+s+" 秒").ToArray(),YoloCpu.Installed?1:2,103);
        liveRun=Btn("开始采集",()=>{if(stream==null)BeginLive();else EndLive();},true);
        liveRun.ToolTip="开始或停止实时教学。录像由下方的录像按钮单独控制。";
        liveSnap=Btn("导入图片",()=>Still(false,false));
        liveSample=Btn("模拟测试",()=>Still(true,false));
        liveSample.ToolTip="YOLO 模拟图含 4 个场上和 2 个备战席标记，无英雄外观。选择 Qwen3-VL 时会启动本机模型，测试结束后立即卸载。";
        liveClear=Btn("清除",()=>EndLive());
        var compare=Small("海克斯",()=>CompareAugments(advice==null?null:advice.Goal,DraftContext(used)));
        compare.ToolTip="按本轮阵容手动比较三个选项";
        var tools=Row(liveType,liveRate,liveRun,liveSnap,liveSample,liveClear,compare);
        DockAt(toolbar,tools,Dock.Left);
        var floating=Btn("教学小窗",()=>ShowOverlay());floating.HorizontalAlignment=HorizontalAlignment.Right;DockAt(toolbar,floating,Dock.Right);
        DockAt(liveRoot,toolbar,Dock.Top,11);
        visionChoice=SelectList(new[]{"仅 Windows OCR","Qwen3-VL 2B  ·  15 秒","Qwen3-VL 2B  ·  30 秒","自定义本机视觉接口","YOLOv8  ·  CPU 低占用"},YoloCpu.Installed?4:VisionHost.Installed?1:0,185);
        visionChoice.ToolTip="YOLO 与外观匹配每次采样运行，CPU 单线程，不加载 Qwen。Qwen 是独立可选模式。";
        trackChoice=Toggle("跟踪榜单选中阵容",false);
        trackChoice.Click+=(s,e)=>{lineup.Clear();Recompute();};
        visionChoice.SelectionChanged+=(s,e)=>SyncControls();
        var detailRow=new DockPanel();DockAt(detailRow,Row(visionChoice,trackChoice),Dock.Left);
        liveDetail=Txt("",12,Muted);liveDetail.VerticalAlignment=VerticalAlignment.Center;
        DockAt(liveRoot,detailRow,Dock.Top,12);
        DockAt(liveRoot,RecordingBar(),Dock.Top,10);
        var left=new StackPanel();
        var h=new DockPanel();
        calibrate=Small("校准识别区",()=>Calibrate());DockAt(h,calibrate,Dock.Right);
        liveState=Txt("未采集",14,Mint,true);liveState.VerticalAlignment=VerticalAlignment.Center;h.Children.Add(liveState);
        Spaced(left,h,0,8);
        var stage=new Grid{Height=193,Background=ColorOf("#0A1323")};
        frameView=new Image{Stretch=Stretch.Uniform};
        frameView.Cursor=Cursors.Hand;frameView.ToolTip="点击查看这次识别的血条位置和名字";
        frameView.MouseLeftButtonUp+=(s,e)=>ShowDetections();
        frameHint=Txt("进入云顶对局后，点击「开始采集」\n也可导入一张截图，或先用模拟数据试跑。",14,Grey);
        frameHint.TextAlignment=TextAlignment.Center;frameHint.VerticalAlignment=VerticalAlignment.Center;
        stage.Children.Add(frameView);stage.Children.Add(frameHint);Spaced(left,stage,0,9);
        var manual=new DockPanel();
        var erase=Small("取消修正",()=>{foreach(var f in edits)f.Clear();Recompute();});DockAt(manual,erase,Dock.Right);
        manual.Children.Add(Label("手动补充或修正",15,White,true));Spaced(left,manual,0,5);
        left.Children.Add(Txt("非空字段会持续覆盖识别结果。多个名称用空格分隔。",12,Grey,false,5));
        edits=Enumerable.Range(0,9).Select(i=>new TextBox{MaxLength=i<4?6:190}).ToArray();
        var numeric=new UniformGrid{Columns=4};var extra=new UniformGrid{Columns=2};
        var labels=new[]{"阶段  3-2","金币","等级","生命","商店","场上棋子","备战席","装备栏 / 散件","已激活羁绊  ·  例  3海之歌  2主宰"};
        for(int i=0;i<8;i++){
            (i<4?numeric:extra).Children.Add(FieldBox(labels[i],edits[i]));
            edits[i].TextChanged+=(s,e)=>{if(s==edits[5])lineup.Clear();Recompute();};
        }
        left.Children.Add(numeric);left.Children.Add(extra);
        left.Children.Add(FieldBox(labels[8],edits[8]));
        edits[8].TextChanged+=(s,e)=>{lineup.Clear();Recompute();};
        editHint=Txt("",12,Gold);left.Children.Add(editHint);
        forgetLooks=Small("清除跨局外观",()=>{
            if(stream!=null||importing||MessageBox.Show(this,"清除你为下局保存的全部棋子外观？内置样本和游戏设置会保留。","弈册",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            try{PersonalBook.Clear();SyncControls();State("已清除跨局外观");}
            catch(Exception ex){State("清除失败  "+ex.Message,true);}
        });
        forgetLooks.HorizontalAlignment=HorizontalAlignment.Left;
        left.Children.Add(forgetLooks);
        var right=new StackPanel();
        feedback=new StackPanel();right.Children.Add(feedback);
        liveAsk=Btn("AI 解读本轮",()=>AskLive());
        aiNote=Txt("",12,Muted,false,7);
        aiText=Txt("",13,White);
        autoText=Toggle("DSH 实时推演",pref.Mode==1&&Coach.DshPath()!=""&&!preview);
        autoText.ToolTip="连续两帧方向稳定，且局面有变化后才发送文字。DSH 最短间隔 20 秒，可能联网计费。停止采集会终止推演。";
        autoText.Click+=(s,e)=>{if(autoText.IsChecked!=true)CancelCoach();SyncControls();};
        DockAt(detailRow,Row(autoText,liveAsk),Dock.Right);
        detailRow.Children.Add(liveDetail);
        Spaced(left,aiNote,0,6);left.Children.Add(aiText);
        liveRoot.Children.Add(Split(Box(Scroll(left),14),Box(Scroll(right),15),1.03));
        SyncControls();Recompute();
    }
    void LivePage(){
        if(liveRoot==null)BuildLive();
        host.Content=liveRoot;SyncControls();Recompute();
    }
    void SyncControls(){
        if(liveRoot==null)return;
        bool active=stream!=null;
        liveRun.Content=active?"停止采集":"开始采集";liveRun.IsEnabled=!importing;
        liveRun.Background=ColorOf(active?"#FFAC91":Mint);
        liveSnap.IsEnabled=liveSample.IsEnabled=liveRate.IsEnabled=visionChoice.IsEnabled=!active&&!importing;
        liveType.IsEnabled=!active&&!importing&&recordJob==null;
        reviewVideo.IsEnabled=!active&&!importing&&recordJob==null;
        calibrate.IsEnabled=latest!=null&&!importing;
        forgetLooks.Visibility=!active&&PersonalBook.Exists?Visibility.Visible:Visibility.Collapsed;
        forgetLooks.IsEnabled=!importing;
        liveTop.Visibility=active?Visibility.Visible:Visibility.Collapsed;
        liveDetail.Text=Detector?"点预览可标名 · 参战头像另列":BuiltIn?(VisionHost.Installed?"按场上棋子和羁绊选阵，商店仅提示目标牌。":"缺少本机模型，请检查 vision 文件夹。"):
            visionChoice.SelectedIndex==3?"图片将发给所配置的本机接口。":"读取羁绊栏和商店，场上名字可手动补充。";
        autoText.Content=pref.Mode==1?"DSH 实时推演":"自动解读（≥45 秒）";
        autoText.IsEnabled=pref.Mode!=0;
        liveAsk.IsEnabled=pref.Mode!=0&&!asking&&advice!=null&&advice.CanAsk;
        liveAsk.Content=asking?"分析中…":pref.Mode==1?"推演本轮":"AI 解读本轮";
        aiNote.Text=pref.Mode==0?"当前使用本地分析。可在「连接与更新」中选 DSH 或模型接口。":autoText.IsChecked==true&&pref.Mode==1?"开始采集后，局面稳定两帧再推演，至少间隔 20 秒。只发文字，可能联网计费。":autoText.IsChecked==true?"仅发送变化后的局面文字，可能联网计费。失败后暂停。":"仅手动发送文字，可能联网计费。";
    }
    void State(string message,bool error=false){
        liveMessage=message;
        if(liveState!=null){liveState.Text=message;liveState.Foreground=ColorOf(error?Gold:Mint);}
        if(overlay!=null)DrawOverlay();
    }
    void DropFrame(){
        recentPrep=null;
        if(detections!=null)detections.Close();
        latest=null;frameView.Source=null;frameHint.Visibility=Visibility.Visible;calibrate.IsEnabled=false;
        Recompute();
    }
    void EndLive(){
        runNumber++;askVersion++;lineup.Clear();inference=new LiveTurn();
        var cancel=stream;stream=null;if(cancel!=null)cancel.Cancel();
        if(stillJob!=null){stillJob.Cancel();stillJob=null;}
        if(activeVision!=null){activeVision.Dispose();activeVision=null;}
        if(overlay!=null)overlay.Close();
        if(liveRoot==null)return;
        importing=false;CancelCoach();if(pref.Mode!=1)autoText.IsChecked=false;lastSignature="";lastQuestion=DateTime.MinValue;
        foreach(var f in edits)f.Clear();DropFrame();
        State("已停止 · 已清空预览与本轮数据");SyncControls();UpdateLabel();
    }
    void BeginLive(){
        if(stream!=null||importing)return;
        Settings vision;VisionSession local;
        if(!PrepareVision(false,out vision,out local))return;
        lineup.Clear();DropFrame();CancelCoach();inference=new LiveTurn();
        var source=new CancellationTokenSource();stream=source;int id=++runNumber;
        State("正在匹配游戏窗口…");SyncControls();UpdateLabel();overlayOnce=true;
        int type=liveType.SelectedIndex,seconds=Intervals[liveRate.SelectedIndex];
        var key=vision==null?"":password.Password;
        CaptureLoop(id,source,type,seconds,vision,key,local);
    }
    async void CaptureLoop(int id,CancellationTokenSource source,int type,int seconds,Settings vision,string key,VisionSession local){
        var token=source.Token;GameWindow game=null;bool connected=false;DateTime idle=DateTime.MinValue;
        try{
            while(!token.IsCancellationRequested&&id==runNumber){
                try{
                    if(game==null)game=await Task.Run(()=>GameWindow.Connect(type),token);
                    if(id!=runNumber)break;
                    if(game==null){
                        if(connected)break;
                        State("等待对局窗口 · 不采集桌面或启动器");await Task.Delay(2000,token);continue;
                    }
                    if(!game.Alive){State("对局窗口已关闭");break;}
                    if(game.Minimized){
                        if(latest!=null){CancelCoach();DropFrame();inference.Ready(used,null,0);}
                        if(idle==DateTime.MinValue)idle=DateTime.UtcNow;
                        if(local!=null&&local.Host.Running&&(DateTime.UtcNow-idle).TotalSeconds>=30)local.Suspend();
                        State("游戏已最小化 · 暂停识别");await Task.Delay(1800,token);continue;
                    }
                    if(idle!=DateTime.MinValue&&local!=null)local.Forget();
                    idle=DateTime.MinValue;connected=true;
                    var map=regions;var snap=db;
                    if(latest==null)State("已连接"+game.Title+(local==null?" · 正在识别":" · 正在加载本机视觉"));
                    var frame=await Task.Run(async ()=>{
                        using(var bmp=await game.Take(token).ConfigureAwait(false))
                            return await LiveEngine.Process(bmp,game.Title,map,snap,vision,key,token,local).ConfigureAwait(false);
                    },token);
                    if(id!=runNumber)break;
                    if(!game.Alive)break;
                    if(map!=regions||db!=snap||game.Minimized)continue;
                    Accept(frame);
                    if(pref.Mode==1){
                        bool due=inference.Ready(used,autoText.IsChecked==true?advice:null,liveClock.ElapsedMilliseconds);
                        if(due&&!asking)AskLive();
                    }else if(autoText.IsChecked==true&&advice!=null&&advice.CanAsk&&!asking&&
                             (DateTime.Now-lastQuestion).TotalSeconds>=45&&Signature()!=lastSignature)AskLive();
                    if(overlayOnce&&overlay==null&&!closing){overlayOnce=false;ShowOverlay();}
                    if(!frame.Data.Draft&&vision!=null&&frame.Data.Mode!="OCR + 本机视觉"){vision=null;visionChoice.SelectedIndex=0;SyncControls();}
                    await Task.Delay(seconds*1000,token);continue;
                }catch(Exception ex){
                    if(id!=runNumber||token.IsCancellationRequested)break;
                    if(game!=null){bool gone=!game.Alive;game.Dispose();game=null;if(gone)break;}
                    if(latest!=null){CancelCoach();DropFrame();inference.Ready(used,null,0);}
                    State(ex is OperationCanceledException?"本次未收到新画面，正在重试":"等待重试  ·  "+ex.GetBaseException().Message,true);
                }
                await Task.Delay(3000,token);
            }
        }catch(OperationCanceledException){}catch(Exception ex){if(id==runNumber)State(ex.GetBaseException().Message,true);}
        finally{
            if(local!=null)local.Dispose();if(activeVision==local)activeVision=null;
            if(game!=null)game.Dispose();source.Dispose();
            if(id==runNumber&&!closing){
                stream=null;EndLive();State(connected?"对局已结束或连接中断，采集已停止":"无法建立采集，请检查游戏窗口。",true);
            }
        }
    }
    void Accept(ScanFrame frame){
        latest=frame;frameView.Source=frame.Image;frameHint.Visibility=Visibility.Collapsed;
        State(frame.Source+"   "+frame.Time.ToString("HH:mm:ss")+"   ·   "+frame.Width+"×"+frame.Height+"   ·   "+frame.Elapsed+" ms");
        Recompute(true);SyncControls();
    }
    Window detections;
    void ShowDetections(){
        if(latest==null)return;
        if(detections!=null)detections.Close();
        detections=new Window{Owner=this,Title="弈册 · 棋子识别详情",Background=ColorOf(Ink),Content=DetectionView(),Width=Math.Min(1180,SystemParameters.WorkArea.Width*.93),Height=Math.Min(765,SystemParameters.WorkArea.Height*.9),WindowStartupLocation=WindowStartupLocation.CenterOwner};
        detections.Closed+=(s,e)=>{detections=null;};detections.Show();
    }
    Border DetectionView(){
        var frozen=latest;var data=frozen.Data;var pic=frozen.Image;var catalog=db;
        var session=activeVision;
        bool live=stream!=null&&session!=null;
        bool teach=(live||frozen.Source=="导入图片"||frozen.Source.StartsWith("录像取帧"))&&data.Mode.StartsWith("YOLO")&&!data.Partial&&data.Locations.Length>0;
        PieceHit selectedHit=null;
        var info=Txt("点棋子或标签，再选名字。已激活羁绊和近期参战头像仅用于排序。",13,Grey);
        var list=SelectList(new string[0],-1,158);
        var remember=Toggle("下局也记住（只存特征）",false);
        var tags=new Dictionary<PieceHit,Border>();
        var layer=new Canvas{Width=pic.PixelWidth,Height=pic.PixelHeight,ClipToBounds=true};
        layer.Children.Add(new Image{Source=pic,Width=layer.Width,Height=layer.Height});
        double scale=layer.Height/810;
        foreach(var hit in data.Locations){
            string color=hit.Name==""?Gold:hit.Reserve?"#98C8FF":Mint;
            var tag=Txt(hit.Name==""?"?":hit.Name,Math.Max(10,13*scale),color,true);
            var box=new Border{Padding=new Thickness(4,0,4,0),Background=ColorOf(Ink),Child=tag,
                CornerRadius=new CornerRadius(3),BorderBrush=ColorOf(color),BorderThickness=new Thickness(1),
                ToolTip=(hit.Reserve?"备战席":"场上")+" · "+(hit.FromDetector?"YOLO":"血条补检")+(hit.Proof==""?"":" · "+hit.Proof)+(hit.Name==""?" · 证据不足":hit.Support!=""?" · 羁绊印证 "+hit.Support:" · 外观匹配")};
            tags[hit]=box;
            box.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
            if(teach){
                var mark=hit;
                box.Cursor=Cursors.Hand;
                MouseButtonEventHandler choose=(s,e)=>{
                    if(selectedHit!=null)tags[selectedHit].Background=ColorOf(Ink);
                    selectedHit=mark;
                    tags[mark].Background=ColorOf("#33567C");
                    var rules=TraitRules.For(catalog);
                    list.ItemsSource=catalog.Heroes.Where(x=>x.Cost>0).Select(x=>x.Name).Distinct()
                        .OrderByDescending(n=>!mark.Reserve&&data.BattleRoster.Contains(n))
                        .ThenByDescending(n=>!mark.Reserve&&CpuBoard.Support(catalog,rules,data,n)!="")
                        .ThenBy(n=>n).ToArray();
                    list.SelectedItem=mark.Name==""?null:mark.Name;
                    info.Text="已选 "+(mark.Reserve?"备战席":"场上")+" ("+mark.X+", "+mark.Y+")  ·  "+(mark.Name==""?"未确认":mark.Name);
                };
                box.MouseLeftButtonUp+=choose;
                var area=new Border{Width=58*scale,Height=82*scale,Background=Brushes.Transparent,Cursor=Cursors.Hand,ToolTip=box.ToolTip};
                Canvas.SetLeft(area,hit.X-29*scale);Canvas.SetTop(area,hit.Y-3*scale);
                area.MouseLeftButtonUp+=choose;layer.Children.Add(area);Panel.SetZIndex(box,1);
            }
            Canvas.SetLeft(box,hit.X-box.DesiredSize.Width/2);Canvas.SetTop(box,Math.Max(0,hit.Y-box.DesiredSize.Height-4*scale));layer.Children.Add(box);
        }
        var root=new DockPanel();
        var hint=Txt((frozen.Source.StartsWith("录像取帧")?frozen.Source:frozen.Time.ToString("HH:mm:ss"))+"   ·   定格预览    绿色为场上，蓝色为备战席，问号表示名字未确认。"+
            (data.Partial?"  交战或遮挡时暂停标名。":data.VisualCatalog>0?"  外观库覆盖 "+data.VisualCatalog+" 名英雄。":""),14,White,true,10);
        DockAt(root,hint,Dock.Top);
        if(teach){
            var save=Small(live?"记住本局外观":"确认本图名字",()=>{
                if(selectedHit==null||list.SelectedItem==null){info.Text="请先点一个标签并选择英雄。";return;}
                string name=(string)list.SelectedItem;
                if(db!=catalog||importing||activeVision!=session||(!live&&latest!=frozen)){info.Text="画面或资料已切换，请重新打开预览。";return;}
                if(live&&!session.Label(selectedHit,name,catalog)){info.Text="正在识别，请稍后重试。";return;}
                selectedHit.Name=selectedHit.Candidate=name;selectedHit.Support=selectedHit.Reserve?"":CpuBoard.Support(catalog,TraitRules.For(catalog),data,name);
                selectedHit.Proof="手动确认";
                var box=tags[selectedHit];string color=selectedHit.Reserve?"#98C8FF":Mint;
                box.Child=Txt(name,Math.Max(10,13*scale),color,true);box.BorderBrush=ColorOf(color);box.ToolTip="手动确认";
                box.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));Canvas.SetLeft(box,selectedHit.X-box.DesiredSize.Width/2);
                data.Board=data.Locations.Where(h=>!h.Reserve&&h.Name!="").Select(h=>h.Name).ToArray();
                data.Bench=data.Locations.Where(h=>h.Reserve&&h.Name!="").Select(h=>h.Name).ToArray();
                data.MatchedTraits=data.Locations.Count(h=>!h.Reserve&&h.Name!=""&&h.Support!="");
                data.Notice="已手动标名。场上 "+(data.BoardCount??0)+" 枚，已标出 "+data.Board.Length+" 枚。";
                info.Text="已确认 "+name+(live?"，后续采集会匹配这个外观。":"，仅用于本图。");
                if(remember.IsChecked==true){
                    try{PersonalBook.Save(catalog,name,selectedHit.Vector);info.Text="已保存 "+name+" 的特征，仅同一版本使用。";remember.IsChecked=false;}
                    catch(Exception ex){info.Text="已确认 "+name+"，跨局保存失败  "+ex.Message;}
                }
                if(latest==frozen){lineup.Clear();Recompute();}
            });
            DockAt(root,info,Dock.Bottom);
            DockAt(root,Row(list,save,remember),Dock.Bottom,5);
        }
        root.Children.Add(new Viewbox{Child=layer,Stretch=Stretch.Uniform});
        return Box(root,12);
    }
    async void Still(bool sample,bool reread){
        if(stream!=null||importing)return;
        var previous=latest;
        string file=null;
        if(!reread&&!sample){
            var picker=new OpenFileDialog{Filter="游戏截图|*.png;*.jpg;*.jpeg;*.bmp",Multiselect=false,Title="仅在内存分析一张图片"};
            if(picker.ShowDialog(this)!=true)return;file=picker.FileName;
        }
        if(reread&&previous==null)return;
        var snap=db;var map=regions;Settings vision;VisionSession local;
        if(!PrepareVision(sample||(reread&&previous.Source=="模拟测试"),out vision,out local))return;
        var key=vision==null?"":password.Password;
        var job=new CancellationTokenSource();stillJob=job;int id=++runNumber;importing=true;CancelCoach();SyncControls();State(Detector?"正在定位棋子并核对羁绊…":local==null?"正在读取画面…":"正在加载 Qwen3-VL 并识别三个分区…");
        try{
            bool trial=sample||(reread&&previous.Source=="模拟测试"),isCpu=Detector;
            var result=await Task.Run(async ()=>{
                using(var bmp=reread?LiveEngine.FromPreview(previous.Image):sample?HudReader.Sample(snap):LiveEngine.Import(file)){
                    if(sample&&local!=null)VisionSession.Trial(bmp,snap,isCpu);
                    return await LiveEngine.Process(bmp,reread?previous.Source:sample?"模拟测试":"导入图片",trial?new HudMap():map,snap,vision,key,job.Token,local).ConfigureAwait(false);
                }
            });
            if(id==runNumber)Accept(result);
        }catch(Exception ex){if(id==runNumber){DropFrame();State("读取失败 · "+ex.GetBaseException().Message,true);}}
        finally{if(local!=null)local.Dispose();if(activeVision==local)activeVision=null;if(stillJob==job)stillJob=null;job.Dispose();if(id==runNumber){importing=false;SyncControls();}}
    }
    Readout ReadFields(){
        var r=latest==null?new Readout{Mode="手动"}:latest.Data.Copy();
        var warnings=new List<string>();var values=edits.Select(x=>x.Text.Trim()).ToArray();
        if(values[0]!=""){r.Stage=Readout.ParseStage(values[0]);if(r.Stage=="")warnings.Add("阶段格式为 3-2");}
        if(values[1]!=""){r.Gold=Readout.Number(values[1],0,999);if(r.Gold==null)warnings.Add("检查金币");}
        if(values[2]!=""){var original=r.Level;r.Level=Readout.Number(values[2],1,11);if(r.Level!=original)r.Xp=r.NextXp=null;if(r.Level==null)warnings.Add("检查等级");}
        if(values[3]!=""){r.Hp=Readout.Number(values[3],0,250);if(r.Hp==null)warnings.Add("检查生命");}
        for(int i=4;i<8;i++)if(values[i]!=""){
            var entries=i==7?db.Gear:db.Heroes;
            var list=Readout.Names(entries,values[i],i==4?5:24);
            if(list.Length==0||list.Length<System.Text.RegularExpressions.Regex.Split(values[i],@"[\s、，,;/；|]+").Length)warnings.Add("有未匹配名称");
            if(i==4)r.Shop=list;if(i==5){r.Board=list;r.BoardCount=null;r.MatchedTraits=0;r.Notice="场上名单已手动修正。";}if(i==6){r.Bench=list;r.BenchCount=null;}if(i==7)r.Items=list;
        }
        if(values[8]!=""){
            bool invalid;r.TraitPanel=TraitRules.For(db).Manual(values[8],out invalid);r.ManualTraits=true;
            if(invalid)warnings.Add("检查羁绊名及激活人数");
        }
        editHint.Text=warnings.Count>0?string.Join(" · ",warnings.Distinct()):values.Any(x=>x!="")?"已应用手动修正，换局前请清空。":"";
        return r;
    }
    static StackPanel NoticeBlock(string label,string text,string accent){
        var p=new StackPanel();p.Children.Add(Txt(label,12,accent,true,2));p.Children.Add(Txt(text,14,White,false,9));return p;
    }
    static string TraitLabel(LiveAdvice a){
        return a.TraitText==""?"羁绊暂未确认":"激活  "+a.TraitText+"    ·    "+a.TraitSource;
    }
    void Recompute(bool newFrame=false){
        if(liveRoot==null||edits==null)return;
        var r=ReadFields();used=r;
        string prior=advice!=null&&advice.Goal!=null?advice.Goal.Id:"";advice=null;
        feedback.Children.Clear();var a=feedback.Children;
        var head=new DockPanel();DockAt(head,Pill(r.Mode,Mint,Dark),Dock.Right);head.Children.Add(Label("本轮识别",17,White,true));a.Add(head);
        var cells=new UniformGrid{Columns=4,Margin=new Thickness(0,11,0,9)};
        string[] names={"阶段","金币",r.Xp.HasValue?"等级 · "+r.Xp+"/"+r.NextXp+" 经验":"等级","生命"};string[] readings={r.Stage,r.Gold.ToString(),r.Level.ToString(),r.Hp.ToString()};
        for(int i=0;i<4;i++){
            var pair=new StackPanel();
            pair.Children.Add(Label(names[i],12,Grey));
            pair.Children.Add(Label(readings[i]==""?"—":readings[i],20,i==1?Gold:White,true));
            Spaced(cells,new Border{Child=pair,Background=ColorOf(Dark),CornerRadius=new CornerRadius(6),Padding=new Thickness(10,6,5,6)},6);
        }
        a.Add(cells);
        if(r.Notice!="")a.Add(Txt(r.Notice,12,Gold,false,6));
        if(r.BattleRoster.Length>0)a.Add(Txt("近期参战头像（不计入当前阵容）  "+string.Join("、",r.BattleRoster),13,"#98C8FF",false,6));
        if(!r.HasSignal()&&stream==null&&trackChoice.IsChecked!=true){
            a.Add(Txt(latest==null?"根据场上棋子与已激活羁绊匹配阵容。商店仅提示目标牌，备战席仅用于查缺。":"没有读到有效字段。请在左侧校准识别区，或手动补充。",14,Grey,false,20));
        }else{
            if(newFrame&&stream!=null&&!r.Partial&&(r.Board.Length>0||r.TraitPanel.Count>0)){
                recentPrep=r.Copy();recentAt=DateTime.UtcNow;prepVersion=db.Set+"/"+db.Patch;
            }
            var plan=LiveAdvice.Calculate(db,trackChoice.IsChecked==true?selected:null,DraftContext(r),stream==null?null:lineup,newFrame);advice=plan;
            if(r.Draft){
                a.Clear();a.Add(DraftPanel(plan,r,false));
                CancelCoach();if(overlay!=null)DrawOverlay();SyncControls();return;
            }
            if(plan.Goal!=null)a.Add(Txt(plan.Goal.Name+"    ·    前四 "+plan.Goal.Top4.ToString("0.##")+"%",17,White,true,6));
            if(plan.Action!=""){
                a.Add(NoticeBlock("这回合先做",plan.Action,Mint));
                a.Add(NoticeBlock("升级与搜牌",plan.Plan,Gold));
                a.Add(NoticeBlock("装备分配",plan.Equip,Gold));
            }
            if(r.BoardCount.HasValue||r.BenchCount.HasValue||r.Board.Length+r.Bench.Length>0)a.Add(Txt(r.UnitSummary(),13,White,false,5));
            a.Add(Txt(TraitLabel(plan),14,plan.TraitText==""?Grey:Mint,true,7));
            if(plan.Goal==null)a.Add(Txt("等待场上信息",16,Gold,true,3));
            a.Add(Txt(plan.Why,13,plan.Held?Gold:Grey,false,8));
            if(r.Items.Length>0)a.Add(Txt("装备栏  "+LiveAdvice.NameList(r.Items),13,White,false,4));
            if(r.Worn.Length>0)a.Add(Txt("已穿戴  "+LiveAdvice.NameList(r.Worn),12,Grey,false,4));
            if(r.Shop.Length>0)a.Add(Txt("商店   ·   仅高亮目标牌",12,Grey,false,4));
            var shop=new WrapPanel();
            foreach(string s in r.Shop){
                var chip=Row(Tile(Formations.Hero(db,s),s,28),Label("  "+s,12,plan.Hits.Contains(s)?Mint:White,true));
                Spaced(shop,chip,10,4);
            }
            a.Add(shop);
            if(plan.Goal!=null&&!plan.Held)a.Add(NoticeBlock("商店",plan.Focus,Gold));
            a.Add(NoticeBlock("经济",plan.Economy,Gold));
            if(plan.Goal!=null&&!plan.Held){
                if(plan.Position!="")a.Add(NoticeBlock("站位",plan.Position,Gold));
                if(plan.Alternate!="")a.Add(Txt(plan.Alternate,12,Grey,false,10));
            }
        }
        if(prior!=""&&(advice==null||!advice.CanAsk||prior!=advice.Goal.Id))CancelCoach();
        else if(!asking&&advice!=null&&advice.CanAsk&&lastSignature!=""&&Signature()!=lastSignature&&
                aiText.Text.Contains(" 的解读")&&!aiText.Text.Contains("局面已更新"))
            aiText.Text=aiText.Text.Replace(" 的解读"," 的解读（局面已更新）");
        if(overlay!=null)DrawOverlay();SyncControls();
    }
    string Signature(){return used.Summary()+"|"+used.Xp+"|"+advice.TraitText+"|"+used.UnitSummary()+"|"+string.Join(",",used.Items)+"|"+string.Join(",",used.Worn)+"|"+advice.Goal.Id;}
    async void AskLive(){
        if(asking||advice==null||!advice.CanAsk||pref.Mode==0)return;
        var now=DateTime.Now;lastQuestion=now;lastSignature=Signature();
        int seq=++askVersion;var job=coachJob=new CancellationTokenSource();
        if(pref.Mode==1)inference.Sent(used,advice,liveClock.ElapsedMilliseconds);
        var cfg=pref;string token=password.Password;
        string text=LiveAdvice.Question(db,used,advice),tag=(latest==null?now:latest.Time).ToString("HH:mm:ss");
        asking=true;aiText.Text="正在解读 "+tag+" 的数据…";SyncControls();
        try{
            var result=await Task.Run(()=>cfg.Mode==1?Coach.Dsh(text,job.Token,45000):Coach.Model(cfg,token,text));
            if(seq==askVersion)aiText.Text=tag+(advice!=null&&advice.CanAsk&&Signature()==lastSignature?" 的解读":" 的解读（局面已更新）")+"  ·  "+LiveAdvice.CheckAnswer(result);
        }catch(Exception ex){if(seq==askVersion){autoText.IsChecked=false;aiText.Text="本轮请求失败  "+ex.GetBaseException().Message;}}
        finally{if(coachJob==job)coachJob=null;job.Dispose();asking=false;if(!closing){SyncControls();if(overlay!=null)DrawOverlay();}}
    }
    void ShowOverlay(){
        if(overlay!=null){overlay.Activate();return;}
        overlayOnce=false;
        overlayBody=new StackPanel();var root=new DockPanel();
        var stop=Small("停止并清空",()=>EndLive());
        var head=new DockPanel();DockAt(head,stop,Dock.Right);head.Children.Add(Label("弈册  /  本轮教学",15,Mint,true));DockAt(root,head,Dock.Top,8);
        root.Children.Add(Scroll(overlayBody));
        overlay=new Window{Title="弈册  ·  动态教学",Width=360,Height=395,MinWidth=285,MinHeight=160,ShowActivated=false,Topmost=true,FontFamily=FontFamily,Background=ColorOf(PanelBg),Content=Box(root,12)};
        overlay.Closed+=(s,e)=>{overlay=null;overlayBody=null;};DrawOverlay();overlay.Show();
    }
    void DrawOverlay(){
        var a=overlayBody.Children;a.Clear();a.Add(Txt(liveMessage,12,Grey,false,5));
        if(recordJob!=null)a.Add(Row(Small("标记录像",MarkRecording),Small("停止录像",StopRecording)));
        if(used!=null&&used.Draft&&advice!=null){a.Add(DraftPanel(advice,used,true));return;}
        if(advice!=null&&advice.CanAsk&&advice.Action!=""){
            a.Add(Txt(advice.Goal.Name,16,Mint,true,5));
            a.Add(Txt(advice.Action,14,White,true,6));
            a.Add(Txt(advice.Plan,13,Gold,true,6));
            a.Add(Txt(advice.Equip,13,White,false,6));
            a.Add(Txt(advice.Position,12,Grey,false,6));
        }
        if(used!=null){
            a.Add(Txt(used.Summary(),13,White,true,5));
            if(used.BoardCount.HasValue||used.BenchCount.HasValue||used.Board.Length+used.Bench.Length>0)a.Add(Txt(used.UnitSummary(),12,Grey,false,4));
            if(used.BattleRoster.Length>0)a.Add(Txt("近期参战头像（不计入当前阵容）  "+string.Join("、",used.BattleRoster),12,"#98C8FF",false,4));
            if(used.Items.Length>0)a.Add(Txt("装备  "+LiveAdvice.NameList(used.Items),12,Grey,false,4));
            if(used.Worn.Length>0)a.Add(Txt("已穿戴  "+LiveAdvice.NameList(used.Worn),12,Grey,false,4));
            if(used.Notice!="")a.Add(Txt(used.Notice,12,Gold,false,6));
        }
        if(editHint.Text!="")a.Add(Txt(editHint.Text,12,Gold,false,5));
        if(advice!=null){
            a.Add(Txt(TraitLabel(advice),13,Mint,true,5));
            if(advice.Goal!=null&&advice.Action=="")a.Add(Txt(advice.Goal.Name,16,White,true,4));
            a.Add(Txt(advice.Why,12,advice.Held?Gold:Grey,false,5));
            if(advice.CanAsk)a.Add(Txt(advice.Focus,14,Gold,true,7));
            a.Add(Txt(advice.Economy,13,White,false,6));
        }else a.Add(Txt("等待可识别的画面。",13,Grey));
        if(aiText.Text!="")a.Add(Txt(aiText.Text,13,Mint));
    }
}
