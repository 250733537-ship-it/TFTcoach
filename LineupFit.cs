using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

// Match investments to board-compatible teams only. The units/traits score
// is the anchor. No shop or bench names are used by this evaluator.
internal sealed class LineupFit {
    readonly Snapshot db;
    readonly string[] stock,loose;
    readonly PieceHit[] field;
    readonly Augment[] augments;
    readonly Dictionary<string,string[]> recipes=new Dictionary<string,string[]>();
    readonly HashSet<string> components=new HashSet<string>();
    internal LineupFit(Snapshot data,Readout r){
        db=data;
        field=r.ConfirmedField()??new PieceHit[0];
        var worn=r.Locations.Length==0?r.Worn:field.SelectMany(p=>p.Worn).ToArray();
        stock=r.Items.Concat(worn).ToArray();loose=r.Items;
        var selected=r.Chosen.Distinct().Take(4).ToArray();
        augments=selected.Length==0?new Augment[0]:AugmentBook.For(db).Cards.Where(c=>selected.Contains(c.Name)).ToArray();
        if(stock.Length==0)return;
        foreach(var gear in data.Gear){
            if(gear.Info==null||!gear.Info.Contains(" + "))continue;
            var parts=gear.Info.Split(new[]{" + "},StringSplitOptions.None);
            if(parts.Length!=2)continue;
            recipes[gear.Name]=parts;components.UnionWith(parts);
        }
    }
    static int Trait(IDictionary<string,int> traits,string key){
        int n;return traits.TryGetValue(key,out n)?n:0;
    }
    static double Emblem(Team t,IDictionary<string,int> traits,string name){
        int n=Trait(traits,name);
        if(t.Items.Values.Any(v=>v.Contains(name+"纹章")))return 10;
        return n>=5?8:n>=3?4:n>=2?1:0;
    }
    // A generic payout has no directional value. Do not add the gold, XP
    // or rewards printed on a selected card to the observed inventory.
    double FitCard(Augment card,Team t,IDictionary<string,int> traits,Entry carry,HashSet<string> crests,out string effect){
        string name=card.Name,text=card.Text;
        bool reroll=(t.Plan??"").Contains("追三星"),fast=(t.Plan??"").Contains("快速升级");
        var emblem=Regex.Match(text,@"【([^【】]+)纹章】");
        if(emblem.Success){
            string key=emblem.Groups[1].Value;crests.Add(key);effect=key+"转职";
            return Emblem(t,traits,key);
        }
        var hero=Regex.Match(text,@"最强大?的那个【([^】]+)】");
        if(hero.Success){
            string unit=hero.Groups[1].Value;effect=unit+"专属";
            return t.Units.Contains(unit)?(t.Items.ContainsKey(unit)?10:7):0;
        }
        if(name.StartsWith("纵深")){
            var top=traits.OrderByDescending(x=>x.Value).FirstOrDefault();
            effect=top.Value+" "+top.Key;return Math.Min(5,Math.Max(0,top.Value-3));
        }
        if(name=="赶海"||traits.Keys.Any(k=>text.Contains("【"+k+"】"))){
            string key=name=="赶海"?"海之歌":traits.Keys.Where(k=>text.Contains("【"+k+"】")).OrderByDescending(k=>traits[k]).First();
            effect=key;return Math.Min(8,Trait(traits,key)+1)*(Trait(traits,key)>0?1:0);
        }
        if(name.StartsWith("DD街区")||name=="贸易中心"||name=="棱彩门票"||name=="D个痛快！"||name.StartsWith("值得等待")||
            text.Contains("次级英雄复制器")){
            effect="低费追星";return reroll?4:0;
        }
        if(name=="升级咯！"||name=="银汤匙"||name=="后期专家"||name=="后期收益"||name=="生日礼物"||
            name=="清晰头脑"||name=="纷乱头脑"||name.StartsWith("知识下载")||name.StartsWith("新纪元")){
            effect="快速升级";return fast?4:0;
        }
        effect="";
        if(carry==null||String.IsNullOrEmpty(carry.Role))return 0;
        bool mage=carry.Role.Contains("魔法"),ranged=carry.Range>=3;
        if(name=="法师学徒"||name=="更要命的帽子"||name=="炽天使之拥"||name.StartsWith("杖之工匠")){
            effect=carry.Name+"法系输出";return mage?4:0;
        }
        if(name=="射手学徒"||name=="源计划植入"||name=="更要命的战刃"||name=="集中火力"||name.StartsWith("剑之工匠")){
            effect=carry.Name+"物理输出";return !mage&&(name!="射手学徒"||ranged)?4:0;
        }
        if(name=="坚守防线"||name=="是我，宝贝！"||name.StartsWith("玻璃大炮")){
            effect=carry.Name+"后排输出";return ranged?3:0;
        }
        if(name=="战士学徒"){effect="近战输出";return !ranged&&!mage?3:0;}
        return 0;
    }
    internal void Apply(Lineup row,Dictionary<string,int> traits){
        var team=row.Team;
        var ordered=team.Units.Distinct().Where(team.Items.ContainsKey).ToArray();
        var carry=ordered.Concat(team.Units).Select(n=>Formations.Hero(db,n)).FirstOrDefault(h=>h!=null&&!(h.Role??"").Contains("坦克"));
        var crests=new HashSet<string>();
        var cards=new List<KeyValuePair<double,string>>();
        double hex=0,gear=0;
        foreach(var card in augments){
            string effect;
            double fit=FitCard(card,team,traits,carry,crests,out effect);
            if(fit>0){hex+=fit;cards.Add(new KeyValuePair<double,string>(fit,card.Name+" · "+effect));}
        }
        var ready=new List<string>();var bag=stock.ToList();var parts=loose.Where(components.Contains).ToList();
        // Count each icon once. A granted emblem and its matching item are
        // the same evidence even after moving it to another unit.
        foreach(var item in stock.Where(x=>x.EndsWith("纹章")).Distinct()){
            string key=item.Substring(0,item.Length-2);double fit=Emblem(team,traits,key);
            if(!crests.Add(key)||fit<=0)continue;
            gear+=fit;ready.Add(item);
        }
        string later="";
        var onField=field.SelectMany(p=>p.Worn.Select(item=>new{Unit=p.Name,Item=item})).ToList();
        foreach(string unit in ordered.OrderByDescending(n=>carry!=null&&carry.Name==n)){
            bool core=carry!=null&&unit==carry.Name;
            foreach(string item in team.Items[unit].Take(3)){
                if(item.EndsWith("纹章")||components.Contains(item))continue;
                if(bag.Remove(item)){
                    var same=onField.FirstOrDefault(p=>p.Unit==unit&&p.Item==item);
                    var other=onField.FirstOrDefault(p=>p.Item==item);
                    bool locked=same==null&&other!=null&&onField.Count(p=>p.Item==item)>bag.Count(n=>n==item);
                    if(same!=null)onField.Remove(same);
                    else if(locked)onField.Remove(other);
                    gear+=(core?4:2.5)+(same!=null?1.5:locked?-1:0);
                    ready.Add(same!=null?unit+"已穿"+item:locked?item+"适合"+unit:item+"配"+unit);
                    continue;
                }
                string[] recipe;
                if(parts.Count==0||!recipes.TryGetValue(item,out recipe))continue;
                var rest=parts.ToList();
                if(recipe.All(p=>rest.Remove(p))){
                    parts=rest;gear+=core?2.5:1.5;ready.Add("可合"+item+"给"+unit);
                }else if(later==""&&core&&recipe.Any(parts.Contains))later=recipe.First(parts.Contains)+"可留给"+unit;
            }
        }
        if(ready.Count==0&&later!=""){ready.Add(later);gear+=.5;}
        row.GearFit=String.Join("、",ready.Take(2));row.HexFit=String.Join("、",cards.OrderByDescending(c=>c.Key).Select(c=>c.Value).Take(2));
        // Two well-equipped carries can settle a close choice. A single
        // weakly matching trait cannot displace a developed board.
        row.Score+=Math.Min(16,Math.Min(11,gear)+Math.Min(12,hex));
    }
}
