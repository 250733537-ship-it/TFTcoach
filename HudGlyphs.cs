using System;
using System.Linq;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Collections.Generic;

// Sparse HUD text may be skipped by line OCR. Match high-contrast shapes only inside calibrated regions.
public static class HudGlyphs {
    class Shape{
        public string Text;public byte[] Pixels;public double Ratio;
    }
    static string catalog;
    static List<Shape> words=new List<Shape>(),digits=new List<Shape>(),healthDigits=new List<Shape>();
    static Rectangle Bounds(bool[,] mask,int a,int b){
        int x0=b,y0=mask.GetLength(1),x1=-1,y1=-1;
        for(int x=a;x<b;x++)for(int y=0;y<mask.GetLength(1);y++)if(mask[x,y]){
            x0=Math.Min(x0,x);x1=Math.Max(x1,x);y0=Math.Min(y0,y);y1=Math.Max(y1,y);
        }
        return x1<0?Rectangle.Empty:Rectangle.FromLTRB(x0,y0,x1+1,y1+1);
    }
    static bool[,] Mask(Bitmap source,Rectangle r,int threshold){
        var data=source.LockBits(r,ImageLockMode.ReadOnly,PixelFormat.Format32bppRgb);
        try{
            var mask=new bool[r.Width,r.Height];var row=new byte[r.Width*4];
            for(int y=0;y<r.Height;y++){
                System.Runtime.InteropServices.Marshal.Copy(IntPtr.Add(data.Scan0,y*data.Stride),row,0,row.Length);
                for(int x=0;x<r.Width;x++)mask[x,y]=row[4*x+2]*3+row[4*x+1]*6+row[4*x]>threshold*10;
            }
            return mask;
        }finally{source.UnlockBits(data);}
    }
    static Shape Encode(bool[,] m,Rectangle box,bool word){
        if(box.Width==0||box.Height==0)return null;
        int w=word?48:14,h=20;
        var pix=new byte[w*h];
        for(int y=0;y<h;y++)for(int x=0;x<w;x++){
            int hits=0;
            for(int yy=0;yy<2;yy++)for(int xx=0;xx<2;xx++){
                if(m[box.Left+((x*4+xx*2+1)*box.Width)/(w*4),box.Top+((y*4+yy*2+1)*box.Height)/(h*4)])hits++;
            }
            pix[y*w+x]=(byte)hits;
        }
        return new Shape{Pixels=pix,Ratio=box.Width/(double)box.Height};
    }
    static void Add(Font font,string text,bool isWord,List<Shape> extra=null){
        using(var b=new Bitmap(isWord?260:55,54,PixelFormat.Format32bppRgb)){
            using(var g=Graphics.FromImage(b)){
                g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                g.Clear(Color.Black);g.DrawString(text,font,Brushes.White,1,1,StringFormat.GenericTypographic);
            }
            var mask=Mask(b,new Rectangle(0,0,b.Width,b.Height),140);
            var v=Encode(mask,Bounds(mask,0,b.Width),isWord);
            if(v!=null){v.Text=text;(extra??(isWord?words:digits)).Add(v);}
        }
    }
    public static void Prepare(Snapshot data){
        string key=data.Set+"."+data.CN;
        if(key==catalog)return;
        words.Clear();digits.Clear();
        foreach(var family in new[]{"Microsoft YaHei UI","Arial","Segoe UI","Calibri"})
        foreach(var style in new[]{FontStyle.Bold,FontStyle.Regular})
        using(var f=new Font(family,27,style,GraphicsUnit.Pixel)){
            foreach(char c in "0123456789")Add(f,c.ToString(),false);
            if(family=="Microsoft YaHei UI")foreach(string n in data.Heroes.Where(q=>q.Cost>0).Select(q=>q.Name).Distinct())Add(f,n,true);
        }
        // The player's large badge uses heavier numerals than the shop HUD.
        healthDigits.Clear();healthDigits.AddRange(digits);
        foreach(var family in new[]{"Tahoma","Arial Black"})
        foreach(var style in new[]{FontStyle.Bold,FontStyle.Regular})
        using(var f=new Font(family,27,style,GraphicsUnit.Pixel))
            foreach(char c in "0123456789")Add(f,c.ToString(),false,healthDigits);
        catalog=key;
    }
    static string Find(Shape s,bool word,List<Shape> samples=null){
        if(s==null)return null;
        double best=10,second=10;string text=null;
        foreach(var a in samples??(word?words:digits)){
            double aspect=Math.Abs(Math.Log(a.Ratio/s.Ratio));
            if(aspect>(word?.19:.38))continue;
            int total=0,diff=0;
            for(int i=0;i<s.Pixels.Length;i++){int l=s.Pixels[i],r=a.Pixels[i];diff+=Math.Abs(l-r);total+=l+r;}
            double error=diff/(double)Math.Max(1,total)+.10*aspect;
            if(error<best){
                if(a.Text!=text)second=best;
                best=error;text=a.Text;
            }else if(a.Text!=text&&error<second)second=error;
        }
        return best<(word?.29:.25)&&second-best>(word?.018:.013)?text:null;
    }
    public static string Shop(Bitmap source,Roi area){
        var box=area.Pixels(source.Width,source.Height);
        foreach(int val in new[]{175,130,207}){
            var mask=Mask(source,box,val);
            var bound=Bounds(mask,0,box.Width);if(bound.Height<9)continue;
            string hit=Find(Encode(mask,bound,true),true);if(hit!=null)return hit;
        }
        return null;
    }
    static List<Rectangle> Parts(bool[,] mask){
        var list=new List<Rectangle>();int w=mask.GetLength(0),start=-1;
        for(int x=0;x<=w;x++){
            bool bright=false;
            if(x<w)for(int y=0;y<mask.GetLength(1);y++)if(mask[x,y]){bright=true;break;}
            if(bright&&start<0)start=x;
            if(!bright&&start>=0){
                var r=Bounds(mask,start,x);if(r.Width>=2&&r.Height>=1)list.Add(r);start=-1;
            }
        }
        return list;
    }
    // Only the player's large badge has two long gold bars at this spacing.
    // Its row moves with rank. Never use the smaller opponent labels or names.
    internal static int? OwnHealth(Bitmap source,bool dim){
        double scale=source.Height/1440d;
        if(scale<.65||Math.Abs(source.Width/(double)source.Height-16/9d)>.015)return null;
        int cx=source.Width-(int)Math.Round(148*scale),top=source.Height/8;
        int side=(int)Math.Round(21*scale);
        var strip=new Rectangle(cx-side,top,2*side,source.Height*2/3);
        var gold=new bool[strip.Height];var dark=new bool[strip.Height];var row=new byte[strip.Width*4];
        var scan=source.LockBits(strip,ImageLockMode.ReadOnly,PixelFormat.Format32bppRgb);
        try{
            for(int y=0;y<strip.Height;y++){
                System.Runtime.InteropServices.Marshal.Copy(IntPtr.Add(scan.Scan0,y*scan.Stride),row,0,row.Length);
                int count=0,background=0;
                for(int i=0;i<row.Length;i+=4){
                    int b=row[i],g=row[i+1],r=row[i+2];
                    if(g<40&&r<43&&b<52)background++;
                    if(dim?r>=43&&g>=34&&r+2>=g&&g>b*1.07&&r>b*1.16:
                        r>85&&g>69&&r>g*1.06&&g>b*1.26&&r>b*1.55)count++;
                }
                gold[y]=count>=strip.Width*(dim?.54:.77);
                dark[y]=background>=strip.Width*.8;
            }
        }finally{source.UnlockBits(scan);}
        var centers=new List<int>();
        int gap=(int)Math.Round(46*scale);
        for(int y=1;y+gap+1<gold.Length;y++){
            if(!gold[y]||!gold[y+gap]&&!gold[y+gap-1]&&!gold[y+gap+1])continue;
            int halfGap=y+gap/2,margin=(int)Math.Round(15*scale);
            if(!dark[halfGap-margin]||!dark[halfGap+margin])continue;
            int mid=top+halfGap;
            if(centers.Count==0||mid-centers.Last()>3*scale)centers.Add(mid);
        }
        int? result=null;
        foreach(int cy in centers){
            int half=(int)Math.Round(29*scale),height=(int)Math.Round(16*scale);
            var crop=new Rectangle(cx-half,cy-height,2*half,2*height);
            var votes=new List<int>();
            foreach(int threshold in dim?new[]{54,57,60,62,69,82}:new[]{116,121,125,143,170,193}){
                var mask=Mask(source,crop,threshold);
                // The leader's glowing portrait can bleed into the right edge.
                var chars=Parts(mask).Where(p=>p.Height>5*scale&&!(p.Right==2*half&&p.Left-half>17*scale&&p.Height>24*scale)).ToArray();
                if(chars.Length<1||chars.Length>3||chars.Any(p=>p.Height<17*scale||p.Height>24*scale||
                    Math.Abs(p.Top+p.Bottom-2*height)>7*scale||p.Width<6*scale||p.Width>19*scale))continue;
                if(Math.Abs(chars.First().Left+chars.Last().Right-2*half)>8*scale)continue;
                var nums=chars.Select(p=>Find(Encode(mask,p,false),false,healthDigits)).ToArray();
                if(nums.Any(s=>s==null)||nums[0]=="0"&&nums.Length>1)continue;
                int n=int.Parse(String.Concat(nums));
                if(n<=250)votes.Add(n);
            }
            if(votes.Count<2||votes.Distinct().Count()!=1)continue;
            if(result.HasValue)return null;
            result=votes[0];
        }
        return result;
    }
    public static string Read(Bitmap source,Roi area,bool stage,bool dim=false){
        if(area==null)return "";
        var box=area.Pixels(source.Width,source.Height);
        foreach(int threshold in dim?new[]{59,51,68}:new[]{174,135,211}){
            var mask=Mask(source,box,threshold);
            var parts=Parts(mask);
            if(stage){
                for(int i=1;i+1<parts.Count;i++){
                    var a=parts[i-1];var b=parts[i];var c=parts[i+1];
                    if(a.Height<8||Math.Abs(a.Height-c.Height)>a.Height*.30||Math.Abs(a.Y-c.Y)>a.Height*.30||b.Width<b.Height||b.Height>a.Height*.43||
                      b.Y<a.Y+a.Height*.2||b.Y>a.Y+a.Height*.85||c.Left-a.Right>2*a.Height)continue;
                    var l=Find(Encode(mask,a,false),false);var r=Find(Encode(mask,c,false),false);
                    if(l!=null&&r!=null&&l!="0"&&r!="0")return l+"-"+r;
                }
            }else{
                var nums=parts.Where(x=>x.Height>=8).ToArray();if(nums.Length==0||nums.Length>3)continue;
                var found=nums.Select(b=>Find(Encode(mask,b,false),false)).ToArray();
                if(found.All(x=>x!=null))return string.Concat(found);
            }
        }
        return "";
    }
}
