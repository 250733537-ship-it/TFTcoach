using System;
using System.Linq;
using System.Collections.Generic;
using Counts=System.Collections.Generic.Dictionary<string,int>;

public sealed class Lineup {
    public Team Team;
    public string[] Matches,Traits;
    public string GearFit="",HexFit="";
    public double Score;
    public string Reason(){
        var bits=new List<string>();
        if(Matches.Length>0)bits.Add("场上契合 "+string.Join("、",Matches));
        if(Traits.Length>0)bits.Add("羁绊契合 "+string.Join("、",Traits));
        if(GearFit!="")bits.Add("装备 "+GearFit);
        if(HexFit!="")bits.Add("海克斯 "+HexFit);
        return string.Join("  ·  ",bits);
    }
    public static List<Lineup> Rank(Snapshot data,string[] board,Counts active,Readout situation=null){
        var fit=situation!=null&&(situation.Items.Length+situation.Worn.Length+situation.Chosen.Length>0)?
            new LineupFit(data,situation):null;
        var units=new HashSet<string>(board);
        var rows=new List<Lineup>();
        foreach(var team in data.Teams){
            var target=TraitRules.Target(team);
            var hits=team.Units.Where(units.Contains).Distinct().ToArray();
            var shared=active.Keys.Where(target.ContainsKey).OrderByDescending(k=>active[k]).ThenBy(k=>k,StringComparer.Ordinal).ToArray();
            if(hits.Length+shared.Length==0)continue;
            double score=8*hits.Length+2*team.Units.Take(2).Intersect(hits).Count();
            foreach(string key in shared){
                int level=Math.Min(6,Math.Min(target[key],active[key]));
                score+=level==1?2:1+1.5*level;
                if(active[key]>=2&&target[key]>=active[key])score+=.5;
                // Five or more of a trait (often including a crest) outweighs one
                // transitional unit. Preserve the investment when breaking a tie.
                if(active[key]>=5&&target[key]>=active[key])score+=6;
                if(active[key]>=5&&target[key]<=active[key]-2)score-=5;
            }
            var row=new Lineup{Team=team,Matches=hits,Traits=shared,Score=score};
            if(fit!=null)fit.Apply(row,target);
            rows.Add(row);
        }
        return rows.OrderByDescending(x=>x.Score).ThenByDescending(x=>x.Matches.Length)
            .ThenByDescending(x=>x.Team.Top4).ThenBy(x=>x.Team.Id,StringComparer.Ordinal).ToList();
    }
}

public sealed class LineupChoice {
    public Team Goal,Other;
    public string Why="";
    public bool Held;
}

// Only a newly captured frame casts a vote. Repainting or editing gold cannot advance a switch.
public sealed class LineupHistory {
    string current="",pending="",version="";
    int stage;
    long lastEvidence;
    LineupChoice shown;
    public void Clear(){current=pending=version="";stage=0;lastEvidence=0;shown=null;}
    public LineupChoice Choose(Snapshot d,List<Lineup> ranked,Team pinned,string round,bool newFrame,long now,string hold="",bool rosterVote=false,bool draft=false){
        string key=d.Set+"/"+d.CN+"/"+d.Patch;
        int nextStage=round.Length>0?round[0]-'0':0;
        if(version!=key||nextStage==1&&stage>=2)Clear();
        version=key;if(nextStage>0)stage=nextStage;
        if(pinned!=null){
            current=pending="";shown=null;
            return Choice(ranked,pinned,"跟踪榜单选中阵容"+(hold==""?"":" · "+hold),hold!="");
        }
        var old=d.Teams.FirstOrDefault(t=>t.Id==current);
        if(hold!=""){
            if(old!=null&&now-lastEvidence>(draft?105000:30000)){current=pending="";old=null;}
            // The first newly seen hero can count toward the same two-frame
            // switch. An occlusion or repaint must never confirm a pivot.
            if(newFrame)pending=rosterVote&&old!=null&&ranked.Count>0?ranked[0].Team.Id:"";
            return shown=old==null?new LineupChoice{Why=hold+"，等待完整棋盘。",Held=true}:
                Choice(ranked,old,hold+"，保留上次方向。",true);
        }
        if(!newFrame&&shown!=null&&old!=null)return shown;
        if(old==null){current=pending="";shown=null;}
        var leader=ranked.FirstOrDefault();
        if(leader==null){
            pending="";
            if(old!=null&&now-lastEvidence<=30000)
                return shown=Choice(ranked,old,"暂时没读清场上和羁绊，保留上次方向",true);
            current="";shown=null;
            return new LineupChoice{Why="等待场上棋子或已激活羁绊。可校准左侧羁绊栏，或在左边补充名称。"};
        }
        if(old!=null&&leader.Team.Id!=current){
            var previous=ranked.FirstOrDefault(x=>x.Team.Id==current);
            if(previous!=null&&leader.Score-previous.Score<2.5){
                pending="";lastEvidence=now;
                return shown=Choice(ranked,old,previous.Reason()+"  ·  匹配接近，保持方向",false);
            }
            if(pending!=leader.Team.Id||!newFrame){
                if(newFrame)pending=leader.Team.Id;
                if(now-lastEvidence<=30000)
                    return shown=Choice(ranked,old,"场上或羁绊有变化，等下一次识别确认",true);
                return shown=new LineupChoice{Why="场上信息波动，等连续两次识别确认方向。",Held=true};
            }
        }
        current=leader.Team.Id;pending="";lastEvidence=now;
        return shown=Choice(ranked,leader.Team,leader.Reason(),false);
    }
    static LineupChoice Choice(List<Lineup> ranked,Team team,string why,bool held){
        var alt=held?null:ranked.FirstOrDefault(x=>x.Team.Id!=team.Id);
        return new LineupChoice{Goal=team,Other=alt==null?null:alt.Team,Why=why,Held=held};
    }
}
