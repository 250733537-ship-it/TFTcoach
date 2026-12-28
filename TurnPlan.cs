using System;
using System.Collections.Generic;
using System.Linq;

// The game screen doesn't expose discounts or unusual XP rules. Budgets
// describe a single ordinary turn, with the cost of buying the target reserved.
internal static class TurnPlan {
    internal static Entry Pair(Readout r,List<Entry> want,int cap){
        var field=r.ConfirmedField();
        if(field==null||!r.BenchCount.HasValue||!r.Locations.Where(p=>p.Reserve&&p.Name!="").Select(p=>p.Name).SequenceEqual(r.Bench))return null;
        return want.Where(h=>h.Cost>0&&h.Cost<=cap&&r.FieldRank(h.Name)<3)
            .Where(h=>r.Locations.Count(p=>p.Name==h.Name&&p.Stars==1&&p.FromDetector)==2)
            .OrderByDescending(h=>r.Board.Contains(h.Name)).ThenByDescending(h=>h.Cost).FirstOrDefault();
    }
    static string Search(LiveAdvice a,int gold,int floor,Entry pick,bool pair){
        int price=pick.Cost;
        a.Reserve=Math.Min(gold,floor);
        a.Rolls=Math.Min(5,Math.Max(0,gold-a.Reserve-price)/2);
        a.Budget=gold<price?"先存钱，还差 "+(price-gold)+" 金买"+pick.Name:
            a.Rolls==0?"先存钱，留 "+price+" 金买"+pick.Name+"，暂不刷新":
            "最多刷 "+a.Rolls+" 次，留 "+price+" 金买"+pick.Name+"，找到就停";
        if(gold<price)return "还差 "+(price-gold)+" 金才能买"+pick.Name+"，先存钱。";
        if(a.Rolls==0)return "暂不付费刷新，留 "+price+" 金买"+pick.Name+"。";
        int left=gold-2*a.Rolls-price;
        return "预留 "+price+" 金买"+pick.Name+"，最多刷 "+a.Rolls+" 次，"+(pair?"补到第三张":"找到目标")+"就停。刷满再买余 "+left+" 金。";
    }
    static void Save(LiveAdvice a,string plan){
        a.EconomyMove="存钱";a.Plan=plan;
    }
    internal static void Build(Team t,Readout r,LiveAdvice a,Entry carry,Entry tank,Entry pick,Entry pair,int target,int level,int cap,int holes){
        bool low=r.Hp<=30,reroll=(t.Plan??"").Contains("追三星")&&r.FieldRank(carry.Name)<3;
        bool complete=holes==0&&pair==null&&!reroll;
        string aim=pick.Cost<=cap?"留"+pick.Name:"先用现有前排过渡";
        if(level==0){a.EconomyMove="核对等级";a.Plan="等级未知，"+aim+"。先不付费刷新，核对等级再定预算。";return;}
        if(!r.Gold.HasValue){
            a.EconomyMove=low?"稳血":"核对金币";
            a.Plan="金币未读清，"+(low?"先用场上装备稳血。":level<target?"攒钱升 "+(level+1)+" 级，":"")+aim+"。核对余额后再花钱。";return;
        }
        int gold=r.Gold.Value;
        if(low){
            string front=r.Board.Contains(tank.Name)?tank.Name:"前排";
            if(complete||pick.Cost>cap){a.EconomyMove="先稳血";a.Plan="生命 "+r.Hp+"，先检查"+front+"能否补防装稳血。核对可升级的对子，别硬搜高费牌。";return;}
            string search=Search(a,gold,0,pick,pair!=null);
            a.EconomyMove=a.Rolls>0?"小搜稳血":"留钱稳血";
            a.Budget="稳血 · "+a.Budget;
            a.Plan="生命 "+r.Hp+"，先补"+front+"的质量稳血，暂缓升级。"+search;return;
        }
        if(level<target){
            a.Budget="攒钱升 "+(level+1)+" 级，"+(reroll?"到 "+target+" 级再搜"+carry.Name:aim+"，暂不刷新");
            string later=reroll?"到 "+target+" 级再集中找"+carry.Name+"。":"目标 "+target+" 级，"+aim+"。";
            int cost=r.Xp.HasValue&&r.Xp>=0&&r.NextXp>r.Xp?4*((r.NextXp.Value-r.Xp.Value+3)/4):0;
            if(cost==0){Save(a,"经验未读清，先攒钱升 "+(level+1)+" 级，暂不付费刷新。"+later);return;}
            int left=gold-cost,reserve=level<7?30:20;
            a.Budget="先存钱，升 "+(level+1)+" 级约需 "+cost+" 金"+(left<0?"，还差 "+(-left)+" 金":"，等自然经验");
            string math="按常规升 "+(level+1)+" 级约 "+cost+" 金";
            if(left<0){Save(a,math+"，还差 "+(-left)+" 金。"+later+"暂不付费刷新。");return;}
            if(left>=50||level>=7&&left>=reserve||r.BoardCount==level&&left>=reserve&&a.CanField){
                a.UpgradeCost=cost;
                a.EconomyMove="升 "+(level+1)+" 级";a.Plan=math+"，升后余 "+left+" 金。";
                if(level>=7&&pick.Cost<=4&&(holes>0||pair!=null))
                    a.Plan+=Search(a,left,reserve,pick,pair!=null);
                else {a.Plan+="先补场上人数，暂不付费刷新。";a.Budget="先补空位，暂不刷新";}
                a.Budget="约 "+cost+" 金升 "+(level+1)+" 级，"+a.Budget;
            }else Save(a,math+"，现在升只剩 "+left+" 金。先吃利息等自然经验。"+later);
            return;
        }
        if(complete||pick.Cost>cap){
            Save(a,complete?"目标成员已持有，先看"+carry.Name+"和"+tank.Name+"能否升星，暂不盲刷。":"先攒钱升人口，当前等级不硬搜"+pick.Name+"。");return;
        }
        int floor=reroll?50:20;
        string action=Search(a,gold,floor,pick,pair!=null);
        a.EconomyMove=a.Rolls==0?"存钱":reroll?"慢搜":"小搜";
        a.Plan=(gold<floor?"先存到 "+floor+" 金。":reroll?"追星阵容，守 50 金，用多余金币搜牌。":"已到目标等级，留 20 金周转。")+action;
    }
}
