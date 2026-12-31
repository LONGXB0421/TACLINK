using System;
using System.Linq;
using System.Threading.Tasks;
using System.Collections.Generic;

namespace Squad {
    internal partial class Shell {
        readonly Dictionary<string,LocalMic> physicalInputs=new Dictionary<string,LocalMic>();
        int micVersion;
        int voiceLead;
        bool positionMic;
        int utteranceRound;
        UploadSession utteranceUpload;
        IntPtr utteranceTarget;
        // The microphone requires a local click (or the saved choice on report start).
        // Neither bootstrap nor a room/roster or position message calls this routine.
        void ClickReports(Dictionary<string,object> msg,bool trial){
            bool on=msg.Flag("value"),already=reporting;
            if(on&&listener!=null&&listener.Calibrating)throw new InvalidOperationException("请先结束语音校准。");
            if(on&&!already&&positionMic&&msg.Flag("voiceStart"))StopListening();
            if(trial)Trial(on);else SetReports(on);
            if(on&&!already&&reporting)ListMics(msg);
        }
        async void ListMics(Dictionary<string,object> start=null){
            if(ending||listener!=null)return;
            int request=++micVersion,run=reportGeneration,source=sourceVersion;
            bool auto=start!=null&&start.Flag("voiceStart");
            var list=new List<LocalMic>();
            try{list=await Task.Run(()=>MicHardware.Choices());}catch{}
            if(ending||listener!=null||request!=micVersion||run!=reportGeneration||source!=sourceVersion)return;
            physicalInputs.Clear();
            foreach(var m in list)physicalInputs[m.Key]=m;
            Publish(new{kind="micList",auto,choices=physicalInputs.Values.Select(m=>new{key=m.Key,name=m.Name,
                profile=LocalVoiceProfile.Load(m.Key)!=null}).ToArray()});
            if(!auto||!reporting)return;
            string key=start.Str("deviceKey");
            if(!physicalInputs.ContainsKey(key)){
                VoiceFailed("上次保存的麦克风未连接。未启用其他设备，仍可用按键和鼠标报点。");return;
            }
            try{StartVoice(start,key,false);}
            catch(InvalidOperationException ex){VoiceFailed(ex.Message);}
            catch{VoiceFailed("语音无法启动，按键报点仍可使用。");}
        }
        void VoiceFailed(string message){
            Publish(new{kind="micLost",message});
            LiveNotice(message,true);
        }
        void StopListening(){
            micVersion++;
            SpeechTrigger old=listener;listener=null;positionMic=false;utteranceRound=0;utteranceUpload=null;
            utteranceTarget=IntPtr.Zero;voiceLead=0;EndLead();
            if(old!=null)old.Dispose();
            Publish(new{kind="microphone",value=false});
        }
        void SetSpeech(Dictionary<string,object> msg){
            if(!msg.Flag("value")){StopListening();return;}
            if(!msg.Flag("confirmed"))throw new InvalidOperationException("请先确认开启所选麦克风。");
            StartVoice(msg,msg.Str("mic"),msg.Flag("calibrate"));
        }
        bool CanRequestFix(){
            return !ending&&allow&&!generalMode&&!localTrial&&link!=null&&link.Enabled;
        }
        string RefreshPositions(){
            var session=uploader==utteranceUpload?uploader:null;
            string local=session!=null?session.Refresh():"本机仅接收";
            if(!link.SupportsRefresh)return local+" · 旧版房主仅支持定时更新";
            return local+(link.RequestRefresh()?" · 已请求队友刷新":" · 5 秒内重复请求已合并");
        }
        void StartVoice(Dictionary<string,object> msg,string key,bool calibrate){
            if(listener!=null)throw new InvalidOperationException("请先关闭当前麦克风。");
            bool only=!calibrate&&msg.Flag("positionOnly");
            if(only&&!CanRequestFix())throw new InvalidOperationException("请先入房并开启队友位置。");
            if(calibrate&&reporting||!calibrate&&!only&&!reporting)throw new InvalidOperationException(calibrate?"请先停止报点再校准。":"请先开启报点。");
            if(!calibrate&&generalMode&&(target==null||!target.Valid()))throw new InvalidOperationException("尚未绑定窗口，仅接收队友报点。");
            LocalMic picked;
            if(!physicalInputs.TryGetValue(key,out picked))throw new InvalidOperationException("请先选择可用的本机实体麦克风。");
            if(generalMode)msg["syncVoice"]=false;
            var opts=VoiceOptions.Read(msg,key,calibrate);
            int lead=msg.Num("voiceLead",0);
            voiceLead=calibrate||only||lead!=160&&lead!=320?0:lead;
            int request=++micVersion,run=reportGeneration,source=sourceVersion;
            SpeechTrigger mine=null;
            mine=new SpeechTrigger(opts,ev=>Post(()=>{
                if(mine!=listener||request!=micVersion||!only&&run!=reportGeneration||source!=sourceVersion)return;
                if(ev.Kind=="meter"){
                    if(WindowState!=System.Windows.Forms.FormWindowState.Minimized)Publish(new{kind="micLevel",db=ev.Db});
                    return;
                }
                if(calibrate){
                    if(ev.Kind=="step")Publish(new{kind="voiceStep",step=ev.Step,note=ev.Note});
                    else if(ev.Kind=="calibrated"){
                        StopListening();
                        bool profile=false;string note=ev.Note;
                        if(ev.Enrollment!=null){
                            try{LocalVoiceProfile.Save(key,ev.Enrollment);profile=true;note+=" 声纹已加密保存在本机。";}
                            catch{note+=" 声纹未能保存，请检查本机权限。";}
                            finally{Array.Clear(ev.Enrollment,0,ev.Enrollment.Length);}
                        }
                        Publish(new{kind="voiceCalibrated",note,profile,key,level=ev.Errors==0?ev.Level:0});
                    }
                    return;
                }
                if(!mine.Listening||(!only&&!reporting))return;
                if(ev.Kind=="begin"){
                    utteranceTarget=TargetInFront();
                    utteranceRound=CanRequestFix()?link.Epoch:0;
                    utteranceUpload=uploader;
                    if(voiceLead>0&&utteranceTarget!=IntPtr.Zero)StartLead(utteranceTarget,voiceLead);
                    return;
                }
                if(ev.Kind=="end"){utteranceTarget=IntPtr.Zero;utteranceRound=0;utteranceUpload=null;EndLead();return;}
                bool hit=ev.Kind=="hit";
                bool active=utteranceTarget!=IntPtr.Zero&&utteranceTarget==TargetInFront();
                if(ev.Kind=="refresh"){
                    // A dedicated intent must never fall through to Trigger, even while disabled.
                    EndLead();
                    bool available=CanRequestFix()&&utteranceRound==link.Epoch;
                    bool ok=active&&available;
                    string note=!available?"请先入房并开启队友位置":!active?"塔科夫不在前台，未请求刷新":RefreshPositions();
                    Publish(new{kind="voiceResult",position=true,word=ev.Word,note,level=ev.Level,ms=ev.Ms,db=ev.Db,
                        similarity=Math.Round(ev.Similarity,2),hit=ok});
                    return;
                }
                if(only)return;
                string why=ev.Note;
                if(hit&&!active)why="目标窗口不在前台，未截图";
                else if(hit&&!Trigger(true))why="防连发或正在取图，已跳过";
                EndLead();
                Publish(new{kind="voiceResult",word=ev.Word,note=why,level=ev.Level,ms=ev.Ms,db=ev.Db,
                    similarity=Math.Round(ev.Similarity,2),hit=hit&&active&&why==ev.Note});
            }));
            listener=mine;positionMic=only;
            Publish(new{kind="micStarting",calibrate,key,positionOnly=only});
            try{
                mine.Begin(picked,()=>Post(()=>{
                    if(listener==mine&&mine.Listening)Publish(new{kind="microphone",value=true,calibrate,key,positionOnly=only});
                }),message=>Post(()=>{
                    if(listener!=mine)return;
                    StopListening();VoiceFailed(message);
                }));
            }catch{StopListening();throw new InvalidOperationException("麦克风启动失败，请刷新后重试。");}
        }
    }
}
