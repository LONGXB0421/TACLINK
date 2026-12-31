using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.IO;
using System.Text;
using System.Threading;
using System.Linq;
using System.Diagnostics;

namespace Squad {
    internal sealed class Peer:IDisposable {
        readonly Link pipe;
        readonly object sync=new object();
        readonly object sending=new object();
        readonly ManualResetEvent ack=new ManualResetEvent(false);
        readonly Action<object> publish;
        readonly Action stopUploads;
        readonly Timer timer;
        bool accepted;
        int serial;
        int awaited=-1;
        int awaitingRound;
        volatile bool closed;
        volatile int map,epoch,id;
        volatile bool enabled,reports,detail;
        readonly object refreshGate=new object();
        readonly Stopwatch refreshTime=Stopwatch.StartNew();
        long lastPrompt=-5000,lastRequest=-5000;
        int refreshSerial,refreshWatch;
        Action refreshRequested;
        public bool SupportsRefresh{get;private set;}
        public bool Detail{get{return detail&&!closed;}}
        public Action<byte[]> OnReport;
        public Action<int,int> OnReceipt;
        public Action<int> OnFirstForward;
        public bool Reporting{get{return reports&&!closed;}}
        public int Map{get{return map;}}public int Epoch{get{return epoch;}}public int Id{get{return id;}}
        public bool Connected{get{return !closed;}}
        public bool Enabled{get{return enabled&&!closed;}}
        public string Invite{get;private set;}
        internal static bool RemoteInvite(string value){
            return value!=null&&value.Length==79&&System.Text.RegularExpressions.Regex.IsMatch(value,@"\AP1/[a-f0-9]{32}/[a-zA-Z0-9_-]{43}\z");
        }
        public Peer(string invite,string nickname,string password,string hostToken,Action<object> report,Action stop,Stream dataChannel=null,string hostInvite=null,bool supportsDetail=true) {
            string[] parts=invite.Trim().Split('/');
            IPAddress ip=null;int port=0;
            if(dataChannel==null){
                if(parts.Length!=4||parts[0]!="T1"||!IPAddress.TryParse(parts[1],out ip)||!Net.Private(ip)
                  ||!int.TryParse(parts[2],out port)||port<1024||port>65535||parts[3].Length!=43)
                    throw new InvalidDataException("邀请串无效。请完整粘贴异地或局域网邀请。");
            }else if(!RemoteInvite(invite.Trim())||hostToken!="")throw new InvalidDataException("异地房间邀请无效。");
            Invite=hostInvite??invite.Trim();publish=report;stopUploads=stop;
            TcpClient tcp=null;
            try {
                if(dataChannel==null){
                    tcp=new TcpClient();
                    var ar=tcp.BeginConnect(ip,port,null,null);
                    using(var handle=ar.AsyncWaitHandle){if(!handle.WaitOne(4500))throw new TimeoutException("连接超时，请核对房主地址");tcp.EndConnect(ar);}
                    pipe=new Link(tcp,parts[3]);
                }else pipe=new Link(dataChannel,parts[2]);
                pipe.ClientHello();
                pipe.Send(new{op="join",nickname=Data.Limit(nickname,10),password=password,admin=hostToken,detail=supportsDetail,fixRefresh=true});
                var first=pipe.ReadJson(4096);
                if(first.Str("kind")!="roster")throw new InvalidDataException(first.Str("message","房主未接受连接"));
                id=first.Num("slot");map=first.Num("map");epoch=first.Num("epoch");
                if(id<1||id>5||!Data.MapOK(map))throw new InvalidDataException("房间信息无效");
                pipe.Ready();
                detail=first.Flag("detail");SupportsRefresh=first.Flag("fixRefresh");Initial=first;
                timer=new Timer(_=>Send(new{op="ping"}),null,25000,25000);
            }catch{if(pipe!=null)pipe.Dispose();if(tcp!=null)tcp.Close();if(dataChannel!=null)dataChannel.Dispose();throw;}
        }
        public Dictionary<string,object> Initial{get;private set;}
        public void Start(){
            publish(new{kind="connected",slot=id,invite=Invite});publish(Initial);
            new Thread(ReadLoop){IsBackground=true,Name="小队房间接收"}.Start();
        }
        void ReadLoop(){
            try {
                while(!closed){
                    var b=pipe.Read();
                    if(b[0]==0x41&&b.Length==4) {
                        lock(sync){
                            if(awaited==(b[1]|b[2]<<8)&&b[3]==awaitingRound){accepted=true;ack.Set();}
                        }
                    }else if(b[0]==0x50){
                        if(Fix.Valid(b,map,epoch)&&enabled&&b[1]>0&&b[1]<6)publish(Fix.Unwrap(b));
                    }else if(b[0]==0x52||b[0]==0x55){
                        if(!reports||!ReportPacket.Valid(b)||b[1]==0)continue;
                        var receiver=OnReport;if(receiver!=null)receiver(b);
                    }else if(b[0]==0x7b){
                        var obj=Data.Parse(Encoding.UTF8.GetString(b));string kind=obj.Str("kind");
                        if(kind=="pong")continue;
                        if(kind=="fixRequest"||kind=="fixReceipt"){
                            ReadRefresh(kind,obj);continue;
                        }
                        if(kind=="reportFirst"){
                            var first=OnFirstForward;
                            if(reports&&first!=null&&obj.Num("id")>0)first(obj.Num("id"));
                            continue;
                        }
                        if(kind=="reportAck"){
                            int number=obj.Num("id"),count=obj.Num("count",-2);
                            var receipt=OnReceipt;
                            if(reports&&receipt!=null&&number>0&&count>=-1&&count<5)receipt(number,count);
                            continue;
                        }
                        if(kind=="roster"){
                            detail=obj.Flag("detail");
                            if(obj.Num("slot")!=id||!Data.MapOK(obj.Num("map")))break;
                            if(obj.Num("epoch")!=epoch||map!=obj.Num("map")){
                                map=obj.Num("map");epoch=obj.Num("epoch");ForgetRefresh();stopUploads();lock(sync){accepted=false;ack.Set();}
                            }
                        }else if(kind=="rejected"){lock(sync){accepted=false;ack.Set();}}
                        else if(kind!="withdraw"&&kind!="error")continue;
                        publish(obj);
                    }else break;
                }
            }catch(Exception){}finally{Dispose();}
        }
        public void Send(object command){
            if(closed)return;
            pipe.Send(command);
        }
        public void SetReporting(bool on){
            if(closed)return;
            reports=on;if(!on)pipe.Out.Discard(0x52);
            Send(new{op="reports",value=on,localPreview=on&&OnReceipt!=null,firstForward=on&&OnFirstForward!=null});
        }
        public bool Report(byte[] packet,Action<bool> done=null,Func<bool> current=null){
            if(!Reporting||!ReportPacket.Valid(packet)||packet[1]!=0){
                if(done!=null)done(false);return false;
            }
            return pipe.Out.Add(packet,done,()=>Reporting&&(current==null||current()));
        }
        // A remote request can only wake an already running, locally opted-in sampler.
        // Replacing it invalidates in-flight requests from the previous run.
        public int WatchRefresh(Action notify,int area,int round){
            lock(refreshGate){
                if(!Enabled||!SupportsRefresh||notify==null||map!=area||epoch!=round)return 0;
                refreshSerial=refreshSerial==int.MaxValue?1:refreshSerial+1;
                refreshWatch=refreshSerial;refreshRequested=notify;
                Send(new{op="fixWatch",map=area,epoch=round,watch=refreshWatch});
                return refreshWatch;
            }
        }
        public void UnwatchRefresh(int watch){
            lock(refreshGate){
                if(watch<=0||refreshWatch!=watch)return;
                refreshRequested=null;refreshWatch=0;
                if(Enabled)Send(new{op="fixWatch",map,epoch,watch=0});
            }
        }
        void ForgetRefresh(){
            lock(refreshGate){refreshWatch=0;refreshRequested=null;lastPrompt=lastRequest=-5000;}
        }
        public bool RequestRefresh(){
            lock(refreshGate){
                long now=refreshTime.ElapsedMilliseconds;
                if(!Enabled||!SupportsRefresh||now-lastRequest<5000)return false;
                int area=map,round=epoch;
                lastRequest=now;
                return pipe.Out.Add(Encoding.UTF8.GetBytes(Data.Json(new{op="fixRequest",map=area,epoch=round})),null,
                    ()=>Enabled&&map==area&&epoch==round&&refreshTime.ElapsedMilliseconds-now<1500);
            }
        }
        void ReadRefresh(string kind,Dictionary<string,object> obj){
            if(!Enabled||!SupportsRefresh||obj.Num("map")!=map||obj.Num("epoch")!=epoch)return;
            if(kind=="fixReceipt"){
                int count=obj.Num("count");
                if(count>=0&&count<5)publish(new{kind="fixReceipt",map,epoch,count,merged=obj.Flag("merged")});
                return;
            }
            int from=obj.Num("from");
            if(from<1||from>5||from==id)return;
            Action notify;
            lock(refreshGate){
                long now=refreshTime.ElapsedMilliseconds;
                if(!Enabled||refreshRequested==null||obj.Num("watch")!=refreshWatch||now-lastPrompt<5000)return;
                lastPrompt=now;notify=refreshRequested;
            }
            notify();
        }
        public void SetEnabled(bool on){
            if(closed)return;
            enabled=on;
            if(!on){ForgetRefresh();pipe.Out.Discard(0x50);lock(sync){accepted=false;ack.Set();}}
            Send(new{op="enable",value=on});
        }
        public void Withdraw(){
            if(!closed){ForgetRefresh();pipe.Out.Discard(0x50);Send(new{op="clear"});}
        }
        public bool Offer(Fix point,int assignedMap,int round,int elapsed,bool direction,Func<bool> current){
            lock(sending){
                if(!Enabled||!current()||map!=assignedMap||epoch!=round)return false;
                int seq=(++serial)&65535;
                byte[] packet=point.Encode(map,epoch,elapsed,seq,direction);
                lock(sync){ack.Reset();accepted=false;awaited=seq;awaitingRound=round;}
                try{
                    if(!Enabled||!current())return false;
                    if(!pipe.Out.Add(packet,null,()=>{
                        lock(sync){if(awaited!=seq)return false;}
                        return Enabled&&current()&&map==assignedMap&&epoch==round;
                    }))return false;
                    if(!ack.WaitOne(2300))return false;
                    lock(sync){
                        if(!accepted||closed||!enabled||map!=assignedMap||epoch!=round)return false;
                    }
                    if(!current())return false;
                    packet[1]=(byte)id;
                    var local=Fix.Unwrap(packet);
                    if(!direction&&point.Yaw.HasValue)local.yaw=point.Yaw.Value;
                    publish(local);
                    return true;
                }catch(IOException){Dispose();return false;}
                finally{lock(sync){awaited=-1;}}
            }
        }
        public void Dispose(){
            if(closed)return;
            closed=true;enabled=false;reports=false;ForgetRefresh();
            if(timer!=null)timer.Dispose();lock(sync){accepted=false;ack.Set();}
            stopUploads();pipe.Dispose();publish(new{kind="disconnected"});
        }
    }
}
