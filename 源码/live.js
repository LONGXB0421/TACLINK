(()=>{
 const app=window.squadUI;
 if(!app.native)return;
 const send=app.send;
 const target=window.placement.state;
 let trial=false,exercise=false,live=false,mic=false,version=0,lastImage=-1,pending=Promise.resolve(),lastOptions='',lastInfo=0;
 let starting=false,voicePending=false,findingMic=false,micIssue='';
 let lastRound=0,preferred='',devices=[],calibrating=false,recommendation=0,confirmErase=false;
 const input=$('micInput'),dialog=$('calibration');
 function voiceOptions(){
   return {deviceKey:preferred,words:$('phrases').value,strictness:+$('speechConfidence').value,
     syncVoice:tmOn.checked,syncWord:tmCmd.value.trim(),onDemand:app.demandOnly(),acceptRefresh:$('tmRespond').checked,
     voiceLead:+$('voiceLead').value,verifySpeaker:$('verifySpeaker').checked,voiceStart:$('voiceStart').checked};
 }
 function listMics(){
   if(mic||calibrating||voicePending)return;
   findingMic=true;micIssue='';update();send('micList');
 }
 function showMics(choices){
   findingMic=false;devices=choices;
   const missing=preferred&&!choices.some(v=>v.key===preferred);
   input.replaceChildren(new Option(missing?'已保存设备未连接':choices.length?'请选择自己的麦克风':'未找到实体麦克风',''));
   for(const [i,m] of choices.entries())input.add(new Option((i+1)+' · '+m.name,m.key));
   if(!missing)input.value=preferred;
   tmMic.replaceChildren(...Array.from(input.options,o=>new Option(o.text,o.value)));tmMic.value=input.value;
   input.title=input.selectedOptions[0]?.text||'';
   micIssue=missing?'已选麦克风未连接。不会改用其他设备。':'';
   update();
 }
 $('micRefresh').onclick=listMics;
 input.onchange=()=>{
   if(preferred!==input.value){$('verifySpeaker').checked=false;$('voiceStart').checked=false}
   tmMic.value=input.value;preferred=input.value;micIssue='';input.title=input.selectedOptions[0]?.text||'';update();
 };
 $('voiceStart').onchange=update;
 $('aimFire').onchange=options;$('imageDetail').onchange=options;
 $('speechConfidence').oninput=()=>txt('speechValue',(+ $('speechConfidence').value/100).toFixed(2));
 function settingsTab(id){
   for(const tab of $('settingsTabs').querySelectorAll('button')){
     const chosen=tab.dataset.settings===id;tab.setAttribute('aria-pressed',String(chosen));$(tab.dataset.settings).hidden=!chosen;
   }
   if(bindName&&id!=='keySettings'){bindName='';drawKeys();keyInfo()}
 }
 for(const tab of $('settingsTabs').querySelectorAll('button'))tab.onclick=()=>settingsTab(tab.dataset.settings);
 $('settingsTabs').hidden=false;settingsTab('triggerSettings');
 const tmDialog=$('tmVoiceDlg'),tmMic=$('tmMic'),tmCmd=$('tmCommand'),tmOn=$('tmVoiceOn');
 let positionOnly=false,positionSummary='',positionNoteTimer=0;
 function syncFeedback(message='',error=false){
    txt('tmValidation',message);$('tmValidation').classList.toggle('error',error);
 }
 function syncSummary(value=''){
    clearTimeout(positionNoteTimer);positionSummary=value;drawSyncVoice();
    if(value)positionNoteTimer=setTimeout(()=>{positionSummary='';drawSyncVoice()},12000);
 }
 function drawSyncVoice(){
    const busy=mic||voicePending||calibrating,selected=!!input.value&&!findingMic;
    const joined=!!app.room(),active=app.teamOpen()&&joined&&!target.general;
    const enabled=tmOn.checked,heard=enabled&&active&&mic&&!calibrating;
    const word=tmCmd.value.trim();
    const issue=!enabled?'已关闭位置口令':!joined?'请先创建或加入房间':!active?'请先开启队友位置':
      !app.room().fixRefresh?'旧版房主只支持本机提前采样':!app.isUploading()?'只接收 · 可请求队友刷新，本机不截图':
      $('tmRespond').checked?(app.demandOnly()?'只按需更新 · 已允许队友请求':'响应队友刷新 · 定时上传继续'):app.demandOnly()?'仅本人口令触发采样':'仅本人可提前刷新 · 定时上传继续';
    txt('tmSpeechTitle',word||'位置口令');
    txt('tmSpeechState',heard?'正在监听':!enabled?'已停用':voicePending?'准备中':'未监听');
    $('tmSync').classList.toggle('listening',heard);$('tmSpeechState').classList.toggle('on',heard);
    txt('tmSpeechNote',positionSummary||(heard?'游戏前台单独说出口令 · '+issue:!active||!enabled?issue:'在语音同步中开麦，或共用报点麦克风'));
    tmCmd.disabled=busy||!enabled;tmOn.disabled=busy;
    tmMic.disabled=busy||findingMic||!devices.length;
    $('tmMicFind').disabled=busy||findingMic;
    $('tmVoiceSave').disabled=voicePending||calibrating;
    $('tmTalk').disabled=voicePending||calibrating||(!mic&&(!active||!enabled||!selected||!word));
    txt('tmTalk',voicePending?'正在准备…':mic?(positionOnly?'关闭位置麦克风':'关闭共用麦克风'):'仅开启位置口令');
    $('tmTalk').classList.toggle('stop',mic);
    txt('tmMicStatus',calibrating?'校准中':voicePending?'正在准备麦克风':mic?positionOnly?'仅监听位置口令':heard?'共用报点麦克风':'语音报点已开':findingMic?'查找中':'麦克风已关闭');
    txt('tmMicFilter',$('verifySpeaker').checked?'声纹过滤':'离线中文');
    visible('tmMicLevel',mic&&!calibrating);
    txt('tmTalkHint',micIssue||(!busy&&!selected?'请选择自己的实体麦克风。':heard?issue+'。关闭麦克风后可修改口令。':issue+'。'));
    $('tmTalkHint').classList.toggle('error',!!micIssue);
 }
 $('tmSyncOpen').onclick=()=>{syncFeedback();drawSyncVoice();tmDialog.showModal()};
 $('tmVoiceClose').onclick=()=>tmDialog.close();
 $('tmMicFind').onclick=listMics;
 tmMic.onchange=()=>{input.value=tmMic.value;input.onchange();syncFeedback()};
 tmCmd.oninput=()=>{syncFeedback();drawSyncVoice()};
 tmOn.onchange=()=>{tmCmd.oninput();app.refreshForm()};
 $('tmTalk').onclick=()=>{
   if($('tmTalk').disabled)return;
   syncFeedback();
   if(mic&&!positionOnly)$('voiceStart').checked=false;
   voicePending=true;micIssue='';update();
   send('speech',{...voiceOptions(),value:!mic,confirmed:!mic,mic:input.value,positionOnly:true});
 };
 $('tmVoiceSave').onclick=()=>{syncFeedback();$('saveSetup').click()};
 function updateVoice(missing){
   drawSyncVoice();
   const busy=mic||voicePending||calibrating,chosen=devices.find(v=>v.key===preferred),set=!!preferred;
   visible('voiceSim',exercise);visible('simTry',exercise);visible('simRewind',exercise);
   visible('aimControl',!exercise);visible('speechCtrl',!exercise);visible('micToggle',live);
   visible('voiceBox',!exercise||$('voiceOn').checked);
   txt('speechLabel',exercise?'模拟':'离线中文');
   txt('micState',calibrating?'校准中':voicePending?'准备中':mic?'正在监听':findingMic?'查找中':set&&!chosen?'未连接':'已关闭');
   $('micState').classList.toggle('on',mic&&!calibrating);
   txt('micToggle',voicePending?'正在准备…':mic?(positionOnly?'关闭位置麦克风':'关闭语音报点'):'开启语音报点');
   $('micToggle').classList.toggle('on',mic);
   $('micToggle').disabled=voicePending||calibrating||missing||(!mic&&(!chosen||findingMic));
   input.disabled=busy||findingMic||!devices.length;
   $('micRefresh').disabled=busy||findingMic;
   $('voiceStart').disabled=!set||calibrating||voicePending;
   $('calibrateOpen').disabled=busy||!chosen||findingMic||live;
   $('calibrateOpen').title=live?'请先停止报点再校准':'校准期间不会截图或发图';
   visible('micMeter',mic&&!calibrating);
   for(const id of ['phrases','speechConfidence','voiceLead'])$(id).disabled=busy;
   $('verifySpeaker').disabled=busy||(!chosen?.profile&&!$('verifySpeaker').checked);
   $('forgetSpeaker').disabled=busy;
   txt('speakerState',chosen?.profile?'此麦克风已登记声纹。':$('verifySpeaker').checked?'未找到声纹。请重新登记或关闭过滤。':'校准时可选登记，仅在本机比对。');
   const auto=$('voiceStart').checked;
   if(!exercise){
     txt('micHint',auto?'保存后，下次点击开始报点或本机试报会用此设备开麦。':'点击保存可记住设备。启动软件和进房都不会开麦。');
     voiceMsg(calibrating?'正在本机校准，报点暂停。':voicePending?'正在加载本机中文模型…':mic?(positionOnly?'仅监听位置口令，未开启语音报点。':app.teamOpen()&&tmOn.checked?'位置口令「'+tmCmd.value.trim()+'」只请求坐标，声音不上传。':'仅监听所选麦克风，声音不上传。'):micIssue||
       (missing&&live?'请先选择报点窗口。':!chosen?'仅使用实体麦克风。未选择时仍可按键报点。':live?'麦克风已关闭。校准前请先停止报点。':'选中自动开启并保存，即可一键开始。'),!!micIssue);
   }
 }
 function meter(id,db){$(id).firstElementChild.style.width=Math.min(100,Math.max(0,(db+62)*1.75))+'%'}
 function lastVoice(m){
   const ok=m.position?m.note:m.hit?'已触发':m.note;
   if(m.position)syncSummary(m.note);
   $('lastVoice').classList.toggle('matched',!!m.hit);
   const score=m.similarity>=-1?' · 声纹 '+Number(m.similarity).toFixed(2):'';
   txt('lastVoice',(m.word?'「'+m.word+'」':'')+ok+' · 人声 '+m.ms+' ms · 峰值 '+m.db+' dBFS'+score);
   visible('lastVoice',true);
 }
 function setLevel(level){$('speechConfidence').value=level;$('speechConfidence').oninput()}
 function calStep(n,note=''){
   [...$('calSteps').children].forEach((el,i)=>el.classList.toggle('complete',i<n));
   const word=$('phrases').value.split(/[,，、;；]/).map(v=>v.trim()).find(Boolean)||'';
   txt('calPrompt',n<3?'请说「'+word+'」':n===3?'请说一句普通队内交流':n===4?'再说一句容易误触的话':'正在对比五段语音…');
   txt('calHint',note||(n<3?'口令 '+(n+1)+' / 3 · 说完停顿，进度亮起后继续。':n<5?'日常对话 '+(n-2)+' / 2 · 不要故意说出口令。':'麦克风已关闭，正在计算合适的门槛。'));
   visible('calMeter',n<5);
 }
 function calIdle(message){
   calibrating=false;voicePending=false;mic=false;recommendation=0;
   visible('calMeter',false);visible('enrollLabel',true);visible('calPrivacy',true);
   txt('calPrompt','准备校准');txt('calHint',message||'先说 3 次第一条口令，再说 2 句普通对话。每句之间请停顿。');
   for(const el of $('calSteps').children)el.classList.remove('complete');
   $('calStart').disabled=false;txt('calStart','开始校准并开麦');txt('calCancel','取消');update();
 }
 $('calibrateOpen').onclick=()=>{
   if(live||!input.value)return;
   txt('calDevice',input.selectedOptions[0].text);$('enroll').checked=false;
   calIdle();dialog.showModal();
 };
 $('calStart').onclick=()=>{
   if(recommendation){setLevel(recommendation);dialog.close();$('saveSetup').click();return}
   if(!input.value||live||calibrating)return;
   calibrating=true;voicePending=true;$('calStart').disabled=true;txt('calStart','校准中…');
   visible('enrollLabel',false);visible('calPrivacy',false);
   txt('calPrompt','准备本机模型…');txt('calHint','看到提示后再说话，校准期间不发图。');
   update();send('speech',{...voiceOptions(),value:true,confirmed:true,mic:input.value,calibrate:true,enroll:$('enroll').checked});
 };
 function cancelCal(){
   if(calibrating){calibrating=false;send('speech',{value:false})}
   dialog.close();update();
 }
 $('calCancel').onclick=$('calClose').onclick=cancelCal;
 dialog.oncancel=e=>{e.preventDefault();cancelCal()};
 $('forgetSpeaker').onclick=()=>{
   if(!confirmErase){
    confirmErase=true;txt('forgetSpeaker','确认清除');
    setTimeout(()=>{confirmErase=false;txt('forgetSpeaker','清除声纹')},3500);return;
   }
   confirmErase=false;txt('forgetSpeaker','清除声纹');send('forgetSpeaker');
 };
 const visible=(id,v)=>$(id).hidden=!v;
 const msg=(info,bad=false)=>{txt('liveResult',info);$('liveResult').classList.toggle('error',bad)};
 function update(){
   const joined=!!app.room(),idle=!live&&!exercise,custom=target.general,missing=custom&&!target.selected;
   visible('matesMemo',!custom);
   txt('detailHint',$('imageDetail').value==='0'?'省流模式固定使用 768 × 432，适合上行带宽较低的网络。':joined&&app.room().detail!==true?'当前房间包含旧版客户端，已自动使用 768 × 432。':'画面足够大时自动高清。每张图最多 60 KB，旧版房间自动兼容。');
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
   txt('liveToggle',!joined?'创建或加入房间':live?'停止报点':'开始报点');
   $('liveToggle').disabled=starting;$('liveToggle').classList.toggle('on',live&&joined);
   const key=nice(bindings.fire),fireTip=($('aimFire').checked?'按住右键再点左键，或':'')+'按 '+key;
   txt('liveExplanation',trial?'切到所选窗口，'+fireTip+' 试拍。按住 '+nice(bindings.peek)+' 放大，按 '+nice(bindings.panel)+' 返回。图片只在本机显示。':live&&missing?'已连接房间。选好窗口后才能截取画面和显示悬浮窗。':custom&&!joined?'本机试报无需进房。与队友联机时请先建房或加入房间。':live?fireTip+' 报点。按住 '+nice(bindings.peek)+' 放大，方向键回看，按 '+nice(bindings.panel)+' 返回设置。':joined?($('voiceStart').checked?'开始报点后自动开启已选麦克风。':'点击开始报点后可收发图片。麦克风保持关闭。'):exercise?'自绘画面只在本机演示，不访问桌面和麦克风。':'进房不会截图。对局报点和队友位置可分别开启。');
   txt('shotTitle',trial?'本机试报':exercise?'报点演练':'小队报点');
   txt('shotMode',live?(missing?'未绑定 · 仅接收':(custom?'指定窗口 · ':'游戏窗口 · ')+(voicePending?'语音准备中':mic?'麦克风已开':$('aimFire').checked?'按键和瞄准开火':'仅按键')):exercise?'离线模拟 · 不截桌面，不开麦':positionOnly&&mic?'截图未启动 · 仅听位置口令':'截图未启动 · 麦克风已关');
   txt('reportMemo',trial?'试报只保留在内存。结束试报、更换目标或进房后清空。':live?'本机内存最多保留 20 张。关闭对局报点或离开房间即清空。':exercise?'演练画面仅在本机暂存 20 张。':'图片仅在本机保留最近 20 张，退出房间清空。');
   updateVoice(missing);
   if(live){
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
     keys:{...bindings},minimap:app.mapMode(),teamNear:app.nearMode(),teamHold:$('tmGesture').value==='hold',aimFire:$('aimFire').checked,detail:$('imageDetail').value==='1',...window.placement.offset()};
   const packed=JSON.stringify(o);
   if(lastOptions!==packed){send('appearance',o);lastOptions=packed}
   app.refreshForm();update();
 }
 let savedNotice=0;
 function saved(text,error=false){
   if(tmDialog.open)syncFeedback(text,error);
   window.savingSettings=false;txt('savedInfo',text);
   $('savedInfo').classList.toggle('error',error);visible('savedInfo',true);clearTimeout(savedNotice);
   savedNotice=setTimeout(()=>visible('savedInfo',false),3500);
 }
 function restore(data){
   if(!data)return;
   for(const name of ['opacity','size','frame','duration'])$(name).value=data[name];
   $('tmGesture').value=data.teamHold?'hold':'toggle';
   window.placement.restore(data);$('position').value=data.corner;$('timeMode').value=data.stamp;
   $('tmDemand').setAttribute('aria-pressed',String(!!data.onDemand));
   tmCmd.value=data.syncWord||'更新位置';tmOn.checked=data.syncVoice!==false;$('tmRespond').checked=data.acceptRefresh!==false;
   $('tmGap').value=data.interval;$('tmKey').value=data.key;$('phrases').value=data.words;
   setLevel(data.strictness??25);preferred=data.deviceKey||'';
   $('voiceStart').checked=!!data.voiceStart;$('verifySpeaker').checked=!!data.verifySpeaker;
   $('voiceLead').value=String(data.voiceLead||0);$('aimFire').checked=data.aimFire!==false;$('imageDetail').value=data.detail===false?'0':'1';
   for(const key of Object.keys(defaults))if(data.keys[key])bindings[key]=data.keys[key];
   app.setMapMode(data.minimap,data.teamNear!==false);appearance();drawKeys();options();
 }
 window.updateLiveOptions=options;
 visible('saveSetup',true);
 $('saveSetup').onclick=()=>{
   const interval=+$('tmGap').value;
   if(!Number.isInteger(interval)||interval<2||interval>120){saved('上传间隔需为 2 到 120 之间的整数秒。',true);return}
   options();window.savingSettings=true;
   send('save',{...JSON.parse(lastOptions),interval,key:+$('tmKey').value,...voiceOptions()});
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
     if(lastImage!==f.id){lastImage=f.id;$('live').getContext('2d').drawImage(f.image,0,0,viewW,viewH)}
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
   live=value;version++;starting=false;
   if(!positionOnly){mic=false;voicePending=false;micIssue='';findingMic=false}
   visible('lastVoice',false);meter('micMeter',-90);
   if(value&&!positionOnly){findingMic=true;voicePending=$('voiceStart').checked}
   for(const canvas of [$('live'),$('shotCanvas')]){
     canvas.width=value?1152:viewW;canvas.height=value?648:viewH;
     canvas.getContext('2d').setTransform(canvas.width/viewW,0,0,canvas.height/viewH,0,0);
   }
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
   if(['older','newer','latest','hide','undo'].includes(action)){
     send('board',action==='hide'?{action,hidden:!hidden}:{action});return action==='undo'
   }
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
   starting=true;options();send('trial',{value:!trial,...voiceOptions()});
 };
 $('liveToggle').onclick=()=>{
   if(!app.room()){app.openRoom();return}
   starting=true;options();send('reports',{value:!live,...voiceOptions()});
 };
 $('micToggle').onclick=()=>{
   if(!live||voicePending||calibrating||!mic&&!input.value)return;
   if(mic&&!positionOnly)$('voiceStart').checked=false;
   voicePending=true;update();
   send('speech',{...voiceOptions(),value:!mic,confirmed:!mic,mic:input.value});
 };
 $('defaults').addEventListener('click',e=>{
   if($('tmBound').checked&&Object.values(defaults).includes('F'+$('tmKey').value)){
     e.stopImmediatePropagation();keyInfo('请先停止使用与默认按键冲突的定位键。',true);return;
   }
   if(mic||voicePending)send('speech',{value:false});
 },true);
 $('defaults').addEventListener('click',()=>{
    tmOn.checked=true;tmCmd.value='更新位置';tmMic.value='';
    if(!app.isUploading()){$('tmDemand').setAttribute('aria-pressed','false');$('tmRespond').checked=true;$('tmBound').checked=false}
    preferred='';input.value='';micIssue='';$('voiceStart').checked=false;$('verifySpeaker').checked=false;
    $('voiceLead').value='0';$('aimFire').checked=true;$('imageDetail').value='1';setLevel(25);options();
 });
 async function decodePhoto(jpeg){
   const image=new Image();image.src='data:image/jpeg;base64,'+jpeg;
   await image.decode();
   if(!(image.width===768&&image.height===432||image.width===1152&&image.height===648))throw new Error('图片尺寸异常');
   return image;
 }
 function accept(m){
   const currentVersion=version,received=performance.now();
   pending=pending.then(async()=>{
     if(!live||currentVersion!==version)return;
     if(m.kind==='boardSelection'){
       const target=feed.find(f=>f.report?.slot===m.slot&&f.report.id===m.id);
       if(!target||chosen===target.id&&paused===m.pinned&&hidden===m.hidden)return;
       chosen=target.id;paused=!!m.pinned;hidden=!!m.hidden;
       unseen=m.unseen?Math.max(0,index()):0;
       showFull(false);display();auto();return;
     }
     if(m.kind==='gallery'){
       const restored=await Promise.all(m.items.map(async p=>{
         const prior=feed.find(f=>f.report?.slot===p.slot&&f.report.id===p.id);
         if(prior&&!p.jpeg)return {...prior,status:p.status,stamp:received-p.age};
         if(!p.jpeg)return null;
         const image=await decodePhoto(p.jpeg);
         return {user:p.user,self:p.self,type:p.voice?'口令':'按键',stamp:received-p.age,id:++uid,image,
           status:p.status,report:{slot:p.slot,id:p.id}};
       }));
       if(!live||currentVersion!==version)return;
       feed=restored.filter(Boolean);
       chosen=restored[m.selection]?.id??feed[0]?.id??null;
       paused=!!m.pinned&&index()>0;unseen=m.unseen?Math.max(0,index()):0;
       hidden=feed.length===0;showFull(false);display();auto();return;
     }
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
     const decoded=await decodePhoto(m.jpeg);
     if(!live||currentVersion!==version)return;
     addFrame({user:m.user,self:!!m.self,type:m.voice?'口令':'按键',at:received-m.age,report:{...m,decoded}});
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
    case 'bootstrap':restore(m.preferences);listMics();update();break;
    case 'saved':saved($('voiceStart').checked?'已保存。下次开始报点时自动开启所选麦克风。':'已保存。开始报点时麦克风保持关闭。');keyInfo('已保存到本机。');break;
    case 'boardSelection':case 'gallery':case 'picture':case 'retract':case 'pictureStatus':case 'previewDone':accept(m);break;
    case 'micList':showMics(m.choices||[]);break;
    case 'micStarting':positionOnly=!!m.positionOnly;voicePending=true;micIssue='';update();break;
    case 'micLost':
      mic=false;positionOnly=false;voicePending=false;findingMic=false;micIssue=m.message;
      if(dialog.open)calIdle(m.message);
      update();msg(m.message,true);break;
    case 'microphone':{
      mic=!!m.value;positionOnly=mic&&!!m.positionOnly;voicePending=false;findingMic=false;micIssue='';
      if(mic&&m.calibrate){calibrating=true;calStep(0)}
      else if(mic){if(!positionOnly)$('voiceStart').checked=true;preferred=m.key||preferred}
      else if(!dialog.open)calibrating=false;
      update();break;
    }
    case 'micLevel':if(tmDialog.open)meter('tmMicLevel',m.db);meter(calibrating?'calMeter':'micMeter',m.db);break;
    case 'fixReceipt':
      if(app.teamOpen()&&app.room()?.epoch===m.epoch&&app.room()?.map===m.map)
         syncSummary((m.merged?'小队 5 秒内的请求已合并':m.count?'已向 '+m.count+' 名队友请求刷新':'本轮没有队友开启响应')+' · 以各自秒数为准');
      break;
    case 'timer':drawSyncVoice();break;
    case 'voiceResult':lastVoice(m);break;
    case 'voiceStep':if(dialog.open)calStep(m.step,m.note);break;
    case 'voiceCalibrated':
      calibrating=false;voicePending=false;mic=false;recommendation=m.level;
      if(m.profile){for(const dev of devices)dev.profile=dev.key===m.key;$('verifySpeaker').checked=true}
      if(dialog.open){
        txt('calPrompt',m.level?'推荐门槛 '+(m.level/100).toFixed(2):'建议更换口令');
        txt('calHint',m.note);txt('calCancel','关闭');txt('calStart',m.level?'应用并保存':'重新校准');
        $('calStart').disabled=false;visible('calMeter',false);visible('enrollLabel',!m.level);
      }
      update();break;
    case 'profileForgotten':$('verifySpeaker').checked=false;$('voiceStart').checked=false;saved('本机声纹已清除。请重新确认自动开麦偏好。');update();break;
    case 'liveInfo':msg(m.message,m.bad);break;
    case 'showPanel':if(playing())switchPanel(false);break;
    case 'error':
     if(window.savingSettings){saved(m.message,true);break}
     if(dialog.open&&calibrating){calIdle(m.message);break}
     if(voicePending){micIssue=m.message;if(!mic)positionOnly=false}
     if(tmDialog.open)syncFeedback(m.message,true);
     if(voicePending||starting||live){starting=false;findingMic=false;voicePending=false;update();msg(m.message,true)}
     break;
    case 'disconnected':if(tmDialog.open)tmDialog.close();syncSummary();enable(false);update();if(m.reason)msg(m.reason,true);break;
    case 'connected':if(exercise)practice(false);update();break;
    case 'roster':case 'enabled':if(!app.teamOpen()||m.kind==='roster'&&lastRound!==m.epoch)syncSummary();if(m.kind==='roster')lastRound=m.epoch;update();break;
   }
 });
 visible('liveControls',true);options();setInterval(()=>{if(live&&!document.hidden&&performance.now()-lastInfo>=500){lastInfo=performance.now();photo()}},500);
})();
