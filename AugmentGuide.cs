using System;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;

// The three-card screen hides the bench and shop. Keep the old preparation
// evidence separate from the current card titles and any fresh manual edits.
internal static class AugmentGuide {
    internal static Readout Context(Readout cards,Readout prep,double age){
        if(cards==null||!cards.Draft||prep==null||age<0||age>105||prep.Partial||prep.Draft||prep.Verifying)return cards;
        if(cards.Stage!=""&&prep.Stage!=""){
            int step=cards.Stage[0]-prep.Stage[0];
            if(step<0||step>1||step==0&&String.CompareOrdinal(cards.Stage,prep.Stage)<0)return cards;
        }
        var r=prep.Copy();r.PrepStage=prep.Stage==""?"最近":prep.Stage;
        r.Augments=(string[])cards.Augments.Clone();r.Chosen=cards.Chosen;r.Obscured=true;
        r.Stage=cards.Stage!=""?cards.Stage:prep.Stage;r.Hp=cards.Hp??prep.Hp;
        r.Gold=cards.Gold??prep.Gold;
        if(cards.Level.HasValue&&(cards.Level!=prep.Level||cards.Xp.HasValue)){r.Level=cards.Level;r.Xp=cards.Xp;r.NextXp=cards.NextXp;}
        if(cards.Board.Length>0){r.Board=cards.Board;r.BoardCount=cards.BoardCount;r.Locations=cards.Locations;}
        if(cards.Bench.Length>0){r.Bench=cards.Bench;r.BenchCount=cards.BenchCount;}
        if(cards.Items.Length>0)r.Items=cards.Items;
        if(cards.ManualTraits){r.TraitPanel=cards.TraitPanel;r.ManualTraits=true;}
        r.Shop=new string[0];r.ShopArt=null;r.BoardEvent="";
        return r;
    }
    static void Set(AugmentPick p,int score,string reason){
        p.Uncertain=false;p.Score=score;p.Reason=reason;
    }
    static string Payment(Readout r,int amount){
        if(!r.Gold.HasValue)return "可拿 "+amount+" 金。";
        int gold=r.Gold.Value,next=gold+amount;
        int delta=LiveAdvice.Interest(next)-LiveAdvice.Interest(gold);
        return "按 "+gold+" 金算，拿后 "+next+" 金"+(delta>0?"，不花钱可多 "+delta+" 档利息":"")+"。";
    }
    static int Value(string text,string pattern){
        int n;
        return int.TryParse(Regex.Match(text,pattern).Groups[1].Value,out n)&&n>0&&n<1000?n:0;
    }
    internal static void Apply(Snapshot d,Team team,Readout r,AugmentPick pick,Entry carry,Entry front){
        string name=pick.Card.Name,text=pick.Card.Text;
        bool low=r.Hp<=30,late=r.Level>=7||String.CompareOrdinal(r.Stage,"4-1")>=0;
        string main=carry==null?"主力":carry.Name,tank=front==null?"主坦":front.Name;
        bool reroll=team!=null&&(team.Plan??"").Contains("追三星");
        string[] goals=team==null?new string[0]:team.Units;
        // Use numbers from the current catalogue, including upgraded versions.
        int cash=Value(text,@"获得(\d+)金币");
        if(name=="远征"){
            int loss=Value(text,@"达到(\d+)金币");
            Set(pick,low||late?16:42,"每回合会失去备战席最右侧的棋子。"+(loss>0?"累计牺牲 "+loss+" 金才给奖励。":"")+"别把对子或核心放在最右格。");
        }
        if(name.StartsWith("蘑菇大礼包")){
            int count=Value(text,@"获得(\d+)个蘑菇");
            Set(pick,low?74:70,(count>0?"拿 "+count+" 个蘑菇，":"")+"可能给刷新、经验或生命。先看实际奖励，再安排搜牌和升级。");
        }
        if(name.StartsWith("弈子配送")){
            int cost=Value(text,@"个(\d+)费弈子");
            Set(pick,late&&cost<=2?41:72,text+(r.BenchCount>=7?"备战席紧，先核对空位。":"用来凑对子，别把下一批算进本轮战力。"));
        }
        if(name.StartsWith("暴击符文")&&cash>0)
            Set(pick,r.Gold.HasValue&&LiveAdvice.Interest(r.Gold.Value+cash)>LiveAdvice.Interest(r.Gold.Value)?77:62,
                Payment(r,cash)+"主要看这笔钱能否升利息档，急需战力时收益有限。");
        if(name=="版税")
            Set(pick,low&&!r.Bench.Any(goals.Contains)?74:89,"冠冕可多上一个人，每回合还给金币。"+
                (r.Bench.Except(r.Board).Any(goals.Contains)?"有空位优先上"+r.Bench.Except(r.Board).First(goals.Contains)+"。":"先确认手里有能上场的牌。"));
        if(name=="成吨的属性"||name=="成吨的属性！")
            Set(pick,low?93:73,"全队立即获得"+Regex.Match(text,@"\d+(?=生命值)").Value+"生命、双抗和双攻。"+(low?"当前 "+r.Hp+" 血，先稳住这轮。":"不用改站位，适合多人输出。"));
        if(name=="光明圣物")
            Set(pick,low?88:83,"五选一并给拆卸器。"+(low?"先找"+tank+"能立刻用的防装。":"优先补"+main+"缺的核心装，先检查已有装备。"));
        if(name=="腰带溢流"){
            var fit=team==null?null:team.Items.SelectMany(z=>z.Value.Select(n=>new{Unit=z.Key,Item=n}))
                .FirstOrDefault(x=>!r.Worn.Contains(x.Item)&&!r.Items.Contains(x.Item)&&d.Gear.Any(g=>g.Name==x.Item&&g.Info=="巨人腰带 + 巨人腰带"));
            Set(pick,fit==null?60:78,"给四条腰带。"+(fit==null?"先核对前排的装备空位，别占满主力装备格。":"两条可合"+fit.Item+"给"+fit.Unit+"，另两条留给前排。"));
        }
        if(name=="新纪元"||name=="新纪元+"){
            int xp=Value(text,@"获得(\d+)经验");
            bool next=r.NextXp.HasValue&&r.Xp.HasValue&&r.NextXp>r.Xp&&r.NextXp-r.Xp<=xp;
            Set(pick,reroll&&next?49:late?77:85,text+
                (next&&reroll?"会提前升级，停级追星时慎选。":"先用免费刷新找"+main+"，再考虑付费搜。"));
        }
        if(name.StartsWith("Drop "))
            Set(pick,low?46:69,"开战 12 秒后才有治疗和真实伤害。"+(low?"现在只有 "+r.Hp+" 血，若前排倒得快，优先即时增益。":"先确认"+tank+"能撑过这段时间。"));
        if(name.StartsWith("奇异二重奏"))
            Set(pick,r.Board.Length>=6&&r.Board.Length%2==0?71:54,"把友军分成独立的两人组才能获得增伤和减伤。站位拥挤或必须抱团时慎选。");
        if(name=="炽天使之拥"){
            string unit=team==null?null:team.Items.Where(x=>x.Value.Contains("大天使之杖")).Select(x=>x.Key).FirstOrDefault();
            Set(pick,unit!=null?84:carry!=null&&(carry.Role??"").Contains("魔法")?74:53,
                "拿到大天使之杖，"+(unit==null?"给能持续施法的法系棋子":"优先给"+unit)+"。法术加成达到 110% 才有额外回蓝。");
        }
        if(name=="团队建设"||name.StartsWith("英勇福袋")){
            string pair=goals.FirstOrDefault(n=>d.Heroes.Any(h=>h.Name==n&&h.Cost>0&&h.Cost<=3)&&
                r.Board.Concat(r.Bench).Count(s=>s==n)>=2);
            if(pair!=null)Set(pick,88,"看到至少两张"+pair+"，先核对星级。若差一张可用次级复制器，只能复制三费及以下。");
            if(cash>0)pick.Reason=Payment(r,cash)+pick.Reason;
        }
        if(name=="来个好伙计！"&&cash>0)pick.Reason=Payment(r,cash)+pick.Reason;
        if(name=="清晰头脑"&&r.Bench.Length>0)
            Set(pick,29,"备战席还有"+String.Join("、",r.Bench.Distinct().Take(2))+"。要清空备战席才有额外经验，想留牌时跳过。");
        if(name=="后期专家"&&r.Level>=9)Set(pick,20,"已到 9 级，先核对领取条件，别把未到账的奖励算进预算。");
        if((name=="银汤匙"||name=="升级咯！")&&r.Xp.HasValue&&r.NextXp>r.Xp){
            int bonus=Value(text,@"获得(\d+)经验值");
            int gap=r.NextXp.Value-r.Xp.Value;
            if(bonus>0)pick.Reason="立即给 "+bonus+" 经验，"+(gap<=bonus?"按当前经验会升级。":"距升级还差 "+(gap-bonus)+" 经验。")+pick.Reason;
        }
        if(name=="小小福袋"&&team!=null){
            var missing=team.Items.SelectMany(g=>g.Value.Select(n=>new{Unit=g.Key,Item=n}))
                .FirstOrDefault(x=>!r.Items.Contains(x.Item)&&!r.Worn.Contains(x.Item)&&d.Gear.Any(e=>e.Name==x.Item&&
                    (e.Info??"").Contains(" + ")&&e.Info.Split(new[]{" + "},StringSplitOptions.None).Any(r.Items.Contains)));
            if(missing!=null)pick.Reason="给 2 件随机散件。已有部分配方，可补"+missing.Unit+"的"+missing.Item+"，缺件不保证拿到。";
        }
        if(name=="纵深"&&team!=null){
            var active=TraitRules.For(d).Active(d,r);
            var top=active.Where(x=>TraitRules.Target(team).ContainsKey(x.Key)).OrderByDescending(x=>x.Value).FirstOrDefault();
            if(top.Value>=3)pick.Reason="已激活 "+top.Value+" "+top.Key+"，优先保留同羁绊单位，让更多上场棋子吃到双攻和双抗。";
        }
        if(name=="应急护甲"&&r.Worn.Length>0)
            pick.Reason="已读到 "+r.Worn.Length+" 个穿戴图标。只有完全没穿装备的单位能吃双抗，先核对前排。";
        if(name=="投资策略"&&r.Gold.HasValue)
            pick.Reason="若保持 "+r.Gold+" 金，常规利息约 "+LiveAdvice.Interest(r.Gold.Value)+" 金。每点利息叠永久生命，准备花钱搜牌时收益会下降。";
        // All remaining scores are judgement aids, never win percentages.
        if(low&&(pick.Group=="经济"||pick.Group=="经验"||pick.Group=="过渡")&&!text.Contains("立刻获得1个2星")&&!text.Contains("随机3星"))
            pick.Score=Math.Min(pick.Score,50);
    }
    public static string Summary(List<AugmentPick> picks){
        if(picks.Count!=3||picks.Any(x=>x.Slot<0)||picks.Select(p=>p.Card.Name).Distinct().Count()!=3)
            return "选项没读全，先核对左、中、右三张牌。";
        var first=picks[0];var second=picks[1];
        if(first.Uncertain)return "先核对牌面限制，暂不指定首选。";
        if(first.Score-second.Score<=5)return first.Title+" 和 "+second.Title+" 接近，先看触发条件。";
        return "优先 "+first.Title+"，其次 "+second.Title+(second.Title.EndsWith("！")||second.Title.EndsWith("!")?"":"。");
    }
}
