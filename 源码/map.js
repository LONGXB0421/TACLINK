// 本地简图按各自的参考方向显示。坐标、平面距离和相对钟点独立于画面旋转。
const TacticalMap=(()=>{
 const colors=['','#ffda70','#82e1bd','#8cc9ff','#efa6fd','#ff957d'];
 function color(id,mine){return id===mine?colors[1]:colors[id===1?mine:id]||'#c9e7eb'}
 const compact=n=>Math.round(n*10)/10;
 function positionLabel(point,area){
   if(!area.pts.length)return 'X '+compact(point.x)+' · Z '+compact(point.z);
   const spots=area.pts.map(([name,x,z])=>({name,d:Math.hypot(x-point.x,z-point.z)})).sort((a,b)=>a.d-b.d);
   const item=spots[0];
   return item.name+' · '+Math.round(item.d)+' m';
 }
 function relative(p,mine){
   if(!mine)return 'Y '+compact(p.y)+' m';
   const x=p.x-mine.x,z=p.z-mine.z,y=p.y-mine.y,dist=Math.hypot(x,z);
   const height=Math.abs(y)<1?'':(y>0?' ↑':' ↓')+Math.round(Math.abs(y))+' m';
   if(mine.yaw==null||dist<1)return Math.round(dist)+' m'+height;
   const theta=(Math.atan2(x,z)*180/Math.PI-mine.yaw+360)%360;
   const hour=Math.round(theta/30)%12||12;
   return hour+' 点 · '+Math.round(dist)+' m'+height;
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
 function samplePoints(map){
    if(map.id===1)return [[203,0.9,123,335],[230,3.9,151,253],[177,6.8,158,120]];
    return map.sample.map((i,j)=>{const [,x,z]=map.pts[i];return [x,[31.6,34,31.4][j],z,[35,204,289][j]]});
 }
 function sample(canvas,w,h,row,includeMap){
   canvas.width=w;canvas.height=h;
   const g=canvas.getContext('2d'),m=squadMaps[0],names=['我','阿澈','大熊'];
   const now=performance.now();
   const ps=samplePoints(m).map(([x,y,z,yaw],i)=>({x,y,z,yaw,id:i+1,nick:names[i],stamp:now-[0,2000,6000][i]}));
   g.fillStyle='#0e1715';g.fillRect(0,0,w,h);
   const dh=includeMap?Math.max(0,h-3*row-8):0;
   if(dh>=60){
     const img=document.createElement('canvas');
     draw(img,m,ps,1,window.squadUI.nearMode(),true,{width:w,height:dh,ratio:1});
     g.drawImage(img,0,0);
   }
   g.font='600 '+Math.round(row*.54)+'px "Microsoft YaHei UI",sans-serif';g.textBaseline='middle';
   ps.forEach((p,i)=>{
     const y=dh+4+row*(i+.5);
     g.fillStyle=color(i+1,1);g.textAlign='left';
     g.fillText((i+1)+'  '+p.nick,10,y);
     g.fillStyle='#e1ebe5';g.fillText(i?relative(p,ps[0]):positionLabel(p,m),w*.31,y,w*.43);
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
   map=oriented(map);players=players.map(p=>orientPoint(p,map));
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
   const dots=[];
   for(const p of players){
     const ax=px(p.x),ay=pz(p.z);let sx=ax,sy=ay;
     for(let i=0;i<24&&dots.some(o=>Math.hypot(o.sx-sx,o.sy-sy)<23);i++){
       const a=i*Math.PI/4,d=25*(1+Math.floor(i/8));
       sx=clamp(ax+Math.cos(a)*d,14,width-14);sy=clamp(ay+Math.sin(a)*d,14,height-29);
     }
     if(sx!==ax||sy!==ay)path(ax,ay,sx,sy,color(p.id,mine)+'ba',1.4);
     dots.push({...p,sx,sy});
   }
   for(let p of dots){
     occupied.push([p.sx-14,p.sy-14,28,28]);
     if(p.yaw!=null){
       const turn=p.yaw*Math.PI/180;
       occupied.push([p.sx+17*Math.sin(turn)-6,p.sy-17*Math.cos(turn)-6,12,12]);
     }
   }
   const names=[];
   if(!small)for(let p of dots){
     const ink=color(p.id,mine),t=p.id===mine?'我':p.nick;
     const title=t.length>(small?4:7)?t.slice(0,small?3:6)+'…':t;
     font(small?11:13,true);const tw=g.measureText(title).width+10;
     const out=p.sx<width/2?-tw-19:19,back=p.sx<width/2?19:-tw-19;
     const candidates=[[out,-10],[back,-10],[-tw/2,19],[-tw/2,-39],[19,18],[-tw-19,18],[19,-40],[-tw-19,-40]];
     let rect=null;
     for(const [dx,dy] of candidates){
       const x=Math.round(p.sx+dx),y=Math.round(p.sy+dy);
       if(x>2&&y>1&&x+tw<width-1&&y<height-21&&!overlaps(x,y,tw,20)){rect=[x,y,tw,20];occupied.push(rect);break}
     }
     if(rect)names.push({rect,p,title,ink});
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
   for(const {rect:[x,y,w],p,title,ink} of names){
     const old=performance.now()-p.stamp>=15000;
     g.globalAlpha=old?.78:1;
     path(p.sx,p.sy,x+w/2,y+10,ink+'90');
     g.fillStyle='#0b1211f7';g.fillRect(x,y,w,20);font(small?11:13,true);label(title,x+w/2,y+10,ink,'center');
     g.globalAlpha=1;
   }
   for(const p of dots){
     const x=p.sx,y=p.sy,ink=color(p.id,mine);
     const old=performance.now()-p.stamp>=15000;
     g.save();g.translate(x,y);g.globalAlpha=old?.68:1;
     const r=small?clamp(width/51,8.5,13):11;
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
   const meters=space(small?28:50),len=meters*scale;
   const y=height-14;
   path(14,y,14+len,y,'#a2b7af',1.5);path(14,y-5,14,y+1,'#a2b7af');path(14+len,y-5,14+len,y+1,'#a2b7af');
   font(11);label(meters+' m',21+len,y-2,'#a2b7af');
   label((small?map.name+'  ':'首层平面 · ')+'+Z '+map.axes[1],width-13,y-2,'#9fb6ad','right');
 }
 return {draw,supply,screenSize,color,positionLabel,relative,sample,samplePoints,oriented,orientPoint};
})();
