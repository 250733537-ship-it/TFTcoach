using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Threading;

internal static class UpdateTests {
    static void Check(bool passed,string test){
        if(!passed)throw new Exception(test);
        Console.WriteLine("OK "+test);
    }
    static void Reject(Action action,string test){
        try{action();}
        catch(InvalidDataException){Check(true,test);return;}
        throw new Exception("Unexpected acceptance: "+test);
    }
    static void InvalidZip(string[] entries){
        using(var stream=new MemoryStream()){
            using(var writer=new ZipArchive(stream,ZipArchiveMode.Create,true))
                foreach(var name in entries)using(var f=writer.CreateEntry(name).Open())f.WriteByte(1);
            stream.Position=0;
            using(var reader=new ZipArchive(stream,ZipArchiveMode.Read))UpdateJob.Inspect(reader);
        }
    }
    static void Save(string path,string text){
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllText(path,text);
    }
    static void Test(string dist){
        var json=File.ReadAllText(Path.Combine(dist,"TFTCoach-update.json"));
        var release=CoachRelease.Parse(json);
        var zip=Path.Combine(dist,"TFTCoach-Windows-x64.zip");
        Check(release.version==AppVersion.Number&&release.notes.Length>0,"manifest and version");
        Check(System.Net.ServicePointManager.SecurityProtocol==System.Net.SecurityProtocolType.SystemDefault||
            (System.Net.ServicePointManager.SecurityProtocol&System.Net.SecurityProtocolType.Tls12)!=0,"modern Windows HTTPS defaults");
        Check(new Version("3.10.0")>new Version("3.9.1"),"numeric versions");
        Check(UpdateFeed.Trusted(new Uri(release.Address))&&UpdateFeed.Trusted(new Uri("https://release-assets.githubusercontent.com/download"))
            && !UpdateFeed.Trusted(new Uri("http://github.com/")) && !UpdateFeed.Trusted(new Uri("https://github.com.example.org/"))
            && !UpdateFeed.Trusted(new Uri("https://example.com@github.com/")),"reject non-GitHub origins");
        Reject(()=>CoachRelease.Parse(json.Replace(release.version,"1.0.0/../other")),"invalid version");
        Reject(()=>CoachRelease.Parse(json.Replace(release.sha256,"")),"missing hash");
        Reject(()=>InvalidZip(new[]{"../outside"}),"zip traversal");
        Reject(()=>InvalidZip(new[]{"TFTCoach.exe","TFTCoach.exe"}),"duplicate zip item");
        Reject(()=>InvalidZip(new[]{"settings.json"}),"personal data in zip");
        Reject(()=>InvalidZip(new[]{"TFTCoach.exe"}),"missing runtime");
        var canceled=new CancellationTokenSource();canceled.Cancel();
        try{UpdateFeed.Check(false,canceled.Token);throw new Exception("Cancellation ignored");}
        catch(OperationCanceledException){Check(true,"cancel before connecting");}
        var root=Path.GetFullPath("模拟 便携版");
        Directory.CreateDirectory(root);
        var personal=new[]{"settings.json","recording.json","local-looks.bin","local-looks-extra.bin","local-looks-video.bin","piece-looks.v1","auto-looks.v1","hud-regions.json",
            "stats-v2.json","extra-icons.zip","data.json","augments-v1.json","vision/model.gguf","录像/test.mp4","mcp.json"};
        foreach(var file in personal)Save(Path.Combine(root,file),"original "+file);
        string exe=Path.Combine(root,"TFTCoach.exe"),bridge=Path.Combine(root,"TFTBridge.exe"),runtime=Path.Combine(root,"detector/onnxruntime.dll");
        Save(exe,"old GUI");Save(bridge,"old bridge");Save(runtime,"old runtime");
        var invalid=UpdateJob.Create(root);
        File.Copy(zip,invalid.Package);
        var other=CoachRelease.Parse(json);
        other.version=release.version=="1.0.0"?"1.0.1":"1.0.0";
        Reject(()=>invalid.Apply(other,()=>{}),"reject wrong executable version");
        invalid.Clean();
        invalid=UpdateJob.Create(root);
        File.Copy(zip,invalid.Package);
        using(var file=File.OpenWrite(invalid.Package))file.WriteByte(0x00);
        Reject(()=>invalid.VerifyArchive(release),"reject damaged download");
        using(var file=File.OpenWrite(invalid.Package))file.SetLength(10);
        Reject(()=>invalid.VerifyArchive(release),"reject truncated download");
        invalid.Clean();
        using(File.Open(bridge,FileMode.Open,FileAccess.Read,FileShare.Read)){
            bool blocked=false;
            try{UpdateJob.CheckBridge(root);}catch(IOException){blocked=true;}
            Check(blocked,"refuse to replace a running bridge");
        }
        var locked=UpdateJob.Create(root);
        File.Copy(zip,locked.Package);
        using(File.Open(exe,FileMode.Open,FileAccess.Read,FileShare.Read)){
            try{locked.Apply(release,()=>{throw new Exception("Should not launch");});throw new Exception("Lock ignored");}
            catch(IOException){Check(File.ReadAllText(bridge)=="old bridge"&&File.ReadAllText(runtime)=="old runtime","partial replacement rollback when locked");}
        }
        locked.Clean();
        var failed=UpdateJob.Create(root);
        File.Copy(zip,failed.Package);
        bool started=false;
        try{
            failed.Apply(release,()=>{
                started=AssemblyName.GetAssemblyName(exe).Version.ToString(3)==release.version;
                throw new ApplicationException("Simulated launch failure");
            });
        }catch(ApplicationException){}
        Check(started&&File.ReadAllText(exe)=="old GUI"&&File.ReadAllText(bridge)=="old bridge"&&File.ReadAllText(runtime)=="old runtime"
            && !File.Exists(Path.Combine(root,"LICENSE")),"restore old binaries and remove new files after startup failure");
        failed.Clean();
        var job=UpdateJob.Create(root);
        File.Copy(zip,job.Package);
        job.VerifyArchive(release);
        job.Apply(release,()=>Check(AssemblyName.GetAssemblyName(exe).Version.ToString(3)==release.version
            &&AssemblyName.GetAssemblyName(bridge).Version.ToString(3)==release.version,"install real package"));
        job.Clean();
        Check(!Directory.GetDirectories(root,".tft-update-*").Any(),"temporary files removed");
        Check(personal.All(p=>File.ReadAllText(Path.Combine(root,p))=="original "+p),"preserve all local data and model files");
        Save(Path.Combine(root,"uninstall/unins000.exe"),"old uninstaller");
        Save(Path.Combine(root,"弈册使用指南.txt"),"old guide");
        var setup=UpdateJob.Create(root);
        File.Copy(zip,setup.Package);
        setup.Apply(release,()=>{});
        setup.Clean();
        Check(File.ReadAllText(Path.Combine(root,"弈册使用指南.txt")).Contains(release.version)&&
            File.ReadAllText(Path.Combine(root,"uninstall/unins000.exe"))=="old uninstaller","installed copy uses the installed guide");
    }
    public static int Main(string[] args){
        try{Test(args[0]);return 0;}catch(Exception error){Console.Error.WriteLine(error);return 1;}
    }
}
