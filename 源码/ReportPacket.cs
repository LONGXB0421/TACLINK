using System;
using System.IO;
namespace Squad {
    // A different message type, permission and payload from the 14/16 byte location.
    internal static class ReportPacket {
        public const int MaxJpeg=60000,Prefix=9,Max=MaxJpeg+Prefix;
        public static bool ValidSize(int w,int h){return w==768&&h==432||w==1152&&h==648;}
        public static int Number(byte[] b){return BitConverter.ToInt32(b,2);}
        public static int Age(byte[] b){return b[6]+(b[7]<<8);}
        public static byte[] Build(byte[] image,int id,int elapsed,bool fromVoice){
            if(image==null||image.Length>MaxJpeg||id<=0||elapsed<0||elapsed>2500)throw new InvalidDataException("报点已过时或图片不符合要求");
            var buf=new byte[image.Length+Prefix];buf[0]=0x52;
            Buffer.BlockCopy(BitConverter.GetBytes(id),0,buf,2,4);
            buf[6]=(byte)elapsed;buf[7]=(byte)(elapsed>>8);buf[8]=(byte)(fromVoice?1:0);
            Buffer.BlockCopy(image,0,buf,Prefix,image.Length);
            if(!Valid(buf))throw new InvalidDataException("报点图片无效");
            return buf;
        }
        public static byte[] Undo(int id){
            var b=new byte[6];b[0]=0x55;Buffer.BlockCopy(BitConverter.GetBytes(id),0,b,2,4);return b;
        }
        public static bool Valid(byte[] b){
            if(b==null||b.Length<6||b[1]>5||Number(b)<=0)return false;
            if(b[0]==0x55)return b.Length==6;
            if(b[0]!=0x52||b.Length<160||b.Length>Max||b[8]>1||Age(b)>2500)return false;
            int p=Prefix;
            if(b[p++]!=0xff||b[p++]!=0xd8||b[b.Length-2]!=0xff||b[b.Length-1]!=0xd9)return false;
            bool sizeOK=false;
            while(p+4<b.Length&&b[p++]==0xff){
                byte marker=b[p++];int n=(b[p]<<8)+b[p+1];if(n<2||p+n>=b.Length)return false;
                if(marker==0xc0){
                    if(sizeOK||n!=17||b[p+2]!=8||b[p+7]!=3)return false;
                    int h=(b[p+3]<<8)+b[p+4],w=(b[p+5]<<8)+b[p+6];
                    if(!ValidSize(w,h))return false;
                    sizeOK=true;
                }else if(marker==0xda){
                    if(!sizeOK||n!=12)return false;
                    for(int i=p+n;i<b.Length-2;i++)if(b[i]==255&&b[++i]!=0)return false;
                    return true;
                }else if(marker!=0xc4&&marker!=0xdb&&marker!=0xe0)return false;
                p+=n;
            }
            return false;
        }
    }
}
