using System;
using System.IO;
using System.Text;
using System.Drawing;
using System.Linq;
using System.Collections.Generic;

class Pack {
    static void Main(){
        Db.Root=Directory.GetCurrentDirectory();Db.Cache=Path.Combine(Db.Root,"stats-v2.json");
        var db=Db.Read();
        var rows=File.ReadAllLines(@"work\identity\refs.tsv",Encoding.UTF8).Where(l=>l!=""&&!l.StartsWith("#")).Select(l=>l.Split(' ')).ToArray();
        using(var output=new BinaryWriter(File.Create(@"detector\features.bin"),Encoding.UTF8)){
            output.Write("board-v1");output.Write(db.Set);output.Write(rows.Length);
            foreach(var group in rows.GroupBy(q=>q[0])){
                using(var bmp=LiveEngine.Import((File.Exists(@"work\identity\samples\"+group.Key+".png")?@"work\identity\samples\":@"work\yolo\calibration\")+group.Key+".png"))
                using(var frame=HudReader.Resize(bmp,1440)){
                    byte[] rgb=HudReader.Bytes(frame);double ratio=frame.Width/(double)bmp.Width;
                    foreach(var item in group){
                        if(!db.Heroes.Any(z=>z.Name==item[3]&&z.Cost>0))throw new Exception(item[3]);
                        var p=new Point((int)Math.Round(int.Parse(item[1])*ratio),(int)Math.Round(int.Parse(item[2])*ratio));
                        output.Write(item[3]);
                        output.Write(PieceFeatures.Extract(rgb,frame.Width,frame.Height,p,item.Length==5?int.Parse(item[4])*ratio:frame.Height));
                    }
                }
            }
            var icons=File.ReadAllLines(@"work\yolo\badges.txt",Encoding.UTF8).Select(l=>l.Split(' ')).ToArray();
            output.Write(icons.Length);
            foreach(var pair in icons){
                output.Write(pair[0]);
                using(var icon=new Bitmap(@"work\yolo\calibration\t"+pair[1]+".png")){
                    for(int y=-6;y<=6;y++)for(int x=-6;x<=6;x++){
                        int a=0;
                        for(int i=-1;i<=1;i++)for(int j=-1;j<=1;j++)
                            a+=icon.GetPixel((int)((.5+(x+i*.32)/22)*icon.Width),(int)((.5+(y+j*.32)/22)*icon.Height)).A;
                        output.Write((byte)(a/9));
                    }
                }
            }
            Console.WriteLine(rows.Length+" samples, "+rows.Select(x=>x[3]).Distinct().Count()+" visual identities, "+icons.Length+" badges");
        }
    }
}

