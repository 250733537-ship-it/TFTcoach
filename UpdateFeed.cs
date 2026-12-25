using System;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

// All executable downloads come from this repository. The manifest contains no links or commands.
internal sealed class CoachRelease {
    public string version {get;set;}
    public string notes {get;set;}
    public string sha256 {get;set;}
    public long size {get;set;}
    internal Version Number {get{return new Version(version);}}
    internal string Address {get{return UpdateFeed.Releases+"/download/v"+version+"/TFTCoach-Windows-x64.zip";}}

    internal static CoachRelease Parse(string text){
        var json=new JavaScriptSerializer{MaxJsonLength=65536,RecursionLimit=6};
        var data=json.Deserialize<CoachRelease>(text);
        if(data==null)throw new InvalidDataException("未读到发布信息");
        data.Validate();
        return data;
    }
    internal void Validate(){
        if(!Regex.IsMatch(version??"",@"\A(0|[1-9][0-9]{0,3})(\.(0|[1-9][0-9]{0,3})){2}\z")
            || !Regex.IsMatch(sha256??"",@"\A[a-fA-F0-9]{64}\z") || size<=0 || size>80L*1024*1024
            || (notes??"").Length>8000)throw new InvalidDataException("版本清单不完整或格式不受支持");
    }
    internal void Verify(Stream file){
        Validate();
        if(file.Length!=size)throw new InvalidDataException("下载未完成，文件大小不一致");
        file.Position=0;
        using(var sha=SHA256.Create()){
            var sum=BitConverter.ToString(sha.ComputeHash(file)).Replace("-","");
            if(!String.Equals(sum,sha256,StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("SHA-256 校验失败，已拒绝安装");
        }
        file.Position=0;
    }
}

internal static class UpdateFeed {
    internal const string Releases="https://github.com/250733537-ship-it/TFTcoach/releases";
    internal static bool Trusted(Uri url){
        return url!=null && url.IsAbsoluteUri && url.Scheme=="https" && url.IsDefaultPort && url.UserInfo==""
            && (url.Host=="github.com" || url.Host=="release-assets.githubusercontent.com"
                || url.Host=="objects.githubusercontent.com" || url.Host=="github-releases.githubusercontent.com");
    }

    // Follow GitHub's CDN redirects explicitly. No credentials, cookies or game data are sent.
    static void Copy(string url,Stream output,long limit,bool proxy,CancellationToken cancel,Action<long> progress){
        var address=new Uri(url);
        for(int redirect=0;redirect<6;redirect++){
            cancel.ThrowIfCancellationRequested();
            if(!Trusted(address))throw new InvalidDataException("更新链接来源异常");
            var req=(HttpWebRequest)WebRequest.Create(address);
            req.UserAgent="TFTCoach/"+AppVersion.Number;
            req.Timeout=15000;
            req.ReadWriteTimeout=20000;
            req.AllowAutoRedirect=false;
            req.CachePolicy=new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
            if(proxy)req.Proxy=new WebProxy("http://127.0.0.1:7890");
            using(cancel.Register(req.Abort))
            using(var res=(HttpWebResponse)req.GetResponse()){
                int code=(int)res.StatusCode;
                if(code==301||code==302||code==303||code==307||code==308){
                    address=new Uri(address,res.Headers["Location"]);
                    continue;
                }
                if(code!=200 || res.ContentLength>limit)throw new InvalidDataException("服务器返回了异常的更新文件");
                using(var input=res.GetResponseStream()){
                    long received=0,last=-1;
                    var buffer=new byte[65536];
                    int count;
                    while((count=input.Read(buffer,0,buffer.Length))>0){
                        cancel.ThrowIfCancellationRequested();
                        received+=count;
                        if(received>limit)throw new InvalidDataException("下载文件超出预期大小");
                        output.Write(buffer,0,count);
                        long percent=received*100/limit;
                        if(progress!=null&&percent!=last){progress(received);last=percent;}
                    }
                    if(res.ContentLength>=0&&received!=res.ContentLength)throw new IOException("下载中断");
                }
                return;
            }
        }
        throw new IOException("更新链接重定向次数过多");
    }

    internal static CoachRelease Check(bool proxy,CancellationToken token){
        using(var data=new MemoryStream()){
            Copy(Releases+"/latest/download/TFTCoach-update.json",data,65536,proxy,token,null);
            return CoachRelease.Parse(new UTF8Encoding(false,true).GetString(data.ToArray()).TrimStart('\uFEFF'));
        }
    }

    internal static void Download(CoachRelease release,string file,bool proxy,CancellationToken token,Action<long> report){
        release.Validate();
        if(release.Number<=new Version(AppVersion.Number))throw new InvalidDataException("已是当前版本或更高版本");
        using(var output=new FileStream(file,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None)){
            Copy(release.Address,output,release.size,proxy,token,report);
            token.ThrowIfCancellationRequested();
            release.Verify(output);
        }
    }
}
