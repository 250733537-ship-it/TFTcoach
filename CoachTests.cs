using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
class CoachTests {
    static void Check(bool condition,string msg){if(!condition)throw new Exception(msg);Console.WriteLine("OK "+msg);}
    static int Main(string[] args){
        try{
            var d=Db.Read();
            if(args.Contains("--sync"))Check(AugmentBook.Sync(d),"national feed");
            var book=AugmentBook.For(d);
            Check(book.Cards.Count>=300,"S19 catalog "+book.Cards.Count);
            Check(book.Match("杖 之 工 匠 Ⅱ")=="杖之工匠 II"&&book.Match("c位的觉悟")=="C位的觉悟"&&book.Match("完全未知")=="","exact OCR");
            var picks=d.Teams.Select(t=>book.Rank(d,t,null)).ToList();
            var patterns=picks.Select(group=>string.Join("、",group.Select(a=>a.Card.Name))).Distinct().ToList();
            Check(picks.All(p=>p.Count==3&&p.Select(a=>a.Group).Distinct().Count()==3)&&patterns.Count>=5,
                d.Teams.Count+" teams, "+patterns.Count+" unique triples");
            var target=d.Teams.First(t=>t.Name=="海之歌 塔莉垭/格雷福斯");
            var r=new Readout{Level=7,Gold=91,Stage="4-2",Xp=8,NextXp=60,BoardCount=7,Board=new[]{"俄洛伊","塔里克","雷克顿","辛德拉","扎克","悠米","布隆"},
                TraitPanel=new Dictionary<string,int>{{"海之歌",5}},Items=new[]{"拳套"}};
            var history=new LineupHistory();var a1=LiveAdvice.Calculate(d,null,r,history,true,100);
            Check(a1.Goal==target&&a1.Plan.Contains("余 39")&&a1.Plan.Contains("5 次")&&a1.Action.Contains("格雷福斯")&&a1.Equip.Contains("无用大棒"),"action, cap, transfer, ingredient");
            string q=LiveAdvice.Question(d,r,a1);
            r.Shop=new[]{"艾希","布隆"};Check(LiveAdvice.Question(d,r,LiveAdvice.Calculate(d,null,r))==q&&q.Contains("39")&&q.Contains("格雷福斯"),"specific DSH without shop leakage");
            var draft=new Readout{Augments=new[]{"纵深","小小福袋","团队建设"},Obscured=true};
            var a2=LiveAdvice.Calculate(d,null,draft,history,true,50100);
            Check(a2.Goal==target&&a2.Choices.First().Title=="左 · 纵深"&&a2.Held&&!a2.CanAsk,"current comp held through choice");
            foreach(var set in new[]{new[]{"海之歌之冕","锅铲厨房","更要命的帽子"},new[]{"C位的觉悟","应急护甲","星界赐福"},
                        new[]{"纵深","小小福袋","团队建设"},new[]{"源计划植入","杖之工匠 II","悬枪济世"},new[]{"是我，宝贝！","杖之工匠 II","悬枪济世"}}){
                var v=book.Rank(d,target,r,set);Check(v.Count==3&&v.All(x=>!x.Uncertain&&x.Reason.Length>8),string.Join(" > ",v.Select(x=>x.Title)));
            }
            var e=new Readout{Level=5,Board=new[]{"俄洛伊","塔里克","雷克顿","辛德拉","艾希"},TraitPanel=r.TraitPanel};
            var a3=LiveAdvice.Calculate(d,null,e);
            Check(a3.Goal==target&&!a3.Action.Contains("5费")&&!a3.Plan.Contains("余 "),"committed trait and unknown budget");
            e.Bench=new[]{"悠米"};e.Gold=13;e.Hp=23;
            var a4=LiveAdvice.Calculate(d,null,e);
            Check(a4.Action.Contains("悠米")&&a4.Plan.Contains("稳血"),"bench and low health");
            e.Combatants=2;Check(!LiveAdvice.Calculate(d,null,e).CanAsk,"no combat advice from incomplete board");
            var next=new Snapshot{Set=20,CN="other"};Check(AugmentBook.For(next).Cards.Count==0,"old version excluded");
            return 0;
        }catch(Exception e){Console.WriteLine(e);return 1;}
    }
}
