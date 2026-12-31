(()=>{
 const app=window.squadUI;
 const pick=$('sourceDialog'),place=$('placeDialog');
 // Both main panes can open this editor, including while reportRoot is hidden.
 document.body.append(place);
 const state={general:false,selected:false,title:'',app:'',width:0,height:0,reason:''};
 let list=[],chosen='',querying=false;
 const command=(command,data={})=>app.send('source',{command,...data});
 const visible=(id,v)=>$(id).hidden=!v;
 function pickMsg(value,bad=false){txt('pickStatus',value);$('pickStatus').classList.toggle('error',bad)}
 function renderList(){
   const key=$('pickQuery').value.toLocaleLowerCase().trim();
   const views=list.filter(w=>(w.title+' '+w.app).toLocaleLowerCase().includes(key));
   if(!views.some(w=>w.token===chosen))chosen='';
   $('pickList').replaceChildren();
   for(const w of views){
     const btn=document.createElement('button');btn.type='button';btn.dataset.windowToken=w.token;
     const icon=document.createElement('span');icon.className='pick-icon';
     icon.innerHTML='<svg viewBox="0 0 24 24" aria-hidden="true"><rect x="2" y="4" width="20" height="16" rx="2"/><path d="M2 9h20M6 6.5h2"/></svg>';
     const lab=document.createElement('span'),caption=document.createElement('b'),appName=document.createElement('small'),mark=document.createElement('span');
     lab.className='pick-label';caption.textContent=w.title;appName.textContent=w.app+(w.current?' · 当前绑定':'')+(w.minimized?' · 已最小化，恢复后可报点':'');
     lab.append(caption,appName);mark.className='tick';mark.textContent=w.token===chosen?'✓':'';
     btn.setAttribute('aria-pressed',String(w.token===chosen));btn.append(icon,lab,mark);
     btn.onclick=()=>{
       chosen=w.token;
       for(const el of $('pickList').children){
          const active=el.dataset.windowToken===chosen;
          el.setAttribute('aria-pressed',String(active));el.querySelector('.tick').textContent=active?'✓':'';
       }
       $('pickConfirm').disabled=false;pickMsg('已选中 '+w.app+'，点击「使用所选窗口」确认。');
     };
     btn.ondblclick=()=>{if(chosen===w.token)$('pickConfirm').click()};
     $('pickList').append(btn);
   }
   $('pickConfirm').disabled=!chosen||querying;
   pickMsg(querying?'正在列出可选窗口…':views.length?'共 '+views.length+' 个窗口。只读取应用名和标题。':list.length?'没有匹配的窗口。':'未找到可用窗口，请打开或恢复目标窗口后刷新。');
 }
 function refreshList(){list=[];chosen='';querying=true;renderList();command('list')}
 $('useEft').onclick=()=>{if(state.general)command('mode',{general:false})};
 $('useWindow').onclick=()=>{if(!state.general)command('mode',{general:true})};
 $('freeSource').onclick=()=>command('clear');
 $('pickSource').onclick=()=>{
    if(!state.general||pick.open)return;
    $('pickQuery').value='';pick.showModal();refreshList();$('pickQuery').focus();
 };
 $('pickClose').onclick=$('pickCancel').onclick=()=>pick.close();
 pick.onclose=()=>{list=[];chosen='';$('pickList').replaceChildren();$('pickQuery').value='';pickMsg('');command('discard')};
 $('pickRefresh').onclick=refreshList;$('pickQuery').oninput=renderList;
 $('pickConfirm').onclick=()=>{
   if(!chosen||querying)return;
   $('pickConfirm').disabled=true;
   command('select',{token:chosen});
 };
 function updateSource(m){
   const changed=state.general!==m.general||state.selected!==m.selected||state.title!==m.title;
   Object.assign(state,m);
   if(pick.open&&m.selected&&!m.resizeOnly)pick.close();
   $('useEft').setAttribute('aria-pressed',String(!state.general));$('useWindow').setAttribute('aria-pressed',String(state.general));
   visible('sourceButtons',state.general);visible('freeSource',state.selected);visible('sourceBadge',state.general);
   $('teamTab').disabled=state.general;
   $('teamTab').title=state.general?'队友位置仅在塔科夫模式下可用':'';
   txt('teamTag',state.general?'停用':app.teamOpen()?'开':'关');
   txt('sourceTitle',!state.general?'自动识别塔科夫':state.selected?state.title:'请选择一个应用窗口');
   $('sourceTitle').title=state.selected?'绑定时的标题，用于识别窗口。切换标签页后请确认当前画面。':'';
   txt('sourceBadge',state.selected?state.app:'未绑定');
   txt('pickSource',state.selected?'更换窗口':'选择窗口');
   const hint=!state.general?'只在塔科夫位于前台时响应。切换到通用窗口会停止定位和麦克风。':state.selected?'仅此窗口在前台时响应。同一浏览器窗口切换标签页会改变取图内容。':'可选择浏览器、游戏或其他应用。通用窗口不启用队友定位。';
   txt('sourceHint',m.reason||hint);
   if(state.general&&changed&&app.teamOpen())app.send('enable',{value:false});
   if(place.open)layout();
 }
 let offset={x:9800,y:9750},draft={...offset},chosenPreset='',grab=null,model={},surface={};
 let appliedCorner=$('position').value,expanded=false,teamEdit=false;
 let team={teamX:150,teamY:200,teamCorner:'auto',teamSize:24,teamOpacity:85};
 const reportHelp=$('placeHelp').textContent;
 const autoTeamCorner=()=>($('position').value==='free'?offset.x<5000:$('position').value.endsWith('l'))?'tr':'tl';
 function teamDims(w,h,size,count){
    const bw=Math.min(w-12,Math.max(272,Math.floor(w*size/100)),Math.max(272,Math.floor(h*1.3)));
    const row=clamp(Math.floor(bw/16),23,38);
    const bh=Math.min(h-12,app.mapMode()&&count?Math.max(192,Math.floor(bw*9/16)):Math.max(1,count)*row+8);
    return {w,h,bw,bh,row,dx:w-bw,dy:h-bh};
 }
 function positionQuick(count){
    const q=$('tmQuick'),w=innerWidth,h=innerHeight;
    const dims=teamDims(w,h,team.teamSize,count);
    q.style.width=dims.bw+'px';
    $('tmSmall').style.height=dims.bh+'px';
    q.style.opacity=team.teamOpacity/100;
    const box={w,dx:w-q.offsetWidth,dy:h-q.offsetHeight};
    const pos=team.teamCorner==='free'?{x:team.teamX,y:team.teamY}:anchor(team.teamCorner,box);
    q.style.left=box.dx*pos.x/10000+'px';q.style.top=box.dy*pos.y/10000+'px';
 }
 const ratio=n=>Math.round(clamp(n,0,10000));
 const percent=n=>+(n/100).toFixed(2);
 const cssPercent=n=>percent(n)+'%';
 function syncPlacement(){
   appliedCorner=$('position').value;
   const popup=$('popup');
   popup.style.setProperty('--freeX',cssPercent(offset.x));popup.style.setProperty('--freeY',cssPercent(offset.y));
   txt('offsetSummary',$('position').value==='free'?cssPercent(offset.x)+' / '+cssPercent(offset.y):'');
 }
 function applyPosition(x,y){
   offset={x:ratio(x),y:ratio(y)};
   syncPlacement();
 }
 function dims(report=false){
   const w=state.width||1920,h=state.height||1080;
   if(teamEdit&&!report)return teamDims(w,h,+$('placeTeamSize').value,3);
   const bw=Math.max(1,Math.min(Math.floor(w*(expanded?58:+$('size').value)/100),Math.floor(h*1.3))),bh=Math.max(1,Math.floor(bw*9/16));
   return {w,h,bw,bh,dx:w-bw,dy:h-bh};
 }
 function preset(name){
   if(name==='center')return {x:5000,y:5000};
   if(name==='free')return teamEdit?{x:team.teamX,y:team.teamY}:{...offset};
   return anchor(name,dims());
 }
 function anchor(name,c){
   if(name==='auto')name=autoTeamCorner();
   const pad=Math.max(6,Math.floor(c.w/90)),px=Math.min(pad,Math.floor(c.dx/2)),py=Math.min(pad,Math.floor(c.dy/2));
   return {x:ratio((name.endsWith('r')?c.dx-px:px)*10000/Math.max(1,c.dx)),y:ratio((name.startsWith('b')?c.dy-py:py)*10000/Math.max(1,c.dy))};
 }
 function preview(){
   const tile=$('placeTile');
   tile.style.left=surface.dx*draft.x/10000+'px';tile.style.top=surface.dy*draft.y/10000+'px';
   txt('placePixels','左 '+Math.round(model.dx*draft.x/10000)+' px · 上 '+Math.round(model.dy*draft.y/10000)+' px');
   if(teamEdit){
     const ghost=$('placeReportGhost'),a=tile.getBoundingClientRect(),b=ghost.getBoundingClientRect();
     const overlap=a.right>b.left&&a.left<b.right&&a.top<b.bottom&&a.bottom>b.top;
     ghost.classList.toggle('conflict',overlap);
     txt('placeHelp',overlap?'两窗重叠时，队友位置会临时让开报点图。空间不足时等报点图收起再恢复。':'三人示意。地图尺寸固定，列表高度随人数变化。虚线框为报点图，两窗分别保存位置。');
   }
   for(const b of document.querySelectorAll('[data-preset]'))b.setAttribute('aria-pressed',String(chosenPreset===b.dataset.preset));
 }
 function updateValues(exclude=''){
   for(const id of ['X','Y']){
     const n=draft[id.toLowerCase()];
     if(exclude!=='offset'+id)$('offset'+id).value=percent(n);
     $('slide'+id).value=n;
   }
   preview();
 }
 function layout(){
    if(!place.open)return;
    model=dims();
    if(chosenPreset&&chosenPreset!=='free')draft=preset(chosenPreset);
    $('placeZoom').setAttribute('aria-pressed',String(expanded));
    txt('placeZoom',expanded?'还原预览':'放大预览');
    $('placeTile').querySelector('.place-stamp').hidden=$('timeMode').value==='off'||($('timeMode').value==='peek'&&!expanded);
    const area=$('placeArea'),tile=$('placeTile');
    const maxWidth=$('placeViewport').clientWidth;
    const maxHeight=Math.max(110,Math.min(455,innerHeight-(teamEdit?390:345),innerHeight*.51));
    const scale=Math.min(maxWidth/model.w,maxHeight/model.h);
    const w=model.w*scale,h=model.h*scale,bw=model.bw*scale,bh=model.bh*scale;
    area.style.width=w+'px';area.style.height=h+'px';tile.style.width=bw+'px';tile.style.height=bh+'px';
    tile.classList.toggle('tiny',bw<90||bh<54);
    surface={w,h,bw,bh,dx:w-bw,dy:h-bh};
    if(teamEdit){
      const d=dims(true),ghost=$('placeReportGhost');
      const at=$('position').value==='free'?offset:anchor($('position').value,d);
      Object.assign(ghost.style,{width:d.bw*scale+'px',height:d.bh*scale+'px',left:d.dx*scale*at.x/10000+'px',top:d.dy*scale*at.y/10000+'px'});
      txt('placeTeamSizeVal',$('placeTeamSize').value+'%');
      txt('placeTeamOpacityVal',$('placeTeamOpacity').value+'%');
      $('placePicture').style.opacity=+$('placeTeamOpacity').value/100;
      TacticalMap.sample($('placePicture'),model.bw,model.bh,model.row,app.mapMode());
    }
    txt('placeShape',(state.width?state.general?'所选窗口 ':'游戏窗口 ':'示例 ')+model.w+' × '+model.h);
    updateValues();
 }
 function openPlacement(free=false,forTeam=false){
   teamEdit=forTeam;
   expanded=false;chosenPreset=teamEdit?team.teamCorner:free===true?'free':$('position').value;
   $('placeTeamSize').value=team.teamSize;$('placeTeamOpacity').value=team.teamOpacity;
   draft=preset(chosenPreset);grab=null;
   txt('placeTitle',teamEdit?'调整队友位置浮窗':'调整报点小窗位置');
   txt('placeHelp',reportHelp);
   visible('placeTeamStyle',teamEdit);visible('placeReportGhost',teamEdit);visible('placeAuto',teamEdit);
   visible('placeZoom',!teamEdit);
   $('placeTile').classList.toggle('team',teamEdit);
   const cv=$('placePicture');cv.style.opacity='1';
   if(!teamEdit){
     cv.width=480;cv.height=270;
     cv.getContext('2d').drawImage(source('front'),0,0,cv.width,cv.height);
     $('placeTile').style.setProperty('--boxSize',$('frame').value+'%');
   }
   visible('placeSave',app.native);
   place.showModal();layout();$('placeTile').focus({preventScroll:true});
 }
 function commit(save){
   const x=$('offsetX').valueAsNumber,y=$('offsetY').valueAsNumber;
   if(!Number.isFinite(x)||!Number.isFinite(y)||x<0||x>100||y<0||y>100){
     const el=!Number.isFinite(x)||x<0||x>100?$('offsetX'):$('offsetY');
     el.focus();el.reportValidity();return;
   }
   if(teamEdit){
     team={teamCorner:['auto','tl','tr','bl','br'].includes(chosenPreset)?chosenPreset:'free',
          teamSize:+$('placeTeamSize').value,teamOpacity:+$('placeTeamOpacity').value,teamX:ratio(x*100),teamY:ratio(y*100)};
     place.close();window.updateLiveOptions?.();
     if(save&&app.native)$('saveSetup').click();
     return;
   }
   if(!['tl','tr','bl','br'].includes(chosenPreset))applyPosition(x*100,y*100);
   $('position').value=['tl','tr','bl','br'].includes(chosenPreset)?chosenPreset:'free';
   appearance();place.close();
   if(save&&app.native)$('saveSetup').click();
 }
 $('tmArrange').onclick=()=>{if(!place.open&&!state.general)openPlacement(false,true)};
 $('placeTeamSize').oninput=$('placeTeamOpacity').oninput=layout;
 $('moveBox').onclick=openPlacement;$('placeClose').onclick=$('placeCancel').onclick=()=>place.close();
 $('placeApply').onclick=()=>commit(false);$('placeSave').onclick=()=>commit(true);
 $('position').addEventListener('change',()=>{
   if($('position').value!=='free'){appearance();return}
   // Leave the applied position untouched until the user confirms the draft.
   $('position').value=appliedCorner;openPlacement(true);
 });
 $('placeZoom').onclick=()=>{expanded=!expanded;layout();$('placeTile').focus({preventScroll:true})};
 for(const button of document.querySelectorAll('[data-preset]'))button.onclick=()=>{
    chosenPreset=button.dataset.preset;draft=preset(chosenPreset);updateValues();$('placeTile').focus({preventScroll:true});
 };
 for(const axis of ['X','Y']){
   $('offset'+axis).required=true;
   $('slide'+axis).oninput=()=>{chosenPreset='';draft[axis.toLowerCase()]=+$('slide'+axis).value;updateValues()};
   $('offset'+axis).oninput=()=>{
     const number=$('offset'+axis).valueAsNumber;if(!Number.isFinite(number))return;
     chosenPreset='';draft[axis.toLowerCase()]=ratio(number*100);updateValues('offset'+axis);
   };
 }
 function drag(e){
   if(!grab||e.pointerId!==grab.id)return;
   const r=$('placeArea').getBoundingClientRect();
   draft.x=ratio((e.clientX-r.left-grab.x)/Math.max(.1,surface.dx)*10000);
   draft.y=ratio((e.clientY-r.top-grab.y)/Math.max(.1,surface.dy)*10000);
   chosenPreset='';updateValues();
 }
 $('placeArea').onpointerdown=e=>{
   if(e.button!==0||grab)return;
   const r=$('placeTile').getBoundingClientRect(),inside=$('placeTile').contains(e.target);
   grab={id:e.pointerId,x:inside?e.clientX-r.left:r.width/2,y:inside?e.clientY-r.top:r.height/2};
   e.preventDefault();$('placeTile').focus({preventScroll:true});$('placeArea').setPointerCapture(e.pointerId);
   $('placeTile').classList.add('dragging');if(!inside)drag(e);
 };
 $('placeArea').onpointermove=drag;
 function release(){grab=null;$('placeTile').classList.remove('dragging')}
 $('placeArea').onlostpointercapture=release;
 $('placeArea').onpointerup=release;$('placeArea').onpointercancel=release;place.onclose=release;
 place.addEventListener('keydown',e=>{
   if(e.key==='Enter'&&e.target.matches('input[type=number],#placeTile')){e.preventDefault();commit(false);return}
   if(!/^Arrow/.test(e.key)||e.target.matches('input'))return;
   e.preventDefault();
   const x=e.key==='ArrowRight'||e.key==='ArrowLeft',key=x?'x':'y',distance=x?model.dx:model.dy;
   const amount=(e.shiftKey?10:1)*(e.key==='ArrowUp'||e.key==='ArrowLeft'?-1:1);
   draft[key]=ratio((Math.round(draft[key]*distance/10000)+amount)*10000/Math.max(1,distance));
   chosenPreset='';updateValues();
 });
 window.addEventListener('resize',layout);
 window.addEventListener('terrainPreview',()=>{if(teamEdit&&place.open)layout()});
 window.placement={state,sync:syncPlacement,positionQuick,restore:data=>{
    applyPosition(data.offsetX??9800,data.offsetY??9750);
    team={teamX:data.teamX??150,teamY:data.teamY??200,teamCorner:data.teamCorner||'auto',teamSize:data.teamSize??24,teamOpacity:data.teamOpacity??85};
 },offset:()=>({offsetX:offset.x,offsetY:offset.y,...team})};
 syncPlacement();
 if(!app.native)return;
 visible('sourceBar',true);
 window.addEventListener('squad-event',e=>{
   const m=e.detail;
   if(m.kind==='target')updateSource(m);
   if(m.kind==='windows'&&pick.open){list=m.choices||[];querying=false;renderList()}
   if(m.kind==='targetError'){
      if(pick.open){querying=false;$('pickConfirm').disabled=true;pickMsg(m.message,true)}
      else txt('sourceHint',m.message);
   }
 });
})();
