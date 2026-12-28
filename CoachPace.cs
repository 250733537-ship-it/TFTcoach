using System;
using System.Collections.Generic;
using System.Linq;

// Keep reading time independent of OCR and model response time. This holds
// presentation strings, never a bitmap, a queued frame or an inference result.
internal sealed class CoachPage {
    internal string Mode,Title,Reason,Stage,Picks,Key,Options="";
    internal Team Goal;
    internal int Priority=-1,Rolls,Upgrade;
    internal int? Gold,Level,Hp;
    internal string[] Steps,Matches;
    internal bool Playing { get {return Mode=="备战"||Mode=="跟踪";} }
    static string First(string s){
        return (s??"").Split('。','\n')[0].Trim();
    }
    static string Explain(LiveAdvice a,Readout r){
        var m=a.Match;
        if(m==null)return "已锁定榜单阵容，等待场上信息";
        var board=new List<string>();var extras=new List<string>();
        if(m.Matches.Length>0)board.Add("命中 "+m.Matches.Length+" 人");
        if(m.Traits.Length>0)board.Add("羁绊 "+string.Join("、",m.Traits.Take(2)));
        if(m.HexFit!="")extras.Add("海克斯 "+m.HexFit.Split('、')[0].Split('·')[0].Trim());
        else if(r.Chosen.Length>0)extras.Add("海克斯 暂无倾向");
        if(m.GearFit!="")extras.Add("装备 "+m.GearFit.Split('、')[0]);
        else if(r.Items.Length+r.Worn.Length>0)extras.Add("装备 暂未匹配");
        return string.Join("    /    ",board)+(extras.Count==0?"":"\n"+string.Join("   ·   ",extras));
    }
    internal static CoachPage From(Readout r,LiveAdvice a,bool pinned){
        var p=new CoachPage{Stage=r.Stage,Level=r.Level,Gold=r.Gold,Hp=r.Hp,Picks=string.Join(",",r.Chosen),
            Goal=a.Goal,Matches=a.Match==null?new string[0]:a.Match.Matches,Rolls=a.Rolls,Upgrade=a.UpgradeCost};
        p.Title=a.Goal==null?"等待场上信息":a.Goal.Name;
        if(r.Draft){
            p.Mode="三选一";p.Options=string.Join("|",r.Augments);p.Reason=AugmentGuide.Summary(a.Choices);
        }else if(r.InCombat){
            p.Mode="战斗中";p.Reason="沿用最近的阵容方向，回到备战后再更新操作。";
            p.Steps=new[]{"暂停刷新预算，等战斗结束后再决定。","观察前排能否扛住，主力有没有被切。","留意主力是否缺续航或破甲。"};
        }else if(r.Obscured||r.Verifying||a.Held){
            p.Mode="核对中";p.Reason="棋盘还不稳定，等下一次识别再给操作建议。";
            p.Steps=new[]{"暂停花钱建议，避免沿用过期预算。","回到自己的备战棋盘，露出血条和羁绊。","已选海克斯会保留到停止采集。"};
        }else if(a.Goal==null){
            p.Mode="待识别";p.Reason="有场上棋子或激活羁绊后，结合已选海克斯和装备推荐阵容。";
            p.Steps=new[]{First(a.Economy),"读不到棋子时，可在左侧修正场上名单。","装备栏和已穿戴装备都会参与匹配。"};
        }else{
            p.Mode=pinned?"跟踪":"备战";p.Priority=(int)a.Priority;
            p.Reason=Explain(a,r);
            string action=First(a.Action);
            if(action.Contains("缺谁留谁")){
                string missing=a.Action.Split('。').Skip(1).FirstOrDefault();
                if(!String.IsNullOrEmpty(missing))action="核对场上缺口，可留 "+missing;
            }
            string gear=First(a.GearMove==""?a.Equip:a.GearMove);
            if(gear.StartsWith("目标  "))gear="参考出装 · "+gear.Substring(4);
            p.Steps=new[]{a.Budget!=""?a.Budget:First(a.Plan),action,gear};
        }
        p.Key=String.Join("|",new[]{p.Mode,a.Goal==null?"":a.Goal.Id,p.Title,p.Picks,p.Options,p.Reason,p.Priority.ToString(),
            string.Join(",",p.Matches),string.Join("|",p.Steps??new string[0])});
        return p;
    }
}

internal sealed class CoachPace {
    internal CoachPage Shown;
    internal int Milliseconds=5000;
    internal bool Checking;
    long started,unclear=-1;
    internal void Clear(){Shown=null;Checking=false;unclear=-1;}
    internal CoachPage Update(CoachPage next,long now,bool force){
        Checking=false;
        var old=Shown;
        if(!force&&next.Mode=="核对中"&&old!=null&&old.Playing&&old.Picks==next.Picks&&old.Goal==next.Goal){
            if(unclear<0)unclear=now;
            if(now-unclear<3000){Checking=true;return old;}
        }else unclear=-1;
        bool critical=force||old==null||old.Mode!=next.Mode||old.Goal!=next.Goal||old.Picks!=next.Picks||
            old.Options!=next.Options||next.Stage!=""&&old.Stage!=next.Stage||
            old.Level!=next.Level&&next.Level.HasValue||old.Hp>30&&next.Hp<=30||
            (old.Upgrade>0||old.Rolls>0)&&(next.Rolls<old.Rolls||next.Upgrade!=old.Upgrade||!next.Gold.HasValue||!next.Level.HasValue);
        if(critical||old.Key!=next.Key&&now-started>=Milliseconds){
            Shown=next;started=now;
        }
        return Shown;
    }
}
