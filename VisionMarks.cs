using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Threading;

// Look for a short green run on the dark band used over friendly units.
// A bar crossing the board boundary belongs to the bench. Counts are lower bounds.
public sealed class VisionMarks {
    public List<Point> Board=new List<Point>(),Bench=new List<Point>();
    public string[] Items=new string[0],Worn=new string[0];
    internal readonly List<string[]> GearByUnit=new List<string[]>();
    public bool[] Content=new bool[3];
    public bool ItemColumn;
    public int Width,Height;
    public List<int[]> Faces=new List<int[]>();
    void Summarize(byte[] raw){
        // Store only regional color averages. A moved piece needs a strong visual match.
        int scale=Math.Max(3,Height/106);
        foreach(var p in Board.Concat(Bench)){
            int[] values=new int[5*6*3];int k=0;
            for(int y=0;y<6;y++)for(int x=0;x<5;x++){
                int cx=p.X+(x-2)*scale,cy=p.Y+(y+3)*scale;
                for(int a=-2;a<=2;a++)for(int b=-2;b<=2;b++){
                    int px=Math.Max(0,Math.Min(Width-1,cx+a*scale/5)),py=Math.Max(0,Math.Min(Height-1,cy+b*scale/5));
                    int t=(py*Width+px)*4;
                    for(int c=0;c<3;c++)values[k+c]+=raw[t+c];
                }
                for(int c=0;c<3;c++)values[k+c]/=25;
                k+=3;
            }
            Faces.Add(values);
        }
    }
    static bool Green(byte[] data,int k){
        return data[k+1]>110&&data[k]*2<data[k+1]&&data[k+2]*2<data[k+1];
    }
    static bool Dark(byte[] data,int k){
        return data[k]<85&&data[k+1]<69&&data[k+2]<52;
    }
    static bool Details(byte[] data,int w,Rectangle rect){
        if(rect.IsEmpty)return false;
        int low=768,high=0,n=0;
        for(int y=rect.Top;y<rect.Bottom;y+=4)for(int x=rect.Left;x<rect.Right;x+=4){
            int k=(y*w+x)*4,v=data[k]+data[k+1]+data[k+2];
            low=Math.Min(low,v);high=Math.Max(high,v);
            if(high-low>105&&++n>10)return true;
        }
        return false;
    }
    void FindBars(byte[] data,Rectangle board,Rectangle bench,bool video){
        int w=Width,h=Height;
        var outer=Rectangle.Union(board,bench);
        int min=Math.Max(6,h*16/1080),max=Math.Max(24,h*96/1080);
        int above=Math.Max(1,(int)Math.Round(h*.002)),below=Math.Max(2,(int)Math.Round(h*.005));
        for(int y=Math.Max(outer.Top,above);y<Math.Min(outer.Bottom,h-below);y++){
            for(int x=outer.Left;x<outer.Right;x++){
                if(!Green(data,4*(y*w+x)))continue;
                int first=x;
                while(x<outer.Right&&Green(data,4*(y*w+x)))x++;
                int width=x-first;
                if(width<min||width>max)continue;
                int dark=0;
                for(int i=first;i<x;i++)if(Dark(data,4*((y-above)*w+i))&&Dark(data,4*((y+below)*w+i)))dark++;
                if(dark*10<width*6){
                    // Chroma subsampling can move a dark border by a pixel. For replays,
                    // require a second green row and both dark borders around the same bar.
                    if(!video||width<w*.019||width>w*.052||y<=above||y+below+1>=h)continue;
                    int edged=0;
                    for(int i=first;i<x;i++){
                        int k=4*(y*w+i);
                        if(Green(data,k+4*w)&&
                           (Dark(data,k-4*w*above)||Dark(data,k-4*w*(above+1)))&&
                           (Dark(data,k+4*w*below)||Dark(data,k+4*w*(below+1))))edged++;
                    }
                    if(edged*10<width*7)continue;
                }
                var p=new Point((first+x)/2,y);
                var group=bench.Contains(p)?Bench:board.Contains(p)?Board:null;
                if(group==null||group.Count>=14)continue;
                if(group.Any(q=>Math.Abs(q.X-p.X)<max*.64&&Math.Abs(q.Y-p.Y)<max*.35))continue;
                group.Add(p);
            }
        }
        Board=Board.OrderBy(p=>p.Y).ThenBy(p=>p.X).ToList();
        Bench=Bench.OrderBy(p=>p.X).Take(9).ToList();
    }
    public static VisionMarks Inspect(Bitmap pic,HudMap map,Snapshot snap,CancellationToken token,Action<VisionMarks,byte[]> locate=null,byte[] buffer=null,bool video=false){
        var r=new VisionMarks{Width=pic.Width,Height=pic.Height};
        var rects=map.Areas.Skip(5).Take(3).Select(a=>a==null?Rectangle.Empty:a.Pixels(pic.Width,pic.Height)).ToArray();
        var pixels=buffer??HudReader.Bytes(pic);
        for(int i=0;i<3;i++)r.Content[i]=Details(pixels,pic.Width,rects[i]);
        token.ThrowIfCancellationRequested();
        if(r.Content[0]||r.Content[1]){r.FindBars(pixels,rects[0],rects[1],video);
            if(locate!=null)locate(r,pixels);
            r.Summarize(pixels);
            if(r.Board.Count+r.Bench.Count>0)r.Worn=GearIcons.Worn(pixels,r,snap,token);
        }
        if(r.Content[2]&&rects[2].Height>rects[2].Width*7&&rects[2].Height<rects[2].Width*16){
            r.ItemColumn=true;
            r.Items=GearIcons.Read(pixels,pic.Width,pic.Height,rects[2],snap,token);
        }
        return r;
    }
    public Readout Merge(Readout guess){
        var result=guess.Copy();result.Worn=Worn;
        if(!Content[0])result.Board=new string[0];
        if(!Content[1])result.Bench=new string[0];
        if(!Content[2])result.Items=new string[0];
        if(Board.Count>0){result.BoardCount=Board.Count;result.Board=result.Board.Take(Board.Count).ToArray();}
        if(Bench.Count>0){result.BenchCount=Bench.Count;result.Bench=result.Bench.Take(Bench.Count).ToArray();}
        // The dedicated ten-slot rail has stronger evidence than language guesses.
        if(ItemColumn)result.Items=Items;
        return result;
    }
}

// A card must actually disappear. Unreadable text by itself is not a purchase.
sealed class PurchaseTrack {
    public string NewName="";
    public int NewIndex=-1;
    // A persistent sample needs a second independent observation of the offer
    // before it disappeared, plus a verified blank artwork cell afterwards.
    public int VerifiedSlot=-1;
    // Fielding within one sampling interval needs a second board observation.
    public string FieldName="",FieldTrait="";
    public int FieldIndex=-1;
    Readout prior,earlier;
    VisionMarks previous;
    long previousTime,earlierTime;
    sealed class Seen {public string Name;public int[] Face;public long Time;}
    readonly List<Seen> known=new List<Seen>();
    public bool Stable;
    static int Diff(int[] x,int[] y){
        if(x==null||y==null||x.Length==0||x.Length!=y.Length)return 255;
        int total=0;for(int i=0;i<x.Length;i++)total+=Math.Abs(x[i]-y[i]);
        return total/x.Length;
    }
    static bool SameArt(byte[] a,byte[] b){
        if(a.Length!=48||b.Length!=48||a.Max()-a.Min()<45||b.Max()-b.Min()<45)return false;
        // Hover tint changes the brightness of the entire card, and the mouse
        // pointer can cover a few cells. Require the remaining pattern to agree.
        var delta=a.Zip(b,(x,y)=>(int)x-y).ToArray();
        Array.Sort(delta);
        int tint=delta[delta.Length/2];
        return Math.Abs(tint)<=48&&delta.Count(x=>Math.Abs(x-tint)<=18)>=38;
    }
    static string Bought(Readout before,Readout after,long interval){
        bool same=after.Stage!=""&&before.Stage==after.Stage;
        if(!same&&(interval>6500||(before.Stage=="")==(after.Stage=="")))return "";
        if(before.ShopArt==null||after.ShopArt==null){
            // Some clients provide only the OCR fields.
            if(!same||after.Shop.Length<2)return "";
            var changes=Enumerable.Range(0,5).Where(i=>before.Slots[i]!=after.Slots[i]).ToArray();
            return changes.Length==1&&after.Slots[changes[0]]==null?before.Slots[changes[0]]??"":"";
        }
        int lost=-1,stable=0;
        for(int i=0;i<5;i++){
            var l=before.ShopArt[i];var r=after.ShopArt[i];
            if(before.EmptyOffers[i]&&after.EmptyOffers[i])continue;
            if(after.EmptyOffers[i]){
                if(lost!=-1||before.Slots[i]==null||l.Max()-l.Min()<45)return "";
                lost=i;continue;
            }
            if(before.EmptyOffers[i]||before.Slots[i]!=null&&after.Slots[i]!=null&&before.Slots[i]!=after.Slots[i])return "";
            int diff=0;for(int j=0;j<l.Length;j++)diff+=Math.Abs(l[j]-r[j]);
            bool unchanged=before.Slots[i]!=null&&before.Slots[i]==after.Slots[i]&&SameArt(l,r);
            if(diff>l.Length*18&&!unchanged)return "";
            if(unchanged||l.Max()-l.Min()>=45&&diff<l.Length*12)stable++;
        }
        return lost>=0&&stable>=(same?1:2)?before.Slots[lost]:"";
    }
    int Verified(Readout raw,string name,long time){
        if(earlier==null||earlier.ShopArt==null||prior.ShopArt==null||raw.ShopArt==null||
           time-previousTime>5000||previousTime-earlierTime>5000||time<=previousTime||
           prior.Stage==""||earlier.Stage!=prior.Stage||raw.Stage!=prior.Stage||
           prior.Partial||earlier.Partial||raw.Partial||raw.Draft||prior.Draft||earlier.Draft)return -1;
        int unchanged=0,lost=-1;
        for(int i=0;i<5;i++){
            if(!prior.EmptyOffers[i]&&raw.EmptyOffers[i]){
                if(lost>=0||prior.Slots[i]!=name||earlier.Slots[i]!=name||earlier.EmptyOffers[i])return -1;
                var a=earlier.ShopArt[i];var b=prior.ShopArt[i];
                if(!SameArt(a,b)||raw.Slots[i]!=null||!HudReader.BlankArt(raw.ShopArt[i]))return -1;
                lost=i;
            }else if(prior.Slots[i]!=null&&prior.Slots[i]==raw.Slots[i])unchanged++;
        }
        return unchanged>0?lost:-1;
    }
    public void Observe(Snapshot db,Readout raw,VisionMarks current,long time){
        NewName=FieldName=FieldTrait="";NewIndex=FieldIndex=VerifiedSlot=-1;Stable=false;
        // Dragging a piece temporarily replaces all five cards with the sell
        // panel. It is neither a purchase nor a new shop. Bridge one short gap.
        if(prior!=null&&raw.ShopArt!=null&&raw.Slots.All(x=>x==null)&&
           prior.Stage!=""&&raw.Stage==prior.Stage&&time-previousTime<=3000)return;
        Func<Point,Point,bool> same=(a,b)=>Math.Abs(a.X-b.X)<current.Width*.022&&Math.Abs(a.Y-b.Y)<current.Height*.037;
        bool recent=prior!=null&&time-previousTime<=13000&&current.Width==previous.Width&&current.Height==previous.Height;
        bool retained=recent&&previous.Board.All(p=>current.Board.Any(q=>same(p,q)));
        bool board=retained&&current.Board.Count==previous.Board.Count;
        bool bench=recent&&previous.Bench.All(p=>current.Bench.Any(q=>same(p,q)));
        Stable=board&&bench&&previous.Bench.Count==current.Bench.Count;
        known.RemoveAll(s=>time-s.Time>120000);
        bool reserve=board&&bench&&current.Bench.Count==previous.Bench.Count+1;
        bool field=retained&&bench&&current.Board.Count==previous.Board.Count+1&&
              current.Bench.Count==previous.Bench.Count&&raw.Stage!=""&&raw.Stage==prior.Stage&&
              time-previousTime<=6500&&raw.ShopArt!=null&&prior.ShopArt!=null&&prior.TraitPanel.Count>0;
        if((reserve||field)&&
           raw.Gold.HasValue&&prior.Gold.HasValue&&raw.Slots.Length==5&&prior.Slots.Length==5){
            var name=Bought(prior,raw,time-previousTime);
            if(name!=""&&db.Heroes.Any(h=>h.Name==name&&h.Cost>0&&h.Cost==prior.Gold-raw.Gold)){
                VerifiedSlot=Verified(raw,name,time);
                int index=current.Bench.FindIndex(p=>!previous.Bench.Any(q=>same(p,q)));
                if(reserve&&index>=0){
                    known.Add(new Seen{Name=name,Face=current.Faces[current.Board.Count+index],Time=time});
                    NewName=name;NewIndex=index;
                    if(known.Count>16)known.RemoveAt(0);
                }else if(field){
                    var spots=current.Board.Where(p=>!previous.Board.Any(q=>same(p,q))).ToArray();
                    var rules=TraitRules.For(db);
                    foreach(string key in CpuBoard.Support(db,rules,raw,name).Split('、')){
                        int last;
                        if(key==""||spots.Length!=1)continue;
                        bool wasVisible=prior.TraitPanel.TryGetValue(key,out last);
                        if(raw.TraitPanel[key]!=(wasVisible?last+1:rules.Min[key]))continue;
                        FieldName=name;FieldIndex=current.Board.IndexOf(spots[0]);FieldTrait=key;break;
                    }
                }
            }
        }
        earlier=prior;earlierTime=previousTime;previous=current;prior=raw;previousTime=time;
    }
    public bool Apply(Readout value){
        if(previous==null||known.Count==0)return false;
        var board=new List<string>();var bench=new List<string>();
        for(int i=0;i<previous.Faces.Count;i++){
            var found=known.Where(s=>Diff(s.Face,previous.Faces[i])<16).Select(s=>s.Name).Distinct().ToArray();
            if(found.Length==1)(i<previous.Board.Count?board:bench).Add(found[0]);
        }
        // Never append an extra unit beyond the number of observed bars.
        if(board.Count>0)value.Board=board.Concat(value.Board.Except(board)).Take(previous.Board.Count).ToArray();
        if(bench.Count>0)value.Bench=bench.Concat(value.Bench.Except(bench)).Take(previous.Bench.Count).ToArray();
        return board.Count+bench.Count>0;
    }
}

// Match the actual inventory cells to this season's icon catalog. Features are kept in RAM.
static class GearIcons {
    const int N=8,Size=N*N*3;
    class Template {public string Name;public int[] Rgb;}
    static Template[] library;
    static string stamp="";
    static int[] Sample(byte[] raw,int w,int h,double cx,double cy,double side){
        var a=new int[Size];int j=0;
        double step=side*.87/N;
        int radius=Math.Max(0,(int)(step*.35));
        for(int iy=0;iy<N;iy++)for(int ix=0;ix<N;ix++){
            int x=(int)(cx+(ix+.5-N*.5)*step),y=(int)(cy+(iy+.5-N*.5)*step);
            x=Math.Max(radius,Math.Min(w-1-radius,x));y=Math.Max(radius,Math.Min(h-1-radius,y));
            int a0=((y-radius)*w+x-radius)*4,a1=a0+8*radius,a2=a0+8*w*radius,a3=a2+8*radius;
            for(int c=0;c<3;c++)a[j++]=(raw[a0+c]+raw[a1+c]+raw[a2+c]+raw[a3+c])>>2;
        }
        return a;
    }
    static void Build(Snapshot d){
        string key=d.Set+"|"+d.Patch+"|"+d.Gear.Count;
        if(library!=null&&key==stamp)return;
        var all=new List<Template>();
        using(var bundle=Assembly.GetExecutingAssembly().GetManifestResourceStream("icons")){
            if(bundle==null)return;
            using(var zip=new ZipArchive(bundle,ZipArchiveMode.Read)){
                Load(zip,d,all);
            }
        }
        string extra=Path.Combine(Db.Root,"extra-icons.zip");
        if(File.Exists(extra))try{
            using(var file=File.OpenRead(extra))using(var zip=new ZipArchive(file,ZipArchiveMode.Read))Load(zip,d,all);
        }catch{}
        library=all.ToArray();stamp=key;
    }
    static void Load(ZipArchive zip,Snapshot d,List<Template> all){
        foreach(var entry in d.Gear.Where(e=>!String.IsNullOrEmpty(e.Icon))){
            var file=zip.GetEntry(entry.Icon);
            if(file==null||file.Length>393216||all.Any(x=>x.Name==entry.Name))continue;
            try{
                using(var stream=file.Open())
                using(var src=Image.FromStream(stream))
                using(var icon=new Bitmap(32,32,PixelFormat.Format32bppRgb)){
                    using(var g=Graphics.FromImage(icon)){
                        g.InterpolationMode=InterpolationMode.HighQualityBilinear;g.DrawImage(src,new Rectangle(0,0,32,32));
                    }
                    var rgb=Sample(HudReader.Bytes(icon),32,32,16,16,32);
                    all.Add(new Template{Name=entry.Name,Rgb=rgb});
                }
            }catch{}
        }
    }
    public static string[] Read(byte[] pixels,int w,int h,Rectangle rail,Snapshot data,CancellationToken token){
        Build(data);
        if(library==null||library.Length==0)return new string[0];
        var result=new List<string>();
        double side=rail.Width,step=(rail.Height-side)/9;
        for(int slot=0;slot<10;slot++){
            token.ThrowIfCancellationRequested();
            double x=rail.Left+side*.5,y=rail.Top+side*.5+slot*step;
            string matched=Match(pixels,w,h,x,y,side,false);
            if(matched!=null)result.Add(matched);
        }
        return result.ToArray();
    }
    public static string[] Worn(byte[] pixels,VisionMarks marks,Snapshot data,CancellationToken token){
        Build(data);
        if(library==null||library.Length==0)return new string[0];
        var result=new List<string>();double side=marks.Height/45.0;
        foreach(var p in marks.Board.Concat(marks.Bench)){
            token.ThrowIfCancellationRequested();
            int first=result.Count;
            for(int slot=0;slot<3;slot++){
                string match=Match(pixels,marks.Width,marks.Height,p.X+(slot*1.065-1.235)*side,p.Y+.89*side,side,true);
                if(match==null)break;
                result.Add(match);
            }
            marks.GearByUnit.Add(result.GetRange(first,result.Count-first).ToArray());
        }
        return result.ToArray();
    }
    static string Match(byte[] pixels,int w,int h,double x,double y,double side,bool worn){
            int[] scores=Enumerable.Repeat(90*Size,library.Length).ToArray();
            foreach(double scale in new[]{.81,.89,.97,1.05}){
                for(int i=-1;i<=1;i++)for(int j=-1;j<=1;j++){
                    double delta=side*(worn?.067:.042);
                    int[] input=Sample(pixels,w,h,x+i*delta,y+j*delta,side*scale);
                    for(int t=0;t<library.Length;t++){
                        var pattern=library[t].Rgb;int sum=0,best=scores[t];
                        for(int k=0;k<Size&&sum<best;k++)sum+=Math.Abs(input[k]-pattern[k]);
                        if(sum<best)scores[t]=sum;
                    }
                }
            }
            int first=Array.IndexOf(scores,scores.Min());double score=(double)scores[first]/Size;
            scores[first]=int.MaxValue;double second=(double)scores.Min()/Size;
            #if VISION_TEST
            if(score<24&&worn&&second>score*1.33+1)Console.WriteLine((worn?"worn ":"item ")+library[first].Name+" "+score.ToString("F1")+"/"+second.ToString("F1"));
            #endif
            return score<(worn?24:28)&&second>score*(worn?1.33:1.18)+1?library[first].Name:null;
    }
}
