using System;
using System.Collections.Generic;
using System.Linq;

// One inventory entry corresponds to one visible slot. Worn items may rule out
// a target or occupy a slot, but are never spent as loose components.
internal static class EquipmentPlanner {
    sealed class Goal {
        internal string Wearer,Holder,Item;
        internal string[] Parts;
        internal int Weight,Capacity;
        internal string Destination {
            get{return Holder==Wearer?"给"+Wearer:Holder==""?"留给"+Wearer:
                Holder+"先带，用拆卸器或日后卖出打工牌时转给"+Wearer;}
        }
    }
    sealed class Move {
        internal Goal Goal;
        internal string[] Use;
        internal bool Ready;
        internal string From="";
        internal int Score;
        internal string Text {
            get{
                if(From!="")return "确认"+Goal.Wearer+"能接手后，用拆卸器把"+From+"的"+Goal.Item+"转给"+Goal.Wearer;
                if(Goal.Wearer=="")return "现成"+Goal.Item+"，可让"+Goal.Holder+"临时带，按同定位出装参考";
                return (Ready?"现成"+Goal.Item:string.Join("＋",Use)+" → "+Goal.Item)+"，"+Goal.Destination;
            }
        }
    }
    static bool Tank(Entry h){return (h.Role??"").Contains("坦克");}
    static bool SameRole(Entry a,Entry b){
        if(a==null||b==null||a.Cost<=0||b.Cost<=0)return false;
        if(Tank(a)||Tank(b))return Tank(a)&&Tank(b);
        if(String.IsNullOrEmpty(a.Role)||String.IsNullOrEmpty(b.Role))return false;
        return a.Role.Contains("魔法")==b.Role.Contains("魔法")&&(a.Range>=3)==(b.Range>=3);
    }
    static string[] Recipe(Snapshot d,string item){
        var entry=d.Gear.FirstOrDefault(e=>e.Name==item);
        if(entry==null||entry.Info==null)return new string[0];
        var parts=entry.Info.Split(new[]{" + "},StringSplitOptions.None);
        return parts.Length==2&&parts.All(x=>x!="")?parts:new string[0];
    }
    static List<string> Remaining(IEnumerable<string> inventory,IEnumerable<string> cost){
        var bag=inventory.ToList();
        foreach(var part in cost)if(!bag.Remove(part))return null;
        return bag;
    }
    static string[] Worn(PieceHit[] field,string unit){
        var known=field.Where(p=>p.Name==unit).ToArray();
        return known.Length==1?known[0].Worn:new string[0];
    }
    static int Capacity(PieceHit[] field,string name){
        // Avoid assigning a fourth item to an ambiguous duplicate.
        if(field.Count(p=>p.Name==name)>1)return 0;
        var worn=Worn(field,name);
        return worn.Any(x=>x.Contains("窃贼手套"))?0:Math.Max(0,3-worn.Length);
    }
    // An off-list, finished item can be useful right now. Only consider
    // roles that actually use it in this patch's builds. Keep core slots free.
    static void Extras(Snapshot d,Team t,PieceHit[] field,Entry[] board,Readout r,List<Move> options){
        foreach(string item in r.Items.Distinct().OrderBy(x=>x,StringComparer.Ordinal)){
            if(item.Contains("纹章")||Recipe(d,item).Length!=2||t.Items.Values.Any(list=>list.Contains(item)))continue;
            var roles=d.Teams.SelectMany(team=>team.Items).Where(x=>x.Value.Contains(item))
                .Select(x=>Formations.Hero(d,x.Key)).Where(h=>h!=null&&!String.IsNullOrEmpty(h.Role)).ToArray();
            if(roles.Length==0)continue;
            var temp=board.Where(h=>!t.Items.ContainsKey(h.Name)&&Capacity(field,h.Name)>0&&
                !Worn(field,h.Name).Contains(item)&&roles.Any(x=>SameRole(h,x)))
                .OrderByDescending(h=>roles.Count(x=>x.Role==h.Role)).ThenByDescending(h=>r.FieldRank(h.Name))
                .ThenByDescending(h=>h.Cost).ThenBy(h=>h.Name,StringComparer.Ordinal).FirstOrDefault();
            if(temp!=null)options.Add(new Move{Ready=true,Use=new[]{item},Score=10,
                Goal=new Goal{Wearer="",Holder=temp.Name,Item=item,Capacity=Capacity(field,temp.Name)}});
        }
    }
    // Enumerate at most three moves in canonical order. Identical copies are
    // interchangeable, so a multiset subtraction is enough to prevent reuse.
    static void Best(List<Move> options,int start,List<string> bag,List<Move> chosen,
                     int score,ref int best,ref List<Move> answer){
        if(score>best){best=score;answer=new List<Move>(chosen);}
        if(chosen.Count==3||bag.Count==0)return;
        for(int i=start;i<options.Count;i++){
            Move m=options[i];var g=m.Goal;
            if(chosen.Any(x=>x.Goal==g))continue;
            if(m.From!=""&&chosen.Any(x=>x.From==m.From))continue;
            if(g.Holder!=""&&chosen.Count(x=>x.Goal.Holder==g.Holder)>=g.Capacity)continue;
            var left=Remaining(bag,m.Use);if(left==null)continue;
            chosen.Add(m);Best(options,i+1,left,chosen,score+m.Score,ref best,ref answer);chosen.RemoveAt(chosen.Count-1);
        }
    }
    internal static void Build(Snapshot d,Team t,Readout r,LiveAdvice a,Entry carry,Entry tank){
        var field=r.ConfirmedField()??new PieceHit[0];
        var board=r.Board.Distinct().Select(n=>Formations.Hero(d,n)).Where(x=>x!=null).ToArray();
        var owned=new List<string>(r.Worn);
        foreach(var p in field)foreach(var item in p.Worn)owned.Remove(item);
        var targets=new List<Goal>();var options=new List<Move>();
        var inventory=r.Items.ToList();
        var components=new HashSet<string>(d.Gear.Where(e=>e.Info!=null&&e.Info.Contains(" + "))
            .SelectMany(e=>e.Info.Split(new[]{" + "},StringSplitOptions.None)));
        var wornElsewhere=field.Where(h=>!t.Items.ContainsKey(h.Name)&&h.Stars<3&&field.Count(x=>x.Name==h.Name)==1&&
            !h.Worn.Any(x=>x.Contains("窃贼手套"))).SelectMany(h=>h.Worn.Select(x=>new{h.Name,Item=x,
                Protected=h.Worn.Any(n=>n.Contains("纹章"))})).ToList();
        string check="";
        var ordered=t.Units.Distinct().Where(t.Items.ContainsKey)
            .OrderByDescending(n=>n==carry.Name?3:n==tank.Name?2:1).ToArray();
        foreach(string name in ordered){
            var hero=Formations.Hero(d,name);if(hero==null)continue;
            bool present=r.Board.Contains(name);
            var actual=Worn(field,name).ToList();
            int space=Capacity(field,name);
            if(space==0)continue;
            string temp="";
            if(!present){
                var helper=board.Where(h=>SameRole(hero,h)&&Capacity(field,h.Name)>0&&r.FieldRank(h.Name)<3
                     &&!Worn(field,h.Name).Any(components.Contains)
                     &&(!t.Items.ContainsKey(h.Name)||r.Items.Contains("装备拆卸器")))
                     .OrderBy(h=>t.Units.Contains(h.Name)).ThenByDescending(h=>r.FieldRank(h.Name))
                     .ThenByDescending(h=>h.Cost).ThenBy(h=>h.Name,StringComparer.Ordinal).FirstOrDefault();
                if(helper!=null)temp=helper.Name;
            }
            int index=0;
            foreach(string item in t.Items[name].Take(3)){
                int priority=index++;
                if(actual.Remove(item)||item.Contains("纹章"))continue;
                // Unassigned worn icons are a reason to check before duplicating
                // a craft. They give no proof of who currently holds that item.
                if(!inventory.Contains(item)&&owned.Remove(item)){
                    if(check=="")check="已看到"+item+"的穿戴图标，先核对归属，再考虑给"+name+"。";
                    continue;
                }
                string holder=present?name:temp;
                if(holder!=""&&Worn(field,holder).Contains("窃贼手套"))continue;
                int weight=(name==carry.Name?50:name==tank.Name?45:27)+
                    (r.Hp<=30&&Tank(hero)?23:0)+(present?24:temp!=""?8:0)-priority*6;
                var goal=new Goal{Wearer=name,Holder=holder,Item=item,Parts=Recipe(d,item),Weight=weight,
                    Capacity=holder==""?space:Capacity(field,holder)};
                var other=wornElsewhere.FirstOrDefault(x=>x.Item==item);
                if(other!=null&&!inventory.Contains(item)){
                    wornElsewhere.Remove(other);
                    if(present&&!other.Protected&&inventory.Contains("装备拆卸器"))
                        options.Add(new Move{Goal=goal,Use=new[]{"装备拆卸器"},Score=weight+20,From=other.Name});
                    else if(check=="")check=item+"可能在"+other.Name+"身上。"+(other.Protected?"先保住纹章羁绊，别急着拆。":"等能拆下时再转给"+name+"。");
                    continue;
                }
                targets.Add(goal);
                if(inventory.Contains(item))
                    options.Add(new Move{Goal=goal,Use=new[]{item},Score=weight+90,Ready=true});
                else if(goal.Parts.Length==2&&Remaining(inventory,goal.Parts)!=null)
                    options.Add(new Move{Goal=goal,Use=goal.Parts,Score=weight});
            }
        }
        Extras(d,t,field,board,r,options);
        var result=new List<Move>();int high=0;
        Best(options.OrderByDescending(m=>m.Score).ToList(),0,inventory,new List<Move>(),0,ref high,ref result);
        var lines=new List<string>();var bag=new List<string>(inventory);
        foreach(var m in result){
            var g=m.Goal;bag=Remaining(bag,m.Use);
            lines.Add((lines.Count+1)+"  "+m.Text+"。");
            if(lines.Count==1){a.GearReady=g.Holder!="";a.GearMove=m.Text;}
        }
        var later=targets.Where(g=>g.Parts.Length==2&&!result.Any(m=>m.Goal==g)&&
            (g.Holder==""||result.Count(m=>m.Goal.Holder==g.Holder)<g.Capacity)).OrderByDescending(g=>g.Weight).ToList();
        if(lines.Count<3){
            foreach(var g in later){
                var missing=g.Parts.ToList();foreach(var part in bag)missing.Remove(part);
                if(missing.Count!=1)continue;
                var rest=g.Parts.ToList();rest.Remove(missing[0]);
                string save="留"+rest[0]+"，选秀补"+missing[0]+"合"+g.Item+"给"+g.Wearer;
                lines.Add(save+"。");if(a.GearMove=="")a.GearMove=save;
                break;
            }
        }
        if(check!=""&&lines.Count<3)lines.Add(check);
        if(lines.Count==0){
            var target=later.FirstOrDefault();
            if(target==null){
                a.Equip="没有可确认的目标配方，先核对装备栏和已穿戴图标。";return;
            }
            lines.Add("目标  "+target.Item+"（"+String.Join("＋",target.Parts)+"），"+target.Destination+"。先核对散件。");
        }
        a.Equip=String.Join("\n",lines);
    }
}
