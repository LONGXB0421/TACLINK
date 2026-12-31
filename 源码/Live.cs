using System;
using System.Linq;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Threading;

namespace Squad {
    internal partial class Shell {
        OverlaySettings style=new OverlaySettings();
        readonly TeamLayer mapOverlay=new TeamLayer();
        readonly List<BoardShot> shots=new List<BoardShot>();
        readonly Stopwatch liveTime=Stopwatch.StartNew();
        readonly HashSet<string> buttons=new HashSet<string>();
        readonly System.Windows.Forms.Timer watchKeys=new System.Windows.Forms.Timer{Interval=15};
        GameOverlay display,nearby;
        SpeechTrigger listener;
        volatile bool reporting;
        volatile int reportGeneration;
        bool pinned,unseen,boardHidden=true,holding,teamShown,refresh,panelDirty;
        int selection,serial=Net.Random(2)[0]*10000,captureBusy,positionKey;
        long visibleUntil,lastTrigger=-1200,nextTeamPaint,nextTeamExpiry,checkedAt=-1000,displayedStamp=-1;
        long previewUntil,checkReceiptsAt;
        IntPtr checkedWindow,activeWindow;
        void InitializeLive(){
            watchKeys.Tick+=(s,e)=>CheckGame();
            Resize+=(s,e)=>SyncPanel();
            FormClosed+=(s,e)=>{
                watchKeys.Dispose();
                if(display!=null)display.Dispose();if(nearby!=null)nearby.Dispose();
            };
        }
        // While minimized, only the native game overlay needs pictures. On restore
        // send the current history once, omitting images already held by the panel.
        bool DeferPanel(){
            if(WindowState==FormWindowState.Minimized)panelDirty=true;
            return panelDirty;
        }
        void SyncPanel(){
            if(!panelDirty||!reporting||ending||web==null||WindowState==FormWindowState.Minimized)return;
            long now=liveTime.ElapsedMilliseconds;
            panelDirty=false;
            Publish(new{kind="gallery",selection,pinned,unseen,
                items=shots.Select(s=>new{slot=s.Slot,id=s.Serial,self=s.Self,user=s.Author,voice=s.Voice,
                    status=s.Status,age=Math.Max(0,now-s.At),jpeg=s.InPanel?null:s.Jpeg()}).ToArray()});
            foreach(var s in shots)s.InPanel=true;
        }
        void PollMode(){
            bool active=!ending&&(localTrial||link!=null&&link.Connected&&(reporting||allow));
            watchKeys.Enabled=active;
            if(!active){HideAll();checkedAt=-1000;}
            if(!allow||!active||generalMode)ResetTeamWindow();
        }
        void ResetTeamWindow(){
            teamShown=false;nextTeamPaint=0;
            if(nearby!=null&&nearby.Visible)nearby.Hide();
            // Wait for release if the binding was held through a round/mode change.
            if(activeWindow!=IntPtr.Zero&&ForegroundGame.Down(style.Codes["mates"]))buttons.Add("mates");
            else buttons.Remove("mates");
        }
        void HideAll(IntPtr entering=default(IntPtr)){
            if(display!=null&&display.Visible)display.Hide();
            if(nearby!=null&&nearby.Visible)nearby.Hide();
            if(utteranceTarget!=IntPtr.Zero){utteranceTarget=IntPtr.Zero;EndLead();}
            activeWindow=IntPtr.Zero;buttons.Clear();holding=false;
            if(style.TeamHold)teamShown=false;
            // Raw Input can beat the 15 ms foreground poll on a rapid return to the target.
            if(entering==IntPtr.Zero||entering!=aimWindow)ResetAim(IntPtr.Zero);
        }
        bool ForwardRoom(object value){
            try{
                int revision=mapOverlay.Revision;
                if(!mapOverlay.Update(value,liveTime.ElapsedMilliseconds,allow))return false;
                if(revision!=mapOverlay.Revision)ResetTeamWindow();
                if(allow&&style.MiniMap)mapOverlay.WarmChart();
                nextTeamPaint=0;return true;
            }catch{return false;}
        }
        void ReadOptions(Dictionary<string,object> msg){
            var settings=OverlaySettings.Read(msg);
            if(uploader!=null&&settings.Codes.Values.Contains(positionKey+111))throw new InvalidOperationException("对局按键与定位专用键冲突，请更换按键");
            bool rebind=style.TeamHold!=settings.TeamHold||style.Codes["mates"]!=settings.Codes["mates"];
            style=settings;if(rebind)ResetTeamWindow();
            if(allow&&style.MiniMap)mapOverlay.WarmChart();
            ConfigureMouse();refresh=true;
        }
        void SetReports(bool turnOn){
            if(turnOn&&!localTrial&&(link==null||!link.Connected))throw new InvalidOperationException("请先加入或建立房间");
            if(reporting==turnOn)return;
            reportGeneration++;reporting=turnOn;ConfigureMouse();lastTrigger=-1200;
            if(turnOn)Task.Run(()=>{if(reporting)FrameGrab.Warm();});
            if(!turnOn){
                localTrial=false;if(!positionMic)StopListening();
                Task.Run(()=>{if(!reporting)FrameGrab.Release();});
                if(display!=null)display.Hide();
                foreach(var shot in shots)shot.Dispose();shots.Clear();
                panelDirty=false;boardHidden=true;holding=false;pinned=false;unseen=false;selection=0;previewUntil=0;
            }
            if(link!=null&&link.Connected)link.SetReporting(turnOn);
            PollMode();
            Publish(new{kind="reports",value=reporting,trial=localTrial,positionOnly=positionMic});
        }
        void LiveNotice(string message,bool bad){
            Publish(new{kind="liveInfo",message=message,bad=bad});
        }
        bool Trigger(bool fromSpeech){
            var client=link;bool trial=localTrial;
            if(!reporting||!trial&&(client==null||!client.Reporting))return false;
            var source=target;
            var handle=TargetInFront();
#if APP_TESTS
            if(!generalMode||!WindowChoice.OwnFixtures.Contains(handle))handle=IntPtr.Zero;
#endif
            if(handle==IntPtr.Zero){
                LiveNotice(generalMode?"请切到所选窗口后使用报点键，未截取其他窗口。":"请切回塔科夫，用快捷键或口令报点。未截取其他窗口。",false);return false;
            }
            long time=liveTime.ElapsedMilliseconds;
            if(time-lastTrigger<(fromSpeech?1000:300)||Interlocked.Exchange(ref captureBusy,1)!=0)return false;
            lastTrigger=time;
            // Stop any speculative voice pre-roll so a manual report gets the
            // capture device as soon as the in-progress wait can be cancelled.
            if(!fromSpeech&&voiceLead>0)EndLead();
            bool detail=style.Detail&&(trial||client.Detail);
            var pre=fromSpeech?TakeLead(time,handle,detail):null;
            if(pre!=null)time=pre.At;
            int version=reportGeneration,id=++serial,binding=sourceVersion;
            Func<bool> same=()=>!ending&&reporting&&version==reportGeneration&&binding==sourceVersion&&
                (trial?localTrial:client.Reporting);
            Task.Run(()=>{
                try{
                    if(!same())return;
                    byte[] pic=pre!=null?pre.Jpeg:source==null?FrameGrab.Take(handle,same,detail):
                        FrameGrab.TakeSelected(source.Item,()=>same()&&source.InFront(),detail);
                    int elapsed=(int)(liveTime.ElapsedMilliseconds-time);
                    if(!same())return;
                    if(pic==null||elapsed>2500||source!=null&&!source.InFront()||pre!=null&&ForegroundGame.Active()!=handle){
                        Post(()=>{if(same())LiveNotice("本次没有获取有效的目标画面，未发图。请确认窗口可见且在前台。",true);});
                        return;
                    }
                    byte[] message=ReportPacket.Build(pic,id,elapsed,fromSpeech);
                    if(!same())return;
                    if(trial)Post(()=>{if(same())ShowPicture(message,1,true,time);});
                    else SubmitCaptured(client,message,version,time,binding);
                }catch(Exception error){
#if APP_TESTS
                    // Test builds only log exceptions from the program’s own fixture windows.
                    System.IO.File.WriteAllText(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"capture-failure.txt"),error.ToString());
#else
                    System.Diagnostics.Debug.WriteLine(error.GetType().Name);
#endif
                    Post(()=>{if(same())LiveNotice("系统无法获取本次窗口画面，未发图。",true);});
                }finally{if(pre!=null)Array.Clear(pre.Jpeg,0,pre.Jpeg.Length);Interlocked.Exchange(ref captureBusy,0);}
            });
            return true;
        }
        // Publish the original JPEG locally before the TLS write can wait for anyone.
        // Slot zero in the packet stays untouched until the room assigns the sender.
        partial void BeforeWriteForTests();
        void SubmitCaptured(Peer client,byte[] packet,int version,long started,int binding=-1){
            Func<bool> current=()=>!ending&&reporting&&version==reportGeneration&&client.Reporting;
            if(binding!=-1&&binding!=sourceVersion)return;
            if(!current())return;
            int n=ReportPacket.Number(packet),cancelled=0;
            Post(()=>{
                if(!current()||client!=link)return;
                ShowPicture(packet,client.Id,true,started,()=>Interlocked.Exchange(ref cancelled,1));
            });
            BeforeWriteForTests();
            if(!current())return;
            if(binding!=-1&&binding!=sourceVersion){
                Post(()=>{if(current()&&client==link)RemovePicture(client.Id,n);});return;
            }
            client.Report(packet,written=>Post(()=>{
                if(!current()||client!=link)return;
                var shot=shots.FirstOrDefault(x=>x.Slot==client.Id&&x.Serial==n);
                if(shot==null)return;
                shot.AwaitingWrite=false;shot.CancelPending=null;
                if(!written){
                    if(shot.RecallRequested||binding!=-1&&binding!=sourceVersion)RemovePicture(client.Id,n);
                    else ConfirmSelf(n,-1);
                    return;
                }
                if(shot.RecallRequested)Recall(shot);
            }),()=>Volatile.Read(ref cancelled)==0&&current()&&(binding==-1||binding==sourceVersion));
        }
        void Receipt(BoardShot shot,string label){
            if(shot.Status==label)return;
            shot.Status=label;refresh=true;
            if(!DeferPanel())Publish(new{kind="pictureStatus",slot=shot.Slot,id=shot.Serial,status=label});
        }
        void ConfirmSelf(int number,int forwarded,bool partial=false){
            if(!reporting||link==null)return;
            var shot=shots.FirstOrDefault(x=>x.Slot==link.Id&&x.Serial==number);
            if(shot==null||shot.Status!="发送中"&&shot.Status!="未确认"&&!(shot.Status=="已转发"&&!partial&&forwarded>0))return;
            string label=forwarded==-2?"房间已收":forwarded<0?"未转发":forwarded==0?"仅自己":"已转发";
            Receipt(shot,label);
            if(shots.FirstOrDefault(s=>s.Slot==link.Id)!=shot)return;
            if(partial){LiveNotice("房间已向至少一名队友转发报点。",false);return;}
            string note=forwarded==-2?"房间已确认报点":forwarded<0?"本次报点未转发，请重新报点。":
                forwarded==0?"仅自己可见。当前没有其他成员开始报点。":"房间已向 "+forwarded+" 名队友转发报点。";
            if(forwarded!=-1)note+="  "+Math.Ceiling(shot.Bytes/1024.0)+" KB · "+shot.Photo.Width+" × "+shot.Photo.Height+" · "+(shot.Voice?"取图至预览 ":"取图和压缩 ")+shot.ProcessingMs+" ms";
            LiveNotice(note,forwarded==-1);
        }
        void Recall(BoardShot shot){
            if(localTrial){RemovePicture(shot.Slot,shot.Serial);return;}
            if(shot.AwaitingWrite){
                shot.RecallRequested=true;
                if(shot.CancelPending!=null)shot.CancelPending();
                return;
            }
            if(shot.Status=="未转发"){RemovePicture(shot.Slot,shot.Serial);return;}
            if(link!=null&&reporting)link.Report(ReportPacket.Undo(shot.Serial));
        }
        void OnReport(Peer from,byte[] packet,int version){
            if(!reporting||reportGeneration!=version||from!=link||!from.Reporting)return;
            int who=packet[1],id=ReportPacket.Number(packet);
            if(packet[0]==0x55){RemovePicture(who,id);return;}
            // Older hosts echo the whole image. It is a receipt, never another shot.
            if(who==link.Id){ConfirmSelf(id,-2);return;}
            ShowPicture(packet,who,false,liveTime.ElapsedMilliseconds-ReportPacket.Age(packet));
        }
        void RemovePicture(int who,int id){
            int index=shots.FindIndex(x=>x.Slot==who&&x.Serial==id);
            if(index<0)return;
            shots[index].Dispose();shots.RemoveAt(index);
            if(selection==index){
                selection=0;pinned=false;unseen=false;boardHidden=shots.Count==0;
                previewUntil=0;ShowForInterval();
            }else if(index<selection)selection--;
            if(selection==0){pinned=false;unseen=false;}
            refresh=true;
            if(!DeferPanel())Publish(new{kind="retract",slot=who,id=id});
        }
        void ShowPicture(byte[] packet,int who,bool self,long started,Action cancel=null){
            int id=ReportPacket.Number(packet);
            if(shots.Any(s=>s.Slot==who&&s.Serial==id))return;
            try{
                long now=liveTime.ElapsedMilliseconds;
                var shot=new BoardShot(packet,self?"我":mapOverlay.Name(who),now,who){At=started,Self=self};
                if(self){
                    shot.Status=localTrial?"本机试报":"发送中";shot.AwaitingWrite=!localTrial;shot.CancelPending=cancel;shot.ConfirmBy=now+2200;
                    LiveNotice(localTrial?"本机试报已显示，未连接房间或上传。":"正在发送这张报点图…",false);
                    // A simultaneous teammate report can follow after this brief preview.
                    // This never delays sending, and manual navigation cancels the hold.
                    previewUntil=now+500;
                }
                bool waitForSelf=!self&&shots.Count>0&&now<previewUntil&&!pinned;
                shots.Insert(0,shot);
                if(!self&&(pinned||holding||waitForSelf)&&shots.Count>1){
                    selection++;unseen=true;
                }else{
                    selection=0;boardHidden=false;unseen=false;pinned=false;ShowForInterval();
                }
                if(shots.Count>20){
                    int drop=selection==20?19:20;
                    shots[drop].Dispose();shots.RemoveAt(drop);if(selection>drop)selection--;
                }
                refresh=true;
                if(DeferPanel())return;
                shot.InPanel=true;
                Publish(new{kind="picture",slot=who,id=id,self=self,user=shot.Author,voice=shot.Voice,
                    status=shot.Status,holdOwn=waitForSelf,age=Math.Max(0,now-shot.At),
                    jpeg=shot.Jpeg()});
            }catch{LiveNotice(self?"无法显示自己的报点，请检查房间状态。":"收到的图像无法显示，已跳过",true);}
        }
        void AdvanceReports(long now){
            if(!reporting)return;
            if(now>=checkReceiptsAt){
                checkReceiptsAt=now+100;
                foreach(var shot in shots){
                    if(shot.Status=="发送中"&&now>=shot.ConfirmBy){
                        Receipt(shot,"未确认");
                        if(link!=null&&shots.FirstOrDefault(s=>s.Slot==link.Id)==shot)
                            LiveNotice("已显示自己的报点，尚未收到房间确认。",true);
                    }
                }
            }
            if(previewUntil>0&&now>=previewUntil&&!holding){
                previewUntil=0;
                if(!pinned&&unseen&&shots.Count>0){
                    selection=0;boardHidden=false;unseen=false;refresh=true;
                    ShowForInterval();
                    if(!DeferPanel())Publish(new{kind="previewDone"});
                }
            }
        }
        void ShowForInterval(){
            visibleUntil=style.Duration==0?long.MaxValue:liveTime.ElapsedMilliseconds+style.Duration*1000;
        }
        void SelectPicture(int slot,int id){
            if(!reporting)return;
            int index=shots.FindIndex(s=>s.Slot==slot&&s.Serial==id);
            if(index<0)return;
            selection=index;pinned=index>0;previewUntil=0;boardHidden=false;
            if(!pinned)unseen=false;
            SelectionChanged();
        }
        void SelectionChanged(){
            ShowForInterval();refresh=true;
            if(DeferPanel())return;
            var s=shots[selection];
            Publish(new{kind="boardSelection",slot=s.Slot,id=s.Serial,hidden=boardHidden,pinned,unseen});
        }
        public void ControlBoard(string action){
            if(!reporting||link==null&&!localTrial)return;
            if(action=="fire"){Trigger(false);return;}
            if(action=="undo"){
                var own=shots.FirstOrDefault(v=>v.Slot==(localTrial?1:link.Id));
                if(own!=null)Recall(own);
                return;
            }
            if(shots.Count==0)return;
            previewUntil=0;
            if(action=="hide"||action=="hidePanel"||action=="showPanel"){
                boardHidden=action=="hide"?!boardHidden:action=="hidePanel";unseen=false;
            }
            else{
                if(action=="older")selection=Math.Min(shots.Count-1,selection+1);
                else if(action=="newer")selection=Math.Max(0,selection-1);
                else if(action=="latest")selection=0;
                else return;
                boardHidden=false;pinned=selection!=0;if(!pinned)unseen=false;
            }
            SelectionChanged();
        }
        bool ShowingReport{
            get{return reporting&&selection>=0&&selection<shots.Count&&(!boardHidden||holding);}
        }
        void PaintReport(Graphics g,Size size){
            if(ShowingReport)shots[selection].Draw(g,size,style,liveTime.ElapsedMilliseconds,pinned||selection>0&&previewUntil==0,holding);
        }
        void CheckGame(){
            long now=liveTime.ElapsedMilliseconds;
            AdvanceReports(now);
            if(mapOverlay.Count>0&&now>=nextTeamExpiry){
                int before=mapOverlay.Count;mapOverlay.Expire(now);nextTeamExpiry=now+1000;
                if(before!=mapOverlay.Count)nextTeamPaint=0;
            }
            var h=ForegroundGame.Active();
            if(h!=checkedWindow||now-checkedAt>500){
                checkedWindow=h;checkedAt=now;
                IntPtr playing=TargetInFront();
                if(!generalMode&&playing!=IntPtr.Zero){
                    var size=ForegroundGame.Area(playing).Size;
                    if(!size.IsEmpty&&size!=lastGameSize){lastGameSize=size;DescribeTarget("",true);}
                }
                if(activeWindow!=playing){
                    HideAll(playing);activeWindow=playing;
                    if(playing!=IntPtr.Zero)foreach(var key in style.Codes)if(ForegroundGame.Down(key.Value))buttons.Add(key.Key);
                }
            }
            if(activeWindow==IntPtr.Zero||h!=activeWindow||generalMode&&(target==null||!target.InFront())){HideAll();return;}
            if(mouseListening&&!rawMouse&&aimClick.Poll(ForegroundGame.Down(2),ForegroundGame.Down(1)))Trigger(false);
            bool mod=ForegroundGame.Down(0x11)||ForegroundGame.Down(0x12)||ForegroundGame.Down(0x5b)||ForegroundGame.Down(0x5c);
            foreach(var k in style.Codes){
                if(k.Key=="mates"&&!allow||k.Key!="mates"&&k.Key!="panel"&&!reporting)continue;
                bool down=ForegroundGame.Down(k.Value);
                if(!down){
                    buttons.Remove(k.Key);
                    if(k.Key=="mates"&&style.TeamHold)teamShown=false;
                    continue;
                }
                if(!buttons.Add(k.Key)||mod)continue;
                if(k.Key=="panel"){
                    HideAll();if(WindowState==FormWindowState.Minimized)WindowState=FormWindowState.Normal;
                    Show();Activate();Publish(new{kind="showPanel"});return;
                }
                if(k.Key=="mates"){
                    teamShown=style.TeamHold||!teamShown;
                    nextTeamPaint=0;
                    continue;
                }
                if(k.Key!="peek")ControlBoard(k.Key);
            }
            bool peek=reporting&&buttons.Contains("peek")&&!mod;
            if(holding&&!peek&&unseen&&!pinned&&previewUntil==0){selection=0;boardHidden=false;unseen=false;ShowForInterval();refresh=true;}
            holding=peek;
            if(mod&&style.TeamHold)teamShown=false;
            if(!holding&&!pinned&&now>=visibleUntil)boardHidden=true;
            bool draw=ShowingReport;
            bool drawTeam=teamShown&&allow&&!generalMode&&link!=null&&link.Connected;
            bool tickTeam=drawTeam&&(now>=nextTeamPaint||refresh||nearby==null||!nearby.Visible);
            if(tickTeam){mapOverlay.Expire(now);nextTeamPaint=mapOverlay.NextChange(now);}
            var area=(draw||drawTeam)?ForegroundGame.Area(activeWindow):Rectangle.Empty;
            if(area.IsEmpty){if(display!=null&&display.Visible)display.Hide();if(nearby!=null&&nearby.Visible)nearby.Hide();return;}
            var report=draw?style.Destination(area,holding):Rectangle.Empty;
            if(draw){
                if(display==null){
                    display=new GameOverlay();
                    display.Painter=PaintReport;
                }
                long stamp=shots[selection].PaintStamp(now,style,holding);
                display.Present(report,style.Opacity/100d,refresh||stamp!=displayedStamp);
                displayedStamp=stamp;
            }else if(display!=null&&display.Visible)display.Hide();
            if(drawTeam){
                if(nearby==null){
                    nearby=new GameOverlay();
                    nearby.Painter=(g,s)=>mapOverlay.Draw(g,s,liveTime.ElapsedMilliseconds,style.MiniMap,style.TeamNear);
                }
                nearby.Present(style.TeamDestination(area,mapOverlay.Count,report),style.TeamOpacity/100d,tickTeam);
            }else if(nearby!=null&&nearby.Visible)nearby.Hide();
            refresh=false;
        }
    }
}
