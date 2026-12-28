using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Drawing;

// A verified transaction or the game's own detail panel starts a label.
// Predictions, lineup rankings and repeated appearances alone are not labels.
internal sealed class AutoLearning {
    sealed class Check {
        public int X,Y,Slot;
        public long At;
        public bool Bench,Confirmed;
        public string Name,Stage,Trait;
        public int? Gold;
        public int TraitCount;
        public byte[] Vector;
    }
    Check pending,selected;
    readonly List<Check> bought=new List<Check>();
    PieceHit[] previous=new PieceHit[0];
    Dictionary<string,int> before;
    int width,height;
    string stage="",message="";
    long seenAt=-1;
    bool writeFailed;
    public string Status {get{return pending!=null?"核对中 · "+pending.Name:selected!=null&&!selected.Confirmed?"核对详情 · "+selected.Name:message;}}
    public void Reset(){
        selected=null;ResetPurchases();
    }
    void ResetPurchases(){
        pending=null;bought.Clear();previous=new PieceHit[0];before=null;seenAt=-1;stage="";
    }
    bool Near(int x,int y,PieceHit p){
        return Math.Abs(x-p.X)<width*.019&&Math.Abs(y-p.Y)<height*.022;
    }
    bool Same(PieceHit a,PieceHit b){return a.Reserve==b.Reserve&&Near(a.X,a.Y,b);}
    static bool ClearView(PieceHit p,string name){
        return p!=null&&p.FromDetector&&!p.UnderPanel&&p.Vector!=null&&(p.Name==""||p.Name==name)&&
            (p.Candidate==""||p.Candidate==name||p.Similarity<.78);
    }
    static Check Start(PieceHit p,string name,Readout r,long now,int slot,string trait){
        return new Check{Name=name,Stage=r.Stage,At=now,X=p.X,Y=p.Y,Vector=p.Vector,
            Slot=slot,Gold=r.Gold,Bench=p.Reserve,Trait=trait,TraitCount=trait==""?0:r.TraitPanel[trait]};
    }
    void Confirm(Snapshot db,AutoLooks book,Readout r,List<PieceHit> hits,PurchaseTrack track,long now){
        var q=pending;pending=null;
        if(q==null||q.Stage!=r.Stage||!track.Stable||now<=q.At||now-q.At>5500)return;
        if(q.Slot>=0&&(!r.EmptyOffers[q.Slot]||r.Slots[q.Slot]!=null||!HudReader.BlankArt(r.ShopArt[q.Slot])||r.Gold!=q.Gold))return;
        int count;
        if(q.Trait!=""&&(!r.TraitPanel.TryGetValue(q.Trait,out count)||count!=q.TraitCount))return;
        var matches=hits.Where(p=>p.Reserve==q.Bench&&Near(q.X,q.Y,p)).ToArray();
        if(matches.Length!=1)return;
        var hit=matches[0];
        if(!ClearView(hit,q.Name)||PieceFeatures.Similarity(hit.Vector,q.Vector)<.82)return;
        try{
            bool saved=book.Store(db,q.Name,q.Bench,hit.Vector);
            if(saved)message="本机已学会 "+q.Name+" · "+(q.Bench?"备战席":"场上");
            if(q.Bench&&book.HasBench(q.Name,hit.Vector)){
                bought.RemoveAll(t=>Near(t.X,t.Y,hit));
                bought.Add(Start(hit,q.Name,r,now,-1,""));
            }
        }catch(IOException){WriteFailed();}catch(UnauthorizedAccessException){WriteFailed();}
    }
    void WriteFailed(){
        writeFailed=true;message="自动保存失败，请检查程序目录的写入权限。本局仍可识别。";
    }
    // The selected unit has a luminous outline at its feet. Demand a bright
    // arc on both sides and underneath, with a darker surround. Do not pick
    // the best of two possible units or use the current mouse position.
    internal static int Ring(byte[] rgb,int w,int h,PieceHit p){
        double scale=h/810d;
        int best=0;
        for(int cy=46;cy<=88;cy+=3)for(int rad=20;rad<=29;rad+=3){
            int mask=0,score=0;
            for(int k=0;k<11;k++){
                double angle=(k-1)*Math.PI/8;
                double dx=Math.Cos(angle)*rad,dy=Math.Sin(angle)*rad*.79;
                int x=p.X+(int)Math.Round(scale*(dx+1)),y=p.Y+(int)Math.Round(scale*(cy+dy));
                int xx=x+(int)Math.Round(scale*dx*.5),yy=y+(int)Math.Round(scale*dy*.5);
                if(x<0||xx<0||y<0||yy<0||x>=w||xx>=w||y>=h||yy>=h)continue;
                int i=4*(y*w+x),j=4*(yy*w+xx);
                int b=rgb[i],g=rgb[i+1],r=rgb[i+2];
                if(b<175||g<177||r<73||b-r<28||g-r<22||g-b>32||b+g-rgb[j]-rgb[j+1]<45)continue;
                mask|=k<4?1:k<7?2:4;score++;
            }
            if(mask==7)best=Math.Max(best,score);
        }
        return best;
    }
    internal static string DetailName(Bitmap image,byte[] rgb,Snapshot db){
        int w=image.Width,h=image.Height;
        if(h<600||Math.Abs(w/(double)h-16d/9)>.025)return "";
        // Reject a closed panel or an enemy (red) health bar before reading text.
        int green=0,dark=0;
        for(int i=0;i<6;i++){
            int x=(1267+i*28)*w/1440;
            int hp=4*((288*h/810)*w+x),panel=4*((550*h/810)*w+x);
            if(rgb[hp+1]>125&&rgb[hp+1]>rgb[hp+2]+75&&rgb[hp+1]>rgb[hp]+55)green++;
            if(rgb[panel]<65&&rgb[panel+1]<53&&rgb[panel+2]<45)dark++;
        }
        if(green<4||dark<5)return "";
        HudGlyphs.Prepare(db);
        var name=HudGlyphs.Shop(image,new Roi(1262/1440d,261/810d,130/1440d,20/810d));
        if(String.IsNullOrEmpty(name))return "";
        var cost=HudGlyphs.Read(image,new Roi(1423/1440d,261/810d,15/1440d,20/810d),false);
        return db.Heroes.Count(e=>e.Name==name&&e.Cost>0&&e.Cost.ToString()==cost)==1?name:"";
    }
    internal void Panel(Bitmap image,byte[] pixels,Snapshot db,AutoLooks book,Readout r,List<PieceHit> hits,long now,bool waiting){
        var old=selected;selected=null;
        if(writeFailed||r.Draft||r.ManualTraits||r.Advanced||r.Obscured||r.InCombat&&!waiting)return;
        string name=DetailName(image,pixels,db);
        if(name=="")return;
        var targets=hits.Where(p=>Ring(pixels,image.Width,image.Height,p)>=7).ToArray();
        if(targets.Length!=1||!ClearView(targets[0],name))return;
        var hit=targets[0];
        if(old==null||old.Name!=name||old.Bench!=hit.Reserve||old.Stage!=r.Stage||now<=old.At||now-old.At>4500||
           Math.Abs(old.X-hit.X)>image.Width*.009||Math.Abs(old.Y-hit.Y)>image.Height*.012||
           PieceFeatures.Similarity(old.Vector,hit.Vector)<.82){
            selected=Start(hit,name,r,now,-1,"");return;
        }
        selected=old;old.At=now;
        hit.Name=hit.Candidate=name;hit.Proof="连续两帧详情、费用和选中光圈吻合";
        if(!hit.Reserve)hit.Support=CpuBoard.Support(db,TraitRules.For(db),r,name);
        if(old.Confirmed)return;
        old.Confirmed=true;
        try{
            if(book.Store(db,name,hit.Reserve,hit.Vector))message="本机已学会 "+name+" · 详情";
        }catch(IOException){WriteFailed();}catch(UnauthorizedAccessException){WriteFailed();}
    }
    // Only transfer a purchase label when exactly one verified bench unit
    // leaves and one new field position appears. A trait must increase too.
    Check Promotion(Snapshot db,Readout r,List<PieceHit> hits,long now){
        if(bought.Count==0||before==null||previous.Length!=hits.Count)return null;
        var lost=previous.Where(p=>!hits.Any(h=>Same(h,p))).ToArray();
        var added=hits.Where(p=>!previous.Any(h=>Same(h,p))).ToArray();
        if(lost.Length!=1||added.Length!=1||!lost[0].Reserve||added[0].Reserve)return null;
        var old=lost[0];var next=added[0];
        var source=bought.Where(q=>Near(q.X,q.Y,old)).ToArray();
        if(source.Length!=1)return null;
        var token=source[0];
        if(!ClearView(old,token.Name)||!ClearView(next,token.Name)||
           PieceFeatures.Similarity(old.Vector,token.Vector)<.80||
           PieceFeatures.Similarity(next.Vector,token.Vector)<.70)return null;
        var rules=TraitRules.For(db);
        foreach(string key in CpuBoard.Support(db,rules,r,token.Name).Split('、')){
            int prev;
            if(key==""||r.TraitPanel[key]!=(before.TryGetValue(key,out prev)?prev+1:rules.Min[key]))continue;
            return Start(next,token.Name,r,now,-1,key);
        }
        return null;
    }
    internal void Observe(Snapshot db,AutoLooks book,Readout r,List<PieceHit> hits,PurchaseTrack track,int w,int h,long now){
        if(writeFailed)return;
        if(r.Partial||r.Draft||r.Stage==""||r.ManualTraits||r.ShopArt==null){ResetPurchases();return;}
        if(width!=w||height!=h||stage!=r.Stage||now-seenAt>6000||now<=seenAt)ResetPurchases();
        width=w;height=h;stage=r.Stage;seenAt=now;
        Confirm(db,book,r,hits,track,now);
        var order=Promotion(db,r,hits,now);
        bought.RemoveAll(q=>now-q.At>90000||!hits.Any(p=>p.Reserve&&Near(q.X,q.Y,p)&&
            ClearView(p,q.Name)&&PieceFeatures.Similarity(q.Vector,p.Vector)>=.79));
        if(track.VerifiedSlot>=0){
            bool bench=track.NewIndex>=0;
            string name=bench?track.NewName:track.FieldName;
            int index=bench?track.NewIndex:track.FieldIndex;
            var hit=index<0?null:hits.Where(p=>p.Reserve==bench).ElementAtOrDefault(index);
            if(name!=""&&index>=0&&ClearView(hit,name)&&(bench||track.FieldTrait!=""))
                order=Start(hit,name,r,now,track.VerifiedSlot,bench?"":track.FieldTrait);
        }
        pending=order;
        // Freeze observations before the preview can receive manual edits.
        previous=hits.Select(p=>new PieceHit{X=p.X,Y=p.Y,Reserve=p.Reserve,FromDetector=p.FromDetector,
            Name=p.Name,Vector=p.Vector,Candidate=p.Candidate,Similarity=p.Similarity}).ToArray();
        before=new Dictionary<string,int>(r.TraitPanel);
    }
}
