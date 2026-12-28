using System;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

partial class Desk {
    readonly JevClient jev=new JevClient();
    JevSettings jevSettings=JevSettings.Load();
    readonly TextBox reviewHeroes=new TextBox{MaxLength=240,ToolTip="按空格、逗号或顿号分隔。例：艾希 塔里克 扎克"};

    FrameworkElement JevComparison(string title,Func<JevQuery> question,bool board=false){
        var root=new StackPanel{Margin=new Thickness(0,6,0,10)};
        var result=Txt("",13,Grey);
        var header=new DockPanel();
        var btn=Small(title,()=>{});
        var source=Txt(jevSettings.External?"本机 HTTP":"本机 CPU",12,Grey);
        source.VerticalAlignment=VerticalAlignment.Center;
        DockAt(header,btn,Dock.Left);header.Children.Add(source);root.Children.Add(header);
        result.Margin=new Thickness(0,5,0,0);result.Visibility=Visibility.Collapsed;
        root.Children.Add(result);
        int revision=0;
        if(board){
            TextChangedEventHandler reset=(sender,e)=>{revision++;result.Visibility=Visibility.Collapsed;};
            root.Loaded+=(s,e)=>reviewHeroes.TextChanged+=reset;
            root.Unloaded+=(s,e)=>reviewHeroes.TextChanged-=reset;
        }
        btn.Click+=async (s,e)=>{
            int request=++revision;
            btn.IsEnabled=false;result.Visibility=Visibility.Visible;
            result.Text="正在进行本机对比…";result.Foreground=ColorOf(Grey);
            try{
                var cfg=jevSettings;var payload=question();
                string text=await Task.Run(()=>jev.Run(cfg,payload));
                if(request==revision){result.Text=text;result.Foreground=ColorOf(Mint);}
            }catch(Exception ex){
                if(request==revision){result.Text=JevError(ex);result.Foreground=ColorOf(Gold);}
            }finally{btn.IsEnabled=true;}
        };
        return root;
    }
    static string JevError(Exception ex){
        var error=ex.GetBaseException();
        if(error is WebException)return "本机 HTTP 服务没有返回有效结果，请检查地址、模型名与服务状态";
        return error.Message;
    }
    FrameworkElement JevReviewPanel(Snapshot data){
        var card=new StackPanel{Margin=new Thickness(0,20,0,0)};
        card.Children.Add(Txt("Jev  阵容复盘",17,White,true,6));
        card.Children.Add(Txt("输入曾经上场的英雄名，用空格分隔。只比较场上英雄与羁绊，不使用商店和备战席。",13,Grey,false,6));
        Detach(reviewHeroes);
        card.Children.Add(reviewHeroes);
        card.Children.Add(JevComparison("对比相近阵容",()=>{
            var units=Readout.Names(data.Heroes,reviewHeroes.Text,24);
            if(!String.IsNullOrWhiteSpace(reviewHeroes.Text)&&
                System.Text.RegularExpressions.Regex.Split(reviewHeroes.Text.Trim(),@"[\s、，,;/；|]+").Length!=units.Length)
                throw new InvalidOperationException("名单有未匹配的英雄，请按国服名称输入，例如 艾希 塔里克 扎克");
            return JevReview.Board(data,new Readout{Board=units});
        },true));
        return card;
    }
    FrameworkElement JevPanel(){
        var area=new StackPanel();
        var a=area.Children;
        a.Add(Txt("Jev  本机决策",17,White,true,5));
        a.Add(Txt("开启「Jev 实时决策」后，Jev 会比较本轮操作顺序和三张海克斯。它使用画面识别结果，无需 Riot 接口。",13,Grey,false,9));
        var endpoint=new TextBox{Text=jevSettings.Endpoint,MaxLength=240};
        var model=new TextBox{Text=jevSettings.Model,MaxLength=96};
        var fields=new StackPanel();
        var statusLine=Txt("",13,Grey,false,6);
        var tabs=Row();
        var local=Small("内置 CPU",()=>{});
        var edge=Small("本机 HTTP",()=>{});
        var nano=Small("NanoJev",()=>{});
        tabs.Children.Add(local);tabs.Children.Add(edge);tabs.Children.Add(nano);a.Add(tabs);
        fields.Margin=new Thickness(0,8,0,5);
        fields.Children.Add(Txt("本机接口地址",12,Grey));fields.Children.Add(endpoint);
        fields.Children.Add(Txt("模型名",12,Grey));fields.Children.Add(model);a.Add(fields);
        bool external=jevSettings.External;
        Action paint=()=>{
            bool isNano=external&&endpoint.Text.TrimEnd('/').EndsWith("/api/evaluate",StringComparison.Ordinal);
            Active(local,!external);Active(edge,external&&!isNano);Active(nano,isNano);
            fields.Visibility=external?Visibility.Visible:Visibility.Collapsed;
            statusLine.Foreground=ColorOf(Grey);
            statusLine.Text=external?"仅连接本机地址，服务需另行启动。":JevClient.Present?
                "EdgeJev · Laya INT8  已安装  ·  2 个 CPU 线程，停止使用约 60 秒后释放":"未安装内置组件，可连接本机服务。";
        };
        local.Click+=(s,e)=>{external=false;paint();};
        edge.Click+=(s,e)=>{if(endpoint.Text.EndsWith("/api/evaluate"))endpoint.Text=JevSettings.Standard;external=true;paint();};
        nano.Click+=(s,e)=>{external=true;endpoint.Text=JevSettings.Nano;paint();};
        endpoint.TextChanged+=(s,e)=>paint();
        statusLine.Margin=new Thickness(0,7,0,7);a.Add(statusLine);paint();
        Func<JevSettings> selectedProfile=()=>new JevSettings{External=external,Endpoint=endpoint.Text.Trim().TrimEnd('/'),Model=model.Text.Trim()};
        var test=Small("测试接口",()=>{});
        var save=Small("保存 Jev 设置",()=>{
            try{
                var cfg=selectedProfile();cfg.Save();jevSettings=cfg;
                if(liveRoot!=null)ApplyJevProfile();
                statusLine.Text="已保存。可在「实时教学」开启 Jev 实时决策。";statusLine.Foreground=ColorOf(Mint);
            }catch(Exception ex){statusLine.Text=ex.Message;statusLine.Foreground=ColorOf(Gold);}
        });
        test.Click+=async (s,e)=>{
            var cfg=selectedProfile();var clock=Stopwatch.StartNew();
            tabs.IsEnabled=fields.IsEnabled=test.IsEnabled=save.IsEnabled=false;
            statusLine.Text="正在用示例棋盘测试…";statusLine.Foreground=ColorOf(Grey);
            try{
                string msg=await Task.Run(()=>jev.Run(cfg,JevQuery.Example()));
                statusLine.Text="接口可用 · "+clock.ElapsedMilliseconds+" ms · 示例棋盘\n"+msg;statusLine.Foreground=ColorOf(Mint);
            }catch(Exception ex){statusLine.Text=JevError(ex);statusLine.Foreground=ColorOf(Gold);}
            finally{tabs.IsEnabled=fields.IsEnabled=test.IsEnabled=save.IsEnabled=true;}
        };
        a.Add(Row(test,save));
        return area;
    }
    FrameworkElement ClientProbePanel(){
        var panel=new StackPanel();
        var button=Small("检测 Riot 对局接口",()=>{});
        var info=Txt("采集时自动检查本机 2999 端口。独立客户端可能无此接口，画面识别和 Jev 可照常运行。",12,Grey);
        info.Margin=new Thickness(0,5,0,0);
        button.HorizontalAlignment=HorizontalAlignment.Left;
        button.Click+=async (s,e)=>{
            button.IsEnabled=false;info.Text="正在检查本机对局接口…";
            try{info.Text=await Task.Run(()=>RiotLocal.Check())+" 画面识别与 Jev 独立运行。";}
            catch(Exception){info.Text="未能检测本机接口，仍可使用画面识别。";}
            finally{button.IsEnabled=true;}
        };
        panel.Children.Add(button);panel.Children.Add(info);
        try{
            var path=System.IO.Path.Combine(Db.Root,"riot-status.txt");
            if(System.IO.File.Exists(path)&&new System.IO.FileInfo(path).Length<=2048)
                panel.Children.Add(Txt("上次采集  "+System.IO.File.ReadAllText(path),12,Muted));
        }catch(System.IO.IOException){}catch(UnauthorizedAccessException){}
        return panel;
    }
}
