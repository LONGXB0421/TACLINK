// 本机绘制的地标坐标图。所有地图采用相同坐标轴，不推断方位、实际楼层或可通行路线。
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
 function draw(canvas,map,players,mine,near,small=false){
   const width=canvas.clientWidth,height=canvas.clientHeight;
   if(width<40||height<40||!map)return;
   const ratio=Math.min(2,window.devicePixelRatio||1);
   if(canvas.width!==Math.round(width*ratio)||canvas.height!==Math.round(height*ratio)){
    canvas.width=Math.round(width*ratio);canvas.height=Math.round(height*ratio);
   }
   const g=canvas.getContext('2d');
   g.setTransform(ratio,0,0,ratio,0,0);g.fillStyle='#111a19';g.fillRect(0,0,width,height);
   const left=small?25:Math.min(63,width*.12),top=small?16:48,bottom=small?26:42;
   const [xmin,xmax,zmin,zmax]=map.bounds;
   const flat=players.map(p=>p.x),deep=players.map(p=>p.z);
   let a=xmin,b=xmax,c=zmin,d=zmax;
   if(near&&players.length){
     const margin=Math.max(6,Math.min(36,(xmax-xmin)*.1));
     a=Math.min(...flat)-margin;b=Math.max(...flat)+margin;c=Math.min(...deep)-margin;d=Math.max(...deep)+margin;
   }
   const scale=Math.min((width-2*left)/(b-a),(height-top-bottom)/(d-c));
   const px=x=>(x-(a+b)/2)*scale+width/2,pz=z=>(height+top-bottom)/2-(z-(c+d)/2)*scale;
   const space=n=>[.5,1,2,5,10,20,25,50,100,200,250,500,1000,2000].find(i=>i*scale>=n)||2000;
   const unit=space(small?24:45);
   function path(x,y,s,t,color,weight=1){g.strokeStyle=color;g.lineWidth=weight;g.beginPath();g.moveTo(x,y);g.lineTo(s,t);g.stroke()}
   function circle(x,y,r,color,outline,size=1){g.beginPath();g.arc(x,y,r,0,Math.PI*2);if(color){g.fillStyle=color;g.fill()}if(outline){g.lineWidth=size;g.strokeStyle=outline;g.stroke()}}
   const font=(size,bold=false)=>{g.font=(bold?'600 ':'')+size+'px "Microsoft YaHei UI", sans-serif';g.textBaseline='middle'};
   function label(t,x,y,ink,align='left'){g.strokeStyle='#111a19';g.lineWidth=3.5;g.lineJoin='round';g.textAlign=align;g.strokeText(t,x,y);g.fillStyle=ink;g.fillText(t,x,y)}
   const x0=Math.floor((a-width/scale)/unit)*unit,z0=Math.floor((c-height/scale)/unit)*unit;
   for(let i=0;i<100;i++){
     const x=x0+i*unit,z=z0+i*unit,r=Math.round(px(x))+.5,s=Math.round(pz(z))+.5;
     if(r>=0&&r<=width)path(r,0,r,height,x===0?'#3c5750':'#20302c');
     if(s>=0&&s<=height)path(0,s,width,s,z===0?'#3c5750':'#20302c');
   }
   g.strokeStyle='#46635b';g.lineWidth=1;g.setLineDash([5,6]);
   g.strokeRect(px(xmin),pz(zmax),(xmax-xmin)*scale,(zmax-zmin)*scale);g.setLineDash([]);
   const occupied=small?[]:[[0,0,110,46],[width-146,0,148,54]];
   occupied.push([0,height-31,width,31]);
   const overlaps=(x,y,w,h)=>occupied.some(([ox,oy,ow,oh])=>x<ox+ow&&x+w>ox&&y<oy+oh&&y+h>oy);
   const dots=players.map(p=>({...p,sx:px(p.x),sy:pz(p.z)}));
   for(let p of dots)occupied.push([p.sx-12,p.sy-12,24,24]);
   const names=[];
   for(let p of dots){
     const ink=color(p.id,mine),t=p.id===mine?'我':p.nick;
     const title=t.length>(small?4:7)?t.slice(0,small?3:6)+'…':t;
     font(small?11:13,true);const tw=g.measureText(title).width+10;
     const candidates=[[13,-10],[-tw-13,-10],[-tw/2,16],[-tw/2,-36],[15,18],[-tw-15,18],[13,-40],[-tw-13,-40]];
     let rect=null;
     for(const [dx,dy] of candidates){
       const x=Math.round(p.sx+dx),y=Math.round(p.sy+dy);
       if(x>2&&y>1&&x+tw<width-1&&y<height-21&&!overlaps(x,y,tw,20)){rect=[x,y,tw,20];occupied.push(rect);break}
     }
     if(rect)names.push({rect,p,title,ink});
   }
   font(small?10:12);
   for(const [title,x,z] of map.pts){
     const sx=px(x),sy=pz(z),w=g.measureText(title).width;
     if(sx<4||sx>width-4||sy<3||sy>height-5)continue;
     if(!overlaps(sx-3,sy-3,6,6)){circle(sx,sy,2.4,'#718b81')}
     const y=sy-13,x1=sx-w/2;
     if(x1<2||y<10||x1+w>width-3||overlaps(x1-5,y-10,w+10,24))continue;
     occupied.push([x1-5,y-10,w+10,24]);label(title,sx,y,'#92aaa1','center');
   }
   for(const {rect:[x,y,w],p,title,ink} of names){
     const old=performance.now()-p.stamp>=15000;
     g.globalAlpha=old?.65:1;
     path(p.sx,p.sy,x+w/2,y+10,ink+'90');
     g.fillStyle='#0b1211f7';g.fillRect(x,y,w,20);font(small?11:13,true);label(title,x+w/2,y+10,ink,'center');
     g.globalAlpha=1;
   }
   for(const p of dots){
     const x=p.sx,y=p.sy,ink=color(p.id,mine);
     const old=performance.now()-p.stamp>=15000;
     g.save();g.translate(x,y);g.globalAlpha=old?.55:1;
     if(p.yaw!=null){
       g.rotate(p.yaw*Math.PI/180);
       const r=small?25:42;
       const cone=g.createRadialGradient(0,0,6,0,0,r);cone.addColorStop(0,ink+'60');cone.addColorStop(1,ink+'08');
       g.beginPath();g.moveTo(0,0);g.arc(0,0,r,-2.12,-1.02);g.closePath();g.fillStyle=cone;g.fill();
       g.fillStyle=ink;g.beginPath();g.moveTo(0,-16);g.lineTo(-5,-9);g.lineTo(5,-9);g.fill();
     }
     circle(0,0,10,'#091210cc',ink+'99',1.2);circle(0,0,5.5,ink);
     if(p.id===mine)circle(0,0,2.2,'#162120');
     g.restore();
   }
   const meters=space(small?28:50),len=meters*scale;
   const y=height-14;
   path(14,y,14+len,y,'#a2b7af',1.5);path(14,y-5,14,y+1,'#a2b7af');path(14+len,y-5,14+len,y+1,'#a2b7af');
   font(11);label(meters+' m',21+len,y-2,'#a2b7af');
   label(small?map.name:'地标示意 · 非楼层图',width-13,y-2,'#9fb6ad','right');
 }
 return {draw,color,positionLabel,relative};
})();
