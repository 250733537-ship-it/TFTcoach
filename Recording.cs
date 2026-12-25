using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Windows.Media;
using Windows.Media.Core;
using Windows.Media.MediaProperties;
using Windows.Media.Transcoding;
using Windows.Graphics.Imaging;

// One silent H.264 video. The clock only advances while the game is not minimized.
public sealed class GameRecording {
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern bool GetDiskFreeSpaceEx(string directory,out ulong available,out ulong total,out ulong free);
    public static void CheckSpace(string directory,bool starting){
        ulong available,total,free;
        if(!GetDiskFreeSpaceEx(directory,out available,out total,out free))throw new IOException("无法读取录像目录，请重新选择");
        if(available<(starting?512UL:256UL)*1024*1024)throw new IOException(starting?"录像盘可用空间不足 512 MB":"可用空间不足 256 MB，已停止录像");
    }
    public static string ValidateFolder(string value){
        var path=(value??"").Trim().Trim('"');
        if(path.Length<3||!Path.IsPathRooted(path)||path.StartsWith(@"\\")||path[1]!=':'||(path[2]!='\\'&&path[2]!='/'))
            throw new IOException("请先选择本机录像文件夹");
        path=Path.GetFullPath(path);
        if(!Directory.Exists(path))throw new DirectoryNotFoundException("录像目录不存在，请重新选择");
        if(path.Length>190)throw new IOException("录像目录路径过长，请选择上层目录");
        CheckSpace(path,true);
        using(new FileStream(Path.Combine(path,".tft-write-"+Guid.NewGuid().ToString("N")+".tmp"),FileMode.CreateNew,FileAccess.Write,FileShare.None,1,FileOptions.DeleteOnClose)){}
        return path;
    }
    readonly int fps;
    readonly string folder,version;
    readonly Stopwatch timeline=new Stopwatch();
    readonly List<long> marks=new List<long>();
    readonly CancellationToken stop;
    GameWindow window;
    VideoFrame first;
    long lastTicks=-1;
    long nextCheck,deadline;
    public volatile string State="等待对局窗口";
    public volatile string Reason="";
    public volatile string FileName;
    public volatile string Format="";
    public volatile int Frames;
    public volatile bool Finished,Paused;
    public long Milliseconds {get{return Math.Max(0,Interlocked.Read(ref lastTicks)/TimeSpan.TicksPerMillisecond);}}
    public int MarkCount {get{return marks.Count;}}
    public void Mark(){
        if(Frames==0||Paused||Finished||stop.IsCancellationRequested)return;
        long ms=Milliseconds;
        if(marks.Count==0||marks[marks.Count-1]!=ms)marks.Add(ms);
    }
    public void WriteMarks(){
        if(!Finished||marks.Count==0)return;
        using(var f=new FileStream(Path.ChangeExtension(FileName,"marks.csv"),FileMode.CreateNew,FileAccess.Write))
        using(var writer=new StreamWriter(f,new UTF8Encoding(true))){
            writer.WriteLine("video_ms,video_time");
            foreach(var ms in marks)writer.WriteLine(ms+","+TimeSpan.FromMilliseconds(ms).ToString(@"hh\:mm\:ss\.fff"));
        }
    }
    public GameRecording(string path,int rate,int set,string patch,CancellationToken token){
        folder=path;fps=rate;stop=token;
        if(rate!=5&&rate!=10&&rate!=15)throw new ArgumentException("录像帧率不支持");
        version="S"+set+"_"+(System.Text.RegularExpressions.Regex.IsMatch(patch??"",@"\A\d+\.\d+[a-z]?\z")?patch:"local");
    }
    public async Task Run(int type){
        ValidateFolder(folder);
        while(!stop.IsCancellationRequested){
            var target=GameWindow.Connect(type);
            if(target!=null){
                using(target)await Capture(target).ConfigureAwait(false);
                return;
            }
            await Task.Delay(1200,stop).ConfigureAwait(false);
        }
    }
    async Task<VideoFrame> Read(){
        int missed=0;
        while(!stop.IsCancellationRequested&&window.Alive){
            if(window.Minimized){
                Paused=true;timeline.Stop();State="游戏最小化，录像暂停";
                await Task.Delay(350,stop).ConfigureAwait(false);
                continue;
            }
            try{
                var frame=await window.TakeVideo(stop).ConfigureAwait(false);
                try{
                    if(!window.Minimized&&await Visible(frame).ConfigureAwait(false)){
                        if(Paused){Paused=false;if(Frames>0)timeline.Start();}
                        return frame;
                    }
                }catch{frame.Dispose();throw;}
                frame.Dispose();
                if(++missed>=5){
                    timeline.Stop();Paused=true;
                    State="等待清晰画面 · 持续黑屏可改为无边框模式";
                }
                await Task.Delay(missed>=5?250:32,stop).ConfigureAwait(false);
            }
            catch(OperationCanceledException){
                if(stop.IsCancellationRequested||!window.Alive)return null;
                if(window.Minimized)continue;
                State="等待新画面";
            }
        }
        if(!stop.IsCancellationRequested)Reason="对局窗口已关闭";
        return null;
    }
    // Check requested frames only. The thumbnail is never written to disk.
    public static async Task<bool> Visible(VideoFrame frame){
        using(var preview=new VideoFrame(BitmapPixelFormat.Bgra8,96,54)){
            await frame.CopyToAsync(preview).AsTask().ConfigureAwait(false);
            var rgb=new byte[96*54*4];
            preview.SoftwareBitmap.CopyToBuffer(rgb.AsBuffer());
            int lit=0;
            for(int i=0;i<rgb.Length;i+=4)
                if(rgb[i]+rgb[i+1]+rgb[i+2]>110&&++lit>=32)return true;
            return false;
        }
    }
    static MediaEncodingProfile Profile(int w,int h,int rate){
        var output=MediaEncodingProfile.CreateMp4(VideoEncodingQuality.HD1080p);
        output.Audio=null;
        double scale=Math.Min(1,Math.Min(3840d/w,2160d/h));
        output.Video.Width=(uint)(w*scale)&~1u;
        output.Video.Height=(uint)(h*scale)&~1u;
        output.Video.FrameRate.Numerator=(uint)rate;output.Video.FrameRate.Denominator=1;
        output.Video.PixelAspectRatio.Numerator=output.Video.PixelAspectRatio.Denominator=1;
        output.Video.Bitrate=(uint)Math.Max(1200000,Math.Min(22000000,output.Video.Width*(double)output.Video.Height*(1.0+rate*.13)));
        return output;
    }
    public async Task Capture(GameWindow game){
        window=game;
        State="正在连接游戏画面";
        bool created=false;
        try{
            first=await Read().ConfigureAwait(false);
            if(first==null)return;
            stop.ThrowIfCancellationRequested();
            var size=first.Direct3DSurface.Description;
            int w=size.Width,h=size.Height;
            var input=VideoEncodingProperties.CreateUncompressed(MediaEncodingSubtypes.Bgra8,(uint)w,(uint)h);
            input.FrameRate.Numerator=(uint)fps;input.FrameRate.Denominator=1;
            input.PixelAspectRatio.Numerator=input.PixelAspectRatio.Denominator=1;
            var source=new MediaStreamSource(new VideoStreamDescriptor(input)){BufferTime=TimeSpan.Zero};
            source.Starting+=Start;
            source.SampleRequested+=Next;
            var profile=Profile(w,h,fps);
            Format=profile.Video.Width+"×"+profile.Video.Height+" · "+fps+" 帧/秒";
            State="正在启动编码器";
            FileName=Path.Combine(folder,"TFT_"+version+"_"+DateTime.Now.ToString("yyyyMMdd_HHmmss")+"_"+Guid.NewGuid().ToString("N").Substring(0,6)+".mp4");
            try{
                using(var disk=new FileStream(FileName,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.Read,65536,true)){
                    created=true;
                    using(var sink=disk.AsRandomAccessStream()){
                        var encoder=new MediaTranscoder{HardwareAccelerationEnabled=true};
                        var ready=await encoder.PrepareMediaStreamSourceTranscodeAsync(source,sink,profile).AsTask().ConfigureAwait(false);
                        if(!ready.CanTranscode)throw new InvalidOperationException("Windows 无法启动 H.264 编码器  "+ready.FailureReason);
                        // Normal stop signals end of stream so the MP4 index is finalized.
                        // Only abandon the encoder if the driver never responds to end of stream.
                        using(var limit=new CancellationTokenSource())
                        using(stop.Register(()=>limit.CancelAfter(12000)))
                            await ready.TranscodeAsync().AsTask(limit.Token).ConfigureAwait(false);
                        await sink.FlushAsync().AsTask().ConfigureAwait(false);
                        Finished=Frames>0&&sink.Size>0;
                    }
                }
            }finally{source.SampleRequested-=Next;source.Starting-=Start;}
        }finally{
            timeline.Stop();
            if(first!=null){first.Dispose();first=null;}
            if(created&&!Finished&&Frames==0){try{File.Delete(FileName);}catch{}}
        }
    }
    void Start(MediaStreamSource sender,MediaStreamSourceStartingEventArgs args){args.Request.SetActualStartPosition(TimeSpan.Zero);}
    async void Next(MediaStreamSource sender,MediaStreamSourceSampleRequestedEventArgs args){
        var request=args.Request;
        var hold=request.GetDeferral();
        try{
            var step=TimeSpan.TicksPerSecond/fps;
            if(first==null){
                long wait=deadline-timeline.Elapsed.Ticks;
                if(wait>=TimeSpan.TicksPerMillisecond)await Task.Delay(TimeSpan.FromTicks(wait),stop).ConfigureAwait(false);
                if(timeline.ElapsedMilliseconds>=nextCheck){CheckSpace(folder,false);nextCheck=timeline.ElapsedMilliseconds+3000;}
            }
            var frame=first??await Read().ConfigureAwait(false);
            first=null;
            if(frame==null)return;
            // The sample takes its own reference to the copied surface. Release our wrapper
            // immediately instead of retaining a collection of frames until encoder callbacks.
            using(frame){
                if(Frames==0)timeline.Start();
                long stamp=Frames==0?0:timeline.Elapsed.Ticks;
                deadline=Math.Max(deadline+step,stamp+step/2);
                var sample=MediaStreamSample.CreateFromDirect3D11Surface(frame.Direct3DSurface,TimeSpan.FromTicks(stamp));
                sample.Duration=TimeSpan.FromTicks(step);
                request.Sample=sample;
                Interlocked.Exchange(ref lastTicks,stamp);
                Frames++;
                State="录像中";
            }
        }catch(OperationCanceledException){if(!stop.IsCancellationRequested)Reason="画面采集中断";}
        catch(Exception ex){Reason=ex.GetBaseException().Message;}
        finally{hold.Complete();}
    }
}
