using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace Squad {
    internal sealed class FileMark {
        public string Leaf;
        public ulong Identity;
        public uint Volume;
        public long Length, LastWrite, Birth;
        [StructLayout(LayoutKind.Sequential)]
        struct Info {
            public uint Attr;
            public System.Runtime.InteropServices.ComTypes.FILETIME Created,Accessed,Written;
            public uint Drive,Hi,Lo,Links,IndexHi,IndexLo;
        }
        [DllImport("kernel32.dll",SetLastError=true)]
        static extern bool GetFileInformationByHandle(SafeFileHandle file,out Info info);
        static long Time(System.Runtime.InteropServices.ComTypes.FILETIME t){return ((long)(uint)t.dwHighDateTime<<32)|(uint)t.dwLowDateTime;}
        internal static bool PlainDirectory(string path){
            try{
                if(string.IsNullOrWhiteSpace(path)||!Path.IsPathRooted(path)||path.StartsWith(@"\\",StringComparison.Ordinal))return false;
                string real=Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar);
                string root=Path.GetPathRoot(path);
                string workspace=Path.Combine(root,"Codex");
                string backup=Path.Combine(workspace,"备份");
                if(real.Length<4||real.Equals(workspace,StringComparison.OrdinalIgnoreCase)
                  ||real.StartsWith(backup+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)
                  ||real.Equals(backup,StringComparison.OrdinalIgnoreCase))return false;
                if(new DriveInfo(root).DriveType!=DriveType.Fixed||!Directory.Exists(real))return false;
                for(var d=new DirectoryInfo(real);d!=null;d=d.Parent)if((d.Attributes&FileAttributes.ReparsePoint)!=0)return false;
                return true;
            }catch{return false;}
        }
        public bool Same(FileMark other){
            return other!=null&&Identity==other.Identity&&Volume==other.Volume&&Length==other.Length
                &&LastWrite==other.LastWrite&&Birth==other.Birth&&String.Equals(Leaf,other.Leaf,StringComparison.Ordinal);
        }
        // A read handle is acquired only for identity, time, size and write completion.
        // No image byte is read or decoded.
        public static FileMark TryGet(string dir,string leaf,DateTime notBefore){
            try{
                Fix unused;
                if(!PlainDirectory(dir)||string.IsNullOrEmpty(leaf)||leaf!=Path.GetFileName(leaf)||leaf.Contains(":")||!Fix.Parse(leaf,out unused))return null;
                string path=Path.Combine(dir,leaf);
                FileAttributes deny=FileAttributes.ReparsePoint|FileAttributes.Directory|FileAttributes.System|FileAttributes.Hidden|FileAttributes.ReadOnly;
                if((File.GetAttributes(path)&deny)!=0)return null;
                using(var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.None)){
                    Info inf;
                    if(!GetFileInformationByHandle(f.SafeFileHandle,out inf)||inf.Links!=1||inf.Hi!=0||inf.Lo<1||inf.Lo>200*1024*1024||
                       ((FileAttributes)inf.Attr&deny)!=0||(inf.IndexHi==0&&inf.IndexLo==0))return null;
                    var item=new FileMark{Leaf=leaf,Volume=inf.Drive,Length=inf.Lo,Identity=((ulong)inf.IndexHi<<32)|inf.IndexLo,
                        Birth=Time(inf.Created),LastWrite=Time(inf.Written)};
                    long now=DateTime.UtcNow.AddMilliseconds(150).ToFileTimeUtc();
                    if(item.Birth<notBefore.ToFileTimeUtc()||item.LastWrite<notBefore.ToFileTimeUtc()||item.LastWrite>now||item.Birth>now)return null;
                    return item;
                }
            }catch{return null;}
        }
    }

    internal static class Recoverable {
        // Windows Shell IFileOperation v-table. Only the recycle path is used.
        [ComImport,Guid("947AAB5F-0A5C-4C13-B4D6-4BF7836FC9F8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IOperation {
            void Advise(IntPtr a,out uint cookie);
            void Unadvise(uint cookie);
            void SetOperationFlags(uint flags);
            void SetProgressMessage(IntPtr message);
            void SetProgressDialog(IntPtr dlg);
            void SetProperties(IntPtr properties);
            void SetOwnerWindow(IntPtr hwnd);
            void ApplyPropertiesToItem(IntPtr item);
            void ApplyPropertiesToItems(IntPtr items);
            void RenameItem(IntPtr item,IntPtr name,IntPtr sink);
            void RenameItems(IntPtr items,IntPtr name);
            void MoveItem(IntPtr item,IntPtr dir,IntPtr name,IntPtr sink);
            void MoveItems(IntPtr items,IntPtr dir);
            void CopyItem(IntPtr item,IntPtr dir,IntPtr name,IntPtr sink);
            void CopyItems(IntPtr items,IntPtr dir);
            void DeleteItem(IntPtr item,IntPtr sink);
            void DeleteItems(IntPtr items);
            void NewItem(IntPtr dst,uint flags,IntPtr name,IntPtr template,IntPtr sink);
            void PerformOperations();
            void GetAnyOperationsAborted([MarshalAs(UnmanagedType.Bool)]out bool aborted);
        }
        [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true,PreserveSig=true)]
        static extern int SHCreateItemFromParsingName(string path,IntPtr binding,ref Guid iid,out IntPtr item);
        public static bool Recycle(string folder,FileMark expected,DateTime since,Func<bool> stillCurrent){
            if(expected==null||Thread.CurrentThread.GetApartmentState()!=ApartmentState.STA||!stillCurrent())return false;
            IntPtr shell=IntPtr.Zero;
            IOperation op=null;
            try{
                if(!expected.Same(FileMark.TryGet(folder,expected.Leaf,since)))return false;
                string path=Path.Combine(folder,expected.Leaf);
                var iid=new Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE");
                if(SHCreateItemFromParsingName(path,IntPtr.Zero,ref iid,out shell)!=0||shell==IntPtr.Zero)return false;
                op=(IOperation)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("3AD05575-8857-4850-9277-11B85BDB8E09")));
                const uint recycleOnly=0x00080000u,earlyFailure=0x00100000u,silent=4u,noConfirmation=16u,noErrorUI=1024u;
                op.SetOperationFlags(recycleOnly|earlyFailure|silent|noConfirmation|noErrorUI);
                op.DeleteItem(shell,IntPtr.Zero);
                if(!expected.Same(FileMark.TryGet(folder,expected.Leaf,since))||!stillCurrent())return false;
                op.PerformOperations();bool aborted;op.GetAnyOperationsAborted(out aborted);
                return !aborted&&!File.Exists(path);
            }catch{return false;}
            finally{
                if(shell!=IntPtr.Zero)Marshal.Release(shell);
                if(op!=null)Marshal.FinalReleaseComObject(op);
            }
        }
    }
}
