using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;

namespace Squad {
    internal sealed class VoiceOptions {
        public string[] Words;
        public string Lines,Device;
        public int Strictness;
        public bool Verify,Enroll,Calibrating;
        public static string[] Split(string raw){
            if(raw==null||raw.Length>80)throw new InvalidOperationException("口令总长度最多 80 字。");
            var words=raw.Split(new[]{',','，','、',';','；'},StringSplitOptions.RemoveEmptyEntries)
                .Select(v=>v.Trim()).Where(v=>v.Length>0).Distinct().ToArray();
            if(words.Length<1||words.Length>8||words.Any(x=>x.Length<2||x.Length>20))
                throw new InvalidOperationException("请填 1 至 8 个中文口令，每个 2 至 20 字，建议用四字短语。");
            return words;
        }
        public static VoiceOptions Read(Dictionary<string,object> msg,string key,bool calibrate){
            int level=msg.Num("strictness",25);
            if(level<10||level>55||level%5!=0)throw new InvalidOperationException("请核对语音识别门槛。");
            string[] words=Split(msg.Str("words"));
            var o=new VoiceOptions{Words=words,Strictness=level,Device=key,Calibrating=calibrate,
                Verify=!calibrate&&msg.Flag("verifySpeaker"),Enroll=calibrate&&msg.Flag("enroll")};
            o.Lines=Pronunciations.For(calibrate?words.Take(1):words);
            return o;
        }
    }
    internal static class Pronunciations {
        static readonly Lazy<Dictionary<char,string[]>> dict=new Lazy<Dictionary<char,string[]>>(()=>{
            var table=new Dictionary<char,string[]>();
            using(var reader=new StringReader(Data.Resource("mandarin"))){
                string line;
                while((line=reader.ReadLine())!=null)if(line.Length>2&&line[1]=='=')table[line[0]]=line.Substring(2).Split('|');
            }
            return table;
        });
        public static string For(IEnumerable<string> words){
            var unique=new HashSet<string>();
            var lines=new List<string>();
            // Competing phrases let the decoder prefer ordinary calls over a short
            // command. Only explicitly configured words may trigger a screenshot.
            var spoken=words.ToArray();
            var extra=new List<string>();
            // A negative instruction contains the exact keyword too. Let the same
            // streaming decoder compete on the longer phrase for every user word.
            foreach(string word in spoken){
                foreach(string prefix in new[]{"别","不要","不用","不需要","不许","禁止","取消","不能","没说","别再","不要再","停止","不必"})
                    extra.Add(prefix+word);
            }
            if(spoken.Contains("报点"))extra.AddRange(new[]{"怎么报点","早点","标点","慢点","跑快点"});
            if(spoken.Contains("看这里"))extra.AddRange(new[]{"我在这里","在这里","看那里","看着你"});
            if(spoken.Contains("红框标记"))extra.AddRange(new[]{"红框标志","红框标识","红色标记"});
            if(spoken.Contains("打红框"))extra.Add("打红光");
            foreach(var word in spoken.Concat(extra)){
                var variants=new List<string>{""};
                foreach(char ch in word){
                    string[] choices;
                    if(!dict.Value.TryGetValue(ch,out choices))throw new InvalidOperationException("口令请使用常用汉字，无法识别「"+ch+"」。");
                    // Retain common alternate readings without creating a combinatorial grammar.
                    bool multi="框重行乐调转落长角空藏着处".Contains(ch)&&choices.Length>1&&variants.Count<4;
                    int n=variants.Count;
                    for(int i=0;i<n;i++){
                        string prefix=variants[i];
                        if(multi)variants.Add(prefix+choices[1]+" ");
                        variants[i]=prefix+choices[0]+" ";
                    }
                }
                foreach(string pronunciation in variants)if(unique.Add(pronunciation))lines.Add(pronunciation+"@"+word);
            }
            return String.Join("\n",lines)+"\n";
        }
    }
    // Keep one prepared keyword decoder for the saved choice. No audio stream, VAD,
    // screen source, speaker template or microphone is created during preparation.
    internal static class PreparedWords {
        static readonly object gate=new object();
        static int generation;
        static string desired="";
        static WordSpotter idle;
        static string Key(VoiceOptions opt){return opt.Strictness+"\n"+opt.Lines;}
        internal static void Prepare(object prefs,bool active){
            int call=System.Threading.Interlocked.Increment(ref generation);
            System.Threading.Tasks.Task.Run(()=>{
                try{
                    var data=prefs==null?null:Data.Parse(Data.Json(prefs));
                    var opt=data!=null&&data.Flag("voiceStart")?VoiceOptions.Read(data,data.Str("deviceKey"),false):null;
                    string name=opt==null?"":Key(opt);
                    lock(gate){
                        if(call!=generation)return;
                        if(desired!=name){
                            desired=name;
                            if(idle!=null){idle.Dispose();idle=null;}
                        }
                        if(opt==null||active||idle!=null)return;
                        string path=VoiceAssets.Ready(false);
                        idle=new WordSpotter(path,opt.Lines,opt.Strictness);
                    }
                }catch{/* The next explicit start retries and surfaces any error. */}
            });
        }
        internal static WordSpotter Acquire(string folder,VoiceOptions opt){
            if(!opt.Calibrating){
                lock(gate){
                    if(idle!=null&&Key(opt)==desired){
                        var prepared=idle;idle=null;return prepared;
                    }
                }
            }
            return new WordSpotter(folder,opt.Lines,opt.Calibrating?10:opt.Strictness);
        }
        internal static void Release(WordSpotter voice,VoiceOptions opt){
            voice.Reset();
            if(!opt.Calibrating){
                lock(gate){
                    if(idle==null&&Key(opt)==desired){idle=voice;return;}
                }
            }
            voice.Dispose();
        }
    }

    internal sealed class WordSpotter:IDisposable {
        IntPtr decoder,stream;
        public int FirstTokenMs{get;private set;}
        public WordSpotter(string dir,string commands,int level){
            decoder=VoiceNative.CreateKws(Path.Combine(dir,"encoder.onnx"),Path.Combine(dir,"decoder.onnx"),
                Path.Combine(dir,"joiner.onnx"),Path.Combine(dir,"tokens.txt"),commands,level/100f);
        }
        public void Reset(){
            if(stream!=IntPtr.Zero)VoiceNative.SherpaOnnxDestroyOnlineStream(stream);
            stream=IntPtr.Zero;
        }
        public string Accept(float[] x,int n,bool end=false){
            FirstTokenMs=-1;
            if(stream==IntPtr.Zero)stream=VoiceNative.Check(VoiceNative.SherpaOnnxCreateKeywordStream(decoder));
            if(n>0)VoiceNative.SherpaOnnxOnlineStreamAcceptWaveform(stream,16000,x,n);
            if(end)VoiceNative.SherpaOnnxOnlineStreamInputFinished(stream);
            while(VoiceNative.SherpaOnnxIsKeywordStreamReady(decoder,stream)!=0){
                VoiceNative.SherpaOnnxDecodeKeywordStream(decoder,stream);
                int offset;
                var result=VoiceNative.Read(decoder,stream,out offset);
                if(!String.IsNullOrEmpty(result)){FirstTokenMs=offset;return result;}
            }
            return "";
        }
        public void Dispose(){
            Reset();
            if(decoder!=IntPtr.Zero)VoiceNative.SherpaOnnxDestroyKeywordSpotter(decoder);
            decoder=IntPtr.Zero;
        }
    }

    // Optional text-independent local speaker similarity. This is a noise/other-talker
    // filter, not an authentication mechanism. Never persist the microphone waveform.
    internal sealed class SpeakerFilter:IDisposable {
        IntPtr extractor;
        internal readonly int Dimension;
        public SpeakerFilter(string dir){
            extractor=VoiceNative.CreateSpeaker(Path.Combine(dir,"speaker.onnx"));
            Dimension=VoiceNative.SherpaOnnxSpeakerEmbeddingExtractorDim(extractor);
            if(Dimension<32||Dimension>1024){Dispose();throw new InvalidDataException("声纹模型尺寸异常。");}
        }
        public float[] Extract(float[] data,int count){
            if(count<4800||count>data.Length)return null;
            var stream=VoiceNative.Check(VoiceNative.SherpaOnnxSpeakerEmbeddingExtractorCreateStream(extractor));
            try{
                VoiceNative.SherpaOnnxOnlineStreamAcceptWaveform(stream,16000,data,count);
                VoiceNative.SherpaOnnxOnlineStreamInputFinished(stream);
                if(VoiceNative.SherpaOnnxSpeakerEmbeddingExtractorIsReady(extractor,stream)==0)return null;
                IntPtr ptr=VoiceNative.SherpaOnnxSpeakerEmbeddingExtractorComputeEmbedding(extractor,stream);
                if(ptr==IntPtr.Zero)return null;
                try{
                    var vector=new float[Dimension];Marshal.Copy(ptr,vector,0,Dimension);
                    return Normalize(vector);
                }finally{VoiceNative.SherpaOnnxSpeakerEmbeddingExtractorDestroyEmbedding(ptr);}
            }finally{VoiceNative.SherpaOnnxDestroyOnlineStream(stream);}
        }
        public static float[] Normalize(float[] v){
            double sum=0;foreach(float x in v)sum+=x*x;
            if(!(sum>1e-10)||Double.IsInfinity(sum))return null;
            var scale=(float)(1/Math.Sqrt(sum));for(int i=0;i<v.Length;i++)v[i]*=scale;
            return v;
        }
        public static float Similarity(float[] a,float[] b){
            if(a==null||b==null||a.Length!=b.Length)return -1;
            float sum=0;for(int j=0;j<a.Length;j++)sum+=a[j]*b[j];return sum;
        }
        public void Dispose(){
            if(extractor!=IntPtr.Zero)VoiceNative.SherpaOnnxDestroySpeakerEmbeddingExtractor(extractor);
            extractor=IntPtr.Zero;
        }
    }
    internal static class LocalVoiceProfile {
        static readonly string Folder=Path.GetDirectoryName(Preferences.Location);
        internal static readonly string FileName=Path.Combine(Folder,"speaker-v1.dat");
        static readonly byte[] Context=Encoding.UTF8.GetBytes("TACLINK/campplus/1");
        public static void Save(string mic,float[] vector){
            if(vector==null||vector.Length<32||vector.Length>1024||mic.Length!=64)throw new InvalidDataException("声纹数据不完整。");
            Directory.CreateDirectory(Folder);
            if((File.GetAttributes(Folder)&FileAttributes.ReparsePoint)!=0)throw new IOException("不能保存到链接目录。");
            string tmp=Path.Combine(Folder,Guid.NewGuid().ToString("N")+".tmp");
            byte[] clear=new byte[64+vector.Length*4];
            try{
                Encoding.ASCII.GetBytes(mic).CopyTo(clear,0);Buffer.BlockCopy(vector,0,clear,64,vector.Length*4);
                File.WriteAllBytes(tmp,ProtectedData.Protect(clear,Context,DataProtectionScope.CurrentUser));
                if(File.Exists(FileName))File.Replace(tmp,FileName,null);else File.Move(tmp,FileName);
            }finally{Array.Clear(clear,0,clear.Length);if(File.Exists(tmp))File.Delete(tmp);}
        }
        public static float[] Load(string key){
            byte[] clear=null;
            try{
                if(key==null||key.Length!=64||!File.Exists(FileName)||new FileInfo(FileName).Length>8192||
                    (File.GetAttributes(FileName)&FileAttributes.ReparsePoint)!=0)return null;
                clear=ProtectedData.Unprotect(File.ReadAllBytes(FileName),Context,DataProtectionScope.CurrentUser);
                if(clear.Length<192||clear.Length>4160||clear.Length%4!=0||Encoding.ASCII.GetString(clear,0,64)!=key)return null;
                var v=new float[(clear.Length-64)/4];Buffer.BlockCopy(clear,64,v,0,clear.Length-64);
                return SpeakerFilter.Normalize(v);
            }catch{return null;}
            finally{if(clear!=null)Array.Clear(clear,0,clear.Length);}
        }
        public static void Forget(){if(File.Exists(FileName))File.Delete(FileName);}
    }
}
