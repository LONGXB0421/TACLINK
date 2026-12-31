using System;
using System.IO;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Web.Script.Serialization;

namespace Squad {
    internal static class Data {
        public static string Resource(string name) {
            using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            using(var reader=new StreamReader(stream, Encoding.UTF8))return reader.ReadToEnd();
        }
        public static string Json(object obj) {return new JavaScriptSerializer().Serialize(obj);}
        public static Dictionary<string,object> Parse(string str) {
            if(str==null||str.Length>4096)throw new InvalidDataException("消息长度异常");
            return new JavaScriptSerializer{ MaxJsonLength=4096,RecursionLimit=6 }.Deserialize<Dictionary<string,object>>(str);
        }
        public static string Str(this Dictionary<string,object> obj,string name,string fallback="") {
            object v;
            return obj!=null&&obj.TryGetValue(name,out v)&&v is string?(string)v:fallback;
        }
        public static int Num(this Dictionary<string,object> obj,string name,int fallback=-1) {
            object v;
            return obj!=null&&obj.TryGetValue(name,out v)&&v is int?(int)v:fallback;
        }
        public static bool Flag(this Dictionary<string,object> obj,string name) {
            object v;
            return obj!=null&&obj.TryGetValue(name,out v)&&v is bool&&(bool)v;
        }
        public class MapRecord {
            public int id{get;set;}
            public string name{get;set;}
            public double[] bounds{get;set;}
            public double rotation{get;set;}
            public double[] frame{get;set;}
            public double[] grid{get;set;}
            public object[][] pts{get;set;}
        }
        public static readonly MapRecord[] Maps=new JavaScriptSerializer().Deserialize<MapRecord[]>(Resource("maps"));
        public static bool MapOK(int id){return id>0&&id<=Maps.Length&&Maps[id-1].id==id;}
        public static bool Fits(int id, double x,double z) {
            if(!MapOK(id))return false;
            double[] b=Maps[id-1].bounds;
            return x>=b[0]-0.11&&x<=b[1]+0.11&&z>=b[2]-0.11&&z<=b[3]+0.11;
        }
        public static string Limit(string text,int n) {
            text=(text??"").Trim();
            if(text.Length>n||text.Length==0||Regex.IsMatch(text,@"[\p{Cc}\p{Cf}]"))throw new InvalidDataException("名称不能为空、过长或含有控制字符");
            return text;
        }
    }

    internal sealed class Fix {
        public double X,Y,Z;
        public double? Yaw;
        public DateTime LocalMinute;
        // The parser only receives a leaf name. Nothing in this class opens the PNG.
        const string F=@"([+-]?\d{1,5}(?:\.\d{1,9})?)";
        const string C=@"\s*,\s*";
        const string H=@"^(\d{4}-\d\d-\d\d\[\d\d-\d\d\])_?";
        const string Tail=@"(?:_[+-]?\d{1,7}(?:\.\d{1,9})?)?(?:\s*\(\d{1,6}\))?\.png$";
        static readonly Regex MainPat=new Regex(H+F+C+F+C+F+@"_"+F+C+F+C+F+C+F+Tail,RegexOptions.CultureInvariant|RegexOptions.IgnoreCase,TimeSpan.FromMilliseconds(100));
        static readonly Regex OldPat=new Regex(H+F+C+F+C+@"([+-]?\d{1,5}\.\d{2})"+F+C+F+C+F+C+F+Tail,RegexOptions.CultureInvariant|RegexOptions.IgnoreCase,TimeSpan.FromMilliseconds(100));
        public static bool Parse(string file,out Fix result){
            result=null;
            if(string.IsNullOrWhiteSpace(file)||file.Length>240||file.IndexOfAny(new[]{'\\','/','\n','\r','\0'})>=0)return false;
            Match m=MainPat.Match(file);
            if(!m.Success)m=OldPat.Match(file);
            if(!m.Success)return false;
            DateTime minute;
            if(!DateTime.TryParseExact(m.Groups[1].Value,"yyyy-MM-dd'['HH-mm']'",CultureInfo.InvariantCulture,DateTimeStyles.None,out minute))return false;
            double[] v=new double[7];
            for(int i=0;i<7;i++){
                if(!double.TryParse(m.Groups[i+2].Value,NumberStyles.Float,CultureInfo.InvariantCulture,out v[i])||Math.Abs(v[i])>3276.6)return false;
            }
            double a=v[3],b=v[4],c=v[5],d=v[6],q=a*a+b*b+c*c+d*d;
            if(q<.97||q>1.03)return false;
            double dx=2*(a*c+b*d)/q,dz=1-2*(a*a+b*b)/q;
            double? yaw=dx*dx+dz*dz<.00001?(double?)null:(Math.Atan2(dx,dz)*180/Math.PI+360)%360;
            result=new Fix{X=v[0],Y=v[1],Z=v[2],Yaw=yaw,LocalMinute=minute};
            return true;
        }
        static void Put(byte[] dst,int off,int v){dst[off]=(byte)(v&255);dst[off+1]=(byte)((v>>8)&255);}
        static int U(byte[] src,int off){return src[off]+(src[off+1]<<8);}
        static double V(byte[] src,int off){return (double)(short)U(src,off)/10d;}
        // LE. Type, host assigned slot, map, round, x/y/z in decimetres, elapsed ms,
        // request sequence; optional 0.01-degree heading measured from +Z toward +X.
        public byte[] Encode(int map,int epoch,int ageMs,int seq,bool heading){
            if(!Data.Fits(map,X,Z)||epoch<1||epoch>255||ageMs<0||ageMs>6000||seq<0||seq>65535)throw new InvalidDataException("无效或过期位置");
            byte[] buf=new byte[heading&&Yaw.HasValue?16:14];
            buf[0]=0x50;buf[1]=0;buf[2]=(byte)map;buf[3]=(byte)epoch;
            Put(buf,4,(int)Math.Round(X*10));Put(buf,6,(int)Math.Round(Y*10));Put(buf,8,(int)Math.Round(Z*10));
            Put(buf,10,ageMs);Put(buf,12,seq);
            if(buf.Length==16)Put(buf,14,(int)Math.Round(Yaw.Value*100)%36000);
            return buf;
        }
        public static bool Valid(byte[] v,int map,int epoch) {
            return v!=null&&(v.Length==14||v.Length==16)&&v[0]==0x50&&v[2]==map&&v[3]==epoch
                &&Data.Fits(map,V(v,4),V(v,8))&&U(v,10)<=6000&&(v.Length==14||U(v,14)<36000);
        }
        public static int Sequence(byte[] v){return U(v,12);}
        // This DTO is also passed directly to the overlay. Keep the JS wire keys unchanged.
        internal sealed class Sample{
            public string kind="point";
            public int id,map,epoch,age,bytes;
            public double x,y,z;
            public double? yaw;
        }
        public static Sample Unwrap(byte[] v){
            return new Sample{id=(int)v[1],map=(int)v[2],epoch=(int)v[3],x=V(v,4),y=V(v,6),z=V(v,8),
                yaw=v.Length==16?(double?)(U(v,14)/100d):null,age=U(v,10),bytes=v.Length};
        }
    }
}
