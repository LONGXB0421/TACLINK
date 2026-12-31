using System;
using System.Threading.Tasks;
using System.IO;
using System.Windows.Forms;
using System.Diagnostics;
using System.Drawing;
using System.Text;
using System.Linq;
using System.Threading;

namespace Squad {
 internal partial class Shell {
    static string log=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"UI-result.txt");
    void Log(string s){File.AppendAllText(log,s+Environment.NewLine,Encoding.UTF8);}
    partial void InitializationFailed(Exception ex){Log("FAIL "+ex);}
    async Task TestCondition(string expr,string note){
        var t=Stopwatch.StartNew();string last="";
        while(t.ElapsedMilliseconds<(note.Contains("five-sample")?25000:8000)){
            last=await web.ExecuteScriptAsync("Boolean("+expr+")");
            if(last=="true"){Log("PASS "+note);return;}
            await Task.Delay(75);
        }
        throw new Exception(note+" "+last+" "+await web.ExecuteScriptAsync("document.body?.innerText?.slice(0,650)"));
    }
    async Task JS(string expr){await web.ExecuteScriptAsync(expr);}
    async Task CheckFloorView(){
        // Compare both implementations using original camera coordinates. The
        // WebView does not receive calculated floors from a network peer.
        var probes=new System.Collections.Generic.List<object>();
        foreach(var m in Data.Maps)foreach(var zone in FloorGuide.Areas(m.id)){
            var b=zone.box;
            bool done=false;
            for(int i=0;i<31&&!done;i++)for(int j=0;j<31&&!done;j++){
                double x=b[0]+(b[1]-b[0])*(i+.5)/31,z=b[2]+(b[3]-b[2])*(j+.5)/31;
                if(!zone.Contains(x,z))continue;
                foreach(var band in zone.bands)foreach(double y in new[]{band.low,band.low+.2,(band.low+band.high)/2,band.high-.2,band.high})
                    probes.Add(new object[]{m.id,x,y,z,FloorGuide.At(m.id,x,y,z)});
                done=true;
            }
        }
        await TestCondition(Data.Json(probes)+".every(([n,x,y,z,f])=>TacticalMap.floorAt(squadMaps[n-1],{x,y,z})===f)",
            probes.Count+" floor probes agree in native and WebView at thresholds and midpoints");
        await TestCondition(@"[[1,46.5,2.2,-72.6,''],[1,46.5,2.2,-72.5,'1楼'],[4,144.5,-43.8,122.2,''],
            [6,119.8,4.9,289.3,''],[6,-22.6,10.7,-65.6,''],[6,-22.6,10.7,-65.5,'3楼'],
            [12,6.4,1.1,9.3,''],[13,-.1,14.2,90.1,''],[13,-.1,14.2,-90.6,''],[13,-.1,14.2,-90.5,'-2层']]
            .every(([n,x,y,z,f])=>TacticalMap.floorAt(squadMaps[n-1],{x,y,z})===f)",
            "edge tolerance is stable at 10 and 20 cm in the browser");
        await TestCondition(@"(()=>{
            const expected={3:['1楼','2楼','2楼'],6:['车库','2楼','3楼'],7:['1楼','2楼','屋顶'],
                11:['主层','主层','主层'],12:['','1楼','2楼']};
            return squadMaps.every(map=>{
                const tags=TacticalMap.samplePoints(map).map(([x,y,z])=>TacticalMap.floorAt(map,{x,y,z}));
                return tags.length===3&&tags[2]&&(!expected[map.id]||tags.join('|')===expected[map.id].join('|'));
            });
        })()","new local previews include tall buildings, roof, terminal and the valve room");
        await TestCondition(@"(()=>{
            const chart=squadMaps[0],now=performance.now(),points=TacticalMap.samplePoints(chart).map(([x,y,z,yaw],i)=>
                ({x,y,z,yaw,id:i+1,nick:'P'+i,stamp:now-[400,2200,6300][i]}));
            const map=document.createElement('canvas'),g=map.getContext('2d');
            const calls=[],draw=g.fillText.bind(g);
            g.fillText=(s,x,y,...a)=>{
                const {a:sx,d:sy,e,f}=g.getTransform();
                calls.push({s,x:x*sx+e,y:y*sy+f});draw(s,x,y,...a);
            };
            TacticalMap.draw(map,chart,points,1,true,true,{width:544,height:306,ratio:1.25,now});
            const item=s=>calls.find(c=>c.s===s),ages=['0秒前','2秒前','6秒前'];
            if(calls.filter(c=>c.s.endsWith('秒前')).length!==3||calls.some(c=>/[↑↓]\d|\d+\s*m.*[↑↓]/.test(c.s)))return false;
            if(item('1楼')||!points.every((p,i)=>{
                const dot=item(String(p.id)),left=item(p.id+'楼'),right=item(ages[i]);
                const name=item(i?'P'+i:'我');
                return dot&&name&&name.y<dot.y&&Math.abs(name.x-dot.x)<2&&right&&(!i||left&&left.x<dot.x&&Math.abs(left.y-dot.y)<2)&&
                    right.x>dot.x&&Math.abs(right.y-dot.y)<2;
            }))return false;
            calls.length=0;
            if(!TacticalMap.tickAges(map,points,now+3700)||!item('10秒前')||calls.some(c=>!c.s.endsWith('秒前')))return false;
            calls.length=0;
            if(!TacticalMap.tickAges(map,points,now+3700)||calls.length)return false;
            return !TacticalMap.tickAges(map,points,now);
        })()","left floor, right seconds, no outside tag, partial ticks and sample reset at 125 percent DPI");
        await TestCondition("$('tmRoster').hidden&&!$('tmCanvas').hidden","map panel contains no roster below the chart");
        await JS("$('tmListMode').click()");
        await TestCondition(@"Array.from($('tmRoster').querySelectorAll('b'),v=>v.dataset.floor).join('|')==='|2楼|3楼'",
            "main roster estimated levels match the dorm sample");
        await TestCondition(@"!$('tmRoster').hidden&&$('tmRoster').classList.contains('with-floors')&&$('tmCanvas').hidden&&!/[↑↓]|\d+\s*m|\bY\s/.test($('tmRoster').textContent)","list mode shows a left floor column without distance or elevation");
        await Snap("taclink-floor-list-view");
        await JS("$('tmMapMode').click()");
    }
    async Task Snap(string name){
        await Task.Delay(130);
        using(var stream=File.Create(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,name+".png")))
          await web.CapturePreviewAsync(Microsoft.Web.WebView2.Core.CoreWebView2CapturePreviewImageFormat.Png,stream);
    }
    void Check(bool ok,string msg){if(!ok)throw new Exception(msg);Log("PASS "+msg);}
    readonly ManualResetEventSlim mayForward=new ManualResetEventSlim(true);
    partial void BeforeWriteForTests(){
        if(!mayForward.Wait(8500))throw new TimeoutException("Packet gate");
    }
    Task SubmitForCheck(byte[] jpeg,bool voice){
        var session=link;
        int g=reportGeneration;
        var body=ReportPacket.Build(jpeg,++serial,25,voice);
        long start=liveTime.ElapsedMilliseconds-25;
        return Task.Run(()=>SubmitCaptured(session,body,g,start));
    }
    void SaveOverlay(string name){
        using(var bmp=new Bitmap(480,270))
        using(var g=Graphics.FromImage(bmp)){
            PaintReport(g,bmp.Size);
            var red=bmp.GetPixel(204,135);
            Check(red.R>235&&red.G<90&&red.B<100,"native overlay paints centered red frame");
            bmp.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,name+".png"),System.Drawing.Imaging.ImageFormat.Png);
        }
    }
    async Task VerifyPanelResume(){
        byte[] picture;
        using(var art=new Bitmap(1152,648)){
            using(var g=Graphics.FromImage(art)){
                g.Clear(Color.DarkBlue);g.FillRectangle(Brushes.Gold,556,304,40,40);
                for(int x=420;x<470;x+=2)g.DrawLine(Pens.White,x,100,x,180);
            }
            picture=FrameGrab.Shrink(art,true);
        }
        Action<int> inject=n=>{
            var packet=ReportPacket.Build(picture,n,1110,false);packet[1]=2;
            OnReport(link,packet,reportGeneration);
        };
        inject(2001);
        await TestCondition("feed.length===1&&current().image.naturalWidth===1152&&$('live').width===1152&&$('shotCanvas').width===1152",
            "full-size JPEG retained for both preview canvases");
        await TestCondition("(()=>{const ctx=$('live').getContext('2d');const a=ctx.getImageData(432,130,2,1).data;return a[0]-a[4]>130})()",
            "HD preview preserves adjacent one-pixel details");
        await JS("window.oldPhoto=current().image");
        WindowState=FormWindowState.Minimized;
        try{
            await Task.Delay(90);
            inject(2002);inject(2003);RemovePicture(2,2002);
            ControlBoard("older");
            Check(panelDirty&&shots.Count==2&&selection==1&&pinned&&shots[0].Serial==2003&&!shots[0].InPanel,
                "minimized panel skips JPEG publication while native history and navigation remain active");
        }finally{WindowState=FormWindowState.Normal;}
        await TestCondition("feed.length===2&&feed[0].report.id===2003&&current().report.id===2001&&current().image===window.oldPhoto&&paused&&performance.now()-feed[0].stamp>=1000",
            "restore reuses decoded JPEG with accurate age, pinned history and no withdrawn frame");
        await JS("delete window.oldPhoto");
        WindowState=FormWindowState.Minimized;
        try{
            await Task.Delay(90);
            for(int i=2010;i<2034;i++)inject(i);
            Check(panelDirty&&shots.Count==20&&selection==19&&shots[19].Serial==2001&&shots.Count(x=>!x.InPanel)==19,
                "long minimized burst retains selected picture within the 20-item bound");
        }finally{WindowState=FormWindowState.Normal;}
        await TestCondition("feed.length===20&&current().report.id===2001&&feed[0].report.id===2033&&paused&&feed.every(x=>x.image.naturalWidth===1152)",
            "one resume refresh matches the capped native history");
        WindowState=FormWindowState.Minimized;
        try{
            await Task.Delay(90);
            while(shots.Count>0)RemovePicture(2,shots[0].Serial);
        }finally{WindowState=FormWindowState.Normal;}
        await TestCondition("feed.length===0&&!current()&&$('mainShot').hidden","all hidden withdrawals clear the restored panel");
    }
    async Task VerifyHostPreview(Peer teammate,byte[] picture){
        int delivered=0;byte[] image=null;int undo=0;
        teammate.OnReport=p=>{
            if(p[1]!=1)return;
            if(p[0]==0x55){Interlocked.Increment(ref undo);return;}
            image=p;Interlocked.Increment(ref delivered);
        };
        int before=shots.Count;
        Check(!ShowingReport&&boardHidden,"self preview check starts from a hidden board");
        mayForward.Reset();
        Task send=SubmitForCheck(picture,false);int number=serial;
        try{
            await TestCondition("current()?.self&&current()?.status==='发送中'&&!$('mainShot').hidden&&$('mainCaption').textContent.includes('我 · 发送中')","local photo shown before even writing to socket");
            Check(delivered==0&&ShowingReport&&selection==0&&!boardHidden&&!pinned&&shots[0].Slot==1&&shots[0].Serial==number,"room host sees own new photo immediately");
            Check(shots.Count==before+1&&!allow&&uploader==null&&listener==null,"local display independent of location and microphone");
            SaveOverlay("host-before-net");
            await Snap("host-local");
            await TestCondition("current().status==='未确认'","pending local picture does not imply receipt");
            Check(shots[0].Status=="未确认"&&delivered==0,"timeout status is reflected on native board");
        }finally{mayForward.Set();}
        await send;
        await TestCondition("current()?.status==='已转发'&&$('mainCaption').textContent.includes('我 · 已转发')&&$('mainCaption').textContent.includes('秒前')","delayed receipt updates existing picture");
        await Task.Delay(100);
        Check(delivered==1&&image!=null&&image[1]==1&&image.Skip(ReportPacket.Prefix).SequenceEqual(picture),"exact preview JPEG reaches one teammate once");
        Check(shots.Count==before+1&&shots[0].Serial==number,"receipt did not duplicate host history");
        SaveOverlay("host-forwarded");
        await Snap("host-confirmed");
        long oldTime=shots[0].At,oldDeadline=visibleUntil;
        OnReport(link,image,reportGeneration);
        await Task.Delay(80);
        Check(shots.Count==before+1&&shots[0].At==oldTime&&visibleUntil==oldDeadline&&shots[0].Status=="已转发","old-style echo cannot duplicate the picture or reset age or timer");
        await TestCondition("feed.filter(x=>x.self).length===1","single local web history entry after receipt");
        await JS("$('older').click()");
        await TestCondition("paused&&!current().self","rewind before speech");
        Check(selection==1&&pinned,"native rewind before local speech");
        await Task.Delay(280);
        await SubmitForCheck(picture,true);int spoken=serial;
        await TestCondition("current()?.self&&current()?.type==='口令'&&!paused&&current()?.status==='已转发'","local speech overrides rewind immediately");
        Check(!pinned&&selection==0&&ShowingReport&&shots[0].Voice&&shots[0].Serial==spoken,"native speech self preview selected");
        var incoming=ReportPacket.Build(picture,spoken,90,false);
        Check(teammate.Report(incoming),"different sender may use same sequence");
        await TestCondition("feed.length===4&&current().self&&unseen>0","simultaneous teammate report kept in history while self preview is visible");
        Check(ShowingReport&&shots[selection].Slot==1&&shots[selection].Serial==spoken,"brief local preview guard");
        await TestCondition("current()?.report?.slot===2&&current().report.id==="+spoken+"&&!paused","newest teammate image follows brief local confirmation");
        Check(ShowingReport&&selection==0&&shots[0].Slot==2,"automatic return to teammate");
        await JS("$('undo').click()");
        await TestCondition("feed.length===3&&current().report.slot===2&&feed.filter(x=>x.self).length===1","undo removes own report only");
        await Task.Delay(150);
        Check(undo==1&&shots.Count==before+2&&shots[0].Slot==2&&shots[0].Serial==spoken&&shots[1].Serial==number,"undo reached teammate and preserved both other images");
        await Task.Delay(300);
        mayForward.Reset();
        var immediate=SubmitForCheck(picture,false);
        try{
            await TestCondition("current()?.self&&current().status==='发送中'","local preview ready for immediate F9");
            await JS("$('undo').click()");
            await Task.Delay(100);
            Check(shots[0].RecallRequested&&shots[0].AwaitingWrite,"undo before transmission sets the cancellation flag");
        }finally{mayForward.Set();}
        await immediate;
        await TestCondition("feed.length===3&&current().report.slot===2","instant undo does not leave a duplicate");
        await Task.Delay(120);
        Check(undo==1&&delivered==2&&shots.Count==before+2,"early undo suppresses both the unsent image and the extra network withdrawal");
        // Exercise the legacy JPEG echo protocol with local preview still enabled.
        var receipt=link.OnReceipt;
        link.OnReceipt=null;link.SetReporting(true);
        await Task.Delay(310);
        await SubmitForCheck(picture,false);
        await TestCondition("current()?.self&&current().status==='房间已收'&&feed.length===4","legacy host returns JPEG as receipt, not a second entry");
        Check(ShowingReport&&shots.Count==before+3&&shots[0].Serial==serial,"legacy local confirmation handled once");
        link.OnReceipt=receipt;link.SetReporting(true);
    }
    sealed class Fixture:Form{
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool SetWindowPos(IntPtr window,IntPtr before,int x,int y,int w,int h,uint flags);
        protected override bool ShowWithoutActivation{get{return true;}}
        public Fixture(string title,bool second){
            Text=title;ShowInTaskbar=false;FormBorderStyle=FormBorderStyle.None;
            StartPosition=FormStartPosition.Manual;Bounds=new Rectangle(-1800,-1300,960,540);
            BackColor=second?Color.DarkOrange:Color.FromArgb(18,55,78);
            Paint+=(s,e)=>{
                e.Graphics.FillRectangle(second?Brushes.Yellow:Brushes.MediumSpringGreen,ClientSize.Width/2-46,ClientSize.Height/2-43,92,86);
                using(var font=new Font("Microsoft YaHei UI",23)){
                    e.Graphics.DrawString(Text,font,Brushes.White,45,48);
                }
            };
            Show();WindowChoice.OwnFixtures.Add(Handle);
            Place(second?110:16,second?60:25,960,540);
        }
        public void Place(int x,int y,int w,int h){
            SetWindowPos(Handle,new IntPtr(1),x,y,w,h,0x50);Invalidate();Update();
        }
        protected override void OnFormClosed(FormClosedEventArgs e){WindowChoice.OwnFixtures.Remove(Handle);base.OnFormClosed(e);}
    }
    void FocusForTest(IntPtr h){
        ForegroundGame.TestButtons.Clear();ForegroundGame.TestForeground=h;checkedAt=-1000;CheckGame();
    }
    void TapTestKey(string action){
        int vk=style.Codes[action];ForegroundGame.TestButtons.Add(vk);CheckGame();
        ForegroundGame.TestButtons.Remove(vk);CheckGame();
    }
    async Task ChooseFixture(string title,bool snapshot){
        await JS("$('pickSource').click()");
        await TestCondition("$('sourceDialog').open&&$('pickList').children.length>=1","window picker opened with own test windows");
        await JS("$('pickQuery').value='"+title+"';$('pickQuery').dispatchEvent(new Event('input'));");
        await TestCondition("$('pickList').children.length===1","filter by window title");
        await JS("$('pickList').firstElementChild.click()");
        if(snapshot)await Snap("window-picker");
        await JS("$('pickConfirm').click()");
        await TestCondition("!$('sourceDialog').open&&window.placement.state.selected&&window.placement.state.title==='"+title+"'","selected exact top-level window");
    }
    async Task VerifyFreePlacement(){
        await JS("$('position').value='free';$('position').dispatchEvent(new Event('input'));$('position').dispatchEvent(new Event('change'));");
        await TestCondition("$('placeDialog').open","custom position opens the editor");
        await JS("$('offsetX').value='0';$('offsetX').dispatchEvent(new Event('input'));$('placeCancel').click()");
        await TestCondition("!$('placeDialog').open&&$('position').value==='br'","cancel restores previous preset");
        Check(style.Corner=="br","cancelled draft never changed native overlay");
        await JS("$('moveBox').click()");
        await TestCondition("$('placeDialog').open&&$('placeShape').textContent.includes('960')","placement preview reads client dimensions");
        await JS("$('offsetX').value='22.5';$('offsetX').dispatchEvent(new Event('input'));$('offsetY').value='70.25';$('offsetY').dispatchEvent(new Event('input'));");
        await Snap("placement-native");
        await JS("$('placeZoom').click()");
        await TestCondition("Math.abs($('placeTile').offsetWidth/$('placeArea').offsetWidth-.58)<.005&&$('offsetX').value==='22.5'&&$('offsetY').value==='70.25'","expanded preview shares offsets");
        await JS("$('placeZoom').click()");
        await TestCondition("Math.abs($('placeTile').offsetWidth/$('placeArea').offsetWidth-.25)<.005","normal size restored after zoom preview");
        await JS("$('placeSave').click()");
        await TestCondition("!$('placeDialog').open&&$('position').value==='free'&&!$('savedInfo').hidden&&$('savedInfo').textContent.includes('已保存')","save free placement");
        Check(style.Corner=="free"&&style.OffsetX==2250&&style.OffsetY==7025,"native dimensions match position editor");
        var saved=Data.Parse(Data.Json(Preferences.Load()));
        Check(saved.Num("offsetX")==2250&&saved.Num("offsetY")==7025&&saved.Str("corner")=="free","position saved to preferences");
        Check(!File.ReadAllText(Preferences.Location).Contains("练习窗口")&&!saved.ContainsKey("target")&&!saved.ContainsKey("general"),"saved setup contains no window title, target handle or mode");
        await JS("$('savedInfo').hidden=true;$('position').value='br';appearance()");
        await Task.Delay(50);
        Publish(new{kind="bootstrap",addresses=Net.Addresses(),folder="",preferences=Preferences.Load()});
        await TestCondition("$('position').value==='free'&&window.placement.offset().offsetX===2250&&window.placement.offset().offsetY===7025","saved offsets restored");
        await Task.Delay(100);
        Check(style.Destination(new Rectangle(-960,100,960,540),false)==new Rectangle(-798,385,240,135),"relative offsets correct on a negative-coordinate monitor");
        var cfg=new OverlaySettings{Corner="free"};
        int placements=0;
        foreach(var r in new[]{new Rectangle(-1920,-400,1920,1080),new Rectangle(30,40,320,200),new Rectangle(-1000,5,960,1360),new Rectangle(6,240,3440,1440),new Rectangle(10,14,780,184)}){
            foreach(int n in new[]{16,25,46})foreach(int x in new[]{0,5000,10000})foreach(int y in new[]{0,5000,10000})foreach(bool zoom in new[]{false,true}){
                cfg.Size=n;cfg.OffsetX=x;cfg.OffsetY=y;
                var rect=cfg.Destination(r,zoom);
                if(!r.Contains(rect)||x==0&&r.Left!=rect.Left||y==0&&r.Top!=rect.Top||
                   x==10000&&r.Right!=rect.Right||y==10000&&r.Bottom!=rect.Bottom)throw new Exception("area clamp mismatch");
                placements++;
            }
        }
        Check(placements==270,"270 combinations of edges, monitors, normal/expanded sizes contained");
    }
    async Task VerifyWindowTrial(){
        Check(!generalMode&&target==null&&!localTrial,"Tarkov is default with no bound window");
        using(var w1=new Fixture("练习窗口 A",false))
        using(var w2=new Fixture("练习窗口 B",true)){
            try{
                await Task.Delay(300);
                await JS("$('useWindow').click()");
                await TestCondition("window.placement.state.general&&!window.placement.state.selected&&$('teamTab').disabled&&$('localTrial').disabled","window mode awaits explicit selection and blocks location");
                Check(!allow&&uploader==null&&listener==null&&link==null&&server==null&&offered.Count==0,"switch alone neither enumerates titles nor starts capture");
                await JS("squadUI.send('source',{command:'select',token:'out-of-list'})");
                await TestCondition("$('sourceHint').textContent.includes('刷新')","unlisted window token rejected");
                await ChooseFixture("练习窗口 A",true);
                Check(target!=null&&target.Choice.Hwnd==w1.Handle&&target.Valid()&&!reporting&&shots.Count==0,"choosing does not start capture");
                await Snap("window-bound");
                await VerifyFreePlacement();
                await JS("$('localTrial').click()");
                await TestCondition("$('liveHeading').textContent.includes('本机试报已开启')&&feed.length===0","offline trial explicitly enabled");
                Check(localTrial&&reporting&&server==null&&link==null&&listener==null&&uploader==null,"trial creates no listener or network room");
                await TestCondition("!$('micRefresh').disabled&&$('micToggle').disabled&&!$('micInput').value","no implicit default microphone");
                await JS("$('micRefresh').click()");
                await TestCondition("!$('micRefresh').disabled&&!$('micInput').value","device refresh never auto-selects or activates");
                Check(physicalInputs.Values.All(m=>MicHardware.Allowed(true,m.Form,m.Name,m.Parent))&&listener==null,"only eligible hardware microphone tokens offered");
                await JS("squadUI.send('speech',{mic:'not-from-device-picker',value:true,confirmed:true,words:'报点',threshold:75})");
                await TestCondition("$('liveResult').textContent.includes('实体麦克风')","refuse stale or unlisted device token");
                Check(listener==null&&reporting&&localTrial,"bad microphone selection preserves manual reporting");
                await JS("$('micRefresh').scrollIntoView({block:'center'})");
                await Snap("mic-native");
                await JS("window.scrollTo(0,0)");
                FocusForTest(w2.Handle);TapTestKey("fire");Trigger(true);
                await Task.Delay(170);
                Check(shots.Count==0&&captureBusy==0&&activeWindow==IntPtr.Zero,"other window in same process cannot trigger speech or key capture");
                FocusForTest(w1.Handle);TapTestKey("fire");
                await TestCondition("feed.length===1&&current().status==='本机试报'&&current().self","actual target JPEG reaches local preview via hotkey handler");
                await Task.Delay(110);CheckGame();
                Check(shots.Count==1&&ShowingReport&&display!=null&&display.Visible,"native report overlay active over selected window");
                var first=ForegroundGame.Area(w1.Handle);
                Check(display.Bounds==style.Destination(first,false),"native overlay at user offsets");
                using(var pic=new Bitmap(shots[0].Photo)){
                    Color c=pic.GetPixel(384,216);
                    Check(c.G>210&&c.R<60&&c.B>95,"captured pixels belong to window A");
                }
                await Snap("window-local");
                ForegroundGame.TestButtons.Add(style.Codes["peek"]);CheckGame();
                Check(display.Bounds==style.Destination(first,true),"F4 uses selected position and scales within target");
                ForegroundGame.TestButtons.Clear();CheckGame();
                w1.Place(53,73,816,456);
                await Task.Delay(180);CheckGame();
                Check(display.Bounds==style.Destination(ForegroundGame.Area(w1.Handle),false),"overlay follows moved and resized window");
                FocusForTest(w2.Handle);
                Check(!display.Visible,"changing foreground hides overlay immediately");
                await Task.Delay(1120);
                FocusForTest(w1.Handle);Trigger(true);
                await TestCondition("feed.length===2&&current().type==='口令'","actual selected window capture in speech handler");
                FocusForTest(IntPtr.Zero);
                await ChooseFixture("练习窗口 B",false);
                await TestCondition("!document.body.classList.contains('inMatch')&&feed.length===0","changing trial window stops local recording and clears samples");
                Check(target.Choice.Hwnd==w2.Handle&&listener==null&&!localTrial,"specific second window bound");
                await JS("$('localTrial').click()");
                await TestCondition("document.body.classList.contains('inMatch')","restart local test on replacement window");
                await Task.Delay(350);FocusForTest(w2.Handle);TapTestKey("fire");
                await TestCondition("feed.length===1&&current().status==='本机试报'","new window possible only after explicit re-selection");
                using(var pic=new Bitmap(shots[0].Photo)){
                    Color c=pic.GetPixel(384,216);Check(c.R>190&&c.G>200&&c.B<30,"new target pixels from B");
                }
                w2.Close();FocusForTest(w1.Handle);
                await TestCondition("!window.placement.state.selected&&$('localTrial').disabled&&!document.body.classList.contains('inMatch')","target close requires a fresh choice");
                Check(generalMode&&target==null&&!reporting&&!localTrial&&shots.Count==0,"no fallback to another process window or screen");
                await JS("$('useEft').click()");
                await TestCondition("!window.placement.state.general&&!$('teamTab').disabled","return to EFT mode");
                Check(!allow&&uploader==null&&!reporting,"return to game mode never auto-restarts upload");
                await JS("$('position').value='br';appearance();$('saveSetup').click();$('savedInfo').hidden=true");
                await Task.Delay(100);
            }finally{FocusForTest(IntPtr.Zero);}
        }
    }
    async Task VerifyWindowRoom(Peer peer,byte[] remote){
        await JS("if(!$('tmBound').checked)$('tmBound').click();$('tmStart').click()");
        await TestCondition("$('tmTimer').textContent.includes('已启动')","timer running before source change");
        var room=link;int previous=shots.Count;
        await JS("$('reportTab').click();$('older').click()");
        await TestCondition("paused&&index()===1","rewind before changing mode");
        await JS("$('useWindow').click()");
        await TestCondition("window.placement.state.general&&$('teamTab').disabled&&!squadUI.room().members[0].enabled&&$('tmTimer').textContent==='未启动'","leaving game mode stops position sharing");
        Check(!allow&&!link.Enabled&&uploader==null&&reporting&&link.Reporting&&link==room&&link.Connected&&shots.Count==previous,"switch keeps room and image history while disabling location");
        Check(pinned&&selection==1,"same history selection retained on source change");
        await JS("squadUI.send('enable',{value:true});squadUI.send('start',{key:10,interval:2,heading:false,confirmed:true})");
        await TestCondition("$('liveResult').textContent.includes('通用窗口')","native location enable rejected outside EFT");
        Check(!allow&&uploader==null&&!link.Enabled&&listener==null&&!Directory.EnumerateFiles(directory).Any(),"no location data or special keys in window mode");
        int sent=0;byte[] wire=null;
        peer.OnReport=p=>{if(p[0]==0x52&&p[1]==1){wire=p;Interlocked.Increment(ref sent);}};
        using(var w=new Fixture("联机练习窗口",false)){
            try{
                await Task.Delay(220);
                await ChooseFixture("联机练习窗口",false);
                await JS("$('moveBox').click();$('offsetX').value='100';$('offsetX').dispatchEvent(new Event('input'));$('offsetY').value='0';$('offsetY').dispatchEvent(new Event('input'));$('placeApply').click()");
                await Task.Delay(100);
                FocusForTest(w.Handle);TapTestKey("fire");
                await TestCondition("current()?.self&&current()?.status==='已转发'&&current()?.report.id==="+serial,"bound window hotkey, host preview and transfer receipt");
                await Task.Delay(130);CheckGame();
                Check(sent==1&&wire!=null&&shots.Count==previous+1&&ShowingReport&&display.Visible,"teammate received one new window report");
                var area=ForegroundGame.Area(w.Handle);
                Check(display.Bounds.Right==area.Right&&display.Bounds.Top==area.Top&&style.Corner=="free","live report flush against top-right corner");
                using(var stream=new MemoryStream(wire,ReportPacket.Prefix,wire.Length-ReportPacket.Prefix))
                using(var received=new Bitmap(stream)){
                    var c=received.GetPixel(384,216);
                    Check(received.Width==768&&received.Height==432&&c.G>210&&c.R<60&&c.B>95,"peer decoded selected window central marker");
                }
                Log("Window report processing "+shots[0].ProcessingMs+" ms, JPEG "+(wire.Length-ReportPacket.Prefix)+" bytes");
                await Task.Delay(335);
                mayForward.Reset();
                try{
                    TapTestKey("fire");
                    await TestCondition("current()?.self&&current()?.status==='发送中'&&current()?.report.id==="+serial,"second selection can be cancelled before wire write");
                    FocusForTest(IntPtr.Zero);
                    await JS("$('freeSource').click()");
                    await TestCondition("!window.placement.state.selected&&$('liveHeading').textContent.includes('仅接收')","release binding leaves only incoming images active");
                }finally{mayForward.Set();}
                await Task.Delay(180);
                Check(sent==1&&shots.Count==previous+1&&!display.Visible&&target==null&&captureBusy==0,"unsent image discarded when target is released");
                FocusForTest(w.Handle);TapTestKey("fire");
                await Task.Delay(100);
                Check(sent==1&&captureBusy==0&&shots.Count==previous+1,"no desktop fallback after unbind");
                peer.Report(ReportPacket.Build(remote,1251,61,false));
                await TestCondition("current()?.report?.id===1251&&current()?.user==='队友A'","unbound receiver still gets teammate reports");
                Check(!display.Visible&&reporting&&shots.Count==previous+2&&activeWindow==IntPtr.Zero,"unbound receiver has no overlay on unrelated apps");
                await JS("$('useEft').click()");
                await TestCondition("!window.placement.state.general&&!$('teamTab').disabled","return to EFT during room");
                Check(link==room&&link.Reporting&&!allow&&!link.Enabled&&uploader==null,"return to EFT preserves current room, no upload resumes");
            }finally{FocusForTest(IntPtr.Zero);peer.OnReport=null;}
        }
    }
    async Task VerifyTrialToRoom(){
        using(var w=new Fixture("入房练习窗口",false)){
            try{
                await JS("if($('netRoom').open)$('netRoom').close();$('reportTab').click();$('useWindow').click()");
                await TestCondition("window.placement.state.general","window mode before trial to room");
                int initialRetries=bindRetries;
                simulateNotReady=1;
                await ChooseFixture("入房练习窗口",false);
                Check(bindRetries>initialRetries&&target!=null&&target.Choice.Hwnd==w.Handle&&!reporting&&captureBusy==0,
                    "transient capture item failure retries only the selected window without taking an image");
                await JS("$('localTrial').click()");
                await TestCondition("$('liveHeading').textContent.includes('本机试报已开启')","trial for room join test");
                await Task.Delay(330);FocusForTest(w.Handle);TapTestKey("fire");
                await TestCondition("feed.length===1&&current()?.status==='本机试报'","trial photo ready before joining");
                FocusForTest(IntPtr.Zero);
                await JS("$('roomBtn').click();$('netCreate').click();$('netKind').value='local';$('netKind').dispatchEvent(new Event('change'));$('netIp').value='127.0.0.1';$('netGo').click()");
                await TestCondition("!$('netManage').hidden&&squadUI.room()&&feed.length===0&&!document.body.classList.contains('inMatch')","room entry clears offline trial photos");
                Check(link!=null&&link.Connected&&!link.Reporting&&!reporting&&!localTrial&&!allow&&shots.Count==0&&listener==null&&uploader==null,"joining never converts local trial into broadcasting");
                FocusForTest(w.Handle);TapTestKey("fire");
                await Task.Delay(130);
                Check(shots.Count==0&&captureBusy==0&&target!=null,"joining with a chosen target leaves hotkey inactive");
                await JS("$('netLeave').click()");
                await TestCondition("!squadUI.room()","closed trial test room");
            }finally{FocusForTest(IntPtr.Zero);}
        }
    }
    async Task<bool> FeedUtterance(PcmInput pipe,string word){
        var audio=await Task.Run(()=>{
            using(var t=new System.Speech.Synthesis.SpeechSynthesizer())
            using(var target=new MemoryStream()){
                var zh=t.GetInstalledVoices().FirstOrDefault(x=>x.Enabled&&x.VoiceInfo.Name=="Microsoft Huihui Desktop");
                if(zh==null)return (byte[])null;
                t.SelectVoice(zh.VoiceInfo.Name);
                t.SetOutputToAudioStream(target,new System.Speech.AudioFormat.SpeechAudioFormatInfo(
                    16000,System.Speech.AudioFormat.AudioBitsPerSample.Sixteen,System.Speech.AudioFormat.AudioChannel.Mono));
                t.Speak(word);t.SetOutputToNull();return target.ToArray();
            }
        });
        if(audio==null){Log("SKIP no zh-CN test synthesizer");return false;}
        var samples=new byte[1024];var sw=Stopwatch.StartNew();
        for(int i=-8192;i<audio.Length+20224&&!pipe.Ended;i+=1024){
            Array.Clear(samples,0,samples.Length);
            if(i>=0&&i<audio.Length)Buffer.BlockCopy(audio,i,samples,0,Math.Min(samples.Length,audio.Length-i));
            pipe.Push(samples,samples.Length);
            int left=(int)((i+9216)/32-sw.ElapsedMilliseconds);
            if(left>0)await Task.Delay(left);
        }
        return true;
    }
    async Task CheckRestrictedNetwork(){
        // Substitute a local transport in the test WebView. Use the real join form,
        // native timeout state, cancellation, configuration and progress UI.
        await JS(@"(()=>{
          window.preservedPeer=window.Peer;
          window.routeTest={mode:'blocked',count:0,closed:0,active:0};
          const test=window.routeTest;
          window.Peer=class{
            constructor(id,settings){
              this.handles={};this.mode=test.mode;this.destroyed=false;
              test.count++;test.active++;
              if(this.mode==='changed')this.mode=test.count===1?'blocked':'signal';
              if(this.mode==='worse')this.mode=test.count===1?'blocked':'silent';
              const cfg=settings.config;
              const urls=cfg.iceServers.flatMap(server=>[server.urls].flat());
              test.tcp=urls.some(url=>url.endsWith('?transport=tcp'));
              test.original=urls.some(url=>url.startsWith('turn:')&&!url.includes('?'));
              test.only=cfg.iceTransportPolicy==='relay'&&urls.length===1&&urls[0]==='turns:relay.example.com:443?transport=tcp'&&cfg.iceServers[0].credential==='test-turn-pass';
              test.hasCustom=urls.some(url=>url.includes('relay.example.com'));
              setTimeout(()=>{
                if(this.destroyed||this.mode==='idle')return;
                if(this.mode==='signal'){this.handles.error({type:'socket-error'});return}
                this.handles.open();
              },35);
            }
            on(n,f){this.handles[n]=f}
            destroy(){this.destroyed=true;test.closed++;test.active--;this.handles.close?.()}
            connect(peer){
              const handlers={},events={};
              const pc={remoteDescription:null,addEventListener:(n,f)=>events[n]=f};
              if(this.mode==='clogged'){
                 const dataChannel=new EventTarget();
                 test.busy=true;test.sent=0;test.checks=0;
                 Object.defineProperty(dataChannel,'bufferedAmount',{get(){test.checks++;return test.busy?300000:0}});
                 test.release=()=>{test.busy=false;dataChannel.dispatchEvent(new Event('bufferedamountlow'))};
                 setTimeout(()=>{pc.remoteDescription={type:'answer'};events.signalingstatechange();handlers.open()},50);
                 return {peer,serialization:'raw',open:true,peerConnection:pc,dataChannel,on:(n,f)=>handlers[n]=f,
                   send:payload=>{test.sent++;test.valid=payload instanceof ArrayBuffer&&payload.byteLength>0&&!test.busy;
                     setTimeout(()=>handlers.close(),50)},close:()=>{}};
              }
              setTimeout(()=>{
                 if(this.destroyed)return;
                 if(this.mode==='gone'){this.handles.error({type:'peer-unavailable'});return}
                 if(this.mode!=='silent'){
                   pc.remoteDescription={type:'answer'};
                   events.signalingstatechange?.();
                   events.icecandidateerror?.({url:'turn:test.invalid',errorCode:701});
                 }
                 handlers.close();
              },65);
              return {peer,serialization:'raw',peerConnection:pc,on:(n,f)=>handlers[n]=f,close:()=>{}};
            }
          };
          $('netJoin').click();
          $('netInvite').value='P1/'+'c'.repeat(32)+'/'+'a'.repeat(43);
          $('netInvite').dispatchEvent(new Event('input'));
          $('netAdvanced').open=true;
        })()");
        await TestCondition("!!window.routeTest&&window.Peer!==window.preservedPeer&&!$('netAdvanced').hidden","local transport fixture ready, no public connection");
        await JS("$('netCustom').click();$('netRelayHost').value='https://wrong.example.com';$('netRelayUser').value='fixture';$('netRelayPass').value='test-turn-pass';$('netGo').click()");
        await TestCondition("$('netStatus').textContent.includes('有效的 TURN')&&!$('netGo').disabled&&routeTest.count===0","invalid relay endpoint rejected before admission");
        await JS("$('netRelayHost').value='relay.example.com';$('netRelayOnly').click();$('netGo').click()");
        await TestCondition("!$('netGo').disabled&&$('netStatus').textContent.includes('联机 3')&&$('netStatus').textContent.includes('指定的加密中继')","restricted relay did not silently fall back to a direct route");
        await TestCondition("routeTest.count===2&&routeTest.only&&routeTest.active===0&&$('netRelayPass').value===''&&$('netRelayUser').value===''&&!$('netCustom').checked","temporary relay used once for two attempts and then cleared");
        Check(rtc==null&&link==null&&!reporting&&listener==null&&!joining,"failed relay keeps room, capture and mic offline");
        await JS("routeTest.mode='blocked';routeTest.count=0;$('netGo').click()");
        await TestCondition("!$('netGo').disabled&&$('netStatus').textContent.includes('中继协商出错')&&routeTest.count===2","unreachable relay distinguished from a missing host");
        await TestCondition("routeTest.tcp&&routeTest.original&&!routeTest.hasCustom&&$('netProgress').querySelectorAll('.done').length===2","default UDP and TCP both retained, no temporary credentials reused");
        await JS("$('netInvite').value='P1/…（演示邀请）';$('netStatus').scrollIntoView({block:'nearest'})");
        await Snap("network-status");
        await JS("$('netInvite').value='P1/'+'c'.repeat(32)+'/'+'a'.repeat(43);routeTest.mode='gone';routeTest.count=0;$('netGo').click()");
        await TestCondition("!$('netGo').disabled&&$('netStatus').textContent.includes('未找到房主')&&routeTest.count===1","server rejection stops immediately without a second attempt");
        await JS("routeTest.mode='silent';routeTest.count=0;$('netGo').click()");
        await TestCondition("!$('netGo').disabled&&$('netStatus').textContent.includes('房主未响应')&&routeTest.count===2","unanswered room indicates stage two");
        await JS("routeTest.mode='signal';routeTest.count=0;$('netGo').click()");
        await TestCondition("!$('netGo').disabled&&$('netStatus').textContent.includes('联机 1')&&routeTest.count===2","signaling outage indicates stage one");
        await JS("routeTest.mode='changed';routeTest.count=0;$('netGo').click()");
        await TestCondition("!$('netGo').disabled&&$('netStatus').textContent.includes('联机 1')&&routeTest.count===2&&$('netProgress').querySelectorAll('.done').length===0","retry does not reuse first attempt's relay failure after losing signaling");
        await JS("routeTest.mode='worse';routeTest.count=0;$('netGo').click()");
        await TestCondition("!$('netGo').disabled&&$('netStatus').textContent.includes('联机 2')&&routeTest.count===2&&$('netProgress').querySelectorAll('.done').length===1","retry with silent owner ignores stale first answer");
        await JS("routeTest.mode='clogged';routeTest.count=0;$('netGo').click()");
        await TestCondition("routeTest.checks>0&&routeTest.sent===0&&$('netGo').disabled","WebRTC buffers withhold writes while full");
        await JS("routeTest.release()");
        await TestCondition("routeTest.valid&&routeTest.sent===1&&!$('netGo').disabled&&routeTest.count===1","draining the browser buffer resumes the exact pending TLS record without reconnecting");
        await JS("routeTest.mode='idle';routeTest.count=0;$('netGo').click()");
        await TestCondition("routeTest.active===1&&$('netGo').disabled","pending connection can be cancelled");
        await JS("$('netCancel').click()");
        await TestCondition("routeTest.active===0&&!$('netGo').disabled&&$('netProgress').hidden","cancel clears progress and any active peer");
        await Task.Delay(850);
        await TestCondition("routeTest.count===1&&routeTest.active===0","cancel does not wake a late reconnect");
        await JS("routeTest.mode='signal';routeTest.count=0;$('netGo').click()");
        await TestCondition("routeTest.count===1&&routeTest.active===0&&$('netStatus').textContent.includes('重试')","first transient failure enters a cancellable retry delay");
        await JS("$('netCancel').click()");
        await Task.Delay(850);
        await TestCondition("routeTest.count===1&&routeTest.active===0&&!$('netGo').disabled","cancel during retry cannot create a stale connection");
        await JS("$('netAdvanced').open=true;$('netCustom').click();$('netRelayUser').value='extra';$('netRelayPass').value='one-use';$('netInvite').value='T1/';$('netInvite').dispatchEvent(new Event('input'))");
        await TestCondition("$('netAdvanced').hidden&&!$('netCustom').checked&&!$('netRelayPass').value&&!$('netRelayUser').value","switching to the private invite discards temporary credentials");
        await JS("window.Peer=window.preservedPeer;delete window.routeTest;delete window.preservedPeer;$('netInvite').value=''");
    }
    sealed class PositionFixture:IShotKey{
        public int Count;
        internal readonly string DirectoryName=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"fix-"+Guid.NewGuid().ToString("N"));
        public PositionFixture(){Directory.CreateDirectory(DirectoryName);}
        public bool Ready(out string reason){reason="";return true;}
        public bool Press(){
            int n=Interlocked.Increment(ref Count);
            string name=DateTime.Now.ToString("yyyy-MM-dd'['HH-mm']'")+"_7.86, 38.06, -27.57_-0.03307, -0.13322, 0.00384, -0.99053_21.87 ("+n+").png";
            File.WriteAllBytes(Path.Combine(DirectoryName,name),Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jRz0AAAAASUVORK5CYII="));
            return true;
        }
    }
    async Task VerifyRefreshVoice(IntPtr front,Func<PcmInput> audio,Func<int> streams){
        int before=streams();var here=new PositionFixture();var there=new PositionFixture();
        FocusForTest(front);
        await JS("$('useEft').click()");
        await TestCondition("!window.placement.state.general&&!$('teamTab').disabled","EFT fixture can listen for position commands");
        await JS("$('roomBtn').click();$('netCreate').click();$('netKind').value='local';$('netKind').dispatchEvent(new Event('change'));$('netIp').value='127.0.0.1';$('netMap').value='1';$('netPassword').value='';$('netGo').click()");
        await TestCondition("!$('netManage').hidden&&squadUI.room()?.fixRefresh","local host advertises position refresh");
        await JS("$('netDone').click();$('teamTab').click();$('tmEnable').click()");
        await TestCondition("squadUI.teamOpen()&&!$('tmSync').hidden&&squadUI.room().members[0].enabled","room enables receive-only before voice");
        Check(listener==null&&uploader==null&&!reporting&&before==streams(),"no implicit voice or capture when opening positions");
        GameKey.FixtureKey=here;
        try{
            using(var peer=new Peer(link.Invite,"队友甲","","",v=>{},()=>{})){
                peer.Start();peer.SetEnabled(true);
                var remote=new UploadSession(peer,there.DirectoryName,2,false,there,v=>{},()=>true,true,true);
                remote.Begin();
                try{
                    await TestCondition("squadUI.room().members.length===2&&squadUI.room().members[1].enabled","second member consents to on-demand refresh");
                    await JS("$('tmBound').click();$('tmRespond').click()");
                    await TestCondition("!$('tmBound').checked&&!$('tmRespond').checked","new permission requires consent again");
                    await JS("$('tmRespond').click();$('tmGap').value='';$('tmDemand').click();$('speechConfidence').value='25';$('tmSyncOpen').click()");
                    await TestCondition("$('tmVoiceDlg').open&&$('tmCommand').value==='更新位置'&&$('tmVoiceOn').checked&&$('tmGap').disabled&&$('tmGap').value==='5'&&!!$('tmMic').value&&$('tmMic').value===$('micInput').value","saved mic shared, no timer in demand mode");
                    await JS("$('tmVoiceOn').click();$('tmVoiceClose').click();$('tmRespond').click()");
                    await TestCondition("$('tmHelp').textContent.includes('启用位置口令')&&$('tmStart').disabled","no untriggerable demand-only mode");
                    await JS("$('tmRespond').click();$('tmSyncOpen').click();$('tmVoiceOn').click();$('tmCommand').value='红框标记';$('tmVoiceSave').click()");
                    await TestCondition("$('tmValidation').classList.contains('error')&&$('tmValidation').textContent.includes('口令')","conflicting commands cannot be saved");
                    await JS("$('tmCommand').value='更新位置';$('tmVoiceSave').click()");
                    await TestCondition("$('tmValidation').textContent.includes('已保存')","save position preference without arming a device");
                    var pref=Data.Parse(Data.Json(Preferences.Load()));
                    Check(pref.Flag("syncVoice")&&pref.Str("syncWord")=="更新位置"&&pref.Flag("acceptRefresh")&&pref.Flag("onDemand")&&!pref.Flag("confirmed")&&listener==null,"voice preferences persist without runtime permission");
                    await JS("$('tmTalk').click()");
                    await TestCondition("$('tmMicStatus').textContent.includes('仅监听')&&!$('tmTalk').disabled","position-only microphone enabled via explicit click");
                    Check(positionMic&&listener!=null&&listener.Listening&&!reporting&&streams()==before+1&&voiceLead==0,"position-only listening has one input and no pre-roll");
                    await Snap("taclink-position-voice");
                    if(await FeedUtterance(audio(),"更新位置吗")){
                        await Task.Delay(180);
                        Check(here.Count==0&&there.Count==0&&shots.Count==0,"question does not trigger either screenshot type");
                        await FeedUtterance(audio(),"更新位置");
                        await TestCondition("$('tmSpeechNote').textContent.includes('1 名队友')&&squadUI.renderMini().players.length===1","receive-only voice triggers only consenting remote, new sample returns");
                        Check(here.Count==0&&there.Count==1&&uploader==null&&shots.Count==0&&recentVoiceFrames.Count==0,"requester can remain receive-only, no report or voice image");
                    }
                    await JS("$('tmTalk').click()");
                    await TestCondition("$('tmMicStatus').textContent.includes('已关闭')","independent voice stops without leaving");
                    await JS("$('tmVoiceClose').click()");
                    await Snap("taclink-position-controls");
                    directory=here.DirectoryName;Publish(new{kind="folder",folder=directory});
                    await TestCondition("$('tmDir').textContent.includes('fix-')","simulated original screenshot directory selected");
                    await JS("$('tmBound').click();$('tmStart').click()");
                    await JS("$('tmListMode').click()");
                    await TestCondition("$('tmTimer').textContent==='仅按需'&&$('tmDemand').disabled&&$('tmRespond').disabled&&$('tmRoster').textContent.includes('等待更新')","demand uploader locks permissions and resets receive-only label");
                    await JS("$('tmMapMode').click();$('reportTab').click();$('voiceStart').checked=true;$('liveToggle').click()");
                    await TestCondition("$('micState').textContent==='正在监听'&&$('tmMicStatus').textContent.includes('共用')","shared report and position listener active");
                    Check(!positionMic&&streams()==before+2&&reporting&&uploader!=null&&here.Count==0,"one recognition stream for both commands");
                    int remoteCount=there.Count;
                    FocusForTest(IntPtr.Zero);
                    if(await FeedUtterance(audio(),"更新位置")){
                        await TestCondition("$('lastVoice').textContent.includes('前台')","background command suppressed");
                        Check(here.Count==0&&there.Count==remoteCount&&shots.Count==0,"background speech cannot request a teammate shot");
                        FocusForTest(front);
                        await FeedUtterance(audio(),"不要更新位置");
                        Check(here.Count==0&&there.Count==remoteCount&&shots.Count==0,"negative command with shared microphone suppressed");
                        await FeedUtterance(audio(),"更新位置");
                        await TestCondition("$('tmStats').textContent.includes('已发送 1 次')&&squadUI.renderMini().players.length===2&&$('tmSpeechNote').textContent.includes('1 名队友')","one utterance samples this machine and the consenting peer");
                        Check(here.Count==1&&there.Count==remoteCount+1&&mapOverlay.Count==2&&shots.Count==0&&recentVoiceFrames.Count==0&&streams()==before+2,"two position fixes and zero image reports from a shared decoder");
                    }
                    FocusForTest(front);
                    await JS("$('liveToggle').click()");
                    await TestCondition("$('micState').textContent==='已关闭'&&squadUI.isUploading()","stopping shared voice leaves position upload running");
                    await JS("$('teamTab').click();$('tmSyncOpen').click();$('tmTalk').click()");
                    await TestCondition("$('tmMicStatus').textContent.includes('仅监听')","rearm dedicated position command");
                    await JS("$('tmVoiceClose').click();$('tmEnable').click()");
                    await TestCondition("!squadUI.teamOpen()&&!squadUI.isUploading()&&$('tmMicStatus').textContent.includes('已关闭')","disabling positions cancels dedicated listener and timer");
                    Check(listener==null&&uploader==null&&!allow&&!reporting&&audio().Ended,"no position-only input left after master off");
                }finally{remote.Cancel();}
            }
        }finally{GameKey.FixtureKey=null;}
        await JS("$('roomBtn').click();$('netLeave').click()");
        await TestCondition("!squadUI.room()","exit local position voice test room");
    }
    async Task VerifyVoiceAndAim(){
        var a=new LocalMic{Id="USB-A",Name="校验耳麦",Parent=@"USB\fixture1",Form=4};
        var b=new LocalMic{Id="USB-B",Name="校验耳麦",Parent=@"USB\fixture2",Form=4};
        var same=new LocalMic{Id=a.Id,Name=a.Name,Parent=a.Parent,Form=a.Form};
        Check(a.Key==same.Key&&a.Key!=b.Key,"microphone key survives re-enumeration and distinguishes same names");
        var logic=new AimClick();
        Check(!logic.Feed(1,true)&&!logic.Feed(4,true)&&!logic.Feed(2,true)&&logic.Feed(1,true),"right press after left never triggers; subsequent left edge fires");
        Check(!logic.Feed(1,true)&&!logic.Feed(2,true)&&!logic.Feed(8,true)&&!logic.Feed(1,true),"held or released buttons do not repeat");
        logic.Clear();logic.Feed(4,true);
        Check(!logic.Feed(1,false)&&!logic.Feed(1,true),"losing focus clears mouse edges");
        logic.Clear();
        Check(!logic.Poll(true,false)&&logic.Poll(true,true)&&!logic.Poll(true,true)&&!logic.Poll(true,false)&&logic.Poll(true,true),"fallback polling follows genuine button transitions");
        int starts=0;
        PcmInput sink=null;
        MicHardware.Fixtures=new System.Collections.Generic.List<LocalMic>{b,a};
        MicHardware.TestInput=(mic,pipe,ready)=>{
            if(mic.Key!=a.Key)throw new Exception("wrong test device");
            sink=pipe;Interlocked.Increment(ref starts);ready();
            while(!pipe.Ended)Thread.Sleep(10);
        };
        try{
            await JS("if($('netRoom').open)$('netRoom').close();$('micRefresh').click()");
            await TestCondition("$('micInput').options.length===3&&!$('micInput').value","manual choice required before initial save");
            await JS("$('micInput').selectedIndex=2;$('micInput').dispatchEvent(new Event('change'));$('phrases').value='红框标记';$('voiceStart').click();$('voiceLead').value='160';$('savedInfo').hidden=true;$('saveSetup').click()");
            await TestCondition("!$('savedInfo').hidden&&$('savedInfo').textContent.includes('已保存')","saved voice-on preference and unique microphone");
            var pref=Data.Parse(Data.Json(Preferences.Load()));
            Check(pref.Str("deviceKey")==a.Key&&pref.Flag("voiceStart")&&pref.Flag("aimFire")&&pref.Num("voiceLead")==160,"persistent preference is explicit");
            Check(pref.Flag("detail")&&style.Detail,"adaptive HD is enabled by default");
            var prior=Data.Parse(Data.Json(pref));
            foreach(var field in new[]{"aimFire","voiceStart","strictness","deviceKey","voiceLead","verifySpeaker","detail"})prior.Remove(field);
            prior["threshold"]=75;prior["words"]="报点，看这里";
            File.WriteAllText(Preferences.Location,Data.Json(prior));
            var migrated=Data.Parse(Data.Json(Preferences.Load()));
            Check(!migrated.Flag("voiceStart")&&migrated.Str("deviceKey")==""&&migrated.Str("words")=="红框标记"&&migrated.Num("strictness")==25&&migrated.Flag("aimFire")&&migrated.Flag("detail"),"legacy defaults upgrade without enabling mic");
            prior["words"]="敌军出现";
            File.WriteAllText(Preferences.Location,Data.Json(prior));
            migrated=Data.Parse(Data.Json(Preferences.Load()));
            Check(migrated.Str("words")=="敌军出现"&&migrated.Num("offsetX")==pref.Num("offsetX")&&Data.Json(migrated["keys"])==Data.Json(pref["keys"]),"legacy custom keywords, position and key bindings preserved");
            foreach(var k in new[]{"syncVoice","syncWord","acceptRefresh","onDemand"})prior.Remove(k);
            prior["words"]="更新位置";
            File.WriteAllText(Preferences.Location,Data.Json(prior));
            migrated=Data.Parse(Data.Json(Preferences.Load()));
            Check(migrated.Str("words")=="更新位置"&&!migrated.Flag("syncVoice")&&!migrated.Flag("onDemand"),"legacy report command keeps its old action on upgrade");
            Preferences.Save(pref);
            Check(!File.ReadAllText(Preferences.Location).Contains(a.Name)&&!File.ReadAllText(Preferences.Location).Contains(a.Id)&&starts==0,"settings omit endpoint names and raw IDs; saving never listens");
            await JS("$('voiceStart').checked=false;$('micInput').selectedIndex=0;$('micInput').dispatchEvent(new Event('change'));$('aimFire').click()");
            MicHardware.Fixtures=new System.Collections.Generic.List<LocalMic>{same,b};
            Publish(new{kind="bootstrap",addresses=Net.Addresses(),folder="",preferences=Preferences.Load()});
            await TestCondition("$('micInput').selectedIndex===1&&$('voiceStart').checked&&$('aimFire').checked&&$('voiceLead').value==='160'","restore selects the saved endpoint after reordering");
            Check(!reporting&&starts==0&&listener==null,"restoration only, still muted");
            await JS("$('calibrateOpen').click()");
            await TestCondition("$('calibration').open&&!$('calStart').disabled","calibration opens without acquiring mic");
            await Snap("voice-calibration");
            await JS("$('calCancel').click()");
            Check(starts==0,"dismissing calibration does not activate input");
            using(var w=new Fixture("语音与开火验证",false)){
                await Task.Delay(180);
                await ChooseFixture("语音与开火验证",false);
                await JS("$('localTrial').click()");
                await TestCondition("$('micState').textContent==='正在监听'","one-click trial restores matching hardware and voice");
                Check(starts==1&&listener!=null&&listener.Listening&&listener.DeviceKey==a.Key&&shots.Count==0,"exactly one live endpoint, no startup image");
                await JS("$('savedInfo').hidden=true;$('saveSetup').click()");
                await TestCondition("!$('savedInfo').hidden&&$('savedInfo').textContent.includes('已保存')","saving while mic is live");
                Check(Data.Parse(Data.Json(Preferences.Load())).Flag("voiceStart"),"saving active mic persists one-click intent");
                await JS("$('savedInfo').hidden=true;window.scrollTo(0,0)");
                await TestCondition("$('liveExplanation').textContent.includes('按住右键再点左键')","quick-fire hint shown while enabled");
                await Snap("voice-active");
                FocusForTest(IntPtr.Zero);MouseButtonsChanged(4);MouseButtonsChanged(1);
                Check(captureBusy==0&&shots.Count==0,"mouse combo ignored outside selected target");
                FocusForTest(w.Handle);
                MouseButtonsChanged(1);MouseButtonsChanged(4);MouseButtonsChanged(2);
                Check(captureBusy==0&&shots.Count==0,"right after left is not a report");
                FocusForTest(IntPtr.Zero);
                ForegroundGame.TestForeground=w.Handle;
                MouseButtonsChanged(4);
                CheckGame();
                Check(aimWindow==w.Handle,"right press on refocus survives the next foreground poll");
                MouseButtonsChanged(1);
                await TestCondition("feed.length===1&&current().type==='按键'","right held plus left click captures the intended target");
                await Task.Delay(370);MouseButtonsChanged(1);await Task.Delay(130);
                Check(shots.Count==1&&captureBusy==0,"mouse hold cannot repeat even past cooldown");
                MouseButtonsChanged(2);MouseButtonsChanged(1);
                await TestCondition("feed.length===2","second discrete click while aiming is accepted");
                MouseButtonsChanged(2);MouseButtonsChanged(8);
                await JS("$('aimFire').click()");
                await Task.Delay(400);MouseButtonsChanged(4);MouseButtonsChanged(1);
                Check(shots.Count==2&&!style.AimFire&&captureBusy==0,"disabling combo takes effect immediately");
                await TestCondition("!$('liveExplanation').textContent.includes('右键')","hidden combo hint when disabled");
                await JS("$('aimFire').click()");
                await Task.Delay(670);
                StartLead(w.Handle,160);
                await Task.Delay(450);
                lock(recentVoiceFrames)Check(recentVoiceFrames.Count>0&&recentVoiceFrames.Count<=5&&shots.Count==2,"bounded lead frames stay local before voice confirmation");
                Check(Trigger(true),"voice trigger consumes the lead image");EndLead();
                await TestCondition("feed.length===3&&current().type==='口令'","lead frame appears exactly once after confirmation");
                Check(recentVoiceFrames.Count==0&&shots[0].ProcessingMs>=50,"pre-roll preserves image age and clears unused frames");
                if(await FeedUtterance(sink,"我在这里")){
                    await TestCondition("!$('lastVoice').hidden&&!$('lastVoice').classList.contains('matched')","streamed ordinary speech rejected by live engine");
                    Check(shots.Count==3&&recentVoiceFrames.Count==0,"miss clears all buffered frames without a report");
                    await FeedUtterance(sink,"红框标记");
                    await TestCondition("feed.length===4&&current().type==='口令'&&$('lastVoice').textContent.includes('红框标记')","synthetic PCM passes real streaming model into selected-window capture");
                    Check(shots.Count==4&&shots[0].Voice&&recentVoiceFrames.Count==0,"one accepted utterance produces one report");
                    await Snap("voice-hit");
                }
                await JS("$('localTrial').click()");
                await TestCondition("!document.body.classList.contains('inMatch')&&$('micState').textContent==='已关闭'","stop disarms microphone and clears the report board");
                Check(sink.Ended&&listener==null&&shots.Count==0,"capture pipeline shut down on stop");
                FocusForTest(IntPtr.Zero);MicHardware.Fixtures=new System.Collections.Generic.List<LocalMic>{b};
                await JS("$('localTrial').click()");
                await TestCondition("$('liveResult').textContent.includes('未连接')&&!$('micInput').value","missing saved mic never substitutes the same-name device");
                Check(localTrial&&reporting&&listener==null&&starts==1,"manual reporting remains enabled if saved microphone is absent");
                await JS("$('localTrial').click()");
                await TestCondition("!document.body.classList.contains('inMatch')","end trial before room test");
                MicHardware.Fixtures=new System.Collections.Generic.List<LocalMic>{same,b};
                await JS("$('roomBtn').click();$('netCreate').click();$('netKind').value='local';$('netKind').dispatchEvent(new Event('change'));$('netIp').value='127.0.0.1';$('netGo').click()");
                await TestCondition("!$('netManage').hidden&&squadUI.room()","room available with voice-on preference");
                Check(!reporting&&listener==null&&starts==1&&shots.Count==0&&!allow,"joining a room still cannot start mic, images or GPS");
                await JS("$('netDone').click();$('liveToggle').click()");
                await TestCondition("$('micState').textContent==='正在监听'","one-click room start restores mic");
                Check(reporting&&link.Reporting&&starts==2&&listener.Listening&&shots.Count==0,"voice active only after explicit report start");
                await JS("$('liveToggle').click()");
                await TestCondition("!document.body.classList.contains('inMatch')&&$('voiceStart').checked","normal stop preserves next start preference");
                Check(listener==null&&sink.Ended,"stopping room reports ends the microphone stream");
                await JS("$('liveToggle').click()");
                await TestCondition("$('micState').textContent==='正在监听'","second start requires no device reselection");
                Check(starts==3&&listener.Listening&&sink!=null,"stream restarted once");
                sink.End();
                await TestCondition("$('liveResult').textContent.includes('断开')","mic disconnection is visible; no auto-switch");
                Check(listener==null&&reporting&&starts==3,"device loss does not disable the manual triggers");
                await JS("$('micRefresh').click()");
                await TestCondition("!!$('micInput').value&&!$('micToggle').disabled","refresh selects but does not reopen saved device");
                await JS("$('micToggle').click()");
                await TestCondition("$('micState').textContent==='正在监听'","explicit re-enable succeeds");
                await JS("$('micToggle').click()");
                await TestCondition("!$('voiceStart').checked&&!$('micToggle').disabled","manual mic-off disables next auto-start");
                await JS("$('savedInfo').hidden=true;$('aimFire').click();$('imageDetail').value='0';$('imageDetail').dispatchEvent(new Event('change'));$('saveSetup').click()");
                await TestCondition("!$('savedInfo').hidden&&$('savedInfo').textContent.includes('已保存')","saved preference after disabling both shortcuts");
                var off=Data.Parse(Data.Json(Preferences.Load()));
                Check(!off.Flag("detail")&&!style.Detail,"bandwidth-saving mode is live and persisted");
                Check(!off.Flag("voiceStart")&&!off.Flag("aimFire")&&off.Str("deviceKey")==a.Key,"off states and selected device saved independently");
                await JS("$('liveToggle').click()");
                await TestCondition("!document.body.classList.contains('inMatch')","reports disabled");
                await JS("$('imageDetail').value='1';$('imageDetail').dispatchEvent(new Event('change'))");
                Publish(new{kind="bootstrap",addresses=Net.Addresses(),folder="",preferences=Preferences.Load()});
                await TestCondition("$('imageDetail').value==='0'&&!$('aimFire').checked&&!$('voiceStart').checked&&!$('micRefresh').disabled","reload preserves bandwidth-saving mode and disabled shortcuts");
                await JS("$('liveToggle').click()");
                await TestCondition("document.body.classList.contains('inMatch')&&!$('micRefresh').disabled","manual-only mode starts cleanly");
                Check(starts==4&&listener==null&&reporting,"no implicit microphone when saved off");
                await JS("$('roomBtn').click();$('netLeave').click()");
                await TestCondition("!squadUI.room()&&!document.body.classList.contains('inMatch')","leaving disarms all inputs");
                await JS("if($('netRoom').open)$('netRoom').close();$('calibrateOpen').click();$('enroll').click();$('calStart').click()");
                await TestCondition("$('calibration').open&&$('calPrompt').textContent.includes('红框标记')","calibration only starts on explicit opt in");
                Check(listener!=null&&listener.Calibrating&&!reporting&&starts==5,"calibration cannot broadcast");
                if(await FeedUtterance(sink,"红框标记")){
                    await TestCondition("document.querySelectorAll('#calSteps .complete').length===1","first calibration utterance accepted");
                    foreach(var line in new[]{"红框标记","红框标记","我在这里","后面还有人"})await FeedUtterance(sink,line);
                    await TestCondition("$('calPrompt').textContent.includes('推荐门槛')&&$('calHint').textContent.includes('加密')","five-sample recommendation and local speaker enrollment");
                    Check(sink.Ended&&listener==null&&shots.Count==0&&LocalVoiceProfile.Load(a.Key)!=null,"calibration releases input and persists only protected features");
                    await Snap("calibration-result");
                    await JS("$('calStart').click()");
                    await TestCondition("!$('calibration').open&&$('verifySpeaker').checked&&$('savedInfo').textContent.includes('已保存')","apply recommended level and enable optional verification");
                    await JS("$('forgetSpeaker').click();$('forgetSpeaker').click()");
                    await TestCondition("!$('verifySpeaker').checked&&$('savedInfo').textContent.includes('已清除')","clear voice template through the interface");
                    Check(!File.Exists(LocalVoiceProfile.FileName),"profile really removed");
                    Check(!Data.Parse(Data.Json(Preferences.Load())).Flag("verifySpeaker"),"deleted voice verification cannot be silently re-enabled on reboot");
                }else await JS("$('calCancel').click()");
                await VerifyRefreshVoice(w.Handle,()=>sink,()=>starts);
            }
        }finally{MicHardware.Fixtures=null;MicHardware.TestInput=null;FocusForTest(IntPtr.Zero);}
    }
    async Task CheckTeamSetup(){
        await JS("$('teamTab').click()");
        await TestCondition("$('tmBindKey').textContent==='F6'&&$('tmGesture').value==='toggle'&&!$('tmAtlas').hidden","F6 tap and offline atlas available without joining");
        await JS("$('tmAtlas').click()");
        await TestCondition("$('atlasDialog').open&&$('atlasCanvas').clientWidth>700&&$('atlasMap').options.length===13&&$('atlasCount').textContent==='1 / 13'","offline atlas loads with 13 maps");
        await TestCondition("$('atlasCanvas').dataset.terrain==='1'&&TacticalMap.oriented(squadMaps[0]).layers.has('structure')","local terrain loaded with no room");
        await Snap("taclink-atlas");
        await JS("$('atlasSpot').value='1';$('atlasSpot').dispatchEvent(new Event('change'))");
        await TestCondition("$('atlasSpot').selectedOptions[0].text==='三层宿舍'&&parseInt($('atlasHome').textContent)>300&&TacticalMap.oriented(squadMaps[0]).pts.find(p=>p[0]==='二层宿舍')[1]<TacticalMap.oriented(squadMaps[0]).pts[1][1]","direct jump to dorms uses reference orientation");
        await Snap("taclink-dorms");
        await JS("window.zoomAtDorm=$('atlasHome').textContent;$('atlasLabels').click()");
        await TestCondition("$('atlasLabels').getAttribute('aria-pressed')==='false'&&$('atlasCanvas').dataset.markCount==='0'&&$('atlasHome').textContent===zoomAtDorm&&$('atlasCanvas').dataset.terrain==='1'","hide names without moving the camera or hiding terrain");
        await JS("$('atlasLabels').click()");
        await TestCondition("$('atlasLabels').getAttribute('aria-pressed')==='true'&&Number($('atlasCanvas').dataset.markCount)>=2","restoring labels keeps both dorms");

        await JS("$('atlasHome').click()");
        await TestCondition("$('atlasSpot').value===''&&$('atlasHome').textContent==='100%'","reset clears landmark focus");
        // Exercise chart hit testing on the local canvas. No OS input or pointer capture.
        await JS(@"(()=>{
            const canvas=$('atlasCanvas'),rect=canvas.getBoundingClientRect();
            const size=TacticalMap.screenSize(canvas),m=TacticalMap.oriented(squadMaps[0]);
            const [l,r,b,t]=m.bounds,[,x,z]=m.pts[1];
            const s=Math.min((size.width-100)/(r-l),(size.height-62)/(t-b));
            const event={button:0,pointerId:777,clientX:rect.left+size.width/2+(x-(l+r)/2)*s,clientY:rect.top+size.height/2-6-(z-(b+t)/2)*s};
            canvas.setPointerCapture=()=>{};
            try{canvas.onpointerdown(event);canvas.onpointerup(event)}
            finally{delete canvas.setPointerCapture}
        })()");
        await TestCondition("$('atlasSpot').value==='1'&&parseInt($('atlasHome').textContent)>300","direct click targets the dorm anchor");
        await JS("$('atlasCanvas').ondblclick()");
        await TestCondition("$('atlasSpot').value===''&&$('atlasHome').textContent==='100%'","double click restores full area");
        await TestCondition("(()=>{const c=$('atlasCanvas'),b=c.getBoundingClientRect(),p=x=>Math.round(x*Math.min(2,devicePixelRatio));return c.width===p(b.right)-p(b.left)&&c.height===p(b.bottom)-p(b.top)})()","canvas matches snapped device pixels");
        for(int i=1;i<=13;i++){
            await JS("$('atlasMap').value='"+i+"';$('atlasMap').dispatchEvent(new Event('change'))");
            await TestCondition("$('atlasCanvas').dataset.terrain==='"+i+"'&&TacticalMap.oriented(squadMaps["+(i-1)+"]).layers.has('ground')","loaded correct ground layer "+i);
            await TestCondition("+$('atlasCanvas').dataset.markCount>0&&+$('atlasCanvas').dataset.markCount<=squadMaps["+(i-1)+"].overview","overview label density "+i);
            if(i==9)await Snap("taclink-center");
            string b64=(await web.ExecuteScriptAsync("$('atlasCanvas').toDataURL('image/png').split(',')[1]")).Trim('"');
            var png=Convert.FromBase64String(b64);
            File.WriteAllBytes(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"map-"+i+".png"),png);
            Check(png.Length>12000,"map rendered in canvas "+i);
            await JS(@"(()=>{
                const picker=$('atlasSpot'),chart=$('atlasCanvas');
                window.spotErrors=[];
                for(let k=0;k<picker.options.length-1;k++){
                    picker.value=String(k);picker.dispatchEvent(new Event('change'));
                    if(chart.dataset.focus!==String(k))spotErrors.push(picker.options[k+1].text);
                }
                $('atlasHome').click()
            })()");
            await TestCondition("spotErrors.length===0&&$('atlasHome').textContent==='100%'","every focused landmark remains visible on map "+i);
        }
        await JS("$('atlasNext').click();$('atlasMore').click()");
        await TestCondition("$('atlasMap').value==='1'&&$('atlasHome').textContent==='140%'","page wraps and zooms on atlas");
        await JS("$('atlasHome').click();$('atlasPrev').click();$('atlasClose').click()");
        await TestCondition("$('atlasMap').value==='13'&&$('atlasHome').textContent==='100%'&&$('netMap').value==='1'&&!squadUI.teamOpen()","atlas independent from room and capture");
        await JS("$('tmExample').click();window.fakeKey=(k='F6',type='keydown',repeat=false)=>document.body.dispatchEvent(new KeyboardEvent(type,{key:k,code:k,bubbles:true,repeat}));window.fakeTap=(k='F6')=>{fakeKey(k);fakeKey(k,'keyup')};fakeKey();fakeKey('F6','keydown',true);fakeKey('F6','keyup')");
        await TestCondition("!$('tmQuick').hidden&&$('tmSmall').width>100&&$('tmQuickText').hidden&&$('tmQuick').offsetHeight===$('tmSmall').offsetHeight&&!$('tmCanvas').hidden","one tap opens preview, ignores repeat and stays through release");
        await Snap("taclink-team");
        await JS("fakeTap()");
        await TestCondition("$('tmQuick').hidden","second tap hides preview");
        await Snap("taclink-team-view");
        await CheckFloorView();
        await JS("$('tmGesture').value='hold';$('tmGesture').dispatchEvent(new Event('change'));fakeKey()");
        await TestCondition("!$('tmQuick').hidden","hold preview opens");
        await JS("fakeKey('F6','keyup');$('tmBind').click();fakeTap('F8')");
        await TestCondition("$('tmQuick').hidden&&bindings.mates==='F6'&&bindName==='mates'&&!$('tmBindNote').hidden","release hides and reserved key is rejected");
        await JS("fakeTap('F1');$('tmFull').click();$('tmArrange').click()");
        await TestCondition("$('tmBindKey').textContent==='F1'&&$('placeDialog').open&&$('placeDialog').clientWidth>500&&!$('placeTeamStyle').hidden&&$('placeZoom').hidden","team placement works directly from team pane");
        await JS("$('placeTeamSize').value='30';$('placeTeamSize').dispatchEvent(new Event('input'));$('placeTeamOpacity').value='66';$('placeTeamOpacity').dispatchEvent(new Event('input'));$('placeCancel').click()");
        await TestCondition("placement.offset().teamSize===24&&placement.offset().teamOpacity===85","cancelling does not apply a draft");
        await JS("$('tmArrange').click();$('placeTeamSize').value='30';$('placeTeamSize').dispatchEvent(new Event('input'));$('placeTeamOpacity').value='66';$('placeTeamOpacity').dispatchEvent(new Event('input'));$('offsetX').value='56.25';$('offsetX').dispatchEvent(new Event('input'));$('offsetY').value='22';$('offsetY').dispatchEvent(new Event('input'))");
        await Snap("taclink-team-place");
        await JS("$('placeSave').click()");
        await TestCondition("!$('placeDialog').open&&!$('savedInfo').hidden&&$('savedInfo').textContent.includes('已保存')","team placement saved from the dialog");
        var pref=Data.Parse(Data.Json(Preferences.Load()));
        Check(pref.Num("teamSize")==30&&pref.Num("teamOpacity")==66&&pref.Num("teamX")==5625&&pref.Num("teamY")==2200&&pref.Str("teamCorner")=="free"&&pref.Flag("teamHold")&&!pref.Flag("teamNear")&&pref.Num("size")!=30,"team options persist separately from report placement");
        await JS("$('savedInfo').hidden=true;$('tmEndDemo').click();$('tmGesture').value='toggle';$('tmGesture').dispatchEvent(new Event('change'));$('tmBind').click();fakeTap('F6');$('tmNear').click();$('tmArrange').click();$('placeTeamSize').value='24';$('placeTeamOpacity').value='85';$('placeAuto').click();$('placeSave').click();$('reportTab').click()");
        await TestCondition("!$('savedInfo').hidden&&$('tmBindKey').textContent==='F6'&&placement.offset().teamCorner==='auto'&&squadUI.nearMode()","defaults restored after team preview");
        Check(uploader==null&&link==null&&!allow&&!reporting&&listener==null,"atlas and position demo are offline");
        await JS("$('savedInfo').hidden=true;delete window.fakeKey;delete window.fakeTap");
    }
    void CheckTeamHotkey(bool withReport){
        using(var w=new Fixture("TACLINK local position fixture",false)){
            try{
                FocusForTest(w.Handle);
                Check(!teamShown&&(nearby==null||!nearby.Visible),"position window starts hidden");
                if(withReport)ControlBoard("latest");
                int key=style.Codes["mates"];
                ForegroundGame.TestButtons.Add(0x11);TapTestKey("mates");ForegroundGame.TestButtons.Clear();
                Check(!teamShown,"modifier plus F6 ignored");
                ForegroundGame.TestButtons.Add(key);CheckGame();CheckGame();
                Check(teamShown&&nearby!=null&&nearby.Visible,"F6 opens position window once");
                ForegroundGame.TestButtons.Clear();CheckGame();
                Check(nearby.Visible&&teamShown&&uploader==null&&captureBusy==0,"toggle remains visible without upload or capture");
                if(withReport){
                    Check(display!=null&&display.Visible&&!display.Bounds.IntersectsWith(nearby.Bounds),"image and map do not overlap");
                    TapTestKey("hide");
                    Check(!display.Visible&&nearby.Visible,"hiding report leaves team visible");
                    TapTestKey("latest");
                }else Check(nearby.Height<65,"compact waiting line before receiving a coordinate");
                FocusForTest(IntPtr.Zero);Check(!nearby.Visible,"team hidden outside target");
                FocusForTest(w.Handle);Check(nearby.Visible,"toggle resumes when target returns");
                TapTestKey("mates");Check(!nearby.Visible&&!teamShown,"F6 hides position independently");
                style.TeamHold=true;
                ForegroundGame.TestButtons.Add(key);CheckGame();
                Check(teamShown&&nearby.Visible,"native hold mode opens");
                ForegroundGame.TestButtons.Remove(key);CheckGame();
                Check(!teamShown&&!nearby.Visible,"native hold mode releases");
                style.TeamHold=false;
            }finally{style.TeamHold=false;FocusForTest(IntPtr.Zero);}
        }
    }
    async Task CheckRoomName(){
        Check(Preferences.Nickname()=="侦察员","successful host remembers local name");
        await JS("$('netClose').click();$('netNick').value=''");
        Publish(new{kind="bootstrap",addresses=Net.Addresses(),folder="",preferences=Preferences.Load(),nickname=Preferences.Nickname()});
        await JS("$('roomBtn').click();$('netJoin').click()");
        await TestCondition("$('netNick').value==='侦察员'&&!$('netForget').hidden","saved default nickname preserved on join after restart");
        using(var host=new RoomHost("127.0.0.1","置顶",1,"check-name"))
        using(var owner=new Peer(host.Invite,"独立房主","check-name",host.HostToken,v=>{},()=>{})){
            owner.Start();
            await JS("$('netInvite').value='"+host.Invite+"';$('netNick').value='临时名字';$('netPassword').value='wrong';$('netGo').click()");
            await TestCondition("!$('netGo').disabled&&$('netManage').hidden&&$('netStatus').classList.contains('error')","wrong password does not admit peer");
            Check(Preferences.Nickname()=="侦察员","failed guest join does not overwrite nickname");
            await JS("$('netNick').value='  蓝狐07 ';$('netPassword').value='check-name';$('netGo').click()");
            await TestCondition("!$('netManage').hidden&&squadUI.room().slot===2","guest successfully joins");
            Check(File.ReadAllText(Preferences.NicknameFile)=="蓝狐07","separate name file contains only trimmed local nickname");
            await JS("$('netLeave').click()");
            await TestCondition("$('netManage').hidden","test guest has left");
        }
        await JS("$('netCreate').click()");
        await TestCondition("$('netNick').value==='蓝狐07'&&!$('netForget').hidden","returning to creation keeps guest name");
        await Snap("nickname-remembered");
        await JS("$('netForget').click()");
        await TestCondition("$('netForget').hidden&&$('netNick').value===''","forget nickname clears input");
        Check(!File.Exists(Preferences.NicknameFile)&&Preferences.Nickname()==""&&Preferences.Load()!=null,"forgetting name keeps all other settings");
        await JS("$('netNick').value='侦察员';$('netInvite').value='';$('netClose').click()");
    }
    async partial void OnReadyForTests(){
        try{
            File.WriteAllText(log,"Native verification"+Environment.NewLine,Encoding.UTF8);
            await TestCondition("document.body?.dataset.desktop==='ready'","WebView2 local page ready");
            Check(!allow&&directory==""&&uploader==null&&link==null,"startup idle");
            await TestCondition("!$('emptyReport').hidden&&feed.length===0","startup shows no synthetic screenshots");
            Check(Text=="战术数据链 TACLINK","TACLINK desktop title");
            var info=FileVersionInfo.GetVersionInfo(Application.ExecutablePath);
            Check(info.CompanyName=="LONGXB"&&info.ProductName=="战术数据链 TACLINK"&&info.FileVersion=="1.3.6.0","EXE metadata credits LONGXB");
            await TestCondition("$('productName').textContent.includes('TACLINK')&&$('productName').textContent.includes('战术数据链')&&document.title==='战术数据链 TACLINK'&&document.querySelector('meta[name=author]').content==='LONGXB'","visible product branding and author");
            await Snap("main-native");
            await CheckTeamSetup();
            await JS("$('showGuide').click()");
            await TestCondition("$('guide').open&&$('guideText').textContent.includes('创建异地房间')&&$('guideText').textContent.includes('拖动定位')","embedded instructions are current");
            await TestCondition("$('guideHeading').textContent.includes('LONGXB')&&$('guideText').textContent.includes('TACLINK.exe')","guide displays publisher and filename");
            await Snap("guide-native");
            await JS("$('guideLicenses').click()");
            await TestCondition("$('guideText').textContent.includes('PeerJS 1.5.5')&&$('guideText').textContent.includes('Microsoft WebView2')&&$('guideText').textContent.includes('tarkov.dev')","embedded third-party notices");
            await JS("$('guideClose').click();$('roomBtn').click()");
            await TestCondition("$('netKind').value==='remote'&&$('netIpWrap').hidden&&$('netGo').textContent.includes('创建异地房间')","a single EXE offers Internet hosting by default");
            await Snap("room-create");
            await JS("$('netJoin').click();$('netInvite').value='P1/missing';$('netGo').click()");
            await TestCondition("!$('netGo').disabled&&$('netStatus').textContent.includes('不完整')","short internet invite rejected locally");
            Check(server==null&&link==null&&rtc==null&&!joining,"failed invite releases offline state");
            Check(Preferences.Nickname()=="","failure does not persist username");
            await CheckRestrictedNetwork();
            await JS("$('netCreate').click();$('netNick').value='侦察员';$('netClose').click();window.scrollTo(0,0)");
            await JS("$('tmGap').value='17';$('size').value='32';$('saveSetup').click()");
            await TestCondition("!$('savedInfo').hidden&&$('savedInfo').textContent.includes('已保存')","settings save");
            var pref=Data.Parse(Data.Json(Preferences.Load()));
            Check(pref.Num("interval")==17&&pref.Num("size")==32&&!pref.ContainsKey("password")&&!pref.ContainsKey("enabled")&&!pref.ContainsKey("folder"),"preferences exclude room and activation");
            await JS("$('tmGap').value='5';$('size').value='25'");
            Publish(new{kind="bootstrap",addresses=Net.Addresses(),folder="",preferences=Preferences.Load()});
            await TestCondition("$('tmGap').value==='17'&&$('size').value==='32'&&$('teamTag').textContent==='关'&&$('tmTimer').textContent==='未启动'","restoring preferences cannot start capture");
            await JS("$('tmGap').value='5';$('size').value='25';$('savedInfo').hidden=true;$('saveSetup').click()");
            await TestCondition("!$('savedInfo').hidden&&$('savedInfo').textContent.includes('已保存')","settings updated");
            await JS("$('savedInfo').hidden=true");
            await VerifyWindowTrial();
            await JS("$('practice').click();$('fire').click();$('older').click()");
            await TestCondition("feed.length===5&&index()===1&&paused","explicit practice and arrows");
            await JS("$('latest').click();window.scrollTo(0,0)");
            await TestCondition("$('savedInfo').hidden&&$('flash').hidden&&!$('popup').hidden","practice preview visible after transient notices");
            await Snap("taclink-practice");
            // Only the program's own illustrated training scene, no desktop capture.
            string sampleData=(await web.ExecuteScriptAsync("source('front').toDataURL('image/jpeg',.86).split(',')[1]")).Trim('"');
            byte[] synthetic;
            using(var stream=new MemoryStream(Convert.FromBase64String(sampleData)))
            using(var bmp=new Bitmap(stream)){synthetic=FrameGrab.Shrink(bmp);}
            Check(synthetic!=null,"test image from local drawing");
            await JS("$('roomBtn').click();$('netKind').value='local';$('netKind').dispatchEvent(new Event('change'));$('netIp').value='127.0.0.1';$('netPassword').value='local test';$('netGo').click()");
            await TestCondition("!$('netManage').hidden&&$('netCode').value.startsWith('T1/127.')","password protected room");
            await Snap("room-native");
            await Task.Delay(650);
            Check(link!=null&&link.Connected&&!link.Enabled&&!allow&&uploader==null&&directory=="","joining does not authorize any position upload or screenshot");
            await JS("$('netDone').click();$('teamTab').click();$('tmEnable').click()");
            await TestCondition("$('tmEnable').getAttribute('aria-checked')==='true'&&$('tmStart').disabled","position can be receive-only");
            Check(link.Enabled&&allow&&uploader==null&&directory=="","receive-only idle");
            CheckTeamHotkey(false);
            await JS("$('tmFill').click();$('tmParse').click()");
            await TestCondition("$('tmParsing').textContent.includes('15.3')&&$('tmParsing').textContent.includes('海关 · 估算 3楼')","native parser and offline floor sample");
            await JS("$('tmParseMap').value='3';$('tmParseMap').dispatchEvent(new Event('change'));$('tmParse').click()");
            await TestCondition("$('tmParsing').textContent.includes('森林 · 未判定楼层')","no false label or stale estimate after changing validation map");
            foreach(var m in Data.Maps){
                string id=m.id.ToString();
                await JS("$('tmParseMap').value='"+id+"';$('tmParseMap').dispatchEvent(new Event('change'));$('tmFill').click();$('tmParse').click()");
                await TestCondition("(()=>{const m=squadMaps["+id+"-1],[x,y,z]=TacticalMap.samplePoints(m)[2],f=TacticalMap.floorAt(m,{x,y,z});return Boolean(f)&&$('tmParseMap').value==='"+id+"'&&$('tmParsing').textContent.includes(m.name+' · 估算 '+f)})()",
                    "map-specific filename validated in native application "+id);
            }
            Check(link.Map==1&&uploader==null&&directory=="","offline map examples leave the room and upload state unchanged");
            await JS("squadUI.send('start',{key:10,interval:2,heading:false,confirmed:false})");
            await TestCondition("$('tmStatus').textContent.includes('确认')","no implicit consent");
            Check(uploader==null,"no screenshot after missing consent");
            string dir=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"UI-tmp-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            directory=dir;Publish(new{kind="folder",folder=directory});
            await Task.Delay(80);
            await JS("$('tmGap').value='2';$('tmBound').click();$('tmStart').click()");
            await TestCondition("$('tmTimer').textContent.includes('已启动')","manual start only");
            await Task.Delay(900);
            Check(uploader!=null&&!Directory.EnumerateFiles(dir).Any(),"non-game window skipped");
            await JS("$('tmEnable').click()");
            await TestCondition("$('tmTimer').textContent==='未启动'&&$('teamTag').textContent==='关'","master off stops uploader");
            Check(!allow&&uploader==null&&link.Connected&&!link.Enabled,"room remains alive when location disabled");
            await JS("$('reportTab').click();$('fire').click();$('older').click();");
            await TestCondition("feed.length===0&&!$('emptyReport').hidden","joining clears local practice images");
            await Snap("waiting-native");
            Check(listener==null&&!reporting&&!link.Reporting,"no live reports or microphone on join");
            await JS("$('liveToggle').click()");
            await TestCondition("$('liveHeading').textContent.includes('已开启')&&feed.length===0&&document.body.classList.contains('inMatch')","game report session starts with clear history");
            Check(reporting&&link.Reporting&&listener==null&&uploader==null&&!allow,"live reports can run alone");
            await SubmitForCheck(synthetic,false);
            await TestCondition("feed.length===1&&current().self&&current().status==='仅自己'&&$('mainCaption').textContent.includes('仅自己')","solo host has a clearly marked local image");
            Check(ShowingReport&&shots.Count==1&&shots[0].Slot==link.Id&&shots[0].Status=="仅自己","solo host native preview");
            await JS("$('undo').click()");
            await TestCondition("feed.length===0","solo host can retract");
            Check(shots.Count==0&&boardHidden,"solo host board cleared after undo");
            await VerifyPanelResume();
            var peer=new Peer(link.Invite,"队友A","local test","",v=>{},()=>{});peer.Start();
            peer.SetEnabled(true);peer.SetReporting(true);
            try{
              await TestCondition("squadUI.room().members.length===2&&squadUI.room().members[1].reports","both in one room");
              byte[] pic;
              using(var bmp=new Bitmap(920,540)){
                using(var g=Graphics.FromImage(bmp)){g.Clear(Color.DarkOliveGreen);g.FillRectangle(Brushes.Orange,410,230,100,80);}
                pic=FrameGrab.Shrink(bmp);
              }
              peer.Report(ReportPacket.Build(pic,104,54,false));
              await TestCondition("feed.length===1&&current().user==='队友A'&&!$('mainShot').hidden","actual report received in main app with team off");
              Check(shots.Count==1&&uploader==null&&captureBusy==0,"received image in native history did not request screenshot");
              await Snap("report-native");
              await JS("$('teamTab').click();$('tmEnable').click()");
              await TestCondition("squadUI.room().members[0].enabled","optional receive enabled without leaving report");
              var fix=new Fix{X=10,Y=7,Z=90,Yaw=240};
              bool sent=await Task.Run(()=>peer.Offer(fix,1,1,160,false,()=>true));
              Check(sent,"position sent to report room");
              await TestCondition("!$('tmCanvas').hidden&&$('tmCount').textContent.includes('1 / 2')&&$('tmRoster').hidden&&squadUI.renderMini().players.length===1","only coords drawn in same app");
              Check(mapOverlay.Count==1&&shots.Count==1&&uploader==null&&reporting,"separate state for image and point");
            CheckTeamHotkey(true);
              await Snap("team-native");
              await JS("$('saveSetup').click()");
              await Task.Delay(200);
              var saved=File.ReadAllText(Preferences.Location);
              Check(!saved.Contains("local test")&&!saved.Contains("队友A")&&!saved.Contains("UI-tmp")&&!saved.Contains("enabled")&&!saved.Contains("running")&&!saved.Contains("allow")&&!saved.Contains("voiceOn"),"saving during room activity stores no sensitive state");
              await JS("$('savedInfo').hidden=true");
              await JS("$('reportTab').click();$('liveToggle').click()");
              await TestCondition("!document.body.classList.contains('inMatch')&&feed.length===0","report toggle clears report data");
              Check(allow&&link.Enabled&&mapOverlay.Count==1&&shots.Count==0&&!reporting,"turning off reports preserves location");
              await JS("$('liveToggle').click()");
              await TestCondition("document.body.classList.contains('inMatch')&&squadUI.room().members[0].reports","reports restarted in same room");
              await Task.Delay(300);
              peer.Report(ReportPacket.Build(pic,105,61,true));
              await TestCondition("feed.length===1&&current().type==='口令'","report after restart");
              await JS("$('teamTab').click();$('tmEnable').click()");
              await TestCondition("$('teamTag').textContent==='关'&&$('tmCanvas').hidden&&feed.length===1","location toggle preserves reports");
              Check(!allow&&mapOverlay.Count==0&&shots.Count==1&&reporting,"native state isolation");
              await Task.Delay(300);
              peer.Report(ReportPacket.Build(pic,106,250,false));
              await TestCondition("feed.length===2","two live images in history");
              await JS("$('history').querySelectorAll('button')[1].click()");
              await TestCondition("current().report.id===105&&paused","thumbnail picks the matching participant and image");
              await Task.Delay(100);
              Check(pinned&&selection==1&&shots[selection].Serial==105,"thumbnail synchronizes the native overlay");
              ControlBoard("latest");
              await TestCondition("current().report.id===106&&!paused","native keyboard selection also updates visible settings panel");
              await JS("$('older').click()");
              await TestCondition("current().report.id===105&&paused","rewind while location disabled");
              Check(selection==1&&pinned,"native overlay history follows previous button");
              await JS("$('latest').click()");
              await TestCondition("current().report.id===106&&!paused","return to latest image");
              Check(selection==0&&!pinned,"native overlay returns to latest");
              peer.Report(ReportPacket.Undo(106));
              await TestCondition("feed.length===1&&current().report.id===105","remote report withdrawal");
              await JS("$('hide').click()");
              await TestCondition("hidden","board hidden on demand");
              Check(boardHidden,"native overlay hidden too");
              await JS("$('reportTab').click()");
              await VerifyHostPreview(peer,synthetic);
              await JS("$('fire').click()");
              await TestCondition("$('liveResult').textContent.includes('没有截图')","out-of-game click does not capture desktop");
              await JS("$('teamTab').click();$('tmEnable').click()");
              await TestCondition("squadUI.room().members[0].enabled","receive toggled on");
              await Task.Delay(100);
              await JS("$('tmBound').click();$('tmStart').click()");
              await TestCondition("$('tmTimer').textContent.includes('已启动')","scheduled position on while live on");
              await JS("$('tmReset').click();$('tmRoundMap').value='8';$('tmRoundOK').click()");
              await TestCondition("squadUI.room().map===8&&$('tmTimer').textContent==='未启动'","map change stops upload");
              Check(uploader==null&&reporting&&link.Reporting&&link.Enabled,"new round retains report feature");
              await VerifyWindowRoom(peer,pic);
            }finally{peer.Dispose();}
            await JS("$('roomBtn').click();$('netLeave').click()");
            await TestCondition("$('netManage').hidden&&$('roomTitle').textContent==='未加入房间'","owner shutdown");
            Check(server==null&&link==null&&uploader==null,"clean shutdown");
            await CheckRoomName();
            await VerifyTrialToRoom();
            await VerifyVoiceAndAim();
            Log("ALL PASS");
        }catch(Exception ex){Log("FAIL "+ex);}
        finally{Close();}
    }
 }
}
