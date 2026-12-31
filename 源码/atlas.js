function mountAtlas(){
 const atlas=$('atlasDialog'),atlasCanvas=$('atlasCanvas');
 const txt=(id,value)=>$(id).textContent=value;
 const flag=(id,on)=>$(id).setAttribute('aria-pressed',String(on));
 for(const map of squadMaps)$('atlasMap').add(new Option(map.name,map.id));
 let showNames=true,pan=null,atlasFrame=0,atlasView={atlas:true,zoom:1,panX:0,panY:0};
 function drawAtlas(){
   if(!atlas.open)return;
   const m=squadMaps[+$('atlasMap').value-1],v=atlasView;
   const {width:w,height:h}=TacticalMap.screenSize(atlasCanvas),b=TacticalMap.oriented(m).bounds;
   if(w<40||h<40)return;
   const factor=Math.min(Math.max(1,w-2*Math.min(50,w*.1))/(b[1]-b[0]),Math.max(1,h-62)/(b[3]-b[2]))*v.zoom;
   if(v.lockSpot&&v.spot!=null){
     // Keep neighbouring buildings together. Moving the camera never shifts a marker.
     const area=TacticalMap.oriented(m);
     const group=m.groups?.find(ids=>ids.includes(v.spot))||[v.spot];
     const x=group.reduce((total,index)=>total+area.pts[index][1],0)/group.length;
     const z=group.reduce((total,index)=>total+area.pts[index][2],0)/group.length;
     v.panX=((b[0]+b[1])/2-x)*factor;v.panY=(z-(b[2]+b[3])/2)*factor;
   }
   const limitX=Math.max(0,(b[1]-b[0])*factor/2-w/2+Math.min(w*.2,94));
   const limitY=Math.max(0,(b[3]-b[2])*factor/2-h/2+Math.min(h*.2,94));
   v.panX=clamp(v.panX,-limitX,limitX);v.panY=clamp(v.panY,-limitY,limitY);
   v.labels=showNames;
   TacticalMap.draw(atlasCanvas,m,[],0,false,false,v);
   txt('atlasCount',m.id+' / '+squadMaps.length);txt('atlasHome',Math.round(v.zoom*100)+'%');
   for(const chip of document.querySelectorAll('#atlasLegend [data-layer]')){
     const showLayer=chip.dataset.layer.split(' ').some(layer=>TacticalMap.oriented(m).layers?.has(layer));
     chip.hidden=!showLayer;
   }
   $('atlasLess').disabled=v.zoom<=1;$('atlasMore').disabled=v.zoom>=12;
   atlasCanvas.classList.toggle('magnified',v.zoom>1);
   atlasCanvas.setAttribute('aria-label',m.name+'首层平面图，'+m.pts.length+' 个地标');
 }
 function scheduleAtlas(){
   if(!atlasFrame)atlasFrame=requestAnimationFrame(()=>{atlasFrame=0;drawAtlas()});
 }
 function homeAtlas(){
   const spot=$('atlasSpot'),m=squadMaps[+$('atlasMap').value-1];
   if(spot.dataset.map!==String(m.id)){
      spot.replaceChildren(new Option('定位地标',''));
      m.pts.forEach(([title],i)=>spot.add(new Option(title,i)));spot.dataset.map=m.id;
   }
   spot.value='';pan=null;atlasView={atlas:true,zoom:1,panX:0,panY:0};drawAtlas();
 }
 function labelSwitch(show){
   showNames=show;flag('atlasLabels',show);
   $('atlasLabels').title=show?'隐藏地图册中的地名':'显示地图册中的地名';
 }
 $('atlasLabels').onclick=()=>{labelSwitch(!showNames);drawAtlas()};
 $('atlasSpot').onchange=()=>{
   const spot=$('atlasSpot').value;
   if(spot===''){homeAtlas();return}
   labelSwitch(true);
   const m=TacticalMap.oriented(squadMaps[+$('atlasMap').value-1]);
   const extent=Math.max(m.bounds[1]-m.bounds[0],m.bounds[3]-m.bounds[2]);
   const span=clamp(extent*.148,42,184);
   const zoom=clamp(Math.min(atlasCanvas.clientWidth,atlasCanvas.clientHeight*1.7)/(span*atlasView.base),2,12);
   pan=null;atlasView={atlas:true,zoom,panX:0,panY:0,spot:+spot,lockSpot:true};drawAtlas();
 };
 function scrollAtlas(factor,event){
   const v=atlasView,r=atlasCanvas.getBoundingClientRect(),x=event?event.clientX-r.left:r.width/2,y=event?event.clientY-r.top:r.height/2-6;
   v.lockSpot=false;const zoom=clamp(v.zoom*factor,1,12),ratio=zoom/v.zoom;
   v.panX=(x-r.width/2)*(1-ratio)+v.panX*ratio;
   v.panY=(y-r.height/2+6)*(1-ratio)+v.panY*ratio;
   v.zoom=zoom;if(zoom===1){v.panX=v.panY=0;v.spot=null;$('atlasSpot').value=''}
   scheduleAtlas();
 }
 function turnPage(delta){
   $('atlasMap').selectedIndex=($('atlasMap').selectedIndex+squadMaps.length+delta)%squadMaps.length;
   homeAtlas();
 }
 function open(id){
   $('atlasMap').value=id;
   if(!atlas.open)atlas.showModal();
   homeAtlas();atlasCanvas.focus({preventScroll:true});
 }
 $('atlasClose').onclick=()=>atlas.close();
 $('atlasMap').onchange=homeAtlas;$('atlasHome').onclick=homeAtlas;
 $('atlasPrev').onclick=()=>turnPage(-1);$('atlasNext').onclick=()=>turnPage(1);
 $('atlasLess').onclick=()=>scrollAtlas(1/1.4);$('atlasMore').onclick=()=>scrollAtlas(1.4);
 atlas.addEventListener('keydown',e=>{
   if(e.target.matches('select')||e.ctrlKey||e.altKey||e.metaKey)return;
   if(e.key==='ArrowLeft'||e.key==='ArrowRight'){e.preventDefault();turnPage(e.key==='ArrowRight'?1:-1)}
   if(e.key==='+'||e.key==='='||e.key==='-'){e.preventDefault();scrollAtlas(e.key==='-'?1/1.4:1.4)}
   if(e.key==='0')homeAtlas();
 });
 atlasCanvas.onwheel=e=>{e.preventDefault();if(e.deltaY)scrollAtlas(e.deltaY<0?1.18:1/1.18,e)};
 atlasCanvas.ondblclick=homeAtlas;
 function hit(e){
   const rect=atlasCanvas.getBoundingClientRect();
   const x=e.clientX-rect.left,y=e.clientY-rect.top;
   const all=atlasView.hits||[];
   return all.find(o=>(x>=o.left&&x<=o.right&&y>=o.top&&y<=o.bottom))
     ||all.find(o=>Math.hypot(x-o.cx,y-o.cy)<=8);
 }
 atlasCanvas.onpointerdown=e=>{
   if(e.button!==0||pan)return;
   const spot=hit(e);
   if(!spot&&atlasView.zoom<=1)return;
   atlasCanvas.setPointerCapture(e.pointerId);
   pan={id:e.pointerId,x:e.clientX,y:e.clientY,u:atlasView.panX,v:atlasView.panY,spot,drag:false};
 };
 atlasCanvas.onpointermove=e=>{
   if(!pan){atlasCanvas.classList.toggle('overSpot',!!hit(e));return}
   if(e.pointerId!==pan.id)return;
   const dx=e.clientX-pan.x,dy=e.clientY-pan.y;
   if(!pan.drag&&Math.hypot(dx,dy)<4)return;
   pan.drag=true;
   if(atlasView.zoom<=1)return;
   atlasView.lockSpot=false;atlasView.panX=pan.u+dx;atlasView.panY=pan.v+dy;scheduleAtlas();
 };
 atlasCanvas.onpointerup=e=>{
   if(!pan||e.pointerId!==pan.id)return;
   const tap=pan;pan=null;
   if(!tap.drag&&tap.spot&&Math.hypot(e.clientX-tap.x,e.clientY-tap.y)<4){
     $('atlasSpot').value=tap.spot.index;
     $('atlasSpot').dispatchEvent(new Event('change'));
     atlasCanvas.classList.remove('overSpot');
   }
 };
 atlasCanvas.onlostpointercapture=atlas.onclose=()=>{pan=null};
 new ResizeObserver(scheduleAtlas).observe(atlasCanvas);
 return {dialog:atlas,open,draw:drawAtlas};
}
