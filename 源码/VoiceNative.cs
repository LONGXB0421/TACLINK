using System;
using System.Text;
using System.Runtime.InteropServices;
using System.IO;
using System.Linq;

namespace Squad {
    // C API 1.12.40, x64. All incoming paths, keyword data and names must be UTF-8,
    // regardless of the machine's ANSI code page.
    internal static class VoiceNative {
        const string Native="sherpa-onnx-c-api.dll";
        [StructLayout(LayoutKind.Sequential)]
        internal struct Model {
            public IntPtr Encoder,Decoder,Joiner,ParaEncoder,ParaDecoder,ZipCtc,Tokens;
            public int Threads;
            public IntPtr Provider;
            public int Debug;
            public IntPtr ModelType,ModelingUnit,Bpe,TokenBuffer;
            public int TokenBytes;
            public IntPtr Nemo,Tone;
        }
        [StructLayout(LayoutKind.Sequential)]
        internal struct Spotter {
            public int Rate,Features;
            public Model Model;
            public int Paths,Blanks;
            public float Bonus,Threshold;
            public IntPtr File,Buffer;
            public int Size;
        }
        [StructLayout(LayoutKind.Sequential)]
        internal struct Detector {
            public IntPtr Model;
            public float Threshold,Silence,Speech;
            public int Window;
            public float MaxSpeech;
        }
        [StructLayout(LayoutKind.Sequential)]
        internal struct Activity {
            public Detector Silero;
            public int Rate,Threads;
            public IntPtr Provider;
            public int Debug;
            public Detector Ten;
        }
        [StructLayout(LayoutKind.Sequential)]
        internal struct Speaker {
            public IntPtr Model;
            public int Threads,Debug;
            public IntPtr Provider;
        }
        internal sealed class Utf8:IDisposable {
            readonly System.Collections.Generic.List<IntPtr> strings=new System.Collections.Generic.List<IntPtr>();
            public IntPtr Add(string s){
                var b=Encoding.UTF8.GetBytes(s+"\0");
                var p=Marshal.AllocHGlobal(b.Length);strings.Add(p);
                Marshal.Copy(b,0,p,b.Length);return p;
            }
            public void Dispose(){foreach(var p in strings)Marshal.FreeHGlobal(p);strings.Clear();}
        }
        [DllImport(Native)] internal static extern IntPtr SherpaOnnxCreateKeywordSpotter(ref Spotter c);
        [DllImport(Native)] internal static extern void SherpaOnnxDestroyKeywordSpotter(IntPtr p);
        [DllImport(Native)] internal static extern IntPtr SherpaOnnxCreateKeywordStream(IntPtr p);
        [DllImport(Native)] internal static extern void SherpaOnnxDestroyOnlineStream(IntPtr p);
        [DllImport(Native)] internal static extern int SherpaOnnxIsKeywordStreamReady(IntPtr p,IntPtr stream);
        [DllImport(Native)] internal static extern void SherpaOnnxDecodeKeywordStream(IntPtr p,IntPtr stream);
        [DllImport(Native)] internal static extern void SherpaOnnxResetKeywordStream(IntPtr p,IntPtr stream);
        [DllImport(Native)] internal static extern void SherpaOnnxOnlineStreamAcceptWaveform(IntPtr stream,int rate,[In] float[] samples,int n);
        [DllImport(Native)] internal static extern void SherpaOnnxOnlineStreamInputFinished(IntPtr stream);
        [DllImport(Native)] internal static extern IntPtr SherpaOnnxGetKeywordResult(IntPtr p,IntPtr stream);
        [DllImport(Native)] internal static extern void SherpaOnnxDestroyKeywordResult(IntPtr p);
        [DllImport(Native)] internal static extern IntPtr SherpaOnnxCreateVoiceActivityDetector(ref Activity c,float seconds);
        [DllImport(Native)] internal static extern void SherpaOnnxDestroyVoiceActivityDetector(IntPtr p);
        [DllImport(Native)] internal static extern void SherpaOnnxVoiceActivityDetectorAcceptWaveform(IntPtr p,[In] float[] samples,int n);
        [DllImport(Native)] internal static extern int SherpaOnnxVoiceActivityDetectorDetected(IntPtr p);
        [DllImport(Native)] internal static extern int SherpaOnnxVoiceActivityDetectorEmpty(IntPtr p);
        [DllImport(Native)] internal static extern void SherpaOnnxVoiceActivityDetectorPop(IntPtr p);
        [DllImport(Native)] internal static extern void SherpaOnnxVoiceActivityDetectorReset(IntPtr p);
        [DllImport(Native)] internal static extern IntPtr SherpaOnnxCreateSpeakerEmbeddingExtractor(ref Speaker c);
        [DllImport(Native)] internal static extern void SherpaOnnxDestroySpeakerEmbeddingExtractor(IntPtr p);
        [DllImport(Native)] internal static extern int SherpaOnnxSpeakerEmbeddingExtractorDim(IntPtr p);
        [DllImport(Native)] internal static extern IntPtr SherpaOnnxSpeakerEmbeddingExtractorCreateStream(IntPtr p);
        [DllImport(Native)] internal static extern int SherpaOnnxSpeakerEmbeddingExtractorIsReady(IntPtr p,IntPtr stream);
        [DllImport(Native)] internal static extern IntPtr SherpaOnnxSpeakerEmbeddingExtractorComputeEmbedding(IntPtr p,IntPtr stream);
        [DllImport(Native)] internal static extern void SherpaOnnxSpeakerEmbeddingExtractorDestroyEmbedding(IntPtr result);

        internal static IntPtr Check(IntPtr p){
            if(p==IntPtr.Zero)throw new InvalidOperationException("本地语音模型无法初始化，请检查文件后重试。");
            return p;
        }
        internal static IntPtr CreateKws(string encoder,string decoder,string joiner,string tokens,string lines,float threshold){
            using(var s=new Utf8()){
                var cfg=new Spotter{Rate=16000,Features=80,Paths=4,Blanks=1,Bonus=1f,Threshold=threshold,
                    Model=new Model{Encoder=s.Add(encoder),Decoder=s.Add(decoder),Joiner=s.Add(joiner),Tokens=s.Add(tokens),
                        Threads=1,Provider=s.Add("cpu")},Buffer=s.Add(lines),Size=Encoding.UTF8.GetByteCount(lines)};
                return Check(SherpaOnnxCreateKeywordSpotter(ref cfg));
            }
        }
        internal static IntPtr CreateVad(string model){
            using(var s=new Utf8()){
                var cfg=new Activity{Rate=16000,Threads=1,Provider=s.Add("cpu"),
                    Silero=new Detector{Model=s.Add(model),Threshold=.4f,Speech=.08f,Silence=.16f,Window=512,MaxSpeech=10f}};
                return Check(SherpaOnnxCreateVoiceActivityDetector(ref cfg,12f));
            }
        }
        internal static IntPtr CreateSpeaker(string model){
            using(var s=new Utf8()){
                var cfg=new Speaker{Model=s.Add(model),Threads=1,Provider=s.Add("cpu")};
                return Check(SherpaOnnxCreateSpeakerEmbeddingExtractor(ref cfg));
            }
        }
        // Matches SherpaOnnxKeywordResult in the pinned 1.12.40 C API. Copy the
        // first and last token offsets before freeing the result. Do not retain native data.
        [StructLayout(LayoutKind.Sequential)]
        struct KeywordResult {
            public IntPtr Keyword,Tokens,TokenArray;
            public int Count;
            public IntPtr Timestamps;
            public float Start;
            public IntPtr Json;
        }
        internal static string Read(IntPtr p,IntPtr stream,out int offsetMs,out int lastMs){
            offsetMs=lastMs=-1;
            IntPtr result=Check(SherpaOnnxGetKeywordResult(p,stream));
            try{
                IntPtr str=Marshal.ReadIntPtr(result);
                if(str==IntPtr.Zero||Marshal.ReadByte(str)==0)return "";
                var hit=(KeywordResult)Marshal.PtrToStructure(result,typeof(KeywordResult));
                if(hit.Count>0&&hit.Count<=128&&hit.Timestamps!=IntPtr.Zero){
                    var offsets=new float[hit.Count];
                    Marshal.Copy(hit.Timestamps,offsets,0,hit.Count);
                    double seconds=hit.Start+offsets[0],last=hit.Start+offsets[hit.Count-1];
                    if(seconds>=0&&seconds<=15)offsetMs=(int)Math.Round(seconds*1000);
                    if(last>=seconds&&last<=15)lastMs=(int)Math.Round(last*1000);
                }
                int n=0;while(n<120&&Marshal.ReadByte(str,n)!=0)n++;
                var bytes=new byte[n];Marshal.Copy(str,bytes,0,n);return Encoding.UTF8.GetString(bytes);
            }finally{SherpaOnnxDestroyKeywordResult(result);}
        }
    }
}
