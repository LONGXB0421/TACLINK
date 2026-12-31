using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Speech.AudioFormat;
using System.Speech.Synthesis;
namespace Squad{
 internal static class MicTest{
    static void Check(bool ok,string what){
        if(!ok)throw new Exception(what);Console.WriteLine("PASS "+what);
    }
    [STAThread] static void Main(){
        Console.OutputEncoding=Encoding.UTF8;
        Check(MicHardware.Allowed(true,4,"麦克风阵列",@"INTELAUDIO\TEST"),"识别内置麦克风");
        Check(MicHardware.Allowed(true,5,"Headset",@"BTHHFENUM\TEST"),"识别耳机录音端点");
        Check(MicHardware.Allowed(true,4,"USB Microphone",@"USB\TEST"),"识别 USB 麦克风");
        Check(!MicHardware.Allowed(false,5,"Headset",@"BTHHFENUM\TEST"),"拒绝同名播放端点");
        foreach(string v in new[]{"Stereo Mix","立体声混音","Loopback","VoiceMeeter","Virtual Audio","ToDesk 麦克风","What U Hear","CABLE Output","远程音频"})
            Check(!MicHardware.Allowed(true,4,v,@"HDAUDIO\TEST"),"拒绝混音或虚拟输入 "+v);
        Check(!MicHardware.Allowed(true,2,"Line In",@"USB\TEST"),"拒绝声卡线路输入");
        Check(!MicHardware.Allowed(true,4,"Microphone",@"ROOT\MEDIA"),"拒绝未经硬件确认的虚拟端点");
        var a=new LocalMic{Id="one",Parent="USB",Form=4,Name="mic"};
        var b=new LocalMic{Id="other",Parent="USB",Form=4,Name="mic"};
        Check(!a.Matches(b),"同名设备不得代替所选麦克风");
        var devices=MicHardware.Choices();
        Console.WriteLine("Recording endpoints "+MicHardware.CountActiveInputs()+", eligible "+devices.Count);
        Check(devices.All(v=>MicHardware.Allowed(true,v.Form,v.Name,v.Parent)),"系统端点列表只保留合格输入，不开麦");
        using(var pipe=new PcmInput()){
            byte[] bytes=Enumerable.Range(0,20000).Select(i=>(byte)i).ToArray();
            pipe.Push(bytes,bytes.Length);byte[] data=new byte[16000];
            Check(pipe.Read(data,0,data.Length)==data.Length&&data.SequenceEqual(bytes.Skip(4000)),"音频缓存有界，丢弃积压的旧样本");
            pipe.End();pipe.Push(bytes,4);
            Check(pipe.Read(data,0,1)==0,"断开后不再读取残留数据");
        }
        Check(a.Key==new LocalMic{Id="one",Parent="USB",Form=4,Name="renamed"}.Key&&a.Key!=b.Key,"相同来源标识稳定，同名设备仍能区分");
        var words=new[]{"慢点","小心点","等等我","跑快点","我在楼上","前面有人","有人吗","他在那边","没看到","看到了","往左边","靠右边","后面","在这里","我在这里","看一下","你看那边","我没子弹","有脚步","别开枪","我去换弹","我来架枪","撤离了","打中了","等一下","这里有人","我倒了","这边安全","好","收到"};
        using(var synth=new SpeechSynthesizer()){
            var installed=synth.GetInstalledVoices().Where(x=>x.Enabled&&x.VoiceInfo.Culture.Name=="zh-CN").ToList();
            if(installed.Count==0){Console.WriteLine("SKIP no zh-CN TTS for test audio");return;}
            synth.SelectVoice((installed.FirstOrDefault(v=>v.VoiceInfo.Name=="Microsoft Huihui Desktop")??installed.First()).VoiceInfo.Name);
            foreach(string phrase in new[]{"报点，看这里","红框标记"}){
                int positives=0,wrong=0;
                var options=Config(a.Key,phrase,false,false);
                var hits=new System.Collections.Generic.List<string>();
                using(var engine=new VoiceEngine(options,ev=>{if(ev.Kind=="hit")hits.Add(ev.Word);})){
                    foreach(int rate in new[]{0,3}){
                        synth.Rate=rate;
                        foreach(string sample in words){
                            hits.Clear();Feed(engine,Speak(synth,sample));wrong+=hits.Count;
                        }
                        foreach(string sample in options.Words){
                            hits.Clear();Feed(engine,Speak(synth,sample));
                            if(hits.Count==1&&hits[0]==sample)positives++;
                        }
                    }
                    Console.WriteLine(phrase+"   chat false "+wrong+"/60   hits "+positives+"/"+(options.Words.Length*2));
                    Check(wrong==0&&positives==options.Words.Length*2,"两种语速中文正反例 "+phrase);
                    synth.Rate=0;
                    foreach(string near in new[]{"别报点","不用报点","红框标志","我在这里"}){
                        hits.Clear();Feed(engine,Speak(synth,near));Check(hits.Count==0,"近音或否定语句过滤 "+near);
                    }
                    hits.Clear();Feed(engine,new byte[64000]);Check(hits.Count==0,"静音不报点");
                    var noise=new byte[32000];new Random(13).NextBytes(noise);Feed(engine,noise);
                    Check(hits.Count==0,"独立白噪声不报点");
                }
            }
            CommandContext(synth,a.Key,false);
            CommandContext(synth,a.Key,true);
            ChatInNoise(synth,a.Key);
            float[] created=null;int best=0;
            using(var engine=new VoiceEngine(Config(a.Key,"红框标记",true,false),ev=>{
                if(ev.Kind=="calibrated"){created=ev.Enrollment;best=ev.Level;}
                if(ev.Kind=="hit")throw new Exception("校准误触发报点");
            })){
                foreach(var s in new[]{"红框标记","红框标记","红框标记","我在这里","后面还有人"})Feed(engine,Speak(synth,s));
                Check(engine.Complete&&best>=10&&best<=55&&created!=null,"三次口令和两句普通说话，得到本机门槛与声纹");
            }
            try{
                LocalVoiceProfile.Save(a.Key,created);
                Check(LocalVoiceProfile.Load(b.Key)==null&&SpeakerFilter.Similarity(created,LocalVoiceProfile.Load(a.Key))>.99,"本机加密特征仅供原设备使用");
                Check(!Encoding.ASCII.GetString(File.ReadAllBytes(LocalVoiceProfile.FileName)).Contains(a.Key),"声纹未以明文保存");
                int matched=0;
                using(var engine=new VoiceEngine(Config(a.Key,"红框标记",false,true),ev=>{if(ev.Kind=="hit")matched++;})){
                    Feed(engine,Speak(synth,"红框标记"));Check(matched==1,"相同合成声线通过口令与声纹检查");
                }
                for(int i=0;i<created.Length;i++)created[i]=-created[i];
                LocalVoiceProfile.Save(a.Key,created);
                using(var engine=new VoiceEngine(Config(a.Key,"红框标记",false,true),ev=>{if(ev.Kind=="hit")matched++;})){
                    Feed(engine,Speak(synth,"红框标记"));Check(matched==1,"不匹配向量被拦截");
                }
            }finally{LocalVoiceProfile.Forget();}
            Check(!File.Exists(LocalVoiceProfile.FileName),"可清除声纹模板");
        }
        bool invalid=false;
        try{Config(a.Key,"one,@#bad",false,false);}catch(InvalidOperationException){invalid=true;}
        Check(invalid,"在调用原生模型之前拦截无效口令");
    }
    static void CommandContext(SpeechSynthesizer synth,string key,bool extra){
        int errors=0,total=0,hits=0,positives=0;
        var prefixes=extra?new[]{"","队长说","我没让你","刚才谁在","现在无需","暂时先不","千万别","我说的是","这次不必","我听到有人喊","不要再",""}:
            new[]{"","别","不要","不用","不需要","不许","先别","暂时不要","禁止","取消","不能","没说","可别","不想","别再","不是","他说","请别","你怎么",""};
        var words=extra?new[]{"标注位置","敌情通报","发张截图","目标确认","紧急标记","看我这边"}:
            new[]{"红框标记","报点，看这里","火力标记","指示目标"};
        var rates=extra?new[]{-2,1,4}:new[]{0,3};
        foreach(string setting in words){
            var detected=new System.Collections.Generic.List<string>();
            var o=Config(key,setting,false,false);
            using(var engine=new VoiceEngine(o,ev=>{if(ev.Kind=="hit")detected.Add(ev.Word);})){
                foreach(string word in o.Words)foreach(int speed in rates){
                    synth.Rate=speed;
                    // Repeat the standalone command after the negatives to detect a
                    // decoder stuck in a previous, intentionally rejected segment.
                    foreach(string prefix in prefixes){
                        detected.Clear();Feed(engine,Speak(synth,prefix+word));
                        if(prefix.Length==0){
                            positives++;
                            if(detected.Count==1&&detected[0]==word)hits++;
                        }else{
                            total++;
                            if(detected.Count!=0){errors++;Console.WriteLine("Unexpected command "+prefix+word+" rate "+speed);}
                        }
                    }
                }
            }
        }
        synth.Rate=0;
        Console.WriteLine("METRIC command_context_false="+errors+"/"+total+" standalone_hits="+hits+"/"+positives);
        Check(errors==0&&total==180,"中文否定、转述和问句中的口令不会误触发"+(extra?"第二组":"第一组")+"合成测试");
        Check(hits==positives&&positives==(extra?36:20),"每组语句前后的独立口令均可触发 "+hits+"/"+positives);
    }
    // Additional utterances held apart from the common-call tests. Fixed noise seed,
    // target SNR relative to full-utterance RMS including the TTS pauses.
    static void ChatInNoise(SpeechSynthesizer synth,string key){
        var calls=new[]{"我去楼梯口","二楼窗户有人","看右边那栋楼","左侧车库","后面是自己人","我在换弹匣","开门的是我","标一下位置","红色仓库","往前走两步","能看到目标吗","红色背包","听到脚步了","有人在楼顶","从后门绕过去"};
        int falseHits=0,matches=0;
        var rng=new Random(309);
        using(var detector=new VoiceEngine(Config(key,"红框标记",false,false),ev=>{
            if(ev.Kind=="hit")matches++;
        })){
            int wanted=0;
            foreach(int speed in new[]{-2,1,4}){
                synth.Rate=speed;
                foreach(string sample in calls.Concat(new[]{"红框标记"})){
                    var pcm=Speak(synth,sample);
                    double sq=0;
                    for(int i=0;i<pcm.Length;i+=2){double x=BitConverter.ToInt16(pcm,i);sq+=x*x;}
                    double amplitude=Math.Sqrt(6*sq/pcm.Length)*Math.Pow(10,-16/20.0);
                    for(int i=0;i<pcm.Length;i+=2){
                        double x=BitConverter.ToInt16(pcm,i)+amplitude*(rng.NextDouble()*2-1);
                        short y=(short)Math.Max(short.MinValue,Math.Min(short.MaxValue,x));
                        pcm[i]=(byte)y;pcm[i+1]=(byte)(y>>8);
                    }
                    matches=0;Feed(detector,pcm);
                    if(sample=="红框标记")wanted+=matches==1?1:0;
                    else falseHits+=matches;
                }
            }
            synth.Rate=0;
            Console.WriteLine("16 dB SNR, 3 TTS rates, chat hits "+falseHits+"/45, keyword hits "+wanted+"/3");
            Check(falseHits==0&&wanted==3,"人工叠加噪声下的独立中文语句和口令");
        }
    }
    static VoiceOptions Config(string id,string words,bool calibrate,bool verify){
        return VoiceOptions.Read(new System.Collections.Generic.Dictionary<string,object>{
            {"words",words},{"strictness",25},{"verifySpeaker",verify},{"enroll",calibrate}},id,calibrate);
    }
    static byte[] Speak(SpeechSynthesizer synth,string line){
        using(var ms=new MemoryStream()){
            synth.SetOutputToAudioStream(ms,new SpeechAudioFormatInfo(16000,AudioBitsPerSample.Sixteen,AudioChannel.Mono));
            synth.Speak(line);synth.SetOutputToNull();return ms.ToArray();
        }
    }
    static void Feed(VoiceEngine engine,byte[] voice){
        float[] x=new float[512];
        for(int i=-10240;i<voice.Length+24576;i+=1024){
            for(int j=0;j<512;j++){
                int p=i+2*j;x[j]=p>=0&&p+1<voice.Length?BitConverter.ToInt16(voice,p)/32768f:0;
            }
            engine.Accept(x);
        }
    }
 }
}
