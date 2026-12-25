using System;
using System.Text;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Collections.Generic;
using System.Linq;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

internal sealed class RosterIcons {
    sealed class Icon {public string Name;public byte[] Values;}
    readonly List<Icon> icons=new List<Icon>();
    const int N=9;
    internal readonly object Revision=IconBank.Revision;
    public int Size { get{return icons.Select(i=>i.Name).Distinct().Count();} }
    public RosterIcons(Snapshot db){
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("icons"))
        using(var zip=new ZipArchive(stream,ZipArchiveMode.Read)){
            foreach(var entry in db.Heroes.Where(e=>e.Cost>0&&!String.IsNullOrWhiteSpace(e.Icon))){
                var img=zip.GetEntry(entry.Icon);
                using(var raw=img==null?IconBank.OpenSupplement(entry.Icon):img.Open()){
                if(raw==null)continue;
                try{
                using(var src=Image.FromStream(raw))
                using(var b=new Bitmap(32,32,PixelFormat.Format32bppRgb)){
                    using(var g=Graphics.FromImage(b)){
                        g.InterpolationMode=InterpolationMode.HighQualityBilinear;
                        g.DrawImage(src,new Rectangle(0,0,32,32));
                    }
                    icons.Add(new Icon{Name=entry.Name,Values=Sample(HudReader.Bytes(b),32,32,15.5,15.5,32)});
                }
                }catch(ArgumentException){continue;}
                }
            }
        }
    }
    // Ignore the colored border and rank stars. Both samples use BGR byte order.
    static byte[] Sample(byte[] pixels,int w,int h,double x,double y,double size){
        byte[] sample=new byte[N*N*3];int j=0;
        double step=size*.78/N;
        int radius=Math.Max(0,(int)(step*.4));
        for(int v=0;v<N;v++)for(int u=0;u<N;u++){
            int cx=Math.Max(radius,Math.Min(w-radius-1,(int)Math.Round(x+step*(u-4))));
            int cy=Math.Max(radius,Math.Min(h-radius-1,(int)Math.Round(y+step*(v-4.7))));
            for(int c=0;c<3;c++){
                int t=0;
                for(int dy=-radius;dy<=radius;dy++)for(int dx=-radius;dx<=radius;dx++)
                    t+=pixels[4*((cy+dy)*w+cx+dx)+c];
                sample[j++]=(byte)(t/((2*radius+1)*(2*radius+1)));
            }
        }
        return sample;
    }
    internal string Match(byte[] pix,int w,int h,double x,double y,double size){
        int length=N*N*3;
        var scores=Enumerable.Repeat(90*length,icons.Count).ToArray();
        foreach(double scale in new[]{.88,1.0,1.1})for(int i=-1;i<=1;i++)for(int j=-1;j<=1;j++){
            var input=Sample(pix,w,h,x+size*.045*i,y+size*.042*j,size*scale);
            for(int k=0;k<icons.Count;k++){
                var icon=icons[k].Values;int err=0;
                for(int u=0;u<length&&err<scores[k];u++)err+=Math.Abs(input[u]-icon[u]);
                if(err<scores[k])scores[k]=err;
            }
        }
        if(icons.Count==0)return "";
        int best=Array.IndexOf(scores,scores.Min());string name=icons[best].Name;
        double a=scores[best]/(double)length;
        double b=Enumerable.Range(0,icons.Count).Where(j=>icons[j].Name!=name).Select(j=>scores[j]/(double)length).DefaultIfEmpty(90).Min();
#if ICON_TEST
        Console.WriteLine("{0:F1}x{1:F1} {2} {3:F1}/{4:F1}",x,y,name,a,b);
#endif
        return a<=23&&b>a*1.22+2?name:"";
    }
    static bool Paint(byte[] rgb,int k){
        int b=rgb[k],g=rgb[k+1],r=rgb[k+2];
        return r>150&&r>g+50&&g>b+22||b>155&&b>r+62&&g>92&&g>r+30||r>192&&g>192&&b>192;
    }
    static bool Dark(byte[] rgb,int k){return rgb[k]<64&&rgb[k+1]<60&&rgb[k+2]<46;}
    internal static List<Point> Bars(byte[] data,int w,int h){
        var result=new List<Point>();
        int left=(int)(w*.745),right=(int)(w*.969),bottom=(int)(h*.795);
        int delta=Math.Max(1,(int)(h*.003)),least=Math.Max(3,(int)(h*.004));
        // Each damage stripe starts at the same x coordinate and has a dark border.
        for(int y=(int)(h*.196);y<bottom;y++)for(int x=left;x<right;x++){
            int k=4*(y*w+x);
            if(!Paint(data,k)||!Dark(data,k-4*delta))continue;
            if(Paint(data,k-4)||Paint(data,k-4*w))continue;
            int t=1;while(t<.015*h&&Paint(data,k+4*w*t))t++;
            if(t<least||t>.014*h||!Dark(data,k+4*w*(t+1)))continue;
            if(!Dark(data,k-4*w*delta)||!Dark(data,k-4*delta+4*w*(t/2)))continue;
            result.Add(new Point(x,y+t/2));
        }
        return result;
    }
    public string[] Read(byte[] data,int w,int h){
        if(w<h*1.38||h<430)return new string[0];
        var pts=Bars(data,w,h);if(pts.Count>90)return new string[0];
        double tol=Math.Max(2,h*.003);
        var pair=pts.Where(p=>p.X<w-.2*h&&p.X>w-.41*h).SelectMany(a=>
            pts.Where(b=>b.X-a.X>h*.125&&b.X-a.X<h*.214&&Math.Abs(b.Y-a.Y)<h*.01)
            .Select(b=>new{A=a,B=b,L=pts.Where(p=>Math.Abs(p.X-a.X)<tol).OrderBy(p=>p.Y).ToList(),
                R=pts.Count(p=>Math.Abs(p.X-b.X)<tol)}))
            .Where(t=>t.L.Count>=2&&t.R>=2)
            .OrderByDescending(t=>t.L.Count+t.R).FirstOrDefault();
        double scale=pair==null?h/1080.0:(pair.B.X-pair.A.X)/188.0;
        double x=pair==null?w-338*scale:pair.A.X-25.6*scale;
        double y=pair==null?351*scale:pair.L[0].Y-12*scale;
        if(pair==null){
            // In low-resolution streams the narrow bars disappear. Verify the
            // two columns, their height and backing color before testing icons.
            int solid=0;
            for(int q=0;q<7;q++)foreach(int dx in new[]{-22,122,166,310}){
                int k=4*((int)(y+q*49*scale)*w+(int)(x+dx*scale));
                if(k>=0&&k+2<data.Length&&Math.Abs(data[k]-33)<8&&Math.Abs(data[k+1]-32)<8&&Math.Abs(data[k+2]-20)<8)solid++;
            }
            if(solid<21)return new string[0];
        }
        var found=new List<string>();
        foreach(int index in Enumerable.Range(-3,15)){
            double cy=y+index*49*scale;
            if(cy<h*.19||cy>h*.77)continue;
            var name=Match(data,w,h,x,cy,29*scale);
            if(name!="")found.Add(name);
        }
        // Never substitute the opposing (right) column for a missing local column.
        return found.Count>=(pair==null?4:2)?found.ToArray():new string[0];
    }
}
