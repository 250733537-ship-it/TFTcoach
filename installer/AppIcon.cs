using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Collections.Generic;

// Original vector mark, rendered for Windows shortcut and installer sizes.
class AppIcon {
    static void Facet(Graphics g,string hex,params int[] xy){
        var pts=new PointF[xy.Length/2];
        for(int i=0;i<pts.Length;i++)pts[i]=new PointF(xy[2*i],xy[2*i+1]);
        using(var b=new SolidBrush(ColorTranslator.FromHtml("#"+hex)))g.FillPolygon(b,pts);
    }
    static byte[] Frame(int width){
        using(var b=new Bitmap(width,width,PixelFormat.Format32bppArgb))
        using(var g=Graphics.FromImage(b))
        using(var path=new GraphicsPath())
        using(var stream=new MemoryStream()){
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.PixelOffsetMode=PixelOffsetMode.HighQuality;
            g.ScaleTransform(width/256f,width/256f);
            path.AddArc(5,5,108,108,180,90);path.AddArc(143,5,108,108,270,90);
            path.AddArc(143,143,108,108,0,90);path.AddArc(5,143,108,108,90,90);path.CloseFigure();
            using(var baseBrush=new LinearGradientBrush(new Point(40,0),new Point(196,240),
                Color.FromArgb(33,58,83),Color.FromArgb(10,20,38)))g.FillPath(baseBrush,path);
            Facet(g,"C7FFF1",39,83,128,33,217,83,187,100,128,67,69,100);
            Facet(g,"57E7C6",39,83,69,100,69,158,113,183,113,218,39,176);
            Facet(g,"37B79D",143,183,187,158,187,100,217,83,217,176,143,218);
            Facet(g,"FFD789",128,91,167,113,128,135,89,113);
            Facet(g,"FFA952",128,135,167,113,167,143,128,165);
            Facet(g,"FFE8B6",89,113,128,135,128,165,89,143);
            b.Save(stream,ImageFormat.Png);
            return stream.ToArray();
        }
    }
    static void Main(string[] args){
        var sizes=new[]{16,20,24,32,40,48,64,96,128,256};
        var frames=new List<byte[]>();
        using(var writer=new BinaryWriter(File.Create(args[0]))){
            writer.Write((short)0);writer.Write((short)1);writer.Write((short)sizes.Length);
            int offset=6+16*sizes.Length;
            foreach(int s in sizes){
                var bytes=Frame(s);frames.Add(bytes);
                writer.Write((byte)s);writer.Write((byte)s);writer.Write((short)0);
                writer.Write((short)1);writer.Write((short)32);
                writer.Write(bytes.Length);writer.Write(offset);offset+=bytes.Length;
            }
            foreach(var frame in frames)writer.Write(frame);
        }
    }
}
