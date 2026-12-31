// 本地简图按各自的参考方向显示。坐标、平面距离和相对钟点独立于画面旋转。
const TacticalMap=(()=>{
 const colors=['','#ffda70','#82e1bd','#8cc9ff','#efa6fd','#ff957d'];
 function color(id,mine){return id===mine?colors[1]:colors[id===1?mine:id]||'#c9e7eb'}
 // Keep the map's real X/Z. The painted view may be mirrored or rotated.
 const zones=squadMaps.map(m=>typeof floorAtlas==='undefined'?[]:floorAtlas.filter(z=>z.map===m.id));
 // Coordinate differences of exactly 0.1 m remain outside at wire precision.
 const edge=.10000001,edgeSquared=edge*edge;
 function contains(zone,x,z){
   const [l,r,b,t]=zone.box;
   if(!(x>l+edge&&x<r-edge&&z>b+edge&&z<t-edge))return false;
   if(!zone.rings)return true;
   let inside=false;
   for(const a of zone.rings){
     for(let i=0,j=a.length-2;i<a.length;j=i,i+=2){
       const ax=a[j],az=a[j+1],bx=a[i],bz=a[i+1],dx=bx-ax,dz=bz-az;
       if((az>z)!==(bz>z)&&x<ax+dx*(z-az)/dz)inside=!inside;
       if(x<Math.min(ax,bx)-edge||x>Math.max(ax,bx)+edge||z<Math.min(az,bz)-edge||z>Math.max(az,bz)+edge)continue;
       const len=dx*dx+dz*dz,t=len===0?0:clamp(((x-ax)*dx+(z-az)*dz)/len,0,1);
       if((x-ax-t*dx)**2+(z-az-t*dz)**2<=edgeSquared)return false;
     }
   }
   return inside;
 }
 function floorAt(map,{x,y,z}){
   if(!map||!zones[map.id-1])return '';
   const [l,r,b,t]=map.bounds;
   if(!(x>=l-.11&&x<=r+.11&&z>=b-.11&&z<=t+.11))return '';
   let found='';
   for(const zone of zones[map.id-1]){
     if(!contains(zone,x,z))continue;
     for(const band of zone.bands){
       if(!(y>band.low+.20000001&&y<band.high-.20000001))continue;
       if(found&&found!==band.label)return '';
       found=band.label;
     }
   }
   return found;
 }
 function listLocation(p,mine,map){
   let best=Infinity,label='';
   for(const [name,x,z] of map.pts){
     const score=(x-p.x)**2+(z-p.z)**2;
     if(score<best){label=name;best=score}
   }
   if(mine?.yaw==null)return label;
   const x=p.x-mine.x,z=p.z-mine.z;
   if(x*x+z*z<1)return label;
   const theta=(Math.atan2(x,z)*180/Math.PI-mine.yaw+360)%360;
   return (Math.round(theta/30)%12||12)+' 点 · '+label;
 }
 // Positive turns are clockwise on the screen. Network and distance calculations
 // retain the game's unmodified X/Z. Cache only transformed static artwork.
 const views=new WeakMap();
 function oriented(raw){
   let v=views.get(raw);if(v)return v;
   const angle=raw.rotation||0,a=angle*Math.PI/180;
   const snap=n=>Math.abs(n)<1e-10?0:Math.abs(n-1)<1e-10?1:Math.abs(n+1)<1e-10?-1:n;
   const c=snap(Math.cos(a)),s=snap(Math.sin(a));
   const xy=(x,z)=>[c*x+s*z,c*z-s*x];
   const bounds=raw.frame;
   const pts=raw.pts.map(([title,x,z,side])=>[title,...xy(x,z),side]);
   const axes=angle===180?['←','↓']:angle===270?['↑','←']:angle===90?['↓','→']:angle===0?['→','↑']:['↙','↘'];
   v={id:raw.id,name:raw.name,overview:raw.overview,bounds,pts,angle,xy,axes,layers:null,pending:false};
   views.set(raw,v);return v;
 }
 // The desktop host supplies just the selected chart from the embedded resources.
 // Rings share an even-odd fill, so courtyards and approach roads stay open.
 function supply(id,lines){
   const raw=squadMaps[id-1];if(!raw||!lines)return;
   const map=oriented(raw);if(map.layers)return;
   const [ox,oy,u]=raw.grid;
   const layers=new Map();
   for(const pen of terrainPalette){
     if(!lines[pen.layer]?.length)continue;
     const shape=new Path2D();
     for(const a of lines[pen.layer]){
       shape.moveTo((a[0]-ox)/u,(oy-a[1])/u);
       for(let i=2;i<a.length;i+=2)shape.lineTo((a[i]-ox)/u,(oy-a[i+1])/u);
       shape.closePath();
     }
     const alt=u>=20&&pen.roomFill;
     layers.set(pen.layer,{shape,fill:alt?pen.roomFill:pen.fill,stroke:alt?pen.roomStroke:pen.stroke,
       width:alt?pen.roomWidth:pen.width});
   }
   map.layers=layers;map.pending=false;
 }
 function orientPoint(p,v){
   const [x,z]=v.xy(p.x,p.z);
   return {...p,x,z,yaw:p.yaw==null?null:(p.yaw+v.angle)%360};
 }
 // Each map uses one frame, scale and orientation for the artwork, players and labels.
 const backgrounds=new WeakMap();
 function linework(g,map,px,pz,scale,small,ratio,width,height){
   if(!map.layers&&typeof localCharts!=='undefined')supply(map.id,localCharts[map.id-1]);
   if(!map.layers){
     if(!map.pending&&window.chrome?.webview){
       map.pending=true;
       window.chrome.webview.postMessage({op:'terrain',id:map.id});
     }
     g.canvas.dataset.terrain='';
     return;
   }
   const dx=px(0),dy=pz(0);
   let bg=backgrounds.get(g.canvas);
   // Paint the static layers again only if the map or the viewport has changed.
   const key=[map.id,dx,dy,scale,small,ratio,width,height].join('|');
   if(!bg){bg={sheet:document.createElement('canvas')};backgrounds.set(g.canvas,bg)}
   if(bg.key!==key){
     const sheet=bg.sheet;
     if(sheet.width!==g.canvas.width||sheet.height!==g.canvas.height){
       sheet.width=g.canvas.width;sheet.height=g.canvas.height;
     }
     const b=sheet.getContext('2d');
     b.resetTransform();b.clearRect(0,0,sheet.width,sheet.height);
     b.setTransform(ratio*scale,0,0,-ratio*scale,dx*ratio,dy*ratio);
     b.lineJoin='round';
     for(const pen of map.layers.values()){
       b.lineWidth=pen.width*(small?.85:1)/scale;
       b.fillStyle=pen.fill;b.fill(pen.shape,'evenodd');
       b.strokeStyle=pen.stroke;b.stroke(pen.shape);
     }
     bg.key=key;
   }
   g.save();g.resetTransform();g.drawImage(bg.sheet,0,0);g.restore();
   if(g.canvas.dataset.terrain!==String(map.id))g.canvas.dataset.terrain=map.id;
 }
 // Narrow maps have room beside the terrain. Lay labels out in each margin
 // in geographic order, keeping the short connecting lines from crossing.
 function margins(marks,px,pz,left,right,width,height,fontSize){
   const result=new Map(),gap=fontSize+11;
   for(const dir of [-1,1]){
     const side=marks.filter(m=>(px(m[1])<(left+right)/2?-1:1)===dir);
     const limit=Math.max(1,Math.floor((height-60)/gap));
     const picked=side.slice(0,limit).sort((a,b)=>b[2]-a[2]);
     const ys=picked.map(m=>pz(m[2]));
     for(let i=0;i<ys.length;i++)ys[i]=Math.max(ys[i],i?ys[i-1]+gap:22);
     for(let i=ys.length-1;i>=0;i--){
       ys[i]=Math.min(ys[i],i===ys.length-1?height-42:ys[i+1]-gap);
     }
     for(let i=0;i<ys.length;i++){
       const y=pz(picked[i][2]);
       if(i>0&&ys[i-1]+gap>y)continue;
       if(i+1<ys.length&&ys[i+1]-gap<y)continue;
       ys[i]=y;
     }
     picked.forEach((m,i)=>result.set(m,[(dir<0?left-17:right+17),ys[i],dir]));
   }
   return result;
 }
 const examples={
   1:[[203,.9,123,335],[230,3.9,151,253],[177,6.8,158,120]],
   2:[[-52,22.3,46,140],[-9,28.2,-34,280],[67.5,37.6,41,45]],
   3:[[-507,16.9,-390,315],[-510,20.2,-386,205],[-539,20.1,-204,90]],
   4:[[-323,-2.7,-81,218],[-229,.1,-93,80],[-165,3,-82,30]],
   5:[[-134,-2.1,-13,260],[-167,.5,35,176],[-157,-8.2,72,320]],
   6:[[211,0.2,406.7,60],[272.7,7.4,378.9,125],[224.3,10.4,400.6,260]],
   7:[[40,6.5,-647,142],[32.7,9.6,-647.5,288],[37.3,15.7,-653.4,38]],
   8:[[-20,-1.5,44,18],[-19,1.4,-48,50],[29,9.1,36.5,264]],
   9:[[-17,30.7,58,265],[107,13.5,50,79],[120.1,25.4,149.4,20]],
   10:[[-165,5.2,-349,79],[-180,1.4,-310,210],[-250,5.1,-327,355]],
   11:[[266,-58.7,-215,28],[285,-58.7,-246,187],[273.8,-58.7,-270.4,290]],
   12:[[-10.6,2.2,-27.4,15],[2.7,2.1,-31.7,147],[-7.7,5.2,-32.5,304]],
   13:[[-7.7,27.5,42.4,72],[7.7,24.8,32.2,122],[10.5,16.8,25.6,260]]
 };
 function samplePoints(map){
    if(examples[map.id])return examples[map.id];
    // Never make up a camera elevation for a new map.
    return map.sample.map((i,j)=>{const [,x,z]=map.pts[i];return [x,NaN,z,[35,204,289][j]]});
 }
 // Reserve enough room for all three digits. Only the time text changes on a tick.
 const stamps=new WeakMap();
 const tagWidth=(s,px)=>Math.ceil(5+[...s].reduce((w,c)=>w+(c.charCodeAt(0)<128 ? .60 : 1)*px,0));
 function placePin(p,x,y,r,px,width,bottom,boxes){
   const h=Math.ceil(px*1.42),fw=p.floor?tagWidth(p.floor,px):0,tw=tagWidth('179秒前',px);
   const angle=(p.yaw||0)*Math.PI/180;
   const ax=p.yaw==null?0:Math.sin(angle)*(r+11),ay=p.yaw==null?0:-Math.cos(angle)*(r+11);
   const rg=Math.ceil(Math.max(r+3,ax+2)),lg=Math.ceil(Math.max(r+3,-ax+2));
   const halfName=Math.ceil(px*2.9),l=Math.max(fw+lg,halfName),right=tw+rg;
   const u=Math.ceil(Math.max(r+3,-ay+2))+h+1,b=Math.ceil(Math.max(r+3,ay+2));
   const dx=clamp(Math.round(x),l+2,width-right-2),dy=clamp(Math.round(y),u+2,bottom-b-1);
   const xs=[dx],ys=[dy];
   for(const [ox,oy,ow,oh] of boxes){xs.push(ox+ow+l,ox-right);ys.push(oy+oh+u,oy-b)}
   let sx=dx,sy=dy,best=Infinity;
   for(const tx of xs){
     if(tx<l+2||tx>width-right-2)continue;
     for(const ty of ys){
       if(ty<u+2||ty>bottom-b-1)continue;
       const cost=(tx-dx)**2+(ty-dy)**2;
       if(cost>=best||boxes.some(([ox,oy,ow,oh])=>tx-l<ox+ow&&tx+right>ox&&ty-u<oy+oh&&ty+b>oy))continue;
       best=cost;sx=tx;sy=ty;
     }
     if(!best)break;
   }
   const box=[sx-l,sy-u,l+right,u+b],top=sy-Math.floor(h/2);
   return {...p,ax:x,ay:y,sx,sy,box,caption:[sx-halfName,sy-u,2*halfName,h],level:[sx-lg-fw,top,fw,h],clock:[sx+rg,top,tw,h]};
 }
 function fitCrowd(pins,width,bottom,top=0){
   let collision=false,far=0;
   for(let i=0;i<pins.length;i++){
     const p=pins[i],[x,y,w,h]=p.box;
     for(let j=0;j<i;j++){
       const [a,b,c,d]=pins[j].box;
       if(x<a+c&&y<b+d&&x+w>a&&y+h>b)collision=true;
     }
     if(y<top&&(x<110||x+w>width-146))collision=true;
     far=Math.max(far,(p.sx-p.ax)**2+(p.sy-p.ay)**2);
   }
   if(!collision&&far<10000)return;
   const rows=Math.ceil(pins.length/2);
   const choices=pins.map(p=>Array.from({length:rows*2},(_,k)=>{
     const [x,y,w,h]=p.box;
     const l=Math.floor(width*(k%2)/2)+2,r=Math.floor(width*(k%2+1)/2)-2;
     const u=top+Math.floor((bottom-top)*(k>>1)/rows)+1,b=top+Math.floor((bottom-top)*((k>>1)+1)/rows)-1;
     if(w>r-l||h>b-u)return null;
     const dx=clamp(Math.round(p.ax)-p.sx,l-x,r-x-w),dy=clamp(Math.round(p.ay)-p.sy,u-y,b-y-h);
     return {dx,dy,cost:(p.sx+dx-p.ax)**2+(p.sy+dy-p.ay)**2};
   }));
   let best=collision?Infinity:far,solution=null;
   const trial=[];
   function assign(i,used,score){
     if(i===pins.length){solution=trial.slice();best=score;return}
     for(let k=0;k<rows*2;k++){
       const option=choices[i][k];
       if(!option||used&(1<<k))continue;
       const next=Math.max(score,option.cost);
       if(next>=best)continue;
       trial[i]=option;assign(i+1,used|(1<<k),next);
     }
   }
   assign(0,0,0);
   if(solution)pins.forEach((p,i)=>{
     const {dx,dy}=solution[i];p.sx+=dx;p.sy+=dy;
     for(const rect of [p.box,p.caption,p.level,p.clock]){rect[0]+=dx;rect[1]+=dy}
   });
 }
 function chip(g,text,x,y,w,h,size,ink,bold,ratio){
   // Full device pixels prevent dark seams when an elapsed label is redrawn at fractional DPI.
   const sx=Math.round(x*ratio)/ratio,sy=Math.round(y*ratio)/ratio;
   g.fillStyle='#071216';g.fillRect(sx,sy,Math.round((x+w)*ratio)/ratio-sx,Math.round((y+h)*ratio)/ratio-sy);
   g.font=(bold?'600 ':'')+size+'px "Microsoft YaHei UI",sans-serif';
   g.textAlign='center';g.textBaseline='middle';g.fillStyle=ink;
   g.fillText(text,x+w/2,y+h/2,w-3);
 }
 function tickAges(canvas,players,now=performance.now()){
   const last=stamps.get(canvas);
   if(!last||last.pins.length!==players.length)return false;
   const {pins,ratio,size}=last;
   let g=null;
   for(let i=0;i<pins.length;i++){
     const pin=pins[i],seconds=Math.max(0,Math.floor((now-players[i].stamp)/1000));
     if(pin.seconds===seconds)continue;
     const text=seconds+'秒前',tw=tagWidth(text,size);
     // When a fresh point shortens an old label, restore the covered pixels.
     if(pin.seconds!=null&&String(pin.seconds).length>String(seconds).length){if(g)g.restore();return false}
     if(!g){g=canvas.getContext('2d');g.save();g.setTransform(ratio,0,0,ratio,0,0)}
     const [x,y,,h]=pin.clock;
     chip(g,text,x,y,tw,h,size,seconds>=15?'#aab9b4':'#eff7f4',false,ratio);
     pin.seconds=seconds;
   }
   if(g)g.restore();
   return true;
 }
 function sample(canvas,w,h,row,includeMap){
   canvas.width=w;canvas.height=h;
   const g=canvas.getContext('2d'),m=squadMaps[0],names=['我','阿澈','大熊'];
   const now=performance.now();
   const ps=samplePoints(m).map(([x,y,z,yaw],i)=>({x,y,z,yaw,id:i+1,nick:names[i],floor:floorAt(m,{x,y,z}),stamp:now-[0,2000,6000][i]}));
   g.fillStyle='#0e1715';g.fillRect(0,0,w,h);
   if(includeMap){
     draw(canvas,m,ps,1,window.squadUI.nearMode(),true,{width:w,height:h,ratio:1,now});return;
   }
   g.font='600 '+Math.round(row*.54)+'px "Microsoft YaHei UI",sans-serif';g.textBaseline='middle';
   ps.forEach((p,i)=>{
     const y=4+row*(i+.5);
     g.fillStyle=color(i+1,1);g.textAlign='left';
     g.fillText((p.floor?p.floor+'  ':'')+(i+1)+'  '+p.nick,10,y,w*.31-15);
     g.fillStyle='#e1ebe5';g.fillText(listLocation(p,ps[0],m),w*.34,y,w*.4);
     g.textAlign='right';g.fillStyle='#acbcb6';g.fillText([0,2,6][i]+'秒前',w-10,y);
   });
 }
 // At a fractional DPI the two edges may round in opposite directions.
 // Match the actual canvas backing pixels to the snapped edges to keep thin lines crisp.
 function screenSize(canvas){
   const ratio=Math.min(2,window.devicePixelRatio||1);
   const r=canvas.getBoundingClientRect(),px=v=>Math.round(v*ratio);
   return {width:(px(r.right)-px(r.left))/ratio,height:(px(r.bottom)-px(r.top))/ratio,ratio};
 }
 function draw(canvas,map,players,mine,near,small=false,viewport={}){
   const {width,height,ratio}=viewport.width?viewport:screenSize(canvas);
   if(width<40||height<40||!map)return;
   const world=map,renderAt=viewport.now??performance.now();
   map=oriented(map);players=players.map(p=>orientPoint(p.floor==null?{...p,floor:floorAt(world,p)}:p,map));
   if(canvas.width!==Math.round(width*ratio)||canvas.height!==Math.round(height*ratio)){
    canvas.width=Math.round(width*ratio);canvas.height=Math.round(height*ratio);
   }
   const g=canvas.getContext('2d');
   g.setTransform(ratio,0,0,ratio,0,0);g.fillStyle='#0f1a21';g.fillRect(0,0,width,height);
   const left=small?25:Math.min(50,width*.1),top=small?18:viewport.atlas?25:47,bottom=small?30:37;
   const [xmin,xmax,zmin,zmax]=map.bounds;
   const flat=players.map(p=>p.x),deep=players.map(p=>p.z);
   let a=xmin,b=xmax,c=zmin,d=zmax;
   if(near&&players.length){
     const margin=clamp(Math.max(xmax-xmin,zmax-zmin)*.033,10,34);
     a=Math.min(...flat)-margin;b=Math.max(...flat)+margin;c=Math.min(...deep)-margin;d=Math.max(...deep)+margin;
   }else if(players.length){
     a=Math.min(a,...flat);b=Math.max(b,...flat);c=Math.min(c,...deep);d=Math.max(d,...deep);
   }
   const base=Math.min(Math.max(1,width-2*left)/(b-a),Math.max(1,height-top-bottom)/(d-c));
   const scale=base*(viewport.zoom||1);
   const cx=width/2+(viewport.panX||0),cz=(height+top-bottom)/2+(viewport.panY||0);
   const px=x=>(x-(a+b)/2)*scale+cx,pz=z=>cz-(z-(c+d)/2)*scale;
   if(viewport.atlas)Object.assign(viewport,{base,scale,cx,cz,hits:[]});
   const space=n=>[.5,1,2,5,10,20,25,50,100,200,250,500,1000,2000].find(i=>i*scale>=n)||2000;
   const unit=space(small?24:45);
   function path(x,y,s,t,color,weight=1){g.strokeStyle=color;g.lineWidth=weight;g.beginPath();g.moveTo(x,y);g.lineTo(s,t);g.stroke()}
   function circle(x,y,r,color,outline,size=1){g.beginPath();g.arc(x,y,r,0,Math.PI*2);if(color){g.fillStyle=color;g.fill()}if(outline){g.lineWidth=size;g.strokeStyle=outline;g.stroke()}}
   const font=(size,bold=false)=>{g.font=(bold?'600 ':'')+size+'px "Microsoft YaHei UI", sans-serif';g.textBaseline='middle'};
   function label(t,x,y,ink,align='left'){g.strokeStyle='#111a19';g.lineWidth=3.5;g.lineJoin='round';g.textAlign=align;g.strokeText(t,x,y);g.fillStyle=ink;g.fillText(t,x,y)}
   const x0=Math.floor(((a+b)/2-cx/scale)/unit)*unit,z0=Math.floor(((c+d)/2-(height-cz)/scale)/unit)*unit;
   for(let i=0;i<100;i++){
     const x=x0+i*unit,z=z0+i*unit,r=Math.round(px(x))+.5,s=Math.round(pz(z))+.5;
     if(r>=0&&r<=width)path(r,0,r,height,x===0?'#283c40':'#19292e');
     if(s>=0&&s<=height)path(0,s,width,s,z===0?'#283c40':'#19292e');
   }
   linework(g,map,px,pz,scale,small,ratio,width,height);
   const occupied=small||viewport.atlas?[]:[[0,0,110,46],[width-146,0,148,54]];
   occupied.push([0,height-31,width,31]);
   const overlaps=(x,y,w,h)=>occupied.some(([ox,oy,ow,oh])=>x<ox+ow&&x+w>ox&&y<oy+oh&&y+h>oy);
   const dots=[],pinSize=width<270?10:small?clamp(width/40,11.5,15):Math.min(14,width/24);
   const radius=small?clamp(width/51,8.5,13):11;
   // Reserve the scale, toolbar and each entire player badge before placing map labels.
   const boxes=small||viewport.atlas?[]:occupied.slice(0,2);
   for(const p of players){
     const x=px(p.x),y=pz(p.z),pin=placePin(p,x,y,radius,pinSize,width,height-(small?23:31),boxes);
     dots.push(pin);boxes.push(pin.box);
   }
   fitCrowd(dots,width,height-(small?23:31),small||viewport.atlas?0:54);
   for(const pin of dots){
     const {ax:x,ay:y,id}=pin;
     const [l,t,w,h]=pin.box;occupied.push([l-2,t-2,w+4,h+4]);
     if(Math.abs(pin.sx-x)>1||Math.abs(pin.sy-y)>1){
       const ink=color(id,mine);path(x,y,pin.sx,pin.sy,ink+'bc',1.4);circle(x,y,2.3,ink,'#081217',1.2);
     }
   }
   const labelSize=small?clamp(Math.round(width/40),11,15):width>740?14:13;
   const target=map.pts[viewport.spot],marks=target?[target,...map.pts.filter(p=>p!==target)]:map.pts;
   let count=0,limit=small?(near?10:clamp(Math.floor(width*height/12200),5,15)):Infinity;
   const overview=!near&&(viewport.zoom||1)===1;
   if(overview)limit=Math.min(limit,map.overview);
   if(viewport.labels===false)limit=0;
   const outside=overview&&(b-a)/(d-c)<.91&&px(b)-px(a)<width*.60&&px(a)>=(small?77:106);
   const margin=outside?margins(marks.slice(0,limit),px,pz,px(a),px(b),width,height,labelSize):null;
   for(const item of marks){
     if(count>=limit)break;
     const [title,x,z,side]=item,focused=item===target;
     font(focused?16:labelSize,focused);
     const sx=px(x),sy=pz(z),w=g.measureText(title).width;
     if(sx<4||sx>width-4||sy<3||sy>height-5)continue;
     const pad=focused?14:labelSize*.5+4;
     const opt=[];
     if(side){
       const out=Math.max(small?23:18,Math.abs(side)*scale+10);
       const place=sx+Math.sign(side)*(out+w/2);
       for(const shift of [0,-26,26,-47,47])opt.push([place,sy+shift]);
     }
     const col=margin?.get(item);
     if(col)opt.push([col[0]+col[2]*w/2,col[1]]);
     if(near&&dots.some(p=>Math.hypot(p.sx-sx,p.sy-sy)<52)){
       for(const dist of [30,53]){
         opt.push([sx-w/2-dist,sy],[sx+w/2+dist,sy],[sx,sy-dist-10],[sx,sy+dist+10],
             [sx-w/2-dist,sy-21],[sx+w/2+dist,sy+21]);
       }
     }
     opt.push([sx,sy-(focused?24:16)],[sx,sy+(focused?24:16)],[sx+w/2+10,sy],[sx-w/2-10,sy]);
     if(side&&near){
       const centre=clamp(sx+Math.sign(side)*(w/2+29),w/2+6,width-w/2-6);
       for(const shift of [-48,48,-72,72])opt.push([centre,sy+shift]);
     }
     for(const [x,y] of opt){
       const x1=x-w/2;
       if(x1<4||y<pad||x1+w>width-4||y+pad>height||overlaps(x1-4,y-pad,w+8,pad*2))continue;
       const ink=focused?'#ffdc7a':'#dfebe5';
       if(Math.abs(x-sx)>w*.5+12||Math.abs(y-sy)>26){
         const edge=clamp(sx,x-w/2-4,x+w/2+4);
         path(sx,sy,edge,y,'#0a161bba',2.9);
         path(sx,sy,edge,y,focused?'#ffdc7a':'#b9d8cebf',1.08);
       }
       if(focused){circle(sx,sy,7,'#132b28de','#ffdb75',1.8);circle(sx,sy,2.7,'#ffdb75')}
       else if(!overlaps(sx-3,sy-3,6,6))circle(sx,sy,2.35,'#c9e2d9','#1e3331',1.1);
       occupied.push([x1-4,y-pad,w+8,pad*2]);
       label(title,x,y,ink,'center');
       if(viewport.atlas)viewport.hits.push({index:map.pts.indexOf(item),cx:sx,cy:sy,left:x1-4,top:y-pad,right:x1+w+4,bottom:y+pad});
       count++;break;
     }
   }
   if(viewport.atlas){
     canvas.dataset.markCount=String(count);
     canvas.dataset.focus=viewport.hits.some(o=>o.index===viewport.spot)?String(viewport.spot):'';
   }
   for(const p of dots){
     const x=p.sx,y=p.sy,ink=color(p.id,mine);
     const old=renderAt-p.stamp>=15000;
     g.save();g.translate(x,y);g.globalAlpha=old?.68:1;
     const r=radius;
     if(p.yaw!=null){
       g.save();
       g.rotate(p.yaw*Math.PI/180);
       if(!small){
         const cone=g.createRadialGradient(0,0,6,0,0,44);cone.addColorStop(0,ink+'85');cone.addColorStop(1,ink+'04');
         g.beginPath();g.moveTo(0,0);g.arc(0,0,44,-2.12,-1.02);g.closePath();g.fillStyle=cone;g.fill();
       }
       g.fillStyle=ink;g.strokeStyle='#081217';g.lineWidth=2.5;g.lineJoin='round';
       g.beginPath();g.moveTo(0,-r-11);g.lineTo(-5,-r);g.lineTo(5,-r);g.closePath();g.stroke();g.fill();
       g.restore();
     }
     circle(0,0,r+2,'#081217');circle(0,0,r,ink);
     font(Math.round(r*1.32),true);g.fillStyle='#071415';g.textAlign='center';g.fillText(String(p.id),0,0);
     g.restore();
   }
   for(const pin of dots){
     const ink=renderAt-pin.stamp>=15000?'#aab9b4':color(pin.id,mine);
     const [,cy,maxWidth,ch]=pin.caption;
     font(pinSize,true);
     const name=pin.id===mine?'我':pin.nick||'队友';
     let title=name;
     if(g.measureText(title).width>maxWidth-5){
       const chars=[...name];
       do{chars.pop();title=chars.join('')+'…'}while(chars.length&&g.measureText(title).width>maxWidth-5);
     }
     const cw=Math.min(maxWidth,Math.ceil(g.measureText(title).width)+5);
     chip(g,title,pin.sx-cw/2,cy,cw,ch,pinSize,ink,true,ratio);
     if(!pin.floor)continue;
     const [x,y,w,h]=pin.level;
     chip(g,pin.floor,x,y,w,h,pinSize,ink,true,ratio);
   }
   stamps.set(canvas,{pins:dots,ratio,size:pinSize});tickAges(canvas,players,renderAt);
   const meters=space(small?28:50),len=meters*scale;
   const y=height-14;
   path(14,y,14+len,y,'#a2b7af',1.5);path(14,y-5,14,y+1,'#a2b7af');path(14+len,y-5,14+len,y+1,'#a2b7af');
   font(11);label(meters+' m',21+len,y-2,'#a2b7af');
   label((small?map.name+'  ':'首层平面 · ')+'+Z '+map.axes[1],width-13,y-2,'#9fb6ad','right');
 }
 return {draw,supply,tickAges,floorAt,contains,screenSize,color,listLocation,sample,samplePoints,oriented,orientPoint};
})();
