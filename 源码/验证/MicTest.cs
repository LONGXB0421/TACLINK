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
        int hits=0,stops=0;
        using(var pipe=new PcmInput())
        using(var recog=new SpeechTrigger("报点，看这里",55,()=>Interlocked.Increment(ref hits)))
        using(var target=new MemoryStream())
        using(var speaker=new SpeechSynthesizer()){
            var v=speaker.GetInstalledVoices().FirstOrDefault(m=>m.Enabled&&m.VoiceInfo.Culture.Name=="zh-CN");
            if(v==null){Console.WriteLine("SKIP no local zh-CN TTS");return;}
            speaker.SelectVoice(v.VoiceInfo.Name);
            speaker.SetOutputToAudioStream(target,new SpeechAudioFormatInfo(16000,AudioBitsPerSample.Sixteen,AudioChannel.Mono));
            speaker.Speak("报点");speaker.SetOutputToNull();
            var voice=target.ToArray();
            recog.TestPcm(pipe,reason=>Interlocked.Increment(ref stops));
            var samples=new byte[640];
            for(int i=-6400;i<voice.Length+26000;i+=samples.Length){
                Array.Clear(samples,0,samples.Length);
                if(i>=0&&i<voice.Length)Buffer.BlockCopy(voice,i,samples,0,Math.Min(voice.Length-i,samples.Length));
                pipe.Push(samples,samples.Length);Thread.Sleep(20);
            }
            Check(pipe.Position>=voice.Length&&recog.Listening&&stops==0,"短块输入不会被识别为流结束");
            Check(hits==1,"内存合成口令完整通过 Windows 识别一次，无真实麦克风");
            pipe.End();
            Check(SpinWait.SpinUntil(()=>stops>0,3000)&&stops==1&&!recog.Listening,"设备流结束即停用，未切换到其他麦克风");
        }
    }
 }
}
