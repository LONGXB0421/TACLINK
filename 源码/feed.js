const $=id=>document.getElementById(id);
const txt=(id,value)=>{const node=$(id);if(node.textContent!==String(value))node.textContent=value};
const clamp=(n,lo,hi)=>Math.min(hi,Math.max(n,lo));
const boards={};
const viewW=784,viewH=442;
const sourceScale=1.5;
Yard.cams.front.f=810;
function blank(w=viewW,h=viewH){
  const c=document.createElement('canvas');c.width=w;c.height=h;return c;
}
function source(view){
  if(!boards[view]){
    const c=blank();Yard.draw(c,Yard.cams[view],sourceScale);boards[view]=c;
  }
  return boards[view];
}
function anchor(view,index){
  const t=Yard.targets[index],p=Yard.projector(Yard.cams[view])(t.x,t.y,t.z);
  return {view,x:clamp(Math.round(p.x),viewW/2,Yard.W-viewW/2),y:clamp(Math.round(p.y),viewH/2,Yard.H-viewH/2)};
}
function paint(out,pos){
  const g=out.getContext('2d');g.imageSmoothingQuality='high';
  g.drawImage(source(pos.view),(pos.x-viewW/2)*sourceScale,(pos.y-viewH/2)*sourceScale,viewW*sourceScale,viewH*sourceScale,0,0,out.width,out.height);
}
let pos=anchor('front',5);
let moves=[{time:-2000,pos}],uid=0,feed=[],chosen=null,hidden=false,unseen=0,zoomed=false;
let autoId,flashId,voiceAt=-1e5,peerN=0,bindName='',paused=false;
let room={title:'演练房',code:'396217',people:['我','阿澈','大熊'],password:'',locked:false};
const defaults={fire:'F8',undo:'F9',older:'ArrowLeft',newer:'ArrowRight',latest:'ArrowUp',hide:'ArrowDown',panel:'F2',peek:'F4',mates:'F6',incoming:'F3',speak:'F7'};
const keyNames={fire:'截图报点',undo:'撤回',older:'上一张',newer:'下一张',latest:'最新一张',hide:'报点显隐',panel:'切换设置',peek:'按住放大',mates:'位置浮窗',incoming:'模拟收图',speak:'试口令'};
const playing=()=>document.body.classList.contains('playing');
let peeking=false,wasHidden=false,heldKey=null,pressId=0,longTap=false;
function switchPanel(play){
 if(document.querySelector('dialog[open]'))return;
 if(window.teamSwitch)window.teamSwitch(play);
 stopPeek();document.activeElement?.blur();bindName='';drawKeys();keyInfo();
 document.body.classList.toggle('playing',play);
 $('popup').inert=play;
 showFull(false);window.scrollTo(0,0);
 hidden=feed.length===0;display();auto();
}
function peek(){
 if(!feed.length||peeking)return;
 peeking=true;wasHidden=hidden;hidden=false;display(false);showFull(true);clearTimeout(autoId);
}
function stopPeek(){
 if(!peeking)return;
 peeking=false;heldKey=null;showFull(false);
 hidden=wasHidden&&!unseen;
 if(unseen&&wasHidden)openAt(0);else{display(false);auto()}
}
function clickPlaySwitch(){switchPanel(!playing())}
let bindings={...defaults};
const nice=key=>({ArrowLeft:'←',ArrowRight:'→',ArrowUp:'↑',ArrowDown:'↓',' ':'空格',Backspace:'退格',Delete:'Del',PageUp:'PgUp',PageDown:'PgDn',Mouse4:'侧键 1',Mouse5:'侧键 2'}[key]||key);
function message(str,alert=false){
  clearTimeout(flashId);$('liveHelp').hidden=true;
  txt('flash',str);$('flash').hidden=false;$('flash').style.color=alert?'#ffb595':'#b6facf';
  flashId=setTimeout(()=>{$('flash').hidden=true;$('liveHelp').hidden=false},1600);
}
function lastOwn(){return feed.find(f=>f.self)}
function index(){return feed.findIndex(f=>f.id===chosen)}
function current(){return feed[index()]}
function ago(stamp){
 const v=Math.max(0,Math.floor((performance.now()-stamp)/1000));
 return v+'秒前';
}
function frameAuthor(f){return f.self&&f.status?'我 · '+f.status:f.user}
function paintTime(){
 const item=current();
 if(item){
  txt('age',ago(item.stamp));
  const old=performance.now()-item.stamp>=8000;
  $('popup').classList.toggle('old',old);
  txt('author',(paused?'回看 · ':old?'旧图 · ':'')+frameAuthor(item)+(item.type==='口令'?' · 口令':''));
 }
 document.querySelectorAll('#history [data-when]').forEach(e=>{const age=ago(+e.dataset.when);if(e.textContent!==age)e.textContent=age});
}
function auto(){
 clearTimeout(autoId);
 if(playing()&&+$('duration').value&&!paused&&!zoomed&&!hidden&&feed.length)autoId=setTimeout(()=>{
   if(!paused&&!zoomed){hidden=true;display(false)}
 },+$('duration').value*1000);
}
function showFull(value){
 zoomed=value;$('popup').classList.toggle('expanded',value);
 $('popup').setAttribute('aria-expanded',String(value));
 $('popup').setAttribute('aria-label',value?'收起报点图':'放大报点图');
}
function filmstrip(){
 const target=$('history');target.replaceChildren();
 if(!feed.length){
  const p=document.createElement('p');
  const trial=window.squadUI?.native&&window.placement?.state.general&&!window.squadUI.room();
  p.textContent=trial?'切到所选窗口按 '+nice(bindings.fire)+' 试拍。图片只在本机显示。':'这里会保留本房间的新报点。按 '+nice(bindings.fire)+' 发出第一张。';target.append(p);return;
 }
 const count=matchMedia('(max-width:680px)').matches?3:5;
 const start=clamp(index()-Math.floor(count/2),0,Math.max(0,feed.length-count));
 feed.slice(start,start+count).forEach((f,n)=>{
  const b=document.createElement('button');b.type='button';b.setAttribute('aria-pressed',String(f.id===chosen));
  b.setAttribute('aria-label','查看第 '+(start+n+1)+' 张，'+f.user+'，'+f.type+'，'+ago(f.stamp));
  const image=document.createElement('span');image.className='shot';
  if(!f.mini){f.mini=blank(260,147);f.mini.getContext('2d').drawImage(f.image,0,0,f.mini.width,f.mini.height)}
  const mini=f.mini;
  const box=document.createElement('span');box.className='box';image.append(mini,box);
  const meta=document.createElement('span');meta.className='entry';
  const sender=document.createElement('span');sender.textContent=frameAuthor(f);sender.dataset.frameAuthor=f.id;
  const label=document.createElement('small');label.dataset.when=f.stamp;label.textContent=ago(f.stamp);
  meta.append(sender,label);b.append(image,meta);
  b.addEventListener('click',()=>{
    const at=feed.findIndex(x=>x.id===f.id);if(at<0)return;
    if(f.report&&window.squadUI?.native)window.squadUI.send('board',{action:'select',slot:f.report.slot,id:f.report.id});
    openAt(at);
  });target.append(b);
 });
}
function display(rebuild=true){
 const item=current(),i=index(),has=!!item;
 if(!has){hidden=true;paused=false;unseen=0}
 $('popup').hidden=hidden||!has; $('popup').classList.toggle('history',paused);
 if(has){
  $('shotCanvas').getContext('2d').drawImage(item.image,0,0,viewW,viewH);
  txt('author',(paused?'回看 · ':'')+frameAuthor(item)+(item.type==='口令'?' · 口令':''));
 }
 $('older').disabled=i<0||i>=feed.length-1;$('newer').disabled=i<=0;
 $('latest').disabled=!has;$('hide').disabled=!has;$('undo').disabled=!lastOwn();
 txt('hide',nice(bindings.hide)+(hidden?' 显示':' 隐藏'));
 txt('total',has?(i+1)+' / '+feed.length:'0 张');
 $('newTip').hidden=!unseen;
 txt('newTip',unseen+' 条新报点 · '+nice(bindings.latest)+' 返回');
 txt('feedback',paused?'回看已锁定':!has?'等待报点':hidden?'小窗已收起':'正在显示最新报点');
 if(rebuild)filmstrip();
 paintTime();if(window.realShotUI)window.realShotUI();
}
function openAt(i){
 if(!feed.length||i<0||i>=feed.length)return;
 chosen=feed[i].id;hidden=false;paused=i>0;if(!paused)unseen=0;
 showFull(peeking);display();auto();
}
function addFrame({user,self=false,type='按键',at=performance.now(),point=pos,report=null}){
 const frame={user,self,type,stamp:at,id:++uid,image:report?.decoded||blank(),status:report?.status||''};
 if(report)frame.report={id:report.id,slot:report.slot};
 else paint(frame.image,point);
 feed.unshift(frame);
 const protecting=!!report?.holdOwn&&!!current()?.self&&!paused;
 const locked=!self&&(paused||zoomed||protecting);
 if(feed.length>20){
  // 正在阅读的那张优先保留，其余记录按最早时间淘汰
  const n=feed[20].id===chosen&&locked?19:20;feed.splice(n,1);
 }
 if(!locked||chosen===null){
  if(self)wasHidden=false;
  chosen=frame.id;hidden=false;paused=false;unseen=0;showFull(self&&peeking);
 }else{paused=!protecting;unseen++}
 display();auto();
}
function capture(type='按键',offset=0){
 const now=performance.now(),at=now-offset;
 if(type==='口令'&&lastOwn()?.type==='按键'&&now-lastOwn().stamp<450){
  voiceMsg('刚刚已按键报点，重复口令未发送。',true);return false
 }
 const p=moves.slice().reverse().find(x=>x.time<=at)?.pos||moves[0].pos;
 addFrame({self:true,user:'我',type,point:p,at});
 message(type==='口令'?'口令命中 · 已回取 '+offset+' ms':'已截取模拟画面');
 return true;
}
function peer(){
 const guests=room.people.slice(1);
 if(!guests.length){message('请在「房间」中模拟加入一名队友',true);return}
 const presets=[['angle',2],['a',6],['front',7],['angle',1],['a',3],['front',4]];
 const [cam,id]=presets[peerN%presets.length],who=guests[peerN%guests.length];peerN++;
 addFrame({user:who,type:'队友',point:anchor(cam,id)});
 message(who+' 发来一张报点图'+(paused?' · 回看不跳转':''));
}
function undo(){
 const frame=lastOwn();
 if(!frame){message('没有可撤回的自己的报点',true);return}
 const i=feed.indexOf(frame);feed.splice(i,1);
 if(chosen===frame.id){chosen=feed[0]?.id??null;unseen=0;paused=false;showFull(false)}
 else if(unseen&&i<unseen)unseen--;
 if(index()===0){paused=false;unseen=0}
 display();auto();message('已撤回自己最近的一张图');
}
function toggle(){
 if(!feed.length)return;
 hidden=!hidden;showFull(false);display(false);auto();
}
function run(action){
 if(action==='mates'){if(window.matesPeek)window.matesPeek();return}
 if(window.realShotAction?.(action))return;
 if(action==='panel'){clickPlaySwitch();return}
 if(action==='peek'){peek();return}
 if(action==='incoming'){peer();return}
 if(action==='speak'){trialVoice();return}
 if(action==='fire')capture();
 if(action==='undo')undo();
 if(action==='older')openAt(index()+1);
 if(action==='newer')openAt(index()-1);
 if(action==='latest')openAt(0);
 if(action==='hide')toggle();
}
$('live').addEventListener('click',e=>{
 if(document.body.classList.contains('inMatch'))return;
 if(longTap){longTap=false;return}
 if(zoomed){showFull(false);auto();return}
 const rec=$('live').getBoundingClientRect(),ratio=Math.max(rec.width/viewW,rec.height/viewH);
 const x=clamp(Math.round(pos.x+(e.clientX-rec.left-rec.width/2)/ratio),viewW/2,Yard.W-viewW/2);
 const y=clamp(Math.round(pos.y+(e.clientY-rec.top-rec.height/2)/ratio),viewH/2,Yard.H-viewH/2);
 pos={view:'front',x,y};paint($('live'),pos);
 const now=performance.now();moves.push({time:now,pos});
 while(moves.length>2&&moves[1].time<now-1000)moves.shift();
});
$('popup').addEventListener('click',()=>{showFull(!zoomed);if(!zoomed&&unseen)display();auto()});
$('backToGame').addEventListener('click',()=>switchPanel(true));
$('live').addEventListener('contextmenu',e=>{
 e.preventDefault();
 if(playing()){clearTimeout(pressId);switchPanel(false)}
});
$('live').addEventListener('pointerdown',e=>{
 if(e.pointerType!=='touch'||!playing())return;
 longTap=false;clearTimeout(pressId);
 pressId=setTimeout(()=>{longTap=true;switchPanel(false)},650);
});
for(const event of ['pointerup','pointercancel'])document.addEventListener(event,()=>clearTimeout(pressId));
window.addEventListener('blur',stopPeek);
window.addEventListener('keyup',e=>{
 if(heldKey&&(e.code===heldKey||e.key===heldKey))stopPeek();
});
window.addEventListener('pointerup',e=>{
 if(e.button===3||e.button===4)stopPeek();
});
$('newTip').addEventListener('click',()=>run('latest'));
for(const name of ['fire','undo','older','newer','latest','hide','incoming'])$(name).addEventListener('click',()=>run(name));
function keyInfo(message='',bad=false){
 window.teamKeyInfo?.(message,bad);
 txt('keyInfo',message||(window.squadUI?.native?'点击功能后按新键，Esc 取消。点保存设置可保留。':'点击功能后按新键，Esc 取消。本页有效。'));$('keyInfo').classList.toggle('error',bad);
}
function drawKeys(){
 if($('matesKey'))txt('matesKey',nice(bindings.mates));
 window.teamKeyLabel?.();
 if(window.updateLiveOptions)window.updateLiveOptions();
 $('keys').replaceChildren();
 Object.keys(bindings).forEach(name=>{
   const btn=document.createElement('button'),k=document.createElement('kbd');
   btn.setAttribute('aria-pressed',String(bindName===name));btn.dataset.binding=name;
   btn.textContent=keyNames[name];k.textContent=bindName===name?'请按键':nice(bindings[name]);btn.append(k);
   btn.addEventListener('click',()=>{bindName=bindName===name?'':name;drawKeys();keyInfo(bindName?'请按一个键。Esc 取消，重复键会提示。':'')});
   $('keys').append(btn);
 });
 txt('fireKey',nice(bindings.fire));txt('panelKey',nice(bindings.panel));txt('peekKey',nice(bindings.peek));txt('incomingKey',nice(bindings.incoming));
 txt('liveHelp','点画面调整视角，按 '+nice(bindings.fire)+' 报点');
 txt('older',nice(bindings.older)+' 上一张');txt('newer','下一张 '+nice(bindings.newer));
 txt('latest',nice(bindings.latest)+' 最新');
}
function bindOrRun(key,ev){
 if(bindName){
  ev.preventDefault();
  if(key==='Escape'){bindName='';drawKeys();keyInfo();return}
  if((['Control','Shift','Alt','Meta','Tab','CapsLock','Enter','Process','Unidentified'].includes(key)||!window.squadUI?.native&&['F5','F11','F12'].includes(key))||ev.ctrlKey||ev.altKey||ev.metaKey||ev.isComposing){
   keyInfo('请换一个普通单键，避免系统键或浏览器快捷键。',true);return
  }
  if(window.squadUI?.native&&!/^(F([1-9]|1[0-2])|[A-Z0-9 ]|Arrow(Up|Right|Down|Left)|Mouse[45]|Backspace|Insert|Delete|Home|End|PageUp|PageDown)$/.test(key)){
   keyInfo('请选择 F 键、字母、数字、方向键或鼠标侧键。',true);return
  }
  if(window.squadUI?.native&&key==='F'+$('tmKey').value){keyInfo('该键已分配给定位截图。',true);return}
  const other=Object.keys(bindings).find(k=>k!==bindName&&bindings[k]===key);
  if(other){keyInfo('已用于「'+keyNames[other]+'」，请换一个键。',true);return}
  bindings[bindName]=key;bindName='';drawKeys();keyInfo(window.squadUI?.native?'按键已更新，点保存设置可保留。':'按键已更新。本页有效。');display();return;
 }
 if(key==='Escape'){
  if(peeking){stopPeek();return}
  if(zoomed){showFull(false);auto();return}
  if(!playing()){switchPanel(true);return}
 }
 const action=Object.keys(bindings).find(k=>bindings[k]===key);
 if(action){ev.preventDefault();if(action==='peek')heldKey=ev.code||ev.key;run(action)}
}
document.addEventListener('keydown',e=>{
 if(document.querySelector('dialog[open]')||e.isComposing||bindName&&e.repeat)return;
 if(!bindName){
   if(e.ctrlKey||e.altKey||e.metaKey)return;
   if(e.repeat){if(Object.values(bindings).includes(e.key))e.preventDefault();return}
   if(e.key!=='Escape'&&e.target.matches('input[type="text"],input[type="number"],input[type="password"],textarea,select,[contenteditable=true]'))return;
   if(e.target.matches('input[type=range]')&&/^Arrow/.test(e.key))return;
   if(e.target.matches('button,input[type=checkbox]')&&[' ','Enter'].includes(e.key))return;
 }
 const k=e.key.length===1?e.key.toUpperCase():e.key;
 bindOrRun(k,e);
});
document.addEventListener('pointerdown',e=>{
 if(document.querySelector('dialog[open]'))return;
 if(e.button===3||e.button===4){bindOrRun('Mouse'+(e.button+1),e);return}
 if(bindName&&!e.target.closest('#keys,#tmBind')){bindName='';drawKeys();keyInfo()}
});
function appearance(){
 for(const id of ['opacity','size','frame','rewind'])txt(id+'Val',$(id).value+(id==='rewind'?' ms':'%'));
 $('scene').style.setProperty('--imageOpacity',+$('opacity').value/100);
 $('scene').style.setProperty('--popSize',$('size').value+'%');
 document.body.style.setProperty('--boxSize',$('frame').value+'%');
 $('popup').dataset.corner=$('position').value;
 window.placement?.sync();
 $('popup').dataset.time=$('timeMode').value;
 if(window.updateLiveOptions)window.updateLiveOptions();
 txt('liveArea','16∶9 屏幕下约占 '+Math.round((+$('size').value)**2/100*10)/10+'% 的画面');
}
for(const id of ['opacity','size','frame','rewind','timeMode'])$(id).addEventListener('input',appearance);
$('duration').addEventListener('change',auto);
const normalize=s=>s.toLowerCase().trim().replace(/[，,！!。？?、.\s]/g,'');
function voiceMsg(msg,bad=false){txt('voiceResult',msg);$('voiceResult').classList.toggle('error',bad)}
function trialVoice(){
 if(!$('voiceOn').checked)return;
 const words=$('phrases').value.split(/[,，、;；]/).map(normalize).filter(Boolean);
 const sample=normalize($('said').value);
 if(!words.length){voiceMsg('请至少添加一个触发词。',true);return}
 if(!sample||!words.includes(sample)){voiceMsg('没有命中，未发图。请完整输入一个触发词。',true);return}
 const now=performance.now();
 if(now-voiceAt<1000){voiceMsg('1 秒防连发已拦截重复口令。',true);return}
 voiceAt=now;
 if(!capture('口令',+$('rewind').value))return;
 voiceMsg('命中口令，已取 '+$('rewind').value+' ms 前的演练画面。');
}
$('voiceTry').addEventListener('click',trialVoice);
$('said').addEventListener('keydown',e=>{if(e.key==='Enter'&&!e.isComposing){e.preventDefault();trialVoice()}});
$('voiceOn').addEventListener('change',()=>{
 $('voiceBox').hidden=!$('voiceOn').checked;
 voiceMsg($('voiceOn').checked?'模拟整句匹配，连续命中 1 秒内只发一次。':'已关闭口令触发。按键仍可报点。');
});
$('defaults').addEventListener('click',()=>{
 Object.entries({opacity:85,size:25,frame:15,rewind:200,position:'br',duration:3,timeMode:'always',phrases:'红框标记',said:'红框标记'}).forEach(([id,v])=>$(id).value=v);
 $('voiceOn').checked=true;$('voiceBox').hidden=false;voiceAt=-1e5;
 voiceMsg('模拟整句匹配，连续命中 1 秒内只发一次。');
 bindings={...defaults};bindName='';drawKeys();keyInfo();appearance();display();auto();message('已恢复默认设置');
});
matchMedia('(max-width:680px)').addEventListener('change',filmstrip);
setInterval(()=>{if(!document.hidden&&feed.length)paintTime()},250);
