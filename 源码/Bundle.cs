using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Windows.Forms;

namespace Squad {
    internal static class Bundle {
        static readonly Dictionary<string,Assembly> loaded=new Dictionary<string,Assembly>();
        static byte[] Resource(string name){
            using(var input=Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            using(var bytes=new MemoryStream()){
                if(input==null)throw new FileNotFoundException("程序内缺少组件",name);
                input.CopyTo(bytes);return bytes.ToArray();
            }
        }
        static Assembly Locate(object sender,ResolveEventArgs args){
            string name=new AssemblyName(args.Name).Name;
            if(name!="Microsoft.Web.WebView2.Core"&&name!="Microsoft.Web.WebView2.WinForms")return null;
            lock(loaded){
                Assembly item;
                if(!loaded.TryGetValue(name,out item)){item=Assembly.Load(Resource(name));loaded[name]=item;}
                return item;
            }
        }
        static string Library(){
            string basePath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SquadCallouts","Loader");
#if APP_TESTS
            basePath=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"TestLoader");
#endif
            byte[] bytes=Resource("WebView2Loader");
            byte[] expected;
            using(var sha=SHA256.Create())expected=sha.ComputeHash(bytes);
            string path=Path.Combine(basePath,BitConverter.ToString(expected).Replace("-","").ToLowerInvariant());
            Directory.CreateDirectory(path);
            if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new IOException("无法使用链接目录加载运行库。");
            string target=Path.Combine(path,"WebView2Loader.dll");
            if(!File.Exists(target)){
                var temp=Path.Combine(path,Guid.NewGuid().ToString("N")+".tmp");
                try{
                    using(var f=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))f.Write(bytes,0,bytes.Length);
                    try{File.Move(temp,target);}catch(IOException){if(!File.Exists(target))throw;}
                }finally{if(File.Exists(temp))File.Delete(temp);}
            }
            if((File.GetAttributes(target)&FileAttributes.ReparsePoint)!=0||new FileInfo(target).Length!=bytes.Length)
                throw new IOException("本机 WebView2 加载组件不完整。");
            using(var f=File.OpenRead(target))
            using(var sha=SHA256.Create())if(!sha.ComputeHash(f).SequenceEqual(expected))throw new IOException("本机加载组件与内置版本不符。");
            return path;
        }
        [STAThread] public static void Main(){
            try{
                AppDomain.CurrentDomain.AssemblyResolve+=Locate;
                RunApplication(Library());
            }catch(Exception e){
#if APP_TESTS
                File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"startup-error.txt"),e.ToString());
#else
                MessageBox.Show("无法启动。请确认 Windows x64 已安装 .NET Framework 4.8 和 Microsoft Edge WebView2 运行时。\n"+e.Message,"战术数据链 TACLINK",MessageBoxButtons.OK,MessageBoxIcon.Error);
#endif
            }
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        static void RunApplication(string path){
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Microsoft.Web.WebView2.Core.CoreWebView2Environment.SetLoaderDllFolderPath(path);
            Application.Run(new Shell());
        }
        public static string Notices(){
            return "PeerJS 1.5.5\n"+Data.Resource("PeerLicense")+"\n地图参考 · EFTarkov / tarkov.dev\n"+Data.Resource("MapLicense")+
                "\nMicrosoft WebView2 1.0.4443.33\n"+Data.Resource("WVLicense")+"\n"+Data.Resource("WVNotice")+"\n"+
                String.Join("\n",new[]{"语音组件许可","SHERPA-LICENSE","PYPINYIN-LICENSE","SILERO-LICENSE","ONNXRUNTIME-LICENSE","ONNXRUNTIME-NOTICES"}.Select(Data.Resource));
        }
    }
}
