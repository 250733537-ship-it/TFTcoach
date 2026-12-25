using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using System.Diagnostics;
class LiveTests:Form{
    static Snapshot d=Db.Read();
    protected override bool ShowWithoutActivation {get{return true;}}
    static void Check(bool pass,string msg){if(!pass)throw new Exception(msg);Console.WriteLine("OK "+msg);}
    static void Report(Exception e){Console.WriteLine(e.GetBaseException().Message+" "+e.StackTrace);Environment.ExitCode=1;}
    static void ExpectReject(Settings config){try{LocalSight.Address(config);}catch{return;}throw new Exception("remote image destination permitted");}
    static void Verify(){
        var token=CancellationToken.None;var regions=new HudMap();
        foreach(int w in new[]{1366,1600,1920,2560})using(var bmp=HudReader.Sample(d,w)){
            var x=LiveEngine.Process(bmp,"模拟",regions,d,null,"",token).GetAwaiter().GetResult();
            var r=x.Data;
            Check(r.Stage=="3-2"&&r.Level==6&&r.Gold==46&&r.Hp==null&&r.Shop.SequenceEqual(d.Find("","top4").First().Units.Take(5)),"HUD "+w+" "+r.Summary()+" "+x.Elapsed+"ms");
            using(var copy=LiveEngine.FromPreview(x.Image))Check(copy.Width==x.Image.PixelWidth,"memory preview");
        }
        var s=new Readout{Gold=42,Hp=22,Shop=new[]{"艾希","安妮"},Board=new[]{"塔里克"},Items=new[]{"暴风大剑","拳套"}};
        var a=LiveAdvice.Calculate(d,d.Teams.First(t=>t.Name=="主宰 艾希"),s);
        Check(a.Hits.Length==2&&a.Equip.Contains("无尽之刃")&&a.Economy.Contains("生命偏低")&&a.Why.Contains("跟踪榜单"),"advice and recipe, no shop as owned");
        Check(Readout.Number("15 / 20",0,999)==null&&Readout.ParseStage("42")=="","ambiguous values");
        Check(!new Readout().HasSignal(),"unknown fields");
        var vision=LocalSight.Merge(d,s,"{\"gold\":99,\"level\":6,\"board\":[\"艾希\",\"虚构英雄\"],\"bench\":[\"安妮\"],\"items\":[\"无尽之刃\"]}");
        Check(vision.Gold==42&&vision.Level==6&&vision.Board.SequenceEqual(new[]{"艾希"})&&vision.Bench.Length==1&&vision.Items.Length==1,"catalog validation and OCR precedence");
        foreach(string url in new[]{"https://example.org/v1","http://127.0.0.1.example.org","http://foo@localhost:80/v1","http://[::2]/v1"})ExpectReject(new Settings{Mode=2,Endpoint=url,Model="test"});
        Check(Readout.ParseLevel("Lv. 7")==7&&Readout.ParseStage("3 - 2")=="3-2","split HUD labels");
        var l=new TcpListener(IPAddress.Loopback,0);l.Start();
        var cfg=new Settings{Mode=2,Model="local-test",Endpoint="http://127.0.0.1:"+((IPEndPoint)l.LocalEndpoint).Port+"/v1"};
        var mock=Task.Run(()=>{
            using(var cl=l.AcceptTcpClient())using(var st=cl.GetStream()){
                StringBuilder b=new StringBuilder();while(!b.ToString().EndsWith("\r\n\r\n"))b.Append((char)st.ReadByte());
                string headers=b.ToString();
                var ack=Encoding.ASCII.GetBytes("HTTP/1.1 100 Continue\r\n\r\n");st.Write(ack,0,ack.Length);
                int count=int.Parse(headers.Split('\n').First(x=>x.StartsWith("Content-Length:")).Split(':')[1]);
                var body=new byte[count];for(int i=0;i<count;){int n=st.Read(body,i,count-i);if(n==0)throw new IOException();i+=n;}
                var json=Db.Json().Serialize(new {choices=new[]{new {message=new {content="{\"hp\":51,\"board\":[\"艾希\"]}"}}}});
                var resp=Encoding.UTF8.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nConnection: close\r\nContent-Length: "+Encoding.UTF8.GetByteCount(json)+"\r\n\r\n"+json);
                st.Write(resp,0,resp.Length);
                return headers.Contains("POST /v1/chat/completions")&&Encoding.UTF8.GetString(body).Contains("data:image/jpeg;base64,");
            }
        });
        using(var sample=HudReader.Sample(d)){
            var result=LiveEngine.Process(sample,"模拟",regions,d,cfg,"",token).GetAwaiter().GetResult();
            Check(mock.Result&&result.Data.Hp==51&&result.Data.Board.First()=="艾希","loopback vision mock");
        }
        l.Stop();
        using(var screen=HudReader.Sample(d,1920)){
            for(int batch=0;batch<3;batch++){
                for(int n=0;n<12;n++){
                    var result=LiveEngine.Process(screen,"模拟",regions,d,null,"",token).GetAwaiter().GetResult();
                    if(result.Data.Level!=6)throw new Exception("inconsistent");
                }
                GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();
                using(var p=Process.GetCurrentProcess())Console.WriteLine("Frames "+(batch+1)*12+", retained managed "+(GC.GetTotalMemory(false)/1048576d).ToString("F1")+" MiB, resident "+(p.WorkingSet64/1048576d).ToString("F1")+" MiB");
            }
        }
    }
    static async Task WindowTest(LiveTests f){
        using(var image=HudReader.Sample(d)){
            f.BackgroundImageLayout=ImageLayout.Stretch;f.BackgroundImage=image;f.Refresh();
            await Task.Delay(250);
            var hwnd=f.Handle;using(var g=await Task.Run(()=>GameWindow.OwnTest(hwnd))){
                var ct=CancellationToken.None;ScanFrame shot=null;
                for(int i=0;i<4;i++){
                    var frameTask=Task.Run(async ()=>{using(var b=await g.Take(ct))return await LiveEngine.Process(b,"窗口",new HudMap(),d,null,"",ct);});await Task.Delay(65);f.Invalidate();shot=await frameTask;
                    if(shot.Data.Gold==46)break;
                }
                Console.WriteLine(shot.Data.Summary()+" "+string.Join(",",shot.Data.Shop));
                Check(shot.Data.Gold==46&&shot.Data.Stage=="3-2","WGC to actual OCR pipeline");
                using(var c=new CancellationTokenSource()){
                    c.Cancel();bool cancelled=false;
                    try{using(var b=await g.Take(c.Token)){} }catch(OperationCanceledException){cancelled=true;}
                    Check(cancelled,"stop capture");
                }
            }
            f.BackgroundImage=null;
        }
    }
    [STAThread]static void Main(string[] args){
        try{
            if(!args.Contains("--own-window")){Task.Run((Action)Verify).GetAwaiter().GetResult();return;}
            using(var f=new LiveTests{ClientSize=new Size(1024,576),FormBorderStyle=FormBorderStyle.None,ShowInTaskbar=false,StartPosition=FormStartPosition.Manual,Location=new Point(10,20)}){
                f.Shown+=async(s,e)=>{try{await WindowTest(f);}catch(Exception x){Report(x);}finally{f.Close();}};Application.Run(f);
            }
        }catch(Exception e){Report(e);}
    }
}
