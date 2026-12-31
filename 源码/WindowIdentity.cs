using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Squad {
    // Query just the target PID, never cache a positive match. No read/write
    // access to process memory and no fallback to a broader permission.
    internal static class WindowIdentity {
        const uint LimitedQuery=0x1000;
        [DllImport("kernel32.dll",SetLastError=true)]
        static extern SafeProcessHandle OpenProcess(uint access,bool inherit,uint pid);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern bool QueryFullProcessImageName(SafeProcessHandle process,uint flags,StringBuilder path,ref int size);
        [DllImport("kernel32.dll",SetLastError=true)]
        static extern bool GetProcessTimes(SafeProcessHandle process,out long created,out long exit,out long kernel,out long user);

        static string ReadName(SafeProcessHandle process){
            int size=512;
            var name=new StringBuilder(size);
            if(!QueryFullProcessImageName(process,0,name,ref size)){
                if(Marshal.GetLastWin32Error()!=122)return "";
                size=32768;name=new StringBuilder(size);
                if(!QueryFullProcessImageName(process,0,name,ref size))return "";
            }
            return Path.GetFileName(name.ToString());
        }
        internal static bool MatchesGame(string name){
            return String.Equals(name,"EscapeFromTarkov.exe",StringComparison.OrdinalIgnoreCase);
        }
        public static bool IsGame(uint pid){
            if(pid==0)return false;
            using(var process=OpenProcess(LimitedQuery,false,pid)){
                return !process.IsInvalid&&MatchesGame(ReadName(process));
            }
        }
        public static bool Describe(uint pid,out string application,out long started){
            application="";started=0;
            if(pid==0)return false;
            using(var process=OpenProcess(LimitedQuery,false,pid)){
                long exit,kernel,user;
                if(process.IsInvalid||!GetProcessTimes(process,out started,out exit,out kernel,out user)||exit!=0)return false;
                application=Path.GetFileNameWithoutExtension(ReadName(process));
                return !String.IsNullOrEmpty(application);
            }
        }
        public static bool StillRunning(uint pid,long started){
            if(pid==0||started<=0)return false;
            using(var process=OpenProcess(LimitedQuery,false,pid)){
                long actual,exit,kernel,user;
                return !process.IsInvalid&&GetProcessTimes(process,out actual,out exit,out kernel,out user)&&actual==started&&exit==0;
            }
        }
    }
}
