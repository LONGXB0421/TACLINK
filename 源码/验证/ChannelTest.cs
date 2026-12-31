using System;
using System.IO;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace Squad {
    static class ChannelTest {
        static void Check(bool ok,string name){if(!ok)throw new Exception(name);Console.WriteLine("PASS "+name);}
        static int Main(){
            Console.OutputEncoding=System.Text.Encoding.UTF8;
            try{Exercise();return 0;}
            catch(Exception ex){Console.WriteLine(ex);return 1;}
        }
        static void Exercise(){
            int buffered=0,received=0;
            byte[] bytes=new byte[ChannelStream.Chunk*(ChannelStream.Window+1)];
            for(int i=0;i<ChannelStream.Window+1;i++)bytes[i*ChannelStream.Chunk]=(byte)i;
            using(var blocked=new ChannelStream(text=>{
                var body=Convert.FromBase64String(text);
                if(body[0]!=buffered||body.Length!=ChannelStream.Chunk)throw new Exception("乱序分片");
                Interlocked.Increment(ref buffered);
            },()=>{})){
                var waiting=Task.Run(()=>blocked.Write(bytes,0,bytes.Length));
                Check(SpinWait.SpinUntil(()=>buffered==ChannelStream.Window,1500)&&!waiting.IsCompleted,
                    "慢通道最多占用自身的分片额度");
                ChannelStream healthy=null;
                using(healthy=new ChannelStream(text=>{Interlocked.Increment(ref received);healthy.Sent();},()=>{})){
                    for(int i=0;i<14;i++)healthy.Write(bytes,0,bytes.Length);
                    Check(received==14*(ChannelStream.Window+1)&&!waiting.IsCompleted,
                        "另一条线路可持续发图，回执不会串到慢通道");
                }
                blocked.Sent();
                Check(waiting.Wait(1800)&&buffered==ChannelStream.Window+1,"收到回执后按原顺序继续");
                var reader=Task.Run(()=>{
                    var buf=new byte[8];
                    return blocked.Read(buf,0,buf.Length)==3&&buf[1]==13;
                });
                blocked.Push(new byte[]{12,13,14});
                Check(reader.Wait(1000)&&reader.Result,"发送拥堵时仍能接收");
                var paused=Task.Run(()=>{
                    try{blocked.Write(bytes,0,1);return false;}catch(IOException){return true;}
                });
                blocked.Dispose();
                Check(paused.Wait(1200)&&paused.Result,"退房主动解除发送等待");
            }
            using(var dead=new ChannelStream(_=>{},()=>{})){
                bool expired=false;
                dead.WriteTimeout=125;
                var time=Stopwatch.StartNew();
                try{dead.Write(bytes,0,bytes.Length);}catch(IOException){expired=true;}
                Check(expired&&time.ElapsedMilliseconds<1750,"分片确认丢失时按时结束本次写入");
            }
        }
    }
}
