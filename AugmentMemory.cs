using System;
using System.Collections.Generic;
using System.Linq;

// A draft supplies the name/icon pairs. After it closes, the new small
// badge on our board must match the same card on two distinct frames.
// Only normalized luminance vectors survive a scan. No player names or input.
internal sealed class AugmentScan {
    const int Side=20;
    internal float[][][] Offers;
    internal float[][] Badge;
    internal int Count;

    static float[] Sample(byte[] pixels,int width,double x,double y,double span){
        var patch=new float[Side*Side];double sum=0,sumSq=0;
        for(int j=0;j<Side;j++)for(int i=0;i<Side;i++){
            double l=0;
            for(int a=0;a<2;a++)for(int b=0;b<2;b++){
                int col=(int)(x+((i+.25+a*.5)/Side-.5)*span);
                int row=(int)(y+((j+.25+b*.5)/Side-.5)*span);
                int k=4*(row*width+col);
                l+=(pixels[k]+6*pixels[k+1]+3*pixels[k+2])*.025;
            }
            patch[j*Side+i]=(float)l;sum+=l;sumSq+=l*l;
        }
        double mean=sum/patch.Length,energy=sumSq-sum*mean;
        if(energy<patch.Length*17*17)return null;
        double scale=1/Math.Sqrt(energy);
        for(int i=0;i<patch.Length;i++)patch[i]=(float)((patch[i]-mean)*scale);
        return patch;
    }
    static bool BlackEdge(byte[] p,int w,double scale,int left,int right){
        int dark=0,total=0;
        foreach(int edge in new[]{171,197}){
            int line=(int)(edge*scale)*w;
            for(int x=left;x<right;x++){
                int i=4*(line+x);
                if(p[i]+6*p[i+1]+3*p[i+2]<430)dark++;
                total++;
            }
        }
        return dark>.82*total;
    }
    internal static AugmentScan Read(byte[] pixels,int width,int height,bool draft){
        if(width<1100||Math.Abs(width/(double)height-16/9d)>.015)return null;
        double scale=width/1440d;
        var scan=new AugmentScan();
        if(draft){
            scan.Offers=new float[3][][];
            for(int i=0;i<3;i++){
                var views=new List<float[]>();
                foreach(int span in new[]{108,112,117,122})
                foreach(int y in new[]{312,316,320}){
                    var v=Sample(pixels,width,(394+325*i)*scale,y*scale,span*scale);
                    if(v!=null)views.Add(v);
                }
                scan.Offers[i]=views.ToArray();
            }
        }else{
            for(int count=4;count>0;count--){
                int left=(int)((383-14.25*count+2)*scale),right=(int)((383+14.25*count-2)*scale);
                int margin=(int)(11*scale);
                if(!BlackEdge(pixels,width,scale,left,right)||
                    BlackEdge(pixels,width,scale,left-margin,left-3)&&BlackEdge(pixels,width,scale,right+3,right+margin))continue;
                var patches=new List<float[]>();
                for(int dx=-1;dx<=1;dx++)for(int dy=-1;dy<=1;dy++){
                    var v=Sample(pixels,width,(383+(count-1)*14.25+dx)*scale,(184.5+dy)*scale,28.5*scale);
                    if(v!=null)patches.Add(v);
                }
                if(patches.Count>0){scan.Count=count;scan.Badge=patches.ToArray();break;}
            }
        }
        return scan;
    }
    internal int Compare(AugmentScan row){
        if(Offers==null||row==null||row.Badge==null)return -1;
        double best=0,runner=0;int slot=-1;
        for(int i=0;i<Offers.Length;i++){
            double score=0;
            foreach(var big in Offers[i])foreach(var small in row.Badge){
                double dot=0;
                for(int j=0;j<big.Length;j++)dot+=big[j]*small[j];
                if(dot>score)score=dot;
            }
            if(score>best){runner=best;best=score;slot=i;}
            else if(score>runner)runner=score;
        }
        return best>=.80&&best-runner>=.115?slot:-1;
    }
}

internal sealed class AugmentMemory {
    readonly List<string> chosen=new List<string>();
    internal string[] Names {get{return chosen.ToArray();}}
    internal string[] Last=new string[0];
    internal string Automatic="";
    string version="",vote="";
    int previousCount,stage,seen,baseline,confirmed,afterDraft;
    internal bool Confirming {get;private set;}
    long lastOffer;
    AugmentScan pending;
    bool manual;
    internal void Clear(){
        chosen.Clear();Automatic=vote=version="";seen=previousCount=stage=0;manual=false;
        pending=null;Last=new string[0];baseline=confirmed=afterDraft=0;Confirming=false;
    }
    internal void Validate(Snapshot d){
        string key=d.Set+"/"+d.CN+"/"+d.Patch;
        if(version!=""&&version!=key)Clear();
        version=key;
    }
    internal void Edit(IEnumerable<string> names){
        chosen.Clear();chosen.AddRange(names.Where(n=>!String.IsNullOrWhiteSpace(n)).Distinct().Take(4));
        pending=null;vote=Automatic="";manual=true;Confirming=false;
    }
    internal bool Observe(Snapshot d,Readout r,long now){
        Validate(d);
        Confirming=false;
        int next=r.Stage.Length>0?r.Stage[0]-'0':0;
        if(next==1&&stage>=2){Clear();Validate(d);}
        if(next>0)stage=next;
        if(r.Draft){
            if(now-lastOffer>30000||next>0&&next!=seen)manual=false;
            if(next>0)seen=next;
            lastOffer=now;vote="";baseline=afterDraft=0;Last=(string[])r.Augments.Clone();
            pending=manual?null:r.AugmentImage;
            return false;
        }
        if(now-lastOffer>45000||next>0&&seen>0&&next!=seen){pending=null;Last=new string[0];}
        var row=r.AugmentImage;
        // Do not pivot on the first board frame while a badge is being verified.
        if(pending!=null&&!r.Partial&&now-lastOffer<=4500){
            afterDraft++;
            Confirming=afterDraft==1;
        }
        if(r.Partial||row==null||row.Count==0){vote="";baseline=0;return false;}
        if(pending==null){
            // A dark background can widen the apparent strip for one frame.
            // Use two successive observations and never drop a verified badge.
            if(baseline==row.Count)previousCount=Math.Max(confirmed,row.Count);
            baseline=row.Count;return false;
        }
        if(row.Count<=previousCount){vote="";return false;}
        int slot=pending.Compare(row);
        string pick=slot<0?"":Last[slot];
        if(String.IsNullOrEmpty(pick)||chosen.Contains(pick)||chosen.Count>=4){vote="";return false;}
        string id=row.Count+"|"+pick;
        if(id!=vote){
            vote=id;
            if(now-lastOffer<=4500)Confirming=true;
            return false;
        }
        chosen.Add(pick);Automatic=pick;previousCount=confirmed=row.Count;
        baseline=0;Confirming=false;
        pending=null;vote="";manual=true;
        return true;
    }
}
