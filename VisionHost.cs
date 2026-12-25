using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Diagnostics;
using System.Threading;
using System.Runtime.InteropServices;
using System.Linq;

// NVML reads the card's aggregate counters without starting nvidia-smi or touching the game.
public struct CardLoad {
    public int Free,Used,Busy;
    [StructLayout(LayoutKind.Sequential)] struct Memory { public ulong total,free,used; }
    [StructLayout(LayoutKind.Sequential)] struct Usage { public uint gpu,memory; }
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("nvml.dll",CallingConvention=CallingConvention.Cdecl)] static extern int nvmlInit_v2();
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("nvml.dll",CallingConvention=CallingConvention.Cdecl)] static extern int nvmlDeviceGetHandleByIndex_v2(uint index,out IntPtr device);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("nvml.dll",CallingConvention=CallingConvention.Cdecl)] static extern int nvmlDeviceGetMemoryInfo(IntPtr device,out Memory mem);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("nvml.dll",CallingConvention=CallingConvention.Cdecl)] static extern int nvmlDeviceGetUtilizationRates(IntPtr device,out Usage usage);
    static readonly Lazy<IntPtr> card=new Lazy<IntPtr>(()=>{
        try{IntPtr handle;if(nvmlInit_v2()==0&&nvmlDeviceGetHandleByIndex_v2(0,out handle)==0)return handle;}catch{}
        return IntPtr.Zero;
    });
    public static CardLoad Read(){
        var r=new CardLoad{Free=-1,Used=-1,Busy=-1};
        try{
            var d=card.Value;if(d==IntPtr.Zero)return r;
            Memory mem;Usage usage;
            if(nvmlDeviceGetMemoryInfo(d,out mem)==0){r.Free=(int)(mem.free>>20);r.Used=(int)(mem.used>>20);}
            if(nvmlDeviceGetUtilizationRates(d,out usage)==0)r.Busy=(int)usage.gpu;
        }catch{}
        return r;
    }
    public string Hold(bool loaded){
        if(Free>=0&&Free<(loaded?1100:3400))return "显存余量仅 "+Free+" MiB，暂用 OCR";
        if(Busy>=90)return "GPU 正忙（"+Busy+"%），跳过本次视觉";
        return "";
    }
}

// The unnamed job contains only this session's private child. Windows also closes it on an app crash.
sealed class ModelJob : IDisposable {
    [StructLayout(LayoutKind.Sequential)] struct Limits {
        public long processTime,jobTime;public uint flags;
        public UIntPtr minSet,maxSet;public uint active;public UIntPtr affinity;
        public uint priority,group;public ulong read,write,other,bytesRead,bytesWrite,bytesOther;
        public UIntPtr processMemory,jobMemory,peakProcess,peakJob;
    }
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]static extern IntPtr CreateJobObject(IntPtr attr,string name);
    [DllImport("kernel32.dll")]static extern bool SetInformationJobObject(IntPtr job,int info,ref Limits limits,int length);
    [DllImport("kernel32.dll")]static extern bool AssignProcessToJobObject(IntPtr job,IntPtr child);
    [DllImport("kernel32.dll")]static extern bool CloseHandle(IntPtr handle);
    IntPtr handle;
    public ModelJob(Process process){
        var limits=new Limits{flags=0x2000};
        handle=CreateJobObject(IntPtr.Zero,null);
        if(handle==IntPtr.Zero||!SetInformationJobObject(handle,9,ref limits,Marshal.SizeOf(limits))||
            !AssignProcessToJobObject(handle,process.Handle))Dispose();
    }
    public bool Attached{get{return handle!=IntPtr.Zero;}}
    public void Dispose(){if(handle!=IntPtr.Zero){CloseHandle(handle);handle=IntPtr.Zero;}}
}

public sealed class VisionHost:IDisposable {
    public static string Folder {get{return Path.Combine(Db.Root,"vision");}}
    static string Server {get{return Path.Combine(Folder,"bin","llama-server.exe");}}
    public static bool Installed {
        get{return File.Exists(Server)&&File.Exists(Path.Combine(Folder,"model.gguf"))&&File.Exists(Path.Combine(Folder,"mmproj.gguf"));}
    }
    const string Arguments="-m model.gguf --mmproj mmproj.gguf --device CUDA0 -ngl all -c 2048 -np 1 -t 2 -tb 3 -b 256 -ub 128 --poll 0 --prio -1 --fit off --image-max-tokens 512 --cache-ram 0 --no-cache-prompt --no-webui --no-warmup --no-slots --offline --flash-attn on --host 127.0.0.1";
    readonly object gate=new object();
    Process child;
    ModelJob job;
    Settings endpoint;
    string access;
    bool disposed;
    public bool Running {get{lock(gate)return child!=null&&!child.HasExited;}}
    public long Resident {get{lock(gate){if(child==null||child.HasExited)return 0;child.Refresh();return child.WorkingSet64>>20;}}}
    public string Key{get{lock(gate)return access;}}
    static int FreePort(){
        var server=new TcpListener(IPAddress.Loopback,0);
        try{server.Start();return ((IPEndPoint)server.LocalEndpoint).Port;}
        finally{server.Stop();}
    }
    static bool Ready(Settings cfg,string key){
        var req=(HttpWebRequest)WebRequest.Create(cfg.Endpoint+"/models");
        req.Proxy=null;req.AllowAutoRedirect=false;req.Timeout=req.ReadWriteTimeout=600;
        req.Headers["Authorization"]="Bearer "+key;
        try{
            using(var rsp=(HttpWebResponse)req.GetResponse())
            using(var reader=new StreamReader(rsp.GetResponseStream())){
                char[] block=new char[16384];int n=reader.ReadBlock(block,0,block.Length);
                return rsp.StatusCode==HttpStatusCode.OK&&new string(block,0,n).Contains(cfg.Model);
            }
        }catch(WebException ex){if(ex.Response!=null)ex.Response.Dispose();return false;}
    }
    public Settings Open(CancellationToken ct){
        int port;Settings cfg;string key;
        lock(gate){
            ct.ThrowIfCancellationRequested();if(disposed)throw new OperationCanceledException();
            if(Running&&endpoint!=null)return endpoint;
            Unload();
            if(!Installed)throw new Exception("未找到安装目录中的视觉模型");
            port=FreePort();
            string alias="yice-"+Guid.NewGuid().ToString("N");
            cfg=new Settings{Mode=2,Endpoint="http://127.0.0.1:"+port+"/v1",Model=alias};
            key=Guid.NewGuid().ToString("N");
            var start=new ProcessStartInfo(Server,Arguments+" --alias "+alias+" --port "+port+" --log-disable"){
                UseShellExecute=false,WorkingDirectory=Folder,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden};
            foreach(string name in start.EnvironmentVariables.Keys.Cast<string>().ToArray()){
                if(name.StartsWith("LLAMA_",StringComparison.OrdinalIgnoreCase)||name.StartsWith("GGML_",StringComparison.OrdinalIgnoreCase)||
                    name.EndsWith("_PROXY",StringComparison.OrdinalIgnoreCase)||name.EndsWith("_API_KEY",StringComparison.OrdinalIgnoreCase)||name=="HF_TOKEN")start.EnvironmentVariables.Remove(name);
            }
            start.EnvironmentVariables["LLAMA_API_KEY"]=key;
            child=Process.Start(start);job=new ModelJob(child);
            try{child.PriorityClass=ProcessPriorityClass.BelowNormal;}catch{}
        }
        try{
            var watch=Stopwatch.StartNew();
            while(watch.ElapsedMilliseconds<35000){
                ct.ThrowIfCancellationRequested();
                if(!Running)throw new Exception("视觉服务启动失败，请检查 NVIDIA 驱动和 vision 目录");
                if(Ready(cfg,key)){
                    lock(gate){ct.ThrowIfCancellationRequested();if(disposed||!Running)throw new OperationCanceledException();access=key;endpoint=cfg;return cfg;}
                }
                ct.WaitHandle.WaitOne(150);
            }
            throw new Exception("视觉服务启动超时");
        }catch{Unload();throw;}
    }
    public void Unload(){
        lock(gate){
            endpoint=null;access=null;
            bool attached=job!=null&&job.Attached;
            if(job!=null){job.Dispose();job=null;}
            if(child!=null){
                try{if(!attached&&!child.HasExited)child.Kill();}catch{}
                child.Dispose();child=null;
            }
        }
    }
    public void Dispose(){lock(gate){disposed=true;Unload();}}
}
