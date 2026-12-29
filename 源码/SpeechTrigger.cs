using System;
using System.Speech.Recognition;
using System.Linq;
using System.Threading;
using System.Speech.AudioFormat;

namespace Squad {
    internal sealed class SpeechTrigger:IDisposable {
        readonly SpeechRecognitionEngine recognizer;
        volatile bool stopped;
        PcmInput pcm;
        Thread worker;
        int failed;
        public bool Listening{get{return !stopped&&failed==0&&pcm!=null&&!pcm.Ended;}}
        public SpeechTrigger(string words,int threshold,Action hit){
            var list=words.Split(new[]{',','，','、',';','；'},StringSplitOptions.RemoveEmptyEntries)
                .Select(x=>x.Trim()).Where(x=>x.Length>0&&x.Length<=20).Distinct().Take(8).ToArray();
            if(list.Length==0)throw new InvalidOperationException("请填写至少一个口令，每个不超过 20 字");
            var speech=SpeechRecognitionEngine.InstalledRecognizers().OrderByDescending(v=>v.Culture.Name=="zh-CN").FirstOrDefault(v=>v.Culture.TwoLetterISOLanguageName=="zh");
            if(speech==null)throw new InvalidOperationException("未找到 Windows 中文桌面语音识别器，仍可使用按键");
            recognizer=new SpeechRecognitionEngine(speech);
            try{
                var builder=new GrammarBuilder{Culture=speech.Culture};
                builder.Append(new Choices(list));recognizer.LoadGrammar(new Grammar(builder));
                recognizer.SpeechRecognized+=(s,e)=>{
                    if(!stopped&&failed==0&&(pcm==null||!pcm.Ended)&&e.Result!=null&&e.Result.Confidence*100>=threshold)hit();
                };
            }catch{recognizer.Dispose();throw;}
        }
        void SetPcm(PcmInput input,Action<string> lost){
            pcm=input;
            var format=new SpeechAudioFormatInfo(16000,AudioBitsPerSample.Sixteen,AudioChannel.Mono);
            recognizer.SetInputToAudioStream(pcm,format);
            recognizer.EndSilenceTimeout=TimeSpan.FromMilliseconds(180);
            recognizer.EndSilenceTimeoutAmbiguous=TimeSpan.FromMilliseconds(280);
            recognizer.RecognizeCompleted+=(s,e)=>{
#if APP_TESTS
                if(e.Error!=null)Console.WriteLine("Recognition error "+e.Error);
#endif
                if(!stopped)Fail(lost,"本地识别已停止，请检查麦克风后重新开启。");
            };
            recognizer.RecognizeAsync(RecognizeMode.Multiple);
        }
        void Fail(Action<string> lost,string message){
            if(stopped||Interlocked.Exchange(ref failed,1)!=0)return;
            pcm.End();lost(message);
        }
        public void Begin(LocalMic mic,Action ready,Action<string> lost){
            if(mic==null||pcm!=null)throw new InvalidOperationException("请先选择本机实体麦克风");
            SetPcm(new PcmInput(),lost);
            worker=new Thread(()=>{
                try{
                    MicHardware.Run(mic,pcm,()=>{if(!stopped&&!pcm.Ended)ready();});
                    if(!stopped)Fail(lost,"麦克风已停用。请检查连接后重新选择。");
                }catch(UnauthorizedAccessException){Fail(lost,"无法访问麦克风，请检查 Windows 麦克风权限。");}
                 catch{Fail(lost,"麦克风不可用或已断开，语音已停用。请刷新设备后重新选择。");}
            }){IsBackground=true,Name="已选麦克风输入"};
            worker.SetApartmentState(ApartmentState.STA);worker.Start();
        }
#if APP_TESTS
        internal void TestPcm(PcmInput stream,Action<string> end){SetPcm(stream,end);}
        public bool TestText(string text){return recognizer.EmulateRecognize(text)!=null;}
#endif
        public void Dispose(){
            if(stopped)return;stopped=true;
            if(pcm!=null)pcm.End();
            try{recognizer.RecognizeAsyncCancel();}catch{}
            try{recognizer.Dispose();}catch{}
            if(worker!=null&&worker.IsAlive&&worker!=Thread.CurrentThread)worker.Join(200);
        }
    }
}
