using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Data;
using System.Windows.Input;

partial class Desk {
    int catalogPage=1,returnPage;
    Button[] primary;
    Button preferences;
    Border updateDot,sectionDot;
    // Uniform 24-unit stroke icons keep the navigation independent of emoji fonts.
    const string ChartIcon="M4,20 L4,12 L8,12 L8,20 Z M10,20 L10,4 L14,4 L14,20 Z M16,20 L16,8 L20,8 L20,20 Z";
    const string ScreenIcon="M3,4 H21 V17 H3 Z M8,21 H16 M12,17 V21 M7,11 H9 L11,8 L14,13 L16,10 H18";
    const string BookIcon="M12,6 Q7,3 2,5 V19 Q7,17 12,20 Q17,17 22,19 V5 Q17,3 12,6 V20";
    const string ReviewIcon="M3,4 V10 H9 M3,10 A9,9 0 1 1 5,18 M12,7 V12 L16,14";
    const string SyncIcon="M21,4 V10 H15 M3,20 V14 H9 M21,10 A9,9 0 0 0 5,6 M3,14 A9,9 0 0 0 19,18";
    const string GearIcon="M10,2 H14 L14.7,4.5 L17,5.5 L19.2,4.4 L21.5,8.1 L19.5,10 V14 L21.5,15.9 L19.2,19.6 L17,18.5 L14.7,19.5 L14,22 H10 L9.3,19.5 L7,18.5 L4.8,19.6 L2.5,15.9 L4.5,14 V10 L2.5,8.1 L4.8,4.4 L7,5.5 L9.3,4.5 Z M15.5,12 A3.5,3.5 0 1 1 8.5,12 A3.5,3.5 0 1 1 15.5,12";
    const string VideoIcon="M3,5 H16 V19 H3 Z M16,10 L22,6 V18 L16,14";
    const string SlidersIcon="M3,5 H8 M12,5 H21 M3,12 H14 M18,12 H21 M3,19 H6 M10,19 H21 M8,3 H12 V7 H8 Z M14,10 H18 V14 H14 Z M6,17 H10 V21 H6 Z";
    const string LinkIcon="M9,14 L15,8 M8,7 L11,4 A6,6 0 0 1 20,13 L17,16 M16,17 L13,20 A6,6 0 0 1 4,11 L7,8";
    const string ShieldIcon="M12,2 Q16,5 21,5 V11 Q21,18 12,22 Q3,18 3,11 V5 Q8,5 12,2 Z M8,12 L11,15 L16,9";

    static Button IconButton(string caption,string path,Action click,bool side=false){
        var button=Btn(caption,click);
        button.Background=Brushes.Transparent;button.Foreground=ColorOf(Grey);
        button.Padding=new Thickness(side?14:12,0,side?14:12,0);
        button.Height=side?44:37;button.Margin=new Thickness(0,0,4,0);
        var symbol=new System.Windows.Shapes.Path{Data=Geometry.Parse(path),StrokeLineJoin=PenLineJoin.Round,
            StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,StrokeThickness=1.8};
        symbol.SetBinding(System.Windows.Shapes.Path.StrokeProperty,new Binding("Foreground"){Source=button});
        var area=new Canvas{Width=24,Height=24};area.Children.Add(symbol);
        var icon=new Viewbox{Child=area,Width=18,Height=18,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,8,0)};
        var label=new TextBlock{Text=caption,VerticalAlignment=VerticalAlignment.Center,FontSize=14,FontWeight=FontWeights.SemiBold};
        var content=Row(icon,label);
        if(side)content.Width=141;
        button.Content=content;button.Tag=label;
        System.Windows.Automation.AutomationProperties.SetName(button,caption);
        return button;
    }
    static void Highlight(Button button,bool selected){
        button.Background=selected?ColorOf("#15383F"):Brushes.Transparent;
        button.Foreground=ColorOf(selected?Mint:Grey);
    }
    void BuildNavigation(DockPanel root){
        var head=new DockPanel();
        var symbol=new System.Windows.Shapes.Path{Data=Geometry.Parse("M12,1 L22,7 V18 L12,24 L2,18 V7 Z M12,6 L6,10 V16 L12,20 L18,16 V10 Z M12,9 L16,13 L12,17 L8,13 Z"),
            Fill=ColorOf(Mint),Width=24,Height=25,VerticalAlignment=VerticalAlignment.Center};
        var brand=Row(symbol,Txt("  弈册",22,White,true));
        brand.VerticalAlignment=VerticalAlignment.Center;
        brand.Margin=new Thickness(0,0,25,0);brand.ToolTip="弈册  "+AppVersion.Number;
        DockAt(head,brand,Dock.Left);
        preferences=IconButton("设置",GearIcon,()=>{
            if(page==4)Go(returnPage);
            else OpenSettings(available!=null?SettingTab.Updates:tab);
        });
        preferences.Margin=new Thickness(0);
        preferences.ToolTip="设置    Ctrl + ,";
        updateDot=new Border{Height=7,Width=7,CornerRadius=new CornerRadius(4),Background=ColorOf(Gold),IsHitTestVisible=false,
            HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(0,4,3,0),Visibility=Visibility.Collapsed};
        var actions=new Grid();actions.Children.Add(preferences);actions.Children.Add(updateDot);
        DockAt(head,actions,Dock.Right);
        sync=IconButton("同步榜单",SyncIcon,Refresh);
        sync.Background=ColorOf(PanelBg);sync.Foreground=ColorOf(White);
        sync.Margin=new Thickness(0,0,8,0);
        DockAt(head,sync,Dock.Right);
        primary=new[]{
            IconButton("阵容榜单",ChartIcon,()=>Go(0)),
            IconButton("实时教学",ScreenIcon,()=>Go(5)),
            IconButton("分析与复盘",ReviewIcon,()=>Go(3)),
            IconButton("英雄与装备",BookIcon,()=>Go(catalogPage))
        };
        head.Children.Add(Row(primary));
        DockAt(root,head,Dock.Top,12);
        DockAt(root,new Border{Height=1,Background=ColorOf("#21334D")},Dock.Top,14);

        var footer=new DockPanel{Margin=new Thickness(0,9,0,0),MinHeight=22};
        liveTop=Small("停止采集",EndLive);liveTop.Background=ColorOf("#924637");DockAt(footer,liveTop,Dock.Right);
        recordTop=Small("停止录像",StopRecording);recordTop.Background=ColorOf("#A23850");DockAt(footer,recordTop,Dock.Right);
        scope.VerticalAlignment=status.VerticalAlignment=VerticalAlignment.Center;
        scope.Margin=new Thickness(14,0,2,0);scope.TextWrapping=TextWrapping.NoWrap;
        DockAt(footer,scope,Dock.Right);
        status.TextWrapping=TextWrapping.NoWrap;status.TextTrimming=TextTrimming.CharacterEllipsis;
        footer.Children.Add(status);DockAt(root,footer,Dock.Bottom);
        PreviewKeyDown+=(s,e)=>{
            if(Keyboard.Modifiers==ModifierKeys.Control&&e.Key==Key.OemComma){
                OpenSettings(tab);e.Handled=true;
            }else if(page==4&&e.Key==Key.Escape&&Keyboard.Modifiers==ModifierKeys.None&&
                !((e.OriginalSource as ComboBox)!=null&&((ComboBox)e.OriginalSource).IsDropDownOpen)){
                Go(returnPage);e.Handled=true;
            }
        };
    }
    void HighlightNavigation(){
        int index=page==0?0:page==5?1:page==3?2:page==4?-1:3;
        for(int i=0;i<primary.Length;i++)Highlight(primary[i],i==index);
        Highlight(preferences,page==4);
    }
    void UpdateActivity(){
        liveTop.Visibility=stream!=null&&page!=5?Visibility.Visible:Visibility.Collapsed;
        recordTop.Visibility=recordJob!=null&&page!=5?Visibility.Visible:Visibility.Collapsed;
        scope.Visibility=page==0&&stream==null&&recordJob==null?Visibility.Visible:Visibility.Collapsed;
    }
    void UpdateBadge(){
        if(updateDot!=null)updateDot.Visibility=available==null?Visibility.Collapsed:Visibility.Visible;
        if(sectionDot!=null)sectionDot.Visibility=available==null?Visibility.Collapsed:Visibility.Visible;
        if(available!=null)preferences.ToolTip="发现 "+available.version+"，在设置中查看更新";
        else preferences.ToolTip="设置    Ctrl + ,";
        if(settingsTabs!=null)settingsTabs[(int)SettingTab.Updates].ToolTip=available==null?"自动同步与软件更新":"可更新至 "+available.version;
    }
}
