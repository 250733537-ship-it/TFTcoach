using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Diagnostics;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Web.Script.Serialization;

internal sealed class JevSettings {
    internal const string Standard="http://127.0.0.1:8009/v1/systemone";
    internal const string Nano="http://127.0.0.1:8765/api/evaluate";
    public bool External=false;
    public string Endpoint=Standard,Model="jev-latest";
    static string FileName{get{return Path.Combine(Db.Root,"jev-settings.json");}}
    internal static JevSettings Load(){
        try{return Db.Json().Deserialize<JevSettings>(File.ReadAllText(FileName))??new JevSettings();}
        catch{return new JevSettings();}
    }
    internal Uri LocalUri(){
        Uri url;
        if(!Uri.TryCreate(Endpoint,UriKind.Absolute,out url)||url.Scheme!="http"||!url.IsLoopback||
            !(url.Host=="127.0.0.1"||url.Host=="localhost"||url.Host=="[::1]")||url.UserInfo!=""||
            url.Query!=""||url.Fragment!=""||url.Port<1||!(url.AbsolutePath=="/v1/systemone"||url.AbsolutePath=="/api/evaluate"))
            throw new ArgumentException("请填写本机 HTTP 地址，路径使用 /v1/systemone 或 /api/evaluate");
        if(String.IsNullOrWhiteSpace(Model)||Model.Length>96)throw new ArgumentException("请填写服务使用的模型名");
        return url;
    }
    internal void Save(){
        if(External)LocalUri();
        Db.Save(FileName,Db.Json().Serialize(this));
    }
}

internal sealed class JevAnswer {
    public string choice {get;set;}
    public Dictionary<string,double> probabilities {get;set;}
}
internal sealed class JevReply {
    public Dictionary<string,JevAnswer> answers {get;set;}
}
internal sealed class JevQuery {
    internal string Context,Instructions;
    internal string[] Names,Details;
    internal string Evidence="",LiveEvidence="";
    internal string Kind="";
    internal int Preferred;
    internal bool[] Eligible;
    internal static string Key(int i){return ((char)('A'+i)).ToString();}

    internal string Json(string model){
        if(Names.Length<2||Names.Length>3||Names.Length!=Details.Length)
            throw new InvalidOperationException("至少需要两个不同的候选项");
        var options=new Dictionary<string,string>();
        for(int i=0;i<Names.Length;i++)options.Add(Key(i),Names[i]+"，"+Details[i]);
        return Db.Json().Serialize(new{model=model,state=Context,questions=new{
            fit=new{type="choice",instructions=Instructions,criteria=options}
        }});
    }
    internal string Describe(string body,bool compact=false){
        var result=new JavaScriptSerializer{MaxJsonLength=65536,RecursionLimit=12}.Deserialize<JevReply>(body);
        JevAnswer reply;
        var keys=Enumerable.Range(0,Names.Length).Select(Key).ToArray();
        if(result==null||result.answers==null||!result.answers.TryGetValue("fit",out reply)||reply==null||
            !keys.Contains(reply.choice))throw new InvalidDataException("未收到有效的 Jev choice 回答");
        var values=reply.probabilities;
        int selected=Array.IndexOf(keys,reply.choice);
        string evidence=Evidence==""?"":Evidence+"\n"+(selected!=0?"模型与棋盘匹配排序不同，原阵容方向保持不变。\n":"");
        if(values==null)return compact?Summary(selected,false):evidence+"模型倾向 "+Names[selected]+"（服务未提供分值）";
        if(values.Count!=keys.Length||keys.Any(k=>!values.ContainsKey(k)||Double.IsNaN(values[k])||values[k]<0||values[k]>1)||
            Math.Abs(values.Values.Sum()-1)>.015||values[reply.choice]<values.Values.Max()-.001)
            throw new InvalidDataException("模型分值与候选项不一致，已忽略本次回答");
        var order=Enumerable.Range(0,Names.Length).OrderByDescending(i=>values[keys[i]]).ToArray();
        bool tied=values[keys[order[0]]]-values[keys[order[1]]]<.10;
        if(compact)return Summary(selected,tied);
        var labels=order.Select(i=>Names[i]+" "+(values[keys[i]]*100).ToString("0.#")+"%");
        return evidence+(tied?"分值接近，建议对照原有依据":"模型倾向 "+Names[selected])+"\n"+string.Join("  ·  ",labels)+"\n分值仅表示候选间的相对倾向，不代表对局胜率。";
    }
    string Summary(int selected,bool tied){
        if(Kind!=""){
            bool blocked=Eligible!=null&&!Eligible[selected];
            int show=blocked||tied?Preferred:selected;
            string prefix=blocked?"与规则有分歧，建议优先 ":tied?"倾向接近，优先 ":
                Kind=="三选一"?(selected==Preferred?"同样看好 ":"另一选择 "):"建议优先 ";
            // The three card panels already show the current reasons in full.
            if(Kind=="三选一")return prefix+Names[show];
            return prefix+Names[show]+"。"+Details[show];
        }
        string label=tied?"候选接近":selected==0?"排序一致":"排序有分歧";
        return "棋盘匹配 "+Names[0]+" · "+(LiveEvidence==""?Details[0]:LiveEvidence)+" · "+label;
    }
    internal static JevQuery Example(){
        return new JevQuery{Context="场上棋子：艾希、塔里克、扎克。激活羁绊：主宰。",
            Instructions="哪组与已知棋子及羁绊最匹配？",Names=new[]{"主宰 艾希","古典乐 烬","海之歌"},
            Details=new[]{"艾希、塔里克、扎克","烬、凯特琳、妮蔻","俄洛伊、悠米"}};
    }
}

// Built-in mode uses an inherited pipe, never a listening socket. Idle workers exit.
internal sealed class JevClient : IDisposable {
    static string Folder{get{return Path.Combine(Db.Root,"jev-local");}}
    static string Python{get{return Path.Combine(Folder,@"python\python.exe");}}
    internal static bool Present{get{return File.Exists(Python)&&File.Exists(Path.Combine(Folder,"worker.py"))
        &&File.Exists(Path.Combine(Folder,@"python\packages\edgejev\agent.py"))
        &&File.Exists(Path.Combine(Folder,@"model\edgejev.json"))&&File.Exists(Path.Combine(Folder,@"model\laya-multilingual.int8.onnx"))
        &&File.Exists(Path.Combine(Folder,@"model\tokenizer.json"));}}
    readonly object gate=new object();
    Process worker;
    Timer timer;
    volatile bool disposed;
    // Successful captures keep the CPU worker warm even if the same team
    // stays on the board for a long round. Never wait on teardown from WPF.
    internal void KeepWarm(){
        if(!Monitor.TryEnter(gate))return;
        try{if(timer!=null)timer.Change(60000,Timeout.Infinite);}
        finally{Monitor.Exit(gate);}
    }
    // All callers are background tasks. A manual comparison can share the
    // worker without colliding with the live request or the startup warm-up.
    readonly object serial=new object();
    internal string Run(JevSettings cfg,JevQuery query,bool compact=false){
        lock(serial){
            if(disposed)throw new ObjectDisposedException("Jev");
            var data=query.Json(cfg.External?cfg.Model:"laya-multilingual-int8");
            string reply=cfg.External?Request(cfg.LocalUri(),data):Local(data);
            return query.Describe(reply,compact);
        }
    }
    static string Request(Uri url,string payload){
        var req=(HttpWebRequest)WebRequest.Create(url);
        req.Proxy=null;req.Method="POST";req.AllowAutoRedirect=false;
        req.Timeout=req.ReadWriteTimeout=12000;req.ContentType="application/json; charset=utf-8";
        byte[] bytes=Encoding.UTF8.GetBytes(payload);req.ContentLength=bytes.Length;
        using(var output=req.GetRequestStream())output.Write(bytes,0,bytes.Length);
        using(var res=(HttpWebResponse)req.GetResponse()){
            if(res.StatusCode!=HttpStatusCode.OK||res.ContentLength>65536)throw new InvalidDataException("本机推理接口返回异常");
            using(var input=new StreamReader(res.GetResponseStream(),Encoding.UTF8)){
                var buf=new char[65537];int count=input.ReadBlock(buf,0,buf.Length);
                if(count==buf.Length)throw new InvalidDataException("响应超出限制");
                return new string(buf,0,count);
            }
        }
    }
    string Local(string payload){
        Process p;
        lock(gate){
            if(disposed)throw new ObjectDisposedException("Jev");
            if(!Present)throw new FileNotFoundException("未安装本机 Jev 组件，可在「设置 → 模型连接」改用本机 HTTP 服务");
            if(timer!=null){timer.Dispose();timer=null;}
            if(worker==null||worker.HasExited){
                Stop();
                var start=new ProcessStartInfo(Python,"-I -B -X utf8 -u worker.py"){
                    WorkingDirectory=Folder,UseShellExecute=false,CreateNoWindow=true,
                    RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,
                    StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8
                };
                worker=Process.Start(start);
                worker.BeginErrorReadLine();
                try{worker.PriorityClass=ProcessPriorityClass.BelowNormal;}catch{}
            }
            p=worker;
        }
        try{
            var data=Encoding.UTF8.GetBytes(payload+"\n");
            var input=p.StandardInput.BaseStream;
            input.Write(data,0,data.Length);input.Flush();
            Task<string> read=p.StandardOutput.ReadLineAsync();
            if(!read.Wait(20000))throw new TimeoutException("本机 Jev 超时，已停止模型");
            var line=read.Result;
            if(String.IsNullOrEmpty(line)||line.Length>65536)throw new InvalidDataException("本机 Jev 加载失败，请检查模型和运行库");
            lock(gate){
                if(!disposed){
                    Timer expiry=null;
                    expiry=new Timer(_=>{lock(gate){if(timer==expiry)Stop();}},null,60000,Timeout.Infinite);
                    timer=expiry;
                }
            }
            return line;
        }catch{
            lock(gate)Stop();
            throw;
        }
    }
    void Stop(){
        if(timer!=null){timer.Dispose();timer=null;}
        if(worker==null)return;
        try{
            worker.StandardInput.Close();
            if(!worker.WaitForExit(450))worker.Kill();
        }catch(InvalidOperationException){}catch(IOException){}catch(System.ComponentModel.Win32Exception){}
        worker.Dispose();worker=null;
    }
    public void Dispose(){lock(gate){disposed=true;Stop();}}
}
