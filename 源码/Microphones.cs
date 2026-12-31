using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

// Only physical recording endpoints are offered. No default device or loopback capture.
namespace Squad {
    internal sealed class LocalMic {
        // Re-enumeration and restarts preserve the same capture endpoint. Neither
        // its Windows address nor the human-readable name goes into preferences.
        public string Key{
            get{
                using(var hash=System.Security.Cryptography.SHA256.Create()){
                    var raw=Encoding.UTF8.GetBytes("TACLINK/recording/1\0"+Form+"\0"+Parent+"\0"+Id);
                    return BitConverter.ToString(hash.ComputeHash(raw)).Replace("-","").ToLowerInvariant();
                }
            }
        }
        public string Id,Name,Parent;
        public uint Form;
        internal bool Matches(LocalMic other){
            return other!=null&&Id==other.Id&&Parent==other.Parent&&Form==other.Form&&Name==other.Name;
        }
    }
    internal static class MicHardware {
        [ComImport,Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]class Enumerator{}
        [ComImport,Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Devices{void EnumAudioEndpoints(int flow,uint state,out Collection values);}
        [ComImport,Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Collection{void GetCount(out uint count);void Item(uint index,out Device value);}
        [ComImport,Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Device{
            void Activate(ref Guid id,uint context,IntPtr arg,[MarshalAs(UnmanagedType.IUnknown)]out object client);
            void OpenPropertyStore(uint mode,out Store properties);
            void GetId([MarshalAs(UnmanagedType.LPWStr)]out string name);
            void GetState(out uint state);
        }
        [StructLayout(LayoutKind.Sequential)]struct PropKey{public Guid format;public uint pid;}
        [StructLayout(LayoutKind.Explicit,Size=24)]struct Prop{
            [FieldOffset(0)]public ushort type;
            [FieldOffset(8)]public IntPtr ptr;
            [FieldOffset(8)]public uint number;
        }
        [ComImport,Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Store{
            void GetCount(out uint count);void GetAt(uint index,out PropKey key);
            void GetValue(ref PropKey key,out Prop prop);
        }
        [DllImport("ole32.dll")]static extern int PropVariantClear(ref Prop prop);
        [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode)]static extern uint CM_Locate_DevNodeW(out uint node,string id,uint flags);
        [DllImport("cfgmgr32.dll")]static extern uint CM_Get_Parent(out uint parent,uint node,uint flags);
        [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode)]static extern uint CM_Get_Device_IDW(uint node,StringBuilder text,uint count,uint flags);
        static void Release(object value){if(value!=null&&Marshal.IsComObject(value))Marshal.ReleaseComObject(value);}
        static string ReadString(Store store,string guid,uint index){
            var key=new PropKey{format=new Guid(guid),pid=index};Prop p;
            store.GetValue(ref key,out p);
            try{return p.type==31&&p.ptr!=IntPtr.Zero?Marshal.PtrToStringUni(p.ptr):"";}
            finally{PropVariantClear(ref p);}
        }
        static string ParentOf(string id){
            uint node,parent;
            if(string.IsNullOrEmpty(id)||CM_Locate_DevNodeW(out node,id,0)!=0||CM_Get_Parent(out parent,node,0)!=0)return "";
            var b=new StringBuilder(640);return CM_Get_Device_IDW(parent,b,640,0)==0?b.ToString():"";
        }
        static readonly string[] PhysicalBuses={"HDAUDIO","INTELAUDIO","USB","ACPI","BTHHFENUM","BTHHFP","BTHENUM","BTHLEDEVICE","BTHLE","BTHAUDIO","SOUNDWIRE","PCI","HID","I2S","INTELDMIC","HDAUDIOFUNC"};
        static readonly string[] RejectedNames={"stereomix","whatyouhear","whatuhear","waveout","monitorof","loopback","virtual","voicemeeter","vbcable","cableoutput","cableinput","todesk","remoteaudio","soundmapper","soundflower","obsaudio","blackhole","steelseriessonar","立体声混音","混音","虚拟","内录","回放","回环","回录","系统声音","音频线","线路输入","远程音频","声音映射"};
        internal static bool Allowed(bool input,uint form,string name,string parent){
            if(!input||(form!=4&&form!=5)||string.IsNullOrWhiteSpace(name)||string.IsNullOrWhiteSpace(parent))return false;
            if(!PhysicalBuses.Contains(parent.Split('\\')[0],StringComparer.OrdinalIgnoreCase)||parent.IndexOf('\\')<0)return false;
            var key=new string(name.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
            return !RejectedNames.Any(v=>key.Contains(v));
        }
        static LocalMic Inspect(Device device){
            Store properties=null;uint state;device.GetState(out state);
            if(state!=1)return null;
            string id;device.GetId(out id);
            try{
                device.OpenPropertyStore(0,out properties);
                var name=ReadString(properties,"A45C254E-DF1C-4EFD-8020-67D146A850E0",14);
                var k=new PropKey{format=new Guid("1DA5D803-D492-4EDD-8C23-E0C0FFEE7F0E"),pid=0};
                Prop prop;properties.GetValue(ref k,out prop);
                uint form;
                try{form=prop.type==19?prop.number:0;}finally{PropVariantClear(ref prop);}
                string instance="";
                try{instance=ReadString(properties,"78C34FC8-104A-4ACA-9EA4-524D52996E57",256);}catch(COMException){}
                string parent=ParentOf(instance);
                if(parent.Length==0)parent=ParentOf(@"SWD\MMDEVAPI\"+id);
                return new LocalMic{Id=id,Name=name,Form=form,Parent=parent};
            }finally{Release(properties);}
        }
        static void Walk(Func<LocalMic,Device,bool> see){
            Devices devs=null;Collection list=null;
            try{
                devs=(Devices)new Enumerator();
                // EDataFlow.eCapture, DEVICE_STATE_ACTIVE. No render or disabled devices.
                devs.EnumAudioEndpoints(1,1,out list);uint n;list.GetCount(out n);
                for(uint i=0;i<Math.Min(n,128u);i++){
                    Device device=null;
                    try{
                        LocalMic info;
                        try{list.Item(i,out device);info=Inspect(device);}catch(COMException){continue;}
                        if(info!=null&&see(info,device))return;
                    }finally{Release(device);}
                }
            }finally{Release(list);Release(devs);}
        }
#if APP_TESTS
        internal static List<LocalMic> Fixtures=null;
        internal static Action<LocalMic,PcmInput,Action> TestInput=null;
#endif
        public static List<LocalMic> Choices(){
#if APP_TESTS
            if(Fixtures!=null)return Fixtures.Where(m=>Allowed(true,m.Form,m.Name,m.Parent)).ToList();
#endif
            var result=new List<LocalMic>();
            Walk((m,d)=>{if(Allowed(true,m.Form,m.Name,m.Parent))result.Add(m);return false;});
            return result;
        }
#if APP_TESTS
        internal static int CountActiveInputs(){
            int count=0;Walk((m,d)=>{count++;return false;});return count;
        }
#endif
        [StructLayout(LayoutKind.Sequential,Pack=2)]
        struct Format{public ushort tag,channels;public uint rate,average;public ushort align,bits,extra;}
        [ComImport,Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface AudioClient{
            void Initialize(int mode,uint flags,long duration,long period,ref Format format,IntPtr session);
            void GetBufferSize(out uint frames);void GetStreamLatency(out long latency);void GetCurrentPadding(out uint frames);
            void IsFormatSupported(int mode,IntPtr format,IntPtr other);void GetMixFormat(out IntPtr format);
            void GetDevicePeriod(out long normal,out long min);
            void Start();void Stop();void Reset();void SetEventHandle(IntPtr handle);
            void GetService(ref Guid guid,[MarshalAs(UnmanagedType.IUnknown)]out object service);
        }
        [ComImport,Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Capture{
            void GetBuffer(out IntPtr data,out uint frames,out uint flags,IntPtr devicePosition,IntPtr performancePosition);
            void ReleaseBuffer(uint frames);void GetNextPacketSize(out uint frames);
        }
        // Keep all WASAPI calls on one thread. Re-enumerate and match the exact selected endpoint.
        public static void Run(LocalMic selected,PcmInput stream,Action ready){
#if APP_TESTS
            var fixture=TestInput;
            if(fixture!=null&&Fixtures!=null&&Fixtures.Any(m=>m.Matches(selected))){fixture(selected,stream,ready);return;}
            throw new InvalidOperationException("验证程序不会启动真实麦克风");
#else
            bool found=false;
            Walk((m,d)=>{
                if(!m.Matches(selected)||!Allowed(true,m.Form,m.Name,m.Parent))return false;
                found=true;if(!stream.Ended)Record(d,stream,ready);return true;
            });
            if(!found)throw new InvalidOperationException("麦克风已断开或无法确认来源，请刷新后重选。");
#endif
        }
        static void Record(Device device,PcmInput stream,Action ready){
            object obj=null,source=null;AudioClient client=null;bool started=false;
            try{
                var iid=typeof(AudioClient).GUID;
                device.Activate(ref iid,23,IntPtr.Zero,out obj);
                client=(AudioClient)obj;
                var format=new Format{tag=1,channels=1,rate=16000,average=32000,align=2,bits=16};
                // Shared mode, auto-convert PCM. Never AUDCLNT_STREAMFLAGS_LOOPBACK.
                client.Initialize(0,0x80000000u,500000,0,ref format,IntPtr.Zero);
                iid=typeof(Capture).GUID;client.GetService(ref iid,out source);
                var reader=(Capture)source;
                if(stream.Ended)return;
                client.Start();started=true;ready();
                var elapsed=System.Diagnostics.Stopwatch.StartNew();
                var scratch=new byte[32000];long next=0,last=0;
                while(!stream.Ended){
                    uint n;reader.GetNextPacketSize(out n);
                    if(n==0){Thread.Sleep(5);}
                    else{
                        uint flags;IntPtr ptr;
                        reader.GetBuffer(out ptr,out n,out flags,IntPtr.Zero,IntPtr.Zero);
                        try{
                            if(n>16000)throw new IOException();
                            int size=(int)n*2;
                            if((flags&2)!=0)Array.Clear(scratch,0,size);
                            else if(size>0)Marshal.Copy(ptr,scratch,0,size);
                            if(size>0){stream.Push(scratch,size);last=elapsed.ElapsedMilliseconds;}
                        }finally{reader.ReleaseBuffer(n);}
                    }
                    if(elapsed.ElapsedMilliseconds>next){
                        uint state;device.GetState(out state);
                        if(state!=1||elapsed.ElapsedMilliseconds-last>3000)throw new IOException("麦克风无响应");
                        next=elapsed.ElapsedMilliseconds+400;
                    }
                }
                Array.Clear(scratch,0,scratch.Length);
            }finally{
                if(started)try{client.Stop();}catch{}
                Release(source);Release(obj);
            }
        }
    }

    // Half a second of local PCM at most. End() drops queued samples and wakes the recognizer.
    internal sealed class PcmInput:Stream{
        readonly object gate=new object();
        readonly byte[] buffer=new byte[16000];
        int start,used;
        long read;
        volatile bool ended;
        public bool Ended{get{return ended;}}
        public void End(){
            lock(gate){ended=true;start=used=0;Array.Clear(buffer,0,buffer.Length);Monitor.PulseAll(gate);}
        }
        public void Push(byte[] bytes,int count){
            lock(gate){
                if(ended||count<=0)return;
                int n=Math.Min(count,buffer.Length),drop=Math.Max(0,used+n-buffer.Length);
                start=(start+drop)%buffer.Length;used-=drop;
                int tail=(start+used)%buffer.Length,part=Math.Min(n,buffer.Length-tail);
                Buffer.BlockCopy(bytes,count-n,buffer,tail,part);
                if(part<n)Buffer.BlockCopy(bytes,count-n+part,buffer,0,n-part);
                used+=n;Monitor.PulseAll(gate);
            }
        }
        public override int Read(byte[] b,int offset,int count){
            // The voice detector works on fixed blocks. End() always takes precedence.
            int total=0;
            while(total<count&&!ended){
                int n=ReadSome(b,offset+total,count-total);
                if(n==0)break;
                total+=n;
            }
            return total;
        }
        int ReadSome(byte[] b,int offset,int count){
            if(count==0)return 0;
            lock(gate){
                while(used==0&&!ended)Monitor.Wait(gate);
                if(ended)return 0;
                int n=Math.Min(used,count),part=Math.Min(n,buffer.Length-start);
                Buffer.BlockCopy(buffer,start,b,offset,part);
                if(part<n)Buffer.BlockCopy(buffer,0,b,offset+part,n-part);
                start=(start+n)%buffer.Length;used-=n;read+=n;return n;
            }
        }
        public override bool CanRead{get{return true;}}
        public override bool CanWrite{get{return false;}}
        public override bool CanSeek{get{return true;}}
        public override long Length{get{return long.MaxValue;}}
        public override long Position{get{lock(gate)return read;}set{throw new NotSupportedException();}}
        // SAPI queries the current cursor before it reads. There is no rewind buffer.
        public override long Seek(long offset,SeekOrigin origin){
            lock(gate){
                if(origin==SeekOrigin.Current&&offset==0||origin==SeekOrigin.Begin&&offset==read)return read;
                if(origin==SeekOrigin.End&&offset==0)return Length;
            }
            throw new NotSupportedException();
        }
        public override void SetLength(long value){throw new NotSupportedException();}
        public override void Write(byte[] bytes,int offset,int count){throw new NotSupportedException();}
        public override void Flush(){}
        protected override void Dispose(bool disposing){End();base.Dispose(disposing);}
    }
}
