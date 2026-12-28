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
        return AugmentGuide.Context(state,recentPrep,(DateTime.UtcNow-recentAt).TotalSeconds);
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
        string accent=partial?White:i==0&&!pick.Uncertain?Mint:i==1?Gold:Grey;
        string label=pick.Uncertain?"看条件":partial?"已读":i==0?"优先":i==1?"备选":"次选";
        var head=new DockPanel();
        DockAt(head,Pill(pick.Card.Grade,pick.Card.Tier==3?"#D5BAFF":pick.Card.Tier==2?Gold:Grey,Dark),Dock.Right);
        head.Children.Add(Txt(label+"    "+pick.Title,compact?14:15,accent,true,3));
        block.Children.Add(head);
        block.Children.Add(Txt(pick.Reason,compact?12:14,White,false,4));
        if(detailed)block.Children.Add(Txt(pick.Card.Text,13,Grey,false,4));
        Tip(block,pick.Card.Text);
        return new Border{Child=block,Padding=new Thickness(compact?6:10,compact?3:7,8,3),Margin=new Thickness(0,0,0,6),
            CornerRadius=new CornerRadius(7),Background=ColorOf(!partial&&i==0&&!pick.Uncertain?"#15373D":Dark)};
    }
    FrameworkElement DraftPanel(LiveAdvice plan,Readout r,bool compact){
        var stack=new StackPanel();var a=stack.Children;
        var head=new DockPanel();
        DockAt(head,Small("核对选项",()=>CompareAugments(plan.Goal,DraftContext(r),Window.GetWindow(head))),Dock.Right);
        head.Children.Add(Txt("海克斯三选一",16,Gold,true,4));a.Add(head);
        var ctx=DraftContext(r);
        string source=ctx.PrepStage==""?"":" · 参考"+ctx.PrepStage+"备战";
        a.Add(Txt((plan.Goal==null?"尚未定阵，按通用效果比较":plan.Goal.Name)+source+
            (ctx.Gold.HasValue?" · "+ctx.Gold+" 金":"")+(ctx.Hp.HasValue?" · "+ctx.Hp+" 血":""),13,Grey,false,5));
        bool partial=plan.Choices.Count<3;
        a.Add(Txt(AugmentGuide.Summary(plan.Choices),compact?13:15,partial?Gold:Mint,true,6));
        for(int slot=0;slot<3;slot++){
            int index=plan.Choices.FindIndex(c=>c.Slot==slot);
            if(index<0){
                var unknown=Label(new[]{"左","中","右"}[slot]+"    暂未读清，请核对选项",14,Grey);
                a.Add(new Border{Child=unknown,Padding=new Thickness(9,2,9,2),Background=ColorOf(Dark),
                    CornerRadius=new CornerRadius(7),Height=compact?56:76,Margin=new Thickness(0,0,0,6)});
            }else a.Add(PickRow(plan.Choices[index],index,compact,false,partial));
        }
        if(!compact)a.Add(Txt("按阵容和国服效果推断，不含单项胜率。刷新卡片后以新一帧为准。",12,Grey,false,6));
        return stack;
    }
    Window pickWindow;
    void EditPicks(Window owner){
        if(pickWindow!=null){pickWindow.Activate();return;}
        var snapshot=db;
        var book=AugmentBook.For(snapshot);
        var win=new Window{Title="弈册  ·  已选海克斯",Owner=preview?null:owner??this,Width=610,Height=528,
            MinWidth=450,MinHeight=400,WindowStartupLocation=WindowStartupLocation.CenterOwner,
            FontFamily=FontFamily,Background=ColorOf(Ink)};
        var root=new DockPanel{Margin=new Thickness(18)};
        DockAt(root,Txt("本局已选海克斯",19,White,true),Dock.Top,4);
        DockAt(root,Txt("只添加实际拿到的海克斯。点击已选名称可移除，停止采集后清空。",13,Grey),Dock.Top,9);
        var values=matchPicks.Names.ToList();var initial=values.ToArray();
        var chosen=new WrapPanel();var recent=new WrapPanel();
        DockAt(root,chosen,Dock.Top,7);DockAt(root,recent,Dock.Top,5);
        var line=new DockPanel();DockAt(line,Label("搜索名称或效果     ",13,Grey),Dock.Left);
        var search=new TextBox{FontSize=14};line.Children.Add(search);
        DockAt(root,line,Dock.Top,9);
        var options=new WrapPanel();
        var hint=Txt("",13,Gold);
        var bottom=new DockPanel{Margin=new Thickness(0,10,0,0)};
        var save=Btn("保存并重新推荐",()=>{
            if(snapshot!=db){hint.Text="资料已更新，请重新打开。";return;}
            if(!initial.SequenceEqual(matchPicks.Names)){
                hint.Text="新识别到海克斯，请重新打开。";return;
            }
            if(!initial.SequenceEqual(values)){
                matchPicks.Edit(values);
                lineup.Clear();pace.Clear();CancelCoach();inference.Cancel();
                Recompute();
            }
            win.Close();
        },true);
        DockAt(bottom,save,Dock.Right);DockAt(bottom,Btn("取消",win.Close),Dock.Right);
        bottom.Children.Add(hint);DockAt(root,bottom,Dock.Bottom);
        var list=Scroll(options);root.Children.Add(list);
        Action show=null,filter=null;
        Action<string> add=name=>{
            if(values.Contains(name)){hint.Text="已在本局选择中。";return;}
            if(values.Count>=4){hint.Text="请先移除多余选项。";return;}
            values.Add(name);search.Clear();show();
        };
        filter=()=>{
            options.Children.Clear();
            string term=search.Text.Trim();
            var hits=book.Cards.Where(c=>term==""||Db.Has(c.Name,term)||Db.Has(c.Text,term))
                .OrderByDescending(c=>Db.Has(c.Name,term)).ThenBy(c=>c.Name.Length);
            foreach(var card in hits.Take(72)){
                var btn=Small(card.Name,()=>add(card.Name));
                btn.IsEnabled=!values.Contains(card.Name);
                Tip(btn,card.Text);Spaced(options,btn,6,6);
            }
            if(options.Children.Count==0)options.Children.Add(Txt("没有找到，请试试其他关键词。",13,Grey));
        };
        show=()=>{
            chosen.Children.Clear();hint.Text="";
            foreach(string name in values){
                var chip=Small(name+"  ×",()=>{values.Remove(name);show();},true);
                Spaced(chosen,chip,5,4);
            }
            if(values.Count==0)chosen.Children.Add(Txt("还没有已确认的海克斯",14,Gold));
            else chosen.Children.Add(Small("清空",()=>{values.Clear();show();}));
            filter();
        };
        foreach(string name in matchPicks.Last.Where(n=>!string.IsNullOrEmpty(n)).Distinct()){
            if(recent.Children.Count==0)recent.Children.Add(Label("刚才的选项   ",13,Grey));
            Spaced(recent,Small(name,()=>add(name)),5,3);
        }
        search.TextChanged+=(s,e)=>{filter();list.ScrollToHome();};
        win.Content=root;pickWindow=win;win.Closed+=(s,e)=>pickWindow=null;
        show();
        if(preview){
            search.Text="海之歌";
            var entry=options.Children.OfType<Button>().First(b=>(string)b.Content=="海之歌之冕");
            entry.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Paint(root,"picks",590,480);
            save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(!used.Chosen.Contains("海之歌之冕")||!chosenText.Text.Contains("海之歌之冕"))
                throw new InvalidOperationException("未应用手动选择");
            return;
        }
        win.Show();search.Focus();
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
        if(r!=null&&r.Draft){for(int i=0;i<3;i++)slots[i]=r.Augments[i]??"";index=Math.Max(0,Array.IndexOf(slots,""));}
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
            if(t!=null&&count>=2&&stream==null){
                var offeredCards=slots.Select(x=>book.Cards.FirstOrDefault(c=>c.Name==x)).Where(c=>c!=null).ToArray();
                if(offeredCards.Length>=2)choices.Children.Add(JevComparison("Jev 对比海克斯",()=>JevReview.Augments(t,offeredCards)));
            }
            for(int i=0;i<ranked.Count;i++)choices.Children.Add(PickRow(ranked[i],i,false,true,count>0&&count<3));
            filter();
        };
        DockAt(input,Small("全部清空",()=>{for(int i=0;i<slots.Length;i++)slots[i]="";index=0;search.Clear();render();}),Dock.Right);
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
                if(!slots.Contains("海之歌之冕")||choices.Children.OfType<Border>().Count()!=3||
                    !choices.Children.OfType<StackPanel>().Any())throw new InvalidOperationException("海克斯对比选项未刷新");
            }
            Paint(root,"compare",645,600);win.Close();compareWindow=null;return;
        }
        win.Show();search.Focus();
    }
}
