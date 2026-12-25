using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Threading;

// The running executable stays locked on Windows. A copy of the *current* app does
// the swap in a private staging directory on the same volume after the UI exits.
internal sealed partial class UpdateJob {
    const string Prefix=".tft-update-";
    const string App="TFTCoach.exe", Bridge="TFTBridge.exe";
    static readonly string[] Required={App,Bridge,"detector/onnxruntime.dll","detector/LICENSE",
        "detector/ThirdPartyNotices.txt","detector/YOLO-LICENSE.txt","detector/README.md","使用指南.md","README.md","LICENSE"};
    static readonly string[] Files=Required.Concat(new[]{"界面预览.png","小窗预览.png","实时教学预览.png","海克斯教学预览.png"}).ToArray();
    internal readonly string Id,Root,Folder;
    internal string Package {get{return Path.Combine(Folder,"package.zip");}}
    string Runner {get{return Path.Combine(Folder,"apply.exe");}}
    string MainFile {get{return Path.Combine(Root,App);}}
    string Signal(string phase){return @"Local\TFTCoach-"+phase+"-"+Id;}

    UpdateJob(string root,string id){
        Guid g;
        if(!Guid.TryParseExact(id,"N",out g))throw new InvalidDataException("更新编号无效");
        Id=g.ToString("N");
        Root=new DirectoryInfo(root).FullName;
        Folder=Path.Combine(Root,Prefix+Id);
    }
    internal static UpdateJob Create(string root){
        var job=new UpdateJob(root,Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(job.Folder);
        NoLink(job.Folder);
        return job;
    }
    static void NoLink(string path){
        if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)
            throw new IOException("更新目录中存在链接，请手动升级");
    }
    internal static void CheckBridge(string root){
        string path=Path.Combine(root,Bridge);
        if(!File.Exists(path))return;
        NoLink(path);
        try{using(File.Open(path,FileMode.Open,FileAccess.ReadWrite,FileShare.None)){}}
        catch(IOException){throw new IOException("TFTBridge 正在使用中，请先断开其他 AI 的弈册 MCP 连接，再重试");}
    }
    string Staged(int index){return Path.Combine(Folder,"new-"+index);}
    string Backup(int index){return Path.Combine(Folder,"old-"+index);}
    internal void Clean(){
        // Never recurse into an unknown directory, even if it has a similar name.
        if(!Directory.Exists(Folder))return;
        try{
            NoLink(Folder);
            File.Delete(Package);
            for(int i=0;i<Files.Length;i++){File.Delete(Staged(i));File.Delete(Backup(i));}
            File.Delete(Runner);
            Directory.Delete(Folder,false);
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }

    internal static List<ZipArchiveEntry> Inspect(ZipArchive zip){
        if(zip.Entries.Count>Files.Length)throw new InvalidDataException("更新包文件数异常");
        var seen=new HashSet<string>(StringComparer.Ordinal);
        long total=0;
        foreach(var entry in zip.Entries){
            if(!Files.Contains(entry.FullName)||!seen.Add(entry.FullName))
                throw new InvalidDataException("更新包包含未知或重复的文件");
            if(entry.Length<=0||entry.Length>64*1024*1024||(total+=entry.Length)>160*1024*1024)
                throw new InvalidDataException("更新包文件大小异常");
        }
        if(!Required.All(seen.Contains))throw new InvalidDataException("更新包缺少程序或运行库");
        // Make the main executable the last file replaced, first restored.
        return zip.Entries.OrderByDescending(e=>Array.IndexOf(Files,e.FullName)).ToList();
    }
    internal void VerifyArchive(CoachRelease release){
        using(var file=File.OpenRead(Package)){
            release.Verify(file);
            using(var zip=new ZipArchive(file,ZipArchiveMode.Read))Inspect(zip);
        }
    }
    sealed class Change {
        internal int Index;
        internal string Path;
        internal bool Existed;
    }
    List<Change> Extract(CoachRelease release){
        NoLink(Folder);
        NoLink(Package);
        var result=new List<Change>();
        bool installed=File.Exists(Path.Combine(Root,@"uninstall\unins000.exe"));
        bool source=Directory.Exists(Path.Combine(Root,".git"));
        using(var file=File.OpenRead(Package)){
            release.Verify(file);
            using(var zip=new ZipArchive(file,ZipArchiveMode.Read)){
                foreach(var e in Inspect(zip)){
                    string name=e.FullName;
                    if(source && name!=App && name!=Bridge && name!="detector/onnxruntime.dll")continue;
                    if(installed && (name.EndsWith(".png",StringComparison.Ordinal)||name=="README.md"))continue;
                    int index=Array.IndexOf(Files,name);
                    var dest=Path.Combine(Root,installed&&name=="使用指南.md"?"弈册使用指南.txt":name.Replace('/','\\'));
                    if(File.Exists(dest))NoLink(dest);
                    string stage=Staged(index);
                    using(var input=e.Open())
                    using(var output=new FileStream(stage,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                        int n;var buf=new byte[65536];
                        while((n=input.Read(buf,0,buf.Length))>0){
                            if(output.Length+n>e.Length)throw new InvalidDataException("解压长度异常");
                            output.Write(buf,0,n);
                        }
                        if(output.Length!=e.Length)throw new InvalidDataException("压缩包内容不完整");
                    }
                    if(name==App||name==Bridge){
                        var info=AssemblyName.GetAssemblyName(stage);
                        if(info.Name!=Path.GetFileNameWithoutExtension(name)||info.Version.ToString(3)!=release.version)
                            throw new InvalidDataException("更新包与发布版本不一致");
                    }
                    result.Add(new Change{Index=index,Path=dest,Existed=File.Exists(dest)});
                }
            }
        }
        return result;
    }

    internal sealed class RecoveryError : IOException {
        internal RecoveryError(string path,Exception error):base("还原未完成，请保留备份目录并手动恢复 "+path,error){}
    }
    // Only files in the release allowlist are touched. Existing data and vision/ are never moved.
    internal void Apply(CoachRelease release,Action startAndConfirm){
        string detector=Path.Combine(Root,"detector");
        if(Directory.Exists(detector))NoLink(detector);
        var changes=Extract(release);
        CheckBridge(Root);
        bool create=!Directory.Exists(detector);
        if(create)Directory.CreateDirectory(detector);
        var changed=new Stack<Change>();
        try{
            NoLink(detector);
            foreach(var file in changes){
                if(file.Existed)File.Replace(Staged(file.Index),file.Path,Backup(file.Index),true);
                else File.Move(Staged(file.Index),file.Path);
                changed.Push(file);
            }
            startAndConfirm();
        }catch{
            Exception error=null;
            foreach(var file in changed){
                try{
                    if(!file.Existed)File.Delete(file.Path);
                    else if(File.Exists(file.Path))File.Replace(Backup(file.Index),file.Path,null,true);
                    else File.Move(Backup(file.Index),file.Path);
                }catch(Exception ex){error=ex;}
            }
            if(create)try{Directory.Delete(detector,false);}catch(IOException){}
            if(error!=null)throw new RecoveryError(Folder,error);
            throw;
        }
    }
}
