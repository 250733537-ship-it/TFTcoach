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
    static readonly int[] Intervals={1,2,3,5,10,20};
    ComboBox liveType,liveRate,visionChoice,readingRate;
    Button captureSummary;
    CheckBox trackChoice,autoText;
    CheckBox learnToggle;
    Button manageLearned;
    TextBlock learningStatus;
    FrameworkElement learningRow;
    int autoSamples;
    string learnedMessage="";
    string learningVersion="";
    void ManageLooks(){
        if(stream!=null||importing)return;
        var snapshot=db;
        var root=new StackPanel{Margin=new Thickness(18)};
        var win=new Window{Owner=this,Title="弈册 · 自动学习的外观",Content=root,Width=475,SizeToContent=SizeToContent.Height,
            FontFamily=FontFamily,Background=ColorOf(Ink),Foreground=ColorOf(White),ResizeMode=ResizeMode.NoResize,
            WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var info=Txt("",15,Mint,true,8);
        root.Children.Add(info);
        root.Children.Add(Txt("同赛季且英雄编号和头像一致时复用。备战时可右键没认出的棋子，保持详情约 3 秒。发现错名可单独忘记，不影响手动标名。",13,Grey,false,12));
        var list=SelectList(new string[0],-1,176);
        var forget=Small("忘记选中英雄",()=>{});
        var all=Small("清空自动学习",()=>{});
        var status=Txt("",13,Gold);
        Action refresh=()=>{
            var book=new AutoLooks(snapshot);
            var names=book.Names;
            info.Text="S"+snapshot.Set+" · 已学 "+names.Length+" 名英雄，共 "+book.Count+" 个外观";
            list.ItemsSource=names;list.SelectedIndex=names.Length==0?-1:0;
            list.IsEnabled=forget.IsEnabled=all.IsEnabled=names.Length>0;
            autoSamples=book.Count;learnedMessage="";
        };
        Action<string> remove=name=>{
            if(db!=snapshot||stream!=null){win.Close();return;}
            var prompt=name==null?"清空全部自动学习的外观？":"忘记自动学到的「"+name+"」外观？";
            if(MessageBox.Show(win,prompt,"弈册",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            try{AutoLooks.Forget(snapshot,name);refresh();status.Text="已清除，手动标名和内置样本保留。";}
            catch(Exception ex){status.Text=ex.GetBaseException().Message;}
        };
        forget.Click+=(s,e)=>{if(list.SelectedItem!=null)remove((string)list.SelectedItem);};
        all.Click+=(s,e)=>remove(null);
        root.Children.Add(Row(list,forget,all));root.Children.Add(status);
        refresh();win.ShowDialog();SyncControls();
    }
    CheckBox fastToggle;
    TextBlock fastNote,riotNote;
    JevLive fastReview;
    long nextProbe;
    bool probing;
    void ApplyJevProfile(){
        bool ready=jevSettings.External||JevClient.Present;
        fastToggle.IsEnabled=ready;fastToggle.IsChecked=ready;
        RefreshJev();
    }
    void RefreshJev(){
        fastReview.Reset();resultKey=resultText=brief="";PublishJev();
        fastNote.Visibility=fastToggle.IsChecked==true?Visibility.Visible:Visibility.Collapsed;
        if(fastToggle.IsChecked==true){
            if(stream==null)fastNote.Text="Jev · 采集后比较本轮操作和三项海克斯";
            else{
                fastReview.Start(jevSettings,db);
                if(latest!=null&&used!=null)fastReview.Observe(jevSettings,db,DraftContext(used),advice);
            }
        }
        if(overlay!=null)DrawOverlay();
    }
    async void ProbeGame(int id,string title){
        if(probing||liveClock.ElapsedMilliseconds<nextProbe)return;
        probing=true;nextProbe=liveClock.ElapsedMilliseconds+25000;
        try{
            var result=await Task.Run(()=>RiotLocal.Check(title));
            if(id==runNumber&&!closing)riotNote.Text="Riot · "+result+"  画面识别独立运行。";
        }catch(Exception){
            if(id==runNumber&&!closing)riotNote.Text="Riot · 检测失败，画面识别独立运行。";
        }finally{probing=false;}
    }
    VisionSession activeVision;
    bool BuiltIn { get{return visionChoice.SelectedIndex==1||visionChoice.SelectedIndex==2;} }
    bool Detector { get{return visionChoice.SelectedIndex==4;} }
    LiveTurn inference=new LiveTurn();
    readonly System.Diagnostics.Stopwatch liveClock=System.Diagnostics.Stopwatch.StartNew();
    CancellationTokenSource coachJob;
    void CancelCoach(){askVersion++;if(coachJob!=null){coachJob.Cancel();inference.Cancel();}aiText.Text="";MarkAI();}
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
    readonly AugmentMemory matchPicks=new AugmentMemory();
    readonly CoachPace pace=new CoachPace();
    CoachView mainGuide,miniGuide;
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
        CreateCapturePreferences();
        liveRun=Btn("开始采集",()=>{if(stream==null)BeginLive();else EndLive();},true);
        liveRun.ToolTip="开始或停止实时教学。录像可单独开启。";
        liveSnap=Btn("导入图片",()=>Still(false,false));
        liveSample=Btn("模拟测试",()=>{Go(5);Still(true,false);});
        liveSample.ToolTip="YOLO 模拟图含 4 个场上和 2 个备战席标记，无英雄外观。选择 Qwen3-VL 时会启动本机模型，测试结束后立即卸载。";
        liveClear=Btn("清除",()=>EndLive());
        var compare=Small("海克斯",()=>CompareAugments(advice==null?null:advice.Goal,DraftContext(used)));
        compare.ToolTip="按本轮阵容手动比较三个选项";
        DockAt(toolbar,RecordingBar(),Dock.Right);
        toolbar.Children.Add(Row(liveRun,Btn("教学小窗",ShowOverlay),liveSnap,liveClear));
        DockAt(liveRoot,toolbar,Dock.Top,10);
        trackChoice=Toggle("锁定榜单阵容",false);
        trackChoice.ToolTip="开启后固定跟踪榜单里选中的阵容，关闭后按本局情况自动推荐。";
        trackChoice.Click+=(s,e)=>{lineup.Clear();pace.Clear();Recompute();};
        var detailRow=new DockPanel();
        captureSummary=IconButton("",SlidersIcon,()=>OpenSettings(SettingTab.Teaching));
        captureSummary.Height=31;captureSummary.Padding=new Thickness(8,0,8,0);
        captureSummary.Background=ColorOf(PanelBg);captureSummary.Foreground=ColorOf(Grey);
        DockAt(detailRow,captureSummary,Dock.Left);
        liveDetail=Txt("",13,Grey);
        DockAt(liveRoot,detailRow,Dock.Top,11);
        DockAt(liveRoot,recordNote,Dock.Top,9);
        var left=new StackPanel();var settings=new StackPanel();
        var h=new DockPanel();
        calibrate=Small("校准识别区",()=>Calibrate());DockAt(h,calibrate,Dock.Right);
        liveState=Label("未采集",14,Mint,true);liveState.VerticalAlignment=VerticalAlignment.Center;h.Children.Add(liveState);
        Spaced(left,h,0,8);
        riotNote=Txt("Riot · 进入对局后自动检查，Jev 可独立运行",12,Grey,false,7);
        var stage=new Grid{Height=174,Background=ColorOf("#0A1323")};
        frameView=new Image{Stretch=Stretch.Uniform};
        frameView.Cursor=Cursors.Hand;frameView.ToolTip="点击查看这次识别的血条位置和名字";
        frameView.MouseLeftButtonUp+=(s,e)=>ShowDetections();
        frameHint=Txt("进入对局后，点击「开始采集」\n也可导入截图，或在设置中运行模拟测试。",14,Grey);
        frameHint.TextAlignment=TextAlignment.Center;frameHint.VerticalAlignment=VerticalAlignment.Center;
        stage.Children.Add(frameView);stage.Children.Add(frameHint);Spaced(left,stage,0,9);
        MakeEvidence(left,settings,compare);
        learnToggle=Toggle("自动学习棋子",pref.AutoLearn);
        learnToggle.ToolTip="核对购买、扣款和新增棋子。也可在备战时右键棋子，保留详情约 3 秒。只存本机特征，不保存图片。关闭后仍可使用已存外观。";
        learnToggle.Click+=(s,e)=>{
            bool old=pref.AutoLearn;
            try{pref.AutoLearn=learnToggle.IsChecked==true;pref.Save();}
            catch(Exception ex){pref.AutoLearn=old;learnToggle.IsChecked=old;UpdateLabel("设置保存失败 · "+ex.GetBaseException().Message);}
            SyncControls();
        };
        manageLearned=Small("管理记忆",ManageLooks);
        learningStatus=Txt("",12,Grey);learningStatus.VerticalAlignment=VerticalAlignment.Center;
        var learnBar=new DockPanel();
        DockAt(learnBar,learnToggle,Dock.Left);DockAt(learnBar,manageLearned,Dock.Right);learnBar.Children.Add(learningStatus);
        learningRow=learnBar;
        var manual=new DockPanel();
        var erase=Small("取消修正",()=>{foreach(var f in edits)f.Clear();Recompute();});DockAt(manual,erase,Dock.Right);
        manual.Children.Add(Label("手动补充或修正",15,White,true));Spaced(settings,manual,0,5);
        settings.Children.Add(Txt("非空字段会持续覆盖识别结果。多个名称用空格分隔。",12,Grey,false,5));
        edits=Enumerable.Range(0,9).Select(i=>new TextBox{MaxLength=i<4?6:190}).ToArray();
        var numeric=new UniformGrid{Columns=4};var extra=new UniformGrid{Columns=2};
        var labels=new[]{"阶段  3-2","金币","等级","生命","商店","场上棋子","备战席","装备栏 / 散件","已激活羁绊  ·  例  3海之歌  2主宰"};
        for(int i=0;i<8;i++){
            (i<4?numeric:extra).Children.Add(FieldBox(labels[i],edits[i]));
            edits[i].TextChanged+=(s,e)=>{if(s==edits[5]||s==edits[7])lineup.Clear();pace.Clear();Recompute();};
        }
        settings.Children.Add(numeric);settings.Children.Add(extra);
        settings.Children.Add(FieldBox(labels[8],edits[8]));
        edits[8].TextChanged+=(s,e)=>{lineup.Clear();pace.Clear();Recompute();};
        editHint=Txt("",12,Gold);Spaced(left,editHint,0,3);
        left.Children.Add(settings);
        forgetLooks=Small("清除手动标名",()=>{
            if(stream!=null||importing||MessageBox.Show(this,"清除你手动保存的棋子外观？自动学习和内置样本会保留。","弈册",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            try{PersonalBook.Clear();SyncControls();UpdateLabel("已清除手动标名");}
            catch(Exception ex){UpdateLabel("清除失败  "+ex.Message);}
        });
        forgetLooks.HorizontalAlignment=HorizontalAlignment.Left;

        var right=new StackPanel();
        fastToggle=Toggle("Jev 实时决策",false);
        fastToggle.ToolTip="比较本轮运营、留牌和装备顺序。三张海克斯读全后自动对照。只在本机运行，商店刷新不触发推演。";
        fastNote=Txt("",13,Mint,false,9);
        fastReview=new JevLive((profile,query)=>jev.Run(profile,query,true),text=>{
            if(closing||stream==null||fastToggle.IsChecked!=true||fastNote.Text==text)return;
            fastNote.Text=text;
            ShowJev(text);
        });
        fastToggle.Click+=(s,e)=>RefreshJev();
        ApplyJevProfile();
        mainGuide=new CoachView(this,false);
        right.Children.Add(mainGuide.Root);
        liveAsk=Btn("AI 解读本轮",()=>{ToggleDetails(true,2);AskLive();});
        aiNote=Txt("",12,Muted,false,7);
        aiText=Txt("",13,White);
        autoText=Toggle("DSH 实时推演",pref.Mode==1&&Coach.DshPath()!=""&&!preview);
        autoText.ToolTip="连续两帧方向稳定，且局面有变化后才发送文字。DSH 最短间隔 20 秒，可能联网计费。停止采集会终止推演。";
        autoText.Click+=(s,e)=>{if(autoText.IsChecked!=true)CancelCoach();SyncControls();};
        DockAt(detailRow,Row(trackChoice,fastToggle,autoText,liveAsk),Dock.Right);
        detailRow.Children.Add(new Border());
        MakeDetails(right);
        guideScroll=Scroll(right);
        guideScroll.SizeChanged+=(s,e)=>{
            mainGuide.FitHeight(e.NewSize.Height);
            stage.Height=e.NewSize.Height<407?110:174;
        };
        liveRoot.Children.Add(Split(Box(Scroll(left),14),Box(guideScroll,15),.71));
        SyncControls();Recompute();
    }
    void LivePage(){
        if(liveRoot==null)BuildLive();
        host.Content=liveRoot;SyncControls();Recompute();
    }
    void SyncControls(){
        if(liveRoot==null)return;
        bool active=stream!=null;
        learnToggle.IsEnabled=Detector&&!active&&!importing;
        manageLearned.IsEnabled=!active&&!importing;

        string release=db.Set+"/"+db.CN+"/"+db.Patch;
        if(learningVersion!=release){
            learningVersion=release;autoSamples=new AutoLooks(db).Count;learnedMessage="";
        }
        learningStatus.Text=(active&&learnedMessage!=""?learnedMessage+" · ":"")+
            "已存 "+autoSamples+" 个外观"+(learnToggle.IsChecked==true?"":" · 暂停新增");
        learningStatus.Foreground=ColorOf(active&&learnedMessage!=""?Mint:Grey);
        liveRun.Content=active?"停止采集":"开始采集";liveRun.IsEnabled=!importing;
        liveRun.Background=ColorOf(active?"#FFAC91":Mint);
        liveSnap.IsEnabled=liveSample.IsEnabled=liveRate.IsEnabled=visionChoice.IsEnabled=!active&&!importing;
        liveType.IsEnabled=!active&&!importing&&recordJob==null;
        reviewVideo.IsEnabled=!active&&!importing&&recordJob==null;
        if(reviewFromAnalysis!=null)reviewFromAnalysis.IsEnabled=reviewVideo.IsEnabled;
        if(recordJob==null)recordStart.IsEnabled=!importing;
        calibrate.IsEnabled=latest!=null&&!importing;
        forgetLooks.Visibility=!active&&PersonalBook.Exists?Visibility.Visible:Visibility.Collapsed;
        forgetLooks.IsEnabled=!importing;
        UpdateActivity();
        CaptureDescription();
        liveDetail.Text=Detector?"已选择 YOLO，测试血条定位和棋盘识别。":BuiltIn?(VisionHost.Installed?"按场上棋子、羁绊、海克斯和装备选阵。":"缺少本机模型，请检查 vision 文件夹。"):
            visionChoice.SelectedIndex==3?"图片将发给所配置的本机接口。":"读取羁绊栏和商店，场上名字可手动补充。";
        autoText.Content=pref.Mode==1?"DSH 实时推演":"自动解读（≥45 秒）";
        autoText.IsEnabled=pref.Mode!=0;
        liveAsk.IsEnabled=pref.Mode!=0&&!asking&&advice!=null&&advice.CanAsk;
        liveAsk.Content=asking?"分析中…":pref.Mode==1?"推演本轮":"AI 解读本轮";
        aiNote.Text=pref.Mode==0?"当前使用本地分析。可在「设置 → 模型连接」选 DSH 或模型接口。":autoText.IsChecked==true&&pref.Mode==1?"开始采集后，局面稳定两帧再推演，至少间隔 20 秒。只发文字，可能联网计费。":autoText.IsChecked==true?"仅发送变化后的局面文字，可能联网计费。失败后暂停。":"仅手动发送文字，可能联网计费。";
    }
    void State(string message,bool error=false){
        if(liveState!=null&&liveMessage!=message){
            liveState.Text=message;liveState.ToolTip=message;liveState.Foreground=ColorOf(error?Gold:Mint);
        }
        liveMessage=message;
    }
    void DropFrame(){
        recentPrep=null;pace.Clear();
        if(detections!=null)detections.Close();
        latest=null;frameView.Source=null;frameHint.Visibility=Visibility.Visible;calibrate.IsEnabled=false;
        Recompute();
    }
    void EndLive(){
        runNumber++;askVersion++;lineup.Clear();pace.Clear();matchPicks.Clear();if(pickWindow!=null)pickWindow.Close();inference=new LiveTurn();
        var cancel=stream;stream=null;if(cancel!=null)cancel.Cancel();
        if(stillJob!=null){stillJob.Cancel();stillJob=null;}
        if(activeVision!=null){activeVision.Dispose();activeVision=null;}
        if(overlay!=null)overlay.Close();
        if(liveRoot==null)return;
        RefreshJev();riotNote.Text="Riot · 下次采集时自动检查，上次结果见「设置 → 接口与隐私」";
        importing=false;CancelCoach();if(pref.Mode!=1)autoText.IsChecked=false;lastSignature="";lastQuestion=DateTime.MinValue;
        foreach(var f in edits)f.Clear();DropFrame();
        ToggleDetails(false);offline.Content=null;reviewKey="";
        detailText.Text=positionText.Text=shopText.Text="";
        State("已停止 · 已清空预览与本轮数据");SyncControls();UpdateLabel();
    }
    void BeginLive(){
        if(stream!=null||importing)return;
        Settings vision;VisionSession local;
        if(!PrepareVision(false,out vision,out local))return;
        learnedMessage="";
        if(Detector&&local!=null&&learnToggle.IsChecked==true)local.EnableLearning();
        lineup.Clear();DropFrame();CancelCoach();inference=new LiveTurn();
        var source=new CancellationTokenSource();stream=source;int id=++runNumber;
        RefreshJev();nextProbe=0;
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
                        if(latest!=null){lineup.Clear();CancelCoach();DropFrame();inference.Ready(used,null,0);}
                        if(idle==DateTime.MinValue)idle=DateTime.UtcNow;
                        if(local!=null&&local.Host.Running&&(DateTime.UtcNow-idle).TotalSeconds>=30)local.Suspend();
                        State("游戏已最小化 · 暂停识别");await Task.Delay(1800,token);continue;
                    }
                    if(idle!=DateTime.MinValue&&local!=null)local.Forget();
                    idle=DateTime.MinValue;connected=true;
                    long started=liveClock.ElapsedMilliseconds;
                    ProbeGame(id,game.Title);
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
                    if(!frame.Data.Draft&&vision!=null&&frame.Data.Mode!="OCR + 本机视觉"){vision=null;SelectVisionForSession(0);SyncControls();}
                    await Task.Delay(JevLive.Delay(seconds,liveClock.ElapsedMilliseconds-started),token);continue;
                }catch(Exception ex){
                    if(id!=runNumber||token.IsCancellationRequested)break;
                    if(game!=null){bool gone=!game.Alive;game.Dispose();game=null;if(gone)break;}
                    if(local!=null)local.Forget();
                    lineup.Clear();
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
        // Imported and deliberately infrequent captures have no timely next frame.
        if(stream==null||Intervals[liveRate.SelectedIndex]>6)frame.Data.Verifying=false;
        if(stream!=null&&Detector&&frame.Data.Mode.StartsWith("YOLO")){
            autoSamples=frame.Data.AutoCount;learnedMessage=frame.Data.AutoNote;
        }
        if(stream!=null&&fastToggle.IsChecked==true&&!jevSettings.External)jev.KeepWarm();
        latest=frame;frameView.Source=frame.Image;frameHint.Visibility=Visibility.Collapsed;
        if(stream!=null){
            matchPicks.Observe(db,frame.Data,liveClock.ElapsedMilliseconds);
            if(matchPicks.Confirming)frame.Data.Verifying=true;
        }
        State((stream!=null?"采集中":"单帧预览")+"   ·   "+frame.Width+" × "+frame.Height);
        liveState.ToolTip=frame.Source+"   "+frame.Time.ToString("HH:mm:ss")+"   ·   "+frame.Elapsed+" ms";
        Recompute(true);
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
            var tag=Txt(hit.Name==""?"?":hit.Name+(hit.Stars>1?" "+hit.Stars+"★":""),Math.Max(10,13*scale),color,true);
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
                if(selectedHit.Vector==null){info.Text="外观被遮挡，请换一帧清晰画面再标名。";return;}
                string name=(string)list.SelectedItem;
                if(db!=catalog||importing||activeVision!=session||(!live&&latest!=frozen)){info.Text="画面或资料已切换，请重新打开预览。";return;}
                if(live&&!session.Label(selectedHit,name,catalog)){info.Text="正在识别，请稍后重试。";return;}
                selectedHit.Name=selectedHit.Candidate=name;selectedHit.Support=selectedHit.Reserve?"":CpuBoard.Support(catalog,TraitRules.For(catalog),data,name);
                selectedHit.Proof="手动确认";selectedHit.Stars=0;selectedHit.Worn=new string[0];
                var box=tags[selectedHit];string color=selectedHit.Reserve?"#98C8FF":Mint;
                box.Child=Txt(name,Math.Max(10,13*scale),color,true);box.BorderBrush=ColorOf(color);box.ToolTip="手动确认";
                box.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));Canvas.SetLeft(box,selectedHit.X-box.DesiredSize.Width/2);
                data.Board=data.Locations.Where(h=>!h.Reserve&&h.Name!="").Select(h=>h.Name).ToArray();
                data.Bench=data.Locations.Where(h=>h.Reserve&&h.Name!="").Select(h=>h.Name).ToArray();
                data.MatchedTraits=data.Locations.Count(h=>!h.Reserve&&h.Name!=""&&h.Support!="");
                data.Verifying=false;data.BoardEvent="";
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
        matchPicks.Validate(db);r.Chosen=matchPicks.Names;
        var warnings=new List<string>();var values=edits.Select(x=>x.Text.Trim()).ToArray();
        if(values[0]!=""){r.Stage=Readout.ParseStage(values[0]);if(r.Stage=="")warnings.Add("阶段格式为 3-2");}
        if(values[1]!=""){r.Gold=Readout.Number(values[1],0,999);if(r.Gold==null)warnings.Add("检查金币");}
        if(values[2]!=""){var original=r.Level;r.Level=Readout.Number(values[2],1,11);if(r.Level!=original)r.Xp=r.NextXp=null;if(r.Level==null)warnings.Add("检查等级");}
        if(values[3]!=""){r.Hp=Readout.Number(values[3],0,250);if(r.Hp==null)warnings.Add("检查生命");}
        for(int i=4;i<8;i++)if(values[i]!=""){
            var entries=i==7?db.Gear:db.Heroes;
            var list=Readout.Names(entries,values[i],i==4?5:24);
            if(list.Length==0||list.Length<System.Text.RegularExpressions.Regex.Split(values[i],@"[\s、，,;/；|]+").Length)warnings.Add("有未匹配名称");
            if(i==4)r.Shop=list;
            if(i==5){r.Board=list;r.BoardCount=null;r.MatchedTraits=0;r.Verifying=false;r.BoardEvent="";r.Notice="场上名单已手动修正。";}
            if(i==6){r.Bench=list;r.BenchCount=null;r.BoardEvent="";}
            if(i==7)r.Items=list;
        }
        if(values[8]!=""){
            bool invalid;r.TraitPanel=TraitRules.For(db).Manual(values[8],out invalid);r.ManualTraits=true;r.Verifying=false;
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
    string VisibleRoster(Readout r){
        if((r.Partial||r.Verifying)&&Recent()&&recentPrep.Board.Length>0){
            return "最近备战 "+recentPrep.Stage+" · "+recentPrep.FieldNames()+
                (r.InCombat?"  ·  交战中":r.Verifying?"  ·  正在核对变化":"  ·  当前画面不完整");
        }
        return r.UnitSummary();
    }
    void Recompute(bool newFrame=false){
        if(liveRoot==null||edits==null)return;
        var r=ReadFields();used=r;
        string prior=advice!=null&&advice.Goal!=null?advice.Goal.Id:"";advice=null;
        if(newFrame&&stream!=null&&!r.Partial&&!r.Verifying&&!r.Draft&&(r.Board.Length>0||r.TraitPanel.Count>0)){
            recentPrep=r.Copy();recentAt=DateTime.UtcNow;prepVersion=db.Set+"/"+db.Patch;
        }
        var context=DraftContext(r);
        bool pinned=trackChoice.IsChecked==true&&selected!=null;
        advice=LiveAdvice.Calculate(db,pinned?selected:null,context,stream==null?null:lineup,newFrame);
        Present(r,pinned);
        if(stream!=null&&fastToggle.IsChecked==true)fastReview.Observe(jevSettings,db,latest==null?null:context,advice);
        if(prior!=""&&(advice==null||!advice.CanAsk||prior!=advice.Goal.Id))CancelCoach();
        else if(!asking&&advice!=null&&advice.CanAsk&&lastSignature!=""&&Signature()!=lastSignature&&
                aiText.Text.Contains(" 的解读")&&!aiText.Text.Contains("局面已更新"))
            {aiText.Text=aiText.Text.Replace(" 的解读"," 的解读（局面已更新）");MarkAI();}
        if(overlay!=null)DrawOverlay();SyncControls();
    }
    string Signature(){return used.Summary()+"|"+used.Xp+"|"+advice.TraitText+"|"+used.UnitSummary()+"|"+string.Join(",",used.Items)+"|"+string.Join(",",used.Worn)+"|"+string.Join(",",used.Chosen)+"|"+advice.Goal.Id;}
    async void AskLive(){
        if(asking||advice==null||!advice.CanAsk||pref.Mode==0)return;
        var now=DateTime.Now;lastQuestion=now;lastSignature=Signature();
        int seq=++askVersion;var job=coachJob=new CancellationTokenSource();
        if(pref.Mode==1)inference.Sent(used,advice,liveClock.ElapsedMilliseconds);
        var cfg=pref;string token=password.Password;
        string text=LiveAdvice.Question(db,used,advice),tag=(latest==null?now:latest.Time).ToString("HH:mm:ss");
        asking=true;aiText.Text="正在解读 "+tag+" 的数据…";MarkAI();SyncControls();
        try{
            var result=await Task.Run(()=>cfg.Mode==1?Coach.Dsh(text,job.Token,45000):Coach.Model(cfg,token,text));
            if(seq==askVersion)aiText.Text=tag+(advice!=null&&advice.CanAsk&&Signature()==lastSignature?" 的解读":" 的解读（局面已更新）")+"  ·  "+LiveAdvice.CheckAnswer(result);
        }catch(Exception ex){if(seq==askVersion){autoText.IsChecked=false;aiText.Text="本轮请求失败  "+ex.GetBaseException().Message;}}
        finally{if(coachJob==job)coachJob=null;job.Dispose();asking=false;if(!closing){MarkAI();SyncControls();if(overlay!=null)DrawOverlay();}}
    }
}
