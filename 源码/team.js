(()=>{
 const bridge=window.chrome?.webview||null;
 const native=!!bridge;
 let roomState=null,enabled=false,running=false,waiting=false,inDemo=false,view='report',folder='',currentInvite='',mode='create',mapView=true,near=true,quick=false;
 let positions=new Map(),cachedRoster=null,demoStarted=0,validationArea=0;
 let filledExample=null;
 const isConnected=()=>!!roomState;
 const members=()=>inDemo?[{id:1,name:'我',enabled:true},{id:2,name:'阿澈',enabled:true},{id:3,name:'大熊',enabled:true}]:roomState?.members||[];
 const area=()=>squadMaps[(inDemo?+$('tmExampleMap').value:roomState?.map||1)-1];
 const slot=()=>inDemo?1:roomState?.slot||0;
 const points=()=>members().filter(v=>v.enabled&&positions.has(v.id)).map(v=>({...positions.get(v.id),nick:v.name,id:v.id}));
 const show=(id,on)=>{$(id).hidden=!on};
 const flag=(id,on)=>$(id).setAttribute('aria-pressed',String(on));
 const send=(op,rest={})=>{if(native)bridge.postMessage({op,...rest})};
 const status=(string,bad=false,id='tmStatus')=>{txt(id,string||'');$(id).classList.toggle('error',bad)};
 const inDialog=()=>document.querySelector('dialog[open]');
 const roomStatus=(m,bad=false)=>status(m,bad,'netStatus');
 function mapsInto(id){
   for(const m of squadMaps)$(id).add(new Option(m.name+(m.pts.length?'':' · 坐标网格'),m.id));
 }
 for(const id of ['tmExampleMap','netMap','tmRoundMap','tmParseMap'])mapsInto(id);
 for(let i=1;i<=12;i++)$('tmKey').add(new Option('F'+i,i));
 $('tmKey').value='10';
 const chart=mountAtlas(),atlas=chart.dialog;
 $('tmAtlas').onclick=()=>{stopQuick();chart.open(area().id)};
 function activate(next){
   view=next;
   if(playing())switchPanel(false);
   stopQuick();show('teamRoot',view==='team');show('reportRoot',view!=='team');
   flag('teamTab',view==='team');flag('reportTab',view!=='team');
   bindName='';drawKeys();keyInfo();window.scrollTo(0,0);sync();
 }
 window.teamSwitch=play=>{
   stopQuick();show('teamRoot',!play&&view==='team');show('reportRoot',play||view!=='team');
   if(!play&&view==='team')requestAnimationFrame(sync);
 };
 $('teamTab').onclick=()=>activate('team');$('reportTab').onclick=()=>activate('report');
 function forgetPoints(){
   positions.clear();cachedRoster=null;teamPixels=new WeakMap();$('tmRoster').replaceChildren();
   for(const id of ['tmCanvas','tmSmall']){const c=$(id);c.getContext('2d').clearRect(0,0,c.width,c.height)}
 }
 function stopQuick(){
   quick=false;show('tmQuick',false);txt('tmQuickText','');
 }
 const holdTeam=()=>$('tmGesture').value==='hold';
 let bindTimer=0;
 window.teamKeyLabel=()=>{
   txt('tmBindKey',bindName==='mates'?'请按键':nice(bindings.mates));
   flag('tmBind',bindName==='mates');
   txt('matesVerb',holdTeam()?'按住':'按');
   txt('matesExplain',holdTeam()?'查看队友位置，松开收起':'显示或隐藏队友位置');
 };
 window.teamKeyInfo=(message,bad)=>{
   clearTimeout(bindTimer);
   const showNote=view==='team'&&!!message;
   status(showNote?message:'',bad,'tmBindNote');show('tmBindNote',showNote);
   if(showNote&&!bindName)bindTimer=setTimeout(()=>show('tmBindNote',false),3300);
 };
 $('tmBind').onclick=()=>{
   stopQuick();bindName=bindName==='mates'?'':'mates';drawKeys();
   keyInfo(bindName?'请按新键，Esc 取消。':'');
 };
 $('tmGesture').onchange=()=>{stopQuick();window.teamKeyLabel();window.updateLiveOptions?.()};
 window.teamKeyLabel();
 window.matesPeek=()=>{
   if(!inDemo&&(!enabled||!playing()&&view==='team')||inDialog())return;
   if(quick&&!holdTeam()){stopQuick();return}
   quick=true;show('tmQuick',true);drawQuick();
 };
 window.addEventListener('keyup',e=>{if(holdTeam()&&e.key.toUpperCase()===bindings.mates.toUpperCase())stopQuick()});
 window.addEventListener('pointerup',e=>{if(holdTeam()&&'Mouse'+(e.button+1)===bindings.mates)stopQuick()});
 window.addEventListener('blur',stopQuick);
 function drawQuick(){
   if(!quick)return;
   const ps=points(),chart=mapView&&ps.length>0;
   const rows=$('tmQuickText');rows.replaceChildren();rows.hidden=chart;
   show('tmSmall',chart);
   window.placement?.positionQuick(ps.length);
   if(chart){drawBoard($('tmSmall'),true,ps);return}
   if(!ps.length)rows.textContent='等待队友分享位置';
   const mine=positions.get(slot());
   for(const p of ps){
     const row=document.createElement('div');
     const name=document.createElement('b'),place=document.createElement('span'),time=document.createElement('span');
     name.textContent=(!mapView&&p.floor?p.floor+'  ':'')+p.id+'  '+(p.id===slot()?'我':p.nick);name.style.color=TacticalMap.color(p.id,slot());
     place.textContent=TacticalMap.listLocation(p,mine,area());
     time.textContent=ago(p.stamp);
     if(performance.now()-p.stamp>=15000)row.style.opacity='.62';
     row.append(name,place,time);rows.append(row);
   }
   window.placement?.positionQuick(ps.length);
 }
 function refreshList(){
   const m=area(),players=members(),me=slot(),own=positions.get(me);
   $('tmRoster').classList.toggle('with-floors',!mapView&&players.some(p=>positions.get(p.id)?.floor));
   // Keep the DOM stable while seconds advance. Only a roster change rebuilds rows.
   if(!cachedRoster||cachedRoster.room!==roomState||cachedRoster.map!==m||cachedRoster.demo!==inDemo){
     const rows=[];
     $('tmRoster').replaceChildren();
     for(const p of players){
       const row=document.createElement('div');row.className='tm-member';row.style.setProperty('--member',TacticalMap.color(p.id,me));
       const name=document.createElement('b'),badge=document.createElement('i');badge.textContent=p.id;
       name.append(badge,document.createTextNode(p.name+(p.id===me&&!inDemo?' · 我':'')));
       const address=document.createElement('span'),age=document.createElement('span');
       row.append(name,address,age);$('tmRoster').append(row);
       rows.push({p,row,address,age});
     }
     cachedRoster={room:roomState,map:m,demo:inDemo,rows};
   }
   const now=performance.now();
   for(const item of cachedRoster.rows){
     const {p,row,address,age}=item,v=positions.get(p.id);
     if(item.v!==v||item.own!==own||item.running!==running){
       item.v=v;item.own=own;item.running=running;
       row.firstChild.dataset.floor=v?.floor||'';
       if(v){
         address.textContent=TacticalMap.listLocation(v,own,m);
         row.title=(v.floor?'估算 '+v.floor+' · ':'')+address.textContent+(v.yaw==null?'':' · 朝向 '+v.yaw.toFixed(1)+'°');
       }else{
         address.textContent=!p.enabled?'位置已关':p.id===me&&!running?'只接收':'等待更新';
         row.removeAttribute('title');
       }
     }
     const stamp=v?ago(v.stamp):'';
     if(age.textContent!==stamp)age.textContent=stamp;
     row.classList.toggle('stale',!!v&&now-v.stamp>=15000);
   }
 }
 let pointFrame=0,teamPixels=new WeakMap();
 // Coalesce bursty location deliveries. Always record every member immediately,
 // but place labels and lay out the panel at most once per animation frame.
 function pointReceived(){
   if(pointFrame||document.hidden||atlas.open)return;
   if(view!=='team'&&!quick)return;
   pointFrame=requestAnimationFrame(()=>{pointFrame=0;sync()});
 }
 function drawBoard(canvas=$('tmCanvas'),small=false,list=points()){
   const map=area(),me=slot(),now=performance.now();
   const {width,height,ratio}=TacticalMap.screenSize(canvas);
   const stale=list.reduce((mask,p)=>now-p.stamp>=15000?mask|(1<<p.id):mask,0);
   const last=teamPixels.get(canvas);
   if(last&&last.map===map&&last.me===me&&last.width===width&&last.height===height&&
      last.ratio===ratio&&last.near===near&&last.stale===stale&&last.list.length===list.length&&
      canvas.dataset.terrain===String(map.id)&&list.every((p,i)=>{
        const old=last.list[i];
        return old.id===p.id&&old.nick===p.nick&&old.x===p.x&&old.z===p.z&&old.floor===p.floor&&old.yaw===p.yaw;
      })&&TacticalMap.tickAges(canvas,list,now))return;
   TacticalMap.draw(canvas,map,list,me,near,small,{width,height,ratio,now});
   teamPixels.set(canvas,{map,me,width,height,ratio,near,stale,list});
 }
 function redraw(){
   if(document.hidden||atlas.open)return;
   if(quick)drawQuick();
   if(view!=='team'||playing()||!inDemo&&!enabled)return;
   if(!$('tmRoster').hidden)refreshList();
   if(!$('tmCanvas').hidden&&mapView)drawBoard();
 }
 const demandOnly=()=>$('tmDemand').getAttribute('aria-pressed')==='true';
 function canStart(){
   const gap=+$('tmGap').value;
   if(inDemo)return '示例只在本机演示，退出示例后再启用上传。';
   if(!native)return '浏览器预览不触发截图、联网或回收文件。';
   if(!enabled)return '请先开启队友位置。只看队友无需设置上传。';
   if(!isConnected())return '请先在本软件中创建或加入房间。';
   if(!Number.isInteger(gap)||gap<2||gap>120)return '请填写 2 至 120 之间的整数秒数。';
   if(demandOnly()&&!$('tmVoiceOn').checked&&(!roomState.fixRefresh||!$('tmRespond').checked))
     return '使用「仅按需」请启用位置口令，或允许响应队友刷新。';
   if(!folder)return '请选择塔科夫保存原生截图的本机文件夹。';
   if(Object.values(bindings).includes('F'+$('tmKey').value))return '该按键与报点快捷键重复，请换一个专用键。';
   if(!$('tmBound').checked)return '请先确认专用截图键。游戏必须处于前台。';
   return '';
 }
 function form(){
   const problem=canStart(),interval=+$('tmGap').value;
   const locked=running||waiting;
   for(const id of ['tmGap','tmKey','tmYaw','tmBound','tmPick','tmRespond'])$(id).disabled=locked||inDemo;
   $('tmPick').disabled=locked||!native||inDemo;
   const manual=demandOnly();
   $('tmDemand').disabled=locked||inDemo;
   $('tmGap').disabled=locked||inDemo||manual;
   $('tmGap').parentElement.classList.toggle('disabled',manual);
   show('tmSync',native&&!inDemo);
   $('tmRespond').disabled=locked||inDemo||!!roomState&&!roomState.fixRefresh;
   $('tmRespond').parentElement.title=running?'停止位置上传后可更改。':roomState&&!roomState.fixRefresh?'旧版房主不支持额外刷新。':'同意队友请求时，提前进行一次原生截图。';
   for(const btn of document.querySelectorAll('[data-gap]')){
    btn.disabled=locked||inDemo;btn.setAttribute('aria-pressed',String(!manual&&interval===+btn.dataset.gap));
   }
   $('tmStart').disabled=waiting||(!running&&!!problem);
   $('tmStart').classList.toggle('stop',running);
   txt('tmHelp',manual?(running?'仅响应口令或已允许的队友请求，切到后台不补拍。':problem||'只在收到请求时触发，启动后不定时采样。'):running?'仅在塔科夫前台运行。切出游戏暂停，停止后不再采集。':problem||'点击后才会启动。按键和回收仅限定位功能。');
   txt('tmTimer',running?(manual?'仅按需':'上传已启动'):'未启动');$('tmTimer').classList.toggle('on',running);
   txt('tmStart',running?(manual?'停止按需上传':'停止自动上传'):waiting?'正在处理…':manual?'开始按需上传':'开始自动上传');
   txt('tmBytes','每次 '+($('tmYaw').checked?'最多 16':'14')+' 字节位置数据');
   txt('tmDir',folder||'尚未选择');
 }
 function sync(){
   const linked=isConnected(),demo=inDemo,active=demo||enabled&&linked;
   const ps=points(),any=ps.length>0;
   const m=area();
   // Follow the room only on a map change. Never override a manual selection on a time tick.
   if(validationArea!==m.id){
     validationArea=m.id;$('tmParseMap').value=String(m.id);status('',false,'tmParsing');
   }
   $('tmEnable').setAttribute('aria-checked',String(enabled));
   $('tmEnable').disabled=demo||!!window.placement?.state.general;
   txt('teamTag',window.placement?.state.general?'停用':demo?'示例':!enabled?'关':running?'上传中':'开');
   txt('teamState',demo?'本机预览':!enabled?'已关闭':running?'上传中':'接收已开启');
   $('teamState').classList.toggle('on',enabled);$('teamTag').classList.toggle('on',enabled);
   txt('teamExplain',demo?'本机示例使用虚拟坐标，不会加入房间或触发截图。':!enabled?'进房不会截图。开启后可以查看队友，上传自己的位置需另行启动。':running?(demandOnly()?'仅在收到口令或已允许的队友请求时更新。':'正在按设定间隔采样。关闭此功能时，报点和回看继续可用。'):'只接收队友位置，定位功能不会截图。');
   txt('tmMapName',demo||linked?m.name:'小队视图');
   txt('tmType',demo?'本机示例':linked?'第 '+roomState.epoch+' 局':'未连接');
   $('tmType').classList.toggle('demo',demo);
   const empty=!active||!any;
   show('tmPlace',mapView||empty);show('tmCanvas',mapView&&!empty);show('tmEmpty',empty);
   $('tmPlace').classList.toggle('empty',empty);$('tmPlace').classList.toggle('list',!mapView);
   txt('tmEmptyTitle',!enabled?'队友位置已关闭':!linked?'先加入小队房间':'等待队友上传位置');
   txt('tmEmptyText',!enabled?'截图报点、回看和房间照常可用':!linked?'进房后只接收位置，不会自动截图':'已连接 '+roomState.members.length+' 人 · 没有人在共享时不会显示虚构位置');
   show('tmExample',!linked&&empty);show('tmRoomOpen',native&&empty&&(!linked||enabled));
   txt('tmRoomOpen',linked?'查看房间':'创建或加入房间');
   show('tmEndDemo',demo&&mapView);show('tmBackDemo',demo&&!mapView);show('tmExampleMap',demo);
   show('tmScale',!empty&&mapView);show('tmNote',!empty);
   txt('tmMapNote',mapView?'昵称在上 · 左侧为估算楼层 · 右侧为更新时间':'楼层仅供参考 · 地名为附近地标');
   show('tmAxes',mapView);
   const axes=TacticalMap.oriented(m).axes;txt('tmAxes','+X '+axes[0]+'  ·  +Z '+axes[1]);
   show('tmRoster',active&&!mapView);show('tmReset',linked&&roomState.slot===1&&enabled);
   txt('tmCount',demo?'示例数据 · 未联网':!enabled?'当前没有位置数据':!linked?'尚未加入房间':ps.length+' / '+members().length+' 人有位置 · 15 秒后淡化');
   flag('tmMapMode',mapView);flag('tmListMode',!mapView);
   flag('tmFull',!near);flag('tmNear',near);
   if(native){
     txt('roomTitle',linked?(currentInvite.startsWith('P1/')?'异地 · ':'')+roomState.room+' · '+roomState.members.length+'/5':'未加入房间');
     document.querySelector('.roomId .dot').classList.toggle('off',!linked);
   }
   form();redraw();
 }
 function demo(){
   if(isConnected())return;
   inDemo=true;demoStarted=performance.now();positions.clear();
   const coords=TacticalMap.samplePoints(area());
   for(const [n,[x,y,z,yaw]] of coords.entries()){
     const floor=TacticalMap.floorAt(area(),{x,y,z});
     positions.set(n+1,{x,y,z,yaw,floor,stamp:demoStarted-[400,2200,6300][n]});
   }
   sync();
 }
 function endDemo(){if(!inDemo)return;inDemo=false;forgetPoints();stopQuick();sync()}
 $('tmExample').onclick=demo;$('tmExampleMap').onchange=demo;
 $('tmEndDemo').onclick=endDemo;$('tmBackDemo').onclick=endDemo;
 $('tmMapMode').onclick=()=>{mapView=true;sync();window.updateLiveOptions?.()};
 $('tmListMode').onclick=()=>{mapView=false;sync();window.updateLiveOptions?.()};
 $('tmFull').onclick=()=>{near=false;sync();window.updateLiveOptions?.()};
 $('tmNear').onclick=()=>{near=true;sync();window.updateLiveOptions?.()};
 $('tmEnable').onclick=()=>{
   if(window.placement?.state.general)return;
   if(inDemo)return;
   if(!native){receive({kind:'enabled',value:!enabled});return}
   if(enabled){waiting=false;running=false;stopQuick();forgetPoints();$('tmBound').checked=false}
   send('enable',{value:!enabled});
 };
 $('tmPick').onclick=()=>send('folder');
 $('tmDemand').onclick=()=>{
   const gap=+$('tmGap').value;
   if(!Number.isInteger(gap)||gap<2||gap>120)$('tmGap').value='5';
   flag('tmDemand',!demandOnly());$('tmBound').checked=false;form()
 };
 for(const el of document.querySelectorAll('[data-gap]'))el.onclick=()=>{
   if(demandOnly()||$('tmGap').value!==el.dataset.gap)$('tmBound').checked=false;
   flag('tmDemand',false);
   $('tmGap').value=el.dataset.gap;form()
 };
 for(const id of ['tmGap','tmKey','tmBound','tmYaw','tmRespond'])$(id).oninput=()=>{if(id!=='tmBound')$('tmBound').checked=false;form()};
 $('tmStart').onclick=()=>{
   if(!native||waiting||inDemo)return;
   if(!running&&canStart()){form();return}
   const acceptRefresh=$('tmRespond').checked&&!$('tmRespond').disabled;
   waiting=true;form();status('');
   if(running)send('stop');else send('start',{key:+$('tmKey').value,interval:+$('tmGap').value,heading:$('tmYaw').checked,acceptRefresh,onDemand:demandOnly(),confirmed:$('tmBound').checked});
 };
 $('tmFilename').oninput=$('tmParseMap').onchange=()=>status('',false,'tmParsing');
 $('tmFill').onclick=()=>{
   const map=squadMaps[+$('tmParseMap').value-1];
   const [x,y,z]=TacticalMap.samplePoints(map)[2];
   if(!Number.isFinite(y)){status('本图暂无楼层示例。',true,'tmParsing');return}
   const xyz=[x,y,z].map(v=>v.toFixed(2)).join(', ');
   const text='2026-09-04[18-33]_'+xyz+'_-0.03307, -0.13322, 0.00384, -0.99053_21.87 (0).png';
   filledExample={text,x,y,z};
   $('tmFilename').value=text;
   status('',false,'tmParsing');
 };
 $('tmParse').onclick=()=>{
   const text=$('tmFilename').value.trim();
   if(native)send('checkName',{text});
   else if(text===filledExample?.text)receive({kind:'parsed',...filledExample,yaw:15.3222});
   else status('请在同一桌面软件中验证其他文件名。',true,'tmParsing');
 };
 // Route selection is local. TURN details never enter invitations, room messages or preferences.
 function clearRelay(){
   $('netCustom').checked=false;$('netRelayOnly').checked=false;
   for(const n of ['netRelayHost','netRelayUser','netRelayPass'])$(n).value='';
   show('netCustomFields',false);
 }
 $('netCustom').onchange=()=>{
   if(!$('netCustom').checked)clearRelay();
   else show('netCustomFields',true);
 };
 function prepareRelay(){
   if($('netAdvanced').hidden||!$('netCustom').checked)return true;
   const url=$('netRelayHost').value.trim(),user=$('netRelayUser').value.trim(),pass=$('netRelayPass').value;
   if(!window.taclinkRoutes?.prepare(url,user,pass,$('netRelayOnly').checked)){
     $('netAdvanced').open=true;roomStatus('请填写有效的 TURN 域名和临时凭据。仅支持 turns 加密连接，默认 TCP 443。',true);
     return false;
   }
   clearRelay();$('netAdvanced').open=false;
   return true;
 }
 let joinSession=0;
 function progress(step,failed=false){
   show('netProgress',step>0);
   [...$('netProgress').children].forEach((el,i)=>{
     el.className=i<step-1?'done':i===step-1?(failed?'failed':'current'):'';
     if(i===step-1)el.setAttribute('aria-current','step');else el.removeAttribute('aria-current');
   });
 }
 function checkBackup(){
   $('backupStart').disabled=!$('backupIp').value;
 }
 function backupChanged(code=''){
   const active=!!code;
   $('backupCode').value=code;$('netBackup').classList.toggle('active',active);
   txt('netBackupLabel',active?'备用入口已开启 · T1/':'备用邀请 · 局域网或虚拟组网');
   show('backupLive',active);show('backupPick',!active);checkBackup();
 }
 function routes(list){
   const select=$('backupIp'),prior=select.value;
   select.replaceChildren(new Option(list.length?'请选择私网地址':'未找到可用私网地址',''));
   for(const item of list)select.add(new Option(item.label+' · '+item.ip,item.ip));
   if(list.some(x=>x.ip===prior))select.value=prior;
   checkBackup();
 }
 function askRoutes(){
   if(roomState?.slot===1&&currentInvite.startsWith('P1/')&&!$('backupCode').value)send('backupRoutes');
 }
 $('netBackup').ontoggle=()=>{if($('netBackup').open)askRoutes()};
 $('backupRefresh').onclick=askRoutes;
 $('backupIp').onchange=checkBackup;
 $('backupStart').onclick=()=>{if($('backupIp').value)send('backupStart',{ip:$('backupIp').value})};
 $('backupStop').onclick=()=>send('backupStop');
 $('backupCopy').onclick=()=>send('backupCopy');
 function networkType(){
   const create=mode==='create',remote=create?$('netKind').value==='remote':$('netInvite').value.trim().startsWith('P1/');
   show('netKindWrap',create);show('netIpWrap',create&&!remote);
   show('netAdvanced',remote);if(!remote){clearRelay();$('netAdvanced').open=false}
   txt('netHelp',create?'建房后可在房间里开备用入口，提供给同一私网或虚拟组网的队友。没有自备中继时，无需在这里填写。':'加入时自动尝试直连和中继，短暂故障重试一次。仍然超时可向房主索取同一私网的 T1/ 备用邀请。');
   progress(0);
   txt('netGo',create?(remote?'创建异地房间':'创建局域网房间'):'加入房间');
   txt('netAbout',!create&&!$('netInvite').value.trim()?'粘贴房主发来的邀请串，自动识别异地和局域网房间。':
     remote?'通过 PeerJS 匹配，优先直接连接。双方可能获知彼此的网络地址。只邀请信任的队友，建议设密码。':'适合在同一私网内直连。选择 127.0.0.1 只能在本机测试。');
 }
 function busyRoom(value){
   for(const id of ['netGo','netCreate','netJoin','netKind','netIp','netInvite','netNick','netForget','netPassword','netTitle','netMap'])$(id).disabled=value;
   show('netCancel',value);
   for(const id of ['netCustom','netRelayHost','netRelayUser','netRelayPass','netRelayOnly'])$(id).disabled=value;
 }
 $('netKind').onchange=networkType;$('netInvite').oninput=networkType;
 $('netCancel').onclick=()=>send('cancelJoin');
 let named=false,nameTouched=false,unwritten=false;
 function fillName(name){
   named=!!name;nameTouched=false;
   $('netNick').value=name||'侦察员';
   show('netForget',named);show('netNickHint',!named);
 }
 $('netNick').oninput=()=>{nameTouched=true};
 $('netForget').onclick=()=>send('forgetNickname');
 function selectRoom(next){
   clearRelay();$('netAdvanced').open=false;mode=next;const create=mode==='create';
   if(!create&&!named&&!nameTouched&&$('netNick').value==='侦察员')$('netNick').value='队员'+Math.floor(10+Math.random()*90);
   flag('netCreate',create);flag('netJoin',!create);txt('netGo',create?'创建房间':'加入房间');
   for(const id of ['netTitleWrap','netMapWrap'])show(id,create);networkType();
   show('netInviteWrap',!create);$('netInvite').required=!create;$('netTitle').required=create;
   $('netPassword').value='';roomStatus('');
 }
 function netView(){
   const joined=isConnected();show('netForm',!joined);show('netManage',joined);
   if(!joined)return;
   const host=roomState.slot===1;
   show('netBackup',host&&currentInvite.startsWith('P1/'));
   txt('netRoomName',roomState.room);txt('netCapacity',area().name+' · '+members().length+'/5');
   const root=$('netMembers');root.replaceChildren();
   for(const m of members()){
     const item=document.createElement('li'),nm=document.createElement('span'),info=document.createElement('small');
     nm.textContent=m.name+(m.id===1?' · 房主':'')+(m.id===roomState.slot?' · 我':'');info.textContent=(m.reports?'报点开':'报点关')+' · '+(m.enabled?'位置开':'位置关');
     item.append(nm,info);
     if(host&&m.id!==1){const kick=document.createElement('button');kick.textContent='移出';kick.onclick=()=>send('kick',{id:m.id});item.append(kick)}
     root.append(item);
   }
   show('netOwner',host);$('netLock').checked=roomState.locked;
   $('netCode').value=currentInvite;
   show('netRoute',currentInvite.startsWith('P1/'));
   window.refreshRoute?.();
   txt('netLeave',host?'解散房间':'退出房间');
   txt('netHint',currentInvite.startsWith('P1/')?'异地房间 · 邀请串不含密码。房主需保持程序运行，解散后邀请失效。':currentInvite.startsWith('T1/127.')?'本机房只能在这台电脑使用。与队友联机时请选择局域网地址。':'只把邀请串交给信任的队友。密码请另行告知。');
 }
 function openRoom(){
   if(!native){$('roomBtn').click();return}
   endDemo();stopQuick();bindName='';drawKeys();keyInfo();netView();roomStatus('');
   if(!roomState)selectRoom(mode);
   if(!$('netRoom').open)$('netRoom').showModal();window.refreshRoute?.();
 }
 if(native)$('roomBtn').addEventListener('click',e=>{e.stopImmediatePropagation();openRoom()},true);
 $('tmRoomOpen').onclick=openRoom;
 $('netClose').onclick=$('netDone').onclick=()=>$('netRoom').close();
 $('netRoom').onclose=()=>{clearRelay();window.taclinkRoutes?.reset();if($('netGo').disabled&&!roomState)send('cancelJoin');$('netPassword').value='';roomStatus('')};
 $('netCreate').onclick=()=>selectRoom('create');$('netJoin').onclick=()=>selectRoom('join');
 $('netSubmit').onsubmit=e=>{
   e.preventDefault();if($('netGo').disabled||!native)return;
   const nickname=$('netNick').value.trim(),title=$('netTitle').value.trim(),password=$('netPassword').value,invite=$('netInvite').value.trim();
   if(!nickname||mode==='create'&&!title||mode==='join'&&!invite){roomStatus('请填写昵称、房间名或邀请串。',true);return}
   window.taclinkRoutes?.reset();
   if(!prepareRelay())return;
   $('netPassword').value='';$('netAdvanced').open=false;busyRoom(true);
   send(mode,{nickname,title,password,invite,ip:$('netIp').value,remote:mode==='create'&&$('netKind').value==='remote',map:+$('netMap').value});
 };
 $('netLock').onchange=()=>send('lock',{value:$('netLock').checked});
 $('netLeave').onclick=()=>send('leave');$('netCopy').onclick=()=>send('copy');
 function newRound(){
   if(!isConnected()||roomState.slot!==1)return;
   $('tmRoundMap').value=roomState.map;$('tmRound').showModal();
 }
 $('netNewRound').onclick=$('tmReset').onclick=newRound;
 $('tmRoundCancel').onclick=$('tmRoundClose').onclick=()=>$('tmRound').close();
 $('tmRoundOK').onclick=()=>{send('map',{id:+$('tmRoundMap').value});$('tmRound').close()};
 function receive(m){
   if(m.kind==='rtc')return;
   if(!m)return;
   switch(m.kind){
    case 'target':
      if(m.general){if(inDemo)endDemo();if(view==='team')activate('report');$('tmBound').checked=false}
      break;
    case 'nickname':
     unwritten=!m.saved;
     if(m.saved){
       fillName(m.nickname);
       if(!m.nickname){$('netNick').value='';$('netNick').focus();roomStatus('本机已忘记昵称。下次成功进房时会保存新昵称。')}
     }else roomStatus(m.nickname?'昵称未保存，请检查本机写入权限。':'未能清除昵称，请检查本机写入权限。',true);
     break;
    case 'terrain':
      TacticalMap.supply(m.id,m.lines);
      if(atlas.open&&+$('atlasMap').value===m.id)chart.draw();
      if(area().id===m.id)redraw();
      if(m.id===1)window.dispatchEvent(new Event('terrainPreview'));
      break;
    case 'bootstrap':
     if(typeof m.nickname==='string'&&!roomState)fillName(m.nickname);
     $('netIp').replaceChildren();for(const ip of m.addresses)$('netIp').add(new Option(ip+(ip==='127.0.0.1'?' · 仅本机':' · 局域网'),ip));
     folder=m.folder||'';document.body.dataset.desktop='ready';sync();break;
    case 'folder':folder=m.folder;$('tmBound').checked=false;form();break;
    case 'connecting':joinSession=m.session;busyRoom(true);progress(m.remote&&!m.create?1:0);
      roomStatus(m.remote?(m.create?'正在申请异地邀请…':'正在连接匹配服务…'):'正在连接本机或局域网房间…');break;
    case 'joinStep':
      if(!$('netGo').disabled||roomState||m.session!==joinSession)break;
      progress(m.stage);
      roomStatus((m.retry?'重试 1/1 · ':'')+(['','正在连接匹配服务…','已匹配，等待房主响应…','房主已响应，正在建立数据通道…','通道已连接，正在验证房间…'][m.stage]||''));break;
    case 'backupRoutes':routes(m.choices||[]);break;
    case 'backupCopied':roomStatus('备用邀请已复制，请把密码另外告知队员。');break;
    case 'backupUpdate':
      backupChanged(m.invite);roomStatus(m.invite?'备用入口已开启。原异地邀请继续有效。':'已停止接受新的备用连接。');
      if(!m.invite)askRoutes();break;
    case 'rtcInfo':roomStatus(m.offline?'匹配服务重连中，已连接的队友可继续使用。':'异地匹配已恢复。',m.offline);break;
    case 'connected':progress(0);currentInvite=m.invite;busyRoom(false);roomStatus(unwritten?'已连接。昵称未保存，请检查本机写入权限。':'已连接。进房不会自动截图。',unwritten);break;
    case 'copied':roomStatus('邀请串已复制。');break;
    case 'roster':{
      if(!Array.isArray(m.members))return;
      if(roomState&&(roomState.epoch!==m.epoch||roomState.map!==m.map)){
        forgetPoints();running=false;waiting=false;$('tmBound').checked=false;stopQuick();status('已切换到新一局，请核对地图后重新启动上传。');show('tmStats',false);
      }
      roomState=m;
      for(const id of positions.keys())if(!m.members.some(v=>v.id===id&&v.enabled))positions.delete(id);
      netView();sync();break;
    }
    case 'disconnected':
      progress(0);clearRelay();window.taclinkRoutes?.reset();backupChanged();routes([]);$('netBackup').open=false;show('netBackup',false);
      roomState=null;currentInvite='';txt('netRoute','');show('netRoute',false);forgetPoints();stopQuick();running=false;waiting=false;
      busyRoom(false);$('tmBound').checked=false;
      if($('tmRound').open)$('tmRound').close();
      status('房间已断开，自动上传已停止。');show('tmStats',false);
      netView();roomStatus(m.reason||'已退出房间。',!!m.reason);sync();break;
    case 'enabled':
      enabled=!!m.value;
      if(!enabled){stopQuick();forgetPoints();running=false;waiting=false;show('tmStats',false);$('tmBound').checked=false}
      status('');sync();break;
    case 'timer':
      waiting=false;running=!!m.running&&enabled&&isConnected();
      if(!running){positions.delete(slot());$('tmBound').checked=false}
      status(m.info,!!m.info&&/保留|暂停|拒绝/.test(m.info));
      if(m.sent!=null){show('tmStats',true);txt('tmStats','本轮已发送 '+m.sent+' 次 · 已回收 '+m.cleaned+' 张')}
      sync();break;
    case 'point':
      if(!enabled||inDemo||!roomState||m.map!==roomState.map||m.epoch!==roomState.epoch||!members().some(v=>v.id===m.id&&v.enabled))return;
      if(m.id===slot()&&!running)return;
      positions.set(m.id,{x:m.x,y:m.y,z:m.z,yaw:m.yaw,floor:TacticalMap.floorAt(area(),m),stamp:performance.now()-m.age});pointReceived();break;
    case 'withdraw':if(!inDemo){positions.delete(m.id);sync()}break;
    case 'parsed':{
      if(m.invalid){status('无法识别。请只粘贴原生 PNG 文件名。',true,'tmParsing');break}
      const map=squadMaps[+$('tmParseMap').value-1],floor=TacticalMap.floorAt(map,m);
      const heading=m.yaw==null?' · 无水平朝向':' · 朝向 '+m.yaw.toFixed(1)+'°（+Z 为 0°）';
      status(map.name+(floor?' · 估算 '+floor:' · 未判定楼层')+' · X '+m.x+' · Y '+m.y+' · Z '+m.z+heading,false,'tmParsing');
      break;
    }
    case 'error':case 'rejected':
      if($('netGo').disabled){
        window.taclinkRoutes?.reset();
        const step=Number(/^【联机 ([1-4])】/.exec(m.message||'')?.[1]);
        if(!$('netProgress').hidden)progress(step||0,true);
      }
      waiting=false;busyRoom(false);
      if($('netRoom').open)roomStatus(m.message,true);else if(!window.savingSettings)status(m.message,true);
      form();break;
   }
   window.dispatchEvent(new CustomEvent('squad-event',{detail:m}));
 }
 if(native){bridge.addEventListener('message',e=>receive(e.data));send('ready')}
 window.squadUI={native,send,openRoom,teamOpen:()=>enabled,isUploading:()=>running,demandOnly,mapMode:()=>mapView,nearMode:()=>near,refreshForm:form,setMapMode:(v,n)=>{mapView=v;near=n;sync()},room:()=>roomState,renderMini:()=>({players:inDemo||!enabled?[]:points(),slot:slot(),area:area(),mapView})};
 selectRoom('create');activate(location.hash==='#team'?'team':'report');
 if(location.hash==='#demo'){activate('team');demo()}
 document.addEventListener('visibilitychange',()=>{if(!document.hidden)sync()});atlas.addEventListener('close',sync);
 new ResizeObserver(()=>redraw()).observe($('tmPlace'));
 setInterval(()=>{
   if(!enabled&&!inDemo)return;
   const now=performance.now();
   if(inDemo&&now-demoStarted>5000){
     const t=now-demoStarted;
     for(const [n,p] of positions)p.stamp=now-([0,400,2200,6300][n]+t%5000);
   }
   let expired=false;
   if(!inDemo)for(const [n,p] of positions)if(now-p.stamp>=180000){positions.delete(n);expired=true}
   if(expired)sync();else if(positions.size)redraw();
 },500);
})();
