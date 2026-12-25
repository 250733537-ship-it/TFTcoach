using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;

// x64, ONNX Runtime 1.22.1 public OrtApi ABI. Fixed input/output sizes, owned buffers.
// No execution provider is appended. Both pools are limited to one CPU thread.
internal sealed class YoloCpu : IDisposable {
    const int Width=672,Height=352,Cells=Width/8*(Height/8);
    const string Digest="7788F3F38E9A339003F7D7E1BF47F928287CF409BB5273273149E1282FBF503F";
    [DllImport("kernel32",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern IntPtr LoadLibraryEx(string path,IntPtr file,uint flags);
    [DllImport("kernel32",ExactSpelling=true,CharSet=CharSet.Ansi)]
    static extern IntPtr GetProcAddress(IntPtr h,string name);
    [DllImport("kernel32")] static extern bool FreeLibrary(IntPtr h);
    delegate IntPtr BaseFn();
    delegate IntPtr ApiFn(uint version);
    delegate IntPtr ResultFn(out IntPtr result);
    delegate IntPtr ConfigFn(IntPtr options,int n);
    delegate IntPtr EnvFn(int level,[MarshalAs(UnmanagedType.LPStr)]string label,out IntPtr result);
    delegate IntPtr SessionFn(IntPtr env,byte[] data,UIntPtr size,IntPtr opts,out IntPtr result);
    delegate IntPtr InfoFn(int alloc,int type,out IntPtr ret);
    delegate IntPtr TensorFn(IntPtr info,IntPtr data,UIntPtr bytes,long[] shape,UIntPtr n,int type,out IntPtr value);
    delegate IntPtr RunFn(IntPtr s,IntPtr options,IntPtr[] names,IntPtr[] values,UIntPtr n,IntPtr[] outputs,UIntPtr m,[In,Out]IntPtr[] dst);
    delegate void ReleaseFn(IntPtr p);
    delegate IntPtr MessageFn(IntPtr p);
    static T Fn<T>(IntPtr p) where T:class {return (T)(object)Marshal.GetDelegateForFunctionPointer(p,typeof(T));}
    T Slot<T>(int i)where T:class{return Fn<T>(Marshal.ReadIntPtr(api,i*IntPtr.Size));}
    IntPtr dll,api,env,sess,info;
    readonly IntPtr[] inputs=new IntPtr[1],outputs=new IntPtr[1],srcName=new IntPtr[1],dstName=new IntPtr[1];
    readonly float[] pixels=new float[3*Width*Height],scores=new float[6*Cells];
    readonly byte[] rgb=new byte[4*Width*Height];
    GCHandle src,dst;
    RunFn run;
    public static string Library {get{return Path.Combine(Db.Root,"detector","onnxruntime.dll");}}
    public static bool Installed {get{return Environment.Is64BitProcess && File.Exists(Library);}}
    void Check(IntPtr status){
        if(status==IntPtr.Zero)return;
        string error=Marshal.PtrToStringAnsi(Slot<MessageFn>(2)(status));
        Slot<ReleaseFn>(93)(status);throw new InvalidOperationException("ONNX "+error);
    }
    void Drop(int slot,ref IntPtr p){
        if(p!=IntPtr.Zero){Slot<ReleaseFn>(slot)(p);p=IntPtr.Zero;}
    }
    void Buffer(float[] array, long[] shape,ref GCHandle pin,out IntPtr tensor){
        pin=GCHandle.Alloc(array,GCHandleType.Pinned);
        Check(Slot<TensorFn>(49)(info,pin.AddrOfPinnedObject(),(UIntPtr)(array.Length*4),shape,(UIntPtr)shape.Length,1,out tensor));
    }
    public YoloCpu(){
        if(!Installed)throw new InvalidOperationException("缺少 x64 CPU 运行库");
        using(var sha=SHA256.Create())using(var file=File.OpenRead(Library)){
            if(BitConverter.ToString(sha.ComputeHash(file)).Replace("-","")!=Digest)throw new InvalidDataException("运行库校验失败");
            dll=LoadLibraryEx(Library,IntPtr.Zero,0x900);
        }
        if(dll==IntPtr.Zero)throw new InvalidOperationException("无法加载 x64 CPU 运行库");
        try{
            var p=GetProcAddress(dll,"OrtGetApiBase");
            if(p==IntPtr.Zero)throw new InvalidOperationException("ONNX API 不可用");
            api=Fn<ApiFn>(Marshal.ReadIntPtr(Fn<BaseFn>(p)()))(22);
            if(api==IntPtr.Zero)throw new InvalidOperationException("ONNX API 版本不匹配");
            Check(Slot<EnvFn>(3)(3,"TFTCoach",out env));
            IntPtr opts;Check(Slot<ResultFn>(10)(out opts));
            try{
                Check(Slot<ConfigFn>(24)(opts,1));Check(Slot<ConfigFn>(25)(opts,1));
                using(var file=Assembly.GetExecutingAssembly().GetManifestResourceStream("bars.onnx"))
                using(var rdr=new BinaryReader(file)){
                    var raw=rdr.ReadBytes(checked((int)file.Length));
                    Check(Slot<SessionFn>(8)(env,raw,(UIntPtr)raw.Length,opts,out sess));
                }
            }finally{Drop(100,ref opts);}
            Check(Slot<InfoFn>(69)(1,0,out info));
            Buffer(pixels,new long[]{1,3,Height,Width},ref src,out inputs[0]);
            Buffer(scores,new long[]{1,6,Cells},ref dst,out outputs[0]);
            srcName[0]=Marshal.StringToHGlobalAnsi("images");dstName[0]=Marshal.StringToHGlobalAnsi("bars");
            run=Slot<RunFn>(9);
        }catch{Dispose();throw;}
    }
    public void Dispose(){
        if(dll==IntPtr.Zero)return;
        Drop(96,ref inputs[0]);Drop(96,ref outputs[0]);Drop(94,ref info);Drop(95,ref sess);Drop(92,ref env);
        if(src.IsAllocated)src.Free();if(dst.IsAllocated)dst.Free();
        Marshal.FreeHGlobal(srcName[0]);Marshal.FreeHGlobal(dstName[0]);
        FreeLibrary(dll);dll=IntPtr.Zero;
    }
    public void Detect(Bitmap frame,CancellationToken cancel,Action<double,double,double,double,double,double> candidate){
        // The bottom store, player names and chat are outside the tensor.
        const int N=Width*Height;
        using(var buf=new Bitmap(Width,Height,PixelFormat.Format32bppRgb)){
            using(var g=Graphics.FromImage(buf)){
                g.InterpolationMode=InterpolationMode.HighQualityBilinear;
                g.DrawImage(frame,new Rectangle(-90,-40,852,480),new Rectangle(0,0,frame.Width,frame.Height),GraphicsUnit.Pixel);
            }
            var locked=buf.LockBits(new Rectangle(0,0,Width,Height),ImageLockMode.ReadOnly,buf.PixelFormat);
            try{Marshal.Copy(locked.Scan0,rgb,0,rgb.Length);}finally{buf.UnlockBits(locked);}
        }
        for(int i=0;i<N;i++){pixels[i]=rgb[i*4+2]/255f;pixels[N+i]=rgb[i*4+1]/255f;pixels[N*2+i]=rgb[i*4]/255f;}
        cancel.ThrowIfCancellationRequested();
        Check(run(sess,IntPtr.Zero,srcName,inputs,(UIntPtr)1,dstName,(UIntPtr)1,outputs));
        cancel.ThrowIfCancellationRequested();
        for(int i=0;i<Cells;i++){
            double friendly=scores[4*Cells+i],enemy=scores[5*Cells+i];
            if(Math.Max(friendly,enemy)<.14)continue;
            candidate((scores[i]+90)*frame.Width/852.0,(scores[Cells+i]+40)*frame.Height/480.0,
                scores[2*Cells+i]*frame.Width/852.0,scores[3*Cells+i]*frame.Height/480.0,friendly,enemy);
        }
    }
}
