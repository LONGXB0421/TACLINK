using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Collections.Generic;
using System.Linq;
using System.Web.Script.Serialization;

namespace Squad {
    // Render-time rotation only. Coordinate validation, bearings and the wire format
    // always use the unrotated data. Do not write projected points back to the roster.
    internal sealed class MapView {
        public readonly Data.MapRecord Info;
        readonly double c,s;
        public readonly string ZAxis;
        static double Snap(double v){return Math.Abs(v)<1e-10?0:Math.Abs(v-1)<1e-10?1:Math.Abs(v+1)<1e-10?-1:v;}
        internal double X(double x,double z){return c*x+s*z;}
        internal double Z(double x,double z){return c*z-s*x;}
        public TeamLayer.Coordinate Rotate(TeamLayer.Coordinate p){
            return new TeamLayer.Coordinate{id=p.id,x=X(p.x,p.z),z=Z(p.x,p.z),y=p.y,at=p.at,floor=p.floor,
                yaw=p.yaw.HasValue?(double?)((p.yaw.Value+Info.rotation)%360):null};
        }
        // The small integer grid has its origin at the upper left. Its scale and
        // anchor are independent of the wire bounds used to validate a live fix.
        public sealed class Paint {
            public string layer{get;set;}
            public string fill{get;set;}
            public string stroke{get;set;}
            public float width{get;set;}
            public string roomFill{get;set;}
            public string roomStroke{get;set;}
            public float roomWidth{get;set;}
        }
        static readonly Paint[] palette=new JavaScriptSerializer().Deserialize<Paint[]>(Data.Resource("terrainPalette"));
        // Project each coordinate once, at the precision GDI+ uses. A chart
        // contains immutable geometry only. The active overlay owns its paths.
        internal sealed class Layer {
            internal readonly string Name;
            internal readonly PointF[][] Rings;
            readonly RectangleF[] boxes;
            internal readonly Color Fill,Stroke;
            internal readonly float Width;
            internal Layer(Paint paint,int[][] input,double[] grid,bool indoor){
                bool alt=indoor&&paint.roomFill!=null;
                Name=paint.layer;
                Fill=ColorTranslator.FromHtml(alt?paint.roomFill:paint.fill);
                Stroke=ColorTranslator.FromHtml(alt?paint.roomStroke:paint.stroke);
                Width=alt?paint.roomWidth:paint.width;
                Rings=new PointF[input.Length][];boxes=new RectangleF[input.Length];
                for(int j=0;j<input.Length;j++){
                    int[] ring=input[j];
                    var points=Rings[j]=new PointF[ring.Length/2];
                    float l=float.MaxValue,r=float.MinValue,b=float.MaxValue,t=float.MinValue;
                    for(int i=0;i<points.Length;i++){
                        float x=(float)((ring[2*i]-grid[0])/grid[2]),z=(float)((grid[1]-ring[2*i+1])/grid[2]);
                        points[i]=new PointF(x,z);
                        l=Math.Min(x,l);r=Math.Max(x,r);b=Math.Min(b,z);t=Math.Max(t,z);
                    }
                    boxes[j]=RectangleF.FromLTRB(l,b,r,t);
                }
            }
            internal GraphicsPath Visible(RectangleF area){
                var result=new GraphicsPath(FillMode.Alternate);
                // Retain whole rings in source order, including holes and any
                // polygon which encloses the viewport with all vertices outside.
                for(int j=0;j<boxes.Length;j++)if(boxes[j].IntersectsWith(area))result.AddPolygon(Rings[j]);
                return result;
            }
        }
        internal readonly Layer[] Layers;
        MapView(Data.MapRecord raw){
            double turn=raw.rotation*Math.PI/180;
            ZAxis=raw.rotation==180?"↓":raw.rotation==270?"←":raw.rotation==90?"→":raw.rotation==0?"↑":"↘";
            c=Snap(Math.Cos(turn));s=Snap(Math.Sin(turn));
            var labels=raw.pts.Select(row=>{
                double x=Convert.ToDouble(row[1]),z=Convert.ToDouble(row[2]);
                return new object[]{row[0],X(x,z),Z(x,z),row.Length>3?row[3]:0};
            }).ToArray();
            var source=new JavaScriptSerializer().Deserialize<Dictionary<string,int[][]>>(Data.Resource("terrain"+raw.id));
            Info=new Data.MapRecord{id=raw.id,name=raw.name,rotation=raw.rotation,pts=labels,
                bounds=raw.frame,grid=raw.grid};
            Layers=palette.Where(p=>source.ContainsKey(p.layer)).Select(p=>new Layer(p,source[p.layer],raw.grid,raw.grid[2]>=20)).ToArray();
        }
        static readonly Lazy<MapView>[] catalog=Data.Maps.Select(raw=>new Lazy<MapView>(()=>new MapView(raw))).ToArray();
        internal static MapView For(int id){return catalog[id-1].Value;}
        // Preparing the current map is independent of screenshot capture and of
        // position upload. The Lazy also serializes a simultaneous first paint.
        static readonly int[] requested=new int[catalog.Length];
        internal static void Warm(int id){
            if(!Data.MapOK(id)||System.Threading.Interlocked.Exchange(ref requested[id-1],1)!=0)return;
            System.Threading.Tasks.Task.Run(()=>For(id));
        }
    }
    // Both the desktop canvas and this native overlay use world (X,Z) for every layer.
    // Ground-level geometry is for orientation. It does not decide which floor a fix is on.
    internal sealed partial class TeamLayer {
        public void WarmChart(){if(team!=null)MapView.Warm(team.map);}
        static Color Ink(int rgb){return Color.FromArgb(255,(rgb>>16)&255,(rgb>>8)&255,rgb&255);}
        static float Limit(float n,float a,float b){return Math.Max(a,Math.Min(b,n));}
        sealed class Projection {
            public readonly Data.MapRecord Info;
            public readonly float Scale;
            readonly double centreX,centreZ;
            readonly float midX,midY;
            public Projection(Data.MapRecord m,Coordinate[] points,int w,int h,bool near){
                Info=m;
                var r=m.bounds;
                double l=r[0],right=r[1],bottom=r[2],top=r[3];
                if(near&&points.Length>0){
                    double margin=Math.Min(34,Math.Max(10,Math.Max(right-l,top-bottom)*.033));
                    l=points.Min(t=>t.x)-margin;right=points.Max(t=>t.x)+margin;
                    bottom=points.Min(t=>t.z)-margin;top=points.Max(t=>t.z)+margin;
                }else foreach(var pt in points){
                    l=Math.Min(l,pt.x);right=Math.Max(right,pt.x);
                    bottom=Math.Min(bottom,pt.z);top=Math.Max(top,pt.z);
                }
                centreX=(l+right)/2;centreZ=(bottom+top)/2;
                midX=w/2f;midY=(h+18-30)/2f;
                Scale=(float)Math.Min(Math.Max(1,w-50)/(right-l),Math.Max(1,h-48)/(top-bottom));
            }
            public float X(double n){return midX+(float)((n-centreX)*Scale);}
            public float Z(double n){return midY-(float)((n-centreZ)*Scale);}
            public double Interval(float px){
                foreach(double step in new double[]{.5,1,2,5,10,20,25,50,100,200,250,500,1000,2000})if(Scale*step>=px)return step;
                return 2000;
            }
            public bool Matches(Projection other){
                return other!=null&&Info==other.Info&&midX==other.midX&&midY==other.midY&&Scale==other.Scale
                    &&centreX==other.centreX&&centreZ==other.centreZ;
            }
            public RectangleF Viewport(int w,int h){
                // Include stroke/antialias margin in screen space.
                return new RectangleF((float)(centreX-(midX+5)/Scale),(float)(centreZ-(h-midY+5)/Scale),
                    (w+10)/Scale,(h+10)/Scale);
            }
            public void Terrain(Graphics g,int w,int h,GraphicsPath[] paths){
                g.Clear(Ink(0x0f1a21));
                double unit=Interval(27);
                double x0=Math.Floor((centreX-midX/Scale)/unit)*unit,z0=Math.Floor((centreZ-(h-midY)/Scale)/unit)*unit;
                using(var grid=new Pen(Ink(0x192932))){
                    for(double x=x0;X(x)<w;x+=unit)g.DrawLine(grid,X(x),0,X(x),h);
                    for(double z=z0;Z(z)>0;z+=unit)g.DrawLine(grid,0,Z(z),w,Z(z));
                }
                var saved=g.Save();
                using(var matrix=new Matrix(Scale,0,0,-Scale,X(0),Z(0)))g.Transform=matrix;
                var layers=MapView.For(Info.id).Layers;
                for(int i=0;i<layers.Length;i++){
                    var path=paths[i];if(path.PointCount==0)continue;
                    var layer=layers[i];
                    using(var brush=new SolidBrush(layer.Fill))
                    using(var pen=new Pen(layer.Stroke,layer.Width*.85f/Scale)){
                        pen.LineJoin=LineJoin.Round;
                        g.FillPath(brush,path);g.DrawPath(pen,path);
                    }
                }
                g.Restore(saved);
            }
        }
        // Age text ticks every second. Reuse the static chart until the viewport
        // changes, retaining only the last map at the size actually shown.
        Projection painted;
        Bitmap terrain,planeImage;
        Coordinate[] planePoints;
        bool planeNear;
        int planeStale,planeHeight;
        TeamState planeRoster;
        GraphicsPath[] localPaths;
        RectangleF coverage;
        int chartId;
        void DropPaths(){
            if(localPaths!=null)foreach(var path in localPaths)if(path!=null)path.Dispose();
            localPaths=null;chartId=0;
        }
#if APP_TESTS
        internal bool IncludeAllPaths {get;set;}
        internal Pin[] PinsForTest{get{return planePins;}}
        internal string FloorForTest(int id){return dots[id].floor;}
#endif
        GraphicsPath[] TerrainPaths(Projection view,int w,int h){
            var area=view.Viewport(w,h);
            if(chartId==view.Info.id&&coverage.Contains(area)&&coverage.Width<=area.Width*3&&coverage.Height<=area.Height*3)
                return localPaths;
            DropPaths();
            // A half-view of slack avoids rebuilding the selection on every step.
            coverage=area;coverage.Inflate(area.Width*.5f,area.Height*.5f);
#if APP_TESTS
            if(IncludeAllPaths)coverage=new RectangleF(-100000,-100000,200000,200000);
#endif
            var layers=MapView.For(view.Info.id).Layers;
            localPaths=new GraphicsPath[layers.Length];
            for(int i=0;i<layers.Length;i++)localPaths[i]=layers[i].Visible(coverage);
            chartId=view.Info.id;
            return localPaths;
        }
        partial void ClearTerrain(){
            DropPaths();
            if(terrain!=null)terrain.Dispose();
            terrain=null;painted=null;
            if(planeImage!=null)planeImage.Dispose();
            planeImage=null;planePoints=null;planeRoster=null;planePins=null;
        }
        // Both backing surfaces are opaque. Never blend a second time over the destination.
        static void Blit(Graphics target,Bitmap bitmap){
            var old=target.CompositingMode;
            target.CompositingMode=CompositingMode.SourceCopy;
            try{target.DrawImageUnscaled(bitmap,0,0);}
            finally{target.CompositingMode=old;}
        }
        void DrawTerrain(Graphics g,Projection p,int w,int h){
            if(!p.Matches(painted)){
                painted=null;
                if(terrain==null||terrain.Width!=w||terrain.Height!=h){
                    if(terrain!=null)terrain.Dispose();
                    terrain=new Bitmap(w,h,System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                }
                using(var bg=Graphics.FromImage(terrain)){
                    bg.SmoothingMode=SmoothingMode.AntiAlias;
                    p.Terrain(bg,w,h,TerrainPaths(p,w,h));
                }
                painted=p;
            }
            Blit(g,terrain);
        }
        static string Landmark(Data.MapRecord m,Coordinate p){
            string title=null;double best=double.MaxValue;
            if(m.pts!=null)foreach(var spot in m.pts){
                double x=Convert.ToDouble(spot[1])-p.x,z=Convert.ToDouble(spot[2])-p.z,d=x*x+z*z;
                if(d<best){best=d;title=(string)spot[0];}
            }
            return title??"";
        }
        static string ListLocation(Data.MapRecord m,Coordinate me,Coordinate p){
            string title=Landmark(m,p);
            if(me==null||me==p||!me.yaw.HasValue)return title;
            double x=p.x-me.x,z=p.z-me.z;
            if(x*x+z*z<1)return title;
            int bearing=(int)Math.Floor((Math.Atan2(x,z)*180/Math.PI-me.yaw.Value+720)/30+.5)%12;
            return (bearing==0?12:bearing)+" 点 · "+title;
        }
        static Font Face(float size,bool bold=false){
            return new Font("Microsoft YaHei UI",size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);
        }
        static void TextRow(Graphics g,string t,Font f,Color ink,RectangleF r,StringAlignment align){
            using(var fmt=new StringFormat(StringFormatFlags.NoWrap)){
                fmt.LineAlignment=StringAlignment.Center;fmt.Alignment=align;fmt.Trimming=StringTrimming.EllipsisCharacter;
                using(var brush=new SolidBrush(ink))g.DrawString(t,f,brush,r,fmt);
            }
        }
        // A pin, its floor on the left, and its age on the right move together.
        // The full three-digit width is reserved so 9 -> 10 -> 100 never moves a pin.
        internal struct Pin {
            internal PointF actual,centre;
            internal RectangleF box,caption,floor,clock;
            internal bool Shifted{get{return Math.Abs(actual.X-centre.X)>1||Math.Abs(actual.Y-centre.Y)>1;}}
        }
        Pin[] planePins;
        static float TagSize(int w){return Limit(w/40f,11.5f,15);}
        static float TagWidth(string value,float size){
            float width=5;
            foreach(char c in value)width+=c<128 ? .60f*size : size;
            return (float)Math.Ceiling(width);
        }
        internal static Pin PlacePin(Coordinate c,PointF raw,Pin[] pins,int count,float radius,float textSize,int w,int bottom){
            int h=(int)Math.Ceiling(textSize*1.42f);
            float floorWidth=string.IsNullOrEmpty(c.floor)?0:TagWidth(c.floor,textSize);
            float clockWidth=TagWidth("179秒前",textSize);
            double turn=(c.yaw??0)*Math.PI/180;
            float ax=c.yaw.HasValue?(float)Math.Sin(turn)*(radius+11):0;
            float ay=c.yaw.HasValue?-(float)Math.Cos(turn)*(radius+11):0;
            int leftGap=(int)Math.Ceiling(Math.Max(radius+3,-ax+2)),rightGap=(int)Math.Ceiling(Math.Max(radius+3,ax+2));
            int halfName=(int)Math.Ceiling(textSize*2.9f);
            int l=Math.Max(halfName,(int)floorWidth+leftGap),r=(int)clockWidth+rightGap;
            int u=(int)Math.Ceiling(Math.Max(radius+3,-ay+2)),b=(int)Math.Ceiling(Math.Max(radius+3,ay+2));
            u+=h+1;
            int minX=l+2,maxX=w-r-2,minY=u+2,maxY=bottom-b-1;
            float x=Limit((float)Math.Round(raw.X),minX,maxX),y=Limit((float)Math.Round(raw.Y),minY,maxY);
            float best=float.MaxValue,px=x,py=y;
            // The closest unobstructed placement touches either the requested
            // coordinate or the side of an earlier pin. At most 9 x 9 trials.
            for(int i=0;i<=count*2;i++){
                float tx=i==0?x:i%2==1?pins[(i-1)/2].box.Right+l:pins[(i-1)/2].box.Left-r;
                if(tx<minX||tx>maxX)continue;
                for(int j=0;j<=count*2;j++){
                    float ty=j==0?y:j%2==1?pins[(j-1)/2].box.Bottom+u:pins[(j-1)/2].box.Top-b;
                    if(ty<minY||ty>maxY)continue;
                    float cost=(tx-x)*(tx-x)+(ty-y)*(ty-y);
                    if(cost>=best)continue;
                    var rect=new RectangleF(tx-l,ty-u,l+r,u+b);
                    bool hit=false;
                    for(int k=0;k<count;k++)if(rect.IntersectsWith(pins[k].box)){hit=true;break;}
                    if(!hit){best=cost;px=tx;py=ty;}
                }
                if(best==0)break;
            }
            return new Pin{actual=raw,centre=new PointF(px,py),box=new RectangleF(px-l,py-u,l+r,u+b),
                caption=new RectangleF(px-halfName,py-u,halfName*2,h),
                floor=new RectangleF(px-leftGap-floorWidth,py-h/2,floorWidth,h),clock=new RectangleF(px+rightGap,py-h/2,clockWidth,h)};
        }
        // When the ordinary nearest placement runs out of space, subdivide just
        // the usable chart (never the scale) into six non-overlapping cells.
        // Try all assignments of at most five markers, preserving real anchors.
        internal static void FitCrowd(Pin[] pins,int w,int bottom){
            bool collision=false;double far=0;
            for(int i=0;i<pins.Length;i++){
                for(int j=0;j<i;j++)if(pins[i].box.IntersectsWith(pins[j].box))collision=true;
                float dx=pins[i].actual.X-pins[i].centre.X,dy=pins[i].actual.Y-pins[i].centre.Y;
                far=Math.Max(far,dx*dx+dy*dy);
            }
            if(!collision&&far<100*100)return;
            int rows=(pins.Length+1)/2;
            var options=new Pin[pins.Length,rows*2];
            var costs=new double[pins.Length,rows*2];
            for(int i=0;i<pins.Length;i++)for(int k=0;k<rows*2;k++){
                var item=pins[i];var a=item.actual;var box=item.box;
                int l=w*(k%2)/2+2,r=w*((k%2)+1)/2-2;
                int top=bottom*(k/2)/rows+1,b=bottom*(k/2+1)/rows-1;
                if(box.Width>r-l||box.Height>b-top){costs[i,k]=double.PositiveInfinity;continue;}
                float dx=Limit((float)Math.Round(a.X)-item.centre.X,l-box.Left,r-box.Right);
                float dy=Limit((float)Math.Round(a.Y)-item.centre.Y,top-box.Top,b-box.Bottom);
                item.centre.X+=dx;item.centre.Y+=dy;
                item.box.Offset(dx,dy);item.caption.Offset(dx,dy);item.clock.Offset(dx,dy);item.floor.Offset(dx,dy);
                options[i,k]=item;
                double x=item.centre.X-a.X,y=item.centre.Y-a.Y;
                costs[i,k]=x*x+y*y;
            }
            double best=collision?double.PositiveInfinity:far;
            var trial=new Pin[pins.Length];
            Assign(pins,trial,options,costs,0,0,0,ref best);
        }
        static void Assign(Pin[] bestPins,Pin[] trial,Pin[,] options,double[,] costs,int i,int used,double score,ref double best){
            if(i==trial.Length){Array.Copy(trial,bestPins,i);best=score;return;}
            for(int k=0;k<costs.GetLength(1);k++){
                if((used&(1<<k))!=0)continue;
                double next=Math.Max(score,costs[i,k]);
                if(next>=best)continue;
                trial[i]=options[i,k];
                Assign(bestPins,trial,options,costs,i+1,used|(1<<k),next,ref best);
            }
        }
        static void Chip(Graphics g,string text,Font font,Color color,RectangleF area,bool opaque=false){
            using(var bg=new SolidBrush(Color.FromArgb(opaque?255:238,7,18,22)))
                g.FillRectangle(bg,area);
            using(var fmt=new StringFormat(StringFormatFlags.NoWrap))
            using(var brush=new SolidBrush(color)){
                fmt.Alignment=fmt.LineAlignment=StringAlignment.Center;
                g.DrawString(text,font,brush,new PointF(area.X+area.Width/2,area.Y+area.Height/2),fmt);
            }
        }
        // Keep one opaque frame. Repaint only the clocks which just advanced.
        // Plate widths are constant within a digit count. Restore the underlying
        // chart when a fresh sample shortens a label or crosses the fade threshold.
        readonly long[] paintedSeconds=new long[5];
        static int Digits(long n){return n>=100?3:n>=10?2:1;}
        void DrawAges(Graphics g,int w,long time,Coordinate[] all,int line,int plane,float px,float right,int mask){
            float size=TagSize(w);
            var smoothing=g.SmoothingMode;
            g.SmoothingMode=SmoothingMode.None;
            using(var label=plane>0?Face(size):null)
            using(var age=plane==0?Face(px*.96f):null)
            using(var background=plane==0?new SolidBrush(Ink(0x0e1715)):null){
                for(int i=0;i<all.Length;i++){
                    if((mask&(1<<i))==0)continue;
                    long seconds=Math.Max(0,time-all[i].at)/1000;
                    string text=seconds+"秒前";
                    if(plane>0){
                        var rect=planePins[i].clock;rect.Width=TagWidth(text,size);
                        Chip(g,text,label,seconds>=15?Ink(0xaab9b4):Ink(0xeff7f4),rect,true);
                        paintedSeconds[i]=seconds;
                        continue;
                    }
                    int y=4+i*line;
                    int x=(int)Math.Ceiling(w-right-6);
                    g.FillRectangle(background,x,y,w-x,line);
                    TextRow(g,text,age,Color.FromArgb(seconds>=15?146:255,177,201,191),
                        new RectangleF(w-right-6,y,right,line),StringAlignment.Far);
                    paintedSeconds[i]=seconds;
                }
            }
            g.SmoothingMode=smoothing;
        }
        void PaintFrame(Graphics g,int w,int h,long time,Coordinate[] all,int line,int plane,bool near,float px,float right){
            if((long)w*h>1500000){
                planePoints=null;
                DrawStatic(g,w,h,time,all,line,plane,near,px,right);
                DrawAges(g,w,time,all,line,plane,px,right,-1);return;
            }
            int stale=0,mask=0;
            bool changed=planePoints==null||planePoints.Length!=all.Length||planeNear!=near||
                planeRoster!=team||planeHeight!=plane;
            for(int i=0;i<all.Length;i++){
                Coordinate pt=all[i];
                long seconds=Math.Max(0,time-pt.at)/1000;
                if(seconds>=15)stale|=1<<pt.id;
                if(seconds!=paintedSeconds[i]){
                    mask|=1<<i;
                    if(plane>0&&Digits(seconds)<Digits(paintedSeconds[i]))changed=true;
                }
                if(!changed){
                    Coordinate was=planePoints[i];
                    changed=was.id!=pt.id||was.x!=pt.x||was.z!=pt.z||was.y!=pt.y||was.yaw!=pt.yaw;
                }
            }
            if(planeImage==null||planeImage.Width!=w||planeImage.Height!=h){
                if(planeImage!=null)planeImage.Dispose();
                planeImage=new Bitmap(w,h,System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                changed=true;
            }
            changed|=stale!=planeStale;
            if(changed||mask!=0){
                using(var canvas=Graphics.FromImage(planeImage)){
                    canvas.SmoothingMode=SmoothingMode.AntiAlias;
                    canvas.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                    if(changed)DrawStatic(canvas,w,h,time,all,line,plane,near,px,right);
                    DrawAges(canvas,w,time,all,line,plane,px,right,changed?-1:mask);
                }
                planePoints=all;planeNear=near;planeStale=stale;planeRoster=team;planeHeight=plane;
            }
            Blit(g,planeImage);
        }
        void DrawStatic(Graphics g,int w,int h,long time,Coordinate[] all,int line,int plane,bool near,float px,float right){
            g.Clear(Ink(0x0e1715));
            if(plane>0){DrawPlane(g,w,plane,time,all,near);return;}
            planePins=null;
            Coordinate me;dots.TryGetValue(team.slot,out me);
            using(var normal=Face(px))
            using(var name=Face(px,true)){
                float column=Math.Min(w*.33f,px*9.4f);
                float slot=all.Max(point=>string.IsNullOrEmpty(point.floor)?0:TagWidth(point.floor,px*.9f));
                if(slot>0)column=Math.Max(column,slot+px*5.2f);
                for(int i=0;i<all.Length;i++){
                    var pt=all[i];int y=plane+4+i*line;
                    int alpha=time-pt.at>=15000?146:255;
                    var col=Color.FromArgb(alpha,ColorFor(pt.id,team.slot));
                    float start=slot>0?slot+9:8;
                    if(!string.IsNullOrEmpty(pt.floor)){
                        float fw=TagWidth(pt.floor,px*.9f);
                        using(var level=Face(px*.9f,true))
                            Chip(g,pt.floor,level,col,new RectangleF(slot+5-fw,y+2,fw,line-4));
                    }
                    TextRow(g,pt.id+"  "+Name(pt.id),name,col,new RectangleF(start,y,Math.Max(18,column-start-2),line),StringAlignment.Near);
                    TextRow(g,ListLocation(Data.Maps[team.map-1],me,pt),normal,Color.FromArgb(alpha,226,237,232),new RectangleF(column,y,w-column-right-6,line),StringAlignment.Near);
                }
            }
        }
        void DrawPlane(Graphics g,int w,int h,long time,Coordinate[] all,bool near){
            var before=g.Save();
            g.SetClip(new Rectangle(0,0,w,h),CombineMode.Intersect);
            var view=MapView.For(team.map);
            all=all.Select(view.Rotate).ToArray();
            var p=new Projection(view.Info,all,w,h,near);
            DrawTerrain(g,p,w,h);
            var spots=new List<RectangleF>();
            float radius=Limit(w/51f,8.5f,13),tagSize=TagSize(w);
            planePins=new Pin[all.Length];
            int bottom=h-(int)Math.Ceiling(Limit(w/42f,11,15)*1.5f)-4;
            for(int i=0;i<all.Length;i++){
                var c=all[i];var where=new PointF(p.X(c.x),p.Z(c.z));
                var pin=PlacePin(c,where,planePins,i,radius,tagSize,w,bottom);
                planePins[i]=pin;
            }
            FitCrowd(planePins,w,bottom);
            var placed=planePins.Select(pin=>pin.centre).ToArray();
            foreach(var pin in planePins)spots.Add(RectangleF.Inflate(pin.box,2,2));
            using(var level=Face(tagSize,true))
            using(var label=Face(Limit(w/39f,11.4f,16)))
            using(var small=Face(Limit(w/42f,11,15)))
            using(var badge=Face(radius*1.35f,true))
            using(var field=new SolidBrush(Color.FromArgb(220,12,24,25)))
            using(var scaleInk=new Pen(Ink(0xb1c6bc),1.3f)){
                float pxWidth=(float)(p.Info.bounds[1]-p.Info.bounds[0])*p.Scale;
                int remaining=near?10:(int)Limit(w*h/12200f,5,15);
                foreach(var mark in p.Info.pts){
                    if(remaining==0)break;
                    float x=p.X(Convert.ToDouble(mark[1])),y=p.Z(Convert.ToDouble(mark[2]));
                    if(x<4||x>w-4||y<4||y>h-24)continue;
                    var t=(string)mark[0];var s=g.MeasureString(t,label);
                    float tw=s.Width+4,th=s.Height+1;
                    var choices=new List<PointF>();
                    double side=Convert.ToDouble(mark[3]);
                    if(side!=0){
                        float outwards=Math.Max(radius+15,Math.Abs((float)side)*p.Scale+8);
                        float left=side>0?x+outwards:x-tw-outwards;
                        choices.Add(new PointF(left,y-th/2));
                        choices.Add(new PointF(left,y-th-9));
                        choices.Add(new PointF(left,y+9));
                    }
                    if(!near&&pxWidth<w*.60f&&p.Info.bounds[1]-p.Info.bounds[0]<(p.Info.bounds[3]-p.Info.bounds[2])*.91){
                        float left=x<w/2f?(w-pxWidth)/2f-tw-12:(w+pxWidth)/2f+12;
                        foreach(int dy in new[]{0,-1,1,-2,2})
                            choices.Add(new PointF(left,y-th/2+dy*(th+6)));
                    }
                    choices.AddRange(new[]{new PointF(x-tw/2,y-th-4),new PointF(x-tw/2,y+4),new PointF(x+6,y-th/2),new PointF(x-6-tw,y-th/2)});
                    if(near&&placed.Any(q=>Math.Abs(q.X-x)<45&&Math.Abs(q.Y-y)<45)){
                        float offset=radius+12;
                        choices.Add(new PointF(x-tw-offset,y-th/2));
                        choices.Add(new PointF(x+offset,y-th/2));
                        choices.Add(new PointF(x-tw/2,y-th-offset));
                        choices.Add(new PointF(x-tw/2,y+offset));
                    }
                    if(near&&side!=0){
                        // Retain the dorm name on small screens when a pin occupies the preferred side.
                        float x0=Limit(side>0?x+radius+15:x-tw-radius-15,4,w-tw-4);
                        foreach(float dy in new[]{-2f,2f,-3f,3f})choices.Add(new PointF(x0,y-th/2+dy*(th+4)));
                    }
                    foreach(var origin in choices){
                        var rect=new RectangleF(origin,new SizeF(tw,th));
                        if(rect.Left<3||rect.Right>w-3||rect.Top<2||rect.Bottom>=h-21||spots.Any(r=>r.IntersectsWith(rect)))continue;
                        remaining--;spots.Add(RectangleF.Inflate(rect,3,3));
                        if(rect.Left>x+10||rect.Right<x-10||rect.Bottom<y-10||rect.Top>y+10)
                            using(var ray=new Pen(Color.FromArgb(171,198,223,221),1f))
                                g.DrawLine(ray,x,y,Limit(x,rect.Left,rect.Right),Limit(y,rect.Top,rect.Bottom));
                        g.FillRectangle(field,rect);
                        if(!placed.Any(q=>Math.Abs(q.X-x)<radius&&Math.Abs(q.Y-y)<radius))
                            g.FillEllipse(Brushes.DarkGray,x-1.8f,y-1.8f,3.6f,3.6f);
                        TextRow(g,t,label,Ink(0xe0eee9),rect,StringAlignment.Center);
                        break;
                    }
                }
                for(int i=0;i<all.Length;i++){
                    var pin=planePins[i];if(!pin.Shifted)continue;
                    Color ink=ColorFor(all[i].id,team.slot);
                    using(var line=new Pen(Color.FromArgb(188,ink),1.45f))
                    using(var dot=new SolidBrush(ink)){
                        g.DrawLine(line,pin.actual,pin.centre);
                        g.FillEllipse(Brushes.Black,pin.actual.X-3,pin.actual.Y-3,6,6);
                        g.FillEllipse(dot,pin.actual.X-2,pin.actual.Y-2,4,4);
                    }
                }
                for(int i=0;i<all.Length;i++){
                    var c=all[i];var pt=placed[i];float x=pt.X,y=pt.Y,r=radius;
                    var ink=Color.FromArgb(time-c.at>=15000?143:255,ColorFor(c.id,team.slot));
                    string nick=Name(c.id);
                    var caption=planePins[i].caption;
                    float nw=Math.Min(caption.Width,(float)Math.Ceiling(g.MeasureString(nick,level).Width)+2);
                    caption.X=x-nw/2;caption.Width=nw;
                    g.FillRectangle(field,caption);
                    TextRow(g,nick,level,ink,caption,StringAlignment.Center);
                    if(!string.IsNullOrEmpty(c.floor))Chip(g,c.floor,level,ink,planePins[i].floor);
                    using(var brush=new SolidBrush(ink)){
                        if(c.yaw.HasValue){
                            double a=c.yaw.Value*Math.PI/180;float dx=(float)Math.Sin(a),dy=-(float)Math.Cos(a);
                            var arrow=new[]{new PointF(x+dx*(r+11),y+dy*(r+11)),new PointF(x+dx*r+dy*5,y+dy*r-dx*5),new PointF(x+dx*r-dy*5,y+dy*r+dx*5)};
                            using(var edge=new Pen(Ink(0x081217),2.5f)){edge.LineJoin=LineJoin.Round;g.DrawPolygon(edge,arrow);}
                            g.FillPolygon(brush,arrow);
                        }
                        g.FillEllipse(Brushes.Black,x-r-2,y-r-2,r*2+4,r*2+4);
                        g.FillEllipse(brush,x-r,y-r,r*2,r*2);
                        TextRow(g,c.id.ToString(),badge,Ink(0x091710),new RectangleF(x-r-4,y-r-3,r*2+8,r*2+6),StringAlignment.Center);
                    }
                }
                float bh=small.Height+4,y0=h-bh;
                g.FillRectangle(field,0,y0,w,bh);
                float metres=(float)p.Interval(30),length=metres*p.Scale;
                float yBar=h-bh/2+2;
                g.DrawLines(scaleInk,new[]{new PointF(9,yBar-4),new PointF(9,yBar),new PointF(9+length,yBar),new PointF(9+length,yBar-4)});
                TextRow(g,metres+" m",small,Ink(0xa8bcb5),new RectangleF(14+length,y0,84,bh),StringAlignment.Near);
                TextRow(g,p.Info.name+"   +Z "+view.ZAxis,small,Ink(0xb6ccc0),new RectangleF(w*.45f,y0,w*.55f-8,bh),StringAlignment.Far);
            }
            g.Restore(before);
        }
        public void Draw(Graphics g,Size size,long time,bool map,bool near=true){
            int w=size.Width,h=size.Height;
            if(w<=0||h<=0)return;
            g.SmoothingMode=SmoothingMode.AntiAlias;g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
            if(team==null||dots.Count==0){
                g.Clear(Ink(0x0e1715));
                using(var label=Face(13))TextRow(g,"等待队友分享位置",label,Ink(0xc5dace),new RectangleF(0,0,w,h),StringAlignment.Center);
                return;
            }
            if(map&&(w<272||h<192)){
                // Keep the same map-only layout on an unusually small clipped display.
                using(var frame=new Bitmap(Math.Max(272,w),Math.Max(192,h))){
                    using(var canvas=Graphics.FromImage(frame))Draw(canvas,frame.Size,time,true,near);
                    g.DrawImage(frame,new Rectangle(0,0,w,h));
                }
                return;
            }
            var all=new Coordinate[dots.Count];
            for(int id=1,i=0;id<=5;id++){
                Coordinate pt;if(dots.TryGetValue(id,out pt))all[i++]=pt;
            }
            int line=Math.Min(OverlaySettings.TeamRow(w),Math.Max(1,(h-8)/all.Length));
            int plane=map?h:0;
            float px=Limit(line*.55f,10,20);
            float right=Math.Max(57,px*.96f*4.75f);
            PaintFrame(g,w,h,time,all,line,plane,near,px,right);
        }
    }
}
