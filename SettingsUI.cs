using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

partial class Desk {
    // Persist preferences independently so a change to the reading pace
    // cannot apply an unfinished endpoint, restart capture or stop recording.
    enum SettingTab { Teaching, Recording, Models, Updates, Privacy }
    static readonly string[] sectionNames={"教学与识别","对局录像","模型连接","数据与更新","接口与隐私"};
    static readonly string[] pageNames={"阵容榜单","英雄与装备","英雄与装备","分析与复盘","设置","实时教学"};
    SettingTab tab;
    DockPanel settingsRoot;
    Button[] settingsTabs;
    Button settingsBack,saveModel;
    FrameworkElement[] settingsPanels;
    ScrollViewer settingsContent;
    TextBlock settingsTitle,dataSummary,lockNote,modelLock;
    static readonly int[] ReadingTimes={3,5,8};
    static readonly string[] SourceNames={"自动匹配游戏窗口","云顶独立客户端","英雄联盟对局"};
    static readonly string[] VisualModes={"仅 Windows OCR","Qwen3-VL 2B  ·  15 秒","Qwen3-VL 2B  ·  30 秒","自定义本机视觉接口","YOLOv8  ·  CPU 低占用"};
    static readonly string[] VisualLabels={"Windows OCR","Qwen3-VL","Qwen3-VL","本机视觉接口","YOLOv8 CPU"};
    bool restoring;
    static int DefaultVision(){return YoloCpu.Installed?4:VisionHost.Installed?1:0;}
    void OpenSettings(SettingTab target){
        tab=target;
        if(page!=4)Go(4);else SelectSection(target);
    }
    void SettingsPage(){
        if(liveRoot==null)BuildLive();
        if(settingsRoot==null){
            settingsRoot=new DockPanel();
            var side=new DockPanel();
            var list=new StackPanel();
            var sideTitle=Label("设置",21,White,true);
            list.Children.Add(sideTitle);
            sideTitle.Margin=new Thickness(13,4,0,16);
            var icons=new[]{SlidersIcon,VideoIcon,LinkIcon,SyncIcon,ShieldIcon};
            settingsTabs=new Button[sectionNames.Length];
            for(int index=0;index<sectionNames.Length;index++){
                int i=index;
                var button=settingsTabs[i]=IconButton(sectionNames[i],icons[i],()=>SelectSection((SettingTab)i),true);
                if(i==(int)SettingTab.Updates){
                    var marker=new Grid();
                    sectionDot=new Border{Height=7,Width=7,CornerRadius=new CornerRadius(4),Background=ColorOf(Gold),
                        IsHitTestVisible=false,HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,14,0)};
                    button.Margin=new Thickness(0);marker.Children.Add(button);marker.Children.Add(sectionDot);Spaced(list,marker,0,5);
                }else Spaced(list,button,0,5);
            }
            settingsBack=Small("",()=>Go(returnPage));
            settingsBack.ToolTip="按 Esc 返回";
            var tail=new StackPanel();
            tail.Children.Add(settingsBack);
            var ver=Label("弈册    v"+AppVersion.Number,12,Muted);
            ver.HorizontalAlignment=HorizontalAlignment.Center;ver.Margin=new Thickness(0,10,0,3);
            tail.Children.Add(ver);DockAt(side,tail,Dock.Bottom);side.Children.Add(list);
            var left=Box(side,12);left.Width=204;left.Margin=new Thickness(0,0,22,0);
            DockAt(settingsRoot,left,Dock.Left);
            var body=new DockPanel();
            settingsTitle=Label("",21,White,true);
            DockAt(body,settingsTitle,Dock.Top,13);
            settingsContent=Scroll(null);body.Children.Add(settingsContent);
            settingsRoot.Children.Add(body);
            settingsPanels=new FrameworkElement[]{TeachingPreferences(),RecordingPreferences(),ModelPreferences(),UpdatePreferences(),PrivacyPreferences()};
            UpdateBadge();
        }
        settingsBack.Content="←   返回"+pageNames[returnPage];
        host.Content=settingsRoot;
        UpdateSettingsData();SyncControls();SelectSection(tab);
    }
    void SelectSection(SettingTab target){
        tab=target;
        int current=(int)target;
        for(int i=0;i<settingsTabs.Length;i++)Highlight(settingsTabs[i],i==current);
        settingsTitle.Text=sectionNames[current];
        settingsContent.Content=settingsPanels[current];settingsContent.ScrollToHome();
    }
    static Border SettingCard(string heading,string note,FrameworkElement body){
        var card=new StackPanel();
        if(!String.IsNullOrEmpty(heading))card.Children.Add(Txt(heading,16,White,true,String.IsNullOrEmpty(note)?12:5));
        if(!String.IsNullOrEmpty(note))card.Children.Add(Txt(note,13,Grey,false,13));
        if(body!=null)card.Children.Add(body);
        var box=Box(card,16);box.Margin=new Thickness(0,0,5,11);
        return box;
    }
    static DockPanel SettingRow(string title,string description,FrameworkElement control){
        var row=new DockPanel{MinHeight=40};
        control.VerticalAlignment=VerticalAlignment.Center;
        if(control is ComboBox)control.SetResourceReference(FrameworkElement.StyleProperty,"PreferenceSelect");
        control.Margin=new Thickness(18,0,0,0);
        DockAt(row,control,Dock.Right);
        var labels=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
        labels.Children.Add(Txt(title,14,White,true));
        if(!String.IsNullOrEmpty(description))labels.Children.Add(Txt(description,13,Grey));
        row.Children.Add(labels);
        return row;
    }
    static Border SettingRule(){
        return new Border{Height=1,Background=ColorOf("#2A3951"),Margin=new Thickness(0,12,0,12)};
    }
    void CreateCapturePreferences(){
        int source=pref.CaptureSource,mode=pref.VisionMode;
        if(source<0||source>=SourceNames.Length)source=0;
        if(mode<0||mode>=VisualModes.Length||mode==4&&!YoloCpu.Installed||
            (mode==1||mode==2)&&!VisionHost.Installed||mode==3&&pref.Mode!=2)mode=DefaultVision();
        int sample=Array.IndexOf(Intervals,pref.CaptureSeconds);
        if(sample<0)sample=YoloCpu.Installed?0:3;
        int reading=Array.IndexOf(ReadingTimes,pref.ReadingSeconds);
        if(reading<0)reading=1;
        liveType=SelectList(SourceNames,source,223);
        liveRate=SelectList(Intervals.Select(s=>"每 "+s+" 秒").ToArray(),sample,157);
        visionChoice=SelectList(VisualModes,mode,223);
        readingRate=SelectList(ReadingTimes.Select(s=>s+" 秒").ToArray(),reading,157);
        pace.Milliseconds=ReadingTimes[reading]*1000;
        foreach(var box in new[]{liveType,liveRate,visionChoice,readingRate}){
            box.Height=35;
            box.SelectionChanged+=CapturePreferenceChanged;
        }
    }
    void SelectVisionForSession(int value){
        restoring=true;
        try{visionChoice.SelectedIndex=value;}finally{restoring=false;}
    }
    void CapturePreferenceChanged(object sender,SelectionChangedEventArgs e){
        var box=(ComboBox)sender;
        if(restoring||box.SelectedIndex<0)return;
        var next=pref.Copy();
        try{
            if(box==liveRate)next.CaptureSeconds=Intervals[liveRate.SelectedIndex];
            if(box==liveType)next.CaptureSource=liveType.SelectedIndex;
            if(box==readingRate)next.ReadingSeconds=ReadingTimes[readingRate.SelectedIndex];
            if(box==visionChoice){
                if(BuiltIn&&!VisionHost.Installed)throw new Exception("未安装 Qwen3-VL，原识别方式已保留。");
                if(Detector&&!YoloCpu.Installed)throw new Exception("缺少 YOLO 运行库。");
                if(visionChoice.SelectedIndex==3)LocalSight.Address(pref);
                next.VisionMode=visionChoice.SelectedIndex;
            }
            next.Save();pref=next;UpdateLabel("教学设置已保存");
        }catch(Exception ex){
            restoring=true;
            try{if(e.RemovedItems.Count>0)box.SelectedItem=e.RemovedItems[0];}
            finally{restoring=false;}
            UpdateLabel("设置未保存 · "+ex.GetBaseException().Message);
        }
        pace.Milliseconds=ReadingTimes[readingRate.SelectedIndex]*1000;
        SyncControls();
    }
    void CaptureDescription(){
        var label=(TextBlock)captureSummary.Tag;
        string value=VisualLabels[visionChoice.SelectedIndex]+"   ·   采集 "+Intervals[liveRate.SelectedIndex]+" 秒   ·   建议 "+ReadingTimes[readingRate.SelectedIndex]+" 秒";
        if(label.Text!=value){
            label.Text=value;label.FontSize=13;
            System.Windows.Automation.AutomationProperties.SetName(captureSummary,"教学设置  "+value);
        }
        string hint=SourceNames[liveType.SelectedIndex]+"   /   点击调整教学与识别";
        if(!Equals(captureSummary.ToolTip,hint))captureSummary.ToolTip=hint;
        bool active=stream!=null||importing;
        if(lockNote!=null){
            lockNote.Text=active?"采集或图片识别中，暂停后可更换来源和识别方式。建议停留时间可以随时调整。":
                recordJob!=null?"录像中，停止录像后可更换游戏窗口。":"选择后自动保存。采集速度与建议显示时间分别设置。";
        }
        if(saveModel!=null){
            saveModel.IsEnabled=!active&&!asking&&!thinking;
            modelLock.Visibility=saveModel.IsEnabled?Visibility.Collapsed:Visibility.Visible;
        }
    }
    FrameworkElement TeachingPreferences(){
        var panel=new StackPanel();var capture=new StackPanel();
        lockNote=Txt("",13,Grey,false,12);capture.Children.Add(lockNote);
        capture.Children.Add(SettingRow("游戏窗口","采集和录像共用这个窗口来源。",liveType));
        capture.Children.Add(SettingRule());
        capture.Children.Add(SettingRow("视觉模式","推荐 YOLOv8 使用 CPU 识别，减少游戏显存占用。",visionChoice));
        capture.Children.Add(SettingRule());
        capture.Children.Add(SettingRow("采集间隔","每秒一次适合持续跟踪。游戏卡顿时可改为每 2 或 3 秒。",liveRate));
        capture.Children.Add(SettingRule());
        capture.Children.Add(SettingRow("建议停留时间","普通建议的最短显示时间。三选一、战斗和预算失效会提前更新。",readingRate));
        panel.Children.Add(SettingCard("画面采集",null,capture));
        var learn=new StackPanel();
        learn.Children.Add(learningRow);Spaced(learn,forgetLooks,0,0);
        panel.Children.Add(SettingCard("棋子记忆","自动学习仅适用于 YOLO。只保存本机外观特征，关闭学习后仍可用已有样本。",learn));
        var tools=new DockPanel();
        DockAt(tools,liveSample,Dock.Right);
        liveDetail.VerticalAlignment=VerticalAlignment.Center;tools.Children.Add(liveDetail);
        panel.Children.Add(SettingCard("识别自检","模拟测试会打开实时教学。实际对局中可点击预览标名，或在预览旁校准识别区。",tools));
        return panel;
    }
    FrameworkElement ModelPreferences(){
        var panel=new StackPanel();
        var form=new StackPanel();
        var fields=new StackPanel();
        var addr=new TextBox{Text=pref.Endpoint,MaxLength=400};
        var model=new TextBox{Text=pref.Model,MaxLength=160};
        var key=new PasswordBox{Padding=new Thickness(8),Background=ColorOf(Ink),Foreground=ColorOf(White),BorderBrush=ColorOf("#364963")};
        var message=Txt("",13,Grey,false,10);
        int chosen=pref.Mode;Button[] choices=null;
        Action paint=()=>{
            for(int i=0;i<choices.Length;i++)Active(choices[i],chosen==i);
            fields.Visibility=chosen==2?Visibility.Visible:Visibility.Collapsed;
            message.Foreground=ColorOf(Grey);
            message.Text=chosen==0?"使用本地规则分析阵容和本轮操作，无需连接模型。":
                chosen==1?(Coach.DshPath()==""?"未找到 dsh.cmd，请检查 DeepSeek Harness 的安装位置。":"已检测到 DeepSeek Harness。使用只读模式，联网与计费取决于 DSH 配置。"):
                "支持兼容 OpenAI 的接口。远程地址使用 HTTPS，本机服务也可用 HTTP。";
        };
        choices=modes.Select((s,i)=>Btn(s,()=>{chosen=i;paint();})).ToArray();
        Spaced(form,Row(choices),0,12);form.Children.Add(message);
        addr.TextChanged+=(s,e)=>key.Clear();
        fields.Children.Add(Txt("服务地址    ·    Ollama 常用 11434，LM Studio 常用 1234",13,Grey,false,5));
        Spaced(fields,addr,0,10);
        fields.Children.Add(Txt("模型名称",13,Grey,false,5));
        Spaced(fields,model,0,10);
        fields.Children.Add(Txt("API Key    ·    可选，仅在本次运行中使用",13,Grey,false,5));
        Spaced(fields,key,0,12);
        form.Children.Add(fields);
        var actions=new DockPanel();
        modelLock=Txt("停止采集或结束分析后可更换模型。",13,Gold);
        modelLock.VerticalAlignment=VerticalAlignment.Center;
        saveModel=Btn("保存分析方式",()=>{
            if(stream!=null||importing||asking||thinking)return;
            try{
                var cfg=pref.Copy();
                cfg.Mode=chosen;
                if(chosen==2){
                    Uri check;
                    if(!Uri.TryCreate(addr.Text.Trim(),UriKind.Absolute,out check)||check.Query!=""||check.Fragment!=""||check.UserInfo!=""||
                        !(check.Scheme=="https"||check.Scheme=="http"&&check.IsLoopback))
                        throw new Exception("请使用本机 HTTP 或 HTTPS 地址，不要附带密钥或查询参数。");
                    if(String.IsNullOrWhiteSpace(model.Text))throw new Exception("请填写模型名称。");
                    cfg.Endpoint=addr.Text.Trim();cfg.Model=model.Text.Trim();
                }
                bool resetVision=false;
                if(visionChoice.SelectedIndex==3){
                    try{LocalSight.Address(cfg);}catch(Exception){resetVision=true;}
                    if(resetVision)cfg.VisionMode=DefaultVision();
                }
                bool changed=cfg.Mode!=pref.Mode;
                cfg.Save();pref=cfg;
                CancelCoach();
                if(chosen!=2){key.Clear();addr.Text=cfg.Endpoint;model.Text=cfg.Model;}
                password.Password=chosen==2?key.Password:"";
                if(resetVision)SelectVisionForSession(cfg.VisionMode);
                if(changed)autoText.IsChecked=chosen==1&&Coach.DshPath()!=""&&!preview;
                SyncControls();UpdateLabel("分析方式已保存 · "+modes[chosen]);
                message.Foreground=ColorOf(Mint);
                message.Text="正在使用"+modes[chosen]+(resetVision?"。视觉模式已切换到 "+VisualLabels[cfg.VisionMode]+"。":"，设置已保存。");
            }catch(Exception ex){message.Foreground=ColorOf(Gold);message.Text=ex.GetBaseException().Message;}
        },true);
        DockAt(actions,saveModel,Dock.Left);actions.Children.Add(modelLock);
        form.Children.Add(actions);paint();
        panel.Children.Add(SettingCard("文字分析","用于赛前分析、赛后复盘和本轮解读。视觉模式可在「教学与识别」调整。",form));
        panel.Children.Add(SettingCard(null,null,JevPanel()));
        return panel;
    }
    CheckBox autoSync;
    ComboBox syncMinutes;
    void SaveSync(){
        if(restoring)return;
        try{
            var next=pref.Copy();
            next.Minutes=(int)syncMinutes.SelectedItem;next.Sync=autoSync.IsChecked==true;
            next.Save();pref=next;
            timer.Stop();timer.Interval=TimeSpan.FromMinutes(pref.Minutes);
            if(pref.Sync&&!preview)timer.Start();
            UpdateLabel("榜单同步设置已保存");
        }catch(Exception ex){
            restoring=true;
            try{autoSync.IsChecked=pref.Sync;syncMinutes.SelectedItem=pref.Minutes;}finally{restoring=false;}
            UpdateLabel("同步设置未保存 · "+ex.GetBaseException().Message);
        }
        syncMinutes.IsEnabled=pref.Sync;
    }
    FrameworkElement UpdatePreferences(){
        var panel=new StackPanel();var data=new StackPanel();
        autoSync=Toggle("自动同步",pref.Sync);
        syncMinutes=SelectList(new string[0],-1,95);
        syncMinutes.SetResourceReference(FrameworkElement.StyleProperty,"PreferenceSelect");
        syncMinutes.ItemsSource=new[]{5,15,30,60};syncMinutes.SelectedItem=pref.Minutes;
        syncMinutes.IsEnabled=pref.Sync;
        autoSync.Click+=(s,e)=>SaveSync();
        syncMinutes.SelectionChanged+=(s,e)=>SaveSync();
        var syncOptions=Row(autoSync,syncMinutes,Label("分钟",13,Grey));
        data.Children.Add(SettingRow("更新频率","随时可在右上角手动同步榜单。",syncOptions));
        data.Children.Add(SettingRule());
        dataSummary=Txt("",13,Grey,false,13);data.Children.Add(dataSummary);
        data.Children.Add(Row(Small("查看统计来源",()=>Open(Db.Site)),Small("国服资料",()=>Open("https://lol.qq.com/tft/"))));
        panel.Children.Add(SettingCard(null,null,UpdatePanel()));
        panel.Children.Add(SettingCard("榜单数据",null,data));
        return panel;
    }
    void UpdateSettingsData(){
        if(dataSummary==null)return;
        dataSummary.Text=db.Summary()+"\nOP.GG   ·   "+db.Scope+"    /    统计日期 "+db.SourceDay+
            "\n腾讯国服   ·   "+db.Heroes.Count+" 名英雄，"+db.Gear.Count+" 件装备    /    上次同步 "+db.Time;
    }
    FrameworkElement PrivacyPreferences(){
        var panel=new StackPanel();
        var diagnosis=new StackPanel();diagnosis.Children.Add(riotNote);diagnosis.Children.Add(ClientProbePanel());
        panel.Children.Add(SettingCard("Riot 对局接口",null,diagnosis));
        var copy=Btn("复制 MCP 配置",()=>{
            try{
                Clipboard.SetText(Db.Json().Serialize(new{mcpServers=new{tftcoach=new{command=Path.Combine(Db.Root,"TFTBridge.exe"),args=new[]{"--mcp"}}}}));
                UpdateLabel("已复制 MCP 配置");
            }catch(Exception ex){UpdateLabel(ex.Message);}
        });
        copy.HorizontalAlignment=HorizontalAlignment.Left;
        panel.Children.Add(SettingCard("让其他 AI 查询弈册","支持 MCP 标准输入输出，供其他助手只读查询本地版本、阵容、英雄与装备。无需打开弈册主窗口。",copy));
        var privacy=new StackPanel();
        privacy.Children.Add(Txt("采集只读取选定的游戏窗口，预览保留在内存中。主动开始录像后才会写入 MP4。自动学习可在本机保存棋子外观特征。",13,Grey,false,10));
        privacy.Children.Add(Txt("DSH 和文字模型只接收文字，服务可能联网计费。自定义视觉服务仅允许连接本机，会收到缩小后的游戏画面。",13,Grey,false,10));
        privacy.Children.Add(Txt(VisionHost.Installed?"Qwen3-VL 2B 已安装，按需加载，停止后释放显存。":"未安装内置 Qwen3-VL。Windows OCR 可独立使用。",13,Mint,false,10));
        privacy.Children.Add(Txt("弈册是非官方个人工具，未获 Riot Games 背书。",12,Muted));
        panel.Children.Add(SettingCard("数据与隐私",null,privacy));
        return panel;
    }
}
