using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Squad {
    // Reproducible synthetic test. This same file compiles with the two release tags.
    internal class ClarityTest:Form {
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int width,int height,uint flags);
        protected override bool ShowWithoutActivation{get{return true;}}
        readonly string root=AppDomain.CurrentDomain.BaseDirectory;
        readonly Bitmap image=new Bitmap(1920,1080,PixelFormat.Format32bppRgb);
        [STAThread] static void Main(){
            System.Threading.Thread.CurrentThread.CurrentCulture=System.Globalization.CultureInfo.InvariantCulture;
            Application.Run(new ClarityTest());
        }
        void Draw(){
            using(var g=Graphics.FromImage(image)){
                g.Clear(Color.FromArgb(75,98,92));
                using(var sky=new LinearGradientBrush(new Rectangle(0,0,1920,450),Color.SlateGray,Color.LightSteelBlue,90f))g.FillRectangle(sky,0,0,1920,450);
                var rand=new Random(317);
                for(int i=0;i<900;i++){
                    int x=rand.Next(1920),y=rand.Next(380,670);
                    using(var b=new SolidBrush(Color.FromArgb(rand.Next(30,76),rand.Next(55,98),rand.Next(51,86))))
                        g.FillPolygon(b,new[]{new Point(x-35,y+65),new Point(x,y-rand.Next(28,95)),new Point(x+35,y+65)});
                }
                g.FillRectangle(Brushes.DarkSlateGray,500,310,950,440);
                g.FillRectangle(Brushes.Gray,517,335,916,393);
                for(int x=0;x<900;x+=15)g.DrawLine(Pens.DimGray,524+x,335,524+x,728);
                for(int x=0;x<6;x++){
                    g.FillRectangle(Brushes.DarkSlateGray,565+x*145,395,110,170);
                    g.DrawRectangle(Pens.DarkGray,565+x*145,395,109,169);
                    g.DrawLine(Pens.DarkGray,619+x*145,394,619+x*145,565);
                    g.DrawLine(Pens.DarkGray,565+x*145,475,675+x*145,475);
                }
                for(int i=0;i<7000;i++){
                    int x=rand.Next(1920),y=rand.Next(755,1080);
                    g.DrawLine(i%2==0?Pens.DarkOliveGreen:Pens.DarkSlateGray,x,y,x+rand.Next(-4,5),y-rand.Next(3,16));
                }
                g.FillRectangle(Brushes.Black,936,507,35,80);g.FillEllipse(Brushes.Black,940,481,24,26);
                using(var font=new Font("Segoe UI",13,FontStyle.Bold,GraphicsUnit.Pixel))g.DrawString("B-17    12m",font,Brushes.White,987,532);
                using(var font=new Font("Segoe UI",19,FontStyle.Bold,GraphicsUnit.Pixel))g.DrawString("GATE 04",font,Brushes.Gold,802,493);
                for(int i=0;i<24;i++)g.FillRectangle(Brushes.WhiteSmoke,855+i*3,549,1,25);
            }
        }
        public ClarityTest(){
            Text="TACLINK synthetic detail";ShowInTaskbar=false;FormBorderStyle=FormBorderStyle.None;
            StartPosition=FormStartPosition.Manual;Bounds=new Rectangle(-1920,-1080,1920,1080);Draw();
            Paint+=(s,e)=>e.Graphics.DrawImageUnscaled(image,0,0);
            Shown+=async(s,e)=>{
                try{
                    SetWindowPos(Handle,new IntPtr(1),8,8,1920,1080,0x50);Invalidate();Update();await Task.Delay(350);
                    var hwnd=Handle;
                    await Task.Run(()=>Run(hwnd));
                }catch(Exception ex){File.WriteAllText(Path.Combine(root,"quality-fail.txt"),ex.ToString());}
                finally{Close();}
            };
        }
        void Run(IntPtr hwnd){
            const int samples=21;
            var watch=Stopwatch.StartNew();
            var result=new List<double>();int last=0;
#if !LEGACY
            FrameGrab.Warm();
#endif
            double init=watch.Elapsed.TotalMilliseconds;
            byte[] b=null;
            for(int i=0;i<samples+1;i++){
                watch.Restart();
#if LEGACY
                b=FrameGrab.TestOnlyWindow(hwnd);
#else
                b=FrameGrab.TestOnlyWindow(hwnd,true);
#endif
                double elapsed=watch.Elapsed.TotalMilliseconds;
                if(b==null||!ReportPacket.Valid(ReportPacket.Build(b,1,1,false)))throw new Exception("invalid capture");
                last=b.Length;
                if(i>0)result.Add(elapsed);
                else init+=elapsed;
            }
            result.Sort();
            string label;
            using(var data=new MemoryStream(b))using(var pic=new Bitmap(data)){
                label=pic.Width+"x"+pic.Height;
                Bitmap resized=new Bitmap(360,200);
                using(var g=Graphics.FromImage(resized)){
                    g.InterpolationMode=InterpolationMode.Bilinear;g.PixelOffsetMode=PixelOffsetMode.Half;
                    g.DrawImage(pic,new Rectangle(-780,-440,1920,1080));
                }
                double err=0;
                for(int y=0;y<200;y++)for(int x=0;x<360;x++){
                    var a=image.GetPixel(x+780,y+440);var c=resized.GetPixel(x,y);
                    err+=Math.Pow((a.R-c.R)*.299+(a.G-c.G)*.587+(a.B-c.B)*.114,2);
                }
                label+=" centerLumaRMSE="+Math.Sqrt(err/72000).ToString("F2");
                resized.Save(Path.Combine(root,"crop.png"));resized.Dispose();
            }
            File.WriteAllBytes(Path.Combine(root,"snapshot.jpg"),b);
            File.WriteAllText(Path.Combine(root,"quality.txt"),label+" bytes="+last+" init="+init.ToString("F1")+" p50="+result[10].ToString("F1")+" p95="+result[19].ToString("F1")+" samples="+string.Join(",",result.Select(x=>x.ToString("F1"))));
        }
    }
}
