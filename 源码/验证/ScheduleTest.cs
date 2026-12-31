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
   internal volatile bool visible=true;
   internal bool ordinary=false;
   internal string root=folder;
   public bool Ready(out string info){info=visible?"":"not active";return visible;}
   public bool Press(){
     int n=Interlocked.Increment(ref fire);Times.Add(sw.ElapsedMilliseconds);
     string file=ordinary?"自有普通图片"+n+".png":
       DateTime.Now.ToString("yyyy-MM-dd'['HH-mm']'")+"_7.86, 38.06, -27.57_-0.03307, -0.13322, 0.00384, -0.99053_21.87 ("+n+").png";
     using(var f=new FileStream(Path.Combine(root,file),FileMode.CreateNew,FileAccess.Write)){
       var png=Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jRz0AAAAASUVORK5CYII=");
       f.Write(png,0,png.Length);
     }
     return true;
   }
 }
 [STAThread] static int Main(){Console.OutputEncoding=Encoding.UTF8;try{Run();return 0;}catch(Exception e){Console.WriteLine(e);return 1;}}
 static void RefreshRoom(){
   var here=new Sim{root=Path.Combine(folder,"host")};
   var ally=new Sim{root=Path.Combine(folder,"guest")};
   var passive=new Sim{root=Path.Combine(folder,"auto-only")};
   foreach(var fake in new[]{here,ally,passive})Directory.CreateDirectory(fake.root);
   int changes=0,received=0,merged=0,photos=0,ignored=0,latestCount=-1;
   long observed=0;var sw=Stopwatch.StartNew();
   using(var room=new RoomHost("127.0.0.1","刷新验证",1,"ok"))
   using(var h=new Peer(room.Invite,"房主","ok",room.HostToken,v=>{
       var o=Data.Parse(Data.Json(v));
       if(o.Str("kind")=="point"&&o.Num("id")==2){Interlocked.Exchange(ref observed,sw.ElapsedMilliseconds);Interlocked.Increment(ref changes);}
       if(o.Str("kind")=="fixReceipt")Interlocked.Exchange(ref latestCount,o.Num("count"));
   },()=>{}))
   using(var g=new Peer(room.Invite,"队员","ok","",v=>{
       var o=Data.Parse(Data.Json(v));
       if(o.Str("kind")=="point"&&o.Num("id")==1)Interlocked.Increment(ref received);
       if(o.Str("kind")=="fixReceipt"&&o.Flag("merged"))Interlocked.Increment(ref merged);
   },()=>{}))
   using(var a=new Peer(room.Invite,"只定时","ok","",v=>{},()=>{}))
   using(var observer=new Peer(room.Invite,"接收","ok","",v=>{
       var o=Data.Parse(Data.Json(v));if(o.Str("kind")=="fixReceipt")Interlocked.Exchange(ref ignored,o.Num("count"));
   },()=>{})){
       foreach(var c in new[]{h,g,a,observer}){c.OnReport=pic=>Interlocked.Increment(ref photos);c.Start();}
       Check(!observer.RequestRefresh()&&observer.WatchRefresh(()=>{},1,1)==0,"未开启时不能请求刷新或登记响应");
       foreach(var c in new[]{h,g,a,observer})c.SetEnabled(true);
       Check(h.SupportsRefresh&&g.SupportsRefresh,"房间协商支持刷新，定位无需开启图片");
       Check(ally.fire+here.fire+passive.fire==0,"只开启队友位置不触发采样");
       var one=new UploadSession(h,here.root,30,false,here,v=>{},()=>true,true);
       var two=new UploadSession(g,ally.root,30,true,ally,v=>{},()=>true,true);
       var three=new UploadSession(a,passive.root,30,false,passive,v=>{},()=>true,false);
       one.Begin();two.Begin();three.Begin();
       try{
           Until(()=>changes==1&&received==1&&passive.fire==1,"定时首次采样经 TLS 双向传输");
           Thread.Sleep(2200);
           h.Send(new{op="fixRequest",map=1,epoch=2});
           h.Send(new{op="fixRequest",map=2,epoch=1});
           Thread.Sleep(120);
           Check(ally.fire==1&&latestCount==-1,"错误地图和过期局的请求被丢弃");
           long at=sw.ElapsedMilliseconds;
           string local=one.Refresh();
           Check(h.RequestRefresh()&&!h.RequestRefresh(),"刷新后本机立即合并重复请求");
           Until(()=>changes==2&&received==2&&latestCount==1,"唤醒本机和同意响应的队友，房主只转发给一人");
           Console.WriteLine("METRIC refresh-ms="+(Interlocked.Read(ref observed)-at)+" including simulated creation and file stabilization");
           Check(local.Contains("请求")&&ally.fire==2&&here.fire==2&&passive.fire==1&&photos==0,"没有发送报点图，拒绝额外采样的队员仍只定时");
           Check(g.RequestRefresh(),"队员也能向房主请求");
           Until(()=>merged==1,"两人同时说口令只产生一轮刷新");
           Thread.Sleep(1180);
           Check(ally.fire==2&&here.fire==2&&one.Refresh().Contains("合并"),"采样期间及两秒内不重复触发");
           two.Cancel();g.Withdraw();
           Thread.Sleep(4050);
           here.visible=false;
           Check(observer.RequestRefresh(),"只接收的玩家可以发起刷新");
           Until(()=>ignored==1,"停止上传后取消响应，其他订阅仍正常");
           Thread.Sleep(200);
           Check(ally.fire==2&&here.fire==2&&passive.fire==1,"后台时不执行刷新，不代开已停用的上传");
           here.visible=true;Thread.Sleep(180);
           Check(here.fire==2,"过期请求不会在回到游戏时补拍");
           h.Send(new{op="map",id=1});
           Until(()=>h.Epoch==2&&g.Epoch==2&&observer.Epoch==2,"同地图新局也清除旧的刷新资格");
           Check(!one.Current()&&!three.Current()&&one.Refresh().Contains("未上传"),"旧计时器无法影响本局");
           latestCount=-1;Check(h.RequestRefresh(),"换局后本机请求不会继承旧冷却");
           Until(()=>latestCount==0,"新局未重新同意前无可唤醒采样");
           var demand=new UploadSession(g,ally.root,2,false,ally,v=>{},()=>true,true,true);
           demand.Begin();
           try{
               Thread.Sleep(2250);
               Check(ally.fire==2&&changes==2,"按需模式启动后没有首次采样，也没有定时样本");
               Check(demand.Refresh().Contains("请求"),"按需模式接受本人即时刷新");
               Until(()=>ally.fire==3&&changes==3,"按需模式即时坐标到达房主");
               string duplicate=demand.Refresh();Check(duplicate.Contains("合并")||duplicate.Contains("正在采样"),"按需模式也合并两秒内的重复采样");
               Thread.Sleep(2850);
               Check(ally.fire==3&&changes==3,"按需响应后不会恢复原来的定时任务");
               ignored=-1;Check(observer.RequestRefresh(),"新局允许接收者请求已登记的队员");
               Until(()=>ignored==1&&changes==4,"按需模式接受队友刷新并返回新鲜坐标");
               Check(ally.fire==4&&here.fire==2&&passive.fire==1,"新局只唤醒重新同意的队员");
           }finally{demand.Cancel();g.Withdraw();}
           Check(!demand.Current()&&demand.Refresh().Contains("未上传"),"按需模式停止后不能被重新唤醒");
           Check(!h.Reporting&&!g.Reporting&&photos==0,"语音位置请求没有开启图片传输");
       }finally{one.Cancel();two.Cancel();three.Cancel();}
   }
 }
 static void Run(){
  folder=Path.Combine(Environment.GetEnvironmentVariable("TEMP2"),"计时验证_"+Guid.NewGuid().ToString("N").Substring(0,9));
  Directory.CreateDirectory(folder);var sim=new Sim();int ok=0,seen=0;string latest=null;bool finished=false;
  RefreshRoom();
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
