using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media.Imaging;
using System.Windows.Input;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.IO;

partial class Desk {
    const string Dark="#101C30", Muted="#91A7C3";
    static readonly string[] Rarity={"#92A7C1","#9CAEC4","#4FD394","#60A7FF","#D291FC","#FFCA63","#FB886B"};
    static string BorderColor(Entry e){return e==null?Muted:Rarity[Math.Max(0,Math.Min(e.Cost,Rarity.Length-1))];}
    static string RankColor(string tier){return tier=="S"?"#FF917B":tier=="A"?Gold:tier=="B"?Mint:tier=="C"?"#7CB8FF":Muted;}
    static TextBlock Label(string s,int size,string color,bool bold=false){
        var t=Txt(s,size,color,bold);t.VerticalAlignment=VerticalAlignment.Center;t.TextWrapping=TextWrapping.NoWrap;
        t.TextTrimming=TextTrimming.CharacterEllipsis;return t;
    }
    static Border Pill(string title,string color,string bg,int size=12){
        return new Border{Child=Label(title,size,color,true),Background=ColorOf(bg),CornerRadius=new CornerRadius(5),Padding=new Thickness(7,2,7,2),VerticalAlignment=VerticalAlignment.Center};
    }
    static Button Small(string title,Action act,bool on=false){
        var b=Btn(title,act,on);b.FontSize=12;b.Padding=new Thickness(9,5,9,5);b.Margin=new Thickness(0,0,5,0);b.Height=29;
        return b;
    }
    static void Spaced(Panel p,FrameworkElement el,double right=0,double bottom=0){
        el.Margin=new Thickness(0,0,right,bottom);p.Children.Add(el);
    }
    static string Tooltip(Entry x,string name){
        if(x==null)return name;
        return x.Name+"   "+x.Info+(String.IsNullOrEmpty(x.Role)?"":"\n"+x.Role+"   射程 "+x.Range)+"\n"+x.Detail;
    }
    static void Tip(FrameworkElement el,string text){
        el.ToolTip=new ToolTip{Content=Txt(text,13,White),MaxWidth=335,Padding=new Thickness(12,9,12,9),Background=ColorOf("#111B2D"),BorderBrush=ColorOf("#476388"),Foreground=ColorOf(White)};
        ToolTipService.SetInitialShowDelay(el,150);ToolTipService.SetShowDuration(el,18000);
    }
    static Brush Surface(BitmapSource bmp){
        var brush=new ImageBrush(bmp){Stretch=Stretch.UniformToFill,AlignmentY=AlignmentY.Center};brush.Freeze();return brush;
    }
    static Border Tile(Entry x,string name,int size,bool item=false,bool tip=true){
        var bmp=IconBank.Get(x);
        var b=new Border{Height=size,Width=size,CornerRadius=new CornerRadius(size>40?8:4),VerticalAlignment=VerticalAlignment.Center,
            BorderThickness=new Thickness(item?1:1.6),BorderBrush=ColorOf(item?"#50627E":BorderColor(x)),
            Background=bmp==null?ColorOf("#2A405F"):Surface(bmp),SnapsToDevicePixels=true};
        RenderOptions.SetBitmapScalingMode(b,BitmapScalingMode.HighQuality);
        if(bmp==null){
            var letter=Label(String.IsNullOrEmpty(name)?"?":name.Substring(0,1),Math.Min(17,size/2),White,true);
            letter.HorizontalAlignment=HorizontalAlignment.Center;b.Child=letter;
        }
        if(tip)Tip(b,Tooltip(x,name));return b;
    }
    static Entry GearOf(Snapshot snap,string name){return snap.Gear.FirstOrDefault(x=>x.Name==name);}
    // Each row shows the complete roster as well as the independently sortable statistics.
    static Grid LineGrid(){
        var g=new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
        foreach(var col in new[]{72,70,54,76})g.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(col)});
        return g;
    }
    static void AddCol(Grid g,int i,FrameworkElement el){
        Grid.SetColumn(el,i);el.VerticalAlignment=VerticalAlignment.Center;
        if(i!=0)el.HorizontalAlignment=HorizontalAlignment.Right;g.Children.Add(el);
    }
    static Grid TableHeader(){
        var g=LineGrid();g.Margin=new Thickness(11,0,32,5);
        string[] titles={"阵容与成员","前四率","登顶率","均名","场次"};
        for(int i=0;i<5;i++)AddCol(g,i,Label(titles[i],12,Muted));
        return g;
    }
    StackPanel TeamRow(Team t){
        var root=new StackPanel{Tag=t,Cursor=Cursors.Hand};
        var g=LineGrid();
        var name=Label(t.Name,15,White,true);name.ToolTip=t.Name;
        var title=new DockPanel();var rank=Pill(t.Tier,RankColor(t.Tier),"#0C192D",13);rank.Margin=new Thickness(0,0,10,0);DockAt(title,rank,Dock.Left);title.Children.Add(name);
        AddCol(g,0,title);AddCol(g,1,Label(t.Top4.ToString("0.##")+"%",14,Mint,true));
        AddCol(g,2,Label(t.Win.ToString("0.##")+"%",13,Gold));AddCol(g,3,Label(t.Avg.ToString("F2"),13,White));
        AddCol(g,4,Label(t.Games.ToString("N0"),13,Grey));
        Spaced(root,g,0,6);
        var icons=new StackPanel{Orientation=Orientation.Horizontal};
        for(int i=0;i<t.Units.Length;i++){
            var h=Formations.Hero(db,t.Units[i],Formations.KeyAt(t,i));var b=Tile(h,t.Units[i],30,false,false);
            b.ToolTip=t.Units[i]+(h==null?"":"    "+h.Info);
            ToolTipService.SetInitialShowDelay(b,120);Spaced(icons,b,4);
        }
        var lower=new DockPanel();
        var plan=Label(t.Plan,12,Grey);DockAt(lower,plan,Dock.Right);
        lower.Children.Add(new Viewbox{Child=icons,StretchDirection=StretchDirection.DownOnly,Stretch=Stretch.Uniform,HorizontalAlignment=HorizontalAlignment.Left,Height=30});
        root.Children.Add(lower);return root;
    }

    sealed class ViewState {
        public Board[] Stages=new Board[3];
        public bool[] Manual=new bool[3];
        public int Active=2,Marked=-1;
        public Board Current {get{return Stages[Active];}}
        public ViewState(Team t,Snapshot snap){
            if(t.Layout!=null){
                if(t.Layout.Early!=null)Stages[0]=t.Layout.Early.Copy();
                if(t.Layout.Middle!=null)Stages[1]=t.Layout.Middle.Copy();
                Stages[2]=t.Layout.Final.Copy();
            }else Stages[2]=Formations.Estimate(snap,t);
        }
    }
    Dictionary<string,ViewState> boards=new Dictionary<string,ViewState>();
    readonly Dictionary<string,DateTime> requests=new Dictionary<string,DateTime>();
    readonly HashSet<string> pending=new HashSet<string>();
    static readonly string[] stages={"前期","中期","成型"};
    // Geometry in 480 device-independent units. Rows are staggered by half a cell.
    static System.Windows.Shapes.Polygon Hex(double w,double h,Brush fill,string stroke,double thickness){
        var hex=new System.Windows.Shapes.Polygon{
            Points=new PointCollection{ new Point(w/2,0),new Point(w,h/4),new Point(w,3*h/4),new Point(w/2,h),new Point(0,3*h/4),new Point(0,h/4)},
            Fill=fill,Stroke=ColorOf(stroke),StrokeThickness=thickness,StrokeLineJoin=PenLineJoin.Round,SnapsToDevicePixels=true
        };
        RenderOptions.SetBitmapScalingMode(hex,BitmapScalingMode.HighQuality);return hex;
    }
    static void At(Canvas c,UIElement x,double left,double top){Canvas.SetLeft(x,left);Canvas.SetTop(x,top);c.Children.Add(x);}
    static FrameworkElement Terrain(Snapshot snap,Board board,int selectedCell,Action<int> click,bool mini){
        var canvas=new Canvas{Width=480,Height=240,Background=ColorOf("#0E192A"),ClipToBounds=true};
        for(int i=0;i<28;i++){
            int cell=i,r=i/7,col=i%7;
            var p=board.Pieces.FirstOrDefault(x=>x.Index()==cell);
            var hero=p==null?null:Formations.Hero(snap,p.Name,p.Key);
            var bmp=IconBank.Get(hero);
            double x0=2+col*64+(r%2)*32,y0=3+55*r;
            bool marked=cell==selectedCell;
            var fill=bmp==null?ColorOf(p==null?(selectedCell>=0?"#1A3745":r%2==0?"#1D304A":"#1B2D46"):"#375272"):Surface(bmp);
            var hex=Hex(60,68,fill,marked?"#FFFFFF":p==null?"#2D4662":p.Estimated?"#FF9763":BorderColor(hero),p==null?1.2:marked?4:2.6);
            if(click!=null){hex.Cursor=Cursors.Hand;hex.MouseLeftButtonUp+=(s,e)=>{e.Handled=true;click(cell);};}
            At(canvas,hex,x0,y0);
            if(p==null)continue;
            Tip(hex,Tooltip(hero,p.Name)+"\n第 "+(r+1)+" 排 · 第 "+(col+1)+" 格"+(p.Estimated?"   本地补位":"")+(p.Extra?"   额外单位":""));
            var tag=Label(p.Name,p.Name.Length>=5?11:12,White,true);tag.HorizontalAlignment=HorizontalAlignment.Center;
            var cap=new Border{Background=ColorOf(marked?"#086F76":"#E00B1221"),CornerRadius=new CornerRadius(4),Width=60,Height=18,IsHitTestVisible=false,Child=new Viewbox{StretchDirection=StretchDirection.DownOnly,Child=tag}};
            At(canvas,cap,x0,y0+43);
            if(p.Estimated||p.Extra){
                var special=Pill(p.Estimated?"补":"＋",p.Estimated?"#FFDABC":White,p.Estimated?"#A2461A":"#436487",10);
                special.Padding=new Thickness(4,0,4,0);special.IsHitTestVisible=false;At(canvas,special,x0+43,y0+3);
            }
        }
        return new Border{CornerRadius=new CornerRadius(8),ClipToBounds=true,Background=ColorOf("#0E192A"),
            Child=new Viewbox{Child=canvas,Stretch=Stretch.Uniform,MaxHeight=mini?205:248,HorizontalAlignment=HorizontalAlignment.Center}};
    }
    static FrameworkElement Loadouts(Snapshot snap,Team t,bool mini){
        var list=new StackPanel();
        for(int i=0;i<t.Units.Length;i++){
            string[] items=Formations.Loadout(t,i);if(items.Length==0)continue;
            var h=Formations.Hero(snap,t.Units[i],Formations.KeyAt(t,i));
            var line=new DockPanel();
            var portrait=Tile(h,t.Units[i],mini?28:33);
            portrait.Margin=new Thickness(0,0,7,0);DockAt(line,portrait,Dock.Left);
            string name=t.Units[i];var n=Label(name,mini?12:13,White,true);
            n.Width=mini?65:76;n.ToolTip=name;DockAt(line,n,Dock.Left);
            var gear=new UniformGrid{Rows=1,Columns=Math.Max(3,items.Length)};
            foreach(string s in items){
                var g=GearOf(snap,s);var cell=new DockPanel();var tile=Tile(g,s,mini?25:28,true,false);tile.Margin=new Thickness(0,0,4,0);
                DockAt(cell,tile,Dock.Left);
                var txt=Txt(s,mini?10:12,"#DAE6FA");txt.VerticalAlignment=VerticalAlignment.Center;txt.Margin=new Thickness(0,0,4,0);
                if(mini)txt.Visibility=Visibility.Collapsed;
                cell.Children.Add(txt);Tip(cell,Tooltip(g,s));gear.Children.Add(cell);
            }
            line.Children.Add(gear);Spaced(list,line,0,mini?5:7);
        }
        return list;
    }
    static string Caption(Team t,Board b,bool manual){
        int missing=b.Pieces.Count(x=>x.Estimated);
        string msg=t.Layout==null?"本地推算 · 按射程和职业排布":missing>0?"OP.GG 相近阵容 · 本地补位 "+string.Join("、",b.Pieces.Where(p=>p.Estimated).Select(p=>p.Name)):"OP.GG 站位样例";
        return (manual?"已调位   /   ":"")+msg;
    }
    static FrameworkElement SummaryLine(Team t,bool mini){
        var row=Row(Label("前四 "+t.Top4.ToString("0.##")+"%",13,Mint,true),Label("    登顶 "+t.Win.ToString("0.##")+"%",13,Gold,true),Label("    均名 "+t.Avg.ToString("F2")+"    "+t.Games.ToString("N0")+" 场",13,Grey));
        return new Viewbox{Child=row,HorizontalAlignment=HorizontalAlignment.Left,StretchDirection=StretchDirection.DownOnly,Height=mini?18:22};
    }
    static FrameworkElement TraitList(Team t){
        var p=new WrapPanel();
        foreach(string s in t.Traits)Spaced(p,Pill(s,"#C4D7EF","#243755",11),5,4);
        return p;
    }
    StackPanel Details(Team t,ViewState state,bool mini){
        var snap=db;
        // A refreshed guide may drop an early stage after a user edited it.
        if(state.Current==null){state.Active=2;state.Marked=-1;}
        var panel=new StackPanel();var a=panel.Children;
        var head=new DockPanel();
        if(!mini){
            var buttons=Row(Small("置顶小窗",()=>Pin(t,state),true),Small("分析",()=>Go(3)),Small("原站",()=>Open(Db.DetailUrl(snap,t))));
            DockAt(head,buttons,Dock.Right);
        }
        var title=Label(t.Name,mini?18:21,White,true);title.ToolTip=t.Name+"   "+t.Plan;head.Children.Add(title);
        a.Add(head);Spaced(panel,SummaryLine(t,mini),0,mini?6:9);
        if(!mini)Spaced(panel,TraitList(t),0,6);
        if(!mini)Spaced(panel,AugmentRow(t),0,8);
        var b=state.Current;int stage=state.Active;
        if(!mini){
            var bar=new DockPanel();
            var controls=Row(Small("换边",()=>{b.Flip();state.Manual[stage]=true;state.Marked=-1;Redraw(t,state);}),Small("还原",()=>{
                state.Stages[stage]=new ViewState(t,snap).Stages[stage];state.Manual[stage]=false;state.Marked=-1;Redraw(t,state);
            }));
            DockAt(bar,controls,Dock.Right);
            var levels=Row();
            for(int i=0;i<3;i++){
                int index=i;
                if(state.Stages[i]==null)continue;
                var tab=Small(stages[i]+" "+state.Stages[i].Level,()=>{
                    state.Active=index;state.Marked=-1;Redraw(t,state);
                },i==stage);
                tab.ToolTip="查看 "+state.Stages[i].Level+" 级样例";
                levels.Children.Add(tab);
            }
            bar.Children.Add(levels);Spaced(panel,bar,0,7);
        }else a.Add(Txt(stages[stage]+"  ·  "+b.Level+" 级    "+t.Plan,12,Gold,false,6));
        Action<int> act=cell=>{
            if(state.Marked<0){
                if(!b.Pieces.Any(p=>p.Index()==cell))return;state.Marked=cell;
            }else{
                if(state.Marked!=cell){b.Swap(state.Marked,cell);state.Manual[stage]=true;}
                state.Marked=-1;
            }
            Redraw(t,state);
        };
        a.Add(Terrain(snap,b,state.Marked,mini?null:act,mini));
        var source=new DockPanel{Margin=new Thickness(0,5,0,6)};
        string msg=Caption(t,b,state.Manual[stage]);
        if(t.Layout!=null && !mini && !state.Manual[stage] && !b.Pieces.Any(x=>x.Estimated))msg+="   ·   "+t.Layout.Scope;
        if(!mini){
            var refresh=Small(pending.Contains(t.Id)?"读取中":"更新站位",()=>GetGuide(t,true));refresh.IsEnabled=!pending.Contains(t.Id);
            refresh.Padding=new Thickness(7,2,7,2);refresh.Height=24;refresh.Margin=new Thickness(3,0,0,0);
            DockAt(source,refresh,Dock.Right);
        }
        var label=Txt(msg,12,b.Pieces.Any(x=>x.Estimated)?Gold:Grey);
        label.VerticalAlignment=VerticalAlignment.Center;
        label.ToolTip=t.Layout==null?"尚无匹配样例，点更新站位可重试":t.Layout.Day+" · "+t.Layout.Scope+"。样例位置与榜单统计口径可能不同。";
        source.Children.Add(label);a.Add(source);
        if(!mini){
            var hint=state.Marked==-1?"上方为前排。点棋子，再点目标格调位。":"已选 "+b.Pieces.First(x=>x.Index()==state.Marked).Name+"，点击目标格或再点一次取消。";
            if(b.Pieces.Any(p=>p.Extra))hint+="   ＋ 额外单位";
            a.Add(Txt(hint,12,state.Marked==-1?Muted:Mint,false,8));
        }
        a.Add(Txt((stage==2?"成型装备":"成型装备参考")+(mini?"":"     ·     悬停查看合成"),mini?12:13,Gold,true,6));
        a.Add(Loadouts(snap,t,mini));

        return panel;
    }
    void Redraw(Team t,ViewState state){
        var old=info.VerticalOffset;
        info.Content=Details(t,state,false);info.ScrollToVerticalOffset(old);
    }
    void ShowTeam(){
        var t=selected;
        ViewState state;
        if(!boards.TryGetValue(t.Id,out state))boards[t.Id]=state=new ViewState(t,db);
        state.Marked=-1;info.Content=Details(t,state,false);info.ScrollToHome();
        DateTime last;
        if(!preview&&!busy&&pref.Sync&&!state.Manual.Any(x=>x)
            && (t.Layout==null||t.Layout.Day!=DateTime.Today.ToString("yyyy-MM-dd"))
            && (!requests.TryGetValue(t.Id,out last)||(DateTime.Now-last).TotalMinutes>=30))GetGuide(t,false);
    }
    async void GetGuide(Team t,bool manual){
        // 窗口构造期间也会调用本方法，此时 WPF 同步上下文尚未建立，
        // await 之后的续体会落到线程池；所有触碰 UI 的工作都必须调度回 Dispatcher。
        if(busy){if(manual)UpdateLabel("榜单同步中，请稍后再更新站位");return;}
        if(!pending.Add(t.Id))return;
        Snapshot target=db;
        requests[t.Id]=DateTime.Now;
        if(selected==t)Redraw(t,boards[t.Id]);
        string result=null;
        try{
            if(!manual)await Task.Delay(600);
            if(!manual){
                bool abandon=false;
                Dispatcher.Invoke(new Action(()=>{
                    if(page!=0||selected!=t||!pref.Sync){requests.Remove(t.Id);abandon=true;}
                }));
                if(abandon)return;
            }
            var guide=await Task.Run(()=>Formations.ReadGuide(target,t,Db.Download(Db.DetailUrl(target,t),"OP.GG 站位")));
            Dispatcher.Invoke(new Action(()=>{
                if(db!=target||busy)return;
                t.Layout=guide;
                ViewState prior;
                if(boards.TryGetValue(t.Id,out prior)){
                    var next=new ViewState(t,db);
                    next.Active=next.Stages[prior.Active]!=null?prior.Active:2;
                    for(int i=0;i<3;i++)if(prior.Manual[i]){next.Manual[i]=true;next.Stages[i]=prior.Stages[i];}
                    boards[t.Id]=next;
                }
                Db.Save(Db.Cache,Db.Json().Serialize(target));
                if(manual)result="已更新站位，手动调位可点还原查看原图";
            }));
        }catch(Formations.NoSampleException ex){
            result=ex.Message+(t.Layout==null?"，保留当前棋盘和本地推算":"，保留已有站位");
        }catch(Exception ex){if(manual||t.Layout==null)result="站位更新失败，保留当前棋盘  "+ex.GetBaseException().Message;}
        finally{
            try{
                Dispatcher.Invoke(new Action(()=>{
                    pending.Remove(t.Id);
                    if(page==0&&rows.SelectedItem!=null&&db==target&&selected==t&&boards.ContainsKey(t.Id))Redraw(t,boards[t.Id]);
                    if(result!=null&&page==0&&selected==t)UpdateLabel(result);
                }));
            }catch{}
        }
    }
    void Pin(Team t,ViewState state){
        if(pin!=null)pin.Close();
        state.Marked=-1;Redraw(t,state);
        pin=new Window{Title="弈册  ·  赛前快照  "+db.Patch,Width=380,Height=555,MinWidth=300,MinHeight=180,Topmost=true,
            Background=ColorOf(PanelBg),FontFamily=FontFamily,Content=Box(Scroll(Details(t,state,true)),14)};
        pin.Closed+=(s,e)=>pin=null;pin.Show();
    }
    readonly string[] catalogSearch={"",""};
    void CatalogPage(bool hero){
        var pane=new DockPanel();
        var bar=new DockPanel();
        var heroes=Btn("英雄图鉴",()=>Go(1));var gear=Btn("装备合成",()=>Go(2));
        Active(heroes,hero);Active(gear,!hero);
        DockAt(bar,Row(heroes,gear),Dock.Left);
        var count=Label("",13,Grey);count.Margin=new Thickness(12,0,0,0);
        DockAt(bar,count,Dock.Right);
        int index=hero?0:1;
        var input=new TextBox{MaxLength=80,Text=catalogSearch[index],Padding=new Thickness(12,7,12,7),VerticalContentAlignment=VerticalAlignment.Center};
        var hint=Label(hero?"搜索英雄、羁绊或定位":"搜索装备名称或合成散件，例如「大剑 拳套」",13,Muted);
        hint.Margin=new Thickness(13,0,8,0);hint.IsHitTestVisible=false;
        var search=new Grid{Margin=new Thickness(6,0,0,0)};search.Children.Add(input);search.Children.Add(hint);
        bar.Children.Add(search);DockAt(pane,bar,Dock.Top,12);
        var stack=new StackPanel();var sc=Scroll(stack);pane.Children.Add(sc);
        Action render=()=>{
            stack.Children.Clear();sc.ScrollToTop();catalogSearch[index]=input.Text;
            hint.Visibility=input.Text==""?Visibility.Visible:Visibility.Collapsed;
            var matches=(hero?db.Heroes:db.Gear).Where(x=>Db.Has(x.Name+" "+x.Info+" "+x.Role,input.Text))
                .OrderByDescending(x=>x.Info.Length>0).ThenBy(x=>hero&&x.Cost==0?10:x.Cost).ThenBy(x=>x.Name);
            foreach(var x in matches){
                var body=new DockPanel();
                var photo=Tile(x,x.Name,hero?66:54,!hero);photo.Margin=new Thickness(0,0,16,0);DockAt(body,photo,Dock.Left);
                var p=new StackPanel();var header=Row(Label(x.Name,17,White,true));
                if(hero){
                    var badge=Pill(x.Cost>0?x.Cost+" 费":"额外单位",BorderColor(x),Dark);
                    badge.Margin=new Thickness(12,0,10,0);header.Children.Add(badge);
                    header.Children.Add(Label(x.Info.Substring(x.Info.IndexOf("费")+1).Trim()+"     "+x.Role+(x.Range>0?"  ·  射程 "+x.Range:""),13,Grey));
                }else if(!String.IsNullOrWhiteSpace(x.Info)){
                    var parts=x.Info.Split(new[]{" + "},StringSplitOptions.RemoveEmptyEntries);
                    for(int j=0;j<parts.Length;j++){
                        var symbol=Label(j==0?"    =    ":"   +   ",16,Gold,true);header.Children.Add(symbol);
                        var tile=Tile(GearOf(db,parts[j]),parts[j],30,true);Spaced(header,tile,6);header.Children.Add(Label(parts[j],14,Mint));
                    }
                }
                Spaced(p,header,0,5);p.Children.Add(Txt(x.Detail,14,"#C6D6E9"));
                body.Children.Add(p);Spaced(stack,Box(body,14),10,8);
            }
            count.Text=stack.Children.Count+(hero?" 名英雄":" 件装备");
            if(stack.Children.Count==0)stack.Children.Add(Txt("没有匹配项，试试更短的关键词。"));
        };
        input.TextChanged+=(s,e)=>render();render();host.Content=pane;
    }
}
