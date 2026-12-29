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
        static object Filter(Dictionary<string,object> obj){
            var v=OverlaySettings.Read(obj);
            int gap=obj.Num("interval"),key=obj.Num("key"),threshold=obj.Num("threshold");
            object raw;
            string words=obj.Str("words");
            if(!obj.TryGetValue("keys",out raw)||words.Length>80||threshold<50||threshold>95||gap<2||gap>120||key<1||key>12||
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
                threshold=threshold,words=words,keys=keys};
        }
        public static object Load(){
            try{
                if(!File.Exists(Location)||new FileInfo(Location).Length>4096)return null;
                return Filter(Data.Parse(File.ReadAllText(Location,Encoding.UTF8)));
            }catch{return null;}
        }
        public static void Save(Dictionary<string,object> input){
            var value=Filter(input);
            Directory.CreateDirectory(Folder);
            if((File.GetAttributes(Folder)&FileAttributes.ReparsePoint)!=0)throw new InvalidOperationException("无法使用链接目录保存设置");
            var temp=Path.Combine(Folder,Guid.NewGuid().ToString("N")+".tmp");
            File.WriteAllText(temp,Data.Json(value),new UTF8Encoding(false));
            if(File.Exists(Location))File.Replace(temp,Location,null);
            else File.Move(temp,Location);
        }
    }
}
