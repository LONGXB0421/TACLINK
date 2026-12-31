using System;
using System.Threading;
using System.Drawing;
using System.Text;
using System.IO;
using System.Linq;
using System.Diagnostics;
namespace Squad {
class MediaTest{
 static void Check(bool ok,string note){if(!ok)throw new Exception(note);Console.WriteLine("PASS "+note);}
 static void Wait(Func<bool> ok,string note){Check(SpinWait.SpinUntil(ok,4000),note);}
 static Peer Person(RoomHost h,string name){var p=new Peer(h.Invite,name,"local",name=="房主"?h.HostToken:"",v=>{},()=>{});p.Start();return p;}
 [STAThread] static int Main(){try{Test();return 0;}catch(Exception e){Console.WriteLine(e);return 1;}}
 static void Test(){
  Console.OutputEncoding=Encoding.UTF8;
  byte[] picture;
  using(var art=new Bitmap(1072,603)){
   Check(FrameGrab.Shrink(art)==null,"空黑帧不发送");
   using(var g=Graphics.FromImage(art)){
    g.Clear(Color.SlateGray);
    using(var font=new Font("Microsoft YaHei UI",20))g.DrawString("测试 2026",font,Brushes.White,90,190);
   }
   picture=FrameGrab.Shrink(art);
  }
  var packet=ReportPacket.Build(picture,501,50,false);Check(ReportPacket.Valid(packet),"合成画面有效");
  Check(!ReportPacket.Valid(new byte[0])&&!ReportPacket.Valid(new byte[4096]),"异常数据跳过");
  var bad=(byte[])packet.Clone();bad[bad.Length-1]=0;Check(!ReportPacket.Valid(bad),"不完整图片已拒绝");
  using(var host=new RoomHost("127.0.0.1","夜班",1,"local"))
  using(var a=Person(host,"房主"))
  using(var b=Person(host,"乙"))
  using(var c=Person(host,"丙")){
    int A=0,B=0,C=0;
    a.OnReport=x=>Interlocked.Increment(ref A);
    b.OnReport=x=>Interlocked.Increment(ref B);
    c.OnReport=x=>Interlocked.Increment(ref C);
    Check(!a.Report(packet),"刚进房不能发报点图");
    a.SetEnabled(true);b.SetEnabled(true);c.SetEnabled(true);
    Check(!a.Report(packet),"只开启位置不能发图");
    a.SetReporting(true);b.SetReporting(true);Thread.Sleep(100);
    var start=Stopwatch.StartNew();
    Check(a.Report(packet),"报点独立开启");
    Wait(()=>A==1&&B==1,"房主与收图队友收到 JPEG");
    Console.WriteLine("单机房间回送 "+start.ElapsedMilliseconds+" ms · "+packet.Length+" B");
    Check(C==0,"只开位置的成员不收图");
    a.SetEnabled(false);b.SetEnabled(false);
    Check(a.Report(ReportPacket.Undo(501)),"关位置后报点仍可撤回");
    Wait(()=>A==2&&B==2&&C==0,"两端同步撤回");
    c.SetReporting(true);b.SetReporting(false);Thread.Sleep(360);
    var next=ReportPacket.Build(picture,502,120,true);Check(a.Report(next),"位置已关仍可发图");
    Wait(()=>A==3&&C==1&&B==2,"只有开启报点的成员收图");
    using(var shot=new BoardShot(next,"队友",3120))
    using(var bmp=new Bitmap(400,225))using(var g=Graphics.FromImage(bmp)){
     shot.Draw(g,bmp.Size,new OverlaySettings(),5050,false,false);
     var frame=bmp.GetPixel(170,112);
     Check(frame.R>200&&frame.G<90,"中心红框正确");
     bmp.Save(Path.Combine(Environment.GetEnvironmentVariable("TEMP2"),"overlay.png"));
    }
    int rc=-10,received=0,latest=0;
    a.OnReceipt=(n,k)=>{latest=n;rc=k;Interlocked.Increment(ref received);};
    a.SetReporting(true);Thread.Sleep(325);
    Check(a.Report(ReportPacket.Build(picture,503,123,false)),"房主启用本机预览后发送报点");
    Wait(()=>received==1&&latest==503&&rc==1&&C==2,"房主收到转发数，队友收到原图");
    Check(A==3&&B==2,"本机预览免回传整张 JPEG，已关闭成员未收图");
    Check(a.Report(ReportPacket.Build(picture,503,123,false)),"重复编号测试已发起");
    Wait(()=>received==2&&latest==503&&rc==-1&&C==2,"重复报点返回未转发状态，不重发给队友");
    Check(a.Report(ReportPacket.Undo(503)),"本机预览仍可撤回");
    Wait(()=>A==4&&C==3&&B==2,"本机预览两端同步撤回");
    int guestReceipt=0;
    c.OnReceipt=(n,k)=>{if(n==770&&k==1)Interlocked.Increment(ref guestReceipt);};
    c.SetReporting(true);
    Check(c.Report(ReportPacket.Build(picture,770,100,true)),"队员语音报点独立预览");
    Wait(()=>A==5&&C==3&&guestReceipt==1,"房主收到队员图，队员只收确认");
    var map=new TeamLayer();var now=5000L;
    Check(map.Update(new {kind="roster",slot=1,map=1,epoch=1,members=new[]{new{id=1,name="甲",enabled=true},new{id=2,name="乙",enabled=true}}},now,true),"房间表可读");
    Check(map.Update(new{kind="point",id=1,map=1,epoch=1,x=170.6,y=8,z=15,yaw=45,age=300},now,true),"本机位置可用");
    Check(map.Update(new{kind="point",id=2,map=1,epoch=1,x=250,y=10,z=55,yaw=190,age=200},now,true)&&map.Count==2,"队友位置可用");
    using(var bmp=new Bitmap(390,314))using(var g=Graphics.FromImage(bmp)){
     g.Clear(Color.FromArgb(14,23,21));map.Draw(g,bmp.Size,now,true);bmp.Save(Path.Combine(Environment.GetEnvironmentVariable("TEMP2"),"team-overlay.png"));
    }
    map.Expire(now+181000);Check(map.Count==0,"过期位置已清空");
  }
  using(var source=new Bitmap(1920,1080)){
   using(var g=Graphics.FromImage(source)){g.Clear(Color.SlateGray);g.FillRectangle(Brushes.Gold,910,500,100,80);}
   var large=FrameGrab.Shrink(source,true);var small=FrameGrab.Shrink(source,false);
   Check(large.Length<=ReportPacket.MaxJpeg&&ReportPacket.Valid(ReportPacket.Build(large,901,16,false)),"新画质保持旧包大小上限");
   using(var high=new Bitmap(new MemoryStream(large)))using(var low=new Bitmap(new MemoryStream(small))){
     Check(high.Width==1152&&high.Height==648&&low.Width==768&&low.Height==432,"高清与兼容尺寸均有效");
     Check(high.GetPixel(576,324).R>240&&low.GetPixel(384,216).R>240,"两档保留同一个瞄点");
   }
   using(var shot=new BoardShot(ReportPacket.Build(large,902,16,true),"本人",2000)){
     Check(shot.Photo.Width==1152&&shot.Voice,"高清语音照片可预览");
     var style=new OverlaySettings();
     Check(shot.PaintStamp(shot.At+999,style,false)==0&&shot.PaintStamp(shot.At+1000,style,false)==1,"秒前标签在整秒边界刷新");
     style.Stamp="off";
     Check(shot.PaintStamp(shot.At,style,false)==shot.PaintStamp(shot.At+7999,style,false)&&
         shot.PaintStamp(shot.At+7999,style,false)!=shot.PaintStamp(shot.At+8000,style,false),
         "隐藏时间时只在八秒过期虚线切换时触发定时重绘");
     style.Stamp="peek";
     Check(shot.PaintStamp(shot.At+1400,style,false)<0&&shot.PaintStamp(shot.At+1400,style,true)==1,"放大才显示秒数时保留准确时间");
   }
   Check(!ReportPacket.ValidSize(1152,432)&&!ReportPacket.ValidSize(768,648),"拒绝畸形尺寸");
  }
 }
}
}
