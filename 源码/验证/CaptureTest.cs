using System;
using System.Text;
using System.IO;
using System.Threading;
using System.Diagnostics;
using System.Collections.Generic;
namespace Squad{
internal static class CaptureTest{
 class FakeKey:IShotKey{
  public bool Foreground=true;public Action Next;public int Count;
  public bool Ready(out string why){why=Foreground?"":"wait";return Foreground;}
  public bool Press(){Count++;Next();return true;}
 }
 static readonly string parent=Path.GetFullPath(Environment.GetEnvironmentVariable("TEMP2"));
 static string root;
 static int seq=0;
 static void Check(bool ok,string label){if(!ok)throw new Exception(label);Console.WriteLine("PASS "+label);}
 static string Fresh(bool old=false){return Path.Combine(root,DateTime.Now.AddDays(old?-1:0).ToString("yyyy-MM-dd'['HH-mm']'")+"_7.86, 38.06, -27.57_-0.03307, -0.13322, 0.00384, -0.99053_21.87 ("+(++seq)+").png");}
 static void Touch(string file){
  if(Path.GetDirectoryName(file)!=root||!root.StartsWith(parent+Path.DirectorySeparatorChar))throw new Exception("工作区保护");
  File.WriteAllBytes(file,Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jRz0AAAAASUVORK5CYII="));
 }
 [STAThread] static int Main(){
  Console.OutputEncoding=Encoding.UTF8;
  try{
   root=Path.Combine(parent,"验证截图_"+Guid.NewGuid().ToString("N").Substring(0,9));
   Directory.CreateDirectory(root);
   var before=Fresh();Touch(before);
   var voluntary=Path.Combine(root,"普通截图.png");Touch(voluntary);
   bool current=true;int count=0;
   var k=new FakeKey();
   Func<Fix,int,bool> ack=(p,age)=>{count++;return true;};
   using(var cap=new Acquisition(root,k,()=>current)){
    k.Foreground=false;Check(cap.Once(2,true,ack).Skipped&&k.Count==0,"游戏不在前台时不发键");
    k.Foreground=true;string good=Fresh();k.Next=()=>Touch(good);
    var r=cap.Once(2,true,ack);Console.WriteLine(r.Text);
    Check(r.Cleaned&&!File.Exists(good)&&r.Accepted&&count==1,"仅删除本次成功定位的自建测试图，使用回收站");
    var wrong=Path.Combine(root,"发给朋友的图.png");k.Next=()=>Touch(wrong);
    Check(!cap.Once(2,true,ack).Cleaned&&File.Exists(wrong)&&count==1,"普通图保留");
    var a=Fresh();var b=Fresh();k.Next=()=>{Touch(a);Touch(b);};
    Check(!cap.Once(2,true,ack).Cleaned&&File.Exists(a)&&File.Exists(b),"同轮多张图全部保留");
    var older=Fresh(true);k.Next=()=>Touch(older);Check(!cap.Once(2,true,ack).Cleaned&&File.Exists(older),"拒绝历史日期");
    var noack=Fresh();k.Next=()=>Touch(noack);Check(!cap.Once(2,true,(p,age)=>false).Cleaned&&File.Exists(noack),"房间未确认不删除");
    var edited=Fresh();k.Next=()=>Touch(edited);Check(!cap.Once(2,true,(p,age)=>{File.AppendAllText(edited,"changed");return true;}).Cleaned&&File.Exists(edited),"确认后文件身份或内容变化时保留");
    var cancel=Fresh();k.Next=()=>Touch(cancel);Check(!cap.Once(2,true,(p,age)=>{current=false;return true;}).Cleaned&&File.Exists(cancel),"关定位后停止清理");
    Check(File.Exists(before)&&File.Exists(voluntary),"不动启动前文件");
   }
   string off="";Check(!new GameKey(10).Ready(out off),"真实系统非塔科夫前台，未发送键盘事件");
   Console.WriteLine("TEST "+root);
   return 0;
  }catch(Exception ex){Console.WriteLine(ex);return 1;}
 }
}
}
