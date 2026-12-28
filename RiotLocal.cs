using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Reflection;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Web.Script.Serialization;

// Read-only capability check. Do not mix LoL fields into TFT observations.
// https://developer.riotgames.com/docs/lol#game-client-api_live-client-data-api
internal static class RiotLocal {
    // Riot publishes its CA at https://static.developer.riotgames.com/docs/lol/riotgames.pem.
    // Trust it only on this loopback request, without changing the Windows certificate store.
    static bool Validate(object sender,X509Certificate leaf,X509Chain supplied,SslPolicyErrors errors){
        if(leaf==null)return false;
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("riotgames.pem"))
        using(var reader=new StreamReader(stream,Encoding.ASCII))
        using(var root=new X509Certificate2(Encoding.ASCII.GetBytes(reader.ReadToEnd())))
        using(var local=new X509Certificate2(leaf))
        using(var chain=new X509Chain()){
            chain.ChainPolicy.RevocationMode=X509RevocationMode.NoCheck;
            chain.ChainPolicy.VerificationFlags=X509VerificationFlags.AllowUnknownCertificateAuthority;
            chain.ChainPolicy.ExtraStore.Add(root);
            if(!chain.Build(local)||chain.ChainElements.Count<2)return false;
            return chain.ChainElements[chain.ChainElements.Count-1].Certificate.RawData.SequenceEqual(root.RawData);
        }
    }
    static Dictionary<string,object> Read(string host,string method){
        var request=(HttpWebRequest)WebRequest.Create("https://"+host+":2999/liveclientdata/"+method);
        request.Proxy=null;request.AllowAutoRedirect=false;request.KeepAlive=false;
        request.Timeout=request.ReadWriteTimeout=1300;
        request.ServerCertificateValidationCallback=Validate;
        using(var response=(HttpWebResponse)request.GetResponse()){
            if(response.StatusCode!=HttpStatusCode.OK||response.ContentLength>262144)
                throw new InvalidDataException("本机接口返回异常");
            using(var reader=new StreamReader(response.GetResponseStream(),Encoding.UTF8)){
                var buffer=new char[262145];
                int n=reader.ReadBlock(buffer,0,buffer.Length);
                if(n==buffer.Length)throw new InvalidDataException("返回内容过大");
                return new JavaScriptSerializer{MaxJsonLength=262144,RecursionLimit=16}
                    .Deserialize<Dictionary<string,object>>(new string(buffer,0,n));
            }
        }
    }
    static string[] Known(Dictionary<string,object> player){
        if(player==null||player.ContainsKey("error"))return new string[0];
        var map=new Dictionary<string,string>{
            {"currentGold","金币"},{"level","等级"},{"board","棋盘"},{"board_pieces","棋盘"},
            {"bench","备战席"},{"bench_pieces","备战席"},{"traits","羁绊"},{"items","装备"}
        };
        return map.Where(k=>player.ContainsKey(k.Key)&&player[k.Key]!=null).Select(k=>k.Value).Distinct().ToArray();
    }
    internal static string Fields(Dictionary<string,object> player){
        var fields=Known(player);
        string message=fields.Length==0?"未检测到已知字段。":"检测到 "+String.Join("、",fields)+" 字段。";
        return message+(fields.Contains("棋盘")?"棋盘数据结构仍需验证。":"没有可确认的棋盘字段，仍使用画面识别。");
    }
    static Dictionary<string,object> Child(Dictionary<string,object> data,string field){
        object value;
        return data!=null&&data.TryGetValue(field,out value)?value as Dictionary<string,object>:null;
    }
    // Some modes have no gameMode or no gamestats route. Probe our own data
    // independently and never interpret other players in allgamedata.
    internal static string Probe(Func<string,Dictionary<string,object>> read){
        var notes=new List<string>();
        bool online=false,stats=false;
        foreach(string route in new[]{"activeplayer","allgamedata","gamestats"}){
            try{
                var body=read(route);
                if(body==null||body.ContainsKey("error")){notes.Add(route+" 无数据");continue;}
                var player=route=="activeplayer"?body:Child(body,"activePlayer");
                var match=route=="gamestats"?body:Child(body,"gameData");
                if(match!=null&&(match.ContainsKey("gameMode")||match.ContainsKey("gameTime")))stats=true;
                if(Known(player).Length>0)return "2999 已连接 · "+route+" · "+Fields(player);
                notes.Add(route+" 无已知个人字段");online=true;
                if(stats)break;
            }catch(WebException ex){
                var response=ex.Response as HttpWebResponse;
                if(response!=null){
                    notes.Add(route+" HTTP "+(int)response.StatusCode);response.Close();continue;
                }
                if(ex.Response!=null)ex.Response.Close();
                string reason;
                switch(ex.Status){
                    case WebExceptionStatus.TrustFailure:reason="证书验证未通过";break;
                    case WebExceptionStatus.SecureChannelFailure:reason="TLS 连接失败";break;
                    case WebExceptionStatus.Timeout:reason="请求超时";break;
                    case WebExceptionStatus.ConnectFailure:reason="未连接，本机端口未开放或拒绝连接";break;
                    default:reason="连接中断";break;
                }
                notes.Add(route+" "+reason);
                if(ex.Status!=WebExceptionStatus.Timeout)break;
            }catch(Exception){notes.Add(route+" 响应格式异常");}
        }
        return "2999 "+(stats?"对局在线，未取得个人数据":online?"有响应，未确认个人字段":"未取得对局数据")+
            " · "+String.Join(" / ",notes)+"。";
    }
    internal static string Loopback(IEnumerable<IPEndPoint> listeners){
        bool ipv6=false;
        foreach(var ep in listeners.Where(p=>p.Port==2999)){
            if(ep.Address.Equals(IPAddress.Any)||ep.Address.Equals(IPAddress.Loopback))return "127.0.0.1";
            if(ep.Address.Equals(IPAddress.IPv6Any)||ep.Address.Equals(IPAddress.IPv6Loopback))ipv6=true;
        }
        return ipv6?"[::1]":"";
    }
    internal static string Check(string game=""){
        string host="127.0.0.1";
        try{host=Loopback(IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners());}
        catch(NetworkInformationException){}catch(NotSupportedException){}catch(System.Security.SecurityException){}
        string result=host==""?"本机 2999 未监听，当前没有可用的对局接口。":Probe(route=>Read(host,route));
        if(game=="")return result;
        // One replaceable status line, only for live capture. Manual lobby
        // checks should not erase the last real match's diagnostic.
        string title=game=="云顶独立客户端"?"云顶独立客户端":"英雄联盟对局";
        string line=DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")+" · "+title+" · "+result;
        try{
            File.WriteAllText(Path.Combine(Db.Root,"riot-status.txt"),line,new UTF8Encoding(false));
        }catch(IOException){}catch(UnauthorizedAccessException){}
        return result;
    }
}
