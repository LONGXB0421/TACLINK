using System;
using System.IO;
using System.Text;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
namespace Squad {
    // Store only display, keyboard and non-activating options from the local settings page.
    internal static class Preferences {
        static readonly string Folder=
#if APP_TESTS
            Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"PrefCheck-"+Process.GetCurrentProcess().Id);
#else
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SquadCallouts");
#endif
        public static string Location{get{return Path.Combine(Folder,"preferences.json");}}
        // A successful room handshake may remember only the locally typed name, without
        // committing other unsaved options, an invitation, or any host-supplied member name.
        internal static string NicknameFile{get{return Path.Combine(Folder,"nickname.txt");}}
        public static string Nickname(){
            try{
                var file=new FileInfo(NicknameFile);
                if(!file.Exists||file.Length>64||(file.Attributes&FileAttributes.ReparsePoint)!=0||
                    (File.GetAttributes(Folder)&FileAttributes.ReparsePoint)!=0)return "";
                return Data.Limit(File.ReadAllText(file.FullName,new UTF8Encoding(false,true)),10);
            }catch{return "";}
        }
        public static bool Remember(string value){
            try{
                string name=value==""?"":Data.Limit(value,10);
                if(name!=""&&name==Nickname())return true;
                Directory.CreateDirectory(Folder);
                if((File.GetAttributes(Folder)&FileAttributes.ReparsePoint)!=0)return false;
                if(File.Exists(NicknameFile)&&(File.GetAttributes(NicknameFile)&FileAttributes.ReparsePoint)!=0)return false;
                if(name=="")File.Delete(NicknameFile);
                else WriteSetting(NicknameFile,name);
                return true;
            }catch{return false;}
        }
        static void WriteSetting(string path,string text){
            string temp=Path.Combine(Folder,Guid.NewGuid().ToString("N")+".tmp");
            try{
                File.WriteAllText(temp,text,new UTF8Encoding(false,true));
                if(File.Exists(path))File.Replace(temp,path,null);
                else File.Move(temp,path);
            }finally{if(File.Exists(temp))File.Delete(temp);}
        }
        static object Filter(Dictionary<string,object> obj){
            var v=OverlaySettings.Read(obj);
            int gap=obj.Num("interval"),key=obj.Num("key"),level=obj.Num("strictness",25);
            int lead=obj.Num("voiceLead",0);
            string device=obj.Str("deviceKey");
            if((device.Length!=0&&(device.Length!=64||device.Any(c=>!(c>='0'&&c<='9'||c>='a'&&c<='f'))))||
                lead!=0&&lead!=160&&lead!=320||level<10||level>55||level%5!=0)
                throw new InvalidOperationException("语音设置无效，请重新选择麦克风和口令门槛。");
            object raw;
            string words=obj.Str("words");
            bool syncVoice=!obj.ContainsKey("syncVoice")||obj.Flag("syncVoice");
            string syncWord=VoiceOptions.LocationCommand(obj,syncVoice);
            if(!obj.ContainsKey("strictness")&&words=="报点，看这里")words="红框标记";
            // Avoid loading the pronunciation dictionary at normal cold startup. During a
            // legacy upgrade never silently reassign the user's existing image command.
            if(syncVoice&&!obj.ContainsKey("syncWord")&&words!="红框标记"){
                try{Pronunciations.Separate(VoiceOptions.Split(words),syncWord);}
                catch(InvalidOperationException){syncVoice=false;}
            }
            if(!obj.TryGetValue("keys",out raw)||words.Length>80||gap<2||gap>120||key<1||key>12||
                !new[]{"br","bl","tr","tl","free"}.Contains(v.Corner)||!new[]{"always","peek","off"}.Contains(v.Stamp))
                throw new InvalidOperationException("请检查按键、上传间隔和语音设置");
            var input=raw as Dictionary<string,object>;
            var keys=new Dictionary<string,string>();
            foreach(var name in v.Codes.Keys.Concat(new[]{"speak","incoming"})){
                string code=input.Str(name);
                if(code.Length<1||code.Length>12||keys.Values.Contains(code))throw new InvalidOperationException("请检查有无重复按键");
                keys.Add(name,code);
            }
            if(keys.Values.Contains("F"+key))throw new InvalidOperationException("报点和定位不能用同一个按键");
            return new{opacity=v.Opacity,size=v.Size,frame=v.Frame,duration=v.Duration,stamp=v.Stamp,corner=v.Corner,offsetX=v.OffsetX,offsetY=v.OffsetY,minimap=v.MiniMap,interval=gap,key=key,
                teamHold=v.TeamHold,teamNear=v.TeamNear,teamSize=v.TeamSize,teamOpacity=v.TeamOpacity,teamCorner=v.TeamCorner,teamX=v.TeamX,teamY=v.TeamY,
                syncWord=syncWord,syncVoice=syncVoice,onDemand=obj.Flag("onDemand"),acceptRefresh=!obj.ContainsKey("acceptRefresh")||obj.Flag("acceptRefresh"),
                strictness=level,words=words,keys=keys,deviceKey=device,aimFire=v.AimFire,voiceLead=lead,detail=v.Detail,
                voiceStart=obj.Flag("voiceStart")&&device.Length==64,verifySpeaker=obj.Flag("verifySpeaker")&&device.Length==64};
        }
        public static object Load(){
            try{
                if(!File.Exists(Location)||new FileInfo(Location).Length>4096)return null;
                return Filter(Data.Parse(File.ReadAllText(Location,Encoding.UTF8)));
            }catch{return null;}
        }
        public static void DisableSpeakerCheck(){
            var saved=Load();if(saved==null)return;
            var input=Data.Parse(Data.Json(saved));
            if(!input.Flag("verifySpeaker"))return;
            input["verifySpeaker"]=false;
            // Never enable a microphone by removing its verification requirement.
            input["voiceStart"]=false;
            Save(input);
        }
        public static void Save(Dictionary<string,object> input){
            if(input.Flag("voiceStart")){
                if(input.Str("deviceKey").Length!=64)throw new InvalidOperationException("请先选择实体麦克风，再保存语音报点。");
                VoiceOptions.Read(input,input.Str("deviceKey"),false);
            }
            var value=Filter(input);
            if(!input.Flag("voiceStart")&&input.Flag("syncVoice")){
                string reports=input.Str("words");
                Pronunciations.Separate(String.IsNullOrWhiteSpace(reports)?new string[0]:VoiceOptions.Split(reports),
                    VoiceOptions.LocationCommand(input));
            }
            Directory.CreateDirectory(Folder);
            if((File.GetAttributes(Folder)&FileAttributes.ReparsePoint)!=0)throw new InvalidOperationException("无法使用链接目录保存设置");
            WriteSetting(Location,Data.Json(value));
        }
    }
}
