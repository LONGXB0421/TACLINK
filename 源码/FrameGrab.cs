using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.IO;
using System.Threading;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Graphics.Capture;
using Windows.Graphics.Imaging;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;

namespace Squad {
    // One explicit request, one foreground window and one JPEG.
    // There is no monitor capture fallback and no continuous frame history.
    internal static class ForegroundGame {
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr hwnd,out Rect r);
        [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr hwnd,ref Point topLeft);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int code);
        [StructLayout(LayoutKind.Sequential)]struct Rect{public int x,y,w,h;}
#if APP_TESTS
        internal static IntPtr TestForeground=IntPtr.Zero;
        internal static readonly System.Collections.Generic.HashSet<int> TestButtons=new System.Collections.Generic.HashSet<int>();
        public static bool Down(int code){return TestButtons.Contains(code);}
        public static IntPtr Active(){return TestForeground;}
#else
        public static bool Down(int code){return code!=0&&(GetAsyncKeyState(code)&0x8000)!=0;}
        public static IntPtr Active(){return GetForegroundWindow();}
#endif
        public static IntPtr Window(){
            IntPtr h=Active();uint pid;
            if(h==IntPtr.Zero||IsIconic(h)||!IsWindowVisible(h)||GetWindowThreadProcessId(h,out pid)==0)return IntPtr.Zero;
            try{
                using(var p=Process.GetProcessById((int)pid)){
                    if(!p.ProcessName.Equals("EscapeFromTarkov",StringComparison.OrdinalIgnoreCase))return IntPtr.Zero;
                }
                return h==Active()?h:IntPtr.Zero;
            }catch{return IntPtr.Zero;}
        }
        public static Rectangle Area(IntPtr window){
            Rect rect;var p=new Point();
            if(!GetClientRect(window,out rect)||!ClientToScreen(window,ref p)||rect.w<280||rect.h<160)return Rectangle.Empty;
            return new Rectangle(p.X,p.Y,rect.w,rect.h);
        }
    }
    internal static class FrameGrab {
        [ComImport,Guid("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IWindowItem{IntPtr CreateForWindow(IntPtr handle,ref Guid type);}
        [DllImport("d3d11.dll",ExactSpelling=true)]
        static extern int D3D11CreateDevice(IntPtr adapter,uint driver,IntPtr software,uint flags,IntPtr levels,uint count,uint sdk,out IntPtr device,out uint feature,out IntPtr context);
        [DllImport("d3d11.dll",ExactSpelling=true)]
        static extern int CreateDirect3D11DeviceFromDXGIDevice(IntPtr dxgi,out IntPtr result);
        static IDirect3DDevice CreateDevice(){
            IntPtr native=IntPtr.Zero,context=IntPtr.Zero,dxgi=IntPtr.Zero,winrt=IntPtr.Zero;
            try{
                uint feature;
                Marshal.ThrowExceptionForHR(D3D11CreateDevice(IntPtr.Zero,1,IntPtr.Zero,0x20,IntPtr.Zero,0,7,out native,out feature,out context));
                Guid iid=new Guid("54EC77FA-1377-44E6-8C32-88FD5F44C84C");
                Marshal.ThrowExceptionForHR(Marshal.QueryInterface(native,ref iid,out dxgi));
                Marshal.ThrowExceptionForHR(CreateDirect3D11DeviceFromDXGIDevice(dxgi,out winrt));
                return (IDirect3DDevice)Marshal.GetObjectForIUnknown(winrt);
            }finally{
                if(context!=IntPtr.Zero)Marshal.Release(context);
                if(winrt!=IntPtr.Zero)Marshal.Release(winrt);
                if(dxgi!=IntPtr.Zero)Marshal.Release(dxgi);
                if(native!=IntPtr.Zero)Marshal.Release(native);
            }
        }
        internal static GraphicsCaptureItem Item(IntPtr h){
            var factory=WindowsRuntimeMarshal.GetActivationFactory(typeof(GraphicsCaptureItem));
            var interop=(IWindowItem)factory;
            Guid id=new Guid("79C3F95B-31F7-4EC2-A464-632EF5D30760");
            IntPtr item=interop.CreateForWindow(h,ref id);
            try{return (GraphicsCaptureItem)Marshal.GetObjectForIUnknown(item);}
            finally{if(item!=IntPtr.Zero)Marshal.Release(item);}
        }
        public static byte[] Take(IntPtr game,Func<bool> current){
            if(game==IntPtr.Zero||!current()||game!=ForegroundGame.Window())return null;
            var bytes=OneWindow(game,()=>current()&&ForegroundGame.Active()==game);
            return current()&&game==ForegroundGame.Window()?bytes:null;
        }
#if APP_TESTS
        internal static byte[] TestOnlyWindow(IntPtr test){return OneWindow(test,()=>true);}
#endif
        internal static byte[] TakeSelected(GraphicsCaptureItem selected,Func<bool> current){
            if(selected==null||!current())return null;
            var picture=OneWindow(IntPtr.Zero,current,selected);
            return current()?picture:null;
        }
        static byte[] OneWindow(IntPtr hwnd,Func<bool> current,GraphicsCaptureItem selected=null){
            if(!GraphicsCaptureSession.IsSupported())throw new NotSupportedException("系统不支持单窗口采集");
            var item=selected??Item(hwnd);
            if(item.Size.Width<280||item.Size.Height<160||(long)item.Size.Width*item.Size.Height>17000000)return null;
            using(var device=CreateDevice())
            using(var frames=Direct3D11CaptureFramePool.CreateFreeThreaded(device,DirectXPixelFormat.B8G8R8A8UIntNormalized,1,item.Size))
            using(var session=frames.CreateCaptureSession(item)){
                if(!current())return null;
                var time=Stopwatch.StartNew();
                session.StartCapture();
                while(time.ElapsedMilliseconds<900&&current()){
                    using(var frame=frames.TryGetNextFrame()){
                        if(frame==null){Thread.Sleep(3);continue;}
                        if(frame.ContentSize.Width!=item.Size.Width||frame.ContentSize.Height!=item.Size.Height||!current())return null;
                        var work=SoftwareBitmap.CreateCopyFromSurfaceAsync(frame.Surface);
                        while(work.Status==Windows.Foundation.AsyncStatus.Started){
                            if(!current()||time.ElapsedMilliseconds>1350){work.Cancel();return null;}
                            Thread.Sleep(2);
                        }
                        using(var surface=work.GetResults()){
                            int w=surface.PixelWidth,h=surface.PixelHeight;
                            if(w!=item.Size.Width||h!=item.Size.Height||surface.BitmapPixelFormat!=BitmapPixelFormat.Bgra8||!current())return null;
                            var buffer=new Windows.Storage.Streams.Buffer((uint)(w*h*4));
                            surface.CopyToBuffer(buffer);
                            byte[] bytes=new byte[w*h*4];
                            using(var reader=Windows.Storage.Streams.DataReader.FromBuffer(buffer))reader.ReadBytes(bytes);
                            if(!current())return null;
                            var pins=GCHandle.Alloc(bytes,GCHandleType.Pinned);
                            try{
                                using(var bmp=new Bitmap(w,h,w*4,PixelFormat.Format32bppRgb,pins.AddrOfPinnedObject()))return Shrink(bmp);
                            }finally{pins.Free();}
                        }
                    }
                }
            }
            return null;
        }
        static readonly ImageCodecInfo Codec=ImageCodecInfo.GetImageEncoders().First(i=>i.MimeType=="image/jpeg");
        public static byte[] Shrink(Bitmap original){
            using(var dst=new Bitmap(768,432,PixelFormat.Format24bppRgb)){
                using(var g=Graphics.FromImage(dst)){
                    double factor=Math.Min(original.Width/768d,original.Height/432d);
                    int w=(int)Math.Round(factor*768),h=(int)Math.Round(factor*432);
                    var source=new Rectangle((original.Width-w)/2,(original.Height-h)/2,w,h);
                    g.InterpolationMode=InterpolationMode.Bilinear;
                    g.DrawImage(original,new Rectangle(0,0,768,432),source,GraphicsUnit.Pixel);
                }
                int light=0;
                for(int y=12;y<432;y+=24)for(int x=12;x<768;x+=24){var c=dst.GetPixel(x,y);if(c.R+c.G+c.B>20)light++;}
                if(light<4)return null;
                foreach(long quality in new long[]{76,57,38,21,12}){
                    using(var output=new MemoryStream())
                    using(var settings=new EncoderParameters(1)){
                        settings.Param[0]=new EncoderParameter(System.Drawing.Imaging.Encoder.Quality,quality);
                        dst.Save(output,Codec,settings);
                        if(output.Length<=ReportPacket.MaxJpeg)return output.ToArray();
                    }
                }
                return null;
            }
        }
    }
}
