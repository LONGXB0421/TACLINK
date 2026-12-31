using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Collections.Generic;
namespace Squad {
    class TeamTest {
        static readonly string Output=Environment.GetEnvironmentVariable("TEMP2")??AppDomain.CurrentDomain.BaseDirectory;
        static void Check(bool pass,string label){
            if(!pass){Console.Error.WriteLine("FAIL "+label);throw new Exception(label);}
            Console.WriteLine("PASS "+label);
        }
        static double X(object[] p){return Convert.ToDouble(p[1]);}
        static double Z(object[] p){return Convert.ToDouble(p[2]);}
        static object[] Spot(int map,string label){return MapView.For(map).Info.pts.Single(p=>(string)p[0]==label);}
        static bool Inside(double[] shape,double x,double z){
            bool yes=false;
            for(int i=0,j=shape.Length-2;i<shape.Length;j=i,i+=2){
                if((shape[i+1]>z)!=(shape[j+1]>z)&&x<(shape[j]-shape[i])*(z-shape[i+1])/(shape[j+1]-shape[i+1])+shape[i])yes=!yes;
            }
            return yes;
        }
        static double[][] Rings(MapView view,string layer){
            return view.Layers.Single(x=>x.Name==layer).Rings.Select(a=>a.SelectMany(q=>new[]{(double)q.X,q.Y}).ToArray()).ToArray();
        }
        static void Dorms(){
            // Door centres in world coordinates, rounded to centimetres. Geographical
            // spot checks, independent from the outline drawing. See map attribution.
            double[][] three={
              new[]{193.96,174.82},new[]{179.28,174.81},new[]{177.48,178.49},new[]{180.67,183.72},
              new[]{194.79,174.55},new[]{176.04,150.27},new[]{173.38,150.36},new[]{176.04,150.27},
              new[]{177.47,178.49},new[]{174.54,157.46},new[]{177.98,165.39},new[]{175.73,149.35},
              new[]{178.11,183.75},new[]{190.21,175.35}
            };
            double[][] two={new[]{233.55,159.70},new[]{230.64,138.67},new[]{227.88,135.61},
                new[]{231.09,159.44},new[]{230.10,134.91},new[]{225.52,138.37}};
            double[] high={3.8,6.8,6.8,6.8,.8,3.8,3.8,6.8,.8,6.9,3.9,.8,3.8,3.9};
            int[] rooms={2,3,3,3,1,2,2,3,1,3,2,1,2,2};
            Check(Enumerable.Range(0,three.Length).All(i=>FloorGuide.At(1,three[i][0],high[i],three[i][1])==rooms[i]+"楼")&&
                Enumerable.Range(0,two.Length).All(i=>FloorGuide.At(1,two[i][0],i==1?3.9:.9,two[i][1])==(i==1?"2楼":"1楼")),
                "20 customs lock heights matched in both buildings");
            var shapes=Rings(MapView.For(1),"structure").Select(a=>a.Select(v=>-v).ToArray()).ToArray();
            var left=shapes.Single(d=>Inside(d,230.5,147.6));var right=shapes.Single(d=>Inside(d,176.9,165.4));
            Check(left!=right&&right.Length>=12&&!Inside(right,193,154)&&Inside(right,193,176),"three-storey wing and open notch");
            Check(three.All(p=>Inside(right,p[0],p[1])&&!Inside(left,p[0],p[1])),"14 three-storey locks inside the correct dorm");
            Check(two.All(p=>Inside(left,p[0],p[1])&&!Inside(right,p[0],p[1])),"6 two-storey locks inside the correct dorm");
            Check(!shapes.Any(d=>Inside(d,206.57,175.26)||Inside(d,205,150)),"courtyard and vehicle stay outside dorms");
            Check(X(Spot(1,"二层宿舍"))<X(Spot(1,"三层宿舍"))&&Z(Spot(1,"二层宿舍"))>Z(Spot(1,"三层宿舍")),"customs two-storey above left of three-storey");
            Check(Z(Spot(1,"停车场"))>Z(Spot(1,"三层宿舍"))&&X(Spot(1,"红厂房"))>X(Spot(1,"大桥")),"customs bridge, red warehouse and car park orientation");
            Check(Z(Spot(9,"国际酒店"))>Z(Spot(9,"纳卡塔尼"))&&X(Spot(9,"泰拉集团"))>X(Spot(9,"融合大厦")),"ground zero alignment");
            Check(X(Spot(8,"办公区"))<X(Spot(8,"医疗帐篷"))&&Z(Spot(8,"3号门"))>Z(Spot(8,"0号门")),"factory alignment");
            Check(X(Spot(10,"停车场"))<X(Spot(10,"库房")),"laboratory alignment");
            Check(X(Spot(5,"直升机"))>X(Spot(5,"火车站"))&&Z(Spot(5,"大圆球"))<Z(Spot(5,"直升机")),"reserve alignment");
            Check(X(Spot(12,"01 门"))>X(Spot(12,"03 门"))&&Z(Spot(12,"04 门"))<Z(Spot(12,"01 门")),"labyrinth alignment");
        }
        static bool Cover(int id,string layer,double x,double z){
            var view=MapView.For(id);int count=0;
            foreach(var ring in Rings(view,layer))if(Inside(ring,view.X(x,z),view.Z(x,z)))count++;
            return (count&1)!=0;
        }
        static void Landmarks(){
            // Probe coordinates are in game metres. A labelled yard may be road surface
            // even though the nearest building has the same name.
            Check(Cover(1,"lane",206.57,175.26)&&!Cover(1,"lane",205,150),"dorm access road and courtyard are distinct");
            Check(Cover(1,"water",-75,-12)&&Cover(1,"water",-82,43)&&Cover(1,"lane",-71,7.43)&&!Cover(1,"water",-71,7.43),"customs bridge crosses water between both banks");
            Check(Cover(1,"structure",-211.84,-121.53)&&Cover(1,"structure",202.62,-130.8),"customs red warehouse and fortress");
            var gz=Data.Maps[8];
            Check(gz.pts.Take(7).All(o=>Cover(9,"structure",X(o),Z(o)))&&Cover(9,"slab",X(gz.pts[7]),Z(gz.pts[7])),"ground zero seven building anchors and parking apron");
            Check(Cover(5,"lane",-125.95,33.3)&&Data.Maps[4].rotation==165,"reserve rotor court and chart bearing");
            // The reference centres are independent of the grid settings in the app.
            var anchors=new[]{
                new[]{1d,239.99,50.35,1120.02,700.70,4},new[]{2d,-204.83,-353.27,1575.66,267.46,4},
                new[]{3d,22.52,-28.01,1154.96,1783.98,4},new[]{4d,-250.37,-76.67,820.37,373.33,4},
                new[]{5d,-125.95,33.3,860.55,519.13,4},new[]{6d,-67.47,106.82,794.94,834.08,4},
                new[]{7d,-65.44,-582.73,615.44,467.27,4},new[]{8d,21.65,39.32,406.8,633.5,2},
                new[]{9d,106.25,-107.72,387.5,84.56,4},new[]{10d,-232.75,-405.26,557.4,542.5,2},
                new[]{11d,132.95,-56.25,660.1,1047.5,4},new[]{12d,-31.01,58.91,1074.1,291.9,2},
                new[]{13d,-0.07,-8.64,1501.75,2484,2}};
            foreach(var point in anchors){
                var view=MapView.For((int)point[0]);
                var grid=view.Info.grid;
                var x=(grid[0]+view.X(point[1],point[2])*grid[2])/point[5];
                var y=(grid[1]-view.Z(point[1],point[2])*grid[2])/point[5];
                Check(Math.Abs(x-point[3])<.04&&Math.Abs(y-point[4])<.04,"world to chart control point "+view.Info.name);
            }
        }
        static void FloorChecks(){
            var all=Data.Maps.SelectMany(m=>FloorGuide.Areas(m.id)).ToArray();
            Check(all.Select(a=>a.map).Distinct().Count()==9&&all.All(a=>a.box.Length==4&&
                a.box[0]<a.box[1]&&a.box[2]<a.box[3]&&a.bands.Length>0&&
                a.bands.All(b=>b.high-b.low>.4&&b.label.Length>0&&b.label.Length<=3)&&
                (a.rings==null||a.rings.All(r=>r.Length>=6&&r.Length%2==0))),
                "floor data structure and compact labels for nine maps");
            foreach(var region in all){
                var b=region.box;bool hit=false;
                for(int i=0;i<31&&!hit;i++)for(int j=0;j<31&&!hit;j++){
                    double x=b[0]+(b[1]-b[0])*(i+.5)/31,z=b[2]+(b[3]-b[2])*(j+.5)/31;
                    if(!region.Contains(x,z))continue;
                    hit=region.bands.All(band=>FloorGuide.At(region.map,x,(band.low+band.high)*.5,z)==band.label);
                }
                if(!hit)throw new Exception("unreachable floor zone "+region.name);
            }
            Check(true,all.Length+" floor regions and "+all.Sum(a=>a.bands.Length)+" reachable height bands");
            double[,] resort={
                {-323.6,-2.7,-80.0,1},{-189.2,-2.7,-85.5,1},{-333.8,-2.7,-80.0,1},{-157.4,-2.7,-85.5,1},
                {-285.8,3.0,-92.9,3},{-229.6,0.1,-92.9,2},{-142.6,3.0,-79.9,3},{-229.2,3.0,-100.2,3},
                {-165.5,0.1,-84.5,2},{-303.4,3.0,-81.5,3},{-285.8,0.1,-92.9,2},{-166.7,0.1,-80.9,2},
                {-313.9,3.0,-84.5,3},{-179.4,0.1,-80.9,2},{-351.9,0.1,-84.5,2},{-357.3,3.0,-79.9,3},
                {-318.0,3.0,-84.5,3},{-294.4,3.0,-92.9,3},{-323.4,3.0,-80.9,3},{-216.9,3.0,-92.9,3},
                {-343.4,0.1,-84.5,2},{-142.6,0.2,-79.9,2},{-174,0.1,-84.5,2},{-221.1,0.1,-92.9,2},
                {-161.3,0.1,-84.5,2},{-170.8,0.1,-80.9,2},{-281.7,0.1,-92.9,2}
            };
            Check(Enumerable.Range(0,resort.GetLength(0)).All(i=>FloorGuide.At(4,resort[i,0],resort[i,1],resort[i,2])==resort[i,3]+"楼"),
                "27 resort east and west wing lock elevations");
            Check(FloorGuide.At(1,177,.8,158)=="1楼"&&FloorGuide.At(1,177,3.8,158)=="2楼"&&
                FloorGuide.At(1,177,6.8,158)=="3楼"&&FloorGuide.At(1,230,6.8,151)==""&&
                FloorGuide.At(1,230,3.9,151)=="2楼","different levels and separate dorm contours");
            Check(new[]{2.5,2.7,2.9,5.7,6.2,6.5,6.7,9.5}.All(y=>FloorGuide.At(1,177,y,158)=="")&&
                FloorGuide.At(1,203,.9,123)==""&&FloorGuide.At(1,205,4,150)==""&&FloorGuide.At(1,193,6.8,154)==""&&
                FloorGuide.At(4,-250,3,-86)==""&&FloorGuide.At(4,-197,-6,-80)=="地下",
                "no guess in yards, open notches, stairs, conflicting bands or roofs");
            Check(FloorGuide.At(2,20,22,-60)=="车库"&&FloorGuide.At(2,20,28,-60)=="2楼"&&
                FloorGuide.At(2,20,37.5,-60)=="3楼"&&FloorGuide.At(2,-204,22,-353)=="",
                "mall follows the existing garage and storey numbering");
            Check(FloorGuide.At(5,-134,-2.1,-12)=="2楼"&&FloorGuide.At(5,-170,-2.4,34)=="2楼"&&
                FloorGuide.At(5,-167,.5,34)=="3楼"&&FloorGuide.At(5,-157,-8.2,72)=="地下"&&
                FloorGuide.At(5,-2,23.4,174)=="2楼"&&FloorGuide.At(6,-168,7.1,230)=="2楼",
                "reserve unrotated zones, bunker, dome and streets building");
            Check(FloorGuide.At(8,29,9.1,36)=="3楼"&&FloorGuide.At(8,-20,-1.5,44)=="地道"&&
                FloorGuide.At(9,107,13.5,50.6)=="车库"&&FloorGuide.At(9,-18,30.7,58.5)=="2楼"&&
                FloorGuide.At(9,120.1,25.4,149.4)=="1楼"&&FloorGuide.At(9,58.2,24.5,172.4)=="1楼",
                "factory tiers and four ground zero locks");
            Check(FloorGuide.At(10,-160,-4,-355)=="技术层"&&FloorGuide.At(10,-160,1.4,-355)=="1楼"&&
                FloorGuide.At(10,-160,5.2,-355)=="2楼"&&FloorGuide.At(13,-7.7,27.5,42.4)=="3层"&&
                FloorGuide.At(13,0,11,20)==""&&FloorGuide.At(13,0,38,20)=="",
                "lab technical level and ambiguous or closed icebreaker decks");
            Check(new[]{0,3,7,11,12,14}.All(id=>FloorGuide.At(id,1,3,4)=="")&&
                FloorGuide.At(1,double.NaN,4,148)==""&&FloorGuide.At(1,230,double.NaN,148)==""&&
                FloorGuide.At(8,-9000,1,0)=="","invalid and unsupported locations have no tag");
            var layer=Roster(1);
            foreach(bool yaw in new[]{false,true}){
                var bytes=new Fix{X=177,Y=6.8,Z=158,Yaw=25}.Encode(1,1,130,555,yaw);
                bytes[1]=2;
                var dto=Fix.Unwrap(bytes);
                Check(bytes.Length==(yaw?16:14)&&layer.Update(dto,50000,true)&&layer.FloorForTest(2)=="3楼"&&
                    !Data.Json(dto).Contains("floor"),"floor is display-only on "+bytes.Length+" byte packet");
            }
            layer.RoomChanged();
            var timer=System.Diagnostics.Stopwatch.StartNew();
            int matches=0;
            for(int i=0;i<50000;i++)if(FloorGuide.At(1,177,6.8,158)=="3楼")matches++;
            timer.Stop();
            Check(matches==50000,"repeatable position inference");
            Console.WriteLine("METRIC floor lookup 50000 calls {0:F2} ms",timer.Elapsed.TotalMilliseconds);
        }
        static void MeasureOverlay(){
            var roster=Roster(1);
            Add(roster,1,1,203,.9,123,335,400);Add(roster,2,1,230,3.9,151,253,2260);Add(roster,3,1,177,6.8,158,120,6300);
            var bounds=new OverlaySettings().TeamDestination(new Rectangle(0,0,1920,1080),3,Rectangle.Empty);
            using(var bmp=new Bitmap(bounds.Width,bounds.Height))
            using(var g=Graphics.FromImage(bmp)){
                var watch=new System.Diagnostics.Stopwatch();var samples=new List<double>();
                for(int pass=0;pass<2;pass++){
                    samples.Clear();long now=50000;
                    for(int i=0;i<=30;i++){
                        if(pass!=0)Add(roster,1,1,203+i*.3,.9,123+i*.5,335,400);
                        if(i>0)now=pass==0?roster.NextChange(now):50000+100*i;
                        watch.Restart();
                        roster.Draw(g,bmp.Size,now,true,true);
                        watch.Stop();if(i>0)samples.Add(watch.Elapsed.TotalMilliseconds);
                    }
                    samples.Sort();
                    Console.WriteLine("METRIC map={0} ms median={1:F2} p95={2:F2}",pass==0?"age":"movement",samples[14],samples[28]);
                }
            }
            roster.RoomChanged();
        }
        static TeamLayer Roster(int map,int self=1){
            var team=new TeamLayer();
            var n=new[]{"侦察员","阿澈","大熊","很长的本机测试昵称甲","猎鹰"};
            team.Update(new{kind="roster",slot=self,map=map,epoch=1,members=n.Select((name,i)=>new{id=i+1,name=name,enabled=true}).ToArray()},50000,true);
            return team;
        }
        static bool Add(TeamLayer t,int id,int m,double x,double y,double z,double? yaw,int age){
            return t.Update(new{kind="point",id=id,map=m,epoch=1,x=x,y=y,z=z,yaw=yaw,age=age},50000,true);
        }
        static void Render(TeamLayer team,int width,bool map,bool near,string name){
            int height=map&&team.Count>0?OverlaySettings.ChartHeight(width):Math.Max(team.Count,1)*OverlaySettings.TeamRow(width)+8;
            using(var bmp=new Bitmap(width,height))
            using(var g=Graphics.FromImage(bmp)){
                team.Draw(g,bmp.Size,50000,map,near);
                if(name!=null)bmp.Save(Path.Combine(Output,name+".png"),ImageFormat.Png);
            }
        }
        static byte[] Raster(TeamLayer t,int width,long time,bool map,bool near){
            using(var image=new Bitmap(width,Math.Max(240,width*3/4)))
            using(var g=Graphics.FromImage(image))
            using(var data=new MemoryStream()){
                t.Draw(g,image.Size,time,map,near);image.Save(data,ImageFormat.Png);
                return data.ToArray();
            }
        }
        static void CheckCache(){
            // Compare a long-lived overlay against a cold render including all geometry.
            // Same timestamps, different stale state, height only, panning, new viewport,
            // zoom out, far jump, list mode, and then resuming the near view.
            int checks=0;
            foreach(var map in Data.Maps){
                var live=Roster(map.id);
                for(int pass=0;pass<11;pass++){
                    var cold=Roster(map.id);cold.IncludeAllPaths=true;
                    var mark=map.pts[pass>=7?map.pts.Length-1:0];
                    double x=X(mark)+(pass==5?6:0),z=Z(mark),height=pass>=3?8:1;
                    int w=pass==6?318:460;
                    long now=pass==1?51987:pass==2?65000:50000;
                    foreach(var frame in new[]{live,cold}){
                        Add(frame,1,map.id,x,1,z,pass==4?170:5,0);
                        Add(frame,2,map.id,x+7,height,z+18,35,pass==2?0:100);
                        if(pass==10)frame.Remove(1);
                    }
                    var a=Raster(live,w,now,pass!=9,pass!=8);
                    var b=Raster(cold,w,now,pass!=9,pass!=8);
                    if(!a.SequenceEqual(b))throw new Exception("partial redraw changed pixels on map "+map.id+" case "+pass);
                    cold.RoomChanged();checks++;
                }
                live.RoomChanged();
            }
            Check(checks==143,"143 fresh vs cached pixel comparisons on 13 maps");
        }
        static void ClockChecks(){
            int cases=0;
            foreach(bool map in new[]{false,true})foreach(int w in new[]{272,308,460,544,760}){
                var layer=Roster(1);
                for(int n=1;n<=3;n++)Add(layer,n,1,n==1?203:n==2?230:177,n==1?.9:n==2?3.9:6.8,n==1?123:n==2?151:158,n*42,173*n);
                foreach(int at in new[]{0,482,830,9750,9850,14250,14680,15160,99200,99750,153700,179100,200,9999,1}){
                    var cached=Raster(layer,w,50000+at,map,true);
                    var fresh=Roster(1);
                    for(int n=1;n<=3;n++)Add(fresh,n,1,n==1?203:n==2?230:177,n==1?.9:n==2?3.9:6.8,n==1?123:n==2?151:158,n*42,173*n);
                    var full=Raster(fresh,w,50000+at,map,true);fresh.RoomChanged();
                    if(!cached.SequenceEqual(full)){
                        Console.Error.WriteLine("Clock mismatch width={0} map={1} time={2}",w,map,at);
                        throw new Exception("clock pixels differ");
                    }
                    cases++;
                }
                layer.RoomChanged();
            }
            Check(cases==150,"150 clock and reset pixel comparisons at five widths in list and map modes");
        }
        static void PinChecks(){
            var t=Roster(1);
            Add(t,1,1,203,.9,123,335,400);Add(t,2,1,230,3.9,151,253,2260);Add(t,3,1,177,6.8,158,120,6300);
            var screen=new Rectangle(0,0,1920,1080);
            var mapConfig=new OverlaySettings{MiniMap=true,TeamSize=24};
            Check(Enumerable.Range(1,5).All(n=>mapConfig.TeamDestination(screen,n,Rectangle.Empty).Height==258),
                "one through five players share the same chart-only 460 by 258 viewport");
            var first=Raster(t,544,50000,true,true);var pins=t.PinsForTest;
            Check(pins[0].floor.Width==0&&pins[1].floor.Width>0&&pins[2].floor.Width>0&&
                pins.All(p=>p.clock.Left>p.centre.X&&p.floor.Right<p.centre.X&&p.caption.Bottom<p.centre.Y)&&pins.All(p=>!p.Shifted),
                "names above, floor | marker | seconds, no lower list or shift in the three person sample");
            var nine=Raster(t,544,53699,true,true);var next=Raster(t,544,53700,true,true);
            Check(!nine.SequenceEqual(next)&&ReferenceEquals(pins,t.PinsForTest),
                "9 to 10 seconds does not rebuild the map or shift badges");
            var last=Raster(t,544,143699,true,true);pins=t.PinsForTest;
            var hundred=Raster(t,544,143700,true,true);
            Check(!last.SequenceEqual(hundred)&&ReferenceEquals(pins,t.PinsForTest),
                "99 to 100 seconds changes text inside cached layout");
            Add(t,3,1,177,3.8,158,120,6300);var downstairs=Raster(t,544,50000,true,true);
            Check(!first.SequenceEqual(downstairs)&&t.FloorForTest(3)=="2楼","vertical-only movement repaints level");
            Add(t,3,1,177,6.8,158,120,6300);
            Raster(t,1460,50000,true,true);
            Check(first.SequenceEqual(Raster(t,544,50000,true,true)),"full size to cached preview restores original scale and clocks");
            t.RoomChanged();
            var crowded=Roster(1);
            for(int i=1;i<=5;i++)Add(crowded,i,1,177,i==1?.9:i%2==0?3.9:6.8,158,72*i,35900*i);
            Render(crowded,272,true,true,"taclink-floor-crowd");
            Render(crowded,460,true,true,"taclink-floor-stack");
            Render(crowded,272,false,false,"taclink-floor-list");
            crowded.RoomChanged();
            var random=new Random(23167);
            int cases=0;
            foreach(int w in new[]{272,280,308,320,360,375,460,544,760}){
                float radius=Math.Max(8.5f,Math.Min(13,w/51f)),size=Math.Max(11.5f,Math.Min(15,w/40f));
                int bottom=OverlaySettings.ChartHeight(w)-(int)Math.Ceiling(Math.Max(11,Math.Min(15,w/42f))*1.5f)-4;
                for(int n=0;n<2000;n++){
                    var layout=new TeamLayer.Pin[5];
                    float cx=(float)random.NextDouble()*w,cy=(float)random.NextDouble()*bottom;
                    for(int i=0;i<layout.Length;i++){
                        var sample=new TeamLayer.Coordinate{yaw=random.Next(360),floor=n%4==0?"技术层":(i+1)+"楼"};
                        float x=n%3==0?cx:n%3==1?cx+random.Next(-21,22):random.Next(w);
                        float y=n%3==0?cy:n%3==1?cy+random.Next(-31,32):random.Next(bottom);
                        layout[i]=TeamLayer.PlacePin(sample,new PointF(x,y),layout,i,radius,size,w,bottom);
                    }
                    TeamLayer.FitCrowd(layout,w,bottom);
                    for(int i=0;i<layout.Length;i++){
                        var pin=layout[i];var box=pin.box;
                        if(box.Left<0||box.Top<0||box.Right>w||box.Bottom>bottom||
                           pin.floor.Right>=pin.centre.X||pin.clock.Left<=pin.centre.X||
                           !box.Contains(pin.clock)||!box.Contains(pin.floor)||!box.Contains(pin.caption)||pin.caption.Bottom>=pin.centre.Y)
                            throw new Exception("pin clipped "+w+" "+n);
                        for(int j=0;j<i;j++)if(box.IntersectsWith(layout[j].box))
                            throw new Exception("pin collision "+w+" "+n);
                    }
                    cases++;
                }
            }
            Check(cases==18000,"18000 five-person compact, overlapping and edge cases");
        }
        static void DrawSamples(){
            var t=Roster(1);Render(t,272,true,true,"waiting");
            Add(t,1,1,203,.9,123,335,400);Add(t,2,1,230,3.9,151,253,2260);Add(t,3,1,177,6.8,158,120,6300);
            Render(t,544,true,true,"taclink-team-hud");
            Render(t,460,true,true,"team-hud-1080");
            Render(t,308,true,true,"team-hud-720");
            Render(t,360,false,false,"team-hud-list");
            Check(t.Count==3&&t.NextChange(50000)==50600,"team overlay follows individual sample ages");
            t.Remove(1);Render(t,375,true,true,"team-hud-receive");
            t.Expire(223700);Check(t.Count==1,"expired positions removed individually");
            t.Expire(228000);Check(t.Count==0,"three-minute expiration");
            int rev=t.Revision;
            t.Update(new{kind="roster",map=2,slot=1,epoch=2,members=new[]{new{id=1,name="我",enabled=true}}},228000,true);
            Check(t.Revision>rev&&!Add(t,1,1,5,5,5,null,300)&&t.Count==0,"map change invalidates old coordinates");
            foreach(var m in Data.Maps){
                var team=Roster(m.id,5);var spot=m.pts.First();
                for(int j=1;j<=5;j++)Add(team,j,m.id,X(spot),10+j,Z(spot),j==4?(double?)null:j*30,j==3?17000:145*j);
                Render(team,272,true,true,m.id==1?"team-overlap":null);
                Render(team,460,true,false,"team-world-"+m.id);
                Render(team,760,true,true,null);Render(team,272,false,true,null);
                Check(team.Count==5,"map "+m.id+" five coincident players and four layouts");
            }
        }
        static void CheckLayouts(){
            foreach(var area in new[]{new Rectangle(-2560,-1440,2560,1440),new Rectangle(0,0,1280,720),new Rectangle(20,30,1920,1080),new Rectangle(0,0,3840,2160),new Rectangle(-100,50,3440,1440)}){
                foreach(string corner in new[]{"auto","tl","tr","bl","br","free"})
                foreach(bool large in new[]{true,false})
                foreach(int count in new[]{0,1,3,5})
                foreach(bool map in new[]{true,false})
                foreach(int width in new[]{16,24,38}){
                    var s=new OverlaySettings{TeamSize=width,TeamCorner=corner,TeamX=10000,TeamY=10000,MiniMap=map};
                    Rectangle board=s.Destination(area,large);
                    Rectangle team=s.TeamDestination(area,count,board);
                    if(team.IsEmpty||!area.Contains(team)||board.IntersectsWith(team))throw new Exception("collision "+area+" "+board+" "+team+" "+corner);
                    if(map&&count>0&&team.Height!=OverlaySettings.ChartHeight(team.Width))throw new Exception("roster height in map mode");
                    if(count==0&&team.Height>50)throw new Exception("empty team too tall");
                    if(corner=="free"){
                        var plain=s.TeamDestination(area,count,Rectangle.Empty);
                        if(plain.Bottom!=area.Bottom||plain.Right!=area.Right)throw new Exception("free position is not restored");
                    }
                }
                Check(true,"bounded layouts + avoidance "+area.Size);
            }
            Check(new OverlaySettings().TeamDestination(new Rectangle(0,0,600,300),5,new Rectangle(0,0,600,300)).IsEmpty,"hide instead of occluding report with no free space");
            var defaults=OverlaySettings.Read(new Dictionary<string,object>());
            Check(!defaults.TeamHold&&defaults.TeamNear&&defaults.MiniMap&&defaults.TeamOpacity==85&&defaults.TeamSize==24&&defaults.Codes["mates"]==117,"legacy preferences use F6 toggle and separate defaults");
        }
        static void Main(){
            Check(Data.Maps.Length==13,"13 offline maps");
            foreach(var m in Data.Maps){
                var view=MapView.For(m.id);
                bool valid=m.pts.Length>=5&&m.pts.All(p=>Data.Fits(m.id,X(p),Z(p)))&&m.pts.Select(p=>(string)p[0]).Distinct().Count()==m.pts.Length;
                var grid=m.grid;
                var source=new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<Dictionary<string,int[][]>>(Data.Resource("terrain"+m.id));
                valid&=grid.Length==5&&grid[2]>0&&source.ContainsKey("ground")&&source.ContainsKey("wall");
                valid&=view.Layers.Length==source.Count;
                foreach(var pair in source){
                    foreach(var a in pair.Value){
                        valid&=a.Length%2==0&&a.Length>=6;
                        for(int j=0;j<a.Length;j+=2)valid&=a[j]>=0&&a[j]<=grid[3]&&a[j+1]>=0&&a[j+1]<=grid[4];
                    }
                }
                Check(valid,"calibrated terrain and valid world labels "+m.name);
                var bounds=view.Info.bounds;
                Check(view.Info.pts.All(p=>X(p)>=bounds[0]&&X(p)<=bounds[1]&&Z(p)>=bounds[2]&&Z(p)<=bounds[3]),"no clipped landmark centres "+m.id);
                foreach(double degrees in new[]{0d,45,90,179,225,270,350}){
                    var a=degrees*Math.PI/180;
                    var point=new TeamLayer.Coordinate{x=Math.Sin(a)*70,z=Math.Cos(a)*70,yaw=degrees};
                    var screen=view.Rotate(point);double b=screen.yaw.Value*Math.PI/180;
                    if(Math.Abs(screen.x-Math.Sin(b)*70)>1e-6||Math.Abs(screen.z-Math.Cos(b)*70)>1e-6||point.yaw!=degrees)throw new Exception("coordinate and heading rotation diverged");
                }
            }
            Check(true,"screen projection preserves distance and rotates headings consistently for 13 maps");
            Dorms();Landmarks();FloorChecks();CheckLayouts();DrawSamples();PinChecks();MeasureOverlay();CheckCache();ClockChecks();
        }
    }
}
