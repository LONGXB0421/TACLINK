using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;

namespace Squad {
    internal sealed class VoiceEvent {
        public string Kind,Word="",Note="";
        public int Db=-90,Ms,Step,Level,Errors;
        public float Similarity=-2;
        public float[] Enrollment;
        public VoiceEvent(string kind){Kind=kind;}
    }

    // Each session owns its decoder and its audio. At most 320 ms of pre-roll and
    // a single bounded utterance are kept for matching. No continuous ASR transcript.
    internal sealed class VoiceEngine:IDisposable {
        const int Block=512, Lead=Block*10, Rate=16000, Max=Rate*8;
        readonly float[] pre=new float[Lead],utterance=new float[Max+Lead+Block],tail=new float[4096];
        readonly VoiceOptions options;
        readonly string folder;
        readonly Action<VoiceEvent> send;
        WordSpotter kws;
        SpeakerFilter speaker;
        float[] expected;
        IntPtr vad;
        bool speaking,handled,overlong;
        int refreshAt,voiceEnd;
        int cursor,count,leadSize,active,blocks;
        float lastIn,lastOut,noise=.0007f,peak;
        readonly List<float[]> examples=new List<float[]>();
        public bool Complete{get;private set;}
        public VoiceEngine(VoiceOptions options,Action<VoiceEvent> events){
            this.options=options;send=events;
            folder=VoiceAssets.Ready(options.Verify||options.Enroll);
            try{
                if(options.Verify||options.Enroll)speaker=new SpeakerFilter(folder);
                if(options.Verify){
                    expected=LocalVoiceProfile.Load(options.Device);
                    if(expected==null||expected.Length!=speaker.Dimension)throw new InvalidOperationException("当前麦克风缺少可用声纹，请重新校准或关闭声纹过滤。");
                }
                vad=VoiceNative.CreateVad(Path.Combine(folder,"vad.onnx"));
                kws=PreparedWords.Acquire(folder,options);
            }catch{Dispose();throw;}
        }
        static int Db(float rms){return Math.Max(-90,(int)Math.Round(20*Math.Log10(Math.Max(0.00003,rms))));}
        public void Accept(float[] data){
            if(Complete||data.Length!=Block)return;
            // 75 Hz high-pass removes DC and low-frequency rumble. Soft attenuation is
            // restricted to quiet frames near the noise estimate, never cut speech.
            double power=0;
            for(int i=0;i<Block;i++){
                float input=data[i],v=input-lastIn+.971f*lastOut;
                lastIn=input;lastOut=v;data[i]=v;power+=v*v;
            }
            float rms=(float)Math.Sqrt(power/Block);
            if(!speaking)noise=Math.Max(.00018f,Math.Min(.008f,noise*.984f+.016f*Math.Min(noise*2f,rms)));
            if(rms<noise*1.6f){
                float gain=.32f+.68f*rms/(noise*1.6f);
                for(int i=0;i<Block;i++)data[i]*=gain;
            }
            VoiceNative.SherpaOnnxVoiceActivityDetectorAcceptWaveform(vad,data,Block);
            bool talk=VoiceNative.SherpaOnnxVoiceActivityDetectorDetected(vad)!=0;
            while(VoiceNative.SherpaOnnxVoiceActivityDetectorEmpty(vad)==0)VoiceNative.SherpaOnnxVoiceActivityDetectorPop(vad);
            if(++blocks%6==0)send(new VoiceEvent("meter"){Db=Db(rms)});
            if(!speaking&&talk){
                speaking=true;handled=false;overlong=false;peak=0;active=0;refreshAt=voiceEnd=0;
                count=leadSize;
                if(leadSize==Lead){
                    Array.Copy(pre,cursor,utterance,0,Lead-cursor);
                    if(cursor>0)Array.Copy(pre,0,utterance,Lead-cursor,cursor);
                }else Array.Copy(pre,0,utterance,0,count);
                send(new VoiceEvent("begin"));
                if(!options.Calibrating&&count>0)kws.Accept(utterance,count);
            }
            if(speaking){
                active++;peak=Math.Max(peak,rms);
                if(count+Block<=utterance.Length){Array.Copy(data,0,utterance,count,Block);count+=Block;}
                else overlong=true;
                if(options.RefreshWord.Length!=0&&rms>Math.Max(noise*2f,peak*.065f))voiceEnd=count/16;
                if(!handled&&!options.Calibrating&&!overlong&&refreshAt==0){
                    string phrase=kws.Accept(data,Block);
                    if(!talk&&phrase.Length==0)phrase=kws.Accept(tail,tail.Length,true);
                    if(phrase.Length>0){
                        // Coordinates wait for the end of the utterance. A trailing
                        // question or continued speech is not a request to the team.
                        if(phrase==options.RefreshWord)refreshAt=active;
                        else if(options.Words.Contains(phrase))Decide(phrase);
                        else{handled=true;send(Info("miss","","易混淆语句已过滤"));}
                    }
                }
                // VAD may stay active in steady background noise long after the
                // keyword has ended. An aligned last syllable and eight quiet
                // 32 ms blocks suffice. Speaker verification still uses the full clip.
                if(!handled&&refreshAt>0&&!overlong&&expected==null&&ClearEnding())
                    Decide(options.RefreshWord);
                if(!talk){
                    if(options.Calibrating)Example();
                    else if(!handled&&refreshAt>0&&!overlong){
                        // Keep up to three 32-ms frames for the last vowel, not an extra syllable.
                        if(ClearEnding()||kws.LastTokenMs>=0&&voiceEnd-kws.LastTokenMs<=96&&active-refreshAt<=6)
                            Decide(options.RefreshWord);
                        else send(Info("miss","","位置口令后还有人声，请单独说出口令"));
                    }
                    else if(!handled)send(Info("miss","",overlong?"连续说话过长":"未匹配口令"));
                    send(new VoiceEvent("end"));
                    speaking=false;kws.Reset();
                    Array.Clear(utterance,0,count);count=0;
                }
            }
            Array.Copy(data,0,pre,cursor,Block);cursor=(cursor+Block)%Lead;leadSize=Math.Min(leadSize+Block,Lead);
            Array.Clear(data,0,data.Length);
        }
        bool ClearEnding(){
            int last=kws.LastTokenMs;
            return last>=0&&voiceEnd>0&&voiceEnd>=last-160&&voiceEnd<=last+32&&
                count/16-Math.Max(voiceEnd,last)>=256;
        }
        VoiceEvent Info(string kind,string word,string note){
            return new VoiceEvent(kind){Word=word,Note=note,Db=Db(peak),Ms=active*32,Level=options.Strictness};
        }
        // A command starts near speech onset. Allow the 320 ms pre-roll and
        // three 40 ms decoder frames for alignment without waiting for silence.
        static bool AtStart(WordSpotter spotter){
            return spotter.FirstTokenMs>=0&&spotter.FirstTokenMs<=Lead*1000/Rate+120;
        }
        void Decide(string phrase){
            handled=true;
            if(!AtStart(kws)){
                send(Info("miss",phrase,"句中提及口令，请单独说出口令"));return;
            }
            if(active*32>Math.Max(1250,phrase.Length*470+350)){
                send(Info("miss",phrase,"口令前有连续谈话"));return;
            }
            float score=-2;
            if(expected!=null){
                var actual=speaker.Extract(utterance,count);
                score=SpeakerFilter.Similarity(expected,actual);
                if(actual!=null)Array.Clear(actual,0,actual.Length);
                if(score<.42f){
                    var rejected=Info("miss",phrase,"声纹相似度偏低");rejected.Similarity=score;send(rejected);return;
                }
            }
            var result=Info(phrase==options.RefreshWord?"refresh":"hit",phrase,"口令命中");result.Similarity=score;send(result);
        }
        void Example(){
            if(active<5||active>126||overlong){
                send(new VoiceEvent("step"){Step=examples.Count,Note="请单独说一句，控制在 4 秒内。"});return;
            }
            var data=new float[count+tail.Length];Array.Copy(utterance,data,count);
            if(examples.Count<3&&(kws.Accept(data,data.Length,true)!=options.Words[0]||!AtStart(kws))){
                Array.Clear(data,0,data.Length);
                send(new VoiceEvent("step"){Step=examples.Count,Note="未听清第一条口令，请再说一次。"});return;
            }
            examples.Add(data);
            send(new VoiceEvent("step"){Step=examples.Count});
            if(examples.Count==5)FinishCalibration();
        }
        int Probe(int level){
            int negative=0;
            using(var probe=new WordSpotter(folder,options.Lines,level)){
                for(int n=0;n<examples.Count;n++){
                    var data=examples[n];
                    bool found=probe.Accept(data,data.Length,true)==options.Words[0]&&AtStart(probe);
                    probe.Reset();
                    if(n<3&&!found)return -1;
                    if(n>=3&&found)negative++;
                }
            }
            return negative;
        }
        void FinishCalibration(){
            Complete=true;
            // Probe the same decoder on all five samples. Leave one step of margin
            // for quieter speech only if the two negative examples still pass.
            int best=0,misses=2;
            int lo=2,hi=11;
            while(lo<=hi){
                int mid=(lo+hi)/2,level=mid*5;
                int errors=Probe(level);
                if(errors>=0){misses=errors;best=level;lo=mid+1;}else hi=mid-1;
            }
            if(misses==0&&best>10&&Probe(best-5)==0)best-=5;
            var done=new VoiceEvent("calibrated"){Level=best,Errors=misses,Step=5};
            if(best==0||misses!=0)done.Note="口令与日常对话难以区分，建议换一个四字口令重试。";
            else{
                done.Note="3 次口令均命中，2 句普通对话均未触发。";
                if(options.Enroll){
                    float[] sum=new float[speaker.Dimension];bool ok=true;
                    for(int i=0;i<3;i++){
                        var v=speaker.Extract(examples[i],examples[i].Length-tail.Length);
                        if(v==null||i>0&&SpeakerFilter.Similarity(SpeakerFilter.Normalize((float[])sum.Clone()),v)<.34f){ok=false;break;}
                        for(int j=0;j<sum.Length;j++)sum[j]+=v[j];
                        Array.Clear(v,0,v.Length);
                    }
                    if(ok)done.Enrollment=SpeakerFilter.Normalize(sum);
                    else done.Note+=" 声音差异较大，本次未登记声纹。";
                }
            }
            send(done);
        }
        public void Dispose(){
            if(kws!=null){PreparedWords.Release(kws,options);kws=null;}
            if(speaker!=null)speaker.Dispose();
            if(vad!=IntPtr.Zero){VoiceNative.SherpaOnnxDestroyVoiceActivityDetector(vad);vad=IntPtr.Zero;}
            if(expected!=null)Array.Clear(expected,0,expected.Length);
            Array.Clear(pre,0,pre.Length);Array.Clear(utterance,0,utterance.Length);
            foreach(var x in examples)Array.Clear(x,0,x.Length);
            examples.Clear();
        }
    }
}
