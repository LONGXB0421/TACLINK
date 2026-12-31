using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Squad {
    // Inspect button edges only. Never consume, forward or synthesize game input.
    internal sealed class AimClick {
        const ushort LeftDown=1,LeftUp=2,RightDown=4,RightUp=8;
        bool right,left;
        public void Clear(){right=left=false;}
        public bool Feed(int edges,bool foreground){
            if(!foreground){Clear();return false;}
            bool trigger=right&&!left&&(edges&LeftDown)!=0&&(edges&RightUp)==0;
            if((edges&RightDown)!=0)right=true;
            if((edges&RightUp)!=0)right=false;
            if((edges&LeftDown)!=0)left=true;
            if((edges&LeftUp)!=0)left=false;
            return trigger;
        }
        public bool Poll(bool r,bool l){
            return Feed((r==right?0:r?RightDown:RightUp)|(l==left?0:l?LeftDown:LeftUp),true);
        }
        [StructLayout(LayoutKind.Sequential)]
        struct Device { public ushort Page,Usage;public uint Flags;public IntPtr Window; }
        [StructLayout(LayoutKind.Explicit,Size=48)]
        struct Mouse {
            [FieldOffset(0)] public uint Type;
            [FieldOffset(28)] public ushort Edges; // RAWINPUTHEADER (24 on x64) + RAWMOUSE.usButtonFlags
        }
        [DllImport("user32.dll",SetLastError=true)]
        static extern bool RegisterRawInputDevices(ref Device d,uint count,uint size);
        [DllImport("user32.dll")]
        static extern uint GetRawInputData(IntPtr id,uint command,out Mouse mouse,ref uint bytes,uint header);
        public static bool Register(IntPtr handle){
#if APP_TESTS
            return true; // tests inject synthetic button edges, never register a real device
#else
            var dev=new Device{Page=1,Usage=2,Flags=handle==IntPtr.Zero?1u:0x100u,Window=handle};
            return RegisterRawInputDevices(ref dev,1,(uint)Marshal.SizeOf(typeof(Device)));
#endif
        }
        public static int Read(IntPtr input){
            Mouse data;uint n=48;
            return GetRawInputData(input,0x10000003,out data,ref n,24)==48&&data.Type==0?data.Edges&15:0;
        }
    }
    internal partial class Shell {
        readonly AimClick aimClick=new AimClick();
        bool mouseListening,rawMouse;
        IntPtr aimWindow;
        void ResetAim(IntPtr window){
            aimClick.Clear();aimWindow=window;
        }
        void ConfigureMouse(){
            bool need=reporting&&style.AimFire&&!ending;
            if(need==mouseListening)return;
            ResetAim(IntPtr.Zero);mouseListening=need;
            if(need)rawMouse=AimClick.Register(Handle);
            else if(rawMouse){AimClick.Register(IntPtr.Zero);rawMouse=false;}
        }
        void MouseButtonsChanged(int edges){
            if(!reporting||!style.AimFire||edges==0||ending)return;
            IntPtr window=TargetInFront();
            if(window!=aimWindow)ResetAim(window);
            if(aimClick.Feed(edges,window!=IntPtr.Zero))Trigger(false);
        }
        protected override void WndProc(ref Message m){
#if !APP_TESTS
            if(m.Msg==0xff&&rawMouse&&mouseListening){
                int edges=AimClick.Read(m.LParam);
                if(edges!=0)MouseButtonsChanged(edges);
            }
#endif
            base.WndProc(ref m);
        }
    }
}
