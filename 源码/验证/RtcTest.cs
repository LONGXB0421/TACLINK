using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Drawing;
using System.Diagnostics;
namespace Squad{
 internal partial class Shell{
    static readonly bool provider=Environment.GetEnvironmentVariable("SQUAD_RTC_TEST")=="host";
    static readonly string root=AppDomain.CurrentDomain.BaseDirectory;
    static readonly string report=Path.Combine(root,provider?"HostCheck.txt":"GuestCheck.txt");
    static readonly string address=Path.Combine(root,"SyntheticInvite.tmp");
    void Log(string s){File.AppendAllText(report,s+Environment.NewLine,Encoding.UTF8);}
    partial void InitializationFailed(Exception ex){Log("FAIL "+ex.GetType().Name);}
    async Task JS(string s){await web.ExecuteScriptAsync(s);}
    void Check(bool pass,string s){if(!pass)throw new Exception(s);Log("PASS "+s);}
    async Task Until(Func<bool> test,string note,int ms=30000){
        var clock=Stopwatch.StartNew();
        while(clock.ElapsedMilliseconds<ms){
            if(test()){Log("PASS "+note+" ("+clock.ElapsedMilliseconds+" ms)");return;}
            await Task.Delay(70);
        }
        string state=await web.ExecuteScriptAsync("JSON.stringify([document.body?.dataset?.desktop,$('netStatus')?.textContent,$('liveResult')?.textContent])");
        throw new Exception(note+" timed out "+state);
    }
    async Task Snap(string name){
        await Task.Delay(170);
        using(var stream=File.Create(Path.Combine(root,name+".png")))
          await web.CapturePreviewAsync(Microsoft.Web.WebView2.Core.CoreWebView2CapturePreviewImageFormat.Png,stream);
    }
    async Task WaitJS(string expr,string note,int ms=16000){
        var t=Stopwatch.StartNew();
        while(t.ElapsedMilliseconds<ms){
            if(await web.ExecuteScriptAsync("!!("+expr+")")=="true"){Log("PASS "+note);return;}
            await Task.Delay(80);
        }
        throw new Exception(note+" "+await web.ExecuteScriptAsync("$('netStatus').textContent"));
    }
    async Task Broadcast(int seed,bool voice){
        var remote=link;
        Check(remote.Detail,"both clients negotiate HD support");
        var packet=await Task.Run(()=>{
            using(var pic=new Bitmap(1152,648)){
                var r=new Random(seed);
                using(var g=Graphics.FromImage(pic)){
                    g.Clear(Color.DarkCyan);
                    for(int i=0;i<(voice?4700:330);i++)using(var brush=new SolidBrush(Color.FromArgb(r.Next(256),r.Next(256),r.Next(256))))
                        g.FillRectangle(brush,r.Next(1152),r.Next(648),r.Next(8,40),r.Next(8,40));
                    g.FillRectangle(voice?Brushes.Gold:Brushes.Lime,534,281,84,86);
                }
                byte[] data=FrameGrab.Shrink(pic,remote.Detail);
                return ReportPacket.Build(data,seed,23,voice);
            }
        });
        Check(packet.Length>24576,"multi-chunk synthetic image "+packet.Length+" bytes");
        var t=Stopwatch.StartNew();
        await Task.Run(()=>SubmitCaptured(remote,packet,reportGeneration,liveTime.ElapsedMilliseconds-23));
        await Until(()=>shots.Any(x=>x.Serial==seed&&x.Status=="已转发"),"transfer receipt",13000);
        Log("Approx receipt time incl. polling "+t.ElapsedMilliseconds+" ms");
    }
    async Task CheckRoom(){
        bool loaded=false;
        for(int i=0;i<100&&!loaded;i++){loaded=await web.ExecuteScriptAsync("document.body?.dataset?.desktop==='ready'")=="true";if(!loaded)await Task.Delay(80);}
        Check(loaded&&link==null&&rtc==null,"starts offline with no internet session");
        await JS("$('roomBtn').click()");
        if(provider){
            await JS("$('netCreate').click();$('netKind').value='remote';$('netKind').dispatchEvent(new Event('change'));$('netNick').value='测试房主';$('netTitle').value='自绘场景验收';$('netPassword').value='rtc-guest-check';");
            await Snap("remote-create");
            await JS("$('netGo').click()");
            await Until(()=>link!=null&&link.Connected&&link.Id==1,"peer registration and local owner admission");
            Check(Peer.RemoteInvite(link.Invite)&&server!=null&&link.Invite!=server.Invite&&!link.Invite.Contains("127.0.0.1")&&!link.Invite.Contains("rtc-guest-check"),"shareable invite excludes password and local IP");
            await WaitJS("!$('netManage').hidden&&$('netCode').value.startsWith('P1/')","P1 invite displayed");
            Check(server.BackupInvite==null,"backup listener is off by default");
            await JS("$('netBackup').open=true");
            await WaitJS("$('backupIp').options.length===2&&$('backupStart').disabled","backup requires an explicit network choice");
            await JS("$('backupIp').selectedIndex=1;$('backupIp').dispatchEvent(new Event('change'));$('backupStart').click()");
            await WaitJS("$('backupCode').value.startsWith('T1/127.')&&!$('backupLive').hidden","same room offers opt-in backup invite on a test loopback");
            Check(link.Invite.StartsWith("P1/")&&!String.IsNullOrEmpty(server.BackupInvite),"public invite remains unchanged");
            File.WriteAllText(address,link.Invite,Encoding.ASCII);
        }else{
            await Until(()=>File.Exists(address)&&new FileInfo(address).Length==79,"local handoff of synthetic invite");
            string invitation=File.ReadAllText(address,Encoding.ASCII);
            Check(Peer.RemoteInvite(invitation),"validate P1 invite");
            await JS("window.stagesSeen=new Set();window.chrome.webview.addEventListener('message',evt=>{if(evt.data.kind==='joinStep')window.stagesSeen.add(evt.data.stage)})");
            await JS("$('netJoin').click();$('netInvite').value='"+invitation+"';$('netInvite').dispatchEvent(new Event('input'));$('netNick').value='测试队友';$('netPassword').value='synthetic-typo';$('netGo').click()");
            await WaitJS("!$('netGo').disabled&&$('netStatus').textContent.includes('密码不正确')","wrong password refused on Internet connection",56000);
            Check(link==null&&rtc==null&&server==null&&!reporting&&!allow,"rejected guest remains outside");
            await WaitJS("[1,2,3,4].every(v=>stagesSeen.has(v))","public connection observed all four stages");
            await WaitJS("$('netStatus').textContent.includes('联机 4')&&$('netProgress').querySelectorAll('.done').length===3&&$('netProgress').lastElementChild.classList.contains('failed')","room password failure reported separately from transport");
            await JS("$('netPassword').value='rtc-guest-check';$('netGo').click()");
            await Until(()=>link!=null&&link.Connected&&link.Id==2,"peer and host authenticated in distinct native processes");
            await WaitJS("!$('netManage').hidden&&squadUI.room()?.members.length===2","two participants visible in guest UI");
        }
        Check(!allow&&!reporting&&!link.Reporting&&uploader==null&&listener==null&&shots.Count==0,"joining does not arm sensors or reports");
        if(!provider)await WaitJS("$('netRoute').textContent.includes('直接连接')||$('netRoute').textContent.includes('中继连接')","WebRTC route is displayed",8500);
        await JS("$('netDone').click();$('reportTab').click();$('liveToggle').click()");
        await WaitJS("squadUI.room()?.members.length===2&&squadUI.room().members.every(m=>m.reports)","both peers opted into reports",80000);
        if(provider){
            await Task.Delay(500);
            int alsoReceived=0;
            using(var local=new Peer(server.BackupInvite,"备用队友","rtc-guest-check","",_=>{},()=>{})){
                local.OnReport=b=>{if(b[0]==0x52&&ReportPacket.Number(b)==90501)Interlocked.Increment(ref alsoReceived);};
                local.Start();local.SetReporting(true);
                await WaitJS("squadUI.room()?.members.length===3&&squadUI.room().members.every(m=>m.reports)","both P1 and T1 members in one live roster");
                await JS("$('roomBtn').click();$('netBackup').open=true");
                await WaitJS("!$('netBackup').hidden&&$('backupCode').value.startsWith('T1/')","reopening room preserves active backup");
                // Public help screenshot uses example captions instead of even a short-lived test invitation.
                await JS("$('netCode').value='P1/…（异地邀请示意）';$('backupCode').value='T1/…（备用邀请示意）'");
                await Snap("mixed-room");
                await JS("$('backupStop').click()");
                await WaitJS("$('backupCode').value===''&&!$('backupPick').hidden&&$('netCode').value.startsWith('P1/')","stop only the backup listener");
                await JS("$('netDone').click()");
                WindowState=System.Windows.Forms.FormWindowState.Minimized;
                await Task.Delay(450);
                await Broadcast(90501,false);
                await Until(()=>alsoReceived==1&&local.Connected,"same photo reaches already connected backup member once");
            }
            await Until(()=>shots.Any(s=>s.Serial==81002&&s.Slot==2&&s.Voice),"host received remote report");
            using(var b=new Bitmap(shots.First(v=>v.Serial==81002).Photo)){
                Check(b.Width==768&&b.Height==432,"dense image adapts to 768 x 432 under the same byte budget");Color c=b.GetPixel(384,216);Check(c.R>170&&c.G>155&&c.B<80,"host decoded golden marker");
            }
            Check(panelDirty&&shots.Count==2&&shots.All(s=>!s.InPanel),"minimized owner kept native pictures without duplicate panel images");
            WindowState=System.Windows.Forms.FormWindowState.Normal;
            await WaitJS("feed.length===2&&feed.some(p=>p.self&&p.status==='已转发')&&feed.some(p=>!p.self&&p.type==='口令')","restore synchronizes both WebRTC photos and receipt");
            await JS("$('teamTab').click();$('tmEnable').click()");
            await Until(()=>mapOverlay.Count>0,"only coordinates received over WebRTC",18000);
            await Task.Delay(2050); // respect the same gap as the local acquisition owner
            Check(link.SupportsRefresh&&link.RequestRefresh()&&!link.RequestRefresh(),"single host refresh, rapid repeat merged");
            await WaitJS("squadUI.renderMini().players.some(p=>p.id===2&&p.x===24)&&$('tmSpeechNote').textContent.includes('1 名队友')","fresh guest coordinate and refresh receipt over WebRTC");
            Check(shots.Count==2&&uploader==null&&listener==null,"refresh independent of reports and local sensors");
            await JS("$('reportTab').click();$('undo').click()");
            await Until(()=>!shots.Any(s=>s.Serial==90501),"host retraction processed");
            await Until(()=>File.Exists(Path.Combine(root,"PeerReceived.tmp")),"guest received retraction");
            await JS("$('roomBtn').click();$('netLeave').click()");
            await Until(()=>link==null&&server==null&&rtc==null,"owner closed temporary room");
        }else{
            await Until(()=>shots.Any(s=>s.Serial==90501&&s.Slot==1),"guest received encrypted report");
            using(var b=new Bitmap(shots.First(v=>v.Serial==90501).Photo)){
                Check(b.Width==1152&&b.Height==648,"HD packet decoded at 1152 x 648");Color c=b.GetPixel(576,324);Check(c.G>170&&c.R<70&&c.B<80,"guest decoded green marker");
            }
            await Broadcast(81002,true);
            await WaitJS("feed.length===2&&feed.some(p=>p.self&&p.status==='已转发')&&feed.some(p=>!p.self&&p.image.naturalWidth===1152)","guest panel retains the full HD image after sending");
            await JS("$('teamTab').click();$('tmEnable').click()");
            await WaitJS("squadUI.room().members.every(m=>m.enabled)","both agreed to location");
            var p=link;int prompts=0;
            int watch=p.WatchRefresh(()=>Interlocked.Increment(ref prompts),p.Map,p.Epoch);
            Check(watch>0,"guest registered for refresh");
            bool ack=await Task.Run(()=>p.Offer(new Fix{X=10,Y=4,Z=7,Yaw=192},p.Map,p.Epoch,120,false,()=>true));
            Check(ack,"acknowledged synthetic coordinates");
            await Until(()=>prompts==1,"one request over WebRTC reaches consenting guest");
            Check(await Task.Run(()=>p.Offer(new Fix{X=24,Y=4,Z=12},p.Map,p.Epoch,115,false,()=>true)),"fresh synthetic coordinates acknowledged");
            p.UnwatchRefresh(watch);
            Check(prompts==1,"no duplicate refresh while responding");
            await Until(()=>!shots.Any(s=>s.Serial==90501),"remote withdrawal reached guest");
            File.WriteAllText(Path.Combine(root,"PeerReceived.tmp"),"OK");
            await Until(()=>link==null&&rtc==null&&shots.Count==0,"guest automatically disconnected and history cleared",13500);
        }
        Check(listener==null&&uploader==null&&captureBusy==0,"no real input used");
    }
    async partial void OnReadyForTests(){
        try{
            if(Environment.GetEnvironmentVariable("SQUAD_RTC_TEST")!=(provider?"host":"guest"))throw new Exception("Dedicated test mode required");
            await CheckRoom();Log("ALL PASS");
        }catch(Exception e){Log("FAIL "+e.Message);}
        finally{if(!ending)Close();}
    }
 }
}
