using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

public static class Tactics {
    static string Role(Entry h){return h==null?"":h.Role??"";}
    static bool Tank(Entry h){return Role(h).Contains("坦克");}
    static int Target(Team team){
        int n;
        return int.TryParse(Regex.Match(team.Plan??"",@"\d+").Value,out n)?n:team.Units.Length;
    }
    static string Transition(Snapshot d,Team team,Readout r,List<Entry> want,Entry carry,Entry tank,Entry pickup,Entry confirmedPair,int cap){
        var bench=want.FirstOrDefault(h=>r.Bench.Contains(h.Name)&&!r.Board.Contains(h.Name));
        var open=r.Level.HasValue&&r.BoardCount.HasValue&&r.BoardCount<r.Level;
        bool partial=r.BoardCount>r.Board.Distinct().Count()||r.BenchCount>r.Bench.Length;
        string action="";
        if(bench!=null){
            if(open)action="先确认空位，能上就把备战席的"+bench.Name+"上场。";
            else {
                var rules=TraitRules.For(d);
                var before=rules.Inferred(d,r.Board);
                string replace=r.Board.Except(team.Units).OrderBy(r.FieldRank).ThenBy(n=>n,StringComparer.Ordinal).FirstOrDefault(n=>{
                    if(partial||r.FieldRank(n)>=3)return false;
                    var after=rules.Inferred(d,r.Board.Where(x=>x!=n).Concat(new[]{bench.Name}));
                    return before.All(x=>after.ContainsKey(x.Key)&&after[x.Key]>=x.Value);
                });
                action=replace!=null?"试换 "+replace+" → "+bench.Name+"，核对转职和星级，掉关键羁绊就撤回。":
                  "备战席的"+bench.Name+"先留，升人口时优先上，别拆现有羁绊。";
            }
        }else if(open)action="场上只数到 "+r.BoardCount+" 个，先核对漏识别和空位，优先补现有备战牌。";
        else if(confirmedPair!=null)action="留住"+confirmedPair.Name+"的两张一星牌，先补第三张升二星。";
        else if(r.Board.Contains(carry.Name)&&r.Board.Contains(tank.Name)){
            var pair=want.FirstOrDefault(h=>r.Board.Contains(h.Name)&&r.Bench.Contains(h.Name)&&r.FieldRank(h.Name)<3);
            if(pair!=null)action="场上和备战席都有"+pair.Name+"，先核对是否差一张升星。";
            else if(want.All(h=>r.Board.Contains(h.Name)))action="目标成员已齐，先查"+carry.Name+"和"+tank.Name+"的星级，再决定是否搜牌。";
        }
        if(action==""){
            var holes=want.Where(h=>h.Cost<=cap&&!r.Board.Contains(h.Name)&&!r.Bench.Contains(h.Name)).OrderBy(h=>h==pickup?0:1).Take(2).ToArray();
            if(pickup.Cost>cap&&holes.Length==0){
                var mid=team.Layout==null?null:team.Layout.Middle;
                var bridge=mid==null?null:mid.Pieces.Where(s=>!s.Extra&&!r.Board.Contains(s.Name))
                    .Select(s=>Formations.Hero(d,s.Name)).FirstOrDefault(h=>h!=null&&h.Cost<=3);
                action=bridge!=null?"过渡可留"+bridge.Name+"，升人口后补上。":"先保留现有两星过渡牌。";
                action+="不用在低等级硬搜"+pickup.Name+"。";
            }else action=holes.Length==0?"先核对场上主力星级。":(partial?"核对未识别格后，缺谁留谁。":"优先留 ")+string.Join("、",holes.Select(h=>h.Name+"（"+h.Cost+"费）"))+"。";
        }
        if(confirmedPair!=null&&(bench!=null||open))action+="保留"+confirmedPair.Name+"的两张一星牌，再找第三张。";
        var main=TraitRules.Target(team).OrderByDescending(p=>p.Value).FirstOrDefault();
        int now;
        if(main.Value>=4&&r.TraitPanel.TryGetValue(main.Key,out now)&&now<main.Value)
            action+="保住 "+now+" "+main.Key+"，目标 "+main.Value+"。";
        return action;
    }
    static string Position(Team team,Readout r,Entry carry,Entry tank){
        var guide=team.Layout;
        var sample=guide==null?null:r.Level<=5&&guide.Early!=null?guide.Early:r.Level<=7&&guide.Middle!=null?guide.Middle:guide.Final;
        var spots=sample==null?new Spot[0]:sample.Pieces.Where(x=>!x.Estimated&&!x.Extra&&r.Board.Contains(x.Name)).ToArray();
        var lead=spots.FirstOrDefault(s=>s.Name==carry.Name)??spots.OrderByDescending(s=>s.Row).FirstOrDefault();
        var guard=spots.FirstOrDefault(s=>s.Name==tank.Name)??spots.OrderBy(s=>s.Row).FirstOrDefault();
        if(lead!=null&&guard!=null&&guard!=lead&&guard.Row<lead.Row){
            Func<Spot,string> point=s=>s.Name+"放第 "+(s.Row+1)+" 排左起第 "+(s.Col+1)+" 格";
            return sample.Level+" 级站位参考，从敌方一侧数排。"+point(guard)+"，"+point(lead)+"。对手切后排就整组换边。";
        }
        return (carry.Range>=3?"让"+tank.Name+"前排接伤害，"+carry.Name+"后排避开对面突进位。":
            "让"+tank.Name+"先接火，"+carry.Name+"错开一格从侧面进场。")+"站位按成型阵容参考。";
    }
    public static void Build(Snapshot d,Team t,Readout r,LiveAdvice a){
        if(t==null||r.Partial||a.Held)return;
        var want=t.Units.Distinct().Select(n=>Formations.Hero(d,n)).Where(h=>h!=null&&h.Cost>0).ToList();
        if(want.Count==0)return;
        var carry=want.FirstOrDefault(h=>!Tank(h)&&t.Items.ContainsKey(h.Name))??want[0];
        var tank=want.FirstOrDefault(h=>Tank(h)&&t.Items.ContainsKey(h.Name))??want.FirstOrDefault(Tank)??want.Last();
        bool reroll=(t.Plan??"").Contains("追三星"),urgent=r.Hp<=30;
        int target=Target(t),level=r.Level??0;
        int cap=level==0||level>=8?5:level>=6?4:3;
        var missing=want.Where(h=>!r.Board.Contains(h.Name)&&!r.Bench.Contains(h.Name)).ToList();
        var pickup=missing.FirstOrDefault(h=>h.Cost<=cap)??missing.OrderBy(h=>h.Cost).FirstOrDefault()??carry;
        if(reroll&&level>=target&&r.FieldRank(carry.Name)<3)pickup=carry;
        var pair=TurnPlan.Pair(r,want,cap);
        if(pair!=null)pickup=pair;
        a.CanField=want.Any(h=>!r.Board.Contains(h.Name)&&r.Bench.Contains(h.Name));
        a.Action=Transition(d,t,r,want,carry,tank,pickup,pair,cap);
        a.Position=Position(t,r,carry,tank);
        TurnPlan.Build(t,r,a,carry,tank,pickup,pair,target,level,cap,missing.Count);
        EquipmentPlanner.Build(d,t,r,a,carry,tank);
        if(a.CanField&&r.BoardCount<r.Level)a.Priority=LiveAdvice.Step.Field;
        else if(urgent&&a.GearReady)a.Priority=LiveAdvice.Step.Gear;
    }
}
