using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Diagnostics;
using System.Linq;
using System.IO;
using System.Runtime.InteropServices;

namespace Squad {
    // Only synthetic pixels. No window selection, microphone, room or network.
    static class JpegTest {
        static void Fill(Bitmap bmp,int amplitude){
            var rng=new Random(2291);
            var row=new int[bmp.Width];
            var data=bmp.LockBits(new Rectangle(0,0,bmp.Width,bmp.Height),ImageLockMode.WriteOnly,PixelFormat.Format32bppRgb);
            try{
                for(int y=0;y<bmp.Height;y++){
                    for(int x=0;x<row.Length;x++){
                        int v=rng.Next(amplitude+1)+(255-amplitude)/2;
                        row[x]=unchecked((int)0xff000000)|(v*0x10101);
                    }
                    Marshal.Copy(row,0,IntPtr.Add(data.Scan0,y*data.Stride),row.Length);
                }
            }finally{bmp.UnlockBits(data);}
            using(var g=Graphics.FromImage(bmp))g.FillRectangle(Brushes.Gold,bmp.Width/2-28,bmp.Height/2-22,56,44);
        }
        static void Bench(Bitmap scene,bool detail,int level){
            string name=(detail?"high-":"small-")+level;
            var expected=FrameGrab.Shrink(scene,detail);
            if(expected==null||!ReportPacket.Valid(ReportPacket.Build(expected,1,1,false)))
                throw new InvalidDataException("invalid JPEG "+name);
            File.WriteAllBytes(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,name+".jpg"),expected);
            const int rounds=9;
            var allocated=new long[rounds];var elapsed=new double[rounds];var watch=Stopwatch.StartNew();
            for(int i=0;i<rounds;i++){
                long start=GC.GetAllocatedBytesForCurrentThread();
                watch.Restart();var bytes=FrameGrab.Shrink(scene,detail);watch.Stop();
                allocated[i]=GC.GetAllocatedBytesForCurrentThread()-start;elapsed[i]=watch.Elapsed.TotalMilliseconds;
                if(!expected.SequenceEqual(bytes))throw new InvalidDataException("inconsistent JPEG "+name);
            }
            Array.Sort(allocated);Array.Sort(elapsed);
            using(var decoded=new Bitmap(new MemoryStream(expected))){
                Console.WriteLine("METRIC {0} resolution={1}x{2} jpeg={3} managed={4} median-ms={5:F2}",
                    name,decoded.Width,decoded.Height,expected.Length,allocated[rounds/2],elapsed[rounds/2]);
            }
        }
        [STAThread] static int Main(){
            try{
                using(var bmp=new Bitmap(1920,1080,PixelFormat.Format32bppRgb)){
                    foreach(int level in new[]{0,24,42,64,112,255}){
                        Fill(bmp,level);Bench(bmp,true,level);Bench(bmp,false,level);
                    }
                }
                Console.WriteLine("PASS 12 synthetic JPEG cases");return 0;
            }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
        }
    }
}
