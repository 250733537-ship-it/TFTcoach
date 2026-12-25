using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

partial class Desk {
    Readout recentPrep;
    DateTime recentAt;
    string prepVersion="";
    bool Recent(){
        return stream!=null&&recentPrep!=null&&(DateTime.UtcNow-recentAt).TotalSeconds<105&&prepVersion==db.Set+"/"+db.Patch;
    }
    Readout DraftContext(Readout state){
        if(state==null||!state.Draft||!Recent())return state;
        var r=recentPrep.Copy();r.Augments=state.Augments;r.Obscured=true;return r;
    }
    FrameworkElement AugmentRow(Team t){
        var row=new DockPanel();
        DockAt(row,Small("三选一",()=>CompareAugments(t,null)),Dock.Right);
        var lead=Label("适配海克斯",13,Gold,true);lead.Margin=new Thickness(0,0,9,0);
        DockAt(row,lead,Dock.Left);
        var wrap=new WrapPanel{VerticalAlignment=VerticalAlignment.Center};row.Children.Add(wrap);
        var picks=AugmentBook.For(db).Rank(db,t,null);
        foreach(var p in picks){
            var chip=Pill(p.Card.Name,p.Card.Tier==3?"#D5BAFF":p.Card.Tier==2?Gold:"#CADEF8",Dark,13);
            chip.Cursor=Cursors.Hand;chip.MouseLeftButtonUp+=(s,e)=>CompareAugments(t,null);
            Tip(chip,p.Card.Grade+" · "+p.Card.Name+"\n"+p.Card.Text+"\n\n"+p.Reason+"\n按阵容与效果推断，无单项胜率。");
            Spaced(wrap,chip,5,2);
        }
        if(picks.Count==0)wrap.Children.Add(Txt("请同步本版国服资料",12,Grey));
        return row;
    }
    static FrameworkElement PickRow(AugmentPick pick,int i,bool compact,bool detailed,bool partial){
        var block=new StackPanel();
        string accent=i==0&&!pick.Uncertain?Mint:i==1?Gold:Grey;
        string label=pick.Uncertain?"看条件":partial?"已读":i==0?"优先":i==1?"备选":"次选";
        var head=new DockPanel();
        DockAt(head,Pill(pick.Card.Grade,pick.Card.Tier==3?"#D5BAFF":pick.Card.Tier==2?Gold:Grey,Dark),Dock.Right);
        head.Children.Add(Txt(label+"    "+pick.Title,compact?14:15,accent,true,3));
        block.Children.Add(head);
        block.Children.Add(Txt(pick.Reason,compact?12:14,White,false,4));
        if(detailed)block.Children.Add(Txt(pick.Card.Text,13,Grey,false,4));
        Tip(block,pick.Card.Text);
        return new Border{Child=block,Padding=new Thickness(compact?6:10,compact?3:7,8,3),Margin=new Thickness(0,0,0,6),
            CornerRadius=new CornerRadius(7),Background=ColorOf(i==0&&!pick.Uncertain?"#15373D":Dark)};
    }
    FrameworkElement DraftPanel(LiveAdvice plan,Readout r,bool compact){
        var stack=new StackPanel();var a=stack.Children;
        var head=new DockPanel();
        DockAt(head,Small("核对选项",()=>CompareAugments(plan.Goal,DraftContext(r),Window.GetWindow(head))),Dock.Right);
        head.Children.Add(Txt("海克斯三选一",16,Gold,true,4));a.Add(head);
        a.Add(Txt(plan.Goal==null?"尚未定阵，按通用效果比较":plan.Goal.Name+(Recent()?" · 沿用备战信息":" · 按阵容比较"),13,Grey,false,5));
        bool partial=plan.Choices.Count<3;
        if(partial)a.Add(Txt("只读清部分选项，核对后再决定。",13,Gold,true,4));
        for(int i=0;i<plan.Choices.Count;i++)a.Add(PickRow(plan.Choices[i],i,compact,false,partial));
        if(!compact)a.Add(Txt("按阵容和国服效果推断，不含单项胜率。刷新卡片后以新一帧为准。",12,Grey,false,6));
        return stack;
    }
    Window compareWindow;
    void CompareAugments(Team t,Readout r,Window owner=null){
        if(compareWindow!=null)compareWindow.Close();
        var snapshot=db;var book=AugmentBook.For(snapshot);
        var win=new Window{Title="弈册  ·  海克斯三选一",Owner=preview?null:owner??this,Width=660,Height=645,MinWidth=525,MinHeight=390,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=ColorOf(Ink),FontFamily=FontFamily};
        var root=new DockPanel{Margin=new Thickness(18)};
        DockAt(root,Txt(t==null?"海克斯三选一  ·  通用比较":t.Name,19,White,true),Dock.Top,4);
        DockAt(root,Txt("按 "+snapshot.CN+" 国服效果与阵容推断，不含单项胜率。输入关键词筛选，依次点选。",13,Grey),Dock.Top,9);
        var search=new TextBox{FontSize=14,ToolTip="搜索名称或效果，如 海之歌、复制器、护甲"};
        var input=new DockPanel();var slots=new string[]{"","",""};int index=0;
        if(r!=null&&r.Draft){Array.Copy(r.Augments,slots,3);index=Math.Max(0,Array.IndexOf(slots,""));}
        var buttons=new UniformGrid{Columns=3,Margin=new Thickness(0,0,0,8)};
        var options=new WrapPanel();
        var choices=new StackPanel();var hint=Txt("",12,Grey,false,8);
        Action render=null,filter=null;
        filter=()=>{
            options.Children.Clear();
            var term=search.Text.Trim();
            var hits=book.Cards.Where(c=>Db.Has(c.Name,term)||Db.Has(c.Text,term)).OrderByDescending(c=>Db.Has(c.Name,term)).ThenBy(c=>c.Name.Length).ToArray();
            foreach(var card in hits.Take(40)){
                var btn=Small(card.Name,()=>{
                    if(slots.Contains(card.Name)&&slots[index]!=card.Name){hint.Text="这一项已在选项中。";return;}
                    slots[index]=card.Name;
                    int empty=Array.IndexOf(slots,"");index=empty>=0?empty:(index+1)%3;
                    search.Clear();render();search.Focus();
                },slots.Contains(card.Name));
                Tip(btn,card.Grade+" · "+card.Text);Spaced(options,btn,5,5);
            }
            if(hits.Length==0)options.Children.Add(Txt(book.Cards.Count==0?"请先同步本版海克斯资料。":"未找到，试试更短的关键词。",13,Grey));
            else if(hits.Length>40)options.Children.Add(Txt("还有 "+(hits.Length-40)+" 个，输入关键词可缩小范围。",12,Grey));
        };
        render=()=>{
            buttons.Children.Clear();choices.Children.Clear();
            for(int i=0;i<3;i++){
                int j=i;
                var btn=Small(new[]{"左","中","右"}[i]+"  ·  "+(slots[i]==""?"待选":slots[i]),()=>{index=j;render();search.Focus();},index==i);
                buttons.Children.Add(btn);
            }
            int count=slots.Count(s=>s!="");
            hint.Text=count==0?"下方展示阵容适配建议。点选上方候选后开始比较。":count<3?"已选 "+count+" 项，可继续补齐。":"选择左、中、右任意位置可替换。";
            var ranked=book.Rank(snapshot,t,r,count==0?null:slots);
            for(int i=0;i<ranked.Count;i++)choices.Children.Add(PickRow(ranked[i],i,false,true,count>0&&count<3));
            filter();
        };
        DockAt(input,Small("全部清空",()=>{Array.Clear(slots,0,3);index=0;search.Clear();render();}),Dock.Right);
        input.Children.Add(search);DockAt(root,input,Dock.Top,8);DockAt(root,buttons);
        var list=Scroll(options);list.Height=105;DockAt(root,list,Dock.Top,6);
        DockAt(root,hint);root.Children.Add(Scroll(choices));
        search.TextChanged+=(s,e)=>{filter();list.ScrollToHome();};
        win.Content=root;compareWindow=win;win.Closed+=(s,e)=>compareWindow=null;
        render();
        if(preview){
            search.Text="海之歌";
            var entry=options.Children.OfType<Button>().FirstOrDefault(b=>(string)b.Content=="海之歌之冕");
            if(entry!=null){
                entry.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if(!slots.Contains("海之歌之冕")||choices.Children.Count!=3)throw new InvalidOperationException("海克斯对比选项未刷新");
            }
            Paint(root,"compare",645,600);win.Close();compareWindow=null;return;
        }
        win.Show();search.Focus();
    }
}
