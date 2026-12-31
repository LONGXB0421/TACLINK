using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;

namespace Squad {
    // A single writer per authenticated link preserves TLS frame boundaries and
    // ordering. No network calls, callbacks or waits while holding the list lock.
    internal sealed class Outbox {
        sealed class Item {
            public byte[] Bytes;
            public long Queued;
            public Func<bool> Current;
            public Action<bool> Done;
            public void Complete(bool written){
                if(Done!=null)try{Done(written);}catch(Exception e){Debug.WriteLine(e.GetType().Name);}
            }
        }
        const int MaxImages=4,MaxFrames=64;
        readonly List<Item> pending=new List<Item>();
        readonly Link owner;
        bool stopped;
        public Outbox(Link link){
            owner=link;
            new Thread(Drain){IsBackground=true,Name="小队房间发送"}.Start();
        }
        public bool Add(byte[] bytes,Action<bool> done=null,Func<bool> current=null){
            var item=new Item{Bytes=bytes,Done=done,Current=current,Queued=Stopwatch.GetTimestamp()};
            Item replaced=null;
            bool accepted=false;
            lock(pending){
                if(!stopped){
                    int drop=-1;
                    if(bytes[0]==0x52){
                        int first=-1,same=-1,count=0;
                        for(int i=0;i<pending.Count;i++){
                            var b=pending[i].Bytes;
                            if(b[0]!=0x52)continue;
                            count++;
                            if(first<0)first=i;
                            if(same<0&&b[1]==bytes[1])same=i;
                        }
                        // Prefer a fresher image from the same sender during congestion.
                        if(count>=MaxImages)drop=same>=0?same:first;
                    }else if(bytes[0]==0x55){
                        drop=pending.FindIndex(p=>p.Bytes[0]==0x52&&p.Bytes[1]==bytes[1]&&
                            ReportPacket.Number(p.Bytes)==ReportPacket.Number(bytes));
                    }else if(bytes[0]==0x50){
                        drop=pending.FindIndex(p=>p.Bytes[0]==0x50&&p.Bytes[1]==bytes[1]);
                    }
                    if(drop>=0){replaced=pending[drop];pending.RemoveAt(drop);}
                    if(pending.Count<MaxFrames){pending.Add(item);accepted=true;}
                    else stopped=true;
                    Monitor.Pulse(pending);
                }
            }
            if(replaced!=null)replaced.Complete(false);
            if(!accepted)item.Complete(false);
            return accepted;
        }
        public void Discard(byte type,int slot=-1){
            List<Item> removed=null;
            lock(pending){
                for(int i=pending.Count-1;i>=0;i--){
                    var item=pending[i];
                    if(item.Bytes[0]!=type||slot>=0&&item.Bytes[1]!=slot)continue;
                    if(removed==null)removed=new List<Item>();
                    removed.Add(item);pending.RemoveAt(i);
                }
            }
            if(removed!=null)foreach(var item in removed)item.Complete(false);
        }
        public void Stop(){
            lock(pending){stopped=true;Monitor.Pulse(pending);}
        }
        void Drain(){
            try{
                while(true){
                    Item item;
                    lock(pending){
                        while(!stopped&&pending.Count==0)Monitor.Wait(pending);
                        if(stopped)return;
                        item=pending[0];pending.RemoveAt(0);
                    }
                    bool written=false;
                    try{
                        if(item.Current==null||item.Current())written=owner.WriteFrame(item.Bytes,item.Queued);
                    }finally{item.Complete(written);}
                }
            }catch(Exception e){Debug.WriteLine(e.GetType().Name);}
            finally{
                Stop();
                owner.Dispose();
                // No producer may append once stopped. Detach any queued callbacks.
                Item[] rest;
                lock(pending){rest=pending.ToArray();pending.Clear();}
                foreach(var item in rest)item.Complete(false);
            }
        }
    }
}
