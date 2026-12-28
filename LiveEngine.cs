using System;
using System.Windows.Media.Imaging;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
using System.IO;

public class ScanFrame {
    public BitmapSource Image;
    public Readout Data;
    public DateTime Time;
    public string Source;
    public long Elapsed;
    public int Width,Height;
}
public static class LiveEngine {
    static readonly SemaphoreSlim serial=new SemaphoreSlim(1,1);
    public static Bitmap FromPreview(BitmapSource src){
        int w=src.PixelWidth,h=src.PixelHeight;
        var b=new Bitmap(w,h,PixelFormat.Format32bppRgb);
        var data=b.LockBits(new Rectangle(0,0,w,h),ImageLockMode.WriteOnly,PixelFormat.Format32bppRgb);
        try{src.CopyPixels(System.Windows.Int32Rect.Empty,data.Scan0,h*data.Stride,data.Stride);}
        finally{b.UnlockBits(data);}
        return b;
    }
    public static Bitmap Import(string file){
        using(var image=Image.FromFile(file)){
            if(image.Width>8192||image.Height>4320||image.Width<320||image.Height<200)throw new Exception("请选择 320×200 至 8192×4320 的游戏图片。");
            var b=new Bitmap(image.Width,image.Height,PixelFormat.Format32bppRgb);
            using(var g=Graphics.FromImage(b))g.DrawImage(image,new Rectangle(0,0,b.Width,b.Height),new Rectangle(0,0,image.Width,image.Height),GraphicsUnit.Pixel);
            return b;
        }
    }
    public static async Task<ScanFrame> Process(Bitmap screen,string name,HudMap map,Snapshot snap,Settings vision,string key,CancellationToken ct,VisionSession session=null){
        await serial.WaitAsync(ct).ConfigureAwait(false);
        try{
            var sw=Stopwatch.StartNew();
            var f=new ScanFrame{Width=screen.Width,Height=screen.Height,Source=name,Time=DateTime.Now};
            try{f.Data=await HudReader.Recognize(screen,map,snap,ct).ConfigureAwait(false);}
            catch(Exception ex){if(vision==null&&session==null)throw;f.Data=new Readout{Notice="OCR 不可用  "+ex.GetBaseException().Message};}
            ct.ThrowIfCancellationRequested();
            using(var small=HudReader.Resize(screen,1440)){
                var bytes=HudReader.Bytes(small);
                bool dark=true;
                for(int i=0;i<bytes.Length-4;i+=388)if(bytes[i]+bytes[i+1]+bytes[i+2]>100){dark=false;break;}
                if(dark)throw new Exception("画面全黑或不可读。请检查游戏窗口或使用无边框模式。");
                f.Image=BitmapSource.Create(small.Width,small.Height,96,96,System.Windows.Media.PixelFormats.Bgr32,null,bytes,small.Width*4);f.Image.Freeze();
                if(f.Data.Draft&&session!=null)session.PauseLearning();
                else if(!f.Data.Draft&&session!=null)f.Data=session.Read(small,map,snap,f.Data,ct,bytes);
                else if(!f.Data.Draft&&vision!=null){
                    try{f.Data=LocalSight.Scan(vision,key,small,snap,f.Data,ct);}
                    catch(Exception ex){f.Data.Notice="本机视觉未成功，已退回 OCR。"+ex.GetBaseException().Message;}
                }
                f.Data.AugmentImage=AugmentScan.Read(bytes,small.Width,small.Height,f.Data.Draft);
            }
            ct.ThrowIfCancellationRequested();
            f.Elapsed=sw.ElapsedMilliseconds;
            return f;
        }finally{serial.Release();}
    }
}
