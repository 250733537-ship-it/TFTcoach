using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Input;

partial class Desk {
    static void Outline(Canvas surface,Roi area,string name,string color,bool shop){
        if(area==null)return;
        double x=area.X*surface.Width,y=area.Y*surface.Height,w=area.W*surface.Width,h=area.H*surface.Height;
        var border=new Border{Width=w,Height=h,BorderBrush=ColorOf(color),BorderThickness=new Thickness(2),Background=ColorOf("#123FCDA8"),IsHitTestVisible=false};
        At(surface,border,x,y);
        if(shop)for(int i=1;i<5;i++)At(surface,new Border{Width=1.5,Height=h,Background=ColorOf(color),IsHitTestVisible=false},x+i*w/5,y);
        var tip=Pill(name,color,"#E20D1426",12);
        tip.IsHitTestVisible=false;At(surface,tip,x,y>=26?y-25:y+h+1);
    }
    void Calibrate(){
        if(latest==null)return;
        var pic=latest.Image;var draft=regions.Copy();
        var w=new Window{Owner=this,Title="校准识别区   ·   仅保存区域坐标",Background=ColorOf(Ink),FontFamily=FontFamily,
            Width=Math.Min(1160,SystemParameters.WorkArea.Width),Height=Math.Min(820,SystemParameters.WorkArea.Height),MinWidth=760,MinHeight=455,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var root=new DockPanel{Margin=new Thickness(16)};w.Content=root;
        var field=SelectList(HudMap.Labels,0,135);
        var hint=Txt("",13,Grey,false,9);
        var canvas=new Canvas{Width=1200,Height=1200.0*pic.PixelHeight/pic.PixelWidth,Background=new ImageBrush(pic),ClipToBounds=true,Cursor=Cursors.Cross};
        var autoHp=Small("自动定位生命",()=>{draft.Areas[3]=null;draft.AutoHealth=true;});
        string[] hints={"框住完整阶段，如 3-2。不要框入倒计时。","只框金币数字，留出三位数的宽度。","框住等级数字，避开升级经验分数。","自动模式跟随右侧自己的大号血量牌。手动拖框会固定区域，排名变化时可能读到别人。","横向框住五张牌底部的名称行，从首张左侧到末张右侧，四条竖线应对齐卡片间隙。",
            "框住己方棋盘的四排棋子，排除对手区域和备战席。","横向框住备战席的全部格子，避开底部商店和棋盘。","默认左侧装备栏。紧贴第一个格子的左上角和第十格右下角框选整列，避开羁绊和聊天。",
            "框住左侧羁绊的当前人数和名称，包含所有可能出现的行。避开装备栏和聊天区。"};
        Action repaint=()=>{
            canvas.Children.Clear();int idx=field.SelectedIndex;
            for(int i=0;i<draft.Areas.Length;i++)if(i!=idx)Outline(canvas,draft.Areas[i],HudMap.Labels[i],Grey,i==4);
            Outline(canvas,draft.Areas[idx],HudMap.Labels[idx],Mint,idx==4);
            autoHp.Visibility=idx==3?Visibility.Visible:Visibility.Collapsed;
            hint.Text=hints[idx]+(draft.Areas[idx]!=null?"":idx==3&&draft.AutoHealth?"   自动定位中":"   当前未启用");
        };
        autoHp.Click+=(s,e)=>repaint();
        field.SelectionChanged+=(s,e)=>repaint();
        var heading=new DockPanel();
        DockAt(heading,Btn("保存区域",()=>{try{draft.Save();regions=draft;w.DialogResult=true;}catch(Exception ex){hint.Text=ex.Message;}},true),Dock.Right);
        heading.Children.Add(Row(field,Small("禁用此项",()=>{draft.Areas[field.SelectedIndex]=null;if(field.SelectedIndex==3)draft.AutoHealth=false;repaint();}),autoHp,Small("全部恢复默认",()=>{draft=new HudMap();repaint();}),Label("  选择字段，在图中拖框",13,Mint)));
        DockAt(root,heading,Dock.Top,8);DockAt(root,hint);
        root.Children.Add(new Viewbox{Child=canvas,Stretch=Stretch.Uniform});
        Point? start=null;Roi previous=null;
        Func<Point,Roi> region=p=>{
            var a=start.Value;double x=Math.Max(0,Math.Min(canvas.Width,p.X)),y=Math.Max(0,Math.Min(canvas.Height,p.Y));
            return new Roi(Math.Min(a.X,x)/canvas.Width,Math.Min(a.Y,y)/canvas.Height,Math.Abs(a.X-x)/canvas.Width,Math.Abs(a.Y-y)/canvas.Height);
        };
        canvas.MouseLeftButtonDown+=(s,e)=>{start=e.GetPosition(canvas);previous=draft.Areas[field.SelectedIndex];canvas.CaptureMouse();};
        canvas.MouseMove+=(s,e)=>{if(start.HasValue){draft.Areas[field.SelectedIndex]=region(e.GetPosition(canvas));repaint();}};
        canvas.MouseLeftButtonUp+=(s,e)=>{
            if(!start.HasValue)return;var r=region(e.GetPosition(canvas));
            draft.Areas[field.SelectedIndex]=r.Ok()?r:previous;start=null;canvas.ReleaseMouseCapture();repaint();
        };
        canvas.LostMouseCapture+=(s,e)=>{if(start.HasValue){draft.Areas[field.SelectedIndex]=previous;start=null;repaint();}};
        repaint();bool hidden=overlay!=null;if(hidden)overlay.Hide();
        bool ok=w.ShowDialog()==true;if(overlay!=null&&hidden)overlay.Show();
        if(ok&&stream==null&&latest!=null)Still(false,true);
    }
}
