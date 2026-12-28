using System;
using System.Collections.Generic;
using System.Linq;

// A small multiclass ridge classifier. Fit only on labelled, session-independent
// descriptors. Repeated predictions can never become positive training labels.
// The dual solve scales with the number of examples, not the number of pixels.
internal sealed class IdentityModel {
    const int Size=9*7*12;
    readonly string[] names;
    readonly float[][] weights;
    readonly float[] center=new float[Size];
    internal int Classes {get{return names.Length;}}
    internal sealed class Result {
        public string Name;
        public double Score,Lead;
    }
    // Suppress the common arena tint and the row of items. Keep the direction
    // of local edges and a lower-weight colour residual for each part.
    static float[] Features(byte[] v,int sx,int sy){
        float[] result=new float[Size];int k=0;
        for(int y=4;y<=12;y++)for(int x=2;x<=8;x++){
            int j=((y+sy)*11+x+sx)*12;
            float mean=0;for(int d=0;d<6;d++)mean+=v[j+d];
            mean*=.12f;
            float gain=(x==2||x==8?.75f:1)*(y==12?.75f:1);
            for(int d=0;d<6;d++)result[k++]=gain*(v[j+d]-mean);
            for(int d=6;d<12;d++)result[k++]=gain*v[j+d]*.38f;
        }
        return result;
    }
    static double Dot(float[] a,float[] b){
        double val=0;for(int i=0;i<Size;i++)val+=a[i]*b[i];return val;
    }
    void Normalize(float[] a){
        for(int i=0;i<Size;i++)a[i]-=center[i];
        float scale=(float)(1/Math.Sqrt(1+Dot(a,a)));
        for(int i=0;i<Size;i++)a[i]*=scale;
    }
    public IdentityModel(IEnumerable<FeatureBook.Ref> samples){
        // Bound training even for hand-made packs. Prefer varied examples over
        // giving one very common hero a disproportionate number of votes.
        var groups=samples.Where(q=>q.Vector!=null&&q.Vector.Length==PieceFeatures.Length)
            .GroupBy(q=>q.Name).Take(128).Select(g=>g.Take(10).ToArray()).ToArray();
        // Round-robin keeps rare identities even when the sample cap is hit.
        var data=Enumerable.Range(0,10).SelectMany(i=>groups.Where(g=>i<g.Length).Select(g=>g[i])).Take(320).ToArray();
        names=data.Select(t=>t.Name).Distinct().ToArray();
        weights=names.Select(n=>new float[Size]).ToArray();
        int count=data.Length;
        if(count==0)return;
        var rows=data.Select(t=>Features(t.Vector,0,0)).ToArray();
        foreach(var row in rows)for(int j=0;j<Size;j++)center[j]+=row[j]/count;
        foreach(var row in rows)Normalize(row);
        // Cholesky factorization of X X^T + lambda I. Solve all classes at
        // once, then fold the solution back into one linear filter per class.
        var l=new double[count][];
        var y=new double[count][];
        for(int i=0;i<count;i++){
            l[i]=new double[i+1];y[i]=new double[names.Length];
            y[i][Array.IndexOf(names,data[i].Name)]=1;
            for(int j=0;j<=i;j++){
                double value=Dot(rows[i],rows[j]);
                for(int k=0;k<j;k++)value-=l[i][k]*l[j][k];
                l[i][j]=i==j?Math.Sqrt(value+.36):value/l[j][j];
            }
            for(int j=0;j<i;j++)for(int c=0;c<names.Length;c++)y[i][c]-=l[i][j]*y[j][c];
            for(int c=0;c<names.Length;c++)y[i][c]/=l[i][i];
        }
        for(int i=count-1;i>=0;i--){
            for(int j=i+1;j<count;j++)for(int c=0;c<names.Length;c++)y[i][c]-=l[j][i]*y[j][c];
            for(int c=0;c<names.Length;c++){
                y[i][c]/=l[i][i];float scale=(float)y[i][c];
                var w=weights[c];var row=rows[i];
                for(int j=0;j<Size;j++)w[j]+=row[j]*scale;
            }
        }
    }
    internal Result Predict(byte[] descriptor){
        if(names.Length<2||descriptor==null||descriptor.Length!=PieceFeatures.Length)return null;
        // A slight bar displacement must not convert one sample into multiple
        // independent votes. Take only the best alignment per class.
        var scores=new double[names.Length];
        for(int dy=-1;dy<=1;dy++)for(int dx=-1;dx<=1;dx++){
            var row=Features(descriptor,dx,dy);Normalize(row);
            double penalty=.012*(Math.Abs(dx)+Math.Abs(dy));
            for(int c=0;c<names.Length;c++)scores[c]=Math.Max(scores[c],Dot(row,weights[c])-penalty);
        }
        int winner=0;double second=0;
        for(int c=1;c<names.Length;c++){
            if(scores[c]>scores[winner]){second=scores[winner];winner=c;}
            else second=Math.Max(second,scores[c]);
        }
        return new Result{Name=names[winner],Score=scores[winner],Lead=scores[winner]-second};
    }
}
