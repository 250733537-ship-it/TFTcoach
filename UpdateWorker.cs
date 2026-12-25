using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

internal sealed partial class UpdateJob {
    static Process Run(string exe,string arguments){
        return Process.Start(new ProcessStartInfo(exe,arguments){
            UseShellExecute=false, WorkingDirectory=Path.GetDirectoryName(exe)
        });
    }
    static bool Wait(EventWaitHandle signal,Process child,int seconds){
        var watch=Stopwatch.StartNew();
        while(watch.Elapsed.TotalSeconds<seconds){
            if(signal.WaitOne(100))return true;
            if(child.HasExited)return false;
        }
        return false;
    }
    internal void StartWorker(CoachRelease release){
        release.Validate();
        CheckBridge(Root);
        File.Copy(MainFile,Runner,false);
        using(var ready=new EventWaitHandle(false,EventResetMode.ManualReset,Signal("worker")))
        using(var proceed=new EventWaitHandle(false,EventResetMode.ManualReset,Signal("install")))
        using(var me=Process.GetCurrentProcess())
        using(var worker=Run(Runner,"--install-update "+Id+" "+me.Id+" "+release.version+" "+release.size+" "+release.sha256)){
            if(!Wait(ready,worker,12))throw new IOException("更新进程未能启动，请关闭其他弈册窗口再试");
            proceed.Set();
        }
    }

    void Restart(bool rollback){
        using(var me=Process.GetCurrentProcess())
        using(var ready=new EventWaitHandle(false,EventResetMode.ManualReset,Signal("started")))
        using(var child=Run(MainFile,(rollback?"--update-restored ":"--update-installed ")+Id+" "+me.Id)){
            if(Wait(ready,child,45))return;
            // Only terminate our own replacement that failed to reach its first render.
            if(!child.HasExited&&!rollback){
                try{child.Kill();child.WaitForExit(5000);}catch(InvalidOperationException){}
            }
            throw new IOException("程序未能完成启动");
        }
    }

    internal static int Worker(string[] args,Action<string> notify){
        try{
            if(args.Length!=6)return 2;
            string self=Assembly.GetExecutingAssembly().Location;
            var job=new UpdateJob(Directory.GetParent(Path.GetDirectoryName(self)).FullName,args[1]);
            if(!String.Equals(self,job.Runner,StringComparison.OrdinalIgnoreCase))return 2;
            var release=new CoachRelease{version=args[3],size=Int64.Parse(args[4]),sha256=args[5]};
            release.Validate();
            if(release.Number<=new Version(AppVersion.Number))return 2;
            using(var parent=Process.GetProcessById(Int32.Parse(args[2])))
            using(var ready=EventWaitHandle.OpenExisting(job.Signal("worker")))
            using(var proceed=EventWaitHandle.OpenExisting(job.Signal("install"))){
                if(!String.Equals(parent.MainModule.FileName,job.MainFile,StringComparison.OrdinalIgnoreCase))return 2;
                ready.Set();
                if(!proceed.WaitOne(15000))return 2;
                if(!parent.WaitForExit(30000))throw new IOException("弈册尚未退出，未替换文件");
            }
            try{job.Apply(release,()=>job.Restart(false));}
            catch(RecoveryError){throw;}
            catch(Exception error){
                try{File.WriteAllText(Path.Combine(job.Folder,"reason.txt"),error.Message);}
                catch(IOException){}catch(UnauthorizedAccessException){}
                job.Restart(true);
                return 1;
            }
            return 0;
        }catch(Exception ex){
            notify("更新失败。"+ex.Message+"\n请检查弈册目录或从 GitHub 下载便携版。");
            return 2;
        }
    }

    // Signal only after WPF has rendered. Never let cleanup remove a backup
    // if the worker is still repairing an interrupted replacement.
    internal static string Acknowledge(string[] args){
        if(args.Length!=3 || (args[0]!="--update-installed"&&args[0]!="--update-restored"))return null;
        try{
            var job=new UpdateJob(AppDomain.CurrentDomain.BaseDirectory,args[1]);
            var worker=Process.GetProcessById(Int32.Parse(args[2]));
            if(!String.Equals(worker.MainModule.FileName,job.Runner,StringComparison.OrdinalIgnoreCase)){
                worker.Dispose();return null;
            }
            bool restored=args[0]=="--update-restored";
            // Pin the process handle before signaling. A process opened by ID
            // cannot be queried for its exit code after Windows reclaims it.
            IntPtr handle=worker.Handle;
            if(handle==IntPtr.Zero){worker.Dispose();return null;}
            using(var ready=EventWaitHandle.OpenExisting(job.Signal("started")))ready.Set();
            string message=restored?"更新未完成，已恢复原版本":"已更新至 "+AppVersion.Number;
            string reason=Path.Combine(job.Folder,"reason.txt");
            if(restored&&File.Exists(reason))try{message+=" · "+File.ReadAllText(reason);}catch(IOException){}
            Task.Run(()=>{
                using(worker){
                    if(!worker.WaitForExit(20000)||worker.ExitCode!=(restored?1:0))return;
                    try{File.Delete(reason);}catch(IOException){}
                    job.Clean();
                }
            });
            return message;
        }catch{return null;}
    }
}
