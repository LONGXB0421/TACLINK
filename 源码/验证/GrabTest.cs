using System;
using System.Drawing;
using System.Windows.Forms;
using System.Threading.Tasks;
using System.IO;
using System.Diagnostics;
namespace Squad {
class GrabTest:Form {
 [System.Runtime.InteropServices.DllImport("user32.dll")]static extern bool SetWindowPos(IntPtr hwnd, IntPtr after,int x,int y,int w,int h,uint flags);
 protected override bool ShowWithoutActivation{get{return true;}}
 static string file=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"grab-test.txt");
 [STAThread] static void Main(){Application.Run(new GrabTest());}
 GrabTest(){
  Text="Own synthetic window";ShowInTaskbar=false;FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;
 Bounds=new Rectangle(-1600,-1200,960,540);BackColor=Color.SlateBlue;
  Paint+=(s,e)=>{e.Graphics.FillRectangle(Brushes.Gold,400,200,160,140);};
  Shown+=async(s,e)=>{
   try{
    SetWindowPos(Handle,new IntPtr(1),10,10,960,540,0x50);Invalidate();Update();
    await Task.Delay(260);
    var hwnd=Handle;
    var timer=Stopwatch.StartNew();
    var b=await Task.Run(()=>FrameGrab.TestOnlyWindow(hwnd));
    var text="no capture "+timer.ElapsedMilliseconds+"ms";
    if(b!=null){
     var ms=timer.ElapsedMilliseconds;
     var p=ReportPacket.Build(b,51,100,false);
     using(var photo=new Bitmap(new MemoryStream(b))){
      text=String.Format("center {0} edge {1} size {2} x {3}, {4} bytes, {5} ms, packet valid {6}",photo.GetPixel(384,216),photo.GetPixel(14,14),photo.Width,photo.Height,b.Length,ms,ReportPacket.Valid(p));
     }
    }
    File.WriteAllText(file,text+" mapped="+FrameGrab.MappedFrames+Environment.NewLine);
    for(int i=0;i<6;i++){
     timer.Restart();byte[] image=await Task.Run(()=>FrameGrab.TestOnlyWindow(hwnd));
     long elapsed=timer.ElapsedMilliseconds;
     File.AppendAllText(file,"next "+elapsed+" ms, "+(image==null?0:image.Length)+" bytes"+Environment.NewLine);
    }
   }catch(Exception ex){File.WriteAllText(file,ex.ToString());}finally{Close();}
  };
 }
}
}
