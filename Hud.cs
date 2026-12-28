using System;
using System.Text;
using System.Text.RegularExpressions;
using System.Linq;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Media.Ocr;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using System.Threading.Tasks;
using System.Threading;

public class Roi {
    public double X,Y,W,H;
    public Roi(){}
    public Roi(double x,double y,double w,double h){X=x;Y=y;W=w;H=h;}
    public bool Ok(){return X>=0&&Y>=0&&W>=.006&&H>=.008&&X+W<=1.0001&&Y+H<=1.0001;}
    public Rectangle Pixels(int w,int h){return Rectangle.Intersect(new Rectangle(0,0,w,h),new Rectangle((int)(X*w),(int)(Y*h),Math.Max(1,(int)Math.Round(W*w)),Math.Max(1,(int)Math.Round(H*h))));}
}
public class HudMap {
    public bool AutoHealth=true;
    // Five complete card cells. Their left-aligned names must stay inside the
    // same cell as the artwork used to verify that a purchase occurred.
    static Roi StandardShop(){return new Roi(358d/1440,781d/810,755d/1440,27d/810);}
    public Roi[] Areas=new[]{new Roi(.34,0,.31,.072),new Roi(.482,.791,.078,.065),new Roi(.134,.78,.129,.082),null,StandardShop(),
        new Roi(.196,.26,.608,.379),new Roi(.17,.61,.656,.18),new Roi(.0052,.241,.0235,.493),new Roi(.054,.127,.105,.65)};
    public static readonly string[] Labels={"阶段","金币","等级","生命","商店五格","己方棋盘","备战席","装备区","羁绊栏"};
    static readonly string PathName=Path.Combine(Db.Root,"hud-regions.json");
    public static HudMap Load(){
        try{
            var m=Db.Json().Deserialize<HudMap>(File.ReadAllText(PathName));
            if(m.Areas.Length==5||m.Areas.Length==8)m.Areas=m.Areas.Concat(new HudMap().Areas.Skip(m.Areas.Length)).ToArray();
            var old=m.Areas[4];
            if(old!=null&&old.X==.285&&old.Y==.949&&old.W==.526&&old.H==.05)m.Areas[4]=StandardShop();
            if(m.Areas.Length==Labels.Length&&m.Areas.All(x=>x==null||x.Ok()))return m;
        }catch{}
        return new HudMap();
    }
    public void Save(){Db.Save(PathName,Db.Json().Serialize(this));}
    public static bool DefaultShop(Roi shop){
        var s=StandardShop();
        return shop!=null&&Math.Abs(s.X-shop.X)<.00001&&Math.Abs(s.Y-shop.Y)<.00001&&Math.Abs(s.W-shop.W)<.00001&&Math.Abs(s.H-shop.H)<.00001;
    }
    public HudMap Copy(){return new HudMap{Areas=(Roi[])Areas.Clone(),AutoHealth=AutoHealth};}
}
public class Readout {
    public string Stage="";
    public int? Gold,Level,Hp;
    public int? Xp,NextXp;
    public string[] Augments=new string[0];
    public string[] Chosen=new string[0];
    internal AugmentScan AugmentImage;
    public string PrepStage="";
    public bool Draft {get{return Augments.Length==3;}}
    public string[] Shop=new string[0],Board=new string[0],Bench=new string[0],Items=new string[0];
    public string Mode="Windows OCR",Notice="";
    public int? BoardCount,BenchCount;
    public string[] Worn=new string[0];
    public string[] Slots=new string[5];
    public Dictionary<string,int> TraitPanel=new Dictionary<string,int>();
    public bool ManualTraits;
    public PieceHit[] Locations=new PieceHit[0];
    public int MatchedTraits, Learned, Combatants;
    public int AutoCount;
    public string AutoNote="";
    public string[] BattleRoster=new string[0];
    public int VisualCatalog;
    public bool Verifying;
    internal bool RosterVote;
    public string BoardEvent="";
    public int Tracked,Classified;
    public bool[] EmptyOffers=new bool[5];
    internal byte[][] ShopArt;
    public bool Advanced,Obscured;
    public bool InCombat { get {return Combatants>=2||Advanced;} }
    public bool Partial { get {return InCombat||Obscured;} }
    internal PieceHit[] ConfirmedField(){
        if(!BoardCount.HasValue||Partial||Verifying||Draft)return null;
        var hits=Locations.Where(x=>!x.Reserve&&x.Name!="").ToArray();
        // Do not apply a detected badge to a manually entered or stale roster.
        return hits.Select(p=>p.Name).SequenceEqual(Board)?hits:null;
    }
    internal int FieldRank(string name){
        var hits=ConfirmedField();
        return hits==null?0:hits.Where(x=>x.Name==name).Select(x=>x.Stars).DefaultIfEmpty().Max();
    }
    internal string FieldNames(){
        var hits=ConfirmedField();
        if(hits==null)return string.Join("、",Board);
        return string.Join("、",hits.Select(p=>p.Name+(p.Stars>1?" "+p.Stars+"★":"")));
    }
    public string Equipped(){
        var field=ConfirmedField();
        if(field==null)return "";
        return string.Join("，",field.Where(h=>h.Worn.Length>0).Select(h=>h.Name+" · "+string.Join("、",h.Worn)));
    }
    public string UnitSummary(){
        return "场上"+(BoardCount.HasValue?"约 "+BoardCount+" 个":"")+"  "+(Board.Length==0?"名称未知":FieldNames())+
          "   /   备战"+(BenchCount.HasValue?"约 "+BenchCount+" 个":"")+"  "+(Bench.Length==0?"名称未知":string.Join("、",Bench));
    }
    public bool HasSignal(){return Draft||Stage!=""||Gold.HasValue||Level.HasValue||Hp.HasValue||Shop.Length>0||Board.Length+Bench.Length+Items.Length>0||BoardCount>0||BenchCount>0||TraitPanel.Count>0;}
    public Readout Copy(){return (Readout)MemberwiseClone();}
    public static string Digits(string s){
        return Regex.Replace((s??"").Normalize(NormalizationForm.FormKC),@"\s","").Replace('—','-').Replace('一','-').Replace('–','-').Replace('－','-').Replace('−','-');
    }
    public static string ParseStage(string s){
        var m=Regex.Match(Digits(s),@"(?<!\d)([1-9])-([1-9])(?!\d)");
        return m.Success?m.Value:"";
    }
    public static int? Number(string s,int min,int max){
        s=(s??"").Normalize(NormalizationForm.FormKC).Trim();
        var ms=Regex.Matches(s,@"(?<![\d./])\d{1,3}(?![\d./%])");
        int val;
        if(ms.Count!=1||!int.TryParse(ms[0].Value,out val)||val<min||val>max)return null;
        return val;
    }
    public static int? ParseLevel(string text){
        string s=Digits(text).ToLowerInvariant();
        var a=Regex.Match(s,@"(?:等级|级别|lv\.?|level)(10|11|[1-9])(?![0-9])|(?<![0-9])(10|11|[1-9])级");
        if(a.Success)return int.Parse(a.Groups[1].Value+a.Groups[2].Value);
        return Number(Regex.Replace(text,@"\d+\s*/\s*\d+"," "),1,11);
    }
    public static string[] Names(IEnumerable<Entry> entries,string text,int limit){
        string normalized=(text??"").Normalize(NormalizationForm.FormKC);
        var dict=entries.Select(x=>x.Name).Distinct().OrderByDescending(x=>x.Length).ToArray();
        var output=new List<string>();
        foreach(var token in Regex.Split(normalized,@"[\s、，,;/；|]+")){
            string name=dict.FirstOrDefault(n=>n==token||n.Normalize(NormalizationForm.FormKC)==token);
            if(name!=null)output.Add(name);if(output.Count>=limit)break;
        }
        return output.ToArray();
    }
    public static string ShopName(Snapshot snap,string raw){
        string s=Regex.Replace(Digits(raw),@"[^\u3400-\u9fff]","");
        if(s.Length==0)return null;
        var matches=snap.Heroes.Where(h=>h.Cost>0&&(s==h.Name||(h.Name.Length>=2&&s.Contains(h.Name)))).Select(h=>h.Name).Distinct().OrderByDescending(v=>v.Length).ToArray();
        return matches.FirstOrDefault();
    }
    public string Summary(){
        return "阶段 "+(Stage==""?"—":Stage)+"   金币 "+(Gold.HasValue?Gold.ToString():"—")+"   等级 "+(Level.HasValue?Level.ToString():"—")+"   生命 "+(Hp.HasValue?Hp.ToString():"—");
    }
}
public static class HudReader {
    static OcrEngine cn,en;
    public static Bitmap Resize(Bitmap src,int maxWidth){
        int w=Math.Min(src.Width,maxWidth),h=Math.Max(1,(int)Math.Round((double)src.Height*w/src.Width));
        var dest=new Bitmap(w,h,PixelFormat.Format32bppRgb);
        using(var g=Graphics.FromImage(dest)){g.InterpolationMode=InterpolationMode.HighQualityBilinear;g.DrawImage(src,new Rectangle(0,0,w,h));}
        return dest;
    }
    public static byte[] Bytes(Bitmap bmp){
        var rect=new Rectangle(0,0,bmp.Width,bmp.Height);var data=bmp.LockBits(rect,ImageLockMode.ReadOnly,PixelFormat.Format32bppRgb);
        try{byte[] raw=new byte[bmp.Width*bmp.Height*4];Marshal.Copy(data.Scan0,raw,0,raw.Length);return raw;}finally{bmp.UnlockBits(data);}
    }
    internal static async Task<OcrResult> Run(OcrEngine engine,Bitmap bmp,bool contrast){
        var raw=Bytes(bmp);
        for(int i=0;i<raw.Length;i+=4){
            if(contrast){
                int value=(raw[i]*2+raw[i+1]*5+raw[i+2]*3)/10;
                raw[i]=raw[i+1]=raw[i+2]=(byte)Math.Min(255,Math.Max(0,(191-value)*4));
            }
            raw[i+3]=255;
        }
        using(var sb=SoftwareBitmap.CreateCopyFromBuffer(raw.AsBuffer(),BitmapPixelFormat.Bgra8,bmp.Width,bmp.Height,BitmapAlphaMode.Ignore)){
            return await engine.RecognizeAsync(sb).AsTask().ConfigureAwait(false);
        }
    }
    // Stack normalized crops into a single small OCR image. The original image never becomes a file.
    static async Task<string[]> Areas(Bitmap frame,Roi[] boxes,OcrEngine engine,bool contrast,bool shop){
        int gap=110,w=shop?440:950;
        using(var strip=new Bitmap(w,gap*boxes.Length,PixelFormat.Format32bppRgb)){
            using(var g=Graphics.FromImage(strip)){
                g.Clear(Color.Black);g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                for(int i=0;i<boxes.Length;i++){
                    if(boxes[i]==null)continue;
                    var rect=boxes[i].Pixels(frame.Width,frame.Height);
                    if(rect.Width<2||rect.Height<2)continue;
                    double scale=Math.Min((w-32.0)/rect.Width,88.0/rect.Height);
                    int dw=(int)(rect.Width*scale),dh=(int)(rect.Height*scale);
                    g.DrawImage(frame,new Rectangle((w-dw)/2,gap*i+(gap-dh)/2,dw,dh),rect,GraphicsUnit.Pixel);
                }
            }
            var result=await Run(engine,strip,contrast).ConfigureAwait(false);
            var groups=new string[boxes.Length];
            for(int i=0;i<groups.Length;i++){
                int j=i;
                groups[i]=string.Join(" ",result.Lines.SelectMany(x=>x.Words).Where(x=>(int)((x.BoundingRect.Y+x.BoundingRect.Height*.5)/gap)==j)
                    .OrderBy(x=>x.BoundingRect.X).Select(x=>x.Text));
            }
            return groups;
        }
    }
    static void Stats(Readout r,string[] texts){
        if(r.Stage=="")r.Stage=Readout.ParseStage(texts[0]);
        if(!r.Gold.HasValue)r.Gold=Readout.Number(texts[1],0,999);
        if(!r.Level.HasValue)r.Level=Readout.ParseLevel(texts[2]);
        if(!r.Hp.HasValue)r.Hp=Readout.Number(texts[3],0,250);
    }
    // The name can vanish when OCR misses a frame. Check the artwork independently.
    // Keep only 48 luminance samples per slot for the immediately following observation.
    internal static void InspectOffers(Bitmap frame,Roi shop,Readout r){
        if(shop==null||shop.Y<.075||shop.W<.2||!shop.Ok())return;
        r.ShopArt=new byte[5][];
        for(int i=0;i<5;i++){
            var values=r.ShopArt[i]=new byte[48];
            int n=0;
            for(int y=0;y<6;y++)for(int x=0;x<8;x++){
                var c=frame.GetPixel((int)(frame.Width*(shop.X+shop.W/5*(i+.23+.08*x))),
                                     (int)(frame.Height*(shop.Y-.030-.007*y)));
                values[n++]=(byte)((c.R+c.G+c.B)/3);
            }
            r.EmptyOffers[i]=r.Slots[i]==null&&BlankArt(values);
        }
    }
    internal static bool BlankArt(byte[] values){
        return values!=null&&values.Length==48&&values.Max()<58&&values.Max()-values.Min()<34&&values.Average(v=>(int)v)<36;
    }
    static Roi Standard(int x,int y,int w,int h){return new Roi(x/1440d,y/810d,w/1440d,h/810d);}
    // A three-card panel has three aligned dark text wells. Do not pay for title OCR on the board.
    static bool Dialog(Bitmap b){
        int wells=0;
        for(int i=0;i<3;i++){
            int dark=0;
            for(int x=0;x<7;x++)for(int y=0;y<4;y++){
                var p=b.GetPixel((317+325*i+25*x)*b.Width/1440,(502+14*y)*b.Height/810);
                if(p.R<53&&p.G<54&&p.B<76)dark++;
            }
            if(dark>=20)wells++;
        }
        return wells==3;
    }
    static async Task<bool> ReadDraft(Bitmap frame,Readout result,Snapshot d,CancellationToken token){
        if(cn==null||!Dialog(frame))return false;
        var catalog=AugmentBook.For(d);if(catalog.Cards.Count==0)return false;
        var names=new[]{"","",""};
        var titles=new List<string>[3]{new List<string>(),new List<string>(),new List<string>()};
        // A tight crop avoids the bright vertical card borders. Retry only
        // unresolved slots on this exact frame, including after a reroll.
        foreach(int pass in new[]{0,1,2}){
            token.ThrowIfCancellationRequested();
            var unknown=Enumerable.Range(0,3).Where(i=>names[i]=="").ToArray();
            if(unknown.Length==0)break;
            int w=pass==0?213:pass==1?190:238,h=pass==0?41:pass==1?29:32;
            var boxes=unknown.Select(i=>Standard(394+325*i-w/2,408-h/2,w,h)).ToArray();
            var lines=await Areas(frame,boxes,cn,pass!=2,false).ConfigureAwait(false);
            for(int i=0;i<unknown.Length;i++){
                int slot=unknown[i];titles[slot].Add(lines[i]);names[slot]=catalog.Match(lines[i]);
            }
            if(names.Count(x=>x!="")==2){
                var tiers=catalog.Cards.Where(c=>names.Contains(c.Name)).Select(c=>c.Tier).Distinct().ToArray();
                int slot=Array.IndexOf(names,"");
                if(tiers.Length==1)names[slot]=titles[slot].Select(s=>catalog.Match(s,tiers[0])).FirstOrDefault(s=>s!="")??"";
            }
        }
        var ambiguous=names.Where(n=>n!="").GroupBy(n=>n).Where(g=>g.Count()>1).Select(g=>g.Key).ToArray();
        for(int i=0;i<names.Length;i++)if(ambiguous.Contains(names[i]))names[i]="";
        if(names.Where(s=>s!="").Distinct().Count()<2)return false;
        result.Stage=HudGlyphs.Read(frame,Standard(568,2,39,22),true,true);
        result.Augments=names;result.Obscured=true;result.Mode="海克斯 · 本机 OCR";
        if(names.Contains(""))result.Notice="有一张没读清，先核对再选。";
        return true;
    }
    static async Task<bool> StandardStats(Bitmap b,Readout r,Roi[] boxes,CancellationToken token){
        if(Math.Abs(b.Width/(double)b.Height-16/9d)>.02||cn==null)return false;
        var defaults=new HudMap().Areas;
        if(Enumerable.Range(0,3).Any(i=>boxes[i]==null||boxes[i].Pixels(b.Width,b.Height)!=defaults[i].Pixels(b.Width,b.Height)))return false;
        var crop=new[]{Standard(569,3,38,22),Standard(202,656,40,25),Standard(294,658,55,20),Standard(707,658,37,26),boxes[3]};
        bool contrast=b.Height>=1260;
        var nums=await Areas(b,crop,en??cn,contrast,false).ConfigureAwait(false);
        if(nums.All(string.IsNullOrWhiteSpace))nums=await Areas(b,crop,en??cn,!contrast,false).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        var text=await Areas(b,crop,cn,contrast,false).ConfigureAwait(false);
        if(string.IsNullOrWhiteSpace(text[1]))text=await Areas(b,crop,cn,!contrast,false).ConfigureAwait(false);
        r.Stage=Readout.ParseStage(nums[0]);
        if(r.Stage=="")r.Stage=Readout.ParseStage(text[0].Replace('·','-').Replace('．','-'));
        r.Level=text[1].Contains("级")?Readout.ParseLevel(text[1]):null;
        if(r.Stage==""&&!r.Level.HasValue)return false;
        r.Gold=Readout.Number(nums[3],0,299)??Readout.Number(text[3],0,299);
        if(boxes[3]!=null)r.Hp=Readout.Number(nums[4],0,250)??Readout.Number(text[4],0,250);
        var m=Regex.Match(Readout.Digits(nums[2]),@"^(\d{1,3})/(\d{1,3})$");
        if(m.Success&&r.Level.HasValue){
            int xp=int.Parse(m.Groups[1].Value),next=int.Parse(m.Groups[2].Value);
            if(next>xp&&next<=150&&next%2==0&&xp%2==0){r.Xp=xp;r.NextXp=next;}
        }
        return r.Level.HasValue&&r.Gold.HasValue&&r.Stage!="";
    }
    public static async Task<Readout> Recognize(Bitmap frame,HudMap map,Snapshot snap,CancellationToken token){
        if(cn==null)cn=OcrEngine.TryCreateFromLanguage(new Language("zh-CN"));
        if(en==null)en=OcrEngine.TryCreateFromLanguage(new Language("en-US"));
        if(cn==null&&en==null)throw new Exception("请为 Windows 安装中文或英文 OCR 语言包。");
        HudGlyphs.Prepare(snap);var result=new Readout();var boxes=map.Areas.Take(4).ToArray();
        token.ThrowIfCancellationRequested();
        if(await ReadDraft(frame,result,snap,token).ConfigureAwait(false)){
            if(boxes[3]==null&&map.AutoHealth)result.Hp=HudGlyphs.OwnHealth(frame,true);
            return result;
        }
        if(!await StandardStats(frame,result,boxes,token).ConfigureAwait(false))
            Stats(result,await Areas(frame,boxes,en??cn,true,false).ConfigureAwait(false));
        if(result.Stage==""||!result.Gold.HasValue||!result.Level.HasValue||(!result.Hp.HasValue&&boxes[3]!=null)){
            token.ThrowIfCancellationRequested();
            Stats(result,await Areas(frame,boxes,cn??en,false,false).ConfigureAwait(false));
        }
        if(result.Stage=="")result.Stage=HudGlyphs.Read(frame,boxes[0],true);
        if(!result.Gold.HasValue)result.Gold=Readout.Number(HudGlyphs.Read(frame,boxes[1],false),0,999);
        if(!result.Level.HasValue)result.Level=Readout.Number(HudGlyphs.Read(frame,boxes[2],false),1,11);
        if(boxes[3]==null)result.Hp=map.AutoHealth?HudGlyphs.OwnHealth(frame,false):null;
        else if(!result.Hp.HasValue)result.Hp=Readout.Number(HudGlyphs.Read(frame,boxes[3],false),0,250);
        var shop=map.Areas[4];
        if(shop!=null&&cn!=null){
            token.ThrowIfCancellationRequested();
            bool standard=HudMap.DefaultShop(shop);
            var crops=Enumerable.Range(0,5).Select(i=>standard?Standard(362+i*151,782,113,24):
                new Roi(shop.X+i*shop.W/5,shop.Y,shop.W/5,shop.H)).ToArray();
            var names=(await Areas(frame,crops,cn,true,true).ConfigureAwait(false)).Select(s=>Readout.ShopName(snap,s)).ToArray();
            if(names.Any(x=>x==null)){
                token.ThrowIfCancellationRequested();
                var raw=await Areas(frame,crops,cn,false,true).ConfigureAwait(false);
                for(int i=0;i<5;i++)if(names[i]==null)names[i]=Readout.ShopName(snap,raw[i]);
            }
            for(int i=0;i<5;i++)if(names[i]==null)names[i]=HudGlyphs.Shop(frame,crops[i]);
            result.Slots=names;result.Shop=names.Where(x=>x!=null).ToArray();
            InspectOffers(frame,shop,result);
        }else if(cn==null)result.Notice="缺少中文版 Windows OCR，无法识别商店。";
        try{result.TraitPanel=await TraitRules.For(snap).ReadPanel(frame,map.Areas[8],cn,token).ConfigureAwait(false);}
        catch(OperationCanceledException){throw;}
        catch{result.Notice+=" 羁绊栏未读到，尝试按场上名字推算。";}
        return result;
    }
    public static Bitmap Sample(Snapshot d,int w=1600){
        int h=w*9/16;var bmp=new Bitmap(w,h,PixelFormat.Format32bppRgb);
        using(var g=Graphics.FromImage(bmp)){
            g.Clear(Color.FromArgb(17,29,50));g.ScaleTransform(w/1600f,h/900f);
            using(var fmt=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center})
            using(var font=new Font("Microsoft YaHei UI",27,FontStyle.Bold,GraphicsUnit.Pixel))
            using(var small=new Font("Microsoft YaHei UI",22,FontStyle.Regular,GraphicsUnit.Pixel)){
                g.DrawString("3-2",font,Brushes.White,755,31,fmt);
                g.DrawString("46",font,Brushes.Gold,799,736,fmt);
                g.DrawString("Lv. 6",font,Brushes.White,310,736,fmt);
                g.DrawString("识别测试  /  模拟数据",font,Brushes.LightSeaGreen,800,355,fmt);
                g.DrawString("仅供校准与离线试用",small,Brushes.LightSlateGray,800,416,fmt);
                var names=d.Find("","top4").First().Units;
                int row=0;
                foreach(var pair in TraitRules.For(d).Inferred(d,names.Take(6)).OrderByDescending(x=>x.Value).Take(5))
                    g.DrawString(pair.Value+"  "+pair.Key,small,Brushes.White,96,206+row++*50);
                for(int k=0;k<5;k++){
                    var text=names[k%names.Length];
                    g.DrawString(text,small,Brushes.White,465+k*168,882,fmt);
                }
            }
        }
        return bmp;
    }
}
