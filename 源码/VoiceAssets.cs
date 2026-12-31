using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Collections.Generic;
using System.Web.Script.Serialization;

namespace Squad {
    internal static class VoiceAssets {
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern IntPtr LoadLibraryEx(string name,IntPtr file,uint flags);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]
        static extern IntPtr GetModuleHandle(string name);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]
        static extern uint GetModuleFileName(IntPtr module,StringBuilder name,int size);
        public class Asset {public string name{get;set;}public string sha256{get;set;}}
        public class Source {public Asset[] items{get;set;}}
        static readonly object gate=new object();
        static string directory;
        static bool speakerLoaded;
        static string Digest(Stream f){using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(f)).Replace("-","").ToLowerInvariant();}
        static void LoadDll(string name){
            IntPtr lib=GetModuleHandle(Path.GetFileName(name));
            if(lib==IntPtr.Zero)lib=LoadLibraryEx(name,IntPtr.Zero,0x900); // absolute path + system32 + same directory
            var path=new StringBuilder(1024);
            if(lib==IntPtr.Zero||GetModuleFileName(lib,path,path.Capacity)==0||!String.Equals(path.ToString(),name,StringComparison.OrdinalIgnoreCase))
                throw new IOException("无法加载内置语音库。");
        }
        static FileStream ValidFile(string file,Asset asset){
            if((File.GetAttributes(file)&FileAttributes.ReparsePoint)!=0)throw new IOException("语音文件不能是链接。");
            var f=File.OpenRead(file);
            try{
                if(Digest(f)!=asset.sha256)throw new IOException("本机语音组件校验失败。");
                return f;
            }catch{f.Dispose();throw;}
        }
        // Hold verified model files read-only while the native code opens them.
        static readonly List<FileStream> locked=new List<FileStream>();
        public static string Ready(bool needSpeaker){
            lock(gate){
                if(directory!=null&&(!needSpeaker||speakerLoaded))return directory;
                string spec=Data.Resource("voiceManifest");
                var assets=new JavaScriptSerializer().Deserialize<Source[]>(spec).SelectMany(v=>v.items).ToArray();
                string root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SquadCallouts","Voice");
#if APP_TESTS
                root=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"VoiceCache");
#endif
                string version;
                using(var bytes=new MemoryStream(Encoding.UTF8.GetBytes(spec)))version=Digest(bytes).Substring(0,20);
                string dir=Path.Combine(root,version);
                Directory.CreateDirectory(dir);
                if((File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0||(File.GetAttributes(root)&FileAttributes.ReparsePoint)!=0)
                    throw new IOException("不支持链接语音目录。");
                var opening=new List<FileStream>();
                try{
                    using(var input=Assembly.GetExecutingAssembly().GetManifestResourceStream("voiceBundle"))
                    using(var zip=new ZipArchive(input,ZipArchiveMode.Read)){
                        foreach(var a in assets){
                            bool speaker=a.name=="speaker.onnx";
                            if(speaker?!needSpeaker:directory!=null)continue;
                            string file=Path.Combine(dir,a.name);
                            if(!File.Exists(file)){
                                string tmp=Path.Combine(dir,Guid.NewGuid().ToString("N")+".tmp");
                                try{
                                    var entry=zip.GetEntry(a.name);
                                    using(var content=entry.Open())
                                    using(var output=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None))content.CopyTo(output);
                                    using(ValidFile(tmp,a)){}
                                    try{File.Move(tmp,file);}catch(IOException){if(!File.Exists(file))throw;}
                                }finally{if(File.Exists(tmp))File.Delete(tmp);}
                            }
                            opening.Add(ValidFile(file,a));
                        }
                    }
                    if(directory==null){
                        LoadDll(Path.Combine(dir,"onnxruntime.dll"));
                        LoadDll(Path.Combine(dir,"sherpa-onnx-c-api.dll"));
                    }
                    locked.AddRange(opening);opening.Clear();
                    directory=dir;speakerLoaded|=needSpeaker;
                }finally{foreach(var stream in opening)stream.Dispose();}
                return dir;
            }
        }
    }
}
