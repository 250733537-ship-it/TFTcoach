using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Windows.Markup;
using System.Windows.Input;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;

partial class Desk : Window {
    const string Mint="#67E6CE", Gold="#F5C77A", White="#EEF4FF", Grey="#A6B8D2", PanelBg="#172339", Ink="#0D1627";
    static Brush ColorOf(string hex){var c=(SolidColorBrush)new BrushConverter().ConvertFromString(hex);c.Freeze();return c;}
    static TextBlock Txt(string s,double size=14,string color=White,bool bold=false,int bottom=0){
        return new TextBlock{Text=s,FontSize=size,Foreground=ColorOf(color),FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,bottom),LineHeight=Math.Ceiling(size*1.55)};
    }
    static Button Btn(string label,Action action,bool primary=false){
        var b=new Button{Content=label,Margin=new Thickness(0,0,8,0)};
        if(primary)Active(b,true);
        b.Click+=(sender,e)=>action();return b;
    }
    static void Active(Button b,bool on){b.Background=ColorOf(on?Mint:"#263754");b.Foreground=ColorOf(on?Ink:White);}
    static StackPanel Row(params UIElement[] els){var row=new StackPanel{Orientation=Orientation.Horizontal};foreach(var el in els)row.Children.Add(el);return row;}
    static Border Box(UIElement e,int padding=18){return new Border{Child=e,Padding=new Thickness(padding),Background=ColorOf(PanelBg),CornerRadius=new CornerRadius(10)};}
    static ScrollViewer Scroll(UIElement el){return new ScrollViewer{Content=el,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};}
    static void DockAt(DockPanel root,UIElement el,Dock side=Dock.Top,int bottom=0){
        DockPanel.SetDock(el,side);if(bottom>0)((FrameworkElement)el).Margin=new Thickness(0,0,0,bottom);root.Children.Add(el);
    }
    static Grid Split(UIElement left,UIElement right,double weight=1){
        var g=new Grid();g.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(weight,GridUnitType.Star)});
        g.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
        ((FrameworkElement)left).Margin=new Thickness(0,0,18,0);
        Grid.SetColumn(right,1);g.Children.Add(left);g.Children.Add(right);return g;
    }
    static void Open(string url){try{Process.Start(new ProcessStartInfo(url){UseShellExecute=true});}catch(Exception ex){MessageBox.Show(ex.Message);}}
    Snapshot db=Db.Read();
    Settings pref=Settings.Load();
    TextBlock status=Txt("",12,Grey),scope=Txt("",12,Grey);
    ContentControl host=new ContentControl{HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Stretch};
    Button sync,analyze,reviewFromAnalysis;
    Button[] sortBtns;
    int page=0,order=0;
    Team selected;
    TextBox query=new TextBox{Width=205,MaxLength=80},note=new TextBox{Height=85,TextWrapping=TextWrapping.Wrap,AcceptsReturn=true,MaxLength=1600,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
    TextBox answer=new TextBox{IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,FontSize=15,Padding=new Thickness(16)};
    PasswordBox password=new PasswordBox{Padding=new Thickness(8),Background=ColorOf(Ink),Foreground=ColorOf(White),BorderBrush=ColorOf("#364963")};
    ListBox rows=new ListBox{Background=Brushes.Transparent,BorderThickness=new Thickness(0)};
    ScrollViewer info=Scroll(new StackPanel());
    Grid teams;
    DispatcherTimer timer=new DispatcherTimer{Interval=TimeSpan.FromMinutes(30)};
    bool busy,preview;
    Window pin;
    public Desk(bool test){
        if(!new[]{5,15,30,60}.Contains(pref.Minutes))pref.Minutes=30;timer.Interval=TimeSpan.FromMinutes(pref.Minutes);
        if(!File.Exists(Settings.FileName)&&(YoloCpu.Installed||VisionHost.Installed)&&Coach.DshPath()!="")pref.Mode=1;
        if(pref.Mode<0||pref.Mode>2)pref.Mode=0;preview=test;Title="弈册   ·   云顶之弈助手   /   "+AppVersion.Number+(JevClient.Present?"   ·   Jev 快速版":"");Background=ColorOf(Ink);Foreground=ColorOf(White);
        FontFamily=new FontFamily("Microsoft YaHei UI");FontSize=14;
        MinWidth=970;MinHeight=580;Width=Math.Min(1260,SystemParameters.WorkArea.Width);Height=Math.Min(860,SystemParameters.WorkArea.Height);WindowStartupLocation=WindowStartupLocation.CenterScreen;
        var root=new DockPanel{Margin=new Thickness(21,14,21,12)};Content=root;
        BuildNavigation(root);
        root.Children.Add(host);
        var left=new DockPanel();var filters=new DockPanel();var sorts=Row();DockAt(filters,sorts,Dock.Right);query.Width=Double.NaN;
        query.Margin=new Thickness(0,0,10,0);query.ToolTip="按英雄、装备、羁绊搜索，可组合多个关键词";
        sortBtns=new[]{"前四率","登顶率","均名","场次"}.Select((s,i)=>Btn(s,()=>{order=i;Fill();})).ToArray();
        foreach(var b in sortBtns){b.Padding=new Thickness(11,7,11,7);sorts.Children.Add(b);}
        var searchBox=new Grid();searchBox.Children.Add(query);var prompt=Label("搜英雄、羁绊或装备",13,Muted);prompt.Margin=new Thickness(12,0,15,0);prompt.IsHitTestVisible=false;searchBox.Children.Add(prompt);query.TextChanged+=(o,e)=>prompt.Visibility=query.Text.Length==0?Visibility.Visible:Visibility.Hidden;filters.Children.Add(searchBox);DockAt(left,filters,Dock.Top,9);
        DockAt(left,TableHeader());
        ScrollViewer.SetHorizontalScrollBarVisibility(rows,ScrollBarVisibility.Disabled);
        left.Children.Add(rows);teams=Split(left,Box(info,14),1.09);
        rows.SelectionChanged+=(s,e)=>{var r=rows.SelectedItem as StackPanel;if(r!=null){selected=(Team)r.Tag;ShowTeam();}};
        query.TextChanged+=(s,e)=>Fill();
        selected=db.Find("","top4").First();Go(0);UpdateLabel();
        timer.Tick+=(s,e)=>{if(pref.Sync)Refresh();};
        if(!preview){if(pref.Sync)timer.Start();Loaded+=(s,e)=>{if(pref.Sync&&((DateTime.Now-DateTime.Parse(db.Time)).TotalMinutes>=pref.Minutes||IconBank.Missing(db)>0))Refresh();};}
        Closing+=(s,e)=>{
            if(installHandoff){e.Cancel=true;return;}
            if(updateCancel!=null){
                updateCancel.Cancel();
                if(downloading){exitAfterCancel=true;e.Cancel=true;return;}
            }
            if(!closing){closing=true;if(liveRoot!=null)EndLive();}
            if(recordJob!=null){e.Cancel=true;StopRecording();}
        };
        Closed+=(s,e)=>{timer.Stop();jev.Dispose();if(pin!=null)pin.Close();};
    }
    void UpdateLabel(string message=""){

        scope.Text=db.Scope;
        string label="S"+db.Set+"   ·   "+db.Patch+"    /    "+db.Teams.Count+" 套阵容    /    上次同步 "+db.Time+
            "    /    "+(pref.Sync?"每 "+pref.Minutes+" 分钟同步":"手动同步");
        status.Text=message!=""?message:label;
        status.ToolTip=db.Summary()+"\n统计日期 "+db.SourceDay+"    "+db.Scope+"\n"+label+(message!=""?"\n"+message:"");
        UpdateActivity();
        UpdateSettingsData();
        status.Foreground=ColorOf((DateTime.Today-DateTime.Parse(db.SourceDay)).TotalDays>1||message.Contains("失败")?Gold:Grey);
    }
    async void Refresh(){
        if(busy)return;busy=true;sync.IsEnabled=false;status.Text="正在直连 OP.GG 和腾讯，核对赛季与版本…";
        try{
            bool hex=false;
            var data=await Task.Run(()=>{var next=Db.Update();TraitRules.Sync(next);hex=AugmentBook.Sync(next);return next;});
            string msg=db.Patch!=data.Patch?"统计版本 "+db.Patch+" → "+data.Patch:db.CN!=data.CN?"国服资料已更新":"已核对版本和阵容数据";
            if(TraitRules.For(data).Min.Count==0)msg+="，本版羁绊数据待同步";
            if(!hex)msg+=AugmentBook.For(data).Cards.Count>0?"，海克斯沿用同版本资料":"，海克斯待更新";
            if(data.Set!=db.Set||data.Patch!=db.Patch){boards.Clear();requests.Clear();}else foreach(var old in db.Teams)if(!data.Teams.Any(x=>x.Id==old.Id&&x.Units.SequenceEqual(old.Units)))boards.Remove(old.Id);
            db=data;selected=db.Teams.FirstOrDefault(t=>t.Id==selected.Id)??db.Find("","top4").First();
            if(liveRoot!=null){SyncControls();Recompute();}
            if(page==0||page==1||page==2)Go(page);
            else if(page==3)msg+="，重新打开复盘页可读取新数据";
            UpdateLabel(msg);
            if(IconBank.Missing(data)>0){
                try{
                    int missing=await Task.Run(()=>IconBank.Supplement(data));
                    if(page==0)Go(0);
                    if(missing>0)UpdateLabel("新图标待补充 "+missing+" 张");
                }catch{UpdateLabel("榜单已同步，个别新图标暂不可用");}
            }
        }catch(Exception ex){UpdateLabel("同步失败，继续使用缓存  "+ex.GetBaseException().Message);}
        finally{busy=false;sync.IsEnabled=true;if(page==0&&rows.SelectedItem!=null&&pref.Sync&&!pending.Contains(selected.Id)&&(selected.Layout==null||selected.Layout.Day!=DateTime.Today.ToString("yyyy-MM-dd")))ShowTeam();}
    }
    void Go(int p){
        if(p==4&&page!=4)returnPage=page;
        page=p;
        if(p==1||p==2)catalogPage=p;
        HighlightNavigation();
        UpdateActivity();
        host.Content=null;
        if(p==0){host.Content=teams;Fill();}
        if(p==1||p==2)CatalogPage(p==1);
        if(p==3)Analysis();
        if(p==4)SettingsPage();
        if(p==5)LivePage();
    }
    void Fill(){
        for(int i=0;i<4;i++)Active(sortBtns[i],i==order);
        rows.Items.Clear();int pick=0;
        foreach(var t in db.Find(query.Text,new[]{"top4","win","avg","games"}[order])){
            var line=TeamRow(t);if(t==selected)pick=rows.Items.Count;rows.Items.Add(line);
        }
        if(rows.Items.Count>0){rows.SelectedIndex=pick;rows.ScrollIntoView(rows.SelectedItem);}
        else info.Content=Txt("没有匹配的阵容。试试单个英雄名，或清空搜索框。",15,Grey);
    }
    static void Detach(FrameworkElement e){var old=e.Parent as Panel;if(old!=null)old.Children.Remove(e);}
    static string[] modes={"本地分析","DSH","模型接口"};
    bool thinking;
    void Analysis(){
        var current=selected;var data=db;
        var form=new StackPanel();var a=form.Children;
        var header=new DockPanel();
        reviewFromAnalysis=IconButton("录像标注",VideoIcon,OpenRecording);
        reviewFromAnalysis.Background=ColorOf("#263754");reviewFromAnalysis.Foreground=ColorOf(White);
        reviewFromAnalysis.IsEnabled=recordJob==null&&stream==null&&!importing;
        reviewFromAnalysis.ToolTip="打开本地 MP4，选择一帧进行识别与标注。";
        DockAt(header,reviewFromAnalysis,Dock.Right);
        header.Children.Add(Label("分析与复盘",20,White,true));
        Spaced(form,header,0,12);
        a.Add(Txt(data.Patch+"   /   "+current.Name,16,Mint,true,6));
        a.Add(Txt("在阵容榜单选中另一套阵容即可切换。",13,Grey,false,20));
        a.Add(Txt("分析方式    "+modes[pref.Mode],15,Gold,true,5));
        a.Add(Txt(pref.Mode==0?"本地比较排名、重合棋子和可选阵容。切换到 AI 后可输入复盘笔记。":"仅在点击分析后发送所选阵容、对比统计和笔记。模型可能联网并产生费用。",13,Grey,false,14));
        a.Add(Txt("赛前问题或赛后笔记",13,Grey,false,5));
        Detach(note);note.IsEnabled=pref.Mode!=0;a.Add(note);
        analyze=Btn(thinking?"分析中…":"开始分析",async ()=>{
            if(thinking)return;
            var s=Db.Json().Deserialize<Settings>(Db.Json().Serialize(pref));
            var token=password.Password;var prompt=Coach.Prompt(data,current,note.Text);
            thinking=true;analyze.IsEnabled=false;analyze.Content="分析中…";
            answer.Tag=current;answer.Text="正在分析 "+current.Name+" …";
            try{
                string r=await Task.Run(()=>s.Mode==0?Coach.Local(data,current):s.Mode==1?Coach.Dsh(prompt):Coach.Model(s,token,prompt));
                answer.Text=current.Name+"   /   "+data.Patch+"   ·   "+modes[s.Mode]+"\n\n"+r;
            }catch(Exception ex){answer.Text="调用失败   "+ex.GetBaseException().Message+"\n\n本地分析\n"+Coach.Local(data,current);}
            finally{thinking=false;analyze.IsEnabled=true;analyze.Content="开始分析";SyncControls();}
        },true);
        analyze.IsEnabled=!thinking;
        var buttons=Row(analyze,Btn("模型设置",()=>OpenSettings(SettingTab.Models)));buttons.Margin=new Thickness(0,14,0,0);a.Add(buttons);
        a.Add(JevReviewPanel(data));
        Detach(answer);if(!thinking && (answer.Tag as Team)!=current){answer.Text=Coach.Local(data,current);answer.Tag=current;}
        var outBox=new DockPanel();DockAt(outBox,Txt("分析结果",16,Mint,true,10));outBox.Children.Add(answer);
        host.Content=Split(Box(Scroll(form)),outBox,.8);
    }
    [STAThread]public static int Main(string[] args){
        if(args.Length>0&&args[0]=="--install-update")
            return UpdateJob.Worker(args,msg=>MessageBox.Show(msg,"弈册更新",MessageBoxButton.OK,MessageBoxImage.Warning));
        bool test=args.Contains("--preview");
        bool restarting=args.Length==3&&(args[0]=="--update-installed"||args[0]=="--update-restored");
        try{
            var app=new Application();
            using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("style"))app.Resources=(ResourceDictionary)XamlReader.Load(stream);
            var win=new Desk(test);
            if(test)win.Preview();
            else{
                if(args.Contains("--live"))win.Go(5);
                bool first=true;
                win.ContentRendered+=(s,e)=>{
                    if(!first)return;
                    first=false;
                    string result=UpdateJob.Acknowledge(args);
                    if(result!=null)win.UpdateNotice(result,args[0]=="--update-restored");
                    else if(win.pref.CheckUpdates)win.CheckForUpdate();
                };
                app.Run(win);
            }
            return 0;
        }catch(Exception ex){if(test)File.WriteAllText("work/error.txt",ex.ToString());else if(!restarting)MessageBox.Show(ex.Message);return 1;}
    }
}

