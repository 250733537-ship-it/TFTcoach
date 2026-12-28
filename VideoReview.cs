using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using Windows.Media.Editing;
using Windows.Storage;

// Decode just the selected frame. The video and timestamps stay in the chosen folder.
internal sealed class VideoReview {
    readonly MediaComposition movie=new MediaComposition();
    int width,height;
    public long End,Shown;
    public long[] Marks=new long[0];
    public async Task Load(string path){
        var file=await StorageFile.GetFileFromPathAsync(path);
        var clip=await MediaClip.CreateFromFileAsync(file);
        var size=clip.GetVideoEncodingProperties();
        if(size.Width<320||size.Height<200||size.Width>8192||size.Height>4320||clip.OriginalDuration.TotalMilliseconds<1)
            throw new InvalidDataException("请选择有效的游戏录像");
        double scale=Math.Min(1,2560d/size.Width);
        width=(int)(size.Width*scale);height=(int)(size.Height*scale);
        End=Math.Max(0,(long)clip.OriginalDuration.TotalMilliseconds-1);
        movie.Clips.Add(clip);
        var sidecar=Path.ChangeExtension(path,"marks.csv");
        if(File.Exists(sidecar)&&new FileInfo(sidecar).Length<=1024*1024)
            Marks=File.ReadLines(sidecar).Take(20000).Select(line=>{
                long ms;return long.TryParse(line.Split(',')[0],out ms)?ms:-1L;
            }).Where(ms=>ms>=0&&ms<=End).Distinct().OrderBy(ms=>ms).ToArray();
    }
    public async Task<BitmapSource> Frame(long ms,Func<bool> stale=null){
        foreach(int offset in new[]{0,200,-200,400,-400,600,-600,1000,-1000}){
            if(stale!=null&&stale())throw new OperationCanceledException();
            long at=Math.Min(End,Math.Max(0,ms+offset));
            var pic=await Decode(at);
            int lit=0;byte[] line=new byte[4*width];
            for(int y=height/28;y<height;y+=Math.Max(1,height/14)){
                pic.CopyPixels(new Int32Rect(0,y,width,1),line,4*width,0);
                for(int i=0;i<line.Length;i+=32)
                    if(line[i]+line[i+1]+line[i+2]>110&&++lit>=16){Shown=at;return pic;}
            }
        }
        throw new InvalidDataException("这一秒附近都是黑帧，请往前或往后拖动。");
    }
    async Task<BitmapSource> Decode(long ms){
        using(var thumb=await movie.GetThumbnailAsync(TimeSpan.FromMilliseconds(Math.Max(0,Math.Min(End,ms))),width,height,VideoFramePrecision.NearestFrame))
        using(var bytes=thumb.AsStreamForRead()){
            var img=new BitmapImage();
            img.BeginInit();img.CacheOption=BitmapCacheOption.OnLoad;img.StreamSource=bytes;img.EndInit();
            var result=new FormatConvertedBitmap(img,PixelFormats.Bgr32,null,0);
            result.Freeze();return result;
        }
    }
}

partial class Desk {
    static string VideoTime(long ms){return TimeSpan.FromMilliseconds(ms).ToString(@"hh\:mm\:ss\.fff");}
    async void OpenRecording(){
        if(recordJob!=null||stream!=null||importing)return;
        if(liveRoot==null)BuildLive();
        var pick=new OpenFileDialog{Title="选择一段本机对局录像",Filter="MP4 录像|*.mp4",CheckFileExists=true};
        if(Directory.Exists(recordingPrefs.Directory))pick.InitialDirectory=recordingPrefs.Directory;
        if(pick.ShowDialog(this)!=true)return;
        importing=true;SyncControls();
        var clip=new VideoReview();
        try{
            RecordMessage("正在打开本机录像…");
            await clip.Load(pick.FileName);
        }catch(Exception ex){RecordMessage("无法读取录像 · "+ex.GetBaseException().Message,Gold);return;}
        finally{importing=false;SyncControls();}
        if(closing)return;
        RecordMessage("");
        ReviewWindow(clip,Path.GetFileName(pick.FileName)).ShowDialog();
    }
    Window ReviewWindow(VideoReview clip,string name){
        var root=new DockPanel{Margin=new Thickness(16)};
        var win=new Window{Owner=this,Title="弈册 · 录像标注   /   "+name,Content=root,Background=ColorOf(Ink),FontFamily=FontFamily,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,Width=Math.Min(1120,SystemParameters.WorkArea.Width*.94),
            Height=Math.Min(775,SystemParameters.WorkArea.Height*.94),MinWidth=760,MinHeight=440};
        var pic=new Image{Stretch=Stretch.Uniform};
        var notes=Txt("",13,Grey,false,7);
        var pos=Txt("",13,Mint,true);pos.VerticalAlignment=VerticalAlignment.Center;
        var slider=new Slider{Minimum=0,Maximum=clip.End,IsMoveToPointEnabled=true,LargeChange=1000,SmallChange=200,Margin=new Thickness(0,8,0,10)};
        Action<long> seek=ms=>slider.Value=Math.Max(0,Math.Min(clip.End,ms));
        var prev=Small("上个标记",()=>seek(clip.Marks.LastOrDefault(x=>x<slider.Value)));
        var next=Small("下个标记",()=>seek(clip.Marks.FirstOrDefault(x=>x>slider.Value)));
        var scan=Small("识别与教学",()=>{},true);
        var buttons=Row(prev,next,Small("退 1 秒",()=>seek((long)slider.Value-1000)),Small("进 1 秒",()=>seek((long)slider.Value+1000)),scan);
        var row=new DockPanel();
        DockAt(row,buttons,Dock.Right);row.Children.Add(pos);
        DockAt(root,row,Dock.Bottom);DockAt(root,slider,Dock.Bottom);
        DockAt(root,notes,Dock.Top);
        root.Children.Add(new Border{Background=ColorOf("#08101F"),Child=pic});
        bool ended=false,pending=false,reading=false,scanning=false;
        var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(130)};
        Action schedule=()=>{
            prev.IsEnabled=clip.Marks.Any(x=>x<slider.Value);next.IsEnabled=clip.Marks.Any(x=>x>slider.Value);
            pos.Text=VideoTime((long)slider.Value)+"  /  "+VideoTime(clip.End)+"    ·    "+clip.Marks.Length+" 个标记";
            scan.IsEnabled=false;pending=true;timer.Stop();timer.Start();
        };
        timer.Tick+=async (s,e)=>{
            timer.Stop();if(ended||reading||!pending)return;
            reading=true;pending=false;var at=(long)slider.Value;
            try{
                var image=await clip.Frame(at,()=>ended||pending);
                if(ended||pending)return;
                pic.Source=image;scan.IsEnabled=true;
                notes.Text=(at==clip.Shown?"":"已跳过黑帧，实际取帧 "+VideoTime(clip.Shown)+"。")+"选一帧清晰的备战画面。勾选「下局也记住」可保存外观特征。";
            }catch(Exception ex){if(!ended&&!pending){pic.Source=null;notes.Text="读取画面失败 · "+ex.GetBaseException().Message;}}
            finally{reading=false;if(!ended&&pending)timer.Start();}
        };
        slider.ValueChanged+=(s,e)=>schedule();
        scan.Click+=async (s,e)=>{
            if(pic.Source==null||scanning||pending||reading)return;
            scanning=true;buttons.IsEnabled=slider.IsEnabled=false;
            notes.Text="正在本机识别这帧的棋子和羁绊…";
            try{
                await LabelFrame(win,(BitmapSource)pic.Source,clip.Shown);
                notes.Text="可继续选帧校正。标记只记录时间，英雄名需要手动确认。";
            }catch(Exception ex){notes.Text="分析失败 · "+ex.GetBaseException().Message;}
            finally{buttons.IsEnabled=slider.IsEnabled=true;scanning=false;}
        };
        win.Closing+=(s,e)=>{if(scanning&&!closing)e.Cancel=true;};
        win.Closed+=(s,e)=>{ended=true;timer.Stop();pic.Source=null;};
        win.Loaded+=(s,e)=>{seek(clip.Marks.FirstOrDefault());schedule();};
        return win;
    }
    async Task LabelFrame(Window owner,BitmapSource image,long ms){
        if(!YoloCpu.Installed)throw new InvalidOperationException("缺少本机 YOLO 运行库，请检查 detector 目录。");
        var snap=db;var map=regions;CancelCoach();
        var frame=await Task.Run(async ()=>{
            using(var bmp=LiveEngine.FromPreview(image))
            using(var local=new VisionSession(5,true,true))
                return await LiveEngine.Process(bmp,"录像取帧 "+VideoTime(ms),map,snap,null,"",CancellationToken.None,local).ConfigureAwait(false);
        });
        if(closing||!owner.IsVisible)return;
        if(db!=snap)throw new InvalidOperationException("榜单已更新，请重新识别。");
        lineup.Clear();Accept(frame);
        if(frame.Data.Draft){
            var draft=new Window{Owner=owner,Title="弈册 · 海克斯三选一   /   "+VideoTime(ms),Background=ColorOf(Ink),
                Content=Box(Scroll(DraftPanel(advice,used,false))),Width=515,Height=465,WindowStartupLocation=WindowStartupLocation.CenterOwner};
            draft.ShowDialog();return;
        }
        var labels=new Window{Owner=owner,Title="弈册 · 录像棋子标名   /   "+VideoTime(ms),Background=ColorOf(Ink),Content=DetectionView(),
            Width=Math.Min(1180,SystemParameters.WorkArea.Width*.94),Height=Math.Min(765,SystemParameters.WorkArea.Height*.94),
            WindowStartupLocation=WindowStartupLocation.CenterOwner};
        labels.ShowDialog();
    }
}
