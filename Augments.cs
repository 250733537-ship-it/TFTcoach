using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Reflection;
using System.Collections.Generic;

public class Augment {
    public string Name,Text;
    public int Tier;
    public string Grade {get{return Tier==1?"银色":Tier==2?"金色":"棱彩";}}
}
public class AugmentPick {
    public Augment Card;
    public int Score,Slot;
    public string Reason,Group;
    public bool Uncertain;
    public string Title {get{return (Slot<0?"":new[]{"左 · ","中 · ","右 · "}[Slot])+Card.Name;}}
}
public class AugmentBook {
    public int Set;
    public string CN;
    public List<Augment> Cards=new List<Augment>();
    static readonly object gate=new object();
    static string Cache {get{return Path.Combine(Db.Root,"augments-v1.json");}}
    static AugmentBook loaded;
    static bool Valid(AugmentBook b,Snapshot d){
        return b!=null&&b.Set==d.Set&&b.CN==d.CN&&b.Cards!=null&&b.Cards.Count>=70&&b.Cards.Count<=1200&&
            b.Cards.All(x=>x!=null&&!string.IsNullOrWhiteSpace(x.Name)&&x.Name.Length<=60&&!string.IsNullOrWhiteSpace(x.Text)&&x.Text.Length<=1800&&x.Tier>=1&&x.Tier<=3);
    }
    static AugmentBook Prepare(AugmentBook b){
        b.Cards=b.Cards.GroupBy(x=>x.Name).Select(g=>g.Count()==1?g.First():new Augment{
            Name=g.Key,Tier=g.First().Tier,Text="同名有多种数值，以牌面为准。"+string.Join(" / ",g.Select(c=>c.Text).Distinct())}).ToList();
        return b;
    }
    public static AugmentBook For(Snapshot d){
        lock(gate){
            if(loaded!=null&&loaded.Set==d.Set&&loaded.CN==d.CN)return loaded;
            try{
                var b=Db.Json().Deserialize<AugmentBook>(File.ReadAllText(Cache));
                if(Valid(b,d))return loaded=Prepare(b);
            }catch{}
            try{
                using(var r=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("augments"))){
                    var b=Db.Json().Deserialize<AugmentBook>(r.ReadToEnd());
                    if(Valid(b,d))return loaded=Prepare(b);
                }
            }catch{}
            return loaded=new AugmentBook{Set=d.Set,CN=d.CN};
        }
    }
    public class Record {public string name,description,isShow,type;}
    public class Feed {public string version,season;public Dictionary<string,Record> data;}
    public static bool Sync(Snapshot d){
        try{
            if(For(d).Cards.Count>0&&File.Exists(Cache)&&DateTime.UtcNow-File.GetLastWriteTimeUtc(Cache)<TimeSpan.FromHours(12)){
                var cached=Db.Json().Deserialize<AugmentBook>(File.ReadAllText(Cache));
                if(Valid(cached,d))return true;
            }
            var src=Db.Json().Deserialize<Feed>(Db.Download(Db.Tencent+"hex.js","腾讯强化符文"));
            if(src.version!=d.CN||!Regex.IsMatch(src.season??"",@"(?:^|\.)S"+d.Set+"$"))return false;
            var b=new AugmentBook{Set=d.Set,CN=d.CN};
            foreach(var v in src.data.Values.Where(v=>v.isShow=="1")){
                int tier;if(!int.TryParse(v.type,out tier)||string.IsNullOrWhiteSpace(v.name))continue;
                var text=Regex.Replace(Regex.Replace(v.description??"", "<[^>]+>"," "),@"\s+"," ").Trim();
                b.Cards.Add(new Augment{Name=v.name.Trim(),Text=text,Tier=tier});
            }
            if(!Valid(b,d))return false;
            Db.Save(Cache,Db.Json().Serialize(b));
            lock(gate)loaded=Prepare(b);
            return true;
        }catch{return false;} // Independent of leaderboard freshness.
    }
    static string Key(string input){
        return Regex.Replace((input??"").Normalize(NormalizationForm.FormKC).ToUpperInvariant(),@"[^\p{L}\p{Nd}+]","").TrimStart('丨');
    }
    public string Match(string raw,int peerTier=0){
        string k=Key(raw);if(k.Length<2)return "";
        var hits=Cards.Where(c=>Key(c.Name)==k).ToArray();
        if(hits.Length==1)return hits[0].Name;
        // Some gold and prismatic names differ only by punctuation. Require
        // an explicit mark or the matching tier of both other readable cards.
        if(hits.Length>1){
            bool emphatic=raw.Normalize(NormalizationForm.FormKC).Trim().EndsWith("!");
            var safe=hits.Where(c=>(peerTier==0||c.Tier==peerTier)&&
                c.Name.Normalize(NormalizationForm.FormKC).Trim().EndsWith("!")==emphatic).ToArray();
            if(safe.Length==1&&(emphatic||peerTier>0))return safe[0].Name;
            return "";
        }
        // Roman numerals on a title are often read as lowercase Ls. Only
        // accept an exact, unique catalogue match after repairing the suffix.
        if(k.Length>=4&&k.EndsWith("LL",StringComparison.Ordinal)){
            var repaired=k.Substring(0,k.Length-2)+"II";
            var roman=Cards.Where(c=>Key(c.Name)==repaired).Take(2).ToArray();
            if(roman.Length==1)return roman[0].Name;
        }
        if(k.Length>=4&&k[0]=='1')return Cards.Where(c=>Key(c.Name)==k.Substring(1)).Select(c=>c.Name).FirstOrDefault()??"";
        return "";
    }
    public List<AugmentPick> Rank(Snapshot d,Team team,Readout state,string[] offered=null){
        var result=new List<AugmentPick>();
        bool list=offered==null;var r=state??new Readout();
        var targets=team==null?new Dictionary<string,int>():TraitRules.Target(team);
        var goals=team==null?new string[0]:team.Units;
        var carry=goals.Select(n=>Formations.Hero(d,n)).FirstOrDefault(h=>h!=null&&!(h.Role??"").Contains("坦克"));
        var front=goals.Select(n=>Formations.Hero(d,n)).FirstOrDefault(h=>h!=null&&(h.Role??"").Contains("坦克"));
        bool mage=carry!=null&&(carry.Role??"").Contains("魔法"),ranged=carry!=null&&carry.Range>=3;
        bool reroll=team!=null&&(team.Plan??"").Contains("追三星");
        bool fast=team!=null&&(team.Plan??"").Contains("快速升级");
        bool low=r.Hp<=30;
        string main=carry==null?"主力":carry.Name,tank=front==null?"主坦":front.Name;
        var big=targets.OrderByDescending(t=>t.Value).FirstOrDefault();
        var gear=team==null?new Dictionary<string,List<string>>():team.Items;
        int slot=-1;
        foreach(var name in list?Cards.Select(c=>c.Name):offered.Take(3)){
            if(!list)slot++;
            var a=list?Cards[result.Count]:Cards.FirstOrDefault(x=>x.Name==name);
            if(a==null)continue;
            var q=new AugmentPick{Card=a,Score=40,Reason="先核对触发条件，能在这一轮兑现时再拿。",Group=name,Slot=slot,Uncertain=true};
            result.Add(q);
            Action<int,string,string> set=(points,why,group)=>{if(q.Uncertain||points>q.Score){q.Score=points;q.Reason=why;q.Group=group;q.Uncertain=false;}};
            var emblem=Regex.Match(a.Text,@"【([^【】]+)纹章】");
            if(emblem.Success){
                string trait=emblem.Groups[1].Value;int goal,now;
                targets.TryGetValue(trait,out goal);r.TraitPanel.TryGetValue(trait,out now);
                string holder=gear.Where(g=>g.Value.Contains(trait+"纹章")).Select(g=>g.Key).FirstOrDefault();
                bool fit=goal>=3||holder!=null;
                set(fit?(now>=goal&&goal>0?56:holder!=null?99:Math.Min(96,68+goal*4)):team==null?57:20,
                    fit?(now>=goal&&goal>0?"已到目标档，先看能否再上一档，别重复拿转职。":
                    (holder==null?"给非"+trait+"的上场棋子":"优先留给"+holder)+"，"+(now>0?"当前 "+now+"，":"")+(goal>0?"冲 "+goal+" "+trait+"。":"补上"+trait+"羁绊。")):
                    team==null?"想走"+trait+"才拿，先确认能凑出下一档。":"目标阵容用不上这个转职，除非准备转阵。","纹章");
            }
            if(name.StartsWith("纵深")){
                bool deep=big.Value>=5;
                set(deep?92:60,deep?"目标 "+big.Value+" "+big.Key+"，同羁绊成员能一起吃双攻和双抗，优先保留这条羁绊。":"适合多名同羁绊棋子。若全是小羁绊，收益偏低。","纵深");
            }
            if(name=="赶海")set(targets.ContainsKey("海之歌")?91:32,"决定玩海之歌再拿，让乐器覆盖更多不同的海之歌棋子，多争取掉落。","海之歌");
            if(name=="升级咯！"||name=="银汤匙"||name=="后期专家"){
                bool nine=team!=null&&team.Plan.Contains("9");
                bool late=name=="后期专家";
                int s=low?34:reroll?29:fast?(late&&!nine?47:name=="升级咯！"?88:76):64;
                set(s,low?"生命偏低，优先即时战力。":reroll?"追三星需要停在搜牌等级，提前升级会打乱节奏。":late?"到 9 级才拿钱，能稳住血量再选。":"省下升级的钱，到搜牌等级集中找"+main+"和"+tank+"。","经验");
            }
            if(name.StartsWith("DD街区")||name=="贸易中心"||name=="D个痛快！"||name=="棱彩门票")
                set(reroll?(name.StartsWith("DD街区")?94:89):64,"免费刷新优先找"+main+"和"+tank+"，先补关键对子，成型后停止付费刷新。","刷新");
            if(name=="团队建设"||name.StartsWith("英勇福袋")){
                var cheap=goals.FirstOrDefault(n=>{var h=Formations.Hero(d,n);return h!=null&&h.Cost<=3;});
                set(reroll?90:fast?35:57,reroll&&cheap!=null?"复制器留给"+cheap+"，差最后一张再用。":"只能复制三费及以下。"+(fast?"不能补四、五费核心，除非现在就能升星。":"有低费对子再拿。"),"复制");
            }
            if(name=="小小福袋"||name=="基础装备自助餐"||name.StartsWith("潘朵拉的装备"))
                set(r.Items.Length>1?78:68,"先补"+main+"的第一件核心装，输出够了再给"+tank+"做肉装。","散件");
            if(name.StartsWith("星界赐福")||name=="悬枪济世"){
                bool gun=name=="悬枪济世";
                set(gun?(mage?85:69):low?87:75,gun?"科技枪给持续输出位"+(mage?" "+main:"")+"，让两名前排都能吃到治疗。":"全队吸血并把溢出治疗转成护盾。缺续航或前排容易倒时优先。","续航");
            }
            if(name.StartsWith("应急护甲"))set(r.Worn.Length>=5?49:65,"让没装备的前排吃双抗。装备已经分散给全队时收益低。","防御");
            if(name=="C位的觉悟")set(front!=null?81:62,"把"+tank+"放在前排正中，开战时吃增伤和额外生命，避免旁边棋子抢位。","站位");
            if(name=="是我，宝贝！")set(ranged?80:54,"把"+(ranged?main:"远程输出")+"放右下角冠军格。对手能切角时宁可换边保命。","站位");
            if(name=="源计划植入")set(!mage&&carry!=null?82:51,"适合物理阵容。先做核心装，再给其他上场棋子各分一件触发加成。","物理");
            if(name.StartsWith("杖之工匠")||name.StartsWith("剑之工匠")||name.StartsWith("带之工匠")){
                bool belt=name.StartsWith("带"),fits=belt||carry!=null&&mage==name.StartsWith("杖");
                set(fits?74:48,"给的是随机成装，优先看"+(belt?tank:main)+"能否用上。缺指定配方时别赌。","成装");
            }
            if(name=="更要命的帽子"||name=="更要命的战刃"){
                bool hat=name.EndsWith("帽子"),ok=carry!=null&&mage==hat;
                set(ok?84:team==null?69:42,ok?"尽快给"+main+"或同类型打工位，早点参与击杀。":hat?"法系开局可早拿，给能参与击杀的后排叠法强。":"物理输出多时再拿。","主力装备");
            }
            if(name.StartsWith("珠光莲花"))set(mage?79:66,"全队技能可暴击。"+main+"还没做技能暴击装时，可以把散件留给回蓝或保命。","暴击");
            if(name=="锅铲厨房")set(low?35:fast?78:72,"先看能否撑过 3 回合。冠冕到手后多上一个关键棋子，随机纹章不保证对口。","人口");
            if(name=="清晰头脑")set(r.Bench.Length>1||r.BenchCount>1||reroll?29:fast?77:52,"每次玩家战斗结束前都要清空备战席。手里要留对子时跳过。","经验");
            if(name=="前线地基")set(r.Level<=5?74:54,"先上送的两星坦克过渡。纹章要看实际职业，别提前拆前排。","前排");
            if(name=="大而有力"||name=="利落保镖")set(65,"让"+tank+"先接伤害，给"+main+"留出启动时间。","前排");
            if(name=="单身板甲")set(gear.ContainsKey(tank)&&gear[tank].Contains("石像鬼石板甲")?85:69,"板甲给"+tank+"，让它单站第一排，其他前排后移一排触发加成。","前排");
            if(name=="飞升")set(low?55:73,"要撑到 12 秒才有增伤。给"+tank+"先做肉装，若前排很快倒下就跳过。","战斗");
            if(name=="集中火力")set(!mage&&carry!=null?73:48,"打得越久物理加成越高。物理主力多、前排能撑时选。","物理");
            if(name.StartsWith("玻璃大炮"))set(ranged?74:46,"后排换血量拿增伤。让远程主力避开突进，旁边留保护位。","后排");
            if(name=="坚守防线")set(ranged?78:54,"多放前排，"+(ranged?main:"输出位")+"留在后两排吃双攻。","后排");
            if(name=="投资策略"||name=="投资策略 II")set(r.Gold>=40&&!low?79:54,"利息能叠生命。能稳定存钱时选，准备马上花光搜牌就跳过。","经济");
            if(name=="存心失利")set(low?13:49,"只适合主动连败积累经济，准备稳血或保连胜就别拿。","经济");
            if(name=="来个好伙计！")set(r.Level>=7?48:78,"先用送的三星一费牌稳血，补上羁绊后再换，不用围绕随机卡强行转阵。","过渡");
            if(name.StartsWith("值得等待"))set(reroll?62:43,"每轮给同一张随机低费牌。能留备战席追星再拿，速升阵容不必硬追。","过渡");
            if(name=="法师学徒"||name=="射手学徒"||name=="战士学徒"){
                bool fit=carry!=null&&(name=="法师学徒"?mage:name=="射手学徒"?!mage&&ranged:!mage&&!ranged);
                set(fit?73:51,"第二件散件需要等 3 场玩家战斗。"+(fit?"可给"+main+"补核心装备。":"先确认缺哪件散件，急需成装时跳过。"),"散件");
            }
            if(q.Uncertain&&!list){
                var spec=Regex.Match(a.Text,@"最强大?的那个【([^】]+)】");
                if(spec.Success){
                    string who=spec.Groups[1].Value;
                    set(main==who?82:32,"会改变"+who+"的定位。只有愿意围绕它配装和调整站位才选。","专属");
                }
                string needs=TraitRules.For(d).Min.Keys.FirstOrDefault(k=>a.Text.Contains("【"+k+"】"));
                if(needs!=null&&team!=null&&!targets.ContainsKey(needs))
                    set(24,"要靠"+needs+"触发，当前目标不走这条羁绊。准备转阵时再考虑。","羁绊");
            }
            if(q.Uncertain){
                string trait=targets.Keys.FirstOrDefault(k=>a.Text.Contains("【"+k+"】"));
                if(trait!=null)set(72,"能配合"+trait+"，先核对牌面触发条件，再决定是否放弃通用强化。","羁绊");
                else if(a.Text.Contains("刷新"))set(reroll?69:50,"看清免费刷新的触发条件，优先在目标等级找"+main+"。","刷新");
                else if(a.Text.Contains("经验")&&!a.Text.Contains("失去"))set(fast?64:41,"准备升级再拿，停级追三星时优先即时战力。","经验");
                else if(a.Text.Contains("金币"))set(low?39:56,"先核对金币何时到账。要等多个回合时，低血量优先补战力。","经济");
                else if(a.Text.Contains("治疗")||a.Text.Contains("护盾"))set(low?70:62,"看触发条件能否覆盖"+tank+"。能让前排多撑一轮技能时优先。","续航");
                else if(a.Text.Contains("基础装备")||a.Text.Contains("成装"))set(62,"对照"+main+"和"+tank+"的空装备格，优先补能立刻穿上的成装。","散件");
                else if(a.Text.Contains("伤害增幅")||a.Text.Contains("攻击速度"))set(62,"先核对"+main+"能否稳定触发。前排扛不住时先补防御。","战斗");
                else q.Reason=a.Text.Split('。').First()+"。先核对能否当场生效。";
            }
            if(!list)AugmentGuide.Apply(d,team,r,q,carry,front);
        }
        var ordered=result.OrderByDescending(x=>x.Score);
        return list?ordered.Where(x=>!x.Uncertain).GroupBy(x=>x.Group).Select(g=>g.First()).Take(3).ToList():ordered.ToList();
    }
}
