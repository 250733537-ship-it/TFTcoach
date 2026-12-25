using System;
using System.Linq;
using System.IO;
using System.Drawing;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using System.Text;

public sealed class PieceHit {
    internal byte[] Vector,Anchor;
    public string Proof="";
    public int X,Y;
    public bool Reserve,FromDetector;
    public string Candidate="",Name="",Support="";
    public double Similarity,Gap;
}

// Features are normalized, local gradients plus color. No saved RGB crops.
// The detector supplies the origin. Ignore the health bar and downweight the item rail.
internal static class PieceFeatures {
    const int W=11,H=15,D=12;
    public const int Length=W*H*D;
    public static byte[] Extract(byte[] rgb,int w,int h,Point p,double refHeight=0){
        const int cols=4*W,rows=4*H;
        var thumb=new int[(cols+2)*(rows+2)*3];
        double unit=(refHeight>0?refHeight:h)/540.0;
        for(int y=0;y<rows+2;y++){
            int cy=Math.Max(0,Math.Min(h-1,(int)Math.Round(p.Y+(y+5)*unit)));
            for(int x=0;x<cols+2;x++){
                int cx=Math.Max(0,Math.Min(w-1,(int)Math.Round(p.X+(x-cols/2-1)*unit)));
                int j=4*(cy*w+cx),k=3*(y*(cols+2)+x);
                for(int c=0;c<3;c++)thumb[k+c]=rgb[j+c];
            }
        }
        var v=new float[Length];var result=new byte[Length];
        for(int y=0;y<rows;y++)for(int x=0;x<cols;x++){
            int k=3*((y+1)*(cols+2)+x+1),j=(y/4*W+x/4)*D;
            int mx=0,my=0,mag=0;
            for(int c=0;c<3;c++){
                int dx=thumb[k+3+c]-thumb[k-3+c],dy=thumb[k+3*(cols+2)+c]-thumb[k-3*(cols+2)+c];
                int m=dx*dx+dy*dy;
                if(m>mag){mag=m;mx=dx;my=dy;}
            }
            double angle=Math.Atan2(my,mx)*6/Math.PI+6;
            int bin=(int)angle;float t=(float)(angle-bin),energy=(float)Math.Min(165,Math.Sqrt(mag));
            v[j+bin%6]+=energy*(1-t);v[j+(bin+1)%6]+=energy*t;
            for(int c=0;c<3;c++){
                int diff=thumb[k+c]-thumb[k+(c+1)%3];
                v[j+6+2*c+(diff<0?1:0)]+=Math.Abs(diff)*Math.Min(1,energy/40f)*.56f;
            }
        }
        for(int j=0;j<Length;j+=D){
            double a=0;for(int i=0;i<D;i++)a+=v[j+i]*v[j+i];
            double scale=242/Math.Sqrt(85000+a);
            for(int i=0;i<D;i++)result[j+i]=(byte)Math.Round(v[j+i]*scale);
        }
        return result;
    }
    public static double Score(byte[] a,byte[] b,int sx,int sy){
        double ab=0,aa=0,bb=0;
        for(int y=2;y<H-1;y++)for(int x=1;x<W-1;x++){
            int j=(y*W+x)*D,k=j+D*(sy*W+sx);
            int weight=(x>=3&&x<=7?3:1)*(y>=4&&y<=10?3:1);
            int c=0,l=0,r=0;
            for(int i=0;i<D;i++){int u=a[j+i],v=b[k+i];c+=u*v;l+=u*u;r+=v*v;}
            ab+=weight*c;aa+=weight*l;bb+=weight*r;
        }
        return ab/Math.Sqrt(1+aa*bb)-.009*(Math.Abs(sx)+Math.Abs(sy));
    }
    public static double Similarity(byte[] a,byte[] b){
        double best=Score(a,b,0,0);
        for(int i=-1;i<=1;i++)for(int j=-1;j<=1;j++)
            if(i!=0||j!=0)best=Math.Max(best,Score(a,b,i,j));
        return best;
    }
}
internal sealed class FeatureBook {
    internal sealed class Ref {public string Name;public byte[] Vector;}
    internal List<Ref> Pieces=new List<Ref>();
    public readonly Dictionary<string,float[]> Badges=new Dictionary<string,float[]>();
    public int Set,LocalCount;
    public FeatureBook(){
        using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream("features"))
        using(var f=new BinaryReader(s,Encoding.UTF8)){
            if(f.ReadString()!="board-v1")throw new InvalidDataException("特征库格式有误");
            Set=f.ReadInt32();int n=f.ReadInt32();
            for(int i=0;i<n;i++)Pieces.Add(new Ref{Name=f.ReadString(),Vector=f.ReadBytes(PieceFeatures.Length)});
            n=f.ReadInt32();
            for(int i=0;i<n;i++)Badges[f.ReadString()]=f.ReadBytes(169).Select(x=>(float)x).ToArray();
        }
        foreach(var v in Badges.Values)Normalize(v);
        // Optional locally trained exemplars. Keep the built-in model usable on cache damage.
        try{
            string path=Path.Combine(Db.Root,"local-looks.bin");
            if(!File.Exists(path)||new FileInfo(path).Length>512*1024)return;
            using(var f=new BinaryReader(File.OpenRead(path),Encoding.UTF8)){
                if(f.ReadString()!="local-looks-v1"||f.ReadInt32()!=Set)return;
                int count=f.ReadInt32();if(count<1||count>128)return;
                var extra=new List<Ref>();
                for(int i=0;i<count;i++){
                    var entry=new Ref{Name=f.ReadString(),Vector=f.ReadBytes(PieceFeatures.Length)};
                    if(entry.Name.Length>40||entry.Vector.Length!=PieceFeatures.Length)return;
                    extra.Add(entry);
                }
                if(f.BaseStream.Position!=f.BaseStream.Length)return;
                Pieces.AddRange(extra);LocalCount=count;
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}catch(FormatException){}
    }
    static double Normalize(float[] v){
        float avg=v.Average();double total=0;
        for(int j=0;j<v.Length;j++){v[j]-=avg;total+=v[j]*v[j];}
        float norm=(float)Math.Sqrt(total+1);for(int j=0;j<v.Length;j++)v[j]/=norm;
        return norm;
    }
    public void Panel(Bitmap frame,byte[] rgb,Snapshot db,HudMap map,Readout r){
        var roi=map.Areas[8];if(roi==null||db.Set!=Set)return;
        int w=frame.Width,h=frame.Height;
        if((double)w/h<1.4||h<400)return;
        var rules=TraitRules.For(db);
        double d=h/1080.0;
        // Use the icon rail only at its standard HUD location. Custom calibration keeps OCR.
        if(Math.Abs(roi.X-.054)>.001||Math.Abs(roi.Y-.127)>.001)return;
        HudGlyphs.Prepare(db); // OCR may be unavailable on a new Windows installation.
        for(int row=0;row<10;row++){
            double cy=(283+row*53)*d,cx=82*d;
            if(cy>h*.753)break;
            var area=new Roi(105*d/w,(cy-d*12)/h,27*d/w,24*d/h);
            int count;
            if(!int.TryParse(HudGlyphs.Read(frame,area,false),out count)){
                using(var enlarged=new Bitmap(48,48,System.Drawing.Imaging.PixelFormat.Format32bppRgb)){
                    using(var g=Graphics.FromImage(enlarged))
                        g.DrawImage(frame,new Rectangle(0,0,48,48),area.Pixels(w,h),GraphicsUnit.Pixel);
                    if(!int.TryParse(HudGlyphs.Read(enlarged,new Roi(0,0,1,1),false),out count))continue;
                }
            }
            if(count<1||count>11)continue;
            var scores=new Dictionary<string,double>();var vec=new float[169];
            foreach(int sz in new[]{24,26})foreach(int dx in new[]{0,-4,-8,4})for(int dy=-2;dy<=2;dy++){
                int a=0;
                for(int y=-6;y<=6;y++)for(int x=-6;x<=6;x++){
                    int xx=(int)Math.Round(cx+d*(dx+x*sz/22.0)-.5),yy=(int)Math.Round(cy+d*(dy+y*sz/22.0)-.5);
                    int j=4*(yy*w+xx);
                    vec[a++]=-(rgb[j]+2*rgb[j+1]+rgb[j+2])*.25f;
                }
                if(Normalize(vec)<230)continue;
                foreach(var pair in Badges){
                    double score=0;
                    for(int i=0;i<169;i++)score+=vec[i]*pair.Value[i];
                    double prev;scores.TryGetValue(pair.Key,out prev);if(score>prev)scores[pair.Key]=score;
                }
            }
            var top=scores.OrderByDescending(q=>q.Value).Take(2).ToArray();
            if(top.Length<2)continue;
            string key=top[0].Key;
#if DETECTOR_TEST
            Console.WriteLine("badge "+row+" "+count+" "+key+" "+top[0].Value.ToString("F2")+" "+top[1].Key+" "+top[1].Value.ToString("F2"));
#endif
            int min;
            if(top[0].Value<.69||top[0].Value-top[1].Value<.085||!rules.Min.TryGetValue(key,out min)||count<min)continue;
            if(!r.TraitPanel.ContainsKey(key))r.TraitPanel[key]=count;
        }
    }
}
