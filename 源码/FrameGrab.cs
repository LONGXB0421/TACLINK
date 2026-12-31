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
                uint after;
                return WindowIdentity.IsGame(pid)&&h==Active()&&GetWindowThreadProcessId(h,out after)!=0&&pid==after?h:IntPtr.Zero;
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
        [ComImport,Guid("5B0D3235-4DBA-4D44-865E-8F1D0E4FD04D"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IBufferBytes { void GetBuffer(out IntPtr data,out uint capacity); }
        static readonly object gpu=new object();
        static IDirect3DDevice shared;
        static IDirect3DDevice Device(){
            if(shared==null)shared=CreateDevice();
            return shared;
        }
        // Only initialise D3D, never capture or bind a window during warm-up.
        internal static void Warm(){
            lock(gpu){try{Device();}catch{}}
        }
        internal static void Release(){
            lock(gpu){var d=shared;shared=null;if(d!=null)try{d.Dispose();}catch{}}
        }
        public static byte[] Take(IntPtr game,Func<bool> current,bool detail=false){
            if(game==IntPtr.Zero||!current()||game!=ForegroundGame.Window())return null;
            var bytes=OneWindow(game,()=>current()&&ForegroundGame.Active()==game,null,detail);
            return current()&&game==ForegroundGame.Window()?bytes:null;
        }
#if APP_TESTS
        internal static int MappedFrames;
        internal static byte[] TestOnlyWindow(IntPtr test,bool detail=false){return OneWindow(test,()=>true,null,detail);}
#endif
        internal static byte[] TakeSelected(GraphicsCaptureItem selected,Func<bool> current,bool detail=false){
            if(selected==null||!current())return null;
            var picture=OneWindow(IntPtr.Zero,current,selected,detail);
            return current()?picture:null;
        }
        static byte[] OneWindow(IntPtr hwnd,Func<bool> current,GraphicsCaptureItem selected,bool detail){
            if(!GraphicsCaptureSession.IsSupported())throw new NotSupportedException("系统不支持单窗口采集");
            var item=selected??Item(hwnd);
            var size=item.Size;
            if(size.Width<280||size.Height<160||(long)size.Width*size.Height>17000000)return null;
            lock(gpu){
                if(!current())return null;
                try{
                    using(var frames=Direct3D11CaptureFramePool.CreateFreeThreaded(Device(),DirectXPixelFormat.B8G8R8A8UIntNormalized,1,size))
                    using(var session=frames.CreateCaptureSession(item))
                    using(var ready=new AutoResetEvent(false)){
                        if(!current())return null;
                        Windows.Foundation.TypedEventHandler<Direct3D11CaptureFramePool,object> arrived=(s,e)=>{
                            try{ready.Set();}catch(ObjectDisposedException){}
                        };
                        frames.FrameArrived+=arrived;
                        try{
                            var time=Stopwatch.StartNew();
                            session.StartCapture();
                            while(time.ElapsedMilliseconds<900&&current()){
                                if(!ready.WaitOne(24))continue;
                                using(var frame=frames.TryGetNextFrame()){
                                    if(frame==null)continue;
                                    if(frame.ContentSize.Width!=size.Width||frame.ContentSize.Height!=size.Height||!current())return null;
                                    var op=SoftwareBitmap.CreateCopyFromSurfaceAsync(frame.Surface);
                                    using(var copied=new ManualResetEventSlim(false)){
                                        op.Completed=(o,state)=>{try{copied.Set();}catch(ObjectDisposedException){}};
                                        if(!copied.Wait(560)){op.Cancel();return null;}
                                    }
                                    using(var surface=op.GetResults()){
                                        if(surface.PixelWidth!=size.Width||surface.PixelHeight!=size.Height||
                                            surface.BitmapPixelFormat!=BitmapPixelFormat.Bgra8||!current())return null;
                                        using(var pixels=surface.LockBuffer(BitmapBufferAccessMode.Read))
                                        using(var reference=pixels.CreateReference()){
                                            var plane=pixels.GetPlaneDescription(0);
                                            IntPtr address;uint capacity;
                                            ((IBufferBytes)reference).GetBuffer(out address,out capacity);
                                            if(address==IntPtr.Zero||plane.Stride<4*size.Width||plane.StartIndex<0||
                                               (long)plane.StartIndex+(long)plane.Stride*(size.Height-1)+4*size.Width>capacity)return null;
#if APP_TESTS
                                            System.Threading.Interlocked.Increment(ref MappedFrames);
#endif
                                            // No second full-size staging buffer or large managed array.
                                            using(var original=new Bitmap(size.Width,size.Height,plane.Stride,PixelFormat.Format32bppRgb,
                                                IntPtr.Add(address,plane.StartIndex)))return Shrink(original,detail);
                                        }
                                    }
                                }
                            }
                            return null;
                        }finally{frames.FrameArrived-=arrived;}
                    }
                }catch{Release();throw;}
            }
        }
        static readonly ImageCodecInfo Codec=ImageCodecInfo.GetImageEncoders().First(i=>i.MimeType=="image/jpeg");
        // GDI+ can emit a very large JPEG on the first try. Only the prefix that
        // could fit in a packet is useful. Count every byte for the next quality
        // estimate, and reuse this bounded write-only stream within one shot.
        sealed class JpegOutput:Stream {
            byte[] prefix;
            long length,pos;
            public override bool CanRead{get{return false;}}
            public override bool CanSeek{get{return true;}}
            public override bool CanWrite{get{return true;}}
            public override long Length{get{return length;}}
            public override long Position{
                get{return pos;}
                set{if(value<0)throw new ArgumentOutOfRangeException("value");pos=value;}
            }
            public override void Flush(){}
            public override int Read(byte[] buffer,int offset,int count){throw new NotSupportedException();}
            public override long Seek(long offset,SeekOrigin origin){
                if(origin!=SeekOrigin.Begin&&origin!=SeekOrigin.Current&&origin!=SeekOrigin.End)
                    throw new ArgumentOutOfRangeException("origin");
                Position=checked(offset+(origin==SeekOrigin.End?length:origin==SeekOrigin.Current?pos:0));
                return pos;
            }
            public override void SetLength(long value){
                if(value<0)throw new ArgumentOutOfRangeException("value");
                if(value>length&&length<ReportPacket.MaxJpeg&&prefix!=null)
                    Array.Clear(prefix,(int)length,(int)Math.Min(value,ReportPacket.MaxJpeg)-(int)length);
                length=value;if(pos>length)pos=length;
            }
            public override void Write(byte[] source,int offset,int count){
                if(source==null)throw new ArgumentNullException("source");
                if(offset<0||count<0||offset>source.Length-count)throw new ArgumentOutOfRangeException();
                if(count==0)return;
                if(pos<ReportPacket.MaxJpeg){
                    if(prefix==null)prefix=new byte[ReportPacket.MaxJpeg];
                    if(pos>length)SetLength(pos);
                    Buffer.BlockCopy(source,offset,prefix,(int)pos,Math.Min(count,prefix.Length-(int)pos));
                }
                pos=checked(pos+count);if(pos>length)length=pos;
            }
            public byte[] Finish(){
                if(length<=0||length>ReportPacket.MaxJpeg||prefix==null)return null;
                var result=new byte[(int)length];Buffer.BlockCopy(prefix,0,result,0,result.Length);
                return result;
            }
        }
        static byte[] Encode(JpegOutput output,Bitmap dst,long quality,out long bytes){
            output.SetLength(0);
            using(var settings=new EncoderParameters(1)){
                settings.Param[0]=new EncoderParameter(System.Drawing.Imaging.Encoder.Quality,quality);
                dst.Save(output,Codec,settings);bytes=output.Length;
                return output.Finish();
            }
        }
        static void Draw(Graphics g,Bitmap image,Rectangle dest,Rectangle src){
            g.CompositingMode=CompositingMode.SourceCopy;
            g.InterpolationMode=InterpolationMode.Bilinear;
            g.PixelOffsetMode=PixelOffsetMode.Half;
            g.DrawImage(image,dest,src,GraphicsUnit.Pixel);
        }
        static bool HasPicture(Bitmap image){
            int n=0;
            for(int y=10;y<image.Height;y+=24)for(int x=10;x<image.Width;x+=24){
                Color c=image.GetPixel(x,y);if(c.R+c.G+c.B>20&&++n>=4)return true;
            }
            return false;
        }
        // Preserve full detail near the crosshair. If the background is very textured,
        // spend fewer bits there before reducing the quality of the centre.
        static void ProtectCentre(Bitmap dst){
            // Work on pairs of rows. No second full-frame rescale or copy.
            int w=dst.Width,h=dst.Height;
            int[] a=new int[w],b=new int[w];
            var bits=dst.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadWrite,PixelFormat.Format32bppRgb);
            try{
                for(int y=0;y+1<h;y+=2){
                    IntPtr p=IntPtr.Add(bits.Scan0,y*bits.Stride),q=IntPtr.Add(p,bits.Stride);
                    Marshal.Copy(p,a,0,w);Marshal.Copy(q,b,0,w);
                    bool centre=y>=h/4&&y<h*3/4;
                    for(int x=0;x<w;x+=2){
                        if(centre&&x==w/4)x=w*3/4;
                        const int mask=0xfcfcfc;
                        int mean=((a[x]&mask)+(a[x+1]&mask)+(b[x]&mask)+(b[x+1]&mask))>>2;
                        a[x]=a[x+1]=b[x]=b[x+1]=mean|unchecked((int)0xff000000);
                    }
                    Marshal.Copy(a,0,p,w);Marshal.Copy(b,0,q,w);
                }
            }finally{dst.UnlockBits(bits);}
        }
        public static byte[] Shrink(Bitmap original,bool detail=false){
            using(var output=new JpegOutput())return Shrink(original,detail,output);
        }
        static byte[] Shrink(Bitmap original,bool detail,JpegOutput output){
            double unit=Math.Min(original.Width/16d,original.Height/9d);
            int w=(int)Math.Round(unit*16),h=(int)Math.Round(unit*9);
            var source=new Rectangle((original.Width-w)/2,(original.Height-h)/2,w,h);
            int width=detail&&w>=1152&&h>=648?1152:768,height=width*9/16;
            using(var dst=new Bitmap(width,height,PixelFormat.Format32bppRgb)){
                using(var g=Graphics.FromImage(dst))Draw(g,original,new Rectangle(0,0,width,height),source);
                if(!HasPicture(dst))return null;
                long bytes;
                byte[] jpeg=Encode(output,dst,width==1152||!detail?76:84,out bytes);
                if(jpeg!=null)return jpeg;
                // For highly textured frames the lower resolution preserves more useful
                // contrast than driving a 1152-wide JPEG below quality 25.
                if(width==1152&&bytes>138000)return Shrink(original,false,output);
                if(bytes>90000)ProtectCentre(dst);
                long next=bytes<=68000?68:bytes<=78000?55:bytes<=90000?47:bytes<=101000?43:
                    bytes<=114000?33:bytes<=138000?25:bytes<=190000?19:13;
                jpeg=Encode(output,dst,next,out bytes);
                if(jpeg!=null)return jpeg;
                long last=Math.Min(next-5,(long)(next*50500/bytes));
                jpeg=Encode(output,dst,Math.Max(12,last),out bytes);
                if(jpeg!=null)return jpeg;
                if(width>768)return Shrink(original,false,output);
                return Encode(output,dst,9,out bytes);
            }
        }
    }
}
