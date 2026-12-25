using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

partial class Desk {
    sealed class RecordPrefs {
        public string Directory="";
        public int Fps=5;
        static string FilePath {get{return Path.Combine(Db.Root,"recording.json");}}
        public static RecordPrefs Load(){
            try{return Db.Json().Deserialize<RecordPrefs>(File.ReadAllText(FilePath))??new RecordPrefs();}
            catch{return new RecordPrefs();}
        }
        public void Save(){Db.Save(FilePath,Db.Json().Serialize(this));}
    }
    sealed class FolderOwner:Forms.IWin32Window {
        public IntPtr Handle{get;private set;}
        public FolderOwner(Window w){Handle=new System.Windows.Interop.WindowInteropHelper(w).Handle;}
    }
    static readonly int[] VideoRates={5,10,15};
    const string RecordHelp="仅录游戏窗口 · 静音 MP4 · 可单独录像，无需开始采集。点击「标记」记下需要复查的时间点。";
    GameRecording recordJob;
    CancellationTokenSource recordStop;
    DispatcherTimer recordTimer;
    TextBox recordPath;
    Button recordTop,recordPick,recordMark,recordStart,reviewVideo;
    ComboBox recordRate;
    TextBlock recordNote;
    RecordPrefs recordingPrefs;
    int RecordFps {get{return VideoRates[Math.Max(0,recordRate.SelectedIndex)];}}

    UIElement RecordingBar(){
        recordingPrefs=RecordPrefs.Load();
        var panel=new StackPanel();
        var row=new DockPanel();
        var title=Label("对局录像",14,White,true);
        title.Margin=new Thickness(0,0,13,0);title.VerticalAlignment=VerticalAlignment.Center;
        DockAt(row,title,Dock.Left);
        recordPath=new TextBox{Text=recordingPrefs.Directory??"",MaxLength=240,Height=31,Padding=new Thickness(9,4,9,4),
            FontSize=13,VerticalContentAlignment=VerticalAlignment.Center,ToolTip="选择文件夹或粘贴完整目录，按回车保存。只在本机记录这个路径。"};
        var hint=Txt("选择录像目录，或粘贴文件夹路径",12,Grey);
        hint.IsHitTestVisible=false;hint.VerticalAlignment=VerticalAlignment.Center;hint.Margin=new Thickness(10,0,0,0);
        hint.Visibility=recordPath.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
        recordPath.TextChanged+=(s,e)=>hint.Visibility=recordPath.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
        recordPath.KeyDown+=(s,e)=>{if(e.Key==Key.Enter){e.Handled=true;SaveDirectory();}};
        var box=new Grid{Margin=new Thickness(0,0,8,0)};
        box.Children.Add(recordPath);box.Children.Add(hint);
        recordPick=Small("选择目录",ChooseDirectory);
        var open=Small("打开目录",OpenDirectory);
        recordRate=SelectList(VideoRates.Select(i=>i+" 帧/秒").ToArray(),Math.Max(0,Array.IndexOf(VideoRates,recordingPrefs.Fps)),102);
        recordRate.ToolTip="训练采样建议 5 帧/秒。10 或 15 帧运动更连贯，文件更大。";
        recordRate.SelectionChanged+=(s,e)=>{if(!string.IsNullOrWhiteSpace(recordPath.Text)&&recordJob==null)SaveDirectory();};
        recordMark=Small("标记",MarkRecording);
        recordMark.IsEnabled=false;recordMark.ToolTip="为当前录像标记时间，用于复查漏识别或认错的棋子。停止后生成同名 .marks.csv。";
        recordStart=Small("开始录像",ToggleRecording,true);
        recordStart.Margin=new Thickness(0);
        recordStart.ToolTip="只录上方选定的游戏窗口，不录桌面、麦克风或系统声音。";
        reviewVideo=Small("录像标注",OpenRecording);
        reviewVideo.ToolTip="停止采集与录像后，从本地 MP4 选择一帧标名。只用本机 YOLO，不调用 DSH。";
        DockAt(row,Row(recordPick,open,reviewVideo,recordRate,recordMark,recordStart),Dock.Right);
        row.Children.Add(box);panel.Children.Add(row);
        recordNote=Txt(RecordHelp,12,Grey);
        recordNote.TextWrapping=TextWrapping.NoWrap;recordNote.TextTrimming=TextTrimming.CharacterEllipsis;
        recordNote.Margin=new Thickness(0,4,0,0);panel.Children.Add(recordNote);
        recordTimer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(400)};
        recordTimer.Tick+=(s,e)=>RecordStatus();
        return new Border{CornerRadius=new CornerRadius(8),Background=ColorOf(PanelBg),Padding=new Thickness(12,8,12,6),Child=panel};
    }
    void RecordMessage(string message,string color=Grey,string tip=null){
        recordNote.Text=message;recordNote.Foreground=ColorOf(color);recordNote.ToolTip=tip??message;
    }
    bool SaveDirectory(){
        try{
            var path=GameRecording.ValidateFolder(recordPath.Text);
            if(recordingPrefs.Directory!=path||recordingPrefs.Fps!=RecordFps){
                var cfg=new RecordPrefs{Directory=path,Fps=RecordFps};
                cfg.Save();recordingPrefs=cfg;
            }
            recordPath.Text=path;
            RecordMessage("已记住录像目录 · "+RecordHelp);
            return true;
        }catch(Exception ex){RecordMessage("目录未保存 · "+ex.GetBaseException().Message,Gold);return false;}
    }
    bool ChooseFolder(){
        using(var pick=new Forms.FolderBrowserDialog{Description="选择对局录像保存目录",ShowNewFolderButton=true}){
            if(Directory.Exists(recordPath.Text))pick.SelectedPath=recordPath.Text;
            if(pick.ShowDialog(new FolderOwner(this))!=Forms.DialogResult.OK)return false;
            recordPath.Text=pick.SelectedPath;
            return true;
        }
    }
    void ChooseDirectory(){if(ChooseFolder())SaveDirectory();}
    void OpenDirectory(){
        try{
            var path=recordPath.Text.Trim().Trim('"');
            if(path.Length<3||path[1]!=':'||!Directory.Exists(path))throw new IOException("请先选择有效的本机录像目录");
            Process.Start(new ProcessStartInfo(Path.GetFullPath(path)){UseShellExecute=true,Verb="open"});
        }catch(Exception ex){RecordMessage(ex.GetBaseException().Message,Gold);}
    }
    void RecordControls(){
        bool on=recordJob!=null;
        recordPath.IsReadOnly=on;
        recordPick.IsEnabled=recordRate.IsEnabled=!on;
        recordStart.Content=on?"停止录像":"开始录像";
        recordStart.Background=ColorOf(on?"#FF9CAE":Mint);
        recordTop.Visibility=on?Visibility.Visible:Visibility.Collapsed;
        recordTop.IsEnabled=recordStart.IsEnabled=true;
        recordMark.IsEnabled=false;
        SyncControls();UpdateLabel();
        if(overlay!=null)DrawOverlay();
    }
    void RecordStatus(){
        var job=recordJob;
        if(job==null||recordStop.IsCancellationRequested)return;
        var time=TimeSpan.FromMilliseconds(job.Milliseconds).ToString(@"hh\:mm\:ss");
        bool live=job.Frames>0&&!job.Paused;
        recordMark.IsEnabled=live;
        recordTop.Content=job.Frames==0?"取消等待录像":(job.Paused?"录像暂停 · 停止":"停止录像  "+time);
        var text=job.State+(job.Frames==0?"":"   "+time+"   ·   "+job.Format+"   ·   "+job.MarkCount+" 个标记")+"   ·   "+(job.FileName==null?"仅匹配游戏窗口，未开始写入":Path.GetFileName(job.FileName));
        RecordMessage(text,live?"#FFA8B6":Gold,job.FileName??text);
    }
    void MarkRecording(){
        if(recordJob==null)return;
        recordJob.Mark();RecordStatus();
    }
    void StopRecording(){
        if(recordStop==null||recordStop.IsCancellationRequested)return;
        recordStop.Cancel();
        recordMark.IsEnabled=recordTop.IsEnabled=recordStart.IsEnabled=false;
        recordStart.Content=recordTop.Content="正在结束";
        RecordMessage("正在结束录像，请稍候…",Gold);
    }
    async void ToggleRecording(){
        if(recordJob!=null){StopRecording();return;}
        if(closing)return;
        if(string.IsNullOrWhiteSpace(recordPath.Text)&&!ChooseFolder())return;
        if(!SaveDirectory())return;
        var cancel=recordStop=new CancellationTokenSource();
        var job=recordJob=new GameRecording(recordingPrefs.Directory,RecordFps,db.Set,db.Patch,cancel.Token);
        int type=liveType.SelectedIndex;
        RecordControls();RecordStatus();recordTimer.Start();
        try{
            await Task.Run(()=>job.Run(type));
            if(job.Finished){
                var name=Path.GetFileName(job.FileName);
                string result="已保存  "+name+"   ·   "+TimeSpan.FromMilliseconds(job.Milliseconds).ToString(@"hh\:mm\:ss");
                try{
                    job.WriteMarks();
                    if(job.MarkCount>0)result+="   ·   "+job.MarkCount+" 个标记已写入 CSV";
                }catch(Exception ex){RecordMessage(result+" · 标记未保存  "+ex.GetBaseException().Message,Gold);return;}
                RecordMessage((job.Reason!=""?job.Reason+" · ":"")+result,job.Reason==""?Mint:Gold,job.FileName);
            }else RecordMessage(job.Reason!=""?job.Reason+"，未录到画面":"已取消，未生成录像");
        }catch(Exception ex){
            if(cancel.IsCancellationRequested&&job.Frames==0)RecordMessage("已取消，未生成录像");
            else RecordMessage("录像未完成 · "+ex.GetBaseException().Message+(job.Frames>0?"  请检查 "+job.FileName:""),Gold);
        }finally{
            recordTimer.Stop();recordStop=null;recordJob=null;cancel.Dispose();
            RecordControls();
            if(closing)Close();
        }
    }
}
