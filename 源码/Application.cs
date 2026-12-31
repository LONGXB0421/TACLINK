using System;
using System.Drawing;
using System.IO;
using System.Net;
using System.Diagnostics;
using System.Security.Authentication;
using System.Net.Sockets;
using System.Text;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Squad {
    internal partial class Shell:Form {
        WebView2 browser;
        CoreWebView2 web;
        Peer link;
        RoomHost server;
        RtcNetwork rtc;
        volatile UploadSession uploader;
        volatile bool ending;
        int generation;
        bool joining,allow;
        string directory="";
        internal Shell(){
            Text="战术数据链 TACLINK";StartPosition=FormStartPosition.CenterScreen;
            BackColor=Color.FromArgb(17,21,20);
            var visible=Screen.PrimaryScreen.WorkingArea;
            Size=new Size(Math.Min(1390,visible.Width-36),Math.Min(940,visible.Height-38));
            MinimumSize=new Size(740,560);
            var icon=System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            if(icon!=null)Icon=icon;
            browser=new WebView2{Dock=DockStyle.Fill,DefaultBackgroundColor=BackColor};
            Controls.Add(browser);InitializeLive();InitializeTargets();Shown+=Initialize;
#if APP_TESTS
            ShowInTaskbar=false;Opacity=0;
#endif
            FormClosing+=(s,e)=>{ending=true;Disconnect();};
        }
        async void Initialize(object sender,EventArgs args){
            try{
                string cache=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SquadCallouts","WebView2");
#if APP_TESTS
                cache=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"WebTest");
#endif
                var env=await CoreWebView2Environment.CreateAsync(null,cache);
                await browser.EnsureCoreWebView2Async(env);web=browser.CoreWebView2;
                web.Settings.AreDefaultContextMenusEnabled=false;
                web.Settings.AreDevToolsEnabled=false;
                web.Settings.AreBrowserAcceleratorKeysEnabled=false;
                web.Settings.AreHostObjectsAllowed=false;
                web.Settings.IsStatusBarEnabled=false;
                web.Settings.IsPasswordAutosaveEnabled=false;
                web.Settings.IsGeneralAutofillEnabled=false;
                browser.AllowExternalDrop=false;
                web.Settings.IsWebMessageEnabled=true;
                web.Settings.IsZoomControlEnabled=false;
                web.NewWindowRequested+=(s,e)=>e.Handled=true;
                web.PermissionRequested+=(s,e)=>e.State=CoreWebView2PermissionState.Deny;
                bool initial=true;
                web.NavigationStarting+=(s,e)=>{
                    if(initial&&(e.Uri=="about:blank"||e.Uri.StartsWith("data:text/html",StringComparison.OrdinalIgnoreCase))){initial=false;return;}
                    e.Cancel=true;
                };
                web.WebMessageReceived+=Receive;
                web.ProcessFailed+=(s,e)=>{if(!ending){Disconnect();Close();}};
                web.NavigateToString(Data.Resource("application"));
                OnReadyForTests();
            }catch(Exception ex){
                InitializationFailed(ex);
#if !APP_TESTS
                MessageBox.Show("请确认已安装 Microsoft Edge WebView2 运行时。\n"+ex.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Error);
#endif
                Close();
            }
        }
        partial void OnReadyForTests();
        partial void InitializationFailed(Exception ex);
        void Post(Action work){
            if(ending||IsDisposed||!IsHandleCreated)return;
            try{BeginInvoke((MethodInvoker)delegate{if(!ending&&!IsDisposed)work();});}catch(InvalidOperationException){}
        }
        void Publish(object value){
            if(ending||web==null)return;
            try{web.PostWebMessageAsJson(Data.Json(value));}
            catch(InvalidOperationException){if(!ending){web=null;Disconnect();}}
        }
        void Error(string message){Publish(new{kind="error",message=message});}
        void Receive(object from,CoreWebView2WebMessageReceivedEventArgs e){
            if(e.Source!="about:blank")return;
            try{
                string raw=e.WebMessageAsJson;
                if(raw.Length>18000)return;
                var msg=raw.Length<=4096?Data.Parse(raw):new System.Web.Script.Serialization.JavaScriptSerializer{MaxJsonLength=18000,RecursionLimit=4}.Deserialize<Dictionary<string,object>>(raw);
                string op=msg.Str("op");
                if(op=="rtc"){
                    if(rtc!=null){
                        if(msg.Num("session")==generation&&(msg.Str("eventName")=="reconnecting"||msg.Str("eventName")=="online"))
                            Publish(new{kind="rtcInfo",offline=msg.Str("eventName")=="reconnecting"});
                        else rtc.Handle(msg);
                    }
                    return;
                }
                if(raw.Length>4096)return;
                switch(op){
                    case "ready":{
                        var prefs=Preferences.Load();
                        Publish(new{kind="bootstrap",addresses=Net.Addresses(),version="1.3.5",folder=directory,preferences=prefs,nickname=Preferences.Nickname()});
                        DescribeTarget("");PreparedWords.Prepare(prefs,listener!=null);break;
                    }
                    // A read-only request for one local chart. No file paths or room messages.
                    case "terrain":{
                        int id=msg.Num("id");
                        if(Data.MapOK(id))web.PostWebMessageAsJson("{\"kind\":\"terrain\",\"id\":"+id+",\"lines\":"+Data.Resource("terrain"+id)+"}");
                        break;
                    }
                    case "forgetNickname":
                        if(!joining&&link==null)Publish(new{kind="nickname",nickname="",saved=Preferences.Remember("")});
                        break;
                    case "guide":Publish(new{kind="guide",usage=Data.Resource("QuickGuide"),licenses=Bundle.Notices()});break;
                    case "source":HandleTarget(msg);break;
                    case "trial":ClickReports(msg,true);break;
                    case "folder":
                        if(generalMode)throw new InvalidOperationException("通用窗口无需定位目录");
                        if(uploader!=null)throw new InvalidOperationException("请先停止自动上传");
                        using(var pick=new FolderBrowserDialog()){
                            pick.Description="选择游戏原生截图保存目录。只检查本轮专用键触发的新 PNG，成功后移入回收站。";
                            pick.ShowNewFolderButton=false;
                            if(!String.IsNullOrEmpty(directory))pick.SelectedPath=directory;
                            else pick.SelectedPath=Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                            if(pick.ShowDialog(this)==DialogResult.OK){
                                if(!FileMark.PlainDirectory(pick.SelectedPath))throw new InvalidOperationException("请选择本机普通截图文件夹，不能选磁盘根目录或符号链接");
                                directory=Path.GetFullPath(pick.SelectedPath);
                                Publish(new{kind="folder",folder=directory});
                            }
                        }break;
                    case "create": case "join": Connect(msg);break;
                    case "reports":ClickReports(msg,false);break;
                    case "minimize":WindowState=FormWindowState.Minimized;break;
                    case "micList":ListMics();break;
                    case "forgetSpeaker":
                        if(listener!=null)throw new InvalidOperationException("请先关闭麦克风。");
                        LocalVoiceProfile.Forget();Preferences.DisableSpeakerCheck();
                        Publish(new{kind="profileForgotten"});ListMics();break;
                    case "speech":SetSpeech(msg);break;
                    case "appearance":ReadOptions(msg);break;
                    case "save":Preferences.Save(msg);Publish(new{kind="saved"});PreparedWords.Prepare(msg,listener!=null);break;
                    case "board":
                        if(msg.Str("action")=="select")SelectPicture(msg.Num("slot"),msg.Num("id"));
                        else if(msg.Str("action")=="hide"&&msg.ContainsKey("hidden"))ControlBoard(msg.Flag("hidden")?"hidePanel":"showPanel");
                        else ControlBoard(msg.Str("action"));
                        break;
                    case "cancelJoin":if(joining){Disconnect();Publish(new{kind="disconnected"});}break;
                    case "leave": Disconnect();Publish(new{kind="disconnected"});break;
                    case "backupRoutes":case "backupStart":case "backupStop":case "backupCopy":{
                        if(link==null||!link.Connected||link.Id!=1||server==null||rtc==null)
                            throw new InvalidOperationException("仅异地房主可设置备用入口。");
                        if(op=="backupRoutes"){Publish(new{kind="backupRoutes",choices=Net.BackupRoutes()});break;}
                        if(op=="backupCopy"){
                            if(String.IsNullOrEmpty(server.BackupInvite))throw new InvalidOperationException("备用入口已关闭。");
                            Clipboard.SetText(server.BackupInvite);
                            Publish(new{kind="backupCopied"});break;
                        }
                        if(op=="backupStart")server.StartBackup(msg.Str("ip"));
                        else server.StopBackup();
                        Publish(new{kind="backupUpdate",invite=server.BackupInvite??""});break;
                    }
                    case "copy":
                        if(link==null)throw new InvalidOperationException("还没有房间");
                        Clipboard.SetText(link.Invite);Publish(new{kind="copied"});break;
                    case "enable":PositionPermission(msg.Flag("value"));break;
                    case "lock":if(link!=null&&link.Id==1)link.Send(new{op="lock",value=msg.Flag("value")});break;
                    case "map":case "kick":
                        if(link!=null&&link.Id==1)link.Send(new{op=op,id=msg.Num("id")});break;
                    case "start":
                        if(generalMode)throw new InvalidOperationException("通用窗口不可触发定位截图");
                        if(!allow||link==null||!link.Enabled)throw new InvalidOperationException("请先加入房间并启用队友位置");
                        if(!msg.Flag("confirmed"))throw new InvalidOperationException("需确认已绑定专用截图键");
                        if(!FileMark.PlainDirectory(directory))throw new InvalidOperationException("请先选择本机的塔科夫截图文件夹");
                        int gap=msg.Num("interval"),key=msg.Num("key");
                        if(key<1||key>12||gap<2||gap>120)throw new InvalidOperationException("请核对专用键和上传间隔");
                        if(style.Codes.Values.Contains(key+111))throw new InvalidOperationException("专用键与对局报点按键冲突");
                        positionKey=key;BeginUploads(gap,key,msg.Flag("heading"),msg.Flag("acceptRefresh"),msg.Flag("onDemand"));break;
                    case "stop":StopUploads(true);break;
                    case "checkName":
                        Fix f;
                        if(Fix.Parse(msg.Str("text"),out f))Publish(new{kind="parsed",x=f.X,y=f.Y,z=f.Z,yaw=f.Yaw});
                        else Publish(new{kind="parsed",invalid=true});
                        break;
                }
            }catch(InvalidOperationException ex){Error(ex.Message);}
             catch(Exception){Error("该操作未完成，请检查输入、目录或系统权限。");}
        }
        void Connect(Dictionary<string,object> msg){
            if(link!=null||joining)throw new InvalidOperationException("请先退出当前房间");
            if(localTrial)SetReports(false);
            if(listener!=null&&listener.Calibrating)StopListening();
            joining=true;int g=++generation;
            bool create=msg.Str("op")=="create";
            string ip=msg.Str("ip"),nickname=msg.Str("nickname"),password=msg.Str("password"),title=msg.Str("title"),invite=msg.Str("invite");
            int chosen=msg.Num("map");
            invite=invite.Trim();
            bool remote=create?msg.Flag("remote"):invite.StartsWith("P1/",StringComparison.Ordinal);
            RtcNetwork net=null;
            if(remote){
                net=new RtcNetwork(g,value=>Post(()=>Publish(value)),()=>!ending&&generation==g,
                    why=>{if(g!=generation)return;Disconnect();Publish(new{kind="disconnected",reason=why});});
                rtc=net;
            }
            Publish(new{kind="connecting",session=g,remote=remote,create=create});
            Task.Run(()=>{
                RoomHost host=null;Peer p=null;
                bool verifying=false;
                try{
                    Stream wire=null;string shared=null;
                    if(create){
                        host=new RoomHost(remote?"127.0.0.1":ip,title,chosen,password);
                        invite=host.Invite;
                        if(remote)shared=net.OpenRoom(host);
                    }else if(remote)wire=net.Dial(invite);
                    verifying=wire!=null;
                    p=new Peer(invite,nickname,password,host==null?"":host.HostToken,
                        value=>Post(()=>{
                            if(g!=generation)return;
                            if(!p.Connected){
                                Disconnect();Publish(new{kind="disconnected",reason="房间连接已结束，已停止报点与自动上传。"});return;
                            }
                            if(!ForwardRoom(value))return;
                            Publish(value);
                        }),
                        ()=>{
                            if(g!=generation)return;
                            UploadSession session=uploader;if(session!=null)session.Cancel();
                            Post(()=>{if(g==generation)StopUploads(false);});
                        },wire,shared);
                    if(ending||g!=generation){p.Dispose();if(host!=null)host.Dispose();return;}
                    Post(()=>{
                        if(g!=generation){p.Dispose();if(host!=null)host.Dispose();return;}
                        joining=false;link=p;server=host;
                        bool nameSaved=Preferences.Remember(nickname);
                        Publish(new{kind="nickname",nickname=nickname.Trim(),saved=nameSaved});
                        p.OnFirstForward=number=>{
                            int activeReport=reportGeneration;
                            Post(()=>{if(g==generation&&reportGeneration==activeReport&&p==link&&reporting)ConfirmSelf(number,1,true);});
                        };
                        p.OnReceipt=(number,count)=>{
                            int activeReport=reportGeneration;
                            Post(()=>{if(g==generation&&reportGeneration==activeReport&&p==link&&reporting)ConfirmSelf(number,count);});
                        };
                        p.OnReport=b=>{int activeReport=reportGeneration;Post(()=>{if(g==generation)OnReport(p,b,activeReport);});};
                        p.Start();if(allow)p.SetEnabled(true);PollMode();
                    });
                }catch(Exception ex){
                    if(net!=null)net.Dispose();if(p!=null)p.Dispose();if(host!=null)host.Dispose();
                    string why=ex is InvalidDataException?ex.Message:ex is AuthenticationException?"邀请指纹不匹配或加密连接失败":
                        verifying?"数据通道已连通，房间验证未完成。请确认房主在线并重试。":
                        remote?"未能连接异地房间，请检查网络、邀请串和房主状态。":ex is TimeoutException||ex is SocketException?"无法连到私网地址。请核对备用入口、组网连接与防火墙。":"房间未建立，请检查邀请、主机和连接";
                    if(verifying)why="【联机 4】"+why;
                    Post(()=>{if(g==generation){rtc=null;joining=false;Error(why);}});
                }
            });
        }
        void BeginUploads(int interval,int key,bool heading,bool acceptRefresh,bool onDemand){
            if(uploader!=null)throw new InvalidOperationException("位置上传已开启");
            int g=generation;
            UploadSession session=null;
            session=new UploadSession(link,directory,interval,heading,new GameKey(key),value=>Post(()=>{
                if(g!=generation||uploader!=session)return;
                var data=Data.Parse(Data.Json(value));
                if(!data.Flag("running")){uploader=null;if(link!=null){mapOverlay.Remove(link.Id);nextTeamPaint=0;link.Withdraw();}}
                Publish(value);
            }),()=>!ending&&uploader==session&&generation==g,acceptRefresh,onDemand);
            uploader=session;
            Publish(new{kind="timer",running=true,info=onDemand?"等待刷新请求 · 不定时截图":"等待游戏前台 · "+interval+" 秒一次",sent=0,cleaned=0,bytes=0});
            session.Begin();
        }
        void StopUploads(bool withdraw){
            UploadSession old=uploader;uploader=null;
            if(old!=null)old.Cancel();
            if(link!=null){mapOverlay.Remove(link.Id);nextTeamPaint=0;}
            if(withdraw&&link!=null&&link.Connected)link.Withdraw();
            Publish(new{kind="timer",running=false,info="位置上传已关闭"});
        }
        void Disconnect(){
            generation++;joining=false;StopUploads(false);SetReports(false);if(listener!=null)StopListening();mapOverlay.RoomChanged();ResetTeamWindow();
            var internet=rtc;rtc=null;if(internet!=null)internet.Dispose();
            var p=link;link=null;if(p!=null)p.Dispose();
            var h=server;server=null;if(h!=null)h.Dispose();PollMode();
        }
    }
}
