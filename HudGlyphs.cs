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
    static List<Shape> words=new List<Shape>(),digits=new List<Shape>();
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
    static void Add(Font font,string text,bool isWord){
        using(var b=new Bitmap(isWord?260:55,54,PixelFormat.Format32bppRgb)){
            using(var g=Graphics.FromImage(b)){
                g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                g.Clear(Color.Black);g.DrawString(text,font,Brushes.White,1,1,StringFormat.GenericTypographic);
            }
            var mask=Mask(b,new Rectangle(0,0,b.Width,b.Height),140);
            var v=Encode(mask,Bounds(mask,0,b.Width),isWord);
            if(v!=null){v.Text=text;(isWord?words:digits).Add(v);}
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
        catalog=key;
    }
    static string Find(Shape s,bool word){
        if(s==null)return null;
        double best=10,second=10;string text=null;
        foreach(var a in word?words:digits){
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
    public static string Read(Bitmap source,Roi area,bool stage){
        if(area==null)return "";
        var box=area.Pixels(source.Width,source.Height);
        foreach(int threshold in new[]{174,135,211}){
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
