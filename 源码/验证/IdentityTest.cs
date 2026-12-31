using System;
using System.Diagnostics;
using System.Text;

namespace Squad {
    static class IdentityTest {
        static void Check(bool ok,string note){if(!ok)throw new Exception(note);Console.WriteLine("PASS "+note);}
        static void Measure(string name,Func<bool> isGame){
            var time=new Stopwatch();double[] ms=new double[81];
            for(int i=0;i<ms.Length;i++){
                time.Restart();
                if(isGame())throw new Exception("本测试程序不能识别为游戏");
                ms[i]=time.Elapsed.TotalMilliseconds;
            }
            Array.Sort(ms);
            Console.WriteLine("METRIC "+name+" p50="+ms[40].ToString("F4")+" ms p95="+ms[76].ToString("F4")+" ms");
        }
        static int Main(){
            Console.OutputEncoding=Encoding.UTF8;
            try{
                using(var self=Process.GetCurrentProcess()){
                    uint pid=(uint)self.Id;string name;long start;
                    Check(WindowIdentity.Describe(pid,out name,out start)&&name==self.ProcessName&&start==self.StartTime.ToFileTimeUtc(),
                        "窗口所属程序和创建时间与系统一致");
                    Check(WindowIdentity.StillRunning(pid,start)&&!WindowIdentity.StillRunning(pid,start+1),
                        "拒绝创建时间不符的进程");
                    Check(!WindowIdentity.IsGame(0)&&!WindowIdentity.IsGame(pid)&&!WindowIdentity.StillRunning(0,start),
                        "无效进程和验证程序均不被视作游戏");
                    Check(WindowIdentity.MatchesGame("escapefromtarkov.EXE")&&!WindowIdentity.MatchesGame("EscapeFromTarkov_BE.exe")&&
                        !WindowIdentity.MatchesGame("EscapeFromTarkov.exe.bak")&&!WindowIdentity.MatchesGame("EscapeFromTarkov.exe.exe"),
                        "游戏文件名须完全匹配，忽略大小写");
                    Measure("legacy_process_name",()=>{
                        using(var process=Process.GetProcessById((int)pid))
                            return process.ProcessName.Equals("EscapeFromTarkov",StringComparison.OrdinalIgnoreCase);
                    });
                    Measure("limited_identity",()=>WindowIdentity.IsGame(pid));
                }
                return 0;
            }catch(Exception ex){Console.WriteLine(ex);return 1;}
        }
    }
}
