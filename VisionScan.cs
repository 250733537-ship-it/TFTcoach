using System;
using System.Threading;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Diagnostics;
using System.Linq;

public sealed class VisionSession:IDisposable {
    public readonly VisionHost Host=new VisionHost();
    readonly int delay;
    readonly Stopwatch clock=Stopwatch.StartNew();
    long next,seenAt=-1;
    string seenTime="",reason="",set;
    Readout last;
    PurchaseTrack track=new PurchaseTrack();
    HudMap layout;
    byte[] thumb;
    readonly CpuBoard cpu;
    public VisionSession(int seconds){delay=seconds;}
    public VisionSession(int seconds,bool yolo,bool video=false):this(seconds){if(yolo)cpu=new CpuBoard{FromRecording=video};}
    public void EnableLearning(){if(cpu!=null&&!cpu.FromRecording)cpu.SaveNewLooks=true;}
    public void PauseLearning(){if(cpu!=null)cpu.BreakContinuity();}
    public bool Label(PieceHit hit,string name,Snapshot db){return cpu!=null&&cpu.Label(hit,name,db);}
    // Generated diagnostic labels are separate from capture and never saved as a game screenshot.
    public static void Trial(Bitmap bmp,Snapshot snap,bool detector=false){
        using(var g=Graphics.FromImage(bmp))
        using(var fill=new SolidBrush(Color.FromArgb(17,29,50)))
        using(var font=new Font("Microsoft YaHei UI",34,FontStyle.Bold,GraphicsUnit.Pixel))
        using(var small=new Font("Microsoft YaHei UI",24,FontStyle.Regular,GraphicsUnit.Pixel)){
            g.ScaleTransform(bmp.Width/1600f,bmp.Height/900f);
            g.FillRectangle(fill,380,280,860,262);
            var names=snap.Find("","top4").First().Units;
            g.DrawString("模拟数据  /  视觉自检",small,Brushes.LightSeaGreen,650,124);
            if(detector){
                g.DrawString("血条自检   ·   场上 4   /   备战席 2   ·   无英雄外观",small,Brushes.White,525,200);
                foreach(var p in new[]{new Point(552,310),new Point(750,310),new Point(965,310),new Point(676,455),new Point(524,594),new Point(737,594)}){
                    g.FillRectangle(Brushes.Black,p.X-32,p.Y-5,63,13);
                    g.FillPolygon(Brushes.Black,new[]{new Point(p.X-43,p.Y+1),new Point(p.X-33,p.Y-10),new Point(p.X-27,p.Y),new Point(p.X-33,p.Y+10)});
                    using(var pen=new Pen(Color.Goldenrod,3)){
                        g.DrawLines(pen,new[]{new Point(p.X-34,p.Y-5),new Point(p.X-39,p.Y),new Point(p.X-34,p.Y+6)});
                    }
                    g.FillRectangle(Brushes.Lime,p.X-28,p.Y-2,56,5);
                    for(int col=1;col<5;col++)g.FillRectangle(Brushes.DarkGreen,p.X-28+col*11,p.Y-2,2,5);
                    g.FillRectangle(Brushes.SteelBlue,p.X-28,p.Y+5,26,2);
                    g.FillEllipse(Brushes.LightSlateGray,p.X-12,p.Y+22,24,24);
                    g.FillEllipse(Brushes.SlateGray,p.X-21,p.Y+48,42,29);
                }
            }else{
                g.DrawString(names[0],font,Brushes.White,455,345);
                g.DrawString(names[1],font,Brushes.White,931,447);
                g.DrawString(names[2],font,Brushes.White,700,632);
            }
            var expected=new[]{"暴风大剑","拳套"};
            using(var stream=System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("icons")){
                if(stream==null)return;
                using(var zip=new System.IO.Compression.ZipArchive(stream,System.IO.Compression.ZipArchiveMode.Read)){
                    for(int i=0;i<expected.Length;i++){
                        var item=snap.Gear.FirstOrDefault(e=>e.Name==expected[i]);if(item==null)continue;
                        var z=zip.GetEntry(item.Icon);if(z==null)continue;
                        using(var raw=z.Open())using(var img=Image.FromStream(raw))g.DrawImage(img,new Rectangle(10,219+i*45,34,34));
                    }
                }
            }
        }
    }
    public void Dispose(){if(cpu!=null)cpu.Dispose();Host.Dispose();}
    public void Forget(){Reset();}
    public void Suspend(){Host.Unload();Reset();}
    void Reset(){if(cpu!=null)cpu.Reset();track=new PurchaseTrack();last=null;thumb=null;seenAt=-1;next=0;reason="";}
    static void Pieces(Graphics g,Bitmap source,System.Collections.Generic.List<Point> pieces,Rectangle box,bool bench){
        int n=pieces.Count,rows=!bench&&n>4?2:1,columns=(n+rows-1)/rows;
        int tile=Math.Min(box.Width/columns,(int)(box.Height*.83/rows));
        int side=(int)Math.Round(source.Height*.126),height=(int)Math.Round(side*1.17);
        for(int j=0;j<n;j++){
            var pt=pieces[j];int col=j%columns,row=j/columns;
            var area=Rectangle.Intersect(new Rectangle(0,0,source.Width,source.Height),
                new Rectangle(pt.X-side/2,pt.Y+side/15,side,height));
            if(area.Width<2||area.Height<2)continue;
            var target=new Rectangle(box.X+(box.Width-tile*columns)/2+col*tile+2,box.Y+row*(box.Height/rows),tile-4,(int)(tile*1.17));
            g.DrawImage(source,target,area,GraphicsUnit.Pixel);
        }
    }
    public static Bitmap Panels(Bitmap source,HudMap map,VisionMarks marks=null){
        var result=new Bitmap(928,544,PixelFormat.Format32bppRgb);
        using(var g=Graphics.FromImage(result))
        using(var font=new Font("Microsoft YaHei UI",21,FontStyle.Bold,GraphicsUnit.Pixel)){
            g.Clear(Color.FromArgb(10,18,30));g.InterpolationMode=InterpolationMode.HighQualityBilinear;
            var boxes=new[]{new Rectangle(0,32,700,344),new Rectangle(0,408,700,136),new Rectangle(706,32,222,512)};
            for(int i=0;i<3;i++){
                var box=boxes[i];var r=map.Areas[i+5];
                g.DrawString(HudMap.Labels[i+5],font,Brushes.LightSkyBlue,box.X+8,box.Y-32);
                if(r==null||marks!=null&&!marks.Content[i])continue;
                if(marks!=null&&i==0&&marks.Board.Count>0){Pieces(g,source,marks.Board,box,false);continue;}
                if(marks!=null&&i==1&&marks.Bench.Count>0){Pieces(g,source,marks.Bench,box,true);continue;}
                if(marks!=null&&i==2&&marks.ItemColumn)continue;
                var crop=r.Pixels(source.Width,source.Height);
                if(crop.Width<2||crop.Height<2)continue;
                double factor=Math.Min((double)box.Width/crop.Width,(double)box.Height/crop.Height);
                int w=(int)Math.Round(crop.Width*factor),h=(int)Math.Round(crop.Height*factor);
                var target=new Rectangle(box.X+(box.Width-w)/2,box.Y+(box.Height-h)/2,w,h);
                g.DrawImage(source,target,crop,GraphicsUnit.Pixel);
            }
        }
        return result;
    }
    // Only a tiny downsample survives a frame. Re-check even stationary scenes after a minute.
    static byte[] Mini(Bitmap pic){using(var x=HudReader.Resize(pic,64))return HudReader.Bytes(x);}
    static bool Similar(byte[] a,byte[] b){
        if(a==null||b.Length!=a.Length)return false;
        int changed=0,sum=0;
        for(int i=0;i<a.Length;i+=4){
            int dif=Math.Abs(a[i]-b[i])+Math.Abs(a[i+1]-b[i+1])+Math.Abs(a[i+2]-b[i+2]);
            sum+=dif;if(dif>54)changed++;
        }
        return changed<6&&sum<a.Length;
    }
    Readout Current(Readout raw){
        var r=raw.Copy();string note=reason;
        if(last!=null&&clock.ElapsedMilliseconds-seenAt<60000){
            r.Board=last.Board;r.Bench=last.Bench;r.Items=last.Items;r.Worn=last.Worn;r.BoardCount=last.BoardCount;r.BenchCount=last.BenchCount;
            r.Mode=last.Mode;
            note="视觉 "+seenTime+" · "+(r.Board.Length+r.Bench.Length+r.Items.Length==0?"未确认名称，可校准区域。":(r.BoardCount.HasValue||r.BenchCount.HasValue?"按血条估算数量，名称请核对。":"名称为候选，请核对。"))+
                (reason==""?"":" "+reason);
        }
        if(track.Apply(r))note+=" 已结合购牌变化。";
        if(note!="")r.Notice=(raw.Notice+" "+note).Trim();
        return r;
    }
    public Readout Read(Bitmap frame,HudMap map,Snapshot snap,Readout raw,CancellationToken token){
        return Read(frame,map,snap,raw,token,null);
    }
    internal Readout Read(Bitmap frame,HudMap map,Snapshot snap,Readout raw,CancellationToken token,byte[] pixels){
        token.ThrowIfCancellationRequested();
        if(cpu!=null)return cpu.Read(frame,map,snap,raw,token,pixels);
        string id=snap.Set.ToString();
        if(layout!=map||set!=id){Reset();layout=map;set=id;}
        long now=clock.ElapsedMilliseconds;
        
        if(map.Areas.Skip(5).Take(3).All(x=>x==null)){reason="三个视觉区域都已禁用";Host.Unload();return Current(raw);}
        var marks=VisionMarks.Inspect(frame,map,snap,token,null,pixels);
        track.Observe(snap,raw,marks,now);
        var found=marks.Merge(new Readout{Mode="OCR + 图标"});
        if(now<next){
            if(last!=null&&track.Stable){
                last.Worn=marks.Worn;
                if(marks.ItemColumn||!marks.Content[2])last.Items=marks.Items;
                if(!marks.Content[0])last.Board=new string[0];
                if(!marks.Content[1])last.Bench=new string[0];
            }else{
                last=found;seenAt=now;seenTime=DateTime.Now.ToString("HH:mm:ss");thumb=null;
            }
            if(Host.Running){
                var load=CardLoad.Read();
                if(load.Free>=0&&load.Free<1100){Host.Unload();reason="可用显存不足，视觉已卸载";thumb=null;}
            }
            return Current(raw);
        }
        next=now+delay*1000L;
        reason="";
        var gpu=CardLoad.Read();
        if(gpu.Free>=0&&gpu.Free<1100)Host.Unload();
        if(!marks.Content[0]&&!marks.Content[1]&&(!marks.Content[2]||marks.ItemColumn)){
            if(Host.Running)Host.Unload();
            last=found;seenTime=DateTime.Now.ToString("HH:mm:ss");seenAt=now;thumb=null;return Current(raw);
        }
        reason=gpu.Hold(Host.Running);
        if(reason!=""){
            last=found;seenTime=DateTime.Now.ToString("HH:mm:ss");seenAt=now;thumb=null;return Current(raw);
        }
        try{
            using(var pic=Panels(frame,map,marks)){
                var preview=Mini(pic);
                if(last!=null&&track.Stable&&now-seenAt<45000&&Similar(thumb,preview)){
                    last.Worn=marks.Worn;
                    if(marks.ItemColumn)last.Items=marks.Items;
                    return Current(raw);
                }
                var cfg=Host.Open(token);
                token.ThrowIfCancellationRequested();
                var value=LocalSight.Scan(cfg,Host.Key,pic,snap,new Readout(),token,true,marks);
                token.ThrowIfCancellationRequested();
                found=marks.Merge(value);found.Mode="OCR + Qwen3-VL";
                thumb=preview;
            }
        }catch(OperationCanceledException){throw;}
        catch(Exception ex){
            token.ThrowIfCancellationRequested();
            thumb=null;
            if(ex.Message!="识别输出不完整"){Host.Unload();next=clock.ElapsedMilliseconds+45000;}
            reason="已保留血条与图标结果。"+ex.GetBaseException().Message;
        }
        last=found;seenTime=DateTime.Now.ToString("HH:mm:ss");seenAt=clock.ElapsedMilliseconds;
        return Current(raw);
    }
}
