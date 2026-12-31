using System;
using System.IO;
using System.Text;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Authentication;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Diagnostics;

namespace Squad {
    internal static class Net {
        public static bool Private(IPAddress ip){
            if(ip.AddressFamily!=AddressFamily.InterNetwork)return false;
            var b=ip.GetAddressBytes();
            return IPAddress.IsLoopback(ip)||b[0]==10||b[0]==192&&b[1]==168||b[0]==172&&b[1]>=16&&b[1]<=31||b[0]==100&&b[1]>=64&&b[1]<=127;
        }
        public static string[] Addresses(){
            var a=new List<string>{"127.0.0.1"};
            try{
                foreach(var ni in NetworkInterface.GetAllNetworkInterfaces()){
                    if(ni.OperationalStatus!=OperationalStatus.Up)continue;
                    foreach(var u in ni.GetIPProperties().UnicastAddresses)
                        if(Private(u.Address)&&!a.Contains(u.Address.ToString()))a.Add(u.Address.ToString());
                }
            }catch(NetworkInformationException){}
            return a.ToArray();
        }
        // Expose only recognised adapter types to the local chooser, never device names.
        public static object[] BackupRoutes(){
#if APP_TESTS
            return new object[]{new{ip="127.0.0.1",label="本机验证"}};
#else
            var list=new List<object>();
            var seen=new HashSet<string>();
            try{
                foreach(var ni in NetworkInterface.GetAllNetworkInterfaces()){
                    if(ni.OperationalStatus!=OperationalStatus.Up)continue;
                    string text=(ni.Name+" "+ni.Description).ToLowerInvariant();
                    string label=text.Contains("tailscale")?"Tailscale":text.Contains("zerotier")?"ZeroTier":text.Contains("wireguard")?"WireGuard":"私网";
                    foreach(var u in ni.GetIPProperties().UnicastAddresses){
                        if(!Private(u.Address)||IPAddress.IsLoopback(u.Address))continue;
                        string value=u.Address.ToString();
                        if(seen.Add(value))list.Add(new{ip=value,label=label});
                    }
                }
            }catch(NetworkInformationException){}
            return list.ToArray();
#endif
        }
        public static byte[] Random(int count){
            var bytes=new byte[count];
            using(var rng=RandomNumberGenerator.Create())rng.GetBytes(bytes);
            return bytes;
        }
        public static string Pin(X509Certificate cert){
            using(var hash=SHA256.Create())return Convert.ToBase64String(hash.ComputeHash(cert.GetRawCertData())).TrimEnd('=').Replace('+','-').Replace('/','_');
        }
        public static X509Certificate2 Certificate(){
            // Never add this short-lived certificate to a trusted root store.
            using(var rsa=new RSACng(2048)){
                var req=new CertificateRequest("CN=SquadLocal",rsa,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
                req.CertificateExtensions.Add(new X509BasicConstraintsExtension(false,false,0,true));
                var secret=Convert.ToBase64String(Random(24));
                using(var raw=req.CreateSelfSigned(DateTimeOffset.UtcNow.AddHours(-2),DateTimeOffset.UtcNow.AddDays(2)))
                    return new X509Certificate2(raw.Export(X509ContentType.Pfx,secret),secret,X509KeyStorageFlags.UserKeySet);
            }
        }
    }

    internal sealed class Link:IDisposable {
        readonly TcpClient socket;
        readonly SslStream tls;
        readonly Stream transport;
        public Outbox Out{get;private set;}
        int closed;
        public int Slot;
        public bool Enabled;
        public bool Reports,Detail;
        public bool LocalPreview,FirstForward;
        public long LastReport=-500;
        public readonly List<int> Published=new List<int>(20);
        public string Nick;
        public long LastPoint;
        public long LastCmd;
        public int Cmds;
        public int LastSeq=-1;
        public bool RefreshCapable;
        public int RefreshWatch;
        public Link(TcpClient client,string pin):this(client.GetStream(),pin){
            socket=client;client.NoDelay=true;
        }
        public Link(Stream stream,string pin){
            transport=stream;stream.ReadTimeout=9000;stream.WriteTimeout=3500;
            if(pin==null)tls=new SslStream(stream,false);
            else tls=new SslStream(stream,false,
                (sender,cert,chain,errors)=>cert!=null&&Net.Pin(cert)==pin);
        }
        public void ServerHello(X509Certificate2 cert){tls.AuthenticateAsServer(cert,false,SslProtocols.Tls12,false);}
        public void ClientHello(){tls.AuthenticateAsClient("SquadLocal",null,SslProtocols.Tls12,false);}
        public void Ready(){transport.ReadTimeout=75000;Out=new Outbox(this);}
        // Only the handshake uses this directly. Once ready, Out is the sole writer.
        internal bool WriteFrame(byte[] bytes,long queued){
            int n=bytes.Length;if(n<1||n>ReportPacket.Max)throw new InvalidDataException();
            var frame=new byte[n+2];frame[0]=(byte)n;frame[1]=(byte)(n>>8);
            Buffer.BlockCopy(bytes,0,frame,2,n);
            // Stamp our own copy only. The original payload is shared by all recipients.
            int offset=bytes[0]==0x52?6:bytes[0]==0x50?10:0;
            if(queued!=0&&offset!=0){
                long waited=(Stopwatch.GetTimestamp()-queued)*1000/Stopwatch.Frequency;
                long age=bytes[offset]+(bytes[offset+1]<<8)+waited;
                if(age>(offset==6?2500:6000))return false;
                frame[offset+2]=(byte)age;frame[offset+3]=(byte)(age>>8);
            }
            if(Volatile.Read(ref closed)!=0)throw new IOException("连接已关闭");
            tls.Write(frame,0,frame.Length);return true;
        }
        public void Send(object obj){
            byte[] bytes=Encoding.UTF8.GetBytes(Data.Json(obj));
            if(Out==null)WriteFrame(bytes,0);
            else Out.Add(bytes);
        }
        // A refresh is a short-lived hint, never a queued action to replay after congestion.
        public bool SendFresh(object value,Func<bool> current=null){
            long started=Stopwatch.GetTimestamp();
            return Out!=null&&Out.Add(Encoding.UTF8.GetBytes(Data.Json(value)),null,()=>
                Stopwatch.GetTimestamp()-started<Stopwatch.Frequency*3/2&&(current==null||current()));
        }
        public byte[] Read(int max=ReportPacket.Max){
            int l=tls.ReadByte(),h=tls.ReadByte();
            if(l<0||h<0)throw new EndOfStreamException();
            int n=l+(h<<8);
            if(n==0||n>max)throw new InvalidDataException("数据帧超出限制");
            byte[] body=new byte[n];int pos=0;
            while(pos<n){int got=tls.Read(body,pos,n-pos);if(got<1)throw new EndOfStreamException();pos+=got;}
            return body;
        }
        public Dictionary<string,object> ReadJson(int max=1024){return Data.Parse(Encoding.UTF8.GetString(Read(max)));}
        public void Dispose(){
            if(Interlocked.Exchange(ref closed,1)!=0)return;
            if(Out!=null)Out.Stop();
            try{transport.Close();}catch{}try{tls.Dispose();}catch{}
            if(socket!=null)try{socket.Close();}catch{}
        }
    }

    internal sealed class RoomHost:IDisposable {
        readonly object gate=new object();
        readonly List<Link> users=new List<Link>();
        readonly TcpListener listener;
        volatile TcpListener alternate;
        public string BackupInvite{get;private set;}
        readonly X509Certificate2 cert;
        readonly string title;
        readonly string admin=Convert.ToBase64String(Net.Random(24));
        readonly byte[] salt=Net.Random(24);
        readonly byte[] secret;
        readonly Stopwatch clock=Stopwatch.StartNew();
        readonly Dictionary<string,Queue<long>> attempts=new Dictionary<string,Queue<long>>();
        int map,epoch=1,waiting;
        long lastRefresh=-5000;
        bool locked;
        volatile bool closed;
        public readonly string Invite;
        public string HostToken{get{return admin;}}
        static void Background(ThreadStart work){new Thread(work){IsBackground=true}.Start();}
        public RoomHost(string ip,string name,int chosenMap,string password){
            if(!Data.MapOK(chosenMap)||!Net.Addresses().Contains(ip)||password.Length>48)throw new InvalidDataException("请核对地图、网卡和密码");
            title=Data.Limit(name,18);map=chosenMap;
            secret=Hash(password);
            cert=Net.Certificate();
            listener=new TcpListener(IPAddress.Parse(ip),0);
            try{
                listener.Start(10);
                Invite="T1/"+ip+"/"+((IPEndPoint)listener.LocalEndpoint).Port+"/"+Net.Pin(cert);
                Background(()=>Accept(listener));
            }catch{cert.Dispose();throw;}
        }
        byte[] Hash(string pass){
            using(var kdf=new Rfc2898DeriveBytes(pass,salt,120000,HashAlgorithmName.SHA256))return kdf.GetBytes(32);
        }
        bool MatchPass(string supplied){
            if(supplied.Length>48)return false;
            byte[] attempt=Hash(supplied);int diff=0;
            for(int i=0;i<secret.Length;i++)diff|=secret[i]^attempt[i];
            return diff==0;
        }
        bool Permit(string ip){
            lock(gate){
                Queue<long> q;
                if(!attempts.TryGetValue(ip,out q)){
                    if(attempts.Count>512)return false;
                    attempts.Add(ip,q=new Queue<long>());
                }
                while(q.Count>0&&clock.ElapsedMilliseconds-q.Peek()>60000)q.Dequeue();
                if(q.Count>=15)return false;
                q.Enqueue(clock.ElapsedMilliseconds);
                return true;
            }
        }
        // The ordinary public invitation always stays unchanged. The second listener is
        // created only by the room owner, on exactly one local IPv4 interface.
        public string StartBackup(string ip){
            if(closed||alternate!=null)throw new InvalidOperationException("当前房间不能再开启备用入口。");
            IPAddress addr;
            if(!IPAddress.TryParse(ip,out addr)||!Net.Private(addr)||!Net.Addresses().Contains(ip))
                throw new InvalidOperationException("请刷新并选择已连接的私网地址。");
#if APP_TESTS
            if(!IPAddress.IsLoopback(addr))throw new InvalidOperationException("验证程序只允许本机回环。");
#else
            if(IPAddress.IsLoopback(addr))throw new InvalidOperationException("仅本机地址不能用于备用邀请。");
#endif
            var secondary=new TcpListener(addr,0);
            try{
                secondary.Start(6);
                var share="T1/"+ip+"/"+((IPEndPoint)secondary.LocalEndpoint).Port+"/"+Net.Pin(cert);
                alternate=secondary;BackupInvite=share;
                Background(()=>Accept(secondary));
                return share;
            }catch{
                alternate=null;BackupInvite=null;
                try{secondary.Stop();}catch{}
                throw new InvalidOperationException("无法监听这个地址，请刷新网卡或检查防火墙。");
            }
        }
        public void StopBackup(){
            var active=alternate;
            alternate=null;BackupInvite=null;
            if(active!=null)try{active.Stop();}catch{}
        }
        bool Accepting(TcpListener via){return !closed&&(via==listener||via==alternate);}
        void Accept(TcpListener via){
            while(Accepting(via)){
                try{
                    TcpClient sock=via.AcceptTcpClient();
                    var ip=((IPEndPoint)sock.Client.RemoteEndPoint).Address;
                    if(!Accepting(via)||!Net.Private(ip)||waiting>=8||!Permit(ip.ToString())){sock.Close();continue;}
                    Interlocked.Increment(ref waiting);
                    Background(()=>Serve(sock,null,via));
                }catch{if(Accepting(via))Thread.Sleep(100);}
            }
        }
        // Incoming data channels are admitted to the same authenticated room protocol.
        public bool Admit(Stream channel){
            if(closed||waiting>=8||!Permit("rtc"))return false;
            Interlocked.Increment(ref waiting);
            Background(()=>Serve(null,channel));return true;
        }
        object State(Link client){
            return new{kind="roster",room=title,slot=client.Slot,map=map,epoch=epoch,locked=locked,fixRefresh=client.RefreshCapable,detail=users.All(u=>u.Detail),
                members=users.Select(u=>new{id=u.Slot,name=u.Nick,enabled=u.Enabled,reports=u.Reports}).ToArray()};
        }
        void Roster(){foreach(var c in users)c.Send(State(c));}
        void CancelReports(Link member){
            member.Published.Clear();
            foreach(var connection in users)
                connection.Out.Discard(0x52,connection==member?-1:member.Slot);
        }
        void ClearPoint(int id){
            foreach(var c in users)if(c.Enabled){
                c.Out.Discard(0x50,id);
                c.Send(new{kind="withdraw",id=id});
            }
        }
        void Serve(TcpClient sock,Stream channel=null,TcpListener via=null){
            Link c=null;bool added=false;
            try{
                c=channel==null?new Link(sock,null):new Link(channel,null);c.ServerHello(cert);
                var first=c.ReadJson();
                if(first.Str("op")!="join")return;
                string who=Data.Limit(first.Str("nickname"),10);
                bool host=first.Str("admin")==admin;
                bool verified=host||MatchPass(first.Str("password"));
                string rejection=null;
                lock(gate){
                    if(closed||via!=null&&!Accepting(via))return;
                    if(!verified||!host&&locked)rejection="密码不正确或房间已锁定";
                    else if(users.Count>=5||!host&&!users.Any(u=>u.Slot==1))rejection="房间已满或已关闭";
                    else if(users.Any(u=>u.Nick==who||host&&u.Slot==1))rejection="该昵称已被使用";
                    else{
                        c.Slot=host?1:Enumerable.Range(2,4).First(s=>users.All(u=>u.Slot!=s));
                        c.Nick=who;c.Detail=first.Flag("detail");c.RefreshCapable=first.Flag("fixRefresh");c.Ready();
                        users.Add(c);added=true;Interlocked.Decrement(ref waiting);
                        Roster();
                    }
                }
                if(rejection!=null){c.Send(new{kind="error",message=rejection});return;}
                while(!closed){
                    var buf=c.Read();
                    lock(gate){
                        if(closed||!users.Contains(c))return;
                        if(buf[0]==0x50)ProcessPoint(c,buf);
                        else if(buf[0]==0x52||buf[0]==0x55)Report(c,buf);
                        else if(buf[0]==0x7b&&buf.Length<=640)Control(c,Data.Parse(Encoding.UTF8.GetString(buf)));
                        else return;
                    }
                }
            }catch(IOException){}catch(Exception){}finally{
                if(!added)Interlocked.Decrement(ref waiting);
                if(c!=null)c.Dispose();else if(sock!=null)sock.Close();else channel.Dispose();
                if(added)lock(gate){
                    if(users.Remove(c)&&!closed){
                        if(c.Slot==1){foreach(var u in users)u.Out.Stop();}
                        else{CancelReports(c);ClearPoint(c.Slot);Roster();}
                    }
                }
            }
        }
        void ProcessPoint(Link c,byte[] buf){
            if(!c.Enabled||!Fix.Valid(buf,map,epoch)||buf[1]!=0){c.Send(new{kind="rejected",message="位置共享未启用、地图不符或坐标无效"});return;}
            int seq=Fix.Sequence(buf);
            if(seq==c.LastSeq||c.LastPoint>0&&clock.ElapsedMilliseconds-c.LastPoint<500){
                c.Send(new{kind="rejected",message="重复或过密的上传"});return;
            }
            c.LastSeq=seq;c.LastPoint=clock.ElapsedMilliseconds;
            buf[1]=(byte)c.Slot;
            // This packet only contains the location. A report is a separate opt-in channel.
            foreach(var u in users)if(u!=c&&u.Enabled)u.Out.Add(buf);
            c.Out.Add(new byte[]{0x41,(byte)seq,(byte)(seq>>8),(byte)epoch});
        }
        void Report(Link source,byte[] packet){
            if(!source.Reports||!ReportPacket.Valid(packet)||packet[1]!=0)return;
            int id=ReportPacket.Number(packet);
            if(packet[0]==0x52){
                long now=clock.ElapsedMilliseconds;
                if(now-source.LastReport<240||source.Published.Contains(id)){
                    if(source.LocalPreview)source.Send(new{kind="reportAck",id=id,count=-1});
                    return;
                }
                source.LastReport=now;
                // Track only IDs this member actually posted. Undoing the latest
                // still leaves earlier local history eligible for another undo.
                if(source.Published.Count==20)source.Published.RemoveAt(0);
                source.Published.Add(id);
            }else if(!source.Published.Remove(id))return;
            packet[1]=(byte)source.Slot;
            // A sender that already has the encoded image only needs a small receipt.
            // A previous client still expects the JPEG. Undo always reaches both sides.
            bool receipt=source.LocalPreview&&packet[0]==0x52;
            int remaining=users.Count(u=>u!=source&&u.Reports),written=0;
            Action<bool> done=null;
            if(receipt){
                if(remaining==0){source.Send(new{kind="reportAck",id=id,count=0});return;}
                // Queueing alone never proves forwarding. Count completed writes only.
                bool notifyFirst=remaining>1&&source.FirstForward;
                done=ok=>{
                    if(ok&&Interlocked.Increment(ref written)==1&&notifyFirst)
                        source.Send(new{kind="reportFirst",id=id});
                    if(Interlocked.Decrement(ref remaining)==0)
                        source.Send(new{kind="reportAck",id=id,count=written==0?-1:written});
                };
            }
            foreach(var u in users)if(u!=source&&u.Reports)u.Out.Add(packet,done);
            if(!receipt)source.Out.Add(packet);
        }
        // Only the host assigns the sender and the receiver's current subscription.
        // This channel has no key, path, audio, image or user-supplied payload.
        void RefreshControl(Link source,Dictionary<string,object> obj,long now){
            if(!source.RefreshCapable||!source.Enabled||obj.Num("map")!=map||obj.Num("epoch")!=epoch)return;
            if(obj.Str("op")=="fixWatch"){
                int watch=obj.Num("watch");
                if(watch>=0)source.RefreshWatch=watch;
                return;
            }
            bool merged=now-lastRefresh<5000;
            int count=0;
            if(!merged){
                lastRefresh=now;
                foreach(var receiver in users){
                    if(receiver==source||!receiver.Enabled||receiver.RefreshWatch<=0)continue;
                    int watch=receiver.RefreshWatch;
                    if(receiver.SendFresh(new{kind="fixRequest",map,epoch,from=source.Slot,watch}))count++;
                }
            }
            source.SendFresh(new{kind="fixReceipt",map,epoch,count,merged});
        }
        void Control(Link c,Dictionary<string,object> obj){
            var now=clock.ElapsedMilliseconds;
            if(now-c.LastCmd>1000){c.LastCmd=now;c.Cmds=0;}
            if(++c.Cmds>18)throw new InvalidDataException();
            string op=obj.Str("op");
            if(op=="ping"){c.Send(new{kind="pong"});return;}
            if(op=="fixWatch"||op=="fixRequest"){RefreshControl(c,obj,now);return;}
            if(op=="enable"){c.Enabled=obj.Flag("value");if(!c.Enabled){c.RefreshWatch=0;c.Out.Discard(0x50);ClearPoint(c.Slot);}Roster();return;}
            if(op=="clear"){c.RefreshWatch=0;if(c.Enabled)ClearPoint(c.Slot);return;}
            if(op=="reports"){
                c.Reports=obj.Flag("value");c.LocalPreview=c.Reports&&obj.Flag("localPreview");
                c.FirstForward=c.LocalPreview&&obj.Flag("firstForward");
                if(!c.Reports)CancelReports(c);
                Roster();return;
            }
            if(c.Slot!=1)return;
            if(op=="lock")locked=obj.Flag("value");
            else if(op=="kick"){
                var member=users.FirstOrDefault(u=>u.Slot==obj.Num("id")&&u.Slot!=1);
                if(member!=null){member.Out.Stop();users.Remove(member);CancelReports(member);ClearPoint(member.Slot);}
            }else if(op=="map"&&Data.MapOK(obj.Num("id"))){
                map=obj.Num("id");epoch=epoch==255?1:epoch+1;
                lastRefresh=-5000;
                foreach(var u in users){u.RefreshWatch=0;u.LastSeq=-1;u.Out.Discard(0x50);}
            }else return;
            Roster();
        }
        public void Dispose(){
            if(closed)return;closed=true;
            StopBackup();
            try{listener.Stop();}catch{}
            Link[] all;
            lock(gate){all=users.ToArray();users.Clear();}
            foreach(var c in all)c.Dispose();
            cert.Dispose();
        }
    }
}
