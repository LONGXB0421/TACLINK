using System;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.Linq;
using System.IO;
using System.Diagnostics;
using System.Web.Script.Serialization;

namespace Squad {
    internal sealed class OverlaySettings {
        public int Size=25,Frame=15,Opacity=85,Duration=3;
        // Basis points of the available travel, so 100% still keeps every pixel inside.
        public int OffsetX=9800,OffsetY=9750;
        public Rectangle Destination(Rectangle area,bool expanded){
            if(area.Width<=0||area.Height<=0)return Rectangle.Empty;
            int w=Math.Max(1,Math.Min(area.Width*(expanded?58:Size)/100,area.Height*13/10));
            int h=Math.Max(1,w*9/16);
            int freeX=area.Width-w,freeY=area.Height-h;
            int pad=Math.Max(6,area.Width/90);
            int x=Math.Min(pad,freeX/2),y=Math.Min(pad,freeY/2);
            if(Corner=="free"){
                x=(int)(((long)freeX*OffsetX+5000)/10000);
                y=(int)(((long)freeY*OffsetY+5000)/10000);
            }else{
                if(Corner.EndsWith("r"))x=freeX-x;
                if(Corner.StartsWith("b"))y=freeY-y;
            }
            return new Rectangle(area.Left+x,area.Top+y,w,h);
        }
        public int TeamSize=24,TeamOpacity=85,TeamX=150,TeamY=200;
        public bool TeamHold,TeamNear=true;
        public string TeamCorner="auto";
        public static int TeamRow(int width){return Math.Max(23,Math.Min(38,width/16));}
        // Map mode uses the full pane. The map stays the same height as members join or leave.
        public static int ChartHeight(int width){return Math.Max(192,width*9/16);}
        public Rectangle TeamDestination(Rectangle area,int count,Rectangle report){
            if(area.Width<80||area.Height<40)return Rectangle.Empty;
            int w=Math.Min(area.Width-12,Math.Min(Math.Max(272,area.Width*TeamSize/100),Math.Max(272,area.Height*13/10)));
            if(count==0)w=Math.Min(w,216);
            int h=Math.Min(area.Height-12,MiniMap&&count>0?ChartHeight(w):Math.Max(1,count)*TeamRow(w)+8);
            int dx=area.Width-w,dy=area.Height-h;
            int pad=Math.Max(6,area.Width/90),x=Math.Min(pad,dx/2),y=Math.Min(pad,dy/2);
            string corner=TeamCorner;
            if(corner=="auto")corner=(Corner=="free"?OffsetX<5000:Corner.EndsWith("l"))?"tr":"tl";
            if(corner=="free"){
                x=(int)(((long)dx*TeamX+5000)/10000);y=(int)(((long)dy*TeamY+5000)/10000);
            }else{
                if(corner.EndsWith("r"))x=dx-x;
                if(corner.StartsWith("b"))y=dy-y;
            }
            var wanted=new Rectangle(area.Left+x,area.Top+y,w,h);
            if(report.IsEmpty||!wanted.IntersectsWith(report))return wanted;
            // Move only for the lifetime of a conflicting callout. Never cover the red reticle.
            long best=long.MaxValue;var result=Rectangle.Empty;
            for(int i=0;i<4;i++){
                var r=wanted;
                if(i==0)r.X=report.Left-w-6;
                if(i==1)r.X=report.Right+6;
                if(i==2)r.Y=report.Top-h-6;
                if(i==3)r.Y=report.Bottom+6;
                if(!area.Contains(r))continue;
                long distance=Math.Abs((long)r.X-wanted.X)+Math.Abs((long)r.Y-wanted.Y);
                if(distance<best){best=distance;result=r;}
            }
            return result;
        }
        public string Corner="br",Stamp="always";
        public bool MiniMap=true,AimFire=true,Detail=true;
        public Dictionary<string,int> Codes=new Dictionary<string,int>{
            {"fire",119},{"panel",113},{"older",37},{"newer",39},{"hide",40},{"latest",38},{"peek",115},{"mates",117},{"undo",120}
        };
        static int Range(int n,int lo,int hi,int fallback){return n<lo||n>hi?fallback:n;}
        static int Key(string key){
            int n;
            if(key.Length==1&&((key[0]>='A'&&key[0]<='Z')||(key[0]>='0'&&key[0]<='9')||key[0]==' '))return key[0];
            if(key.StartsWith("F")&&int.TryParse(key.Substring(1),out n)&&n>=1&&n<=12)return 111+n;
            switch(key){
                case "ArrowLeft":return 37;case "ArrowUp":return 38;case "ArrowRight":return 39;case "ArrowDown":return 40;
                case "Mouse4":return 5;case "Mouse5":return 6;
                case "Backspace":return 8;case "PageUp":return 33;case "PageDown":return 34;
                case "End":return 35;case "Home":return 36;case "Delete":return 46;case "Insert":return 45;
            }
            return 0;
        }
        public static OverlaySettings Read(Dictionary<string,object> msg){
            var s=new OverlaySettings();
            s.Size=Range(msg.Num("size"),16,46,25);s.Frame=Range(msg.Num("frame"),7,28,15);
            s.Opacity=Range(msg.Num("opacity"),15,100,85);s.Duration=Range(msg.Num("duration"),0,8,3);
            s.Corner=msg.Str("corner","br");s.Stamp=msg.Str("stamp","always");
            s.OffsetX=Range(msg.Num("offsetX"),0,10000,9800);
            s.OffsetY=Range(msg.Num("offsetY"),0,10000,9750);
            s.MiniMap=!msg.ContainsKey("minimap")||msg.Flag("minimap");
            s.TeamHold=msg.Flag("teamHold");
            s.TeamNear=!msg.ContainsKey("teamNear")||msg.Flag("teamNear");
            s.TeamSize=Range(msg.Num("teamSize"),16,38,24);
            s.TeamOpacity=Range(msg.Num("teamOpacity"),15,100,85);
            s.TeamX=Range(msg.Num("teamX"),0,10000,150);s.TeamY=Range(msg.Num("teamY"),0,10000,200);
            string corner=msg.Str("teamCorner","auto");
            if(new[]{"tl","tr","bl","br","auto","free"}.Contains(corner))s.TeamCorner=corner;
            s.AimFire=!msg.ContainsKey("aimFire")||msg.Flag("aimFire");
            s.Detail=!msg.ContainsKey("detail")||msg.Flag("detail");
            object buttons;
            if(msg.TryGetValue("keys",out buttons)){
                var bindings=buttons as Dictionary<string,object>;
                foreach(var name in s.Codes.Keys.ToArray()){
                    int code=Key(bindings.Str(name));
                    if(code==0)throw new InvalidOperationException("对局快捷键支持 F 键、字母、数字、方向键和鼠标侧键。");
                    s.Codes[name]=code;
                }
                if(s.Codes.Values.Distinct().Count()!=s.Codes.Count)throw new InvalidOperationException("对局按键不能重复");
            }
            return s;
        }
    }
    internal sealed class GameOverlay:Form {
        public Action<Graphics,Size> Painter;
        public GameOverlay(){
            BackColor=Color.FromArgb(14,23,21);FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;
            DoubleBuffered=true;TopMost=true;StartPosition=FormStartPosition.Manual;
            SetStyle(ControlStyles.Selectable,false);
        }
        protected override CreateParams CreateParams{
            get{var p=base.CreateParams;p.ExStyle|=0x08000000|0x80000|0x20|0x80;return p;}
        }
        protected override bool ShowWithoutActivation{get{return true;}}
        protected override void OnPaint(PaintEventArgs e){
            e.Graphics.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
            if(Painter!=null)Painter(e.Graphics,ClientSize);
        }
        public void Present(Rectangle rect,double alpha,bool redraw){
#if APP_TESTS
            alpha=0;
#endif
            if(rect.IsEmpty){if(Visible)Hide();return;}
            if(Bounds!=rect){Bounds=rect;redraw=true;}
            if(Math.Abs(Opacity-alpha)>.001)Opacity=alpha;
            if(!Visible){Show();redraw=true;}
            if(redraw)Invalidate();
        }
    }
    internal sealed class BoardShot:IDisposable {
        public int Slot,Serial;
        public long At;
        public string Author;
        public bool Voice;
        public Image Photo;
        readonly MemoryStream stream;
        readonly byte[] encoded;
        public bool InPanel,Self;
        public string Jpeg(){return Convert.ToBase64String(encoded,ReportPacket.Prefix,Bytes);}
        public string Status="";
        public bool AwaitingWrite,RecallRequested;
        public Action CancelPending;
        public long ConfirmBy;
        public int Bytes,ProcessingMs;
        public BoardShot(byte[] packet,string nick,long when,int slot=0){
            Slot=slot==0?packet[1]:slot;Serial=ReportPacket.Number(packet);At=when-ReportPacket.Age(packet);
            Author=nick;Voice=packet[8]!=0;Bytes=packet.Length-ReportPacket.Prefix;ProcessingMs=ReportPacket.Age(packet);
            encoded=packet;
            stream=new MemoryStream(packet,ReportPacket.Prefix,packet.Length-ReportPacket.Prefix,false);
            Photo=Image.FromStream(stream,false,true);
            if(!ReportPacket.ValidSize(Photo.Width,Photo.Height)){Dispose();throw new InvalidDataException("错误报点尺寸");}
        }
        public void Dispose(){Photo.Dispose();stream.Dispose();}
        // A hidden caption only changes at the solid-to-dashed transition.
        public long PaintStamp(long now,OverlaySettings settings,bool zoom){
            long seconds=Math.Max(0,now-At)/1000;
            if(settings.Stamp=="off"||settings.Stamp=="peek"&&!zoom)return seconds>=8?-3:-2;
            return seconds;
        }
        public void Draw(Graphics g,Size size,OverlaySettings settings,long now,bool old,bool zoom){
            int w=size.Width,h=size.Height,side=w*settings.Frame/100;
            g.InterpolationMode=InterpolationMode.Bilinear;
            g.DrawImage(Photo,new Rectangle(0,0,w,h));
            long seconds=Math.Max(0,now-At)/1000;
            float stroke=Math.Max(2f,Math.Min(3f,w/250f));
            using(var shadow=new Pen(Color.FromArgb(155,15,10,10),stroke+2))
            using(var pen=new Pen(Color.FromArgb(255,54,52),stroke)){
                if(seconds>=8||old){
                    pen.DashStyle=DashStyle.Dash;
                    shadow.DashPattern=new[]{3*stroke/(stroke+2),stroke/(stroke+2)};
                }
                g.DrawRectangle(shadow,(w-side)/2,(h-side)/2,side,side);
                g.DrawRectangle(pen,(w-side)/2,(h-side)/2,side,side);
            }
            if(settings.Stamp=="off"||settings.Stamp=="peek"&&!zoom)return;
            string note=(old?"回看 · ":"")+Author+(Status.Length==0?"":" · "+Status)+"  "+seconds+"秒前";
            using(var font=new Font("Microsoft YaHei UI",Math.Min(20,Math.Max(12,w/32)),FontStyle.Regular,GraphicsUnit.Pixel))
            using(var bg=new SolidBrush(Color.FromArgb(188,3,9,8))){
                if(g.MeasureString(note,font).Width+14>w)note=Author+"  "+seconds+"秒前";
                SizeF box=g.MeasureString(note,font);
                g.FillRectangle(bg,0,h-box.Height-8,Math.Min(box.Width+14,w),box.Height+8);
                g.DrawString(note,font,Brushes.White,7,h-box.Height-4);
            }
        }
    }
    internal sealed partial class TeamLayer {
        internal class TeamMember{public int id{get;set;}public string name{get;set;}public bool enabled{get;set;}}
        internal class TeamState{public int slot{get;set;}public int map{get;set;}public int epoch{get;set;}public TeamMember[] members{get;set;}}
        internal class Coordinate{
            public int id{get;set;}public double x{get;set;}public double y{get;set;}public double z{get;set;}
            public int age{get;set;}public double? yaw{get;set;}public long at;public string floor;
        }
        readonly Dictionary<int,Coordinate> dots=new Dictionary<int,Coordinate>();
        TeamState team;
        public int Revision{get;private set;}
        partial void ClearTerrain();
        public void Reset(){dots.Clear();Revision++;ClearTerrain();}
        public void RoomChanged(){Reset();team=null;}
        public int Count{get{return dots.Count;}}
        public string Name(int which){
            if(team==null)return "队友";
            foreach(var u in team.members)if(u.id==which)return team.slot==which?"我":u.name;
            return "队友";
        }
        public bool Update(object msg,long time,bool enabled){
            // The frequent path receives validated numeric fields directly from Fix.Unwrap.
            // No JSON conversion or reflection is needed to draw an incoming coordinate.
            var point=msg as Fix.Sample;
            if(point!=null){
                if(!enabled||team==null||point.map!=team.map||point.epoch!=team.epoch)return false;
                foreach(var m in team.members)if(m.id==point.id&&m.enabled){
                    dots[point.id]=new Coordinate{id=point.id,x=point.x,y=point.y,z=point.z,yaw=point.yaw,age=point.age,at=time-point.age,
                        floor=FloorGuide.At(team.map,point.x,point.y,point.z)};
                    return true;
                }
                return false;
            }
            string json=Data.Json(msg);
            var args=Data.Parse(json);
            switch(args.Str("kind")){
                case "roster":{
                    var next=new JavaScriptSerializer().Deserialize<TeamState>(json);
                    if(next==null||next.members==null||next.members.Length>5||!Data.MapOK(next.map)||
                        next.members.Any(m=>m==null||m.id<1||m.id>5))return false;
                    if(team!=null&&(next.map!=team.map||next.epoch!=team.epoch))Reset();
                    team=next;
                    foreach(var id in dots.Keys.ToArray())if(!team.members.Any(m=>m.id==id&&m.enabled))dots.Remove(id);
                    break;
                }
                case "point":{
                    if(!enabled||team==null||args.Num("map")!=team.map||args.Num("epoch")!=team.epoch)return false;
                    var fix=new JavaScriptSerializer().Deserialize<Coordinate>(json);
                    if(!team.members.Any(m=>m.id==fix.id&&m.enabled))return false;
                    fix.at=time-fix.age;fix.floor=FloorGuide.At(team.map,fix.x,fix.y,fix.z);dots[fix.id]=fix;break;
                }
                case "withdraw":dots.Remove(args.Num("id"));break;
            }
            return true;
        }
        public void Remove(int id){dots.Remove(id);}
        public void Expire(long time){
            foreach(int id in dots.Keys.ToArray())if(time-dots[id].at>=180000)dots.Remove(id);
        }
        // No repaint while hidden. Seconds are based on each sample's own age.
        public long NextChange(long now){
            long next=long.MaxValue;
            foreach(var p in dots.Values){
                long elapsed=Math.Max(0,now-p.at);
                next=Math.Min(next,now+1000-elapsed%1000);
            }
            return next;
        }
        static readonly Color[] colors={Color.White,Color.FromArgb(255,218,112),Color.FromArgb(130,225,189),Color.FromArgb(140,201,255),Color.FromArgb(239,166,253),Color.FromArgb(255,149,125)};
        static Color ColorFor(int id,int self){
            int k=id==self?1:(id==1?self:id);
            return colors[k>=0&&k<colors.Length?k:0];
        }
    }
}
