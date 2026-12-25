using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Text.RegularExpressions;

// Coordinates in this app: zero-based, row 0 faces the opponent.
public class Spot {
    public string Name,Key;
    public int Row,Col;
    public bool Estimated,Extra;
    public int Index(){return Row*7+Col;}
    public void Place(int dest){Row=dest/7;Col=dest%7;}
    public Spot Copy(){return (Spot)MemberwiseClone();}
}
public class Board {
    public int Level,Plays;
    public Spot[] Pieces;
    public bool Valid(){
        return Pieces!=null && Pieces.Length>0 && Pieces.Length<=28 && Level>=1 && Level<=14 &&
            Pieces.All(p=>p!=null && !string.IsNullOrEmpty(p.Name) && p.Name.Length<40 && p.Col>=0 && p.Col<7 && p.Row>=0 && p.Row<4) &&
            Pieces.Select(p=>p.Index()).Distinct().Count()==Pieces.Length;
    }
    public Board Copy(){return new Board{Level=Level,Plays=Plays,Pieces=Pieces.Select(p=>p.Copy()).ToArray()};}
    public void Swap(int from,int to){
        if(from<0||to<0||from>27||to>27)return;
        var a=Pieces.FirstOrDefault(p=>p.Index()==from);
        if(a==null)return;
        var b=Pieces.FirstOrDefault(p=>p.Index()==to);
        if(b!=null)b.Place(from);
        a.Place(to);
    }
    public void Flip(){foreach(var p in Pieces)p.Col=6-p.Col;}
}
public class Guide {
    public Board Early,Middle,Final;
    public string Patch,Day,Scope;
    public bool Fits(Team t,string patch){
        return patch==Patch && Final!=null && Final.Valid() && (Early==null||Early.Valid()) &&
            (Middle==null||Middle.Valid()) && Final.Pieces.Where(x=>!x.Extra).Select(x=>x.Name).OrderBy(x=>x).SequenceEqual(t.Units.OrderBy(x=>x));
    }
}

// OP.GG's public composition and level examples. Only deserialize fields used by this guide.
#pragma warning disable 0649
public static class Formations {
    public sealed class NoSampleException : Exception {
        public NoSampleException():base("原站暂无这套阵容的站位样例"){}
    }
    class Asset {public string key,name; public int cost;}
    class Tables {public Asset[] champions,items;}
    class Cell {public int x,y;}
    class Unit {public int champion,star; public int[] items; public Cell cell;}
    class Example {public string id,name;public int? level,play;public Unit[] units;}
    class Filter {public string tier,region;public int window;}
    class Value {public int season;public string version;public Example comp,early,middle;public Example[] buildUp,comps;public Filter filters;}
    class Page {public Tables tables;public Value value;public Dictionary<string,string> detailPathIds;}

    // The page can split a JSON value across script tags. Decode strings only, never execute scripts.
    static Page ReadPage(string html){
        const string prefix="self.__next_f.push([1,";
        var text=new StringBuilder();var json=Db.Json();int i=0;
        while((i=html.IndexOf(prefix,i,StringComparison.Ordinal))>=0){
            i+=prefix.Length;
            int end=html.IndexOf("])</script>",i,StringComparison.Ordinal);
            if(end<0)break;
            if(html[i]=='"')text.Append(json.Deserialize<string>(html.Substring(i,end-i)));
            i=end+2;
        }
        string data=text.ToString();
        int start=data.IndexOf("\"payload\":{\"tables\":",StringComparison.Ordinal);
        if(start<0)throw new InvalidDataException("详情页暂缺站位资料");
        var page=json.Deserialize<Page>(ReadObject(data,start+10));
        const string paths="\"detailPathIds\":";
        int at=data.IndexOf(paths+"{",StringComparison.Ordinal);
        if(at>=0&&page.value!=null&&page.value.comps!=null)
            page.detailPathIds=json.Deserialize<Dictionary<string,string>>(ReadObject(data,at+paths.Length));
        return page;
    }
    static string ReadObject(string data,int start){
        int depth=0;bool quoted=false;
        for(int i=start;i<data.Length;i++){
            char c=data[i];
            if(quoted&&c=='\\'){i++;continue;}
            if(c=='"'){quoted=!quoted;continue;}
            if(quoted)continue;
            if(c=='{')depth++;
            if(c=='}'&&--depth==0)return data.Substring(start,i-start+1);
        }
        throw new InvalidDataException("详情格式已变动");
    }
    public static void CompleteRosters(Snapshot d,string html){
        Page source;
        try{source=ReadPage(html);}catch{return;} // The visible leaderboard remains usable.
        if(source.value==null || source.value.comps==null || source.tables==null)return;
        var f=source.value.filters;
        if(f!=null){d.BoardRegion=f.region;d.BoardTier=f.tier;d.BoardHours=f.window;}
        // The payload also contains unlisted comps. Only enrich rows actually shown on the board.
        foreach(var t in d.Teams){
            bool missingLink=t.DetailPath==null;
            if(missingLink){
                string mapped;
                t.DetailPath=source.detailPathIds!=null&&source.detailPathIds.TryGetValue(t.Id,out mapped)?mapped:t.Id;
            }
            if(source.detailPathIds!=null&&t.DetailPath!=t.Id){
                var matches=source.detailPathIds.Where(x=>x.Value==t.DetailPath).Select(x=>x.Key).ToArray();
                string path;
                if(t.Id==null&&matches.Length==1)t.Id=matches[0];
                if(matches.Length>1||(matches.Length==1&&matches[0]!=t.Id)||
                   (t.Id!=null&&source.detailPathIds.TryGetValue(t.Id,out path)&&path!=t.DetailPath))
                    throw new InvalidDataException("阵容详情链接与榜单编号不一致");
            }
            if(!Db.ValidLink(t))throw new InvalidDataException("阵容缺少有效编号或详情链接");
            var c=source.value.comps.FirstOrDefault(x=>x.id==t.Id);
            if(c==null||((missingLink||!String.IsNullOrEmpty(c.name))&&c.name!=t.Name))
                throw new InvalidDataException(t.Name+" 阵容编号与榜单名称不一致");
            bool same=c.units!=null&&source.tables.champions!=null&&
                c.units.All(x=>x!=null&&x.champion>=0&&x.champion<source.tables.champions.Length&&source.tables.champions[x.champion]!=null)&&
                c.units.Select(x=>source.tables.champions[x.champion].name).SequenceEqual(t.Units);
            if(!same){
                if(missingLink)throw new InvalidDataException(t.Name+" 阵容编号与英雄名单不一致");
                continue;
            }
            try{
                t.Keys=c.units.Select(x=>source.tables.champions[x.champion].key).ToArray();
                t.TargetStars=c.units.Select(x=>x.star).ToArray();
                t.Loadouts=c.units.Select(x=>(x.items??new int[0]).Select(j=>source.tables.items[j].name).ToArray()).ToArray();
                t.Items=new Dictionary<string,List<string>>();
                for(int u=0;u<t.Units.Length;u++){
                    if(t.Loadouts[u].Length==0)continue;
                    if(!t.Items.ContainsKey(t.Units[u]))t.Items.Add(t.Units[u],new List<string>());
                    t.Items[t.Units[u]].AddRange(t.Loadouts[u]);
                }
            }catch{continue;}
        }
    }
    public static Entry Hero(Snapshot d,string name,string key=null){
        return (!String.IsNullOrEmpty(key)?d.Heroes.FirstOrDefault(x=>String.Equals(x.Key,key,StringComparison.OrdinalIgnoreCase)):null)
            ??d.Heroes.FirstOrDefault(x=>x.Name==name);
    }
    public static string KeyAt(Team t,int i){return t.Keys!=null&&i<t.Keys.Length?t.Keys[i]:null;}
    public static string[] Loadout(Team t,int i){
        if(t.Loadouts!=null && i<t.Loadouts.Length)return t.Loadouts[i];
        List<string> gear;return t.Items.TryGetValue(t.Units[i],out gear)?gear.ToArray():new string[0];
    }
    static Board ConvertBoard(Snapshot d,Tables table,Example b){
        if(b==null || b.units==null || b.units.Any(u=>u.cell==null || u.champion<0 || u.champion>=table.champions.Length))return null;
        var spots=new List<Spot>();
        foreach(var u in b.units){
            var a=table.champions[u.champion];var e=Hero(d,a.name,a.key);
            if(e==null)return null;
            spots.Add(new Spot{Name=e.Name,Key=e.Key,Row=4-u.cell.y,Col=u.cell.x-1,Extra=a.cost==0});
        }
        var board=new Board{Level=b.level??0,Plays=b.play??0,Pieces=spots.ToArray()};
        return board.Valid()?board:null;
    }
    static int PickCell(Entry hero,List<Spot> taken){
        bool tank=hero!=null&&(hero.Role??"").Contains("坦克");
        int range=hero==null?4:hero.Range;
        int[] rows=range>=3?new[]{3,2,1,0}:range==2?new[]{1,0,2,3}:new[]{0,1,2,3};
        int[] cols=tank?new[]{3,2,4,1,5,0,6}:range>=3?new[]{0,6,1,5,2,4,3}:new[]{1,5,2,4,0,6,3};
        return rows.SelectMany(r=>cols.Select(c=>7*r+c)).First(cell=>taken.All(p=>p.Index()!=cell));
    }
    // Preserve source positions for matched units. Never silently substitute a different team.
    static Board Fit(Snapshot d,Team t,Board b){
        var placed=new List<Spot>();var missing=new List<int>();
        var available=b==null?new List<Spot>():b.Pieces.ToList();
        for(int i=0;i<t.Units.Length;i++){
            string name=t.Units[i],key=KeyAt(t,i);
            var hit=available.FirstOrDefault(p=>p.Name==name&&(key==null || p.Key==key || d.Heroes.Count(h=>h.Name==name)==1));
            if(hit==null){missing.Add(i);continue;}
            available.Remove(hit);var piece=hit.Copy();piece.Extra=false;placed.Add(piece);
        }
        placed.AddRange(available.Where(x=>x.Extra).Select(x=>x.Copy()));
        foreach(int i in missing){
            var e=Hero(d,t.Units[i],KeyAt(t,i));
            var p=new Spot{Name=t.Units[i],Key=e==null?null:e.Key,Estimated=true};
            p.Place(PickCell(e,placed));placed.Add(p);
        }
        return new Board{Level=t.Units.Length,Plays=b==null?0:b.Plays,Pieces=placed.ToArray()};
    }
    public static Board Estimate(Snapshot d,Team t){return Fit(d,t,null);}
    public static Guide ReadGuide(Snapshot d,Team t,string html){
        var page=ReadPage(html);var v=page.value;
        if(v==null||v.comp==null||v.comp.id!=t.Id||v.season!=d.Set||v.version!=d.Patch)
            throw new InvalidDataException("站位与榜单的赛季、版本或阵容不同");
        if(v.buildUp==null||v.buildUp.Length==0)throw new NoSampleException();
        var choices=v.buildUp.Select(x=>ConvertBoard(d,page.tables,x)).Where(x=>x!=null)
            .Select(x=>new {Source=x,Layout=Fit(d,t,x)})
            .OrderBy(x=>x.Layout.Pieces.Count(u=>u.Estimated)).ThenBy(x=>x.Source.Pieces.Count(p=>!p.Extra)).ThenBy(x=>Math.Abs(x.Source.Level-t.Units.Length))
            .ThenByDescending(x=>x.Source.Plays).ToArray();
        var end=choices.Select(x=>x.Layout).FirstOrDefault();
        if(end==null||end.Pieces.Count(p=>p.Estimated)>t.Units.Length/2)throw new InvalidDataException("找不到相近的成型阵容");
        var filter=v.filters;
        string scope="详见原站";
        if(filter!=null&&filter.region=="global"&&(filter.tier=="ALL"||filter.tier=="PLATINUM+"))
            scope=(filter.tier=="ALL"?"全球全段位":"全球铂金及以上")+" · "+filter.window+" 小时";
        var g=new Guide{Patch=d.Patch,Day=DateTime.Today.ToString("yyyy-MM-dd"),Scope=scope,
            Early=ConvertBoard(d,page.tables,v.early),Middle=ConvertBoard(d,page.tables,v.middle),Final=end};
        if(!g.Fits(t,d.Patch))throw new InvalidDataException("站位校验未通过");
        return g;
    }
    public static void Carry(Snapshot from,Snapshot to){
        if(from==null||from.Set!=to.Set||from.Patch!=to.Patch)return;
        foreach(var t in to.Teams){
            var old=from.Teams.FirstOrDefault(x=>x.Id==t.Id);
            if(old!=null&&old.Layout!=null&&old.Layout.Fits(t,to.Patch)
               && (old.Keys==null||t.Keys==null||old.Keys.SequenceEqual(t.Keys)))t.Layout=old.Layout;
        }
    }
}
