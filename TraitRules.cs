using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Threading;
using System.Threading.Tasks;
using Windows.Media.Ocr;
using Counts=System.Collections.Generic.Dictionary<string,int>;

public sealed class TraitRules {
    public int Set;
    public string CN;
    public Counts Min=new Counts();
    static readonly object gate=new object();
    static TraitRules cached;
    static string PathName{get{return Path.Combine(Db.Root,"traits-v1.json");}}
    bool Fits(Snapshot d){return Set==d.Set&&CN==d.CN;}
    bool Valid(Snapshot d){
        return Fits(d)&&Min!=null&&Min.Count>=12&&Min.Count<240&&
            Min.All(x=>x.Key.Length>0&&x.Key.Length<30&&x.Value>0&&x.Value<=30);
    }
    public static TraitRules For(Snapshot d){
        lock(gate){
            if(cached!=null&&cached.Fits(d))return cached;
            foreach(string source in new[]{PathName,"embedded"}){
                try{
                    using(var f=source=="embedded"?Assembly.GetExecutingAssembly().GetManifestResourceStream("traits"):File.OpenRead(source))
                    using(var r=new StreamReader(f)){
                        var found=Db.Json().Deserialize<TraitRules>(r.ReadToEnd());
                        if(found.Valid(d))return cached=found;
                    }
                }catch{}
            }
            return cached=new TraitRules{Set=d.Set,CN=d.CN};
        }
    }
    public class Catalog {
        public string version,season;
        public class Row {public string name;public Dictionary<string,string> level;}
        public Row[] data;
    }
    public static TraitRules Parse(Snapshot db,params string[] sources){
        var rules=new TraitRules{Set=db.Set,CN=db.CN};
        foreach(var json in sources){
            var book=Db.Json().Deserialize<Catalog>(json);
            if(book.version!=db.CN||!book.season.EndsWith(".S"+db.Set)||book.data.Length==0)throw new Exception("羁绊赛季不一致");
            foreach(var row in book.data){
                if(row.level==null||row.level.Count==0)continue;
                int low=row.level.Keys.Select(k=>int.Parse(k)).Min();
                rules.Min[row.name]=low;
            }
        }
        if(!rules.Valid(db))throw new Exception("羁绊门槛数据不完整");
        return rules;
    }
    public static bool Sync(Snapshot db){
        if(For(db).Min.Count>0)return true;
        try{
            var a=Task.Run(()=>Db.Request(Db.Tencent+"race.js"));var b=Task.Run(()=>Db.Request(Db.Tencent+"job.js"));
            Task.WaitAll(a,b);
            var rules=Parse(db,a.Result,b.Result);
            Db.Save(PathName,Db.Json().Serialize(rules));lock(gate)cached=rules;return true;
        }catch{return false;}
    }
    public static Counts Target(Team team){
        var counts=new Counts();
        foreach(var line in team.Traits??new string[0]){
            var m=Regex.Match(line??"",@"^\s*(\d{1,2})\s+([^\s·]+)");
            if(m.Success)counts[m.Groups[2].Value]=int.Parse(m.Groups[1].Value);
        }
        return counts;
    }
    public Counts Inferred(Snapshot db,IEnumerable<string> board){
        var counts=new Counts();
        foreach(var name in board.Distinct()){
            // If two forms share a display name, count only their common traits.
            var variants=db.Heroes.Where(h=>h.Name==name&&h.Cost>0).Select(h=>
                Regex.Split(Regex.Replace(h.Info??"",@"^.*?费\s*",""),@"[,，、\s]+").Where(Min.ContainsKey).Distinct()).ToArray();
            if(variants.Length==0)continue;
            foreach(var n in variants[0].Where(x=>variants.All(v=>v.Contains(x)))){
                int old;counts.TryGetValue(n,out old);counts[n]=old+1;
            }
        }
        return counts.Where(x=>x.Value>=Min[x.Key]).ToDictionary(x=>x.Key,x=>x.Value);
    }
    public Counts Active(Snapshot d,Readout r){
        var counts=r.ManualTraits?new Counts():Inferred(d,r.Board);
        foreach(var x in r.TraitPanel){
            int min;
            if(!Min.TryGetValue(x.Key,out min))continue;
            if(x.Value>=min&&x.Value<=30)counts[x.Key]=x.Value;else counts.Remove(x.Key);
        }
        return counts;
    }
    public Counts Manual(string text,out bool invalid){
        var values=new Counts();invalid=false;
        string s=text.Normalize(NormalizationForm.FormKC);
        s=Regex.Replace(s,@"(?<!\S)(\d{1,2})\s+(?=[^\s\d])","$1");
        foreach(var part in Regex.Split(s.Trim(),@"[\s,，、;；|]+")){
            if(part=="")continue;
            string key=Min.Keys.OrderByDescending(k=>k.Length).FirstOrDefault(k=>
                Regex.IsMatch(part,"^(?:[0-9]{0,2}"+Regex.Escape(k)+"|"+Regex.Escape(k)+"[0-9]{1,2})$",RegexOptions.IgnoreCase));
            if(key==null){invalid=true;continue;}
            var num=Regex.Replace(part,Regex.Escape(key),"",RegexOptions.IgnoreCase);
            int n=num.Length==0?Min[key]:int.Parse(num);
            if(n<Min[key]||n>30){invalid=true;continue;}
            values[key]=n;
        }
        return values;
    }
    public static string Show(Counts counts){
        return string.Join("、",counts.OrderByDescending(x=>x.Value).ThenBy(x=>x.Key,StringComparer.Ordinal).Select(x=>x.Value+" "+x.Key));
    }
    static string Clean(string s){
        return Regex.Replace(s.Normalize(NormalizationForm.FormKC).ToUpperInvariant(),@"[^\u3400-\u9fff0-9A-Z/&]","");
    }
    public async Task<Counts> ReadPanel(Bitmap src,Roi region,OcrEngine engine,CancellationToken ct){
        var values=new Counts();
        if(region==null||engine==null||Min.Count==0)return values;
        var box=region.Pixels(src.Width,src.Height);
        if(box.Width<15||box.Height<20)return values;
        int h=Math.Min(1750,(int)OcrEngine.MaxImageDimension);
        double scale=Math.Min(560.0/box.Width,Math.Min(3.8,(double)h/box.Height));
        int w=(int)Math.Round(box.Width*scale);h=(int)Math.Round(box.Height*scale);
        if(w<16||h<16)return values;
        using(var strip=new Bitmap(w,h,PixelFormat.Format32bppRgb)){
            using(var g=Graphics.FromImage(strip)){
                g.InterpolationMode=InterpolationMode.HighQualityBilinear;
                g.DrawImage(src,new Rectangle(0,0,w,h),box,GraphicsUnit.Pixel);
            }
            ct.ThrowIfCancellationRequested();
            var result=await HudReader.Run(engine,strip,false).ConfigureAwait(false);
            var words=result.Lines.SelectMany(l=>l.Words).ToArray();
            var keys=Min.Keys.OrderByDescending(x=>x.Length).ToArray();
            foreach(var line in result.Lines){
                var all=line.Words.OrderBy(a=>a.BoundingRect.X).ToArray();
                if(all.Length==0)continue;
                string s=Clean(string.Concat(all.Select(a=>a.Text)));
                string key=keys.FirstOrDefault(k=>s.Contains(Clean(k)));
                if(key==null)continue;
                int start=s.IndexOf(Clean(key),StringComparison.Ordinal),count;
                var before=s.Substring(0,start);
                // Only the current number to the LEFT of the name counts. Never read the breakpoints below it.
                if(!int.TryParse(before,out count)){
                    var b=all[0].BoundingRect;
                    var number=words.Where(a=>a.BoundingRect.Right<=b.Left&&a.BoundingRect.Right>=b.Left-b.Height*2.1&&
                        Math.Abs(a.BoundingRect.Y-b.Y)<b.Height*.95&&Regex.IsMatch(a.Text,@"^\d{1,2}$"))
                        .OrderByDescending(a=>a.BoundingRect.Right).FirstOrDefault();
                    if(number==null||!int.TryParse(number.Text,out count)){
                        // The count sits vertically centered between the title and its breakpoint row.
                        // Keep this crop to the left of both rows so their numbers cannot be mistaken for it.
                        double textHeight=all.Max(a=>a.BoundingRect.Height);
                        double left=Math.Max(0,b.Left-2.18*textHeight),right=b.Left-.41*textHeight;
                        double top=Math.Max(0,b.Top-.2*textHeight),bottom=Math.Min(h,b.Top+1.89*textHeight);
                        if(right-left<12||bottom-top<18)continue;
                        var numberArea=new Roi((box.Left+left/scale)/src.Width,(box.Top+top/scale)/src.Height,
                            (right-left)/scale/src.Width,(bottom-top)/scale/src.Height);
                        if(!int.TryParse(HudGlyphs.Read(src,numberArea,false),out count))continue;
                    }
                }
                if(count>0&&count<=30)values[key]=count;
            }
        }
        return values;
    }
}
