using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Diagnostics;
using System.Collections.Generic;
using System.Text;
namespace Squad {
class ScheduleTest {
 static void Check(bool ok,string label){if(!ok)throw new Exception(label);Console.WriteLine("PASS "+label);}
 static void Until(Func<bool> ok,string text){Check(SpinWait.SpinUntil(ok,10500),text);}
 static string folder;
 internal class Sim:IShotKey{
   internal List<long> Times=new List<long>();internal int fire;
   readonly Stopwatch sw=Stopwatch.StartNew();
   internal bool visible=true,ordinary=false;
   public bool Ready(out string info){info=visible?"":"not active";return visible;}
   public bool Press(){
     int n=Interlocked.Increment(ref fire);Times.Add(sw.ElapsedMilliseconds);
     string file=ordinary?"自有普通图片"+n+".png":
       DateTime.Now.ToString("yyyy-MM-dd'['HH-mm']'")+"_7.86, 38.06, -27.57_-0.03307, -0.13322, 0.00384, -0.99053_21.87 ("+n+").png";
     using(var f=new FileStream(Path.Combine(folder,file),FileMode.CreateNew,FileAccess.Write)){
       var png=Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jRz0AAAAASUVORK5CYII=");
       f.Write(png,0,png.Length);
     }
     return true;
   }
 }
 [STAThread] static int Main(){Console.OutputEncoding=Encoding.UTF8;try{Run();return 0;}catch(Exception e){Console.WriteLine(e);return 1;}}
 static void Run(){
  folder=Path.Combine(Environment.GetEnvironmentVariable("TEMP2"),"计时验证_"+Guid.NewGuid().ToString("N").Substring(0,9));
  Directory.CreateDirectory(folder);var sim=new Sim();int ok=0,seen=0;string latest=null;bool finished=false;
  using(var host=new RoomHost("127.0.0.1","本机",1,"test"))
  using(var one=new Peer(host.Invite,"甲","test",host.HostToken,v=>{},()=>{})){
    one.Start();
    using(var two=new Peer(host.Invite,"乙","test","",v=>{
        var j=Data.Json(v);if(j.Contains("\"point\"")){latest=j;Interlocked.Increment(ref seen);}
    },()=>{})){
       two.Start();one.SetEnabled(true);two.SetEnabled(true);Thread.Sleep(230);
       sim.visible=false;
       var session=new UploadSession(one,folder,2,false,sim,v=>{
          var x=Data.Parse(Data.Json(v));if(x.Num("cleaned")>0)Interlocked.Exchange(ref ok,x.Num("cleaned"));
       },()=>true);
       session.Begin();Thread.Sleep(700);
       Check(sim.fire==0&&seen==0,"前台条件失败时没有截图和数据包");
       sim.visible=true;
       Until(()=>ok==3&&seen==3,"三次定时触发、确认并回收");
       session.Cancel();
       var gap=sim.Times.Zip(sim.Times.Skip(1),(a,b)=>b-a).ToArray();
       Console.WriteLine("2s intervals "+String.Join(", ",gap)+" ms");
       Check(gap.Length==2&&gap.All(x=>x>=1970&&x<2600),"间隔生效且无重叠");
       Check(!Directory.EnumerateFiles(folder).Any()&&latest.Contains("\"bytes\":14")&&latest.Contains("\"yaw\":null")&&!latest.Contains(".png"),"目录仅清理新定位图，接收端只有 14 字节位置消息");
       Thread.Sleep(2150);Check(sim.fire==3&&seen==3,"取消后没有下一轮");
       var fail=new Sim{ordinary=true};
       var next=new UploadSession(one,folder,2,false,fail,v=>{var args=Data.Parse(Data.Json(v));if(!args.Flag("running")){finished=true;Console.WriteLine(args.Str("info"));}},()=>true);
       next.Begin();
       Until(()=>finished,"连续三次不匹配后暂停");
       Check(fail.fire==3&&seen==3&&Directory.EnumerateFiles(folder).Count()==3,"未确认的图全部保留，无上传");
       next.Cancel();
    }
  }
 }
}
}
