using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;

namespace Squad {
    // This stream is only used in an isolated localhost test. The room, packets,
    // TLS, and peers are unmodified. Stall only a chosen server-to-guest write.
    sealed class HeldStream:Stream {
        readonly NetworkStream inner;
        public readonly ManualResetEvent Blocked=new ManualResetEvent(false),Resume=new ManualResetEvent(false);
        int armed;
        public HeldStream(Socket socket){socket.NoDelay=true;inner=new NetworkStream(socket,true);}
        public void Arm(){Blocked.Reset();Resume.Reset();Interlocked.Exchange(ref armed,1);}
        public override bool CanRead{get{return inner.CanRead;}}
        public override bool CanWrite{get{return inner.CanWrite;}}
        public override bool CanSeek{get{return false;}}
        public override bool CanTimeout{get{return true;}}
        public override int ReadTimeout{get{return inner.ReadTimeout;}set{inner.ReadTimeout=value;}}
        public override int WriteTimeout{get{return inner.WriteTimeout;}set{inner.WriteTimeout=value;}}
        public override long Length{get{throw new NotSupportedException();}}
        public override long Position{get{throw new NotSupportedException();}set{throw new NotSupportedException();}}
        public override long Seek(long offset,SeekOrigin origin){throw new NotSupportedException();}
        public override void SetLength(long size){throw new NotSupportedException();}
        public override void Flush(){inner.Flush();}
        public override int Read(byte[] b,int offset,int n){return inner.Read(b,offset,n);}
        public override void Write(byte[] b,int offset,int n){
            if(n>1024&&Interlocked.Exchange(ref armed,0)==1){
                Blocked.Set();
                if(!Resume.WaitOne(5000))throw new IOException("test release timeout");
            }
            inner.Write(b,offset,n);
        }
        protected override void Dispose(bool disposing){
            Resume.Set();inner.Dispose();base.Dispose(disposing);
        }
    }

    static class FlowTest {
        static void Check(bool ok,string note){if(!ok)throw new Exception(note);Console.WriteLine("PASS "+note);}
        static void Wait(Func<bool> f,string note){Check(SpinWait.SpinUntil(f,5000),note);}
        static byte[] Image(){
            using(var art=new Bitmap(768,432))
            using(var g=Graphics.FromImage(art))
            using(var ms=new MemoryStream()){
                g.Clear(Color.DarkSlateGray);
                for(int i=0;i<60;i++)g.FillEllipse(Brushes.Gold,i*13,i*7,17,30);
                art.Save(ms,ImageFormat.Jpeg);return ms.ToArray();
            }
        }
        static HeldStream Pair(TcpClient peer){
            var listener=new TcpListener(IPAddress.Loopback,0);
            try{
                listener.Start();
                peer.NoDelay=true;peer.Connect((IPEndPoint)listener.LocalEndpoint);
                return new HeldStream(listener.AcceptSocket());
            }finally{listener.Stop();}
        }
        static bool Started(object state){
            var msg=Data.Parse(Data.Json(state));
            if(msg.Str("kind")!="roster")return false;
            var members=(System.Collections.ArrayList)msg["members"];
            if(members.Count!=3)return false;
            foreach(Dictionary<string,object> v in members)if(!v.Flag("reports")||!v.Flag("enabled"))return false;
            return true;
        }
        static void FullRoom(){
            var jpeg=Image();
            int participants=0,acks=0,errors=0,skipped=0;
            var log=new HashSet<string>();
            using(var room=new RoomHost("127.0.0.1","五人并发",2,"test"))
            using(var owner=new Peer(room.Invite,"A","",room.HostToken,v=>{
                var roster=Data.Parse(Data.Json(v));
                if(roster.Str("kind")!="roster")return;
                var entries=(System.Collections.ArrayList)roster["members"];
                Interlocked.Exchange(ref participants,entries.Cast<Dictionary<string,object>>().Count(m=>m.Flag("reports")));
            },()=>{}))
            using(var socket=new TcpClient())
            using(var network=Pair(socket)){
                owner.Start();
                Check(room.Admit(network),"五人房接入可控的慢线路");
                string invite="P1/"+Guid.NewGuid().ToString("N")+"/"+room.Invite.Split('/')[3];
                using(var slow=new Peer(invite,"B","test","",v=>{},()=>{},socket.GetStream()))
                using(var c=new Peer(room.Invite,"C","test","",v=>{},()=>{}))
                using(var d=new Peer(room.Invite,"D","test","",v=>{},()=>{}))
                using(var e=new Peer(room.Invite,"E","test","",v=>{},()=>{})){
                    Peer[] all={owner,slow,c,d,e};
                    Peer[] healthy={owner,c,d,e};
                    foreach(var peer in all){
                        var receiver=peer;
                        receiver.OnReceipt=(number,count)=>{
                            if(number<500){
                                if(count!=4)Interlocked.Increment(ref errors);
                                Interlocked.Increment(ref acks);
                            }
                            if(number==501&&count==3)Interlocked.Increment(ref skipped);
                        };
                        receiver.OnReport=p=>{
                            string key=receiver.Id+"/"+p[1]+"/"+ReportPacket.Number(p);
                            lock(log)if(receiver.Id==p[1]||!log.Add(key))Interlocked.Increment(ref errors);
                        };
                        if(receiver!=owner)receiver.Start();
                        receiver.SetReporting(true);
                    }
                    Wait(()=>participants==5,"五人全部主动开始报点");
                    Func<Peer[],int,bool> broadcast=(senders,id)=>{
                        var jobs=senders.Select(p=>Task.Run(()=>p.Report(ReportPacket.Build(jpeg,id,10,false)))).ToArray();
                        return Task.WaitAll(jobs,2500)&&jobs.All(t=>t.Result);
                    };
                    for(int i=0;i<3;i++){
                        Thread.Sleep(310);
                        Check(broadcast(all,410+i),"五人同时发送相同编号，第 "+(i+1)+" 轮");
                        int goal=i+1;
                        Wait(()=>{lock(log)return log.Count==goal*20&&acks==goal*5;},"同编号按发图人分开，全部队友收到且无重复");
                    }
                    Check(errors==0&&acks==15,"共 60 次图像转发，15 份回执人数均正确");
                    Thread.Sleep(310);network.Arm();
                    try{
                        Check(owner.Report(ReportPacket.Build(jpeg,500,10,false))&&network.Blocked.WaitOne(3000),"五人房单条链路暂停");
                        Thread.Sleep(310);Check(broadcast(healthy,501),"积压初始四张图");
                        Wait(()=>{lock(log)return log.Count==75;},"健康连接收到所有首轮新图");
                        Thread.Sleep(310);Check(broadcast(healthy,502),"再加入四张新图");
                        Wait(()=>{lock(log)return log.Count==87&&skipped==4;},"单条线路满时按发图人替换旧图，未转发的成员不计入人数");
                        e.SetReporting(false);
                        Wait(()=>participants==4,"积压期间停用报点成功");
                    }finally{network.Resume.Set();}
                    Wait(()=>{lock(log)return log.Contains("2/1/500")&&log.Contains("2/1/502")&&log.Contains("2/3/502")&&log.Contains("2/4/502");},
                         "恢复后保留其他三人的最新图片");
                    Thread.Sleep(110);
                    lock(log)Check(log.Count==91&&!log.Contains("2/5/502")&&errors==0,
                        "已关闭发送者的排队图和被替换的旧图均未补发");
                    Check(all.All(p=>p.Connected),"五条连接均未被短时拥堵挤掉");
                }
            }
        }
        static int Main(string[] args){
            Console.OutputEncoding=Encoding.UTF8;
            try{bool measure=args.Length==1&&args[0]=="--measure";Test(measure);if(!measure)FullRoom();return 0;}
            catch(Exception ex){Console.WriteLine(ex);return 1;}
        }
        static void Test(bool measure){
            var jpeg=Image();
            int ready=0,delivered=0,other=0,observed=0,received=-1;
            long first=-1,location=-1;
            var clock=new Stopwatch();
            using(var room=new RoomHost("127.0.0.1","合成图",2,"test"))
            using(var owner=new Peer(room.Invite,"房主","",room.HostToken,x=>{
                if(Started(x))Interlocked.Exchange(ref ready,1);
                if(Data.Json(x).Contains("\"point\""))Interlocked.Increment(ref observed);
            },()=>{}))
            using(var socket=new TcpClient())
            using(var network=Pair(socket)){
                int progress=0;
#if !LEGACY
                owner.OnFirstForward=id=>{if(id==101)Interlocked.Increment(ref progress);};
#endif
                owner.OnReceipt=(id,count)=>{if(id==101)Interlocked.Exchange(ref received,count);};
                owner.Start();
                Check(room.Admit(network),"慢链路通过正常加密握手接入");
                string invite="P1/"+Guid.NewGuid().ToString("N")+"/"+room.Invite.Split('/')[3];
                using(var slow=new Peer(invite,"慢队友","test","",x=>{},()=>{},socket.GetStream()))
                using(var fast=new Peer(room.Invite,"快队友","test","",x=>{},()=>{})){
                    var slowImages=new List<int>();var slowUndo=new List<int>();
                    int retainedAge=0;
                    slow.OnReport=p=>{
                        int n=ReportPacket.Number(p);
                        lock(slowImages){
                            (p[0]==0x52?slowImages:slowUndo).Add(n);
                            if(n==105&&p[0]==0x52)retainedAge=ReportPacket.Age(p);
                        }
                        Interlocked.Increment(ref other);
                    };
                    fast.OnReport=p=>{
                        if(ReportPacket.Number(p)==101&&p[0]==0x52)Interlocked.Exchange(ref first,clock.ElapsedMilliseconds);
                        Interlocked.Increment(ref delivered);
                    };
                    slow.Start();fast.Start();
                    foreach(Peer p in new[]{owner,slow,fast}){p.SetReporting(true);p.SetEnabled(true);}
                    Wait(()=>ready!=0,"三人同时启用报点与独立位置功能");
                    network.Arm();clock.Start();
                    Check(owner.Report(ReportPacket.Build(jpeg,101,16,false))&&network.Blocked.WaitOne(3000),"第一名接收者的写入被暂停");
                    var positionClock=Stopwatch.StartNew();
                    var position=Task.Run(()=>{
                        bool ok=fast.Offer(new Fix{X=7.86,Y=38.06,Z=-27.57},2,1,33,false,()=>true);
                        Interlocked.Exchange(ref location,positionClock.ElapsedMilliseconds);return ok;
                    });
                    bool during;
                    try{
                        if(measure)Thread.Sleep(650);
                        else SpinWait.SpinUntil(()=>delivered==1&&position.IsCompleted&&observed==1&&progress==1,1600);
                        during=delivered==1&&position.IsCompleted&&observed==1&&other==0;
                        if(!measure)Check(progress==1&&received==-1,"首条转发成功即通知房主，未把排队中的人计入最终人数");
                    }finally{network.Resume.Set();}
                    Wait(()=>delivered==1&&other==1&&received==2&&observed==1&&position.IsCompleted,"解除阻塞后两端均收到图且转发数正确");
                    Check(position.Result,"独立位置上传已获房间确认");
                    Console.WriteLine("METRIC healthy_image_ms="+first+" position_ack_ms="+location+" before_release="+during+" jpeg_bytes="+jpeg.Length);
                    if(measure)return;
                    Check(during,"慢队友恢复前，其他成员已收图并完成位置确认");
                    int ack103=-1,ack104=-1,ack105=-1;
                    owner.OnReceipt=(id,n)=>{
                        if(id==103)Interlocked.Exchange(ref ack103,n);
                        if(id==104)Interlocked.Exchange(ref ack104,n);
                        if(id==105)Interlocked.Exchange(ref ack105,n);
                    };
                    Thread.Sleep(300);network.Arm();
                    try{
                        Check(owner.Report(ReportPacket.Build(jpeg,102,16,false))&&network.Blocked.WaitOne(3000),"再次暂停慢队友");
                        Thread.Sleep(300);
                        Check(owner.Report(ReportPacket.Build(jpeg,103,16,false)),"排队期间可发下一张");
                        Wait(()=>delivered==3,"正常连接实时收取后续图");
                        Check(owner.Report(ReportPacket.Undo(103)),"排队期间可撤回");
                        Wait(()=>delivered==4&&ack103==1,"撤回清除慢线路待发图，回执仅统计实际写入");
                        Thread.Sleep(300);
                        Check(owner.Report(ReportPacket.Build(jpeg,104,2200,false)),"模拟即将过期的图");
                        Wait(()=>delivered==5,"正常连接在过期前收到图");
                        Thread.Sleep(400);
                        Check(owner.Report(ReportPacket.Build(jpeg,105,20,true)),"后续语音图不被过期图挡住");
                        Wait(()=>delivered==6,"正常连接保留全部有效帧");
                        Thread.Sleep(170);
                    }finally{network.Resume.Set();}
                    Wait(()=>ack104==1&&ack105==2&&other>=4,"过期图不计入慢线路的转发数");
                    lock(slowImages){
                        Check(String.Join(",",slowImages)=="101,102,105"&&String.Join(",",slowUndo)=="103",
                            "恢复后不会补发排队中已撤回或过期的图");
                        Check(retainedAge>=150&&retainedAge<2500,"秒前标记计入房主队列停留时间");
                    }
                    Check(owner.Connected&&fast.Connected&&slow.Connected,"短时拥堵后全员仍在线");
                    Check(fast.Report(ReportPacket.Undo(102)),"尝试撤回其他人的编号");
                    Thread.Sleep(100);
                    Check(delivered==6&&other==4,"队友不能代替房主撤回");
                    Check(owner.Report(ReportPacket.Undo(105)),"撤回最新一张");
                    Wait(()=>delivered==7&&other==5,"两端已撤回最新一张");
                    Check(owner.Report(ReportPacket.Undo(102)),"连续撤回前一张");
                    Wait(()=>delivered==8&&other==6,"前一张也能从两端撤回");
                    lock(slowImages)Check(String.Join(",",slowUndo)=="103,105,102","撤回顺序和发送者一致");
                    Check(owner.Report(ReportPacket.Undo(102)),"重复撤回请求");
                    Thread.Sleep(110);
                    Check(delivered==8&&other==6,"重复撤回不会删除其他记录");
                }
            }
        }
    }
}
