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
    TextBlock version=Txt("",13,Grey),status=Txt("",12,Grey),scope=Txt("",12,Grey);
    ContentControl host=new ContentControl{HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Stretch};
    Button sync,analyze;
    Button[] nav,sortBtns;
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
        if(pref.Mode<0||pref.Mode>2)pref.Mode=0;preview=test;Title="弈册   ·   云顶之弈助手   /   "+AppVersion.Number;Background=ColorOf(Ink);Foreground=ColorOf(White);
        FontFamily=new FontFamily("Microsoft YaHei UI");FontSize=14;
        MinWidth=970;MinHeight=580;Width=Math.Min(1260,SystemParameters.WorkArea.Width);Height=Math.Min(860,SystemParameters.WorkArea.Height);WindowStartupLocation=WindowStartupLocation.CenterScreen;
        var root=new DockPanel{Margin=new Thickness(21,14,21,12)};Content=root;
        sync=Btn("同步榜单",()=>Refresh(),true);
        var head=new DockPanel();
        DockAt(head,sync,Dock.Right);
        liveTop=Btn("停止采集",()=>EndLive());liveTop.Background=ColorOf("#924637");liveTop.Visibility=Visibility.Collapsed;DockAt(head,liveTop,Dock.Right);
        recordTop=Btn("停止录像",StopRecording);recordTop.Background=ColorOf("#A23850");recordTop.Visibility=Visibility.Collapsed;DockAt(head,recordTop,Dock.Right);
        var title=Txt("◆   弈册",23,Mint,true);title.Margin=new Thickness(0,0,22,0);
        version.VerticalAlignment=VerticalAlignment.Center;
        head.Children.Add(Row(title,version));DockAt(root,head,Dock.Top,11);
        nav=new[]{Btn("阵容榜单",()=>Go(0)),Btn("英雄图鉴",()=>Go(1)),Btn("装备合成",()=>Go(2)),Btn("分析与复盘",()=>Go(3)),Btn("连接与更新",()=>Go(4)),Btn("实时教学",()=>Go(5))};
        var menu=new DockPanel();scope.VerticalAlignment=VerticalAlignment.Center;DockAt(menu,scope,Dock.Right);menu.Children.Add(Row(nav));DockAt(root,menu,Dock.Top,14);
        status.Margin=new Thickness(0,8,0,0);DockAt(root,status,Dock.Bottom);root.Children.Add(host);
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
        Closed+=(s,e)=>{timer.Stop();if(pin!=null)pin.Close();};
    }
    void UpdateLabel(string message=""){
        version.Text=db.Summary();
        scope.Text=db.Scope;
        status.Text=(message==""?"":message+"    ·    ")+"统计日期 "+db.SourceDay+"    /    本地同步 "+db.Time+"    /    "+(pref.Sync?"每 "+pref.Minutes+" 分钟同步榜单":"自动同步已关闭")+"    /    "+(stream!=null?"教学采集已开启":"教学采集已关闭")+(recordJob!=null?"    /    录像已开启":"");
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
            if(page==0)Go(0);else if(page==5)Recompute();else if(page!=4)msg+="，重新打开当前页可读取新数据";else msg+="，重新打开设置页可查看";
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
        page=p;for(int i=0;i<nav.Length;i++)Active(nav[i],i==p);
        host.Content=null;
        if(p==0){host.Content=teams;Fill();}
        if(p==1||p==2)CatalogPage(p==1);
        if(p==3)Analysis();
        if(p==4)Config();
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
        a.Add(Txt("赛前比较与赛后复盘",20,White,true,12));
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
            finally{thinking=false;analyze.IsEnabled=true;analyze.Content="开始分析";}
        },true);
        analyze.IsEnabled=!thinking;
        var buttons=Row(analyze,Btn("切换方式",()=>Go(4)));buttons.Margin=new Thickness(0,14,0,0);a.Add(buttons);
        Detach(answer);if(!thinking && (answer.Tag as Team)!=current){answer.Text=Coach.Local(data,current);answer.Tag=current;}
        var outBox=new DockPanel();DockAt(outBox,Txt("分析结果",16,Mint,true,10));outBox.Children.Add(answer);
        host.Content=Split(Box(Scroll(form)),outBox,.8);
    }
    void Config(){
        var form=new StackPanel();var a=form.Children;var other=new StackPanel();var b=other.Children;
        a.Add(Txt("分析方式",18,White,true,12));
        int chosen=pref.Mode;Button[] choice=null;
        var addr=new TextBox{Text=pref.Endpoint};var model=new TextBox{Text=pref.Model};
        var msg=Txt("",13,Grey,false,12);Detach(password);
        Action paint=()=>{
            for(int i=0;i<3;i++)Active(choice[i],chosen==i);
            msg.Text=chosen==0?"文字分析使用本地规则。视觉模式在「实时教学」中单独选择。":chosen==1?(Coach.DshPath()==""?"未找到 dsh.cmd":"已找到 DeepSeek Harness。使用只读模式，联网和费用取决于 DSH 配置。"):"填写兼容 OpenAI 的地址和模型名。远程接口只允许 HTTPS。";
            addr.IsEnabled=model.IsEnabled=password.IsEnabled=chosen==2;
        };
        choice=modes.Select((s,i)=>Btn(s,()=>{chosen=i;paint();})).ToArray();
        a.Add(Row(choice));msg.Margin=new Thickness(0,12,8,12);a.Add(msg);paint();
        addr.TextChanged+=(s,e)=>password.Clear();
        a.Add(Txt("服务地址    ·    Ollama 常用 11434，LM Studio 常用 1234",13,Grey,false,4));a.Add(addr);
        a.Add(Txt("模型名称",13,Grey));a.Add(model);
        a.Add(Txt("API Key    ·    可选，仅在本次运行中使用",13,Grey));a.Add(password);
        var auto=new CheckBox{Content="自动直连同步，每",IsChecked=pref.Sync,Foreground=ColorOf(White),Margin=new Thickness(0,16,0,16)};
        var interval=new ComboBox{ItemsSource=new[]{5,15,30,60},SelectedItem=pref.Minutes,Width=65,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(9,0,9,0)};
        var mins=Txt("分钟");mins.VerticalAlignment=VerticalAlignment.Center;a.Add(Row(auto,interval,mins));
        a.Add(Btn("保存设置",()=>{
            try{
                if(chosen!=2)password.Clear();
                Uri check;
                if(!Uri.TryCreate(addr.Text.Trim(),UriKind.Absolute,out check)||check.Query!=""||check.Fragment!=""||check.UserInfo!=""||!(check.Scheme=="https"||check.Scheme=="http"&&check.IsLoopback))throw new Exception("请使用本机 HTTP 或 HTTPS 地址，不要附带密钥或查询参数");
                var cfg=new Settings{Minutes=(int)interval.SelectedItem,Mode=chosen,Endpoint=addr.Text.Trim(),Model=model.Text.Trim(),Sync=auto.IsChecked==true,CheckUpdates=pref.CheckUpdates,UpdateProxy=pref.UpdateProxy};
                cfg.Save();
                if(stream!=null||stillJob!=null)EndLive();
                if(visionChoice!=null){
                    CancelCoach();
                    if(visionChoice.SelectedIndex==3&&chosen!=2)visionChoice.SelectedIndex=YoloCpu.Installed?4:VisionHost.Installed?1:0;
                    if(chosen!=pref.Mode)autoText.IsChecked=chosen==1&&Coach.DshPath()!=""&&!preview;
                }
                pref=cfg;timer.Stop();timer.Interval=TimeSpan.FromMinutes(pref.Minutes);if(pref.Sync&&!preview)timer.Start();UpdateLabel("设置已保存");Go(3);
            }catch(Exception ex){MessageBox.Show(ex.Message);}
        },true));
        b.Add(UpdatePanel());
        b.Add(Txt("数据与隐私",18,White,true,12));b.Add(Txt(db.Summary(),14,Mint,true,8));
        b.Add(Txt("OP.GG   ·   "+db.Scope+"\n腾讯国服   ·   "+db.Heroes.Count+" 条英雄资料，"+db.Gear.Count+" 条装备资料\n统计日期   "+db.SourceDay+"\n上次同步   "+db.Time,14,White,false,12));
        b.Add(Txt("榜单定时同步。实时教学须手动开启，仅采集游戏窗口，不写截图。内置视觉仅处理本机分区。DSH 只接收文字。保存设置时停止采集。",13,Grey,false,12));
        b.Add(Txt(VisionHost.Installed?"Qwen3-VL 2B 已安装  ·  按需加载，停止后释放显存":"未安装内置视觉组件  ·  OCR 仍可使用",13,Mint,true,12));
        b.Add(Row(Btn("查看统计",()=>Open(Db.Site)),Btn("国服资料",()=>Open("https://lol.qq.com/tft/"))));
        b.Add(Txt("\n让其他 AI 查询弈册",17,White,true,6));
        b.Add(Txt("支持 MCP 标准输入输出。可读版本、阵容、英雄和装备。无需启动桌面窗口。",13,Grey,false,12));
        b.Add(Btn("复制 MCP 配置",()=>{
            try{Clipboard.SetText(Db.Json().Serialize(new{mcpServers=new{tftcoach=new{command=Path.Combine(Db.Root,"TFTBridge.exe"),args=new[]{"--mcp"}}}}));UpdateLabel("已复制 MCP 配置");}
            catch(Exception ex){UpdateLabel(ex.Message);}
        }));
        b.Add(Txt("\n非官方个人工具，未获 Riot Games 背书。",12,Grey));
        host.Content=Split(Box(Scroll(form)),Box(Scroll(other)));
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

