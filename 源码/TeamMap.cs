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
            return new TeamLayer.Coordinate{id=p.id,x=X(p.x,p.z),z=Z(p.x,p.z),y=p.y,at=p.at,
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
        static double[] Project(double[] grid,int[] input){
            var a=new double[input.Length];
            for(int i=0;i<a.Length;i+=2){
                a[i]=(input[i]-grid[0])/grid[2];
                a[i+1]=(grid[1]-input[i+1])/grid[2];
            }
            return a;
        }
        internal sealed class Layer {
            // Owned by the lazy atlas for the life of the app. No per-frame path allocation.
            internal readonly GraphicsPath Path=new GraphicsPath(FillMode.Alternate);
            internal readonly Color Fill,Stroke;
            internal readonly float Width;
            internal Layer(Paint paint,double[][] rings,bool indoor){
                bool alt=indoor&&paint.roomFill!=null;
                Fill=ColorTranslator.FromHtml(alt?paint.roomFill:paint.fill);
                Stroke=ColorTranslator.FromHtml(alt?paint.roomStroke:paint.stroke);
                Width=alt?paint.roomWidth:paint.width;
                foreach(var path in rings){
                    var points=new PointF[path.Length/2];
                    for(int i=0;i<points.Length;i++)points[i]=new PointF((float)path[i*2],(float)path[i*2+1]);
                    Path.AddPolygon(points);
                }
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
            var paths=source.ToDictionary(pair=>pair.Key,pair=>pair.Value.Select(path=>Project(raw.grid,path)).ToArray());
            Info=new Data.MapRecord{id=raw.id,name=raw.name,rotation=raw.rotation,pts=labels,
                bounds=raw.frame,grid=raw.grid,lines=paths};
            Layers=palette.Where(p=>paths.ContainsKey(p.layer)).Select(p=>new Layer(p,paths[p.layer],raw.grid[2]>=20)).ToArray();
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
            public void Terrain(Graphics g,int w,int h){
                g.Clear(Ink(0x0f1a21));
                double unit=Interval(27);
                double x0=Math.Floor((centreX-midX/Scale)/unit)*unit,z0=Math.Floor((centreZ-(h-midY)/Scale)/unit)*unit;
                using(var grid=new Pen(Ink(0x192932))){
                    for(double x=x0;X(x)<w;x+=unit)g.DrawLine(grid,X(x),0,X(x),h);
                    for(double z=z0;Z(z)>0;z+=unit)g.DrawLine(grid,0,Z(z),w,Z(z));
                }
                var saved=g.Save();
                using(var matrix=new Matrix(Scale,0,0,-Scale,X(0),Z(0)))g.Transform=matrix;
                foreach(var layer in MapView.For(Info.id).Layers){
                    using(var brush=new SolidBrush(layer.Fill))
                    using(var pen=new Pen(layer.Stroke,layer.Width*.85f/Scale)){
                        pen.LineJoin=LineJoin.Round;
                        g.FillPath(brush,layer.Path);g.DrawPath(pen,layer.Path);
                    }
                }
                g.Restore(saved);
            }
        }
        // Age text ticks every second. Reuse the static chart until the viewport
        // changes, retaining only the last map at the size actually shown.
        Projection painted;
        Bitmap terrain;
        partial void ClearTerrain(){
            if(terrain!=null)terrain.Dispose();
            terrain=null;painted=null;
        }
        void DrawTerrain(Graphics g,Projection p,int w,int h){
            if(!p.Matches(painted)){
                painted=null;
                if(terrain==null||terrain.Width!=w||terrain.Height!=h){
                    ClearTerrain();
                    terrain=new Bitmap(w,h,System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                }
                using(var bg=Graphics.FromImage(terrain)){
                    bg.SmoothingMode=SmoothingMode.AntiAlias;
                    p.Terrain(bg,w,h);
                }
                painted=p;
            }
            g.DrawImageUnscaled(terrain,0,0);
        }
        static string Landmark(Data.MapRecord m,Coordinate p){
            string title=null;double best=double.MaxValue;
            if(m.pts!=null)foreach(var spot in m.pts){
                double x=Convert.ToDouble(spot[1])-p.x,z=Convert.ToDouble(spot[2])-p.z,d=x*x+z*z;
                if(d<best){best=d;title=(string)spot[0];}
            }
            return title==null?"X "+Math.Round(p.x)+"  Z "+Math.Round(p.z):title+" · "+Math.Round(Math.Sqrt(best))+" m";
        }
        static string Distance(Data.MapRecord m,Coordinate me,Coordinate p){
            if(me==null||me==p)return Landmark(m,p);
            double x=p.x-me.x,z=p.z-me.z,dist=Math.Sqrt(x*x+z*z);
            string clock="";
            if(me.yaw.HasValue&&dist>=1){
                int bearing=(int)Math.Floor((Math.Atan2(x,z)*180/Math.PI-me.yaw.Value+720)/30+.5)%12;
                clock=(bearing==0?12:bearing)+" 点 · ";
            }
            string where=clock+Math.Round(dist)+" m";
            if(Math.Abs(p.y-me.y)>=1)where+=(p.y>me.y?" ↑":" ↓")+Math.Round(Math.Abs(p.y-me.y))+" m";
            return where;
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
        void DrawPlane(Graphics g,int w,int h,long time,Coordinate[] all,bool near){
            var before=g.Save();
            g.SetClip(new Rectangle(0,0,w,h),CombineMode.Intersect);
            var view=MapView.For(team.map);
            all=all.Select(view.Rotate).ToArray();
            var p=new Projection(view.Info,all,w,h,near);
            DrawTerrain(g,p,w,h);
            var spots=new List<RectangleF>();
            var placed=new List<PointF>();
            float radius=Limit(w/51f,8.5f,13);
            foreach(var c in all){
                PointF centre=new PointF(p.X(c.x),p.Z(c.z)),pt=centre;
                // Positions can coincide. Keep a fine leader to each displaced number.
                for(int k=0;k<24&&placed.Any(o=>Math.Pow(o.X-pt.X,2)+Math.Pow(o.Y-pt.Y,2)<4.7*radius*radius);k++){
                    double angle=(k%8)*Math.PI/4;float d=(1+k/8)*(2*radius+4);
                    pt=new PointF(Limit(centre.X+(float)Math.Cos(angle)*d,radius+3,w-radius-3),
                        Limit(centre.Y+(float)Math.Sin(angle)*d,radius+3,h-radius-22));
                }
                placed.Add(pt);
                spots.Add(new RectangleF(pt.X-radius-6,pt.Y-radius-6,2*radius+12,2*radius+12));
            }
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
                    var c=all[i];var pt=placed[i];float x=pt.X,y=pt.Y,r=radius;
                    var ink=Color.FromArgb(time-c.at>=15000?143:255,ColorFor(c.id,team.slot));
                    using(var brush=new SolidBrush(ink))
                    using(var pointer=new Pen(ink,1.5f)){
                        if(Math.Abs(x-p.X(c.x))>1||Math.Abs(y-p.Z(c.z))>1)g.DrawLine(pointer,p.X(c.x),p.Z(c.z),x,y);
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
            g.Clear(Ink(0x0e1715));
            if(team==null||dots.Count==0){
                using(var label=Face(13))TextRow(g,"等待队友分享位置",label,Ink(0xc5dace),new RectangleF(0,0,w,h),StringAlignment.Center);
                return;
            }
            var all=dots.Values.OrderBy(t=>t.id).ToArray();
            Coordinate me;dots.TryGetValue(team.slot,out me);
            int line=Math.Min(OverlaySettings.TeamRow(w),Math.Max(1,(h-8)/all.Length));
            int plane=map?h-line*all.Length-8:0;
            if(plane>=72&&w>=150)DrawPlane(g,w,plane,time,all,near);else plane=0;
            float px=Limit(line*.55f,10,20);
            using(var normal=Face(px))
            using(var name=Face(px,true))
            using(var age=Face(px*.96f)){
                float right=Math.Max(57,age.Size*4.75f),column=Math.Min(w*.33f,px*9.4f);
                for(int i=0;i<all.Length;i++){
                    var pt=all[i];
                    long elapsed=Math.Max(0,time-pt.at);
                    int alpha=elapsed>=15000?146:255;
                    int y=plane+4+i*line;
                    var col=Color.FromArgb(alpha,ColorFor(pt.id,team.slot));
                    TextRow(g,pt.id+"  "+Name(pt.id),name,col,new RectangleF(8,y,column-10,line),StringAlignment.Near);
                    TextRow(g,Distance(Data.Maps[team.map-1],me,pt),normal,Color.FromArgb(alpha,226,237,232),new RectangleF(column,y,w-column-right-6,line),StringAlignment.Near);
                    TextRow(g,elapsed/1000+"秒前",age,Color.FromArgb(alpha,177,201,191),new RectangleF(w-right-6,y,right,line),StringAlignment.Far);
                }
            }
        }
    }
}
