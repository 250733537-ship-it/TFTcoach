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
    static string StopAt(int gold,int floor,int cost,string pick){
        int reserve=Math.Min(gold,Math.Max(0,floor));
        int rolls=Math.Max(0,(gold-reserve-cost)/2);
        if(gold<cost)return "现钱不够买"+pick+"，先攒到 "+cost+" 金。";
        if(rolls==0)return "这轮不付费刷新，预留 "+cost+" 金买"+pick+"。";
        return "先留 "+cost+" 金买"+pick+"，最多刷 "+Math.Min(rolls,5)+" 次，找到就停，"+(floor>0?"守 "+reserve+" 金。":"没中再看血量。");
    }
    static string Transition(Snapshot d,Team team,Readout r,List<Entry> want,Entry carry,Entry tank,Entry pickup){
        var bench=want.FirstOrDefault(h=>r.Bench.Contains(h.Name)&&!r.Board.Contains(h.Name));
        var open=r.Level.HasValue&&r.BoardCount.HasValue&&r.BoardCount<r.Level;
        bool partial=r.BoardCount>r.Board.Distinct().Count()||r.BenchCount>r.Bench.Length;
        string action="";
        if(bench!=null){
            if(open)action="先确认空位，能上就把备战席的"+bench.Name+"上场。";
            else {
                var rules=TraitRules.For(d);
                var before=rules.Inferred(d,r.Board);
                string replace=r.Board.Except(team.Units).FirstOrDefault(n=>{
                    var after=rules.Inferred(d,r.Board.Where(x=>x!=n).Concat(new[]{bench.Name}));
                    return before.All(x=>after.ContainsKey(x.Key)&&after[x.Key]>=x.Value);
                });
                action=replace!=null?"试换 "+replace+" → "+bench.Name+"，核对转职和星级，掉关键羁绊就撤回。":
                  "备战席的"+bench.Name+"先留，升人口时优先上，别拆现有羁绊。";
            }
        }else if(open)action="场上只数到 "+r.BoardCount+" 个，先核对漏识别和空位，再考虑补"+pickup.Name+"。";
        else if(r.Board.Contains(carry.Name)&&r.Board.Contains(tank.Name)){
            var pair=want.FirstOrDefault(h=>r.Board.Contains(h.Name)&&r.Bench.Contains(h.Name));
            if(pair!=null)action="场上和备战席都有"+pair.Name+"，先核对是否差一张升星。";
            else if(want.All(h=>r.Board.Contains(h.Name)))action="目标成员已齐，先查"+carry.Name+"和"+tank.Name+"的星级，再决定是否搜牌。";
        }
        if(action==""){
            var holes=want.Where(h=>!r.Board.Contains(h.Name)&&!r.Bench.Contains(h.Name)).OrderBy(h=>h==pickup?0:1).Take(2).ToArray();
            if(r.Level<=5&&pickup.Cost>3){
                var mid=team.Layout==null?null:team.Layout.Middle;
                var bridge=mid==null?null:mid.Pieces.Where(s=>!s.Extra&&!r.Board.Contains(s.Name))
                    .Select(s=>Formations.Hero(d,s.Name)).FirstOrDefault(h=>h!=null&&h.Cost<=3);
                action=bridge!=null?"过渡可留"+bridge.Name+"，升人口后补上。":"先保留现有两星过渡牌。";
                action+="不用在低等级硬搜"+pickup.Name+"。";
            }else action=holes.Length==0?"先核对场上主力星级。":(partial?"核对未识别格后，缺谁留谁。":"优先留 ")+string.Join("、",holes.Select(h=>h.Name+"（"+h.Cost+"费）"))+"。";
        }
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
        if(reroll&&level>=target)pickup=carry;
        a.Action=Transition(d,t,r,want,carry,tank,pickup);
        a.Position=Position(t,r,carry,tank);
        string aim=pickup.Name;
        string stop=r.Gold.HasValue?StopAt(r.Gold.Value,urgent?0:reroll?50:level>=target?20:30,pickup.Cost,aim):
            "金币没读清，先看"+aim+"和"+tank.Name+"的升星机会，别盲刷。";
        if(level==0)a.Plan="先核对等级。"+(reroll?"到 "+target+" 级再集中搜"+carry.Name+"。":"等级合适时再集中找"+aim+"，保留过渡前排。");
        else if(urgent)a.Plan="血量告急，先找能立刻升星的"+(r.Board.Contains(tank.Name)?tank.Name:"前排")+"稳血。"+stop;
        else if(level<target){
            int cost=r.Xp.HasValue&&r.NextXp>r.Xp?4*((r.NextXp.Value-r.Xp.Value+3)/4):0;
            string when=reroll?"到 "+target+" 级停手追"+carry.Name+"。":"目标 "+target+" 级，先补"+aim+"。";
            if(cost>0&&r.Gold.HasValue){
                int left=r.Gold.Value-cost;
                int reserve=level<7?30:20;
                string math="按常规 4 金买 4 经验，升 "+(level+1)+" 约 "+cost+" 金";
                if(left<0)a.Plan=math+"，还差 "+(-left)+" 金。先留"+aim+"，不付费刷新。";
                else if((left>=50||level>=7&&left>=reserve||r.BoardCount==level&&left>=reserve&&r.Bench.Except(r.Board).Intersect(t.Units).Any())){
                    a.Plan=math+"，升后余 "+left+" 金。"+(level>=7&&pickup.Cost<=4&&missing.Count>0?
                        StopAt(left,reserve,pickup.Cost,aim):"先补人口，暂不付费刷新。");
                }else a.Plan=math+"，现在升只剩 "+left+" 金。能稳住就等自然经验，连败再提前升。";
            }else a.Plan="先攒钱升 "+(level+1)+"，暂不付费刷。"+when;
        }else if(reroll)a.Plan="已到搜牌等级，先查"+carry.Name+"离三星差几张。"+stop+"主力三星后再补人口。";
        else a.Plan=(missing.Count==0?"先看核心是否已达目标星级，达标就存钱。仍缺升级时，":"已到目标等级。")+stop;
        var holder=r.Board.Select(n=>Formations.Hero(d,n)).Where(h=>h!=null&&!Tank(h)&&
            Role(h).Contains("魔法")==Role(carry).Contains("魔法")&&(h.Range>=3)==(carry.Range>=3)).OrderByDescending(h=>h.Cost).FirstOrDefault();
        List<string> goals;
        if(t.Items.TryGetValue(carry.Name,out goals)&&goals.Count>0){
            var item=goals.FirstOrDefault(v=>!r.Worn.Contains(v)&&!v.Contains("纹章"))??goals[0];
            var gear=d.Gear.FirstOrDefault(g=>g.Name==item);
            var parts=gear==null?new string[0]:(gear.Info??"").Split(new[]{" + "},StringSplitOptions.RemoveEmptyEntries);
            string suggest="";
            if(!r.Board.Contains(carry.Name)&&holder!=null)
                suggest="若"+carry.Name+"还没来，"+holder.Name+"可先带"+item+"，有拆卸器或能安全替换时再转。";
            else if(r.Board.Contains(carry.Name))suggest=carry.Name+"优先核对"+item+"。";
            if(parts.Length==2&&!r.Items.Contains(item)){
                var need=parts.ToList();foreach(var x in r.Items)need.Remove(x);
                if(need.Count==1)suggest+="选秀留"+need[0]+"合"+item+"。";
                else if(need.Count==2&&r.Items.Length==0)suggest+=item+"配方为"+string.Join(" + ",parts)+"。";
            }
            if(suggest!="")a.Equip=suggest+(a.Equip.Contains("→")?" "+a.Equip:"");
        }
    }
}
