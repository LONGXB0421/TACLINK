using System;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace Squad {
    internal sealed class SpeechTrigger:IDisposable {
        readonly VoiceOptions options;
        readonly Action<VoiceEvent> receive;
        readonly PcmInput pipe=new PcmInput();
        volatile bool stopped,ready,finishing;
        int failed,begun;
        public bool Listening{get{return !stopped&&ready&&failed==0&&!pipe.Ended;}}
        public bool Calibrating{get{return options.Calibrating;}}
        public string DeviceKey{get{return options.Device;}}
        public SpeechTrigger(VoiceOptions config,Action<VoiceEvent> receive){
            options=config;this.receive=receive;
        }
        void Fail(Action<string> lost,string message){
            if(stopped||finishing||Interlocked.Exchange(ref failed,1)!=0)return;
            pipe.End();lost(message);
        }
        void ProcessEvent(VoiceEvent ev){
            if(stopped||failed!=0)return;
            // The five calibration utterances are enough. Release the mic before analysis.
            if(ev.Kind=="step"&&ev.Step==5){finishing=true;pipe.End();}
            receive(ev);
        }
        public void Begin(LocalMic mic,Action onReady,Action<string> lost){
            if(mic==null||mic.Key!=options.Device||Interlocked.Exchange(ref begun,1)!=0)
                throw new InvalidOperationException("请重新选择本机实体麦克风。");
            var process=new Thread(()=>{
                try{
                    if(stopped)return;
                    using(var engine=new VoiceEngine(options,ProcessEvent)){
                        if(stopped)return;
                        var recorder=new Thread(()=>{
                            try{
                                if(stopped)return;
                                MicHardware.Run(mic,pipe,()=>{
                                    if(stopped||pipe.Ended)return;
                                    ready=true;onReady();
                                });
                                if(!stopped&&!finishing)Fail(lost,"麦克风已断开，未切换设备。请重新连接后刷新。");
                            }catch(UnauthorizedAccessException){Fail(lost,"请在 Windows 设置中允许桌面应用使用麦克风。");}
                             catch{Fail(lost,"此麦克风不可用，请检查连接或权限。按键与鼠标仍可报点。");}
                        }){IsBackground=true,Name="TACLINK 麦克风"};
                        recorder.SetApartmentState(ApartmentState.STA);recorder.Start();
                        var timer=Stopwatch.StartNew();
                        var bytes=new byte[1024];var samples=new float[512];
                        try{
                            while(!stopped&&!pipe.Ended&&pipe.Read(bytes,0,bytes.Length)==bytes.Length){
                                if(stopped||pipe.Ended)break;
                                if(Calibrating&&timer.ElapsedMilliseconds>=60000){Fail(lost,"校准已超时，麦克风已关闭。");break;}
                                for(int i=0;i<512;i++)samples[i]=BitConverter.ToInt16(bytes,i*2)/32768f;
                                engine.Accept(samples);
                                if(engine.Complete)break;
                            }
                        }finally{
                            pipe.End();Array.Clear(bytes,0,bytes.Length);Array.Clear(samples,0,samples.Length);
                        }
                    }
                }catch(Exception ex){
#if APP_TESTS
                    Console.WriteLine("Speech engine: "+ex);
#endif
                    finishing=false;
                    Fail(lost,ex is InvalidOperationException?ex.Message:"语音组件无法启动，请检查本机缓存和权限。按键报点可继续使用。");
                }
            }){IsBackground=true,Name="TACLINK 离线中文识别"};
            process.Start();
        }
        public void Dispose(){
            stopped=true;pipe.End();
        }
    }
}
