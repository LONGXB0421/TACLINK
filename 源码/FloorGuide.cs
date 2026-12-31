using System;
using System.Linq;
using System.Web.Script.Serialization;

namespace Squad {
    // Only local, pre-calibrated parts of the existing map. Match original X/Z
    // before the rendering rotation. Y comes from a camera, not a floor index.
    internal static class FloorGuide {
        internal sealed class Band {
            public double low{get;set;}
            public double high{get;set;}
            public string label{get;set;}
        }
        internal sealed class Zone {
            public int map{get;set;}
            public string name{get;set;}
            public double[] box{get;set;}
            public double[][] rings{get;set;}
            public Band[] bands{get;set;}

            // Treat a rounded 0.1 m edge as outside even when the subtraction
            // differs by a few ULPs. Use the same tolerance in map.js.
            const double Edge=.10000001;
            const double EdgeSquared=Edge*Edge;
            // Points directly on an outline are ambiguous at wire precision.
            // Reject such edges even if they belong to an inner courtyard.
            internal bool Contains(double x,double z){
                if(!(x>box[0]+Edge&&x<box[1]-Edge&&z>box[2]+Edge&&z<box[3]-Edge))return false;
                if(rings==null)return true;
                bool inside=false;
                foreach(double[] ring in rings){
                    int end=ring.Length;
                    for(int i=0,j=end-2;i<end;j=i,i+=2){
                        double ax=ring[j],az=ring[j+1],bx=ring[i],bz=ring[i+1];
                        double dx=bx-ax,dz=bz-az;
                        if((az>z)!=(bz>z)&&x<ax+dx*(z-az)/dz)inside=!inside;
                        if(x<Math.Min(ax,bx)-Edge||x>Math.Max(ax,bx)+Edge||
                           z<Math.Min(az,bz)-Edge||z>Math.Max(az,bz)+Edge)continue;
                        double length=dx*dx+dz*dz;
                        double t=length==0?0:Math.Max(0,Math.Min(1,((x-ax)*dx+(z-az)*dz)/length));
                        double ex=x-ax-t*dx,ez=z-az-t*dz;
                        if(ex*ex+ez*ez<=EdgeSquared)return false;
                    }
                }
                return inside;
            }
        }
        static readonly Lazy<Zone[][]> zones=new Lazy<Zone[][]>(()=>{
            var records=new JavaScriptSerializer().Deserialize<Zone[]>(Data.Resource("floorAtlas"));
            var perMap=records.ToLookup(region=>region.map);
            return Data.Maps.Select(map=>perMap[map.id].ToArray()).ToArray();
        });
        internal static Zone[] Areas(int map){return zones.Value[map-1];}
        internal static string At(int map,double x,double y,double z){
            if(!Data.Fits(map,x,z))return "";
            string result="";
            foreach(var zone in Areas(map)){
                if(!zone.Contains(x,z))continue;
                foreach(var band in zone.bands){
                    // Keep a dead band around level transitions and missing data.
                    if(!(y>band.low+.20000001&&y<band.high-.20000001))continue;
                    if(result!=""&&result!=band.label)return "";
                    result=band.label;
                }
            }
            return result;
        }
    }
}
