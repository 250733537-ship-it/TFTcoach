using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

partial class Desk {
    static void WriteLine(TextBlock field,string value){
        if(field.Text==value)return;
        field.Text=value;field.ToolTip=value.Length>15?value:null;
    }
    static TextBlock Lines(int size,int rows,string color,bool bold=false){
        var text=Txt("",size,color,bold);
        text.LineHeight=Math.Ceiling(size*1.48);
        text.MaxHeight=text.LineHeight*rows;text.TextTrimming=TextTrimming.CharacterEllipsis;
        text.VerticalAlignment=VerticalAlignment.Center;
        return text;
    }

    // Layout is created once. A changed clock, shop or inference status does
    // not recreate the cards, move a row or reset an open scroll viewer.
    sealed class CoachView {
        internal readonly StackPanel Root=new StackPanel();
        readonly StackPanel regular=new StackPanel();
        readonly ContentControl draft=new ContentControl{HorizontalContentAlignment=HorizontalAlignment.Stretch};
        readonly TextBlock[] counters=new TextBlock[4],moves=new TextBlock[3],labels=new TextBlock[3];
        readonly Border[] boxes=new Border[3];
        readonly TextBlock title,reason,tag,jevLine;
        readonly Desk desk;
        readonly bool compact;
        readonly StackPanel units=Row();
        readonly UniformGrid stats=new UniformGrid{Columns=4};
        readonly DockPanel head=new DockPanel();
        readonly Border explanation=new Border();
        readonly StackPanel[] groups=new StackPanel[4];
        Viewbox band;bool tight;
        string lastKey="",lastUnits="";
        internal CoachView(Desk owner,bool mini){
            desk=owner;compact=mini;
            Root.Children.Add(regular);Root.Children.Add(draft);
            stats.Height=mini?28:53;
            var names=new[]{"阶段","等级","金币","生命"};
            for(int i=0;i<4;i++){
                var group=groups[i]=new StackPanel{Orientation=mini?Orientation.Horizontal:Orientation.Vertical,VerticalAlignment=VerticalAlignment.Center};
                var heading=Label(names[i],12,Grey);Spaced(group,heading,4);
                counters[i]=Label("—",mini?14:18,i==2?Gold:White,true);group.Children.Add(counters[i]);
                Spaced(stats,new Border{Background=ColorOf(Dark),CornerRadius=new CornerRadius(6),Child=group,
                    Padding=new Thickness(mini?5:12,0,1,0)},mini?3:6);
            }
            Spaced(regular,stats,0,mini?7:11);
            head.Height=mini?30:35;
            tag=Label("",12,Mint,true);
            DockAt(head,tag,Dock.Right);
            title=Label("",mini?18:22,White,true);
            head.Children.Add(title);
            regular.Children.Add(head);
            reason=Lines(mini?12:14,2,Grey);
            explanation.Height=mini?41:48;explanation.Child=reason;regular.Children.Add(explanation);
            if(!mini){
                units.Height=37;
                band=new Viewbox{Child=units,Height=37,StretchDirection=StretchDirection.DownOnly,Stretch=Stretch.Uniform,HorizontalAlignment=HorizontalAlignment.Left};
                Spaced(regular,band,0,10);
            }
            for(int i=0;i<3;i++){
                var row=new DockPanel();
                labels[i]=Label(new[]{"运营","上场","装备"}[i],mini?13:14,Mint,true);
                labels[i].Width=mini?42:60;DockAt(row,labels[i],Dock.Left);
                moves[i]=Lines(mini?14:16,2,White,true);row.Children.Add(moves[i]);
                boxes[i]=new Border{Child=row,Height=mini?53:64,CornerRadius=new CornerRadius(7),
                    BorderThickness=new Thickness(3,0,0,0),Padding=new Thickness(mini?8:14,1,mini?6:12,1)};
                Spaced(regular,boxes[i],0,mini?5:7);
            }
            jevLine=Label("",mini?12:13,"#A8CBFF",true);
            jevLine.Height=mini?23:27;
            Root.Children.Add(jevLine);
        }
        internal void FitHeight(double height){
            bool small=height<407;
            if(compact||small==tight)return;
            tight=small;
            band.Visibility=small?Visibility.Collapsed:Visibility.Visible;
            foreach(var group in groups)group.Orientation=small?Orientation.Horizontal:Orientation.Vertical;
            foreach(var c in counters)c.FontSize=small?14:18;
            stats.Height=small?30:53;stats.Margin=new Thickness(0,0,0,small?3:11);
            head.Height=small?29:35;title.FontSize=small?18:22;
            explanation.Height=small?44:48;
            foreach(var box in boxes){box.Height=small?51:64;box.Margin=new Thickness(0,0,0,small?4:7);}
            foreach(var move in moves){move.FontSize=small?15:16;move.LineHeight=small?22:24;move.MaxHeight=move.LineHeight*2;}
        }
        internal void Jev(string text){
            WriteLine(jevLine,text);
        }
        static string ShortStep(string source,bool mini){
            string text=source.Replace("，用拆卸器或日后卖出打工牌时转给","，可拆时再转给")
                .Replace("，按同定位出装参考","（临时参考）").Replace("先确认空位，能上就把备战席的","有空位就把");
            if(!mini||text.Length<=20)return text;
            int split=Enumerable.Range(1,text.Length-2).Where(i=>text[i]=='，'&&i<21&&text.Length-i<=21)
                .OrderBy(i=>Math.Abs(text.Length-2*i)).FirstOrDefault();
            return split==0?text:text.Substring(0,split)+"\n"+text.Substring(split+1);
        }
        internal void Render(CoachPage p,Readout r,LiveAdvice a,bool checking){
            if(p==null||r==null||a==null)return;
            if(r.Draft){
                if(lastKey!=p.Key){
                    regular.Visibility=Visibility.Collapsed;
                    draft.Content=desk.DraftPanel(a,r,compact);lastKey=p.Key;
                }
                return;
            }
            if(draft.Content!=null){draft.Content=null;regular.Visibility=Visibility.Visible;}
            var values=new[]{r.Stage,r.Level.ToString(),r.Gold.ToString(),r.Hp.ToString()};
            if(!compact&&!tight&&r.Level.HasValue&&r.Xp.HasValue&&r.NextXp.HasValue)values[1]+="  ·  "+r.Xp+"/"+r.NextXp;
            for(int i=0;i<4;i++)WriteLine(counters[i],values[i]==""?"—":values[i]);
            WriteLine(tag,checking?"核对中 · 上次建议":p.Mode=="备战"?"推荐阵容":p.Mode=="跟踪"?"已锁定":p.Mode);
            if(lastKey==p.Key&&regular.Tag as string==tag.Text)return;
            lastKey=p.Key;regular.Tag=tag.Text;
            tag.Foreground=ColorOf(checking||p.Mode=="核对中"?Gold:Mint);
            WriteLine(title,p.Title);WriteLine(reason,p.Reason);
            var team=p.Goal;
            string tiles=team==null?"":team.Id+"|"+string.Join(",",p.Matches);
            if(!compact&&lastUnits!=tiles){
                lastUnits=tiles;units.Children.Clear();
                if(team!=null){
                    foreach(var name in team.Units.Distinct()){
                        bool hit=p.Matches.Contains(name);
                        var tile=Tile(Formations.Hero(desk.db,name),name,32);
                        tile.Opacity=hit?1:.54;
                        var icon=new Border{Child=tile,Padding=new Thickness(0,0,0,2),
                            BorderThickness=new Thickness(0,0,0,hit?2:0),BorderBrush=ColorOf(Mint)};
                        Spaced(units,icon,6);
                    }
                }
            }
            for(int i=0;i<3;i++){
                bool first=p.Priority==i&&!checking;
                WriteLine(moves[i],checking&&i==0&&(p.Rolls>0||p.Upgrade>0)?"预算待核对，暂停升级或刷新。":ShortStep(p.Steps[i],compact));
                moves[i].Foreground=ColorOf(checking?Muted:first?Mint:p.Playing?White:Grey);
                moves[i].FontWeight=first?FontWeights.Bold:FontWeights.Normal;
                labels[i].Foreground=ColorOf(first?Mint:Grey);
                boxes[i].Background=ColorOf(first?"#13383F":Dark);
                boxes[i].BorderBrush=first?ColorOf(Mint):Brushes.Transparent;
            }
        }
    }
    TextBlock fieldText,traitText,inventoryText,chosenText,detailText,positionText,shopText;
    Button[] sectionButtons;
    StackPanel[] sections;
    int openSection=-1;
    Button overlayAI;
    StackPanel expanded;
    ContentControl offline;
    ScrollViewer guideScroll;
    string latestKey="",brief="",reviewKey="",resultKey="",resultText="";
    void MakeEvidence(StackPanel left,StackPanel settings,Button compare){
        settings.Visibility=Visibility.Collapsed;
        var row=new DockPanel();
        DockAt(row,Small("修改",()=>EditPicks(this)),Dock.Right);
        compare.Content="比较三选一";DockAt(row,compare,Dock.Right);
        row.Children.Add(Label("已选海克斯",14,Gold,true));Spaced(left,row,0,3);
        chosenText=Lines(14,2,White,true);
        Spaced(left,new Border{Child=chosenText,MinHeight=32,Padding=new Thickness(9,4,8,4),
            Background=ColorOf(Dark),CornerRadius=new CornerRadius(5)},0,10);
        var facts=new StackPanel();
        var cells=new[]{fieldText=Lines(14,2,White),traitText=Lines(13,2,Mint),inventoryText=Lines(13,2,White)};
        for(int i=0;i<3;i++){
            var line=new DockPanel{MinHeight=24};
            var key=Label(new[]{"场上","羁绊","装备"}[i],13,Grey,true);key.Width=47;DockAt(line,key,Dock.Left);
            line.Children.Add(cells[i]);Spaced(facts,line,0,4);
        }
        Spaced(left,facts,0,6);
        Button fix=null;
        fix=Small("手动修正识别",()=>{
            bool open=settings.Visibility!=Visibility.Visible;
            settings.Visibility=open?Visibility.Visible:Visibility.Collapsed;
            fix.Content=open?"收起手动修正":"手动修正识别";
            if(open)settings.BringIntoView();
        });
        Spaced(left,fix,0,6);
    }
    void MakeDetails(StackPanel right){
        var tabs=Row();
        var names=new[]{"选阵与站位","识别与商店","AI 解读"};
        sections=new StackPanel[3];sectionButtons=new Button[3];
        expanded=new StackPanel{Visibility=Visibility.Collapsed};
        for(int index=0;index<3;index++){
            int i=index;
            sectionButtons[i]=Small(names[i],()=>ToggleDetails(openSection!=i,i));
            tabs.Children.Add(sectionButtons[i]);
            sections[i]=new StackPanel();expanded.Children.Add(sections[i]);
        }
        sectionButtons[2].Width=87;
        Spaced(right,tabs,0,10);
        detailText=Txt("",14,White,false,10);positionText=Txt("",14,Gold,false,9);shopText=Txt("",14,Grey,false,9);
        sections[0].Children.Add(detailText);sections[0].Children.Add(positionText);
        sections[1].Children.Add(shopText);
        sections[2].Children.Add(fastNote);Spaced(sections[2],aiText,0,9);sections[2].Children.Add(aiNote);
        offline=new ContentControl();sections[2].Children.Add(offline);
        right.Children.Add(expanded);
    }
    void MarkAI(){
        if(sectionButtons==null)return;
        string label=aiText.Text.Contains(" 的解读")&&!aiText.Text.Contains("局面已更新")?"AI 解读 ●":"AI 解读";
        sectionButtons[2].Content=label;
        if(overlayAI!=null)overlayAI.Content=label;
    }
    void ToggleDetails(bool open,int index=0){
        openSection=open?index:-1;
        expanded.Visibility=open?Visibility.Visible:Visibility.Collapsed;
        for(int i=0;i<sections.Length;i++){
            sections[i].Visibility=i==openSection?Visibility.Visible:Visibility.Collapsed;
            Active(sectionButtons[i],i==openSection);
        }
        if(open){FillDetails();expanded.BringIntoView();}
        else guideScroll.ScrollToHome();
    }
    void FillDetails(){
        if(used==null||advice==null||expanded.Visibility!=Visibility.Visible)return;
        var r=used;var a=advice;
        bool available=a.CanAsk&&!r.Draft;
        string matches=a.Match==null?"":a.Match.Reason();
        var info=new[]{a.Why,matches!=""&&!a.Why.Contains(matches)?matches:"",available?a.Alternate:"",
            available?"运营   "+a.Plan:"",available?"上场   "+a.Action:"",available?"装备   "+a.Equip:""};
        WriteLine(detailText,string.Join("\n\n",info.Where(x=>!String.IsNullOrEmpty(x))));
        WriteLine(positionText,available&&a.Position!=""?"站位   "+a.Position:"");
        var fields=new[]{r.BoardEvent,VisibleRoster(r),TraitLabel(a),r.Draft?"":a.Economy,
            r.BattleRoster.Length==0?"":"近期参战（不参与选阵）  "+LiveAdvice.NameList(r.BattleRoster),
            r.Items.Length==0?"":"装备栏  "+LiveAdvice.NameList(r.Items),
            r.Worn.Length==0?"":"已穿戴候选  "+LiveAdvice.NameList(r.Worn),r.Equipped(),
            r.Shop.Length==0?"":"商店  "+LiveAdvice.NameList(r.Shop),available?a.Focus:"",r.Mode+"   "+r.Notice};
        WriteLine(shopText,string.Join("\n",fields.Where(x=>!String.IsNullOrEmpty(x))));
        string key=stream==null&&!r.Partial&&!r.Draft&&(r.Board.Distinct().Count()>=2||r.TraitPanel.Count>0)?detailText.Text+shopText.Text+string.Join("|",r.Chosen):"";
        if(key!=reviewKey){
            reviewKey=key;
            var snapshot=db;var observed=r.Copy();
            offline.Content=key==""?null:JevComparison("Jev 棋盘复盘",()=>JevReview.Board(snapshot,observed));
        }
    }
    void Present(Readout r,bool pinned){
        var latestPage=CoachPage.From(r,advice,pinned);
        latestKey=latestPage.Key;
        var previous=pace.Shown;
        var p=pace.Update(latestPage,liveClock.ElapsedMilliseconds,stream==null||latest==null);
        bool changed=previous==null||previous.Key!=p.Key;
        var source=(r.Partial||r.Verifying||r.Draft)&&Recent()?recentPrep:r;
        string field=source.FieldNames();
        if(field=="")field=source.BoardCount>0?"数到 "+source.BoardCount+" 个，待确认名字":"等待识别";
        WriteLine(fieldText,(source==r?"":"上次备战 · ")+field);
        WriteLine(traitText,source==r?(advice.TraitText!=""?advice.TraitText:"待确认"):TraitRules.Show(TraitRules.For(db).Active(db,source)));
        var gear=new[]{source.Items.Length==0?"":"可用 "+LiveAdvice.NameList(source.Items),
            source.Worn.Length==0?"":"穿戴 "+LiveAdvice.NameList(source.Worn)};
        string inv=string.Join("   /   ",gear.Where(x=>x!=""));
        WriteLine(inventoryText,inv==""?"待确认":inv);
        WriteLine(chosenText,r.Chosen.Length==0?"暂无确认，可在三选一后补选":LiveAdvice.NameList(r.Chosen));
        mainGuide.Render(p,r,advice,pace.Checking);
        if(changed||pace.Checking)brief="";
        if(!pace.Checking&&brief==""&&p.Key==resultKey&&latestKey==resultKey)brief=resultText;
        PublishJev();
        FillDetails();
    }
    void PublishJev(){
        string text=stream==null||fastToggle.IsChecked!=true||pace.Checking?"":brief;
        if(mainGuide!=null)mainGuide.Jev(text);
        if(miniGuide!=null)miniGuide.Jev(text);
    }
    void ShowJev(string text){
        if(pace.Shown==null||pace.Checking)return;
        if(!text.EndsWith(" ms")&&!text.EndsWith(" · 已复用"))return;
        int tail=text.LastIndexOf(" · ",StringComparison.Ordinal);
        string line=text.Substring(0,tail).Split('。')[0];
        resultKey=latestKey;resultText=line;
        if(brief!=""||latestKey!=pace.Shown.Key)return;
        brief=line;PublishJev();
    }
    FrameworkElement overlayRecord;
    FrameworkElement BuildOverlayBody(){
        var root=new DockPanel();
        var head=new DockPanel();
        DockAt(head,Small("停止并清空",EndLive),Dock.Right);
        DockAt(head,Small("已选海克斯",()=>EditPicks(overlay)),Dock.Right);
        overlayAI=Small("AI 解读",()=>{
            if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal;
            Go(5);Activate();ToggleDetails(true,2);
        });
        overlayAI.Width=80;MarkAI();DockAt(head,overlayAI,Dock.Right);
        head.Children.Add(Label("弈册",15,Mint,true));
        DockAt(root,head,Dock.Top,8);
        overlayRecord=Row(Small("标记录像",MarkRecording),Small("停止录像",StopRecording));
        DockAt(root,overlayRecord,Dock.Bottom);
        miniGuide=new CoachView(this,true);
        root.Children.Add(Scroll(miniGuide.Root));
        DrawOverlay();PublishJev();
        return Box(root,12);
    }
    void ShowOverlay(){
        if(overlay!=null){overlay.Activate();return;}
        overlayOnce=false;
        overlay=new Window{Title="弈册  ·  实时教学",Width=404,Height=425,MinWidth=345,MinHeight=215,
            ShowActivated=false,Topmost=true,FontFamily=FontFamily,Background=ColorOf(PanelBg),Content=BuildOverlayBody()};
        overlay.Closed+=(s,e)=>{overlay=null;miniGuide=null;overlayRecord=null;overlayAI=null;};
        overlay.Show();
    }
    void DrawOverlay(){
        if(miniGuide==null)return;
        overlayRecord.Visibility=recordJob!=null?Visibility.Visible:Visibility.Collapsed;
        miniGuide.Render(pace.Shown,used,advice,pace.Checking);
    }
}
