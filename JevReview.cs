using System;
using System.Linq;
using System.Collections.Generic;

// A second opinion on a frozen observation. Never feeds the live tracker.
internal static class JevReview {
    static string Short(string text,int width){
        string s=(text??"").Replace("\n"," ").Trim();
        if(s.Length<=width)return s;
        int end=s.LastIndexOf('。',width-1);
        return end>=8?s.Substring(0,end+1):s.Substring(0,width-1)+"…";
    }
    static string State(Readout r,LiveAdvice plan){
        var units=r.Board.GroupBy(n=>n).OrderBy(g=>g.Key,StringComparer.Ordinal)
            .Select(g=>g.Key+(g.Count()>1?"×"+g.Count():""));
        var useful=plan.Goal==null?new string[0]:r.Bench.Where(plan.Goal.Units.Contains).OrderBy(n=>n,StringComparer.Ordinal).ToArray();
        string stars=String.Join("、",r.Locations.Where(p=>!p.Reserve&&p.Stars>=2&&r.BoardCount.HasValue&&r.Board.Contains(p.Name))
            .Select(p=>p.Name+p.Stars+"星").OrderBy(x=>x,StringComparer.Ordinal));
        string info=(r.Stage==""?"":r.Stage+" ")+(r.Level.HasValue?r.Level+"级 ":"")+
            (r.NextXp>r.Xp?"经验"+r.Xp+"/"+r.NextXp+" ":"")+(r.Gold.HasValue?r.Gold+"金 ":"")+
            (r.Hp.HasValue?r.Hp+"血 ":"");
        return info+(plan.Goal==null?"未定阵":"目标"+plan.Goal.Name+" "+plan.Goal.Plan)+
            (r.Board.Length==0?"":"。场上"+String.Join("、",units))+(stars==""?"":"。已确认"+stars)+
            (r.BoardCount>r.Board.Length?"，另有未认出棋子":"")+(plan.TraitText==""?"":"。激活"+plan.TraitText)+
            (useful.Length==0?"":"。备战席目标牌"+String.Join("、",useful))+
            (r.Items.Length==0?"":"。装备栏"+String.Join("、",r.Items.OrderBy(x=>x,StringComparer.Ordinal)))+
            (r.Chosen.Length==0?"":"。已选海克斯"+String.Join("、",r.Chosen))+
            (plan.Match==null||plan.Match.GearFit==""?"":"。出装契合"+plan.Match.GearFit)+
            (r.PrepStage==""?"":"。参考"+r.PrepStage+"备战");
    }
    internal static JevQuery Turn(Readout r,LiveAdvice plan){
        if(r==null||r.Partial||r.Verifying||r.Draft||plan==null||!plan.CanAsk||plan.EconomyMove==""||plan.Action=="")
            throw new InvalidOperationException("等待明确的备战操作");
        // The rules engine alone computes costs. Jev can sequence actions
        // but cannot create a new price, target, purchase or roll count.
        var names=new List<string>{plan.EconomyMove,plan.CanField?"核对上场人选":"留牌与保羁绊"};
        var steps=new List<string>{Short(plan.Plan,82),Short(plan.Action,59)};
        if(plan.GearMove!=""){names.Add(plan.GearReady?"分配装备":"保留散件");steps.Add(Short(plan.GearMove,62));}
        int first=(int)plan.Priority;
        bool urgent=r.Hp<=30;
        return new JevQuery{Kind="本轮",Context=State(r,plan),Names=names.ToArray(),Details=steps.ToArray(),
            Instructions="从已列出的可执行步骤中选最先做的一件。低血量优先即时战力，经济安全时按目标节奏升级或搜牌。",
            Preferred=first,LiveEvidence=steps[first],Eligible=Enumerable.Range(0,names.Count)
                .Select(i=>i==first||first==0&&(!urgent||i==1&&plan.CanField||i==2&&plan.GearReady)).ToArray()};
    }
    internal static JevQuery Draft(Readout r,LiveAdvice plan){
        if(r==null||!r.Draft||plan==null||plan.Choices.Count!=3||r.Augments.Any(String.IsNullOrEmpty)||
           r.Augments.Distinct().Count()!=3||plan.Choices[0].Uncertain||plan.Choices.Select(p=>p.Slot).Distinct().Count()!=3||
           plan.Choices.Any(p=>p.Slot<0||p.Slot>2||r.Augments[p.Slot]!=p.Card.Name))
            throw new InvalidOperationException("海克斯未读全，请核对选项");
        var choices=plan.Choices.OrderBy(q=>q.Slot).ToArray();
        var lead=plan.Choices[0];
        var details=choices.Select(c=>Short(c.Card.Text,55)+" "+Short(c.Reason,48)).ToArray();
        return new JevQuery{Kind="三选一",Context=State(r,plan),Preferred=lead.Slot,
            Instructions="比较三项强化符文对当前棋盘、装备、经济和目标阵容的适配性，选现在最有用的一项。",
            Names=choices.Select(c=>c.Title).ToArray(),Details=details,LiveEvidence=Short(lead.Reason,48),
            Eligible=choices.Select(c=>!c.Uncertain&&lead.Score-c.Score<=10).ToArray()};
    }
    internal static JevQuery Board(Snapshot db,Readout r,bool compact=false){
        if(r==null||r.Partial)throw new InvalidOperationException("请选择棋盘无遮挡的备战画面，或直接填写场上名单");
        var units=r.Board.Distinct().OrderBy(x=>x,StringComparer.Ordinal).ToArray();
        var active=TraitRules.For(db).Active(db,r);
        if(units.Length<2&&active.Count==0)
            throw new InvalidOperationException("请提供至少两名不同的场上英雄或一条已激活羁绊");
        var rows=Lineup.Rank(db,units,active,r).Take(3).ToArray();
        if(rows.Length<2)throw new InvalidOperationException("当前资料中不足两套相近阵容，请核对名单和版本");
        return new JevQuery{
            Context="场上英雄 "+String.Join("、",units)+"。已激活羁绊 "+TraitRules.Show(active)+
                (r.Chosen.Length==0?"":"。已选海克斯 "+String.Join("、",r.Chosen))+(r.Items.Length==0?"":"。装备栏 "+String.Join("、",r.Items)),
            Instructions="以场上英雄和羁绊为主，结合已选海克斯和装备，哪组阵容最契合？",
            Names=rows.Select(x=>x.Team.Name).ToArray(),
            LiveEvidence="重合 "+rows[0].Matches.Length+" 人、"+rows[0].Traits.Length+" 条羁绊",
            Details=rows.Select(x=>compact?("重合 "+x.Matches.Length+" 人"+(x.Matches.Length==0?"":"  "+String.Join("、",x.Matches))+
                (x.Traits.Length==0?"":" · "+String.Join("、",x.Traits))):"命中 "+x.Matches.Length+" 名英雄，"+x.Reason()).ToArray(),
            Evidence="棋盘匹配首位  "+rows[0].Team.Name+"\n"+rows[0].Reason()
        };
    }
    internal static JevQuery Augments(Team team,IEnumerable<Augment> choices){
        if(team==null)throw new InvalidOperationException("请在阵容榜单选一套阵容再比较");
        var options=choices.Where(c=>c!=null).GroupBy(c=>c.Name).Select(g=>g.First()).Take(3).ToArray();
        if(options.Length<2)throw new InvalidOperationException("请至少选两项海克斯");
        return new JevQuery{
            Context="阵容 "+team.Name+"。成员 "+String.Join("、",team.Units)+"。羁绊 "+String.Join("、",team.Traits??new string[0])+"。"+team.Plan,
            Instructions="只按给出的阵容和强化符文效果比较适配性，哪项效果与这套阵容更契合？",
            Names=options.Select(c=>c.Name).ToArray(),
            Details=options.Select(c=>String.Concat((c.Text??"").Take(95))).ToArray()
        };
    }
}
