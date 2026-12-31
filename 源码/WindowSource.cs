using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Windows.Graphics.Capture;

namespace Squad {
    // The UI receives short-lived tokens. No window handle can be supplied by web content.
    internal sealed class WindowChoice{
        delegate bool EnumProc(IntPtr window,IntPtr arg);
        [DllImport("user32.dll")]static extern bool EnumWindows(EnumProc callback,IntPtr arg);
        [DllImport("user32.dll")]static extern bool IsWindow(IntPtr window);
        [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")]static extern bool IsIconic(IntPtr window);
        [DllImport("user32.dll")]static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")]static extern IntPtr GetDesktopWindow();
        [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr window,out uint process);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetWindowText(IntPtr window,StringBuilder text,int count);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetClassName(IntPtr window,StringBuilder text,int count);
        [DllImport("user32.dll",EntryPoint="GetWindowLongPtrW")]static extern IntPtr GetStyle(IntPtr window,int index);
        [DllImport("dwmapi.dll")]static extern int DwmGetWindowAttribute(IntPtr window,int which,out int value,int size);
        static readonly int OwnId=Process.GetCurrentProcess().Id;
        public readonly string Token=Guid.NewGuid().ToString("N");
        public string Caption,App;
        public IntPtr Hwnd;
        uint pid,tid;
        long started;
        string className;
#if APP_TESTS
        internal static readonly HashSet<IntPtr> OwnFixtures=new HashSet<IntPtr>();
#endif
        static bool Cloaked(IntPtr hwnd){
            int flags;return DwmGetWindowAttribute(hwnd,14,out flags,4)==0&&flags!=0;
        }
        public bool Minimized{get{return IsIconic(Hwnd);}}
        static string Label(string raw){
            return new string(raw.Where(c=>!Char.IsControl(c)&&!Char.IsSurrogate(c)).Take(192).ToArray()).Trim();
        }
        static string ClassOf(IntPtr hwnd){
            var name=new StringBuilder(256);GetClassName(hwnd,name,name.Capacity);return name.ToString();
        }
        static WindowChoice Read(IntPtr hwnd){
            try{
                if(hwnd==IntPtr.Zero||hwnd==GetDesktopWindow()||hwnd==GetShellWindow()||!IsWindowVisible(hwnd))return null;
                uint pid,tid=GetWindowThreadProcessId(hwnd,out pid);
                if(tid==0||pid==0)return null;
#if APP_TESTS
                if(pid!=OwnId||!OwnFixtures.Contains(hwnd))return null;
#else
                if(pid==OwnId)return null;
#endif
                if((GetStyle(hwnd,-16).ToInt64()&0x40000000L)!=0||(GetStyle(hwnd,-20).ToInt64()&0x08000000L)!=0||Cloaked(hwnd))return null;
                var name=ClassOf(hwnd);
                if(String.IsNullOrEmpty(name)||new[]{"Progman","WorkerW","Shell_TrayWnd","Shell_SecondaryTrayWnd","Windows.UI.Core.CoreWindow","tooltips_class32","#32768"}.Contains(name))return null;
                var caption=new StringBuilder(260);GetWindowText(hwnd,caption,caption.Capacity);
                var title=Label(caption.ToString());
                if(!IsIconic(hwnd)&&ForegroundGame.Area(hwnd).IsEmpty)return null;
                if(title.Length==0&&(GetStyle(hwnd,-20).ToInt64()&0x80)!=0)return null;
                string application;long created;
                if(!WindowIdentity.Describe(pid,out application,out created))return null;
                application=Label(application);if(application.Length==0)return null;
                return new WindowChoice{Hwnd=hwnd,pid=pid,tid=tid,started=created,
                    className=name,Caption=title.Length>0?title:application,App=application};
            }catch{return null;}
        }
        public static List<WindowChoice> List(){
            var found=new List<WindowChoice>();
            EnumWindows((hwnd,user)=>{
                var item=Read(hwnd);
                if(item!=null)found.Add(item);
                return found.Count<200;
            },IntPtr.Zero);
            return found;
        }
        public bool SameWindow(){
            uint proc;
            return IsWindow(Hwnd)&&GetWindowThreadProcessId(Hwnd,out proc)==tid&&proc==pid;
        }
        public bool Verify(){
            if(!SameWindow()||ClassOf(Hwnd)!=className)return false;
            try{
                return WindowIdentity.StillRunning(pid,started);
            }catch{return false;}
        }
        public bool InFront(){
            return ForegroundGame.Active()==Hwnd&&SameWindow()&&IsWindowVisible(Hwnd)&&!Minimized&&!Cloaked(Hwnd);
        }
    }
    internal sealed class BoundWindow:IDisposable {
        public readonly WindowChoice Choice;
        public readonly GraphicsCaptureItem Item;
        public readonly Action<BoundWindow> OnLost;
        volatile bool closed;
        public BoundWindow(WindowChoice choice,Action<BoundWindow> onLost){
            Choice=choice;OnLost=onLost;
            if(!choice.Verify())throw new InvalidOperationException("原窗口已关闭，请刷新列表后重选");
            // Keep the Windows capture item for exactly this window, without starting a session.
            Item=FrameGrab.Item(choice.Hwnd);
            if(Item==null||!choice.Verify())throw new InvalidOperationException("无法绑定该窗口，请刷新后重选");
            Item.Closed+=Lost;
        }
        void Lost(GraphicsCaptureItem sender,object arg){
            if(closed)return;closed=true;OnLost(this);
        }
        public bool Valid(){return !closed&&Choice.Verify();}
        public bool InFront(){return !closed&&Choice.InFront();}
        public void Dispose(){
            closed=true;
            // The capture item is created and accessed in the worker MTA only.
            Task.Run(()=>{try{Item.Closed-=Lost;}catch{}});
        }
    }
    internal partial class Shell {
        readonly Dictionary<string,WindowChoice> offered=new Dictionary<string,WindowChoice>();
        readonly System.Windows.Forms.Timer watchTarget=new System.Windows.Forms.Timer{Interval=700};
        volatile BoundWindow target;
        volatile bool generalMode,localTrial;
        volatile int sourceVersion;
        long listAt;
        Size previousSize,lastGameSize;
        void InitializeTargets(){
            watchTarget.Tick+=(s,e)=>{
                var t=target;if(t==null||ending)return;
                if(!t.Valid()){TargetLost(t);return;}
                if(!t.Choice.Minimized){
                    Size size=ForegroundGame.Area(t.Choice.Hwnd).Size;
                    if(!size.IsEmpty&&size!=previousSize)DescribeTarget("",true);
                }
            };
            FormClosed+=(s,e)=>{
                watchTarget.Dispose();
                if(target!=null)target.Dispose();
                target=null;offered.Clear();
            };
        }
        IntPtr TargetInFront(){
#if APP_TESTS
            if(!generalMode&&WindowChoice.OwnFixtures.Contains(ForegroundGame.Active()))return ForegroundGame.Active();
#endif
            if(!generalMode)return ForegroundGame.Window();
            var t=target;
            return t!=null&&t.InFront()?t.Choice.Hwnd:IntPtr.Zero;
        }
        void TargetLost(BoundWindow old){
            if(ending||target!=old)return;
            SwitchTarget(true,null,"所选窗口已关闭，已停止取图和麦克风。请重新选择窗口。");
        }
        void DescribeTarget(string reason,bool resizeOnly=false){
            var current=target;
            Size size=generalMode?Size.Empty:lastGameSize;
            if(current!=null&&!current.Choice.Minimized)size=ForegroundGame.Area(current.Choice.Hwnd).Size;
            if(!size.IsEmpty||current==null)previousSize=size;
            Publish(new{kind="target",resizeOnly=resizeOnly,general=generalMode,selected=current!=null,
                title=current==null?"":current.Choice.Caption,app=current==null?"":current.Choice.App,
                width=previousSize.Width,height=previousSize.Height,reason=reason});
        }
        void PositionPermission(bool value){
            if(value&&generalMode)throw new InvalidOperationException("通用窗口不启用塔科夫定位");
            allow=value;
            if(!allow){if(positionMic)StopListening();StopUploads(false);mapOverlay.Reset();ResetTeamWindow();}
            else if(style.MiniMap)mapOverlay.WarmChart();
            PollMode();
            if(link!=null)link.SetEnabled(allow);
            Publish(new{kind="enabled",value=allow});
        }
        void SwitchTarget(bool general,BoundWindow next,string reason){
            if(localTrial)SetReports(false);
            StopListening();
            sourceVersion++;
            var old=target;target=null;
            if(old!=null)old.Dispose();
            if(general&&(allow||uploader!=null))PositionPermission(false);
            generalMode=general;target=next;previousSize=Size.Empty;
            offered.Clear();HideAll();checkedWindow=IntPtr.Zero;checkedAt=-1000;
            // Keep the same history selection in the native viewer and settings panel.
            boardHidden=true;refresh=true;
            watchTarget.Enabled=next!=null;
            PollMode();DescribeTarget(reason);
        }
#if APP_TESTS
        internal int simulateNotReady,bindRetries;
#endif
        async Task<BoundWindow> BindSelected(WindowChoice pick){
            // A newly shown window may already pass IsWindow but CreateForWindow
            // can still return E_INVALIDARG. Recheck this exact offer between tries.
            for(int attempt=0;;attempt++){
                if(ending||!generalMode||!offered.ContainsKey(pick.Token))return null;
                if(!pick.Verify())throw new InvalidOperationException("窗口已关闭，请刷新后重选。");
                try{
#if APP_TESTS
                    if(simulateNotReady>0){simulateNotReady--;throw new ArgumentException("fixture");}
#endif
                    return await Task.Run(()=>new BoundWindow(pick,lost=>Post(()=>TargetLost(lost))));
                }catch(ArgumentException){
                    if(attempt>=3)throw;
#if APP_TESTS
                    bindRetries++;
#endif
                }
                await Task.Delay(80<<attempt);
            }
        }
        async void HandleTarget(Dictionary<string,object> msg){
            try{
                string cmd=msg.Str("command");
                if(cmd=="discard"){offered.Clear();return;}
                if(cmd=="mode"){
                    bool general=msg.Flag("general");
                    if(general!=generalMode)SwitchTarget(general,null,"");
                    else DescribeTarget("");
                    return;
                }
                if(!generalMode)throw new InvalidOperationException("请先切换到通用窗口模式");
                if(cmd=="clear"){SwitchTarget(true,null,"已解除绑定");return;}
                if(cmd=="list"){
                    offered.Clear();listAt=liveTime.ElapsedMilliseconds;
                    var choices=WindowChoice.List();
                    foreach(var w in choices)offered.Add(w.Token,w);
                    Publish(new{kind="windows",choices=choices.Select(w=>new{
                        token=w.Token,title=w.Caption,app=w.App,minimized=w.Minimized,
                        current=target!=null&&target.Choice.Hwnd==w.Hwnd
                    }).ToArray()});
                    return;
                }
                if(cmd=="select"){
                    WindowChoice pick;
                    if(liveTime.ElapsedMilliseconds-listAt>180000||!offered.TryGetValue(msg.Str("token"),out pick)||!pick.Verify())
                        throw new InvalidOperationException("窗口列表已过期或目标已关闭，请刷新后重选。");
                    // Bind in the same COM apartment used for all subsequent one-frame grabs.
                    var bound=await BindSelected(pick);
                    if(bound==null)return;
                    if(ending||!generalMode||!offered.ContainsKey(pick.Token)){bound.Dispose();return;}
                    if(!bound.Valid()){bound.Dispose();throw new InvalidOperationException("窗口已关闭，请刷新后重选。");}
                    SwitchTarget(true,bound,"");
                    return;
                }
                throw new InvalidOperationException("未知窗口操作");
            }catch(InvalidOperationException e){Publish(new{kind="targetError",message=e.Message});}
             catch(Exception e){
#if APP_TESTS
                System.IO.File.AppendAllText(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"window-error.txt"),e+Environment.NewLine);
#else
                Debug.WriteLine(e.GetType().Name);
#endif
                Publish(new{kind="targetError",message="系统暂时无法访问该窗口，请恢复窗口后重选。"});
             }
        }
        void Trial(bool enabled){
            if(!enabled){if(localTrial)SetReports(false);return;}
            if(link!=null||joining||reporting)throw new InvalidOperationException("已连接房间，使用对局报点即可。");
            if(!generalMode||target==null||!target.Valid())throw new InvalidOperationException("请选择一个有效的通用窗口。");
            localTrial=true;SetReports(true);
        }
    }
}
