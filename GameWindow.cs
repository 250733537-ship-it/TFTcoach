using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading;
using System.Threading.Tasks;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;
using Windows.Graphics.Imaging;
using Windows.Media;

public sealed class GameWindow:IDisposable {
    [ComImport,Guid("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IGraphicsCaptureItemInterop {
        [PreserveSig]int CreateForWindow(IntPtr hwnd,ref Guid iid,out IntPtr item);
        [PreserveSig]int CreateForMonitor(IntPtr monitor,ref Guid iid,out IntPtr item);
    }
    [DllImport("user32.dll")]static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr hwnd,out int pid);
    [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
    [DllImport("d3d11.dll")]static extern int D3D11CreateDevice(IntPtr adapter,int type,IntPtr software,uint flags,IntPtr levels,uint count,uint sdk,out IntPtr dev,out uint level,out IntPtr context);
    [DllImport("d3d11.dll")]static extern int CreateDirect3D11DeviceFromDXGIDevice(IntPtr dxgi,out IntPtr device);
    static void Release(IntPtr p){if(p!=IntPtr.Zero)Marshal.Release(p);}
    static IDirect3DDevice CreateDevice(){
        IntPtr dev=IntPtr.Zero,context=IntPtr.Zero,dxgi=IntPtr.Zero,native=IntPtr.Zero;
        try{
            uint level;
            Marshal.ThrowExceptionForHR(D3D11CreateDevice(IntPtr.Zero,1,IntPtr.Zero,32,IntPtr.Zero,0,7,out dev,out level,out context));
            Guid iid=new Guid("54EC77FA-1377-44E6-8C32-88FD5F44C84C");
            Marshal.ThrowExceptionForHR(Marshal.QueryInterface(dev,ref iid,out dxgi));
            Marshal.ThrowExceptionForHR(CreateDirect3D11DeviceFromDXGIDevice(dxgi,out native));
            return (IDirect3DDevice)Marshal.GetObjectForIUnknown(native);
        }finally{Release(native);Release(dxgi);Release(context);Release(dev);}
    }
    static GraphicsCaptureItem WindowItem(IntPtr hwnd){
        var api=(IGraphicsCaptureItemInterop)WindowsRuntimeMarshal.GetActivationFactory(typeof(GraphicsCaptureItem));
        Guid iid=new Guid("79C3F95B-31F7-4EC2-A464-632EF5D30760");IntPtr ptr=IntPtr.Zero;
        try{
            Marshal.ThrowExceptionForHR(api.CreateForWindow(hwnd,ref iid,out ptr));
            return (GraphicsCaptureItem)Marshal.GetObjectForIUnknown(ptr);
        }finally{Release(ptr);}
    }
    public readonly IntPtr Hwnd;
    public readonly int Pid;
    public readonly string Title;
    readonly object gate=new object();
    GraphicsCaptureItem item;IDirect3DDevice device;
    Direct3D11CaptureFramePool pool;GraphicsCaptureSession session;
    TaskCompletionSource<Direct3D11CaptureFrame> next,nextVideo;
    static readonly object connections=new object();
    static GameWindow current;
    int users=1;
    volatile bool closed;int width,height;
    public bool Alive{
        get{int pid;return !closed&&IsWindowVisible(Hwnd)&&GetWindowThreadProcessId(Hwnd,out pid)!=0&&pid==Pid;}
    }
    public bool Minimized {get{return IsIconic(Hwnd);}}
    // Match actual game windows only. Do not capture a monitor, launcher, or an arbitrary foreground app.
    public static GameWindow Connect(int mode){
        var names=mode==1?new[]{"TFTTencentClient-Win64-Shipping","TFTTencentClient"}:mode==2?new[]{"League of Legends"}:new[]{"TFTTencentClient-Win64-Shipping","TFTTencentClient","League of Legends"};
        IntPtr h=IntPtr.Zero;int id=0;string name=null;
        foreach(var exe in names)foreach(var p in Process.GetProcessesByName(exe)){
            using(p){
                try{
                    var w=p.MainWindowHandle;
                    if(w==IntPtr.Zero||!IsWindowVisible(w)||IsIconic(w))continue;
                    if(h==IntPtr.Zero||w==GetForegroundWindow()){h=w;id=p.Id;name=exe=="League of Legends"?"英雄联盟对局":"云顶独立客户端";}
                }catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
            }
        }
        return h==IntPtr.Zero?null:Join(h,id,name);
    }
    static GameWindow Join(IntPtr h,int id,string name){
        lock(connections){
            // The recorder and the coach subscribe to one capture session for the same window.
            if(current!=null&&current.Hwnd==h&&current.Pid==id&&current.Alive){
                current.users++;
                return current;
            }
            return current=new GameWindow(h,id,name);
        }
    }
#if CAPTURE_TEST
    public static GameWindow OwnTest(IntPtr w){return Join(w,Process.GetCurrentProcess().Id,"测试");}
#endif
    GameWindow(IntPtr hwnd,int id,string label){
        Hwnd=hwnd;Pid=id;Title=label;
        try{
            if(!Alive||!GraphicsCaptureSession.IsSupported())throw new Exception("当前窗口或系统不支持 Windows 窗口采集");
            item=WindowItem(Hwnd);
            var size=item.Size;width=size.Width;height=size.Height;
            if(width<320||height<200||width>8192||height>4320)throw new Exception("窗口尺寸不适用，请进入正常对局界面");
            device=CreateDevice();
            pool=Direct3D11CaptureFramePool.CreateFreeThreaded(device,DirectXPixelFormat.B8G8R8A8UIntNormalized,2,size);
            session=pool.CreateCaptureSession(item);
            item.Closed+=Lost;pool.FrameArrived+=Arrived;
            session.StartCapture();
        }catch{Dispose();throw;}
    }
    void Lost(GraphicsCaptureItem sender,object args){closed=true;CancelPending();}
    void CancelPending(){
        lock(gate){
            if(next!=null)next.TrySetCanceled();next=null;
            if(nextVideo!=null)nextVideo.TrySetCanceled();nextVideo=null;
        }
    }
    void Arrived(Direct3D11CaptureFramePool source,object args){
        Direct3D11CaptureFrame frame=null;
        try{
            lock(gate){
                if(closed)return;
                frame=source.TryGetNextFrame();
                if(frame==null)return;
                if(next!=null&&next.TrySetResult(frame)){next=null;frame=null;}
                else if(nextVideo!=null&&nextVideo.TrySetResult(frame)){nextVideo=null;frame=null;}
            }
        }catch{closed=true;CancelPending();}
        finally{if(frame!=null)frame.Dispose();}
    }
    async Task<Direct3D11CaptureFrame> Receive(bool video,CancellationToken token){
        token.ThrowIfCancellationRequested();
        var q=new TaskCompletionSource<Direct3D11CaptureFrame>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock(gate){
            if(!Alive||Minimized)throw new OperationCanceledException("游戏已关闭或最小化");
            if((video?nextVideo:next)!=null)throw new Exception("上一帧尚未处理");
            if(video)nextVideo=q;else next=q;
        }
        using(var timeout=CancellationTokenSource.CreateLinkedTokenSource(token)){
            timeout.CancelAfter(video?350:2400);
            using(timeout.Token.Register(()=>{lock(gate){
                if(next==q){next=null;q.TrySetCanceled();}
                if(nextVideo==q){nextVideo=null;q.TrySetCanceled();}
            }}))return await q.Task.ConfigureAwait(false);
        }
    }
    // Copy only requested video frames on the GPU. A pool frame must be returned before reuse.
    public async Task<VideoFrame> TakeVideo(CancellationToken token){
        using(var frame=await Receive(true,token).ConfigureAwait(false)){
            token.ThrowIfCancellationRequested();
            if(frame.ContentSize.Width!=width||frame.ContentSize.Height!=height)
                throw new InvalidOperationException("窗口尺寸已改变，请重新开始录像");
            using(var source=VideoFrame.CreateWithDirect3D11Surface(frame.Surface)){
                var copy=VideoFrame.CreateAsDirect3D11SurfaceBacked(DirectXPixelFormat.B8G8R8A8UIntNormalized,width,height,device);
                try{await source.CopyToAsync(copy).AsTask().ConfigureAwait(false);return copy;}
                catch{copy.Dispose();throw;}
            }
        }
    }
    public async Task<Bitmap> Take(CancellationToken token){
        for(int i=0;i<6;i++){
            var result=await ReadStill(token).ConfigureAwait(false);
            if(result!=null)return result;
            await Task.Delay(35,token).ConfigureAwait(false);
        }
        throw new InvalidOperationException("连续收到黑帧，请检查游戏是否为无边框模式");
    }
    async Task<Bitmap> ReadStill(CancellationToken token){
        using(var frame=await Receive(false,token).ConfigureAwait(false)){
            token.ThrowIfCancellationRequested();
            int w=frame.ContentSize.Width,h=frame.ContentSize.Height;
            if(w>width||h>height||w<320||h<200)throw new Exception("窗口大小已变化，正在重新连接");
            using(var soft=await SoftwareBitmap.CreateCopyFromSurfaceAsync(frame.Surface,BitmapAlphaMode.Ignore).AsTask().ConfigureAwait(false)){
                token.ThrowIfCancellationRequested();
                if(soft.PixelWidth<w||soft.PixelHeight<h||soft.BitmapPixelFormat!=BitmapPixelFormat.Bgra8)throw new Exception("当前窗口格式不支持，请改用无边框窗口");
                int stride=checked(soft.PixelWidth*4);
                var bytes=new byte[checked(stride*soft.PixelHeight)];soft.CopyToBuffer(bytes.AsBuffer());
                int lit=0;
                for(int y=h/100;y<h&&lit<12;y+=Math.Max(1,h/52))
                    for(int x=w/200;x<w&&lit<12;x+=Math.Max(1,w/94)){
                        int i=y*stride+x*4;if(bytes[i]+bytes[i+1]+bytes[i+2]>110)lit++;
                    }
                if(lit<12)return null;
                var bmp=new Bitmap(w,h,PixelFormat.Format32bppRgb);
                try{
                    var data=bmp.LockBits(new Rectangle(0,0,w,h),ImageLockMode.WriteOnly,PixelFormat.Format32bppRgb);
                    try{
                        if(data.Stride==stride)Marshal.Copy(bytes,0,data.Scan0,stride*h);
                        else for(int y=0;y<h;y++)Marshal.Copy(bytes,stride*y,IntPtr.Add(data.Scan0,y*data.Stride),w*4);
                    }finally{bmp.UnlockBits(data);}
                    return bmp;
                }catch{bmp.Dispose();throw;}
            }
        }
    }
    public void Dispose(){
        lock(connections){
            if(users==0||--users!=0)return;
            if(current==this)current=null;
        }
        closed=true;CancelPending();
        if(item!=null){item.Closed-=Lost;item=null;}
        if(pool!=null)pool.FrameArrived-=Arrived;
        if(session!=null){session.Dispose();session=null;}
        if(pool!=null){pool.Dispose();pool=null;}
        if(device!=null){device.Dispose();device=null;}
    }
}

