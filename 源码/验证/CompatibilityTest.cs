using System;
using System.IO;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Text;
using System.Threading;
using System.Linq;
using System.Collections.Generic;

namespace Squad {
    // Build the same console harness twice, each with the unmodified room source
    // of that version. The local test invite travels only through a private pipe.
    static class CompatibilityTest {
        static void Wait(Func<bool> ready,string step){
            if(!SpinWait.SpinUntil(ready,5000))throw new Exception(step);
        }
        static byte[] Image(int id){
            using(var art=new Bitmap(1152,648))
            using(var g=Graphics.FromImage(art))
            using(var memory=new MemoryStream()){
                g.Clear(Color.DarkGreen);g.FillEllipse(Brushes.WhiteSmoke,548,296,56,56);
                art.Save(memory,ImageFormat.Jpeg);
                return ReportPacket.Build(memory.ToArray(),id,30,false);
            }
        }
        static int Guest(){
            string invite=Console.ReadLine();
            if(invite==null||!invite.StartsWith("T1/127.0.0.1/"))return 2;
            int image=0,undo=0,receipt=0;
            using(var peer=new Peer(invite,"B","local","",v=>{},()=>{})){
                peer.OnReport=p=>{
                    if(p[1]==1&&ReportPacket.Number(p)==30){
                        if(p[0]==0x52)Interlocked.Increment(ref image);
                        else Interlocked.Increment(ref undo);
                    }
                };
                peer.OnReceipt=(id,n)=>{if(id==40&&n==1)Interlocked.Increment(ref receipt);};
                peer.Start();peer.SetReporting(true);peer.SetEnabled(true);
                Wait(()=>image==1&&peer.Detail,"guest image");
#if REFRESH_PAIR
                if(!peer.SupportsRefresh)throw new Exception("refresh capability lost in mixed room");
#elif REFRESH_TEST
                if(peer.SupportsRefresh||peer.RequestRefresh()||peer.WatchRefresh(()=>{},peer.Map,peer.Epoch)!=0)
                    throw new Exception("old host must not receive refresh commands");
#endif
                if(!peer.Report(Image(40)))throw new Exception("guest send");
                Wait(()=>receipt==1,"guest receipt");
                if(!peer.Offer(new Fix{X=7.86,Y=38.06,Z=-27.57},2,1,10,false,()=>true))throw new Exception("guest position");
                Wait(()=>undo==1,"guest undo");
                Console.WriteLine("OK");return 0;
            }
        }
        static int Host(string other){
            int ready=0,image=0,receipt=0,position=0;
#if REFRESH_TEST
            int remoteListeners=-1;
#endif
            using(var room=new RoomHost("127.0.0.1","Mixed",2,"local"))
            using(var peer=new Peer(room.Invite,"A","",room.HostToken,v=>{
                var msg=Data.Parse(Data.Json(v));
                if(msg.Str("kind")=="point"&&msg.Num("id")==2&&msg.Num("bytes")==14)Interlocked.Increment(ref position);
#if REFRESH_TEST
                if(msg.Str("kind")=="fixReceipt")Interlocked.Exchange(ref remoteListeners,msg.Num("count"));
#endif
                if(msg.Str("kind")=="roster"){
                    var members=(System.Collections.ArrayList)msg["members"];
                    if(members.Cast<Dictionary<string,object>>().Any(m=>m.Num("id")==2&&m.Flag("enabled")&&m.Flag("reports")))
                        Interlocked.Exchange(ref ready,1);
                }
            },()=>{})){
                peer.OnReport=p=>{if(p[1]==2&&p[0]==0x52&&ReportPacket.Number(p)==40)Interlocked.Increment(ref image);};
                peer.OnReceipt=(id,n)=>{if(id==30&&n==1)Interlocked.Increment(ref receipt);};
                peer.Start();peer.SetReporting(true);peer.SetEnabled(true);
                var start=new ProcessStartInfo(other,"--guest"){
                    UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden,
                    RedirectStandardInput=true,RedirectStandardOutput=true
                };
                using(var child=Process.Start(start)){
                    try{
                        child.StandardInput.WriteLine(room.Invite);child.StandardInput.Close();
                        Wait(()=>ready==1&&peer.Detail,"two members ready");
#if REFRESH_PAIR
                        if(!peer.SupportsRefresh||!peer.RequestRefresh())throw new Exception("mixed host refresh");
#elif REFRESH_TEST
                        if(!peer.SupportsRefresh||!peer.RequestRefresh())throw new Exception("new host refresh");
                        Wait(()=>remoteListeners==0,"old guest ignored for refresh");
#endif
                        if(!peer.Report(Image(30)))throw new Exception("host send");
                        Wait(()=>receipt==1&&image==1&&position==1,"host photo and point");
                        if(!peer.Report(ReportPacket.Undo(30)))throw new Exception("host undo");
                        if(!child.WaitForExit(6000)||child.ExitCode!=0||child.StandardOutput.ReadToEnd().Trim()!="OK")
                            throw new Exception("guest completion");
                        Console.WriteLine("PASS "+Path.GetFileNameWithoutExtension(System.Reflection.Assembly.GetExecutingAssembly().Location)+
                            " host + "+Path.GetFileNameWithoutExtension(other)+" guest, TLS, HD, receipts, 14B position, undo");
                    }finally{if(!child.HasExited)child.Kill();}
                }
            }
            return 0;
        }
        static int Main(string[] args){
            Console.OutputEncoding=Encoding.UTF8;
            try{
                if(args.Length!=1)return 2;
                if(args[0]=="--guest")return Guest();
                if(args[0]!="v1.3.3.exe"&&args[0]!="v1.3.4.exe"&&args[0]!="v1.3.5.exe"&&args[0]!="v1.3.6.exe")return 2;
                return Host(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,args[0]));
            }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
        }
    }
}
