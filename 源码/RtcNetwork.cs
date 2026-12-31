using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading;

namespace Squad {
    // SslStream sees a reliable ordered byte stream. Only TLS records cross the UI bridge.
    internal sealed class ChannelStream:Stream{
        internal const int Chunk=12288,Window=12;
        const int Limit=384*1024;
        readonly object gate=new object(),writer=new object();
        readonly Queue<byte[]> pending=new Queue<byte[]>();
        readonly Action<string> send;
        readonly Action close;
        int cursor,buffered,inFlight;
        volatile bool finished;
        public ChannelStream(Action<string> sender,Action stop){send=sender;close=stop;ReadTimeout=9000;WriteTimeout=3500;}
        public void Push(byte[] data){
            lock(gate){
                if(finished)return;
                if(data.Length>0&&data.Length<=Chunk&&buffered+data.Length<=Limit){
                    pending.Enqueue(data);buffered+=data.Length;Monitor.PulseAll(gate);return;
                }
            }
            Dispose();
        }
        public override bool CanRead{get{return !finished;}}
        public override bool CanSeek{get{return false;}}
        public override bool CanWrite{get{return !finished;}}
        public override bool CanTimeout{get{return true;}}
        public override int ReadTimeout{get;set;}
        public override int WriteTimeout{get;set;}
        public override long Length{get{throw new NotSupportedException();}}
        public override long Position{get{throw new NotSupportedException();}set{throw new NotSupportedException();}}
        public override long Seek(long offset,SeekOrigin origin){throw new NotSupportedException();}
        public override void SetLength(long value){throw new NotSupportedException();}
        public override void Flush(){}
        public override int Read(byte[] b,int offset,int length){
            if(length==0)return 0;
            var time=Stopwatch.StartNew();
            lock(gate){
                while(!finished&&buffered==0){
                    int left=ReadTimeout<0?75000:ReadTimeout-(int)time.ElapsedMilliseconds;
                    if(left<=0||!Monitor.Wait(gate,left))throw new IOException("异地连接超时");
                }
                if(buffered==0)return 0;
                var head=pending.Peek();int n=Math.Min(length,head.Length-cursor);
                Buffer.BlockCopy(head,cursor,b,offset,n);
                cursor+=n;buffered-=n;if(cursor==head.Length){pending.Dequeue();cursor=0;}
                return n;
            }
        }
        // Credits belong to this channel only. A slow browser or remote must
        // never consume another member's allowance or block the WebView thread.
        internal void Sent(){
            lock(gate){
                if(inFlight>0){inFlight--;Monitor.PulseAll(gate);}
            }
        }
        public override void Write(byte[] b,int offset,int length){
            lock(writer){
                long start=Stopwatch.GetTimestamp();
                while(length>0){
                    lock(gate){
                        while(!finished&&inFlight>=Window){
                            int left=WriteTimeout<0?3500:WriteTimeout-(int)((Stopwatch.GetTimestamp()-start)*1000/Stopwatch.Frequency);
                            if(left<=0||!Monitor.Wait(gate,left))throw new IOException("异地发送超时");
                        }
                        if(finished)throw new IOException("异地连接已结束");
                        inFlight++;
                    }
                    int size=Math.Min(length,Chunk);
                    send(Convert.ToBase64String(b,offset,size));offset+=size;length-=size;
                }
            }
        }
        protected override void Dispose(bool disposing){
            lock(gate){if(finished)return;finished=true;Monitor.PulseAll(gate);}
            try{close();}catch{}
            base.Dispose(disposing);
        }
    }

    internal sealed class RtcNetwork:IDisposable{
        readonly object gate=new object();
        readonly Dictionary<int,ChannelStream> clients=new Dictionary<int,ChannelStream>();
        readonly Action<object> post;
        readonly int session;
        readonly Action<string> lost;
        readonly Func<bool> current;
        RoomHost host;
        ChannelStream single;
        string failure;
        bool ready;
        volatile bool ended;
        int progress;
        public RtcNetwork(int id,Action<object> publish,Func<bool> active,Action<string> closed){
            session=id;post=publish;current=active;lost=closed;
        }
        void Begin(bool serving,string address){
            post(new{kind="rtc",eventName="start",session=session,serving=serving,address=address});
            var elapsed=Stopwatch.StartNew();
            lock(gate){
                // One guest retry (17 s + 600 ms + 23 s), with a separate native cap.
                int budget=serving?26000:44000;
                while(!ready&&!ended&&failure==null&&current()&&elapsed.ElapsedMilliseconds<budget)Monitor.Wait(gate,160);
                if(ended||!current())throw new InvalidDataException("已取消连接");
                if(failure!=null)throw new InvalidDataException(failure);
                if(!ready)throw new InvalidDataException(Explain(progress>=3?"channel-timeout":progress==2?"host-timeout":"match-timeout"));
            }
        }
        public string OpenRoom(RoomHost owner){
            host=owner;string address=Guid.NewGuid().ToString("N");
            Begin(true,address);
            return "P1/"+address+"/"+owner.Invite.Split('/')[3];
        }
        public Stream Dial(string invite){
            if(!Peer.RemoteInvite(invite))throw new InvalidDataException("异地邀请不完整，请向房主重新复制。");
            Begin(false,invite.Split('/')[1]);return single;
        }
        void Drop(int key){
            lock(gate){clients.Remove(key);}
            if(!ended)post(new{kind="rtc",eventName="close",session=session,key=key});
        }
        void Send(int key,string text){
            if(ended||!current())throw new IOException();
            post(new{kind="rtc",eventName="data",session=session,key=key,body=text});
        }
        static string Explain(string why){
            if(why=="peer-unavailable")return "【联机 2】匹配服务未找到房主。请确认房主在线，使用本次建房的完整 P1/ 邀请。";
            if(why=="host-timeout")return "【联机 2】已连接匹配服务，房主未响应。请确认房主在线，核对本次邀请。";
            if(why=="custom-unavailable")return "【联机 3】房主已响应，指定的加密中继未返回可用线路。请核对域名、端口与临时凭据，或取消仅中继。";
            if(why=="no-relay"||why=="relay-error")return "【联机 3】房主已响应，数据通道超时。"+(why=="relay-error"?"中继协商出错。":"本机未获得中继地址。")+"请换热点对照，或使用同一私网的 T1/ 备用邀请。";
            if(why=="channel-timeout")return "【联机 3】房主已响应，数据通道未建立。可换热点对照，或请房主开启同一私网的 T1/ 备用入口。";
            if(why=="unavailable-id")return "房间标识被占用，请重建房间。";
            if(why=="browser-incompatible")return "当前 WebView2 不支持 WebRTC，请更新运行时。";
            if(why=="network"||why=="socket-error"||why=="socket-closed"||why=="server-error"||why=="match-timeout")
                return "【联机 1】无法连接 PeerJS 匹配服务。请完成网络登录，或用热点对照。仅更换中继无法解决匹配服务不可达。";
            return "异地通道已断开，请检查网络或向房主索取新邀请。";
        }
        // Invoked on the UI thread. 'body' can only be a data chunk for an existing channel.
        public void Handle(Dictionary<string,object> msg){
            if(ended||!current()||msg.Num("session")!=session)return;
            string kind=msg.Str("eventName");int key=msg.Num("key");
            if(kind=="progress"&&host==null){
                int stage=msg.Num("stage");
                if(stage<1||stage>4)return;
                lock(gate){if(ready||ended)return;progress=stage;}
                post(new{kind="joinStep",session,stage,retry=msg.Flag("retry")});
                return;
            }
            if(kind=="listening"&&host!=null){lock(gate){ready=true;Monitor.PulseAll(gate);}return;}
            if(kind=="error"){
                string detail=Explain(msg.Str("reason"));bool wasReady;
                lock(gate){failure=detail;wasReady=ready;Monitor.PulseAll(gate);}
                if(wasReady)lost(detail);
                return;
            }
            if(key<1||key>1000000)return;
            ChannelStream pipe;
            if(kind=="open"){
                lock(gate){
                    if(ended||clients.ContainsKey(key))return;
                    if(clients.Count>=8||host==null&&single!=null){Drop(key);return;}
                    pipe=new ChannelStream(text=>Send(key,text),()=>Drop(key));clients[key]=pipe;
                    if(host==null){single=pipe;ready=true;Monitor.PulseAll(gate);return;}
                }
                if(!host.Admit(pipe))pipe.Dispose();return;
            }
            lock(gate){if(!clients.TryGetValue(key,out pipe))return;}
            if(kind=="sent"){pipe.Sent();return;}
            if(kind=="data"){
                string text=msg.Str("body");
                if(text.Length==0||text.Length>ChannelStream.Chunk*4/3){pipe.Dispose();return;}
                try{pipe.Push(Convert.FromBase64String(text));}catch(FormatException){pipe.Dispose();}
            }else if(kind=="closed")pipe.Dispose();
        }
        public void Dispose(){
            ChannelStream[] all;
            lock(gate){
                if(ended)return;ended=true;Monitor.PulseAll(gate);
                all=clients.Values.ToArray();clients.Clear();
            }
            foreach(var stream in all)stream.Dispose();
            post(new{kind="rtc",eventName="stop",session=session});
        }
    }
}
