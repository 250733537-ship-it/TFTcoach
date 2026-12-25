using System;
using System.IO;
using System.Net;
using System.Linq;
using System.Reflection;
using System.Collections.Generic;
using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Windows.Media.Imaging;

// The embedded archive is read directly. No thumbnails or screenshots are written on a lookup.
public static class IconBank {
    const int MaxFile=384*1024, MaxPack=12*1024*1024, MaxCount=320;
    static readonly ZipArchive Bundle=new ZipArchive(Assembly.GetExecutingAssembly().GetManifestResourceStream("icons"),ZipArchiveMode.Read);
    static readonly Dictionary<string,BitmapSource> decoded=new Dictionary<string,BitmapSource>();
    static readonly Queue<string> keys=new Queue<string>();
    static readonly string PathName=Path.Combine(Db.Root,"extra-icons.zip");
    static readonly HashSet<string> builtIn=new HashSet<string>(Bundle.Entries.Select(e=>e.FullName));
    static readonly Regex Safe=new Regex(@"^(champions|equip)_([a-zA-Z0-9_-]+\.png)$",RegexOptions.CultureInvariant);
    static volatile Dictionary<string,byte[]> extra=LoadSupplement();
    internal static object Revision {get{return extra;}}
    internal static Stream OpenSupplement(string key){
        byte[] data;
        return extra.TryGetValue(key,out data)?new MemoryStream(data,false):null;
    }
    public static int Count {get{return decoded.Count;}}
    static byte[] Read(Stream s){
        using(s)using(var result=new MemoryStream()){
            byte[] buffer=new byte[8192];int count;
            while((count=s.Read(buffer,0,buffer.Length))>0){
                if(result.Length+count>MaxFile)return null;result.Write(buffer,0,count);
            }
            var b=result.ToArray();
            if(b.Length<32||b[0]!=137||b[1]!=80||b[2]!=78||b[3]!=71)return null;
            int w=IPAddress.NetworkToHostOrder(BitConverter.ToInt32(b,16)),h=IPAddress.NetworkToHostOrder(BitConverter.ToInt32(b,20));
            return w>0&&w<=1024&&h>0&&h<=1024?b:null;
        }
    }
    static Dictionary<string,byte[]> LoadSupplement(){
        var result=new Dictionary<string,byte[]>();int total=0;
        if(!File.Exists(PathName))return result;
        try{
            using(var file=File.OpenRead(PathName))using(var zip=new ZipArchive(file,ZipArchiveMode.Read))
                foreach(var z in zip.Entries){
                    if(total+z.Length>MaxPack||result.Count>=MaxCount)break;
                    if(!Safe.IsMatch(z.FullName)||builtIn.Contains(z.FullName))continue;
                    var bytes=Read(z.Open());if(bytes!=null){result[z.FullName]=bytes;total+=bytes.Length;}
                }
        }catch{}
        return result;
    }
    public static BitmapSource Get(Entry e){
        if(e==null||string.IsNullOrEmpty(e.Icon))return null;
        var key=e.Icon; BitmapSource existing;
        if(decoded.TryGetValue(key,out existing))return existing;
        try{
            var z=Bundle.GetEntry(key);byte[] raw;
            if(z!=null)raw=Read(z.Open());else if(!extra.TryGetValue(key,out raw))return null;
            if(raw==null)return null;
            var bm=new BitmapImage();
            using(var stream=new MemoryStream(raw,false)){
                bm.BeginInit();bm.CacheOption=BitmapCacheOption.OnLoad;bm.StreamSource=stream;
                bm.DecodePixelWidth=80;bm.EndInit();bm.Freeze();
            }
            while(keys.Count>=MaxCount)decoded.Remove(keys.Dequeue());
            keys.Enqueue(key);decoded[key]=bm;return bm;
        }catch{return null;}
    }
    // Only new filenames from official catalogs are considered. One bounded, replaceable supplement.
    public static int Missing(Snapshot d){return d.Heroes.Concat(d.Gear).Count(x=>!String.IsNullOrEmpty(x.Icon)&&!builtIn.Contains(x.Icon)&&!extra.ContainsKey(x.Icon));}
    public static int Supplement(Snapshot d){
        var wanted=d.Heroes.Concat(d.Gear).Select(x=>x.Icon).Where(k=>k!=null&&!builtIn.Contains(k)&&Safe.IsMatch(k)).Distinct().Take(MaxCount).ToList();
        if(wanted.Count==0||wanted.All(k=>extra.ContainsKey(k)))return 0;
        var next=new Dictionary<string,byte[]>();int total=0,errors=0;var until=DateTime.UtcNow.AddSeconds(35);
        foreach(var k in wanted.OrderByDescending(s=>extra.ContainsKey(s))){
            byte[] bytes;
            if(!extra.TryGetValue(k,out bytes)){
                if(errors>=4||DateTime.UtcNow>=until)continue;
                try{
                    var m=Safe.Match(k);
                    var req=(HttpWebRequest)WebRequest.Create("https://game.gtimg.cn/images/lol/act/img/tft/"+m.Groups[1].Value+"/"+m.Groups[2].Value);
                    req.Proxy=null;req.AllowAutoRedirect=false;req.Timeout=req.ReadWriteTimeout=4500;
                    using(var resp=req.GetResponse())bytes=Read(resp.GetResponseStream());
                    if(bytes==null){errors++;continue;}
                }catch{errors++;continue;}
            }
            if(total+bytes.Length>MaxPack)break;
            next.Add(k,bytes);total+=bytes.Length;
        }
        if(next.Count>0){
            string temp=PathName+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{
                using(var file=File.Create(temp))using(var zip=new ZipArchive(file,ZipArchiveMode.Create)){
                    foreach(var pair in next)using(var stream=zip.CreateEntry(pair.Key,CompressionLevel.NoCompression).Open())stream.Write(pair.Value,0,pair.Value.Length);
                }
                if(File.Exists(PathName))File.Replace(temp,PathName,null);else File.Move(temp,PathName);
            }finally{if(File.Exists(temp))File.Delete(temp);}
            extra=next;
        }
        return wanted.Count-next.Count;
    }
}
