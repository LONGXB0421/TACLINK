(()=>{
 const app=window.squadUI;
 if(!app.native)return;
 const send=app.send;
 const target=window.placement.state;
 let trial=false,exercise=false,live=false,mic=false,version=0,lastImage=-1,pending=Promise.resolve(),lastOptions='',lastInfo=0;
 let starting=false,voicePending=false,findingMic=false,micIssue='';
 function listMics(){
   if(!live||mic||findingMic||voicePending)return;
   findingMic=true;micIssue='';$('micInput').replaceChildren(new Option('正在查找本机麦克风…',''));
   update();send('micList');
 }
 function showMics(choices){
   findingMic=false;const select=$('micInput');
   select.replaceChildren(new Option(choices.length?'请选择自己的麦克风':'未找到实体麦克风',''));
   for(const [i,m] of choices.entries())select.add(new Option((i+1)+' · '+m.name,m.key));
   if(!choices.length&&!micIssue)micIssue='未找到可用的实体麦克风，请连接后刷新。系统混音和虚拟输入已排除。';
   update();
 }
 $('micRefresh').onclick=listMics;
 $('micInput').onchange=()=>{micIssue='';$('micInput').title=$('micInput').selectedOptions[0]?.text||'';update()};
 const visible=(id,v)=>$(id).hidden=!v;
 const msg=(info,bad=false)=>{txt('liveResult',info);$('liveResult').classList.toggle('error',bad)};
 function update(){
   const joined=!!app.room(),idle=!live&&!exercise,custom=target.general,missing=custom&&!target.selected;
   visible('matesMemo',!custom);
   document.body.classList.toggle('standby',idle);
   visible('emptyReport',idle);visible('practice',!joined&&!custom);visible('backToGame',!idle||joined&&app.teamOpen()||app.renderMini().players.length>0);
   visible('localTrial',custom&&!joined);
   txt('localTrial',trial?'结束试报':'本机试报');
   $('localTrial').disabled=starting||missing;$('localTrial').classList.toggle('on',trial);
   txt('practice',exercise?'退出演练':'本机演练');
   txt('waitingTitle',missing?'先选择一个窗口':custom&&!joined?'可以开始本机试报':joined?'已进房，尚未开启报点':'还没有报点');
   txt('waitingHint',missing?'点击上方「选择窗口」，不需要启动塔科夫':custom&&!joined?'点击「本机试报」后切换到目标窗口，按 '+nice(bindings.fire)+' 试拍。不会联网。':joined?'报点区只显示开启后收到的图片':'可以先练习报点，演练使用自绘场景');
   if(idle)txt('feedback','暂无报点');

   txt('liveHeading',trial?'本机试报已开启':live&&missing?'仅接收队友报点':live?'对局报点已开启':joined?'对局报点未开启':exercise?'本机演练':'截图报点');
   txt('liveToggle',!joined?'创建或加入房间':live?'关闭对局报点':'开启对局报点');
   $('liveToggle').disabled=starting;$('liveToggle').classList.toggle('on',live);
   const key=nice(bindings.fire);
   txt('liveExplanation',trial?'切到所选窗口按 '+key+' 试拍，按住 '+nice(bindings.peek)+' 放大，按 '+nice(bindings.panel)+' 返回。图片只在本机显示。':live&&missing?'已连接房间。选好窗口后才能截取画面和显示悬浮窗。':custom&&!joined?'本机试报无需进房。与队友联机时请先建房或加入房间。':live?'按 '+key+' 报点，自己也会立即看到红框图。按住 '+nice(bindings.peek)+' 放大，方向键回看，按 '+nice(bindings.panel)+' 返回设置。':joined?'已加入房间。启用后可收发报点，只有按键或口令命中时才会取图。':exercise?'自绘画面只在本机演示，不访问桌面和麦克风。':'进房不会截图。对局报点和队友位置可分别开启。');
   txt('shotTitle',trial?'本机试报':exercise?'报点演练':'小队报点');
   txt('shotMode',live?(missing?'未绑定 · 仅接收':(custom?'指定窗口 · ':'游戏窗口 · ')+(mic?'麦克风已开':'仅按键')):exercise?'离线模拟 · 不截桌面，不开麦':'截图未启动 · 麦克风已关');
   txt('reportMemo',trial?'试报只保留在内存。结束试报、更换目标或进房后清空。':live?'本机内存最多保留 20 张。关闭对局报点或离开房间即清空。':exercise?'演练画面仅在本机暂存 20 张。':'图片仅在本机保留最近 20 张，退出房间清空。');
   txt('speechLabel',live?mic?'麦克风已开':'本地识别':exercise?'模拟':'未开启');
   visible('voiceSim',exercise);visible('simTry',exercise);visible('simRewind',exercise);visible('speechCtrl',live);
   visible('voiceBox',live||(exercise&&$('voiceOn').checked));
   if(idle)voiceMsg('开启对局报点后，可以单独开启麦克风。');
   txt('micToggle',voicePending?'正在切换麦克风…':mic?'停止麦克风和口令报点':'开启麦克风和口令报点');
   $('micToggle').classList.toggle('on',mic);$('micToggle').disabled=voicePending||missing||(!mic&&(!$('micInput').value||findingMic));
   $('micInput').disabled=mic||voicePending||findingMic||$('micInput').options.length<2;
   $('micRefresh').disabled=mic||voicePending||findingMic;
   $('phrases').disabled=mic;$('speechConfidence').disabled=mic;
   if(live){
     voiceMsg(missing?'请先选择报点窗口。':mic?'仅监听所选麦克风。目标窗口在前台时响应，1 秒内防连发。':micIssue||'麦克风已关闭。选定设备并手动开启后才会识别。',!!micIssue&&!missing);
     $('fire').title='切回目标窗口再按 '+key+'。不会截取桌面。';
     $('fire').firstChild.nextSibling.textContent=custom?'窗口内报点 ':'游戏内报点 ';
   }else{
     $('fire').title='截取本机模拟画面';
     $('fire').firstChild.nextSibling.textContent='截图报点 ';
   }
   const returnLabel=live||app.teamOpen()&&joined?'收起窗口 ':'纯净预览 ';
   $('backToGame').firstChild.textContent=returnLabel;
   txt('panelKey',nice(bindings.panel));
 }
 function options(){
   const o={opacity:+$('opacity').value,size:+$('size').value,frame:+$('frame').value,
     duration:+$('duration').value,corner:$('position').value,stamp:$('timeMode').value,
     keys:{...bindings},minimap:app.mapMode(),...window.placement.offset()};
   const packed=JSON.stringify(o);
   if(lastOptions!==packed){send('appearance',o);lastOptions=packed}
   app.refreshForm();update();
 }
 let savedNotice=0;
 function saved(text,error=false){
   window.savingSettings=false;txt('savedInfo',text);
   $('savedInfo').classList.toggle('error',error);visible('savedInfo',true);clearTimeout(savedNotice);
   savedNotice=setTimeout(()=>visible('savedInfo',false),3500);
 }
 function restore(data){
   if(!data)return;
   for(const name of ['opacity','size','frame','duration'])$(name).value=data[name];
   window.placement.restore(data);$('position').value=data.corner;$('timeMode').value=data.stamp;
   $('tmGap').value=data.interval;$('tmKey').value=data.key;$('phrases').value=data.words;
   $('speechConfidence').value=data.threshold;txt('speechValue',data.threshold+'%');
   for(const key of Object.keys(defaults))if(data.keys[key])bindings[key]=data.keys[key];
   app.setMapMode(data.minimap);appearance();drawKeys();options();
 }
 window.updateLiveOptions=options;
 visible('saveSetup',true);
 $('saveSetup').onclick=()=>{
   const interval=+$('tmGap').value;
   if(!Number.isInteger(interval)||interval<2||interval>120){saved('上传间隔需为 2 到 120 之间的整数秒。',true);return}
   options();window.savingSettings=true;
   send('save',{...JSON.parse(lastOptions),interval,key:+$('tmKey').value,words:$('phrases').value,threshold:+$('speechConfidence').value});
 };
 $('duration').addEventListener('change',options);
 function background(){
   const g=$('live').getContext('2d');
   g.fillStyle='#101916';g.fillRect(0,0,viewW,viewH);
   for(let x=0;x<viewW;x+=40){g.fillStyle='#1c2a25';g.fillRect(x,0,1,viewH)}
   for(let y=0;y<viewH;y+=40)g.fillRect(0,y,viewW,1);
   g.textAlign='center';g.fillStyle='#edf4ee';g.font='600 21px "Microsoft YaHei UI",sans-serif';
   g.fillText(trial?'本机试报 · 画面只在本机显示':'等待小队报点',viewW/2,viewH/2-11);
   g.fillStyle='#a7bdb3';g.font='15px "Microsoft YaHei UI",sans-serif';
   g.fillText(target.general&&!target.selected?'当前只接收报点，请选择目标窗口':(target.general?'切到所选窗口，按 ':'切回塔科夫，按 ')+nice(bindings.fire)+(trial?' 试拍':' 发送画面'),viewW/2,viewH/2+22);
 }
 function photo(){
   if(!live){visible('mainShot',false);return}
   const f=current();
   if(f&&!hidden){
     if(lastImage!==f.id){lastImage=f.id;$('live').getContext('2d').drawImage(f.image,0,0)}
     visible('mainShot',true);
     const old=performance.now()-f.stamp>=8000;
     $('mainShot').classList.toggle('old',old||paused);
     visible('mainCaption',$('timeMode').value==='always'||$('timeMode').value==='peek'&&zoomed);
     txt('mainCaption',(paused?'回看 · ':old?'旧图 · ':'')+frameAuthor(f)+'  '+ago(f.stamp));
   }else{
     visible('mainShot',false);if(lastImage!==0){background();lastImage=0}
   }
 }
 window.realShotUI=photo;
 function enable(value){
   if(live===value){starting=false;update();return}
   live=value;version++;starting=false;mic=false;voicePending=false;micIssue='';findingMic=false;
   $('micInput').replaceChildren(new Option('请选择本机麦克风',''));$('micInput').title='';
   if(value)listMics();
   document.body.classList.toggle('inMatch',value);
   clearRoom();lastImage=-1;msg('');photo();
   if(!value){
     $('live').getContext('2d').clearRect(0,0,viewW,viewH);$('shotCanvas').getContext('2d').clearRect(0,0,viewW,viewH);
     voiceMsg('已回到本机演练，麦克风关闭。');
   }
   update();display();
 }
 window.realShotAction=action=>{
   if(!live){
     if(exercise)return false;
     if(action==='panel'&&app.room()&&app.teamOpen())send('minimize');
     return true;
   }
   if(action==='panel'){send('minimize');return true}
   if(action==='incoming'||action==='speak'){msg('演练快捷键在对局模式下停用。');return true}
   if(action==='fire'){msg((target.general?'请切到已选窗口，再按 ':'请切回塔科夫，再按 ' )+nice(bindings.fire)+' 报点。当前没有截图。');return true}
   if(['older','newer','latest','hide','undo'].includes(action)){send('board',{action});return action==='undo'}
   return false;
 };
 $('backToGame').addEventListener('click',e=>{
   if(live||app.teamOpen()&&app.room()){
     e.stopImmediatePropagation();send('minimize');
   }
 },true);
 function practice(value){
   if(value&&app.room())return;
   exercise=value;clearRoom();msg('');
   if(value){loadExercise();voiceMsg('模拟口令匹配，不会开麦。')}
   else{$('live').getContext('2d').clearRect(0,0,viewW,viewH);$('shotCanvas').getContext('2d').clearRect(0,0,viewW,viewH);if(playing())switchPanel(false)}
   update();
 }
 $('practice').onclick=()=>practice(!exercise);
 $('localTrial').onclick=()=>{
   if(!target.general||!target.selected||app.room()||starting)return;
   starting=true;options();send('trial',{value:!trial});
 };
 $('liveToggle').onclick=()=>{
   if(!app.room()){app.openRoom();return}
   starting=true;options();send('reports',{value:!live});
 };
 $('micToggle').onclick=()=>{
   if(!live||voicePending||!mic&&!$('micInput').value)return;
   voicePending=true;update();
   send('speech',{value:!mic,confirmed:!mic,mic:$('micInput').value,words:$('phrases').value,threshold:+$('speechConfidence').value});
 };
 $('speechConfidence').oninput=()=>txt('speechValue',$('speechConfidence').value+'%');
 $('defaults').addEventListener('click',e=>{
   if($('tmBound').checked&&Object.values(defaults).includes('F'+$('tmKey').value)){
     e.stopImmediatePropagation();keyInfo('请先停止使用与默认按键冲突的定位键。',true);return;
   }
   if(mic)send('speech',{value:false});
 },true);
 $('defaults').addEventListener('click',()=>{if(live){$('speechConfidence').value='75';txt('speechValue','75%');options()}});
 function accept(m){
   const currentVersion=version;
   pending=pending.then(async()=>{
     if(!live||currentVersion!==version)return;
     if(m.kind==='previewDone'){
       if(unseen&&!paused&&current()?.self&&!hidden)openAt(0);
       return;
     }
     if(m.kind==='pictureStatus'){
       const own=feed.find(f=>f.self&&f.report?.slot===m.slot&&f.report.id===m.id);
       if(!own)return;
       own.status=m.status;
       const tag=$('history').querySelector('[data-frame-author="'+own.id+'"]');
       if(tag)tag.textContent=frameAuthor(own);
       if(own===current()){paintTime();photo()}
       return;
     }
     if(m.kind==='retract'){
       const n=feed.findIndex(f=>f.report?.slot===m.slot&&f.report?.id===m.id);
       if(n===-1)return;
       const old=feed[n].id;feed.splice(n,1);
       if(old===chosen){chosen=feed[0]?.id??null;unseen=0;paused=false;showFull(false)}
       if(index()===0){paused=false;unseen=0}
       display();auto();return;
     }
     if(feed.some(f=>f.report?.slot===m.slot&&f.report.id===m.id))return;
     const decoded=new Image();decoded.src='data:image/jpeg;base64,'+m.jpeg;
     await decoded.decode();
     if(!live||currentVersion!==version||decoded.width!==768||decoded.height!==432)return;
     addFrame({user:m.user,self:!!m.self,type:m.voice?'口令':'按键',at:performance.now()-m.age,report:{...m,decoded}});
   }).catch(()=>msg('有一张图片无法显示。',true));
 }
 let handout=null;
 visible('showGuide',true);
 $('showGuide').onclick=()=>{if(handout)guidePage(false);else send('guide')};
 $('guideClose').onclick=()=>$('guide').close();
 $('guideHelp').onclick=()=>guidePage(false);$('guideLicenses').onclick=()=>guidePage(true);
 function guidePage(license){
   const area=$('guideText');area.replaceChildren();
   $('guideHelp').setAttribute('aria-pressed',String(!license));$('guideLicenses').setAttribute('aria-pressed',String(license));
   if(license)area.textContent=handout.licenses;
   else for(let line of handout.usage.split(/\r?\n/)){
     if(!line||/^\|\s*:?-/.test(line))continue;
     const heading=/^#+ /.test(line);
     const block=document.createElement(heading?'h3':'p');
     line=line.replace(/^#+ /,'').replace(/\*\*/g,'').replace(/\[(.+?)\]\([^)]+\)/g,'$1');
     if(line[0]==='|'){
        const parts=line.split('|').slice(1,-1);
        block.className='guide-row';
        parts.forEach((v,i)=>{const part=document.createElement(i?'span':'strong');part.textContent=v.trim();block.append(part)});
     }else block.textContent=line;
     area.append(block);
   }
   if(!$('guide').open)$('guide').showModal();
   area.scrollTop=0;
 }
 window.addEventListener('squad-event',e=>{
   const m=e.detail;
   switch(m.kind){
    case 'guide':handout=m;guidePage(false);break;
    case 'reports':trial=!!m.trial;enable(!!m.value);break;
    case 'target':
      if(m.general&&exercise)practice(false);
      if(!m.resizeOnly){
        if(!m.reason)msg('');
        if(live&&(!current()||hidden)){lastImage=-1;photo()}
      }
      update();break;
    case 'bootstrap':restore(m.preferences);update();break;
    case 'saved':saved('已保存本机设置。下次打开不会自动截图、开麦或上传。');keyInfo('已保存到本机。');break;
    case 'picture':case 'retract':case 'pictureStatus':case 'previewDone':accept(m);break;
    case 'micList':if(live)showMics(m.choices||[]);break;
    case 'micLost':mic=false;voicePending=false;micIssue=m.message;showMics([]);msg(m.message,true);break;
    case 'microphone':mic=!!m.value;voicePending=false;micIssue='';update();break;
    case 'liveInfo':msg(m.message,m.bad);break;
    case 'showPanel':if(playing())switchPanel(false);break;
    case 'error':
     if(window.savingSettings){saved(m.message,true);break}
     if(voicePending)micIssue=m.message;
     if(voicePending||starting||live){starting=false;voicePending=false;update();msg(m.message,true)}
     break;
    case 'disconnected':enable(false);update();if(m.reason)msg(m.reason,true);break;
    case 'connected':if(exercise)practice(false);update();break;
    case 'roster':case 'enabled':update();break;
   }
 });
 visible('liveControls',true);options();setInterval(()=>{if(live&&performance.now()-lastInfo>=500){lastInfo=performance.now();photo()}},500);
})();
