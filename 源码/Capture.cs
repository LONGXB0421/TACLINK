using System;
using System.IO;
using System.Diagnostics;
using System.Threading;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Squad {
    internal interface IShotKey{
        bool Ready(out string why);
        bool Press();
    }
    internal sealed class GameKey:IShotKey{
#if APP_TESTS
        internal static IShotKey FixtureKey {get;set;}
#endif
        readonly ushort virtualKey;
        public GameKey(int fn){
            if(fn<1||fn>12)throw new ArgumentOutOfRangeException("fn");
            virtualKey=(ushort)(0x70+fn-1);
        }
        [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
        [DllImport("user32.dll")]static extern short GetAsyncKeyState(int code);
        [DllImport("user32.dll")]static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll",SetLastError=true)]static extern uint SendInput(uint count,INPUT[] list,int size);
        // x64 INPUT is 40 bytes. Use one ordinary keyboard down/up pair, without hooks.
        [StructLayout(LayoutKind.Explicit,Size=40)]struct INPUT{
            [FieldOffset(0)]public uint type;
            [FieldOffset(8)]public ushort vk;
            [FieldOffset(12)]public uint flags;
        }
        public bool Ready(out string why){
#if APP_TESTS
            var fake=FixtureKey;if(fake!=null)return fake.Ready(out why);
#endif
            why="等待塔科夫处于前台";
            try{
                IntPtr handle=GetForegroundWindow();uint pid;
                if(handle==IntPtr.Zero||IsIconic(handle)||GetWindowThreadProcessId(handle,out pid)==0)return false;
                if(!WindowIdentity.IsGame(pid))return false;
                foreach(int k in new int[]{0x10,0x11,0x12,0x5b,0x5c,virtualKey}){
                    if((GetAsyncKeyState(k)&0x8000)!=0){why="按键占用，等松开后继续";return false;}
                }
                uint after;
                return GetForegroundWindow()==handle&&GetWindowThreadProcessId(handle,out after)!=0&&after==pid;
            }catch{return false;}
        }
        public bool Press(){
#if APP_TESTS
            var fake=FixtureKey;return fake!=null&&fake.Press();
#else
            string reason;
            if(IntPtr.Size!=8||!Ready(out reason))return false;
            INPUT[] pair={new INPUT{type=1,vk=virtualKey},new INPUT{type=1,vk=virtualKey,flags=2}};
            return SendInput(2,pair,Marshal.SizeOf(typeof(INPUT)))==2;
#endif
        }
    }

    internal sealed class Acquisition:IDisposable{
        readonly string root;
        readonly object sync=new object();
        readonly HashSet<string> known=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly FileSystemWatcher watch;
        readonly ManualResetEvent signal=new ManualResetEvent(false);
        readonly IShotKey key;
        readonly Func<bool> live;
        volatile bool failed;
        bool armed;
        DateTime utc;
        int hits;
        string leaf;
        public Acquisition(string directory,IShotKey trigger,Func<bool> isActive){
            root=Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar);
            if(!FileMark.PlainDirectory(root))throw new InvalidOperationException("请选择本机普通截图目录，不能选择磁盘根目录或链接目录");
            key=trigger;live=isActive;
            watch=new FileSystemWatcher(root,"*.png"){IncludeSubdirectories=false,NotifyFilter=NotifyFilters.FileName,InternalBufferSize=16384};
            watch.Created+=(s,e)=>Notice(e.Name,false);
            watch.Renamed+=(s,e)=>Notice(e.Name,true);
            watch.Error+=(s,e)=>{lock(sync){failed=true;if(armed)signal.Set();}};
            try{
                watch.EnableRaisingEvents=true;
                foreach(var path in Directory.EnumerateFiles(root,"*.png",SearchOption.TopDirectoryOnly)){
                    lock(sync)known.Add(Path.GetFileName(path));
                }
            }catch{watch.Dispose();throw;}
        }
        void Notice(string name,bool moved){
            lock(sync){
                bool fresh=known.Add(name);
                if(!armed)return;
                if(!fresh||moved){hits=2;signal.Set();return;}
                if(++hits==1)leaf=name;
                signal.Set();
            }
        }
        bool Stable(){lock(sync)return armed&&hits==1&&!failed&&live();}
        public sealed class Result{
            public bool Accepted,Cleaned,Skipped;
            public string Text;
            public int Size;
            public Result(string text){Text=text;}
        }
        public Result Once(int map,bool direction,Func<Fix,int,bool> offer){
            string why;
            if(!live())return new Result("已停止"){Skipped=true};
            if(failed||!FileMark.PlainDirectory(root))return new Result("监听目录不可用，未触发截图");
            if(!key.Ready(out why))return new Result(why){Skipped=true};
            var sw=Stopwatch.StartNew();
            try{
                lock(sync){
                    signal.Reset();hits=0;leaf=null;utc=DateTime.UtcNow;armed=true;
                    if(!live()||!key.Press()){armed=false;return new Result("本轮未能触发专用截图键");}
                }
                while(!signal.WaitOne(40)&&sw.ElapsedMilliseconds<2400&&live()){}
                if(!live())return new Result("已停止，保留文件"){Skipped=true};
                string found;
                lock(sync){
                    if(failed)return new Result("目录事件中断，保留文件");
                    if(hits==0)return new Result("没有收到新截图，请检查目录及游戏截图键");
                    if(hits!=1)return new Result("检测到多个文件或重命名，全部保留");
                    found=leaf;
                }
                Fix point;
                if(!Fix.Parse(found,out point))return new Result("文件名不符合定位格式，已保留");
                var delta=utc.ToLocalTime()-point.LocalMinute;
                if(delta.TotalSeconds < -2 || delta.TotalSeconds>62)return new Result("文件名时间与本轮不符，已保留");
                if(!Data.Fits(map,point.X,point.Z))return new Result("坐标超出所选地图范围，已保留");
                string readyReason;
                FileMark mark=null;long lastChange=0;
                while(Stable()&&sw.ElapsedMilliseconds<3500){
                    var now=FileMark.TryGet(root,found,utc);
                    if(now==null||!now.Same(mark)){mark=now;lastChange=sw.ElapsedMilliseconds;}
                    if(mark!=null&&sw.ElapsedMilliseconds-lastChange>=150)break;
                    Thread.Sleep(32);
                }
                if(!Stable()||mark==null||sw.ElapsedMilliseconds-lastChange<150||!key.Ready(out readyReason))
                    return new Result("未能确认文件归属或写入完成，已保留");
                if(!offer(point,(int)sw.ElapsedMilliseconds))return new Result("位置未获房间确认，保留截图");
                int size=direction&&point.Yaw.HasValue?16:14;
                // Remaining quiet period separates a potential simultaneous manual shot.
                while(Stable()&&sw.ElapsedMilliseconds<1100)Thread.Sleep(35);
                if(!Stable()||!key.Ready(out readyReason)||!Recoverable.Recycle(root,mark,utc,Stable))
                    return new Result("位置已确认，归属不明或无法回收，原图保留"){Accepted=true,Size=size};
                return new Result("位置已确认，定位图已移入回收站"){Accepted=true,Cleaned=true,Size=size};
            }finally{lock(sync)armed=false;}
        }
        public void Dispose(){lock(sync)armed=false;watch.EnableRaisingEvents=false;watch.Dispose();signal.Dispose();}
    }

    internal sealed class UploadSession{
        readonly object timing=new object();
        readonly Stopwatch timer=Stopwatch.StartNew();
        volatile bool cancelled;
        bool busy,early;
        long lastSample=-2000;
        int watch;
        readonly bool acceptsRefresh,onDemand;
        readonly Action<object> publish;
        readonly Peer client;
        readonly int map,round,interval;
        readonly string directory;
        readonly bool withHeading;
        readonly IShotKey key;
        readonly Func<bool> active;
        public UploadSession(Peer peer,string dir,int seconds,bool heading,IShotKey trigger,Action<object> report,Func<bool> current,bool acceptRefresh=false,bool demand=false){
            if(seconds<2||seconds>120)throw new InvalidDataException("上传间隔为 2 至 120 秒");
            client=peer;directory=dir;interval=seconds;withHeading=heading;
            key=trigger;map=peer.Map;round=peer.Epoch;active=current;publish=report;acceptsRefresh=acceptRefresh;onDemand=demand;
        }
        public bool Current(){return !cancelled&&active()&&client.Enabled&&client.Map==map&&client.Epoch==round;}
        public void Begin(){
            if(Current()&&acceptsRefresh)watch=client.WatchRefresh(()=>{Refresh();},map,round);
            var t=new Thread(Work){IsBackground=true,Name="独立定位计时"};t.SetApartmentState(ApartmentState.STA);t.Start();
        }
        public void Cancel(){
            lock(timing){cancelled=true;early=false;Monitor.PulseAll(timing);}
            client.UnwatchRefresh(watch);
        }
        // The owner of this timer alone touches the screenshot key and the file watcher.
        // A hint can bring one tick forward. It never queues a second shot during acquisition.
        public string Refresh(){
            string why;
            if(!Current())return "本机未上传";
            if(!key.Ready(out why))return why;
            lock(timing){
                if(!Current())return "本机未上传";
                if(early||busy)return "本机正在采样";
                if(timer.ElapsedMilliseconds-lastSample<2000)return "已合并本机近期采样";
                early=true;Monitor.Pulse(timing);
                return "已请求本机采样";
            }
        }
        bool Next(long due,out bool requested){
            lock(timing){
                requested=false;
                while(Current()){
                    long left=due-timer.ElapsedMilliseconds;
                    if(left<=0||early){
                        requested=early&&left>0;early=false;busy=true;
                        return true;
                    }
                    Monitor.Wait(timing,onDemand?Timeout.Infinite:(int)Math.Min(120000,left));
                }
                return false;
            }
        }
        void Work(){
            string end="上传已停止";
            try{
                using(var collector=new Acquisition(directory,key,Current)){
                    int errors=0,ok=0,cleaned=0;
                    string last=null;
                    long due=onDemand?long.MaxValue:0;bool requested;
                    while(Next(due,out requested)){
                        long started=timer.ElapsedMilliseconds;
                        var r=collector.Once(map,withHeading,(p,age)=>client.Offer(p,map,round,age,withHeading,Current));
                        if(!Current())break;
                        if(r.Accepted)ok++;
                        if(r.Cleaned)cleaned++;
                        if(!r.Skipped)errors=r.Cleaned?0:errors+1;
                        if(!r.Skipped||last!=r.Text)
                            publish(new{kind="timer",running=true,info=r.Text,sent=ok,cleaned=cleaned,bytes=r.Size});
                        last=r.Text;
                        if(errors>=3){end="连续 3 次未能安全完成，已暂停。"+r.Text;break;}
                        lock(timing){
                            busy=false;
                            if(!r.Skipped){
                                lastSample=started;
                                if(!onDemand)due=Math.Max(started+interval*1000L,timer.ElapsedMilliseconds+250);
                            }else if(!requested)due=timer.ElapsedMilliseconds+500;
                        }
                    }
                }
            }catch(Exception){end="目录、文件或房间不可用，已暂停，未做补删";}
            finally{
                Cancel();
                if(active())publish(new{kind="timer",running=false,info=end});
            }
        }
    }
}
