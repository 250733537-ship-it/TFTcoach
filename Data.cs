using System;
using System.Text;
using System.Text.RegularExpressions;
using System.Linq;
using System.Net;
using System.IO;
using System.Globalization;
using System.Web.Script.Serialization;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Reflection;

public class Team {
    public string Name, Plan, Tier, Id, DetailPath;
    public string[] Units, Traits, Keys;
    public int[] TargetStars;
    public string[][] Loadouts;
    public Guide Layout;
    public Dictionary<string,List<string>> Items=new Dictionary<string,List<string>>();
    public double Avg, Top4, Win;
    public int Games;
    public string Search(){return Name+" "+Plan+" "+string.Join(" ",Units)+" "+string.Join(" ",Traits)+" "+string.Join(" ",Items.Values.SelectMany(v=>v));}
    public string Gear(){return string.Join("\n",Items.Select(i=>i.Key+"   "+string.Join(" · ",i.Value)));}
    public string Stats(){return string.Format("前四 {0:0.##}%    登顶 {1:0.##}%    均名 {2:F2}    {3:N0} 场",Top4,Win,Avg,Games);}
}
public class Entry { public string Name, Info, Detail,Key,Icon,Role; public int Cost,Range; }
public class Snapshot {
    public int Set;
    public string Patch, CN, Time, SourceDay, Scope;
    public string BoardRegion, BoardTier;
    public int BoardHours;
    public List<Team> Teams=new List<Team>();
    public List<Entry> Heroes=new List<Entry>(), Gear=new List<Entry>();
    public IEnumerable<Team> Find(string q,string sort) {
        var rows=Teams.Where(x=>Db.Has(x.Search(),q));
        return sort=="win"? rows.OrderByDescending(x=>x.Win) : sort=="avg"? rows.OrderBy(x=>x.Avg) : sort=="games"? rows.OrderByDescending(x=>x.Games):rows.OrderByDescending(x=>x.Top4);
    }
    public string Summary(){return "S"+Set+"  ·  OP.GG "+Patch+"  /  国服资料 "+CN+"  ·  "+Teams.Count+" 套阵容";}
    public void Check() {
        if(Set<1||!Regex.IsMatch(Patch,@"^\d+\.\d+[a-z]?$")||String.IsNullOrEmpty(CN)||Teams.Count<5||Heroes.Count<30||Gear.Count<20||
            Teams.Any(t=>t.Avg<1||t.Avg>8||t.Win<0||t.Top4>100||t.Win>t.Top4||t.Games<1||t.Units.Length<4||t.Units.Length>16||t.Name.Length>60||!Db.ValidLink(t))||
            Teams.Select(t=>t.Id).Distinct().Count()!=Teams.Count||!Teams.Any(t=>t.Items.Count>0)) throw new Exception("数据不完整或格式有变化");
        DateTime.Parse(Time);DateTime.Parse(SourceDay);
        foreach(var t in Teams)if(t.Layout!=null&&!t.Layout.Fits(t,Patch))t.Layout=null;
    }
}
public class Catalog {
    public string version,season;
    public class Record {public string displayName,price,skillName,races,jobs,skillIntroduce,englishName,name,formula,effect,hero_EN_name,chessRole,attackRange,imagePath;}
    public List<Record> data;
}
public static class Db {
    public static string Root=AppDomain.CurrentDomain.BaseDirectory;
    public static string Cache=Path.Combine(Root,"stats-v2.json");
    public const string Site="https://op.gg/zh-cn/tft/meta-trends/comps";
    public const string Tencent="https://game.gtimg.cn/images/lol/act/img/tft/js/";
    // The detail route may be a readable slug. The stable deck ID still identifies the roster.
    const string CompLink=@"href=""/zh-cn/tft/meta-trends/comps/([^""?#]+)(?:[?#][^""]*)?""";
    static bool IsId(string id){return Regex.IsMatch(id??"",@"\A[a-f0-9]{32}\z");}
    public static bool ValidLink(Team t){
        var path=t.DetailPath??t.Id;
        return IsId(t.Id)&&path.Length<=128&&Regex.IsMatch(path,@"\A[a-z0-9]+(?:-[a-z0-9]+)*\z")&&(!IsId(path)||path==t.Id);
    }
    public static string DetailUrl(Snapshot d,Team t){
        if(!ValidLink(t))throw new InvalidDataException("阵容链接或编号无效");
        string url=Site+"/"+(t.DetailPath??t.Id);
        // Without the board's filters the detail page can default to a smaller, empty sample.
        if(d.BoardHours<=0||d.BoardHours>720||String.IsNullOrEmpty(d.BoardRegion)||String.IsNullOrEmpty(d.BoardTier))return url;
        return url+"?region="+Uri.EscapeDataString(d.BoardRegion)+"&tier="+Uri.EscapeDataString(d.BoardTier)+"&window="+d.BoardHours;
    }
    public static JavaScriptSerializer Json(){return new JavaScriptSerializer{MaxJsonLength=12000000};}
    public static bool Has(string text,string q){return Regex.Split(q.Trim(),@"[\s,，、]+").All(s=>text.IndexOf(s,StringComparison.OrdinalIgnoreCase)>=0);}
    public static Snapshot Read(){
        foreach(var file in new[]{Cache,Cache+".bak","embedded"}){
            try{
                using(var stream=file=="embedded"?Assembly.GetExecutingAssembly().GetManifestResourceStream("seed"):File.OpenRead(file))
                using(var r=new StreamReader(stream)){var db=Json().Deserialize<Snapshot>(r.ReadToEnd());db.Check();return db;}
            }catch{}
        }
        throw new Exception("未找到可用数据，请联网同步");
    }
    public static void Save(string file,string json) {
        string temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            File.WriteAllText(temp,json,new UTF8Encoding(false));
            if(File.Exists(file))File.Replace(temp,file,file+".bak");else File.Move(temp,file);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
    public static string Request(string url,string body=null,string token=""){
        var req=(HttpWebRequest)WebRequest.Create(url);
        req.Proxy=null;req.Timeout=body==null?18000:110000;req.ReadWriteTimeout=req.Timeout;
        req.AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate;
        req.UserAgent="TFTCoach/1.0";
        if(body!=null){
            req.AllowAutoRedirect=false;
            req.Method="POST";req.ContentType="application/json; charset=utf-8";
            if(token!="")req.Headers["Authorization"]="Bearer "+token;
            var raw=Encoding.UTF8.GetBytes(body);
            using(var w=req.GetRequestStream())w.Write(raw,0,raw.Length);
        }
        using(var resp=(HttpWebResponse)req.GetResponse()){
            if(resp.StatusCode!=HttpStatusCode.OK) throw new Exception("服务暂不可用 "+(int)resp.StatusCode);
            // StreamReader may return a short body without throwing when the server resets a connection.
            using(var r=new StreamReader(resp.GetResponseStream(),new UTF8Encoding(false),false)){
                var sb=new StringBuilder();var buf=new char[8192];int count;
                while((count=r.Read(buf,0,buf.Length))>0){sb.Append(buf,0,count);if(sb.Length>9000000)throw new Exception("数据过大");}
                string text=sb.ToString();
                if(body==null&&resp.ContentLength>0&&Encoding.UTF8.GetByteCount(text)<resp.ContentLength)
                    throw new IOException("下载中断，数据不完整");
                return text.TrimStart('\uFEFF');
            }
        }
    }
    // One retry for a dropped public data download. Model POSTs never pass through here.
    public static string Download(string url,string source){
        for(int attempt=0;;attempt++){
            try{return Request(url);}
            catch(Exception ex){
                var web=ex as WebException;
                bool retry=ex is IOException||web!=null&&(
                    web.Status==WebExceptionStatus.Timeout||web.Status==WebExceptionStatus.ConnectFailure||
                    web.Status==WebExceptionStatus.ReceiveFailure||web.Status==WebExceptionStatus.ConnectionClosed||
                    web.Status==WebExceptionStatus.NameResolutionFailure||web.Status==WebExceptionStatus.KeepAliveFailure);
                if(attempt!=0||!retry)throw new IOException(source+"读取失败，"+ex.GetBaseException().Message);
                System.Threading.Thread.Sleep(700);
            }
        }
    }
    static string Plain(string s){return Regex.Replace(WebUtility.HtmlDecode(Regex.Replace(s??"","<[^>]*>"," ")),@"\s+"," ").Trim();}
    static double Num(string s){return double.Parse(s,CultureInfo.InvariantCulture);}
    static long Order(string s){var m=Regex.Match(s,@"^(\d+)\.(\d+)([a-z]?)$");return long.Parse(m.Groups[1].Value)*1000000+long.Parse(m.Groups[2].Value)*100+(m.Groups[3].Value+" ").First()-32;}
    static int IntValue(string s){int i;return int.TryParse(s,out i)?i:0;}
    public static Snapshot Parse(string page,string chess,string gear) {
        var db=new Snapshot{Time=DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")};
        var title=Regex.Match(page,@"第(\d+)赛季[^<]{1,80}?（(\d+\.\d+[a-z]?)版本）");
        if(!title.Success)throw new Exception("无法读取 OP.GG 赛季或版本");
        db.Set=int.Parse(title.Groups[1].Value);db.Patch=title.Groups[2].Value;
        var day=Regex.Match(page,@"(\d{4})年(\d+)月(\d+)日更新");
        if(!day.Success)throw new Exception("缺少统计日期");
        db.SourceDay=new DateTime(int.Parse(day.Groups[1].Value),int.Parse(day.Groups[2].Value),int.Parse(day.Groups[3].Value)).ToString("yyyy-MM-dd");
        db.Scope=Regex.Match(page,@"最近\d+小时[^，。<]{1,35}?段位").Value;
        if(db.Scope=="")db.Scope="统计范围请查原站";
        var c=Json().Deserialize<Catalog>(chess);var e=Json().Deserialize<Catalog>(gear);
        if(c.season!=e.season||c.version!=e.version||!c.season.EndsWith(".S"+db.Set))
            throw new Exception("两站赛季或国服资料不同步，等待下一次检查");
        db.CN=c.version;
        foreach(var x in c.data.Where(x=>!string.IsNullOrEmpty(x.displayName)))
            db.Heroes.Add(new Entry{Name=x.displayName,Key=x.hero_EN_name,Cost=IntValue(x.price),Range=IntValue(x.attackRange),Role=x.chessRole,Icon="champions_"+x.name,Info=x.price+" 费   "+x.races+" "+x.jobs,Detail=x.skillName+"   "+Plain(x.skillIntroduce)});
        foreach(var x in e.data.Where(x=>!string.IsNullOrEmpty(x.name))){
            var recipe=string.Join(" + ",(x.formula??"").Split(',').Where(s=>s.Length>0).Select(s=>e.data.Where(z=>z.englishName==s).Select(z=>z.name).FirstOrDefault()??s));
            db.Gear.Add(new Entry{Name=x.name,Icon="equip_"+Path.GetFileName(x.imagePath??""),Key=x.englishName,Info=recipe,Detail=Plain(x.effect)});
        }
        // Each rendered row also has an expand chevron with the same label.
        // Share links are optional, so use the row controls as the inventory.
        const string rowMarker="data-tft-comp-toggle=\"row\"";
        int rows=Regex.Matches(page,rowMarker).Count;
        var heads=Regex.Matches(page,@"<[^<>]*\baria-label=""展开阵容: ([^""]+)""[^<>]*>");
        for(int row=0;row<heads.Count;row++){
            var head=heads[row];
            if(rows>0&&!head.Value.Contains(rowMarker))continue;
            int start=head.Index+head.Length,limit=row+1<heads.Count?heads[row+1].Index:page.Length;
            string part=page.Substring(start,limit-start);
            var paths=Regex.Matches(part,CompLink).Cast<Match>().Select(x=>x.Groups[1].Value).Distinct().ToArray();
            var ids=Regex.Matches(part,@"(?:\?|&(?:amp;)?)deckId=([^&#""]+)").Cast<Match>().Select(x=>x.Groups[1].Value).Distinct().ToArray();
            string name=WebUtility.HtmlDecode(head.Groups[1].Value);
            if(paths.Length==0&&ids.Length==0){
                if(rows==0)continue;
                throw new InvalidDataException(name+" 缺少阵容编号和链接");
            }
            if(paths.Length>1||ids.Length>1)throw new InvalidDataException(name+" 同一行的阵容编号或链接不一致");
            string path=paths.FirstOrDefault();
            string id=ids.FirstOrDefault()??(IsId(path)?path:null);
            if(id!=null&&!IsId(id))throw new InvalidDataException(name+" 阵容编号格式异常");
            int end=part.IndexOf("平均名次",StringComparison.Ordinal);
            if(end<0||end>130000)throw new InvalidDataException(name+" 缺少统计列");
            string raw=part.Substring(0,end);
            string visible=" "+Plain(part.Substring(0,Math.Min(part.Length,end+6000)))+" ";
            var m=Regex.Match(visible,@"平均名次 ([\d.]+) 挑选率 [\d.]+%? 胜率 ([\d.]+)% 前四率 ([\d.]+)% 场 ([\d,]+)");
            if(!m.Success)throw new InvalidDataException(name+" 统计列已变动");
            var t=new Team{Name=name,Id=id,DetailPath=path,Avg=Num(m.Groups[1].Value),Win=Num(m.Groups[2].Value),Top4=Num(m.Groups[3].Value),Games=int.Parse(m.Groups[4].Value.Replace(",",""))};
            t.Plan=Regex.Match(visible,@"(追三星|快速升级|标准运营|慢搜) ?\d* ?(简单|标准|困难)?").Value;
            var labels=Regex.Matches(raw,"(aria-label|alt)=\"([^\"]*)\"").Cast<Match>().Select(a=>WebUtility.HtmlDecode(a.Groups[2].Value)).ToList();
            t.Tier=labels.FirstOrDefault()??"";
            t.Traits=labels.Where(a=>Regex.IsMatch(a,@"^\d+ ")).ToArray();
            var units=new List<string>();string unit=null;
            for(int i=1;i+1<labels.Count;i++){
                string a=labels[i];
                if(a==""||a.Contains("★")||Regex.IsMatch(a,@"^\d+ "))continue;
                if(labels[i+1]=="" && visible.Contains(" "+a+" ")){unit=a;units.Add(a);}
                else if(unit!=null&&a==labels[i+1]){
                    if(!t.Items.ContainsKey(unit))t.Items.Add(unit,new List<string>());
                    t.Items[unit].Add(a);i++;
                }
            }
            t.Units=units.ToArray();
            db.Teams.Add(t);
        }
        if(rows>0&&rows!=db.Teams.Count)
            throw new InvalidDataException("榜单有 "+rows+" 行，仅识别到 "+db.Teams.Count+" 行");
        Formations.CompleteRosters(db,page);
        if(db.Teams.Any(t=>t.DetailPath==null))throw new InvalidDataException("无法核对没有详情链接的阵容编号");
        if(db.Teams.Select(t=>t.DetailPath).Distinct().Count()!=db.Teams.Count)
            throw new InvalidDataException("榜单中有重复的阵容链接");
        db.Check();return db;
    }
    public static void Compare(Snapshot old,Snapshot db){
        if(old!=null&&(db.Set<old.Set||db.Set==old.Set&&(Order(db.Patch)<Order(old.Patch)||Order(db.CN)<Order(old.CN))||String.CompareOrdinal(db.SourceDay,old.SourceDay)<0))
            throw new Exception("上游返回较旧版本");
    }
    public static Snapshot Update(){
        var op=Task.Run(()=>Download(Site,"OP.GG 榜单"));
        var hero=Task.Run(()=>Download(Tencent+"chess.js","腾讯英雄资料"));
        var item=Task.Run(()=>Download(Tencent+"equip.js","腾讯装备资料"));
        try{Task.WaitAll(op,hero,item);}
        catch(AggregateException ex){throw new IOException(String.Join(" / ",ex.Flatten().InnerExceptions.Select(x=>x.Message)));}
        var db=Parse(op.Result,hero.Result,item.Result);
        if((DateTime.Today-DateTime.Parse(db.SourceDay)).TotalDays>2)throw new Exception("来源统计日期早于两天前");
        Snapshot old=null;try{old=Read();}catch{}
        Compare(old,db);Formations.Carry(old,db);
        Save(Cache,Json().Serialize(db));return db;
    }
}



