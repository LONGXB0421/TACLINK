using System;
using System.Threading;
using System.IO;
using System.Collections.Generic;
using System.Web.Script.Serialization;
namespace Squad{
class RoomTest{
 static void Check(bool pass,string name){if(!pass)throw new Exception(name);Console.WriteLine("PASS "+name);}
 static void Wait(Func<bool> ok,string name){Check(SpinWait.SpinUntil(ok,3500),name);}
 static Peer Join(RoomHost host,string name,string pass,Action<object> log){
  var p=new Peer(host.Invite,name,pass,name=="A"?host.HostToken:"",log,()=>{});p.Start();return p;
 }
 static void Main(){
  Console.OutputEncoding=System.Text.Encoding.UTF8;
  Check(Net.Private(System.Net.IPAddress.Parse("100.64.0.1"))&&Net.Private(System.Net.IPAddress.Parse("100.127.255.253"))&&!Net.Private(System.Net.IPAddress.Parse("100.128.0.1")),"虚拟组网地址范围");
  using(var h=new RoomHost("127.0.0.1","Mixed",2,"room-pass"))
  using(var home=Join(h,"A","",_=>{})){
    string primary=h.Invite;
    Check(String.IsNullOrEmpty(h.BackupInvite),"进房不会开放备用端口");
    bool refused=false;
    try{h.StartBackup("0.0.0.0");}catch(InvalidOperationException){refused=true;}
    Check(refused,"拒绝监听全部网卡");
    var share=h.StartBackup("127.0.0.1");
    Check(share!=primary&&share.Split('/')[3]==primary.Split('/')[3]&&h.Invite==primary&&!share.Contains("room-pass"),"备用入口共享同一证书且原邀请不变");
    bool rejected=false;
    try{using(var guest=new Peer(share,"guest","wrong","",_=>{},()=>{})){}}
    catch(InvalidDataException){rejected=true;}
    Check(rejected,"备用入口仍检查房间密码");
    using(var guest=new Peer(share,"Guest","room-pass","",_=>{},()=>{})){
        guest.Start();Check(guest.Id==2&&guest.Connected&&!guest.Reporting,"备用邀请进入原房间且默认不报点");
        h.StopBackup();
        Check(h.BackupInvite==null&&guest.Connected&&home.Connected,"停止备用入口不踢掉已连接队员");
        bool stopped=false;
        try{using(var extra=new Peer(share,"guest2","room-pass","",_=>{},()=>{})){}}
        catch(System.Net.Sockets.SocketException){stopped=true;}catch(TimeoutException){stopped=true;}
        Check(stopped,"关闭后旧备用邀请不能再用");
        using(var normal=Join(h,"New","room-pass",_=>{})){
          Check(normal.Id==3&&guest.Connected,"原邀请仍可接受新成员");
        }
    }
  }
  Fix f,k;
  Check(Fix.Parse("2026-09-04[18-33]_7.86, 38.06, -27.57_-0.03307, -0.13322, 0.00384, -0.99053_21.87 (0).png",out f),"公开文件名样例");
  Console.WriteLine("yaw "+f.Yaw);
  Check(Math.Abs(f.X-7.86)<.001&&Math.Abs(f.Y-38.06)<.001&&Math.Abs(f.Z+27.57)<.001&&f.Yaw>14&&f.Yaw<16,"坐标与朝向");
  Check(!Fix.Parse("2026-09-04[18-33]_8, 0, -4_0,0,0,0_12 (0).png",out k),"拒绝零四元数");
  Check(Fix.Parse("2026-09-04[18-33]7.86, 38.06, -27.57-0.03307, -0.13322, 0.00384, -0.99053 (2).png",out k),"兼容无下划线文件名");
  Check(f.Encode(2,1,411,555,true).Length==16&&f.Encode(2,1,300,21,false).Length==14,"朝向开关与二进制长度");
  using(var h=new RoomHost("127.0.0.1","Local",2,"demoOnly")){
   int seen=0,clear=0,seenC=0;string last=null;
   using(var a=Join(h,"A","",_=>{})){
    bool rejected=false;
    try{using(var nope=Join(h,"Bad","bad",_=>{})){}}
    catch(InvalidDataException){rejected=true;}Check(rejected,"拒绝错误密码");
    using(var b=Join(h,"B","demoOnly",v=>{var s=Data.Json(v);if(s.Contains("\"point\"")){last=s;Interlocked.Increment(ref seen);}if(s.Contains("\"withdraw\""))Interlocked.Increment(ref clear);}))
    using(var c=Join(h,"C","demoOnly",v=>{if(Data.Json(v).Contains("\"point\""))Interlocked.Increment(ref seenC);})){
     Wait(()=>a.Detail&&b.Detail&&c.Detail,"新版全员支持高清");
     using(var legacy=new Peer(h.Invite,"Old","demoOnly","",x=>{},()=>{},null,null,false)){
       legacy.Start();
       Wait(()=>!a.Detail&&!b.Detail&&!c.Detail&&!legacy.Detail,"无高清能力的队友进房后自动切换兼容尺寸");
     }
     Wait(()=>a.Detail&&b.Detail&&c.Detail,"旧客户端离开后恢复高清");
     Check(!a.Offer(f,2,1,300,false,()=>true),"未启用时不传位置");
     a.SetEnabled(true);b.SetEnabled(true);Thread.Sleep(110);
     Check(a.Offer(f,2,1,414,false,()=>true),"房主确认 14 B 位置");
     Wait(()=>seen==1,"第二个客户端收到位置");
     Check(last.Contains("\"yaw\":null")&&!last.Contains(".png")&&seenC==0,"不含方向和文件名，关闭的客户端收不到点");
     Thread.Sleep(550);c.SetEnabled(true);Thread.Sleep(100);
     Check(a.Offer(f,2,1,334,true,()=>true),"房主确认 16 B 位置");
     Wait(()=>seen==2&&seenC==1,"两位队友均收到位置");
     Console.WriteLine(last);
     a.SetEnabled(false);Wait(()=>clear>=1,"关闭后已撤销位置");
     a.Send(new{op="map",id=1});Wait(()=>b.Map==1&&c.Epoch==2,"房主换图同步");
     Check(!b.Offer(f,2,1,331,false,()=>true),"拒绝原局数据");
     c.Send(new{op="map",id=8});Thread.Sleep(100);Check(b.Map==1,"非房主不能换图");
     a.Send(new{op="kick",id=3});Wait(()=>!c.Connected,"房主可以移出队友");
     a.Dispose();Wait(()=>!b.Connected,"退出后连接关闭");
    }
   }
  }
 }
}
}
