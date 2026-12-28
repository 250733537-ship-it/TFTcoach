using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;

// powershell -File .\build.ps1 -TestLearning -OutDir work\learn-tests
// Use synthetic inputs and a fresh, isolated database. Never open user captures.
internal class AutoLearnTests {
    static readonly byte[] appearance=Pattern(1);
    static byte[] Pattern(int seed){
        var v=new byte[PieceFeatures.Length];new Random(seed).NextBytes(v);return v;
    }
    static void Check(bool ok,string label){
        if(!ok)throw new Exception(label);
        Console.WriteLine("OK "+label);
    }
    static Readout View(bool paid,bool field){
        var r=new Readout{Stage="3-3",Gold=paid?18:20,Level=5,
            Slots=new[]{paid?null:"卢锡安","艾希","安妮","伊莉丝","格雷福斯"},
            EmptyOffers=new[]{paid,false,false,false,false}};
        r.ShopArt=Enumerable.Range(0,5).Select(i=>Enumerable.Range(0,48)
            .Select(k=>(byte)(i==0&&paid?12:55+((k*43+i)%170))).ToArray()).ToArray();
        r.TraitPanel["主唱"]=2;
        if(field)r.TraitPanel["爵士乐"]=2;
        return r;
    }
    static PieceHit Piece(int x,bool reserve){
        return new PieceHit{X=x,Y=reserve?540:350,FromDetector=true,Reserve=reserve,Vector=appearance};
    }
    static void Feed(Snapshot db,PurchaseTrack purchases,AutoLearning learn,AutoLooks book,Readout r,long now,params PieceHit[] units){
        var hits=units.ToList();
        var marks=new VisionMarks{Width=1440,Height=810};
        foreach(var p in hits){
            (p.Reserve?marks.Bench:marks.Board).Add(new Point(p.X,p.Y));
            marks.Faces.Add(new[]{60,40,20});
        }
        purchases.Observe(db,r,marks,now);
        learn.Observe(db,book,r,hits,purchases,1440,810,now);
    }
    static void Case(Snapshot db,string mode){
        AutoLooks.Forget(db,null);
        var book=new AutoLooks(db);var learn=new AutoLearning();var track=new PurchaseTrack();
        var board=Piece(712,false);var bench=Piece(345,true);var field=Piece(422,false);
        var first=View(false,false);var before=View(false,false);
        var after=View(true,mode=="field");var check=View(true,mode=="field");
        if(mode=="single-read")first.Slots[0]=null;
        if(mode=="reroll")after.Slots[1]="安妮";
        if(mode=="wrong-cost")after.Gold=check.Gold=15;
        if(mode=="ocr-only")after.EmptyOffers[0]=false;
        if(mode=="round")after.Stage=check.Stage="3-4";
        if(mode=="no-art")before.ShopArt=null;
        if(mode=="conflict")bench.Name="艾希";
        if(mode=="no-yolo")bench.FromDetector=false;
        if(mode=="blocked")bench.Vector=null;
        if(mode=="combat")check.Combatants=2;
        if(mode=="draft")check.Augments=new[]{"a","b","c"};
        if(mode=="fake-blank")after.ShopArt[0]=before.ShopArt[0];
        Feed(db,track,learn,book,first,1000,board);
        Feed(db,track,learn,book,before,2000,board);
        long time=mode=="late"?10100:3000;
        PieceHit[] now=mode=="field"?new[]{board,field}:mode=="shop-only"?new[]{board}:
            mode=="two-units"?new[]{board,bench,Piece(555,true)}:new[]{board,bench};
        Feed(db,track,learn,book,after,time,now);
        if(book.Count!=0)throw new Exception("single observation persisted");
        if(mode=="changed")bench.Vector=Pattern(933);
        if(mode=="stop")learn.Reset();
        Feed(db,track,learn,book,check,time+1000,now);
        bool valid=mode=="field"||mode=="bench"||mode=="promote";
        Check(new AutoLooks(db).Count==(valid?1:0),mode);
        if(mode=="promote"){
            Feed(db,track,learn,book,View(true,true),5000,board,field);
            Feed(db,track,learn,book,View(true,true),6000,board,field);
            Check(new AutoLooks(db).Count==2,"confirmed bench to field");
        }
    }
    static void VideoTests(Snapshot db){
        string file=Path.Combine(Db.Root,"local-looks-video.bin");
        try{
            var before=new FeatureBook();
            using(var writer=new BinaryWriter(File.Create(file))){
                writer.Write("local-looks-v1");writer.Write(db.Set);writer.Write(2);
                for(int i=0;i<2;i++){writer.Write("卢锡安");writer.Write(appearance);}
            }
            var after=new FeatureBook();var videos=after.Videos.ToArray();
            Check(after.Pieces.Count==before.Pieces.Count&&videos.Length==2,"video pack kept separate");
            var book=new AutoLooks(db);var screen=View(true,true);
            var main=new FeatureBook.Ref[0];
            var p=Piece(100,false);
            book.MatchVideo(p,db,screen,videos,main);
            Check(p.Automatic&&p.Name=="卢锡安"&&p.Proof.Contains("视频")&&book.Count==0,"same hero crops and no self training");
            p=Piece(100,false);p.Candidate=p.Name="艾希";p.Similarity=.86;
            book.MatchVideo(p,db,screen,videos,main);
            Check(p.Name=="艾希","video never replaces a confirmed local name");
            p.Similarity=.71;p.Gap=.034;book.MatchVideo(p,db,screen,videos,main);
            Check(p.Name=="卢锡安","exact silhouette resolves a weak colour tie");
            var rival=new FeatureBook.Ref{Name="艾希",Vector=appearance};
            p=Piece(100,false);book.MatchVideo(p,db,screen,videos,new[]{rival});
            Check(p.Name=="","regular catalog vetoes a tie");
            book.MatchVideo(p,db,screen,videos.Concat(new[]{rival}).ToArray(),main);
            Check(p.Name=="","reject conflicting video labels");
            p.FromDetector=false;book.MatchVideo(p,db,screen,videos,main);
            Check(p.Name=="","video requires a detector");
            p.FromDetector=true;screen.Combatants=3;book.MatchVideo(p,db,screen,videos,main);
            Check(p.Name=="","skip fighting board");
            var floor=Enumerable.Repeat((byte)115,4*640*360).ToArray();
            Check(CpuBoard.Obstruction(floor,640,360,new Point(290,191))!="","flat floor behind a bar");
            using(var s=File.OpenWrite(file))s.SetLength(s.Length-3);
            Check(new FeatureBook().Videos.Count==0,"truncated video pack rejected as a whole");
        }finally{File.Delete(file);}
    }
    [STAThread]static int Main(){
        var folder=Path.Combine(Path.GetTempPath(),"tft-learn-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);Db.Root=folder;
        var file=Path.Combine(folder,"auto-looks.v1");
        try{
            var db=new Snapshot{Set=19,CN="16.24",Patch="test",Heroes=new List<Entry>{
                new Entry{Name="卢锡安",Cost=2,Key="lucian",Icon="lucian.png",Info="2 费   爵士乐 音乐制作人,安可"},
                new Entry{Name="艾希",Cost=2,Key="ashe",Icon="ashe.png",Info="2 费   海之歌 迅击鼓手"}}};
            foreach(var mode in new[]{"single-read","reroll","wrong-cost","ocr-only","round","no-art","conflict",
                "no-yolo","blocked","combat","draft","fake-blank","late","changed","stop","shop-only","two-units","field","bench","promote"})Case(db,mode);
            var reload=new AutoLooks(db);
            var target=Piece(819,false);
            reload.Match(target,db,View(true,true),new Dictionary<string,double>());
            Check(target.Name=="卢锡安"&&target.Automatic,"reopen and match at another position");
            Check(!reload.Store(db,"卢锡安",true,appearance)&&!reload.Store(db,"艾希",true,appearance),"no duplicates or conflicting names");
            var strong=Piece(630,false);strong.Name="卢锡安";strong.Similarity=.95;
            target.Similarity=.82;AutoLooks.CheckCopies(new List<PieceHit>{strong,target});
            Check(target.Name==""&&strong.Name=="卢锡安","reject weak duplicate");
            db.Patch="minor";Check(new AutoLooks(db).Count==2,"same identity on patch change");
            db.Set++;Check(new AutoLooks(db).Count==0,"season isolation");db.Set--;
            db.Heroes[0].Icon="changed";Check(new AutoLooks(db).Count==0,"appearance isolation");db.Heroes[0].Icon="lucian.png";
            Check(reload.Store(db,"艾希",false,Pattern(8)),"independent second hero");
            AutoLooks.Forget(db,"卢锡安");Check(new AutoLooks(db).Names.SequenceEqual(new[]{"艾希"}),"forget one hero");
            File.WriteAllBytes(file,new byte[]{3,1,4,1});
            Check(new AutoLooks(db).Count==0,"damaged file ignored");
            AutoLooks.Forget(db,null);
            Check(!File.Exists(file),"clear automatic memory");
            VideoTests(db);
            BoardMemoryTests.Run(db);
            DecisionTests.Run();
            LiveGuideTests.Run();
            Desk.CheckSettings();
            return 0;
        }catch(Exception ex){Console.WriteLine(ex);return 1;}
        finally{if(File.Exists(file))File.Delete(file);Directory.Delete(folder,false);}
    }
}
