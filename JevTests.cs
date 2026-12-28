using System;
using System.IO;
using System.Diagnostics;
using System.Linq;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Net;
using System.Threading;

class JevTests {
    static void Check(bool test,string message){if(!test)throw new Exception(message);Console.WriteLine("OK "+message);}
    static void Reject(Action code,string message){
        try{code();}catch(Exception){Check(true,message);return;}
        throw new Exception("unexpectedly allowed "+message);
    }
    sealed class Loop:SynchronizationContext{
        readonly BlockingCollection<Action> actions=new BlockingCollection<Action>();
        public override void Post(SendOrPostCallback cb,object arg){actions.Add(()=>cb(arg));}
        public void Next(){Action a;if(!actions.TryTake(out a,5000))throw new Exception("UI callback timeout");a();}
    }
    static void FastTests(Snapshot db){
        Check(JevLive.Delay(1,340)==660&&JevLive.Delay(1,1500)==180&&JevLive.Delay(3,400)==2600,"target interval and overload floor");
        var context=SynchronizationContext.Current;var loop=new Loop();
        SynchronizationContext.SetSynchronizationContext(loop);
        try{
            var cfg=new JevSettings{External=true};
            var a=new Readout{Board=new[]{"艾希","塔里克","扎克"}};
            var b=new Readout{Board=new[]{"伊莉丝","巴德","芸阿娜","拉克丝"}};
            var c=new Readout{Board=new[]{"金克丝","卢锡安","布隆","安妮"}};
            var display=new List<string>();int runs=0;
            var live=new JevLive((profile,q)=>{Interlocked.Increment(ref runs);return "result "+q.Context;},s=>display.Add(s));
            live.Start(cfg,db);live.Observe(cfg,db,a);live.Observe(cfg,db,b);live.Observe(cfg,db,c);
            loop.Next();loop.Next();
            Check(runs==2&&display.Count(t=>t.Contains("result"))==1&&display.Last().Contains("金克丝"),"only newest board queued, stale results discarded");
            c.Board=c.Board.Reverse().ToArray();c.Shop=a.Board;c.Bench=b.Board;
            live.Observe(cfg,db,c);
            Check(runs==2&&display.Last().Contains("result"),"shop, bench and ordering do not trigger another inference");
            var unsteady=b.Copy();unsteady.Verifying=true;
            live.Observe(cfg,db,unsteady);
            Check(runs==2&&display.Last().Contains("核对场上变化"),"no speculative inference during roster changes");
            live.Observe(cfg,db,a);live.Observe(cfg,db,new Readout{Combatants=2});loop.Next();
            Check(display.Last().Contains("交战"),"clear pending on combat");
            live.Observe(cfg,db,c);Check(display.Last().Contains("复用"),"same board cache");
            live.Observe(cfg,db,b);live.Reset();int count=display.Count;loop.Next();
            Check(display.Count==count,"no late update after stopping");
            live.Start(cfg,db);live.Observe(cfg,db,c);loop.Next();
            Check(runs==5,"new match clears old cache");
        }finally{SynchronizationContext.SetSynchronizationContext(context);}
    }
    static void DecisionTests(Snapshot db){
        var cfg=new JevSettings{External=true};
        var team=db.Teams.First(t=>t.Name=="主宰 艾希");
        var r=new Readout{Board=new[]{"艾希","安妮"},Level=6,Gold=73,Stage="3-2",Items=new[]{"暴风大剑","拳套"}};
        Func<Readout,LiveAdvice> plan=frame=>LiveAdvice.Calculate(db,team,frame);
        var turn=JevReview.Turn(r,plan(r));
        Check(turn.Kind=="本轮"&&turn.Names.Length==3&&turn.Details[2].Contains("无尽之刃"),"turn compares economy, board and actual gear");
        var low=r.Copy();low.Hp=18;
        var urgent=JevReview.Turn(low,plan(low));
        var preferMoney="{\"answers\":{\"fit\":{\"choice\":\"A\"}}}";
        Check(urgent.Preferred==2&&urgent.Describe(preferMoney,true).Contains("分配装备"),"model cannot displace urgent playable gear");
        var draft=new Readout{Augments=new[]{"团队建设","纵深","小小福袋"},Obscured=true};
        var refresh=draft.Copy();refresh.Augments=new[]{"暴击符文","纵深","小小福袋"};
        var miss=draft.Copy();miss.Augments=new[]{"团队建设","","小小福袋"};
        var q=JevReview.Draft(draft,plan(draft));
        Check(q.Names[0]=="左 · 团队建设"&&q.Names[2]=="右 · 小小福袋"&&q.Details.All(x=>x.Length>10),"model gets cards in screen order with actual effects");
        Reject(()=>JevReview.Draft(refresh,plan(draft)),"no mismatched reroll observation");
        Reject(()=>JevReview.Draft(miss,plan(miss)),"no model pick when one card hidden");
        var context=SynchronizationContext.Current;var loop=new Loop();
        SynchronizationContext.SetSynchronizationContext(loop);
        try{
            var display=new List<string>();int runs=0;
            var live=new JevLive((profile,query)=>{Interlocked.Increment(ref runs);return "answer "+query.Kind+" "+query.Names[0];},display.Add);
            Action<Readout> see=frame=>live.Observe(cfg,db,frame,plan(frame));
            live.Start(cfg,db);see(r);loop.Next();
            var changed=r.Copy();changed.Shop=new[]{"金克丝"};changed.Board=r.Board.Reverse().ToArray();changed.Items=r.Items.Reverse().ToArray();
            see(changed);
            Check(runs==1&&display.Last().Contains("answer"),"shop alone and reordering do not retrigger a turn");
            changed.Gold=9;see(changed);loop.Next();
            Check(runs==2&&display.Last().Contains("存钱"),"new budget changes live operation");
            see(draft);see(refresh);loop.Next();loop.Next();
            Check(runs==4&&display.Last().Contains("暴击符文")&&display.Count(x=>x.Contains("answer 三选一"))==1,
                "reroll drops late card suggestions");
            see(miss);Check(display.Last().Contains("核对")&&runs==4,"covered draft pauses model");
            see(refresh);Check(display.Last().Contains("已复用")&&runs==4,"reuse only the same complete three cards");
            see(low);see(new Readout{Combatants=2});loop.Next();
            Check(display.Last().Contains("交战"),"combat invalidates the pending action");
        }finally{SynchronizationContext.SetSynchronizationContext(context);}
    }
    static void ProbeTests(){
        Check(RiotLocal.Loopback(new[]{new IPEndPoint(IPAddress.Loopback,8009)})=="","Jev port unrelated to Riot");
        Check(RiotLocal.Loopback(new[]{new IPEndPoint(IPAddress.IPv6Loopback,2999)})=="[::1]"&&
            RiotLocal.Loopback(new[]{new IPEndPoint(IPAddress.Any,2999)})=="127.0.0.1","IPv6-only or IPv4 loopback");
        var log=new List<string>();
        var ok=RiotLocal.Probe(route=>{
            log.Add(route);
            if(route=="activeplayer")return new Dictionary<string,object>{{"level",7}};
            throw new Exception();
        });
        Check(ok.Contains("等级")&&log.Count==1,"active player independent of gameMode");
        var fallback=RiotLocal.Probe(route=>{
            if(route=="activeplayer")throw new InvalidDataException();
            return new Dictionary<string,object>{{"activePlayer",new Dictionary<string,object>{{"currentGold",31},{"summonerName","secret"}}},{"allPlayers",new object[]{new{board="hidden"}}}};
        });
        Check(fallback.Contains("allgamedata")&&fallback.Contains("金币")&&!fallback.Contains("secret")&&!fallback.Contains("hidden")&&fallback.Contains("没有可确认"),"only own fields on fallback");
        var stats=RiotLocal.Probe(route=>route=="gamestats"?new Dictionary<string,object>{{"gameTime",100}}:null);
        Check(stats.Contains("对局在线")&&stats.Contains("未取得个人"),"game state without player is not disconnected");
        var disconnected=RiotLocal.Probe(route=>{throw new WebException("secret",WebExceptionStatus.ConnectFailure);});
        var cert=RiotLocal.Probe(route=>{throw new WebException("secret",WebExceptionStatus.TrustFailure);});
        Check(disconnected.Contains("拒绝连接")&&!disconnected.Contains("secret")&&cert.Contains("证书"),"disconnected vs TLS failure");
        Check(RiotLocal.Probe(route=>{throw new WebException("secret",WebExceptionStatus.Timeout);}).Contains("超时"),"timeout status");
        Check(RiotLocal.Probe(route=>{throw new InvalidDataException("secret");}).Contains("格式异常"),"invalid response status");
    }
    static int Main(string[] args){
        try{
            Db.Root=Directory.GetCurrentDirectory();
            var db=Db.Read();
            FastTests(db);ProbeTests();DecisionTests(db);
            if(args.Contains("--local"))Console.WriteLine("Local Riot probe: "+RiotLocal.Check());
            var snapshot=new Readout{Board=new[]{"艾希","塔里克","扎克"}};
            var board=JevReview.Board(db,snapshot);
            string first=board.Json("jev-latest");
            Check(board.Describe("{\"answers\":{\"fit\":{\"choice\":\"B\"}}}").Contains("保持不变"),"show disagreements without overriding the tracker");
            var compact=JevReview.Board(db,snapshot,true);
            string report=compact.Describe("{\"answers\":{\"fit\":{\"choice\":\"B\"}}}",true);
            Check(report.Contains("分歧")&&report.Contains(compact.Names[0])&&!report.Contains("另选"),"live disagreement keeps visual evidence");
            snapshot.Shop=new[]{"商店单独测试"};snapshot.Bench=new[]{"备战席单独测试"};
            Check(first==JevReview.Board(db,snapshot).Json("jev-latest"),"shop and bench cannot influence board decision");
            Reject(()=>JevReview.Board(db,new Readout{Shop=snapshot.Shop}),"no decision for shop alone");
            Reject(()=>JevReview.Board(db,new Readout{Board=snapshot.Board,Obscured=true}),"obscured frame");
            var cfg=new JevSettings();
            Check(cfg.LocalUri().IsLoopback,"local HTTP profile");
            Check(new JevSettings{Endpoint=JevSettings.Nano}.LocalUri().Port==8765,"NanoJev profile");
            Reject(()=>new JevSettings{Endpoint="http://example.com:8009/v1/systemone"}.LocalUri(),"off-device endpoint");
            Reject(()=>board.Describe("{\"answers\":{\"fit\":{\"choice\":\"Z\"}}}"),"unknown choice");
            Reject(()=>board.Describe("{\"answers\":{\"fit\":{\"choice\":\"A\",\"probabilities\":{\"A\":2}}}}"),"invalid probabilities");
            var fields=RiotLocal.Fields(new Dictionary<string,object>{{"currentGold",36},{"level",7},{"summonerName","secret"}});
            Check(!fields.Contains("secret")&&fields.Contains("没有可确认")&&fields.Contains("等级"),"only available fields, no player names");
            var augments=AugmentBook.For(db).Cards.Where(x=>new[]{"纵深","小小福袋","团队建设"}.Contains(x.Name)).ToArray();
            Check(augments.Length==3,"3 real augment records");
            var draft=JevReview.Augments(db.Teams.First(t=>t.Name=="主宰 艾希"),augments);
            Check(draft.Names.Length==3&&draft.Details.All(s=>s.Length>0),"augment matching uses effects");
            if(args.Contains("--local")||args.Contains("--http")){
                cfg.External=args.Contains("--http");
                using(var client=new JevClient()){
                    foreach(var q in new[]{JevQuery.Example(),board,draft}){
                        var clock=Stopwatch.StartNew();
                        string result=client.Run(cfg,q);
                        Check(q.Names.All(name=>result.Contains(name)),"model output "+clock.ElapsedMilliseconds+" ms");
                        Console.WriteLine(result);
                    }
                    if(args.Contains("--idle"))Thread.Sleep(63000);
                }
            }
            return 0;
        }catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
}
