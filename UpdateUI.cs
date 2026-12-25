using System;
using System.IO;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

partial class Desk {
    CoachRelease available;
    CancellationTokenSource updateCancel;
    bool downloading,installHandoff,exitAfterCancel,updateWarning;
    string updateMessage="可检查 GitHub 上的最新正式版";
    TextBlock updateStatus,releaseNotes;
    ScrollViewer updateNotesScroll;
    Button checkButton,installButton,cancelButton;
    ProgressBar updateProgress;
    CheckBox checkOnStart,useLocalProxy;
    double downloadPercent;

    FrameworkElement UpdatePanel(){
        var card=new StackPanel{Margin=new Thickness(0,0,0,20)};
        var header=new DockPanel();
        var link=Btn("发布页",()=>Open(UpdateFeed.Releases+"/latest"));
        link.Margin=new Thickness(0);link.Padding=new Thickness(12,5,12,5);
        DockAt(header,link,Dock.Right);
        var title=Txt("软件更新    "+AppVersion.Number,18,White,true);
        title.VerticalAlignment=VerticalAlignment.Center;header.Children.Add(title);card.Children.Add(header);
        updateStatus=Txt("",14,Mint,true);
        updateStatus.Margin=new Thickness(0,7,0,7);
        card.Children.Add(updateStatus);
        releaseNotes=Txt("",13,White);
        var notes=updateNotesScroll=Scroll(releaseNotes);
        notes.MaxHeight=134;notes.Margin=new Thickness(0,0,0,8);
        card.Children.Add(notes);
        updateProgress=new ProgressBar{Height=5,Minimum=0,Maximum=100,Foreground=ColorOf(Mint),
            Background=ColorOf(Ink),Margin=new Thickness(0,0,0,12),BorderThickness=new Thickness(0)};
        card.Children.Add(updateProgress);
        checkButton=Btn("检查更新",CheckForUpdate);
        installButton=Btn("下载并重启",InstallUpdate,true);
        cancelButton=Btn("取消下载",()=>{if(updateCancel!=null)updateCancel.Cancel();});
        card.Children.Add(Row(installButton,checkButton,cancelButton));
        checkOnStart=new CheckBox{Content="启动时检查新版",IsChecked=pref.CheckUpdates,Foreground=ColorOf(White),Margin=new Thickness(0,12,16,0)};
        useLocalProxy=new CheckBox{Content="使用本机代理 7890",IsChecked=pref.UpdateProxy,Foreground=ColorOf(White),Margin=new Thickness(0,12,0,0),
            ToolTip="仅软件更新走 127.0.0.1:7890。关闭时跟随 Windows 网络设置。"};
        checkOnStart.Click+=(s,e)=>SaveUpdatePreferences();
        useLocalProxy.Click+=(s,e)=>SaveUpdatePreferences();
        var options=new WrapPanel();options.Children.Add(checkOnStart);options.Children.Add(useLocalProxy);
        card.Children.Add(options);
        card.Children.Add(Txt("仅在确认后安装。保留本地模型、录像路径与棋子标注。",12,Grey));
        card.Children.Add(new Border{Height=1,Background=ColorOf("#30435E"),Margin=new Thickness(0,15,0,0)});
        PaintUpdates();
        return card;
    }

    void SaveUpdatePreferences(){
        bool check=pref.CheckUpdates,proxy=pref.UpdateProxy;
        try{
            pref.CheckUpdates=checkOnStart.IsChecked==true;pref.UpdateProxy=useLocalProxy.IsChecked==true;
            pref.Save();
            if(updateCancel!=null&&!downloading)updateCancel.Cancel();
            UpdateLabel("软件更新偏好已保存");
        }catch(Exception ex){
            checkOnStart.IsChecked=pref.CheckUpdates=check;useLocalProxy.IsChecked=pref.UpdateProxy=proxy;
            UpdateLabel("保存失败 · "+ex.Message);
        }
    }
    void PaintUpdates(){
        nav[4].Content=available==null?"连接与更新":"连接与更新  ●";
        if(updateStatus==null)return;
        bool idle=updateCancel==null;
        updateStatus.Text=updateMessage;
        updateStatus.Foreground=ColorOf(updateWarning?Gold:Mint);
        releaseNotes.Text=available==null?"":(available.notes??"").Trim();
        updateNotesScroll.Visibility=releaseNotes.Text.Length>0?Visibility.Visible:Visibility.Collapsed;
        checkButton.IsEnabled=idle;
        checkButton.Visibility=downloading?Visibility.Collapsed:Visibility.Visible;
        installButton.Visibility=available==null||downloading?Visibility.Collapsed:Visibility.Visible;
        installButton.IsEnabled=idle;
        cancelButton.Visibility=downloading?Visibility.Visible:Visibility.Collapsed;
        updateProgress.Visibility=cancelButton.Visibility;
        updateProgress.Value=downloadPercent;
        useLocalProxy.IsEnabled=checkOnStart.IsEnabled=!downloading;
    }
    void UpdateNotice(string message,bool error){
        updateMessage=message;updateWarning=error;PaintUpdates();UpdateLabel(message);
    }
    void UpdateState(string message,bool warning=false){
        updateMessage=message;updateWarning=warning;PaintUpdates();
    }
    string UpdateFailure(Exception ex){
        if(ex is WebException)return pref.UpdateProxy?"连接失败，请检查本机 7890 代理或稍后重试":"无法连接 GitHub，可检查网络或启用本机代理后重试";
        if(ex is UnauthorizedAccessException)return "当前目录不可写，请在个人可写目录升级";
        return ex.Message;
    }
    async void CheckForUpdate(){
        if(preview||closing||updateCancel!=null)return;
        bool proxy=pref.UpdateProxy;
        using(var cancel=updateCancel=new CancellationTokenSource()){
            cancel.CancelAfter(35000);
            UpdateState("正在检查 GitHub 正式版…");
            try{
                var result=await Task.Run(()=>UpdateFeed.Check(proxy,cancel.Token));
                cancel.Token.ThrowIfCancellationRequested();
                available=result.Number>new Version(AppVersion.Number)?result:null;
                UpdateState(available==null?"当前已是最新版本":"发现 "+result.version+"    ·    "+(result.size/1048576d).ToString("0.0")+" MB");
            }catch(Exception ex){
                UpdateState(cancel.IsCancellationRequested?"检查已停止，可手动重试":UpdateFailure(ex),true);
            }finally{updateCancel=null;PaintUpdates();}
        }
    }
    bool UpdateBlocked(){
        if(recordJob!=null||stream!=null||stillJob!=null||importing||asking||thinking){
            UpdateState("请先停止录像、采集或分析，结束后再更新",true);return true;
        }
        if(busy){UpdateState("正在同步榜单，请在同步结束后重试",true);return true;}
        return false;
    }
    async void InstallUpdate(){
        var release=available;
        if(preview||closing||release==null||updateCancel!=null||UpdateBlocked())return;
        if(MessageBox.Show(this,"下载并更新至 "+release.version+"？\n\n验证通过后弈册会自动关闭并重新打开。请先保存尚未提交的内容。\n模型、设置、录像与标注都会保留。",
            "弈册 · 软件更新",MessageBoxButton.OKCancel,MessageBoxImage.Information,MessageBoxResult.Cancel)!=MessageBoxResult.OK)return;
        if(UpdateBlocked())return;
        UpdateJob job=null;
        bool proxy=pref.UpdateProxy,handedOff=false;
        using(var cancel=updateCancel=new CancellationTokenSource()){
            downloading=true;downloadPercent=0;
            UpdateState("正在连接 GitHub…");
            try{
                UpdateJob.CheckBridge(Db.Root);
                job=UpdateJob.Create(Db.Root);
                IProgress<long> report=new Progress<long>(count=>{
                    if(updateCancel!=cancel||installHandoff)return;
                    downloadPercent=count*100d/release.size;
                    UpdateState(count==release.size?"正在校验 SHA-256 与更新包…":"下载 "+release.version+"    ·    "+downloadPercent.ToString("0")+"%");
                });
                cancel.CancelAfter(TimeSpan.FromMinutes(10));
                await Task.Run(()=>{
                    UpdateFeed.Download(release,job.Package,proxy,cancel.Token,report.Report);
                    job.VerifyArchive(release);
                });
                cancel.Token.ThrowIfCancellationRequested();
                if(UpdateBlocked())return;
                installHandoff=true;IsEnabled=false;timer.Stop();
                UpdateState("校验通过，正在准备重启…");
                await Task.Run(()=>job.StartWorker(release));
                handedOff=true;
            }catch(Exception ex){
                UpdateState(cancel.IsCancellationRequested?"下载已取消，当前版本未改变":UpdateFailure(ex),true);
            }finally{
                if(!handedOff&&job!=null)job.Clean();
                if(installHandoff&&!handedOff){IsEnabled=true;if(pref.Sync)timer.Start();}
                installHandoff=false;downloading=false;updateCancel=null;PaintUpdates();
                if(handedOff||exitAfterCancel)Close();
            }
        }
    }
}
