using System;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Collections.Generic;

// Called on the UI dispatcher. Only small text queries cross to the worker.
// Keep at most the in-flight query and the latest replacement. No frame queue.
internal sealed class JevLive {
    sealed class Request {
        internal JevSettings Profile;
        internal JevQuery Query;
        internal string Key;
        internal int Session;
    }
    readonly Func<JevSettings,JevQuery,string> infer;
    readonly Action<string> publish;
    readonly Stopwatch elapsed=Stopwatch.StartNew();
    readonly Dictionary<string,string> cache=new Dictionary<string,string>();
    Request next;
    Snapshot catalog;
    JevSettings profile;
    string shown="";
    int session;
    long retry;
    bool busy;
    internal JevLive(Func<JevSettings,JevQuery,string> run,Action<string> show){
        infer=run;publish=show;
    }
    internal static int Delay(int seconds,long spent){
        // Single flight. Leave CPU headroom even if a scan exceeds its budget.
        return (int)Math.Max(180,seconds*1000L-Math.Max(0,spent));
    }
    internal void Reset(){
        session++;next=null;shown="";retry=0;catalog=null;profile=null;cache.Clear();
    }
    internal void Start(JevSettings cfg,Snapshot data){
        Reset();profile=cfg;catalog=data;
        publish("Jev · 等待备战画面");
        if(!cfg.External){
            next=new Request{Profile=cfg,Session=session,Query=JevQuery.Example()};
            Pump();
        }
    }
    void Pause(string why){
        next=null;shown="";retry=0;
        publish("Jev · "+why);
    }
    internal void Observe(JevSettings cfg,Snapshot data,Readout frame,LiveAdvice plan=null){
        if(profile!=cfg||catalog!=data){Reset();profile=cfg;catalog=data;}
        if(frame!=null&&frame.Verifying){Pause("正在核对场上变化");return;}
        if(frame==null||frame.Partial&&!frame.Draft){
            Pause(frame!=null&&frame.InCombat?"交战中，等待备战":"等待清晰的备战画面");return;
        }
        JevQuery query;
        try{
            if(frame.Draft){
                if(plan==null||plan.Choices.Count!=3||plan.Choices.All(x=>x.Uncertain)){Pause("请先核对海克斯选项");return;}
                query=JevReview.Draft(frame,plan);
            }else{
                if(plan!=null&&plan.Held){Pause("等待场上方向稳定");return;}
                if(frame.Board.Distinct().Count()<2&&TraitRules.For(data).Active(data,frame).Count==0){Pause("等待两名场上英雄或已激活羁绊");return;}
                query=plan==null?JevReview.Board(data,frame,true):JevReview.Turn(frame,plan);
            }
        }catch(InvalidOperationException ex){Pause(ex.Message);return;}
        string key=query.Kind+"|"+query.Preferred+"|"+(query.Eligible==null?"":String.Join(",",query.Eligible))+"|"+query.Json("");
        if(shown==key&&(retry==0||elapsed.ElapsedMilliseconds<retry))return;
        shown=key;retry=0;next=null;
        string found;
        if(cache.TryGetValue(key,out found)){publish(found+" · 已复用");return;}
        next=new Request{Profile=cfg,Query=query,Key=key,Session=session};
        publish(frame.Draft?"Jev · 正在比较三项海克斯":"Jev · 正在比较本轮操作");
        Pump();
    }
    async void Pump(){
        if(busy)return;
        busy=true;
        try{
            while(next!=null){
                var request=next;next=null;
                var clock=Stopwatch.StartNew();
                string answer;
                try{
                    answer=await Task.Run(()=>infer(request.Profile,request.Query));
                }catch(Exception ex){
                    if(request.Session==session&&request.Key==shown){
                        retry=elapsed.ElapsedMilliseconds+5000;
                        publish("Jev · "+(ex.GetBaseException() is System.Net.WebException?"本机 HTTP 服务不可用":ex.GetBaseException().Message)+" · 稍后重试");
                    }
                    continue;
                }
                if(request.Key==null||request.Session!=session||request.Key!=shown)continue;
                if(next!=null&&next.Key==request.Key)next=null;
                if(cache.Count>=12)cache.Clear();
                string summary="Jev · "+answer;
                cache[shown]=summary;
                publish(summary+" · "+clock.ElapsedMilliseconds+" ms");
            }
        }finally{busy=false;}
    }
}
