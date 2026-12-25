using System;
using System.Text;
using System.Net.Sockets;
using System.Net;
using System.Threading.Tasks;
using System.IO;
using System.Linq;
using System.Collections.Generic;
class Tests {
    static void Assert(bool ok,string name){if(!ok)throw new Exception(name);Console.WriteLine("OK "+name);}
    static void Reject(Action fn,string name){try{fn();}catch{Assert(true,name);return;}throw new Exception("Accepted "+name);}
    static void TestBoardLinks(){
        var json=Db.Json();
        var catalog=json.Serialize(new {season="2026.S19",version="16.24",
            data=Enumerable.Range(1,30).Select(i=>new {displayName="英雄"+i,name="装备"+i}).ToArray()});
        var ids=Enumerable.Range(1,6).Select(i=>i.ToString("x32")).ToArray();
        var paths=ids.ToDictionary(id=>id,id=>id==ids[0]?id:"deck-"+id.Substring(31));
        var units=Enumerable.Range(1,4).Select(i=>new {name="英雄"+i,key="key"+i}).ToArray();
        var comps=ids.Select(id=>new {id=id,name="阵容"+id,units=Enumerable.Range(0,4)
            .Select(i=>new {champion=i,star=2,items=new[]{0}}).ToArray()}).ToArray();
        var data=json.Serialize(new {payload=new {tables=new {champions=units,items=new[]{new {name="装备1"}}},
            value=new {comps=comps,filters=new {tier="PLATINUM+",region="global",window=72}}},detailPathIds=paths});
        string html="第19赛季榜单（19.2b版本）2026年12月24日更新";
        foreach(var id in ids.Take(5)){
            html+="<button data-tft-comp-toggle=\"row\" aria-label=\"展开阵容: 阵容"+id+"\"><i aria-label=\"S\"></i>";
            foreach(var u in units)html+="<img alt=\""+u.name+"\"><img alt=\"\">"+u.name;
            html+="<span>平均名次 4.5 挑选率 5% 胜率 10% 前四率 50% 场 1,100</span></button>"+
                "<a href=\"/zh-cn/tft/meta-trends/comps/"+paths[id]+"\"></a>";
            if(id!=ids[0]&&id!=ids[1])html+="<a href=\"/builder?deckId="+id+"&amp;region=global\"></a>";
            html+="<button aria-label=\"展开阵容: 阵容"+id+"\"></button>";
        }
        html+="<script>self.__next_f.push([1,"+json.Serialize(data)+"])</script>";
        Func<string,Snapshot> parse=x=>Db.Parse(x,catalog,catalog);
        var board=parse(html);
        Assert(board.Teams.Select(t=>t.Id).SequenceEqual(ids.Take(5))&&board.Teams.All(t=>t.Keys.Length==4),"mixed links, map fallback, no hidden rows");
        Assert(Db.DetailUrl(board,board.Teams[1])==Db.Site+"/deck-2?region=global&tier=PLATINUM%2B&window=72","detail keeps board filters");
        Assert(Db.DetailUrl(new Snapshot(),new Team{Id=ids[0]})==Db.Site+"/"+ids[0],"legacy cached route");
        Reject(()=>parse(html.Replace("/deck-3\"","/deck-6\"")),"reject incorrect route");
        Reject(()=>parse(html.Replace("deckId="+ids[2],"deckId="+ids[3])),"reject mismatched ID");
        var unlinked=html.Replace("<a href=\"/zh-cn/tft/meta-trends/comps/deck-5\"></a>","<button aria-label=\"分享\"></button>");
        Assert(parse(unlinked).Teams.Last().DetailPath=="deck-5","recover optional share path by deck ID");
        paths.Remove(ids[4]);paths.Remove(ids[3]);
        var plain=json.Serialize(new {payload=new {tables=new {champions=units,items=new[]{new {name="装备1"}}},
            value=new {comps=comps,filters=new {tier="PLATINUM+",region="global",window=72}}},detailPathIds=paths});
        var noShare=unlinked.Replace(json.Serialize(data),json.Serialize(plain)).Replace("/comps/deck-4\"","/other\"");
        var fixedBoard=parse(noShare);
        Assert(fixedBoard.Teams.Count==5&&fixedBoard.Teams.Skip(3).All(t=>t.Id==t.DetailPath&&t.Keys.Length==4),
            "two rows without share links, independently verified by ID");
        Assert(Db.DetailUrl(fixedBoard,fixedBoard.Teams.Last()).StartsWith(Db.Site+"/"+ids[4]+"?"),"use direct detail ID");
        Reject(()=>parse(noShare.Replace("deckId="+ids[4],"missing=1")),"reject row without either identifier");
        Reject(()=>parse(noShare.Replace("deckId="+ids[4],"deckId="+ids[5])),"reject ID for a hidden composition");
        Reject(()=>parse(noShare.Replace("deckId="+ids[4],"deckId="+ids[4]+"&amp;deckId="+ids[5])),"reject conflicting row IDs");
        Reject(()=>parse(noShare.Replace("展开阵容: 阵容"+ids[4],"无法识别")),"reject a missing visible row");
        Reject(()=>Db.DetailUrl(board,new Team{Id=ids[1],DetailPath="../invalid"}),"reject invalid detail route");
    }
    static void Main(){try{Run();}catch(Exception ex){Console.WriteLine(ex.Message);Console.WriteLine(ex.StackTrace);Environment.ExitCode=1;}} static void Run(){
        TestBoardLinks();
        var legacy=Db.Json().Deserialize<Settings>("{\"Mode\":1,\"Sync\":false,\"Minutes\":15}");
        Assert(legacy.Mode==1&&!legacy.Sync&&legacy.CheckUpdates&&!legacy.UpdateProxy,"legacy settings keep sync and opt into startup checks");
        legacy.CheckUpdates=false;legacy.UpdateProxy=true;
        var restored=Db.Json().Deserialize<Settings>(Db.Json().Serialize(legacy));
        Assert(!restored.CheckUpdates&&restored.UpdateProxy&&restored.Minutes==15,"update preferences survive a settings round trip");
        var d=Db.Read();d.Check();
        var candidate=Db.Read();candidate.Patch="0.1";Reject(()=>Db.Compare(d,candidate),"block rollback");
        candidate=Db.Read();candidate.Teams.First().Top4=100.01;Reject(()=>candidate.Check(),"reject invalid rates");
        Assert(d.Teams.All(t=>t.Units.All(u=>d.Heroes.Any(h=>h.Name==u))&&t.Items.ContainsKey(t.Units.First())),"hero and equipment mapping");
        Assert(d.Find("艾希 无尽","top4").Any()&&d.Gear.Any(x=>Db.Has(x.Info,"大剑 拳套")),"multiword query and recipe");
        Assert(d.Teams.All(t=>Coach.Local(d,t).Contains("共有棋子")),"local compare");
        Assert(d.Teams.All(t=>t.Layout!=null&&t.Layout.Fits(t,d.Patch)&&t.Layout.Early!=null&&t.Layout.Middle!=null),"all final and transitional boards");
        Assert(d.Teams.All(t=>t.Keys.Length==t.Units.Length&&t.Loadouts.Length==t.Units.Length&&t.Loadouts.SelectMany(x=>x).All(i=>d.Gear.Any(g=>g.Name==i))),"loadouts including duplicates");
        Assert(d.Teams.All(t=>new[]{t.Layout.Early,t.Layout.Middle,t.Layout.Final}.All(b=>b.Pieces.All(p=>d.Heroes.Any(h=>h.Key==p.Key&&h.Name==p.Name)))),"renderable board identities");
        foreach(var team in d.Teams){
            var b=team.Layout.Final;var clone=b.Copy();var key=b.Pieces.Select(x=>x.Name+":"+x.Index()).ToArray();
            clone.Flip();if(!clone.Valid())throw new Exception("flip");clone.Flip();
            if(!clone.Pieces.Select(x=>x.Name+":"+x.Index()).SequenceEqual(key))throw new Exception("mirror rollback");
            int a=clone.Pieces[0].Index(),c=clone.Pieces[1].Index();clone.Swap(a,c);
            if(clone.Pieces[0].Index()!=c||clone.Pieces[1].Index()!=a||!clone.Valid())throw new Exception("swap");
            int cell=Enumerable.Range(0,28).First(z=>clone.Pieces.All(q=>q.Index()!=z));clone.Swap(c,cell);
            if(!clone.Valid()||clone.Pieces[0].Index()!=cell||!b.Pieces.Select(x=>x.Name+":"+x.Index()).SequenceEqual(key))throw new Exception("move or source mutation");
            var est=Formations.Estimate(d,team);if(!est.Valid()||!est.Pieces.All(p=>p.Estimated))throw new Exception("estimate");
        }
        Assert(true,"mirror, swap, move, private edit, offline fallback");
        var f=d.Teams[0];var invalid=f.Layout.Final.Copy();invalid.Pieces[0].Place(invalid.Pieces[1].Index());
        Assert(!invalid.Valid()&&!f.Layout.Fits(f,"X"),"reject collision and wrong patch");
        var temp=Path.Combine(Path.GetTempPath(),"TftTest-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(temp);
        string cache=Db.Cache;
        try{
            Db.Cache=Path.Combine(temp,"test.json");
            Assert(Db.Read().Set>0,"embedded offline seed");
            Db.Save(Db.Cache,Db.Json().Serialize(d));Db.Save(Db.Cache,"{");
            Assert(Db.Read().Time==d.Time,"backup restore");
            string expected="中文 & | ^ % ! 复盘";
            string mock=Path.Combine(temp,"dsh.cmd");
            File.WriteAllText(mock,"@echo off\r\nif not \"%*\"==\"headless --permission-mode read-only --approval-policy never -\" exit /b 2\r\nfindstr /r \".*\"\r\n",Encoding.ASCII);
            string old=Environment.GetEnvironmentVariable("PATH");Environment.SetEnvironmentVariable("PATH",temp+";"+old);
            if(Coach.DshPath()!=mock)throw new Exception("mock not found");
            Assert(Coach.Dsh(expected)==expected,"DSH stdin UTF8 mock");
            Environment.SetEnvironmentVariable("PATH",old);File.Delete(mock);File.Delete(Db.Cache);File.Delete(Db.Cache+".bak");Directory.Delete(temp,false);
        }finally{Db.Cache=cache;}
        Reject(()=>Coach.Model(new Settings{Endpoint="http://example.org/v1",Model="test"},"",""),"prevent remote plaintext");
        var listener=new TcpListener(IPAddress.Loopback,0);listener.Start();
        var end="http://127.0.0.1:"+((IPEndPoint)listener.LocalEndpoint).Port+"/v1";
        var task=Task.Run(()=>{
            using(var socket=listener.AcceptTcpClient())
            using(var stream=socket.GetStream()){
                string headers="";while(!headers.EndsWith("\r\n\r\n"))headers+=(char)stream.ReadByte();
                byte[] ack=Encoding.ASCII.GetBytes("HTTP/1.1 100 Continue\r\n\r\n");stream.Write(ack,0,ack.Length);
                int len=int.Parse(headers.Split('\n').First(l=>l.StartsWith("Content-Length:")).Split(':')[1]);
                byte[] body=new byte[len];for(int j=0;j<len;)j+=stream.Read(body,j,len-j);
                string json="{\"choices\":[{\"message\":{\"content\":\"本地回复\"}}]}";
                byte[] response=Encoding.UTF8.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: "+Encoding.UTF8.GetByteCount(json)+"\r\nConnection: close\r\n\r\n"+json);
                stream.Write(response,0,response.Length);
                return headers.StartsWith("POST /v1/chat/completions ")&&headers.Contains("Bearer dummy")&&Encoding.UTF8.GetString(body).Contains("模拟测试");
            }
        });
        Assert(Coach.Model(new Settings{Endpoint=end,Model="local"},"dummy","模拟测试")=="本地回复"&&task.Result,"local HTTP model mock");listener.Stop();
    }
}



