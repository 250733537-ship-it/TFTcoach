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

    GameRecording recordJob;
    CancellationTokenSource recordStop;
    DispatcherTimer recordTimer;
    TextBox recordPath;
    Button recordTop,recordPick,recordMark,recordStart,reviewVideo,savePath,restorePath;
    ComboBox recordRate;
    TextBlock recordNote,recordFeedback,recordHint;
    RecordPrefs recordingPrefs;
    int RecordFps {get{return VideoRates[Math.Max(0,recordRate.SelectedIndex)];}}

    UIElement RecordingBar(){
        recordingPrefs=RecordPrefs.Load();
        if(!VideoRates.Contains(recordingPrefs.Fps))recordingPrefs.Fps=5;
        recordPath=new TextBox{Text=recordingPrefs.Directory??"",MaxLength=240,Height=35,Padding=new Thickness(10,4,10,4),
            VerticalContentAlignment=VerticalAlignment.Center,ToolTip="选择文件夹或粘贴目录后按回车保存"};
        recordFeedback=Txt("",13,Grey);
        recordHint=Label("粘贴本机目录，或点击右侧选择文件夹",13,Muted);
        recordHint.IsHitTestVisible=false;recordHint.Margin=new Thickness(12,0,0,0);
        recordPick=Btn("选择文件夹",ChooseDirectory);
        savePath=Btn("保存路径",()=>SaveDirectory(),true);
        restorePath=Btn("撤销",()=>{recordPath.Text=recordingPrefs.Directory??"";DirectoryStatus();});
        recordPath.TextChanged+=(s,e)=>DirectoryStatus();
        recordPath.KeyDown+=(s,e)=>{if(e.Key==Key.Enter){e.Handled=true;SaveDirectory();}};
        recordRate=SelectList(VideoRates.Select(i=>i+" 帧 / 秒").ToArray(),Array.IndexOf(VideoRates,recordingPrefs.Fps),162);
        recordRate.SelectionChanged+=(s,e)=>{
            if(recordJob!=null||recordingPrefs.Fps==RecordFps)return;
            var next=new RecordPrefs{Directory=recordingPrefs.Directory,Fps=RecordFps};
            try{
                next.Save();recordingPrefs=next;DirectoryStatus();
                UpdateLabel("录像帧率已保存 · "+next.Fps+" 帧 / 秒");
            }catch(Exception ex){
                recordRate.SelectedIndex=Array.IndexOf(VideoRates,recordingPrefs.Fps);
                DirectoryStatus("帧率未保存 · "+ex.GetBaseException().Message,true);
            }
        };
        recordNote=Label("",12,Grey);recordNote.Visibility=Visibility.Collapsed;
        recordMark=Btn("标记",MarkRecording);
        recordMark.IsEnabled=false;recordMark.Visibility=Visibility.Collapsed;
        recordMark.ToolTip="为当前录像标记时间，停止后生成同名 .marks.csv。";
        recordStart=Btn("开始录像",ToggleRecording);
        recordStart.Margin=new Thickness(0);
        recordStart.ToolTip="可独立录像，仅捕获游戏窗口，静音 MP4。";
        reviewVideo=Btn("录像标注",OpenRecording);
        reviewVideo.ToolTip="停止采集和录像后，可导入本机 MP4 逐帧核对。";
        var setup=IconButton("录像设置",VideoIcon,()=>OpenSettings(SettingTab.Recording));
        setup.ToolTip="保存路径、录像帧率和打开目录";
        recordTimer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(400)};
        recordTimer.Tick+=(s,e)=>RecordStatus();
        DirectoryStatus();
        return Row(setup,reviewVideo,recordMark,recordStart);
    }
    FrameworkElement RecordingPreferences(){
        var panel=new StackPanel();
        var pathRow=new DockPanel();
        recordPick.Margin=new Thickness(8,0,0,0);DockAt(pathRow,recordPick,Dock.Right);
        var entry=new Grid();entry.Children.Add(recordPath);entry.Children.Add(recordHint);pathRow.Children.Add(entry);
        var pathBox=new StackPanel();
        Spaced(pathBox,pathRow,0,12);
        var actions=Row(restorePath,savePath,Btn("打开目录",OpenDirectory));
        var state=new DockPanel();DockAt(state,actions,Dock.Right);
        recordFeedback.VerticalAlignment=VerticalAlignment.Center;
        recordFeedback.Margin=new Thickness(0,0,12,0);state.Children.Add(recordFeedback);pathBox.Children.Add(state);
        panel.Children.Add(SettingCard("录像保存路径","选择文件夹后自动保存。手动输入后，按回车或点击「保存路径」。",pathBox));
        panel.Children.Add(SettingCard("录制质量",null,SettingRow("录像帧率","训练采样建议用 5 帧。10 或 15 帧更流畅，文件也更大。",recordRate)));
        panel.Children.Add(SettingCard("录像与标注","只录游戏窗口，保存为静音 MP4。教学采集与录制可单独使用。点「标记」可在录像旁保存对应的时间点。",
            Row(Btn("前往实时教学",()=>Go(5)))));
        return panel;
    }
    void DirectoryStatus(string text="",bool error=false){
        bool on=recordJob!=null,dirty=recordPath.Text!=(recordingPrefs.Directory??"");
        recordPath.IsReadOnly=on;
        recordPick.IsEnabled=recordRate.IsEnabled=!on;
        savePath.IsEnabled=!on&&dirty;
        restorePath.Visibility=!on&&dirty?Visibility.Visible:Visibility.Collapsed;
        recordHint.Visibility=recordPath.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
        recordFeedback.Text=text!=""?text:on?"录像中，结束后可修改设置。":dirty?"路径尚未保存":String.IsNullOrWhiteSpace(recordingPrefs.Directory)?"首次录像时也可选择目录。":"已保存到本机";
        recordFeedback.Foreground=ColorOf(error||dirty?Gold:on||recordingPrefs.Directory==""?Grey:Mint);
    }
    void RecordMessage(string message,string color=Grey,string tip=null){
        if(page==3&&recordJob==null)UpdateLabel(message);
        recordNote.Text=message;recordNote.Foreground=ColorOf(color);recordNote.ToolTip=tip??message;
        recordNote.Visibility=string.IsNullOrEmpty(message)?Visibility.Collapsed:Visibility.Visible;
    }
    bool SaveDirectory(){
        if(recordJob!=null)return false;
        try{
            var path=GameRecording.ValidateFolder(recordPath.Text);
            if(recordingPrefs.Directory!=path||recordingPrefs.Fps!=RecordFps){
                var cfg=new RecordPrefs{Directory=path,Fps=RecordFps};
                cfg.Save();recordingPrefs=cfg;
            }
            recordPath.Text=path;
            DirectoryStatus("已保存，下次录像自动使用");
            return true;
        }catch(Exception ex){DirectoryStatus("目录未保存 · "+ex.GetBaseException().Message,true);return false;}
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
        }catch(Exception ex){DirectoryStatus(ex.GetBaseException().Message,true);}
    }
    void RecordControls(){
        bool on=recordJob!=null;
        DirectoryStatus();
        recordMark.Visibility=on?Visibility.Visible:Visibility.Collapsed;
        reviewVideo.Visibility=on?Visibility.Collapsed:Visibility.Visible;
        recordStart.Content=on?"停止录像":"开始录像";
        recordStart.Background=ColorOf(on?"#A23850":"#263754");
        UpdateActivity();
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
        if(closing||importing)return;
        if(recordPath.Text!=(recordingPrefs.Directory??"")){
            OpenSettings(SettingTab.Recording);DirectoryStatus("请先保存或撤销修改后的路径，再开始录像。",true);return;
        }
        if(string.IsNullOrWhiteSpace(recordingPrefs.Directory)&&!ChooseFolder())return;
        if(!SaveDirectory()){OpenSettings(SettingTab.Recording);return;}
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
