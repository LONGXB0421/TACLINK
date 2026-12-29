// 独立绘制的厂区，用两台已知位置的虚拟相机演示同一地标的视差。
// 坐标仅在本页内部存在。正 Z 轴指向厂房，Y 轴向上。
const Yard = (() => {
  const W = 1280, H = 800, PI = Math.PI, rad = PI / 180;
  const bays = [-8.4, -2.8, 2.8, 8.4];
  const targets = [10.2, 6.2].flatMap((y, row) => bays.map((x,i) => ({
    x, y, z: 32, id:row*4+i, level:3-row,
    name:['蓝门','红门','白门','装卸台'][i]+'上方 · '+['三楼','二楼'][row]+'窗'
  })));
  const cams = {
    a:{x:-16,z:2,y:1.72,dir:33.5},
    angle:{x:18,z:4,y:1.72,dir:-43},
    front:{x:1,z:-1,y:1.72,dir:-2},
    back:{x:18,z:4,y:1.72,dir:130},
    wall:{x:18,z:4,y:1.72,dir:-43,wall:true}
  };
  function projector(cam){
    const c = Math.cos(cam.dir*rad), s = Math.sin(cam.dir*rad), f = cam.f || 995;
    return (x,y,z) => {
      const dx=x-cam.x,dz=z-cam.z,side=dx*c-dz*s,depth=dx*s+dz*c;
      const phi = Math.atan2(side,depth);
      const d = Math.max(0.08,depth);
      return {x: W/2+f*side/d, y:H*.657-f*(y-cam.y)/d,depth,phi};
    };
  }
  function visibility(cam,t){
    const p=projector(cam)(t.x,t.y,t.z);
    if(p.depth<=0 || p.x<0 || p.x>W || p.y<0 || p.y>H)
      return {p, status:'away', turn:p.phi<0?'左':'右'};
    // 实验中的遮挡物是一整面靠近 B 的围挡
    if (cam.wall) return {p,status:'blocked'};
    return {p,status:'visible'};
  }
  function rng(seed){
    return ()=>{seed=(seed*1664525+1013904223)>>>0; return seed/4294967296};
  }
  function draw(canvas,cam,scale=1){
    canvas.width=W*scale;canvas.height=H*scale;
    const ctx=canvas.getContext('2d'), r=rng(1094), P=projector(cam);
    ctx.scale(scale,scale);
    const rev=cam===cams.back, y0=H*.657;
    const R=(x,y,w,h,fill)=>{ctx.fillStyle=fill;ctx.fillRect(x,y,w,h)};
    function stroke(a,b,clr,w=1){
      ctx.strokeStyle=clr;ctx.lineWidth=w;ctx.beginPath();ctx.moveTo(a.x,a.y);ctx.lineTo(b.x,b.y);ctx.stroke();
    }
    function poly(pts,fill,lineColor,lw=1){
      if(pts.some(p=>p.depth!==undefined&&p.depth<=0.05)) return;
      ctx.beginPath();ctx.moveTo(pts[0].x,pts[0].y);
      for(let i=1;i<pts.length;i++)ctx.lineTo(pts[i].x,pts[i].y);
      ctx.closePath(); if(fill){ctx.fillStyle=fill;ctx.fill()}
      if(lineColor){ctx.lineWidth=lw;ctx.strokeStyle=lineColor;ctx.stroke()}
    }
    const flat=(pts,f,cl,w)=>poly(pts.map(([x,y])=>({x,y})),f,cl,w);
    const seg=(x,y,u,v,clr,w=1)=>stroke({x,y},{x:u,y:v},clr,w);
    const q=(a,b,c,d,fill,cl,lw)=>poly([P(...a),P(...b),P(...c),P(...d)],fill,cl,lw);
    const panel=(x1,x2,y1,y2,z,color,cl,lw)=>q([x1,y1,z],[x2,y1,z],[x2,y2,z],[x1,y2,z],color,cl,lw);
    const side=(x,z1,z2,y1,y2,color,cl,lw)=>q([x,y1,z1],[x,y1,z2],[x,y2,z2],[x,y2,z1],color,cl,lw);
    const line=(a,b,c,w=1)=>{const s=P(...a),t=P(...b);if(s.depth>0&&t.depth>0)stroke(s,t,c,w)};
    function grad(x,y,u,v,cols){
      const g=ctx.createLinearGradient(x,y,u,v);
      cols.forEach(([p,c])=>g.addColorStop(p,c));return g;
    }
    R(0,0,W,H,grad(0,0,0,y0,[[0,'#7f9fa8'],[.48,'#c3cdc4'],[1,'#edddbc']]));
    for(let i=0;i<62;i++){
      const x=r()*1400, y=40+r()*270, w=80+r()*300;
      const cl=grad(x-w,y,x+w,y,[[0,'#f9efe000'],[.5,'#fff2d835'],[1,'#f9efe000']]);
      flat([[x-w,y],[x-.2*w,y-12-r()*24],[x+.1*w,y-10],[x+.45*w,y-24],[x+w,y+2],[x-w*.6,y+14]],cl);
    }
    for(let n=0;n<3;n++){
      let hills=[[-30,y0]];
      for(let i=-1;i<68;i++)hills.push([i*20,359+32*n+Math.sin(i*.21+n)*31+Math.cos(i*.085+n)*47-r()*16]);
      hills.push([W+100,y0+30]);
      flat(hills,['#9daea5','#829994','#687f78'][n]);
    }
    function fir(x,base,h,color){
      R(x-h*.012,base-h*.8,h*.024,h*.85,color);
      const b=[];
      for(let k=0;k<9;k++){
        const w=(k+1)*h*.021;
        b.push([x-w*(.8+.38*r()),base-h+h*(k+1)*.095],[x-w*.43,base-h+h*(k+.76)*.095]);
      }
      flat([[x,base-h],...b,...b.slice().reverse().map(([u,v])=>[2*x-u,v+r()*3])],color);
    }
    for(let i=0;i<150;i++)fir(r()*W,535,50+r()*150,['#526862','#697d70','#59736b'][i%3]);
    R(0,y0-5,W,H-y0+5,grad(0,y0,0,H,[[0,'#a6987c'],[.35,'#8c8977'],[1,'#54594f']]));
    for(let i=0;i<820;i++){
      const x=r()*W, y=530+270*r(), scale=(y-470)/210;
      flat([[x,y],[x+25*scale*r(),y+scale*2],[x+80*scale*r(),y-scale]],i%3?'#383a322b':'#e6d9b733');
    }
    // 天际线和远处的塔吊
    function stack(x,y,h){
      const w=h*.066;
      flat([[x-w,y],[x-w*.45,y-h],[x+w*.45,y-h],[x+w,y]],'#a05940');
      for(let i=0;i<3;i++){
        const k=i*.20+.10,t=w*(.45+k*.55);
        flat([[x-t,y-h+h*k],[x+t,y-h+h*k],[x+t*1.1,y-h+h*(k+.09)],[x-t*1.1,y-h+h*(k+.09)]],'#d5c9aa');
      }
      R(x-w*.55,y-h-3,w*1.1,6,'#594b42');
      flat([[x-w*.45,y-h],[x-w*.06,y-h],[x,y],[x-w,y]],'#373f443a');
    }
    function crane(x,y,s,flip){
      ctx.save();ctx.translate(x,y);ctx.scale(flip?-s:s,s);
      const dark='#654e32', b='#d59a3e';
      for(let i=0;i<12;i++){
        seg(0,-i*28,22,-(i+1)*28,dark,3);
        seg(22,-i*28,0,-(i+1)*28,b,3);
        seg(0,-i*28,22,-i*28,b,3);
      }
      R(-2,-340,5,340,dark);R(19,-340,5,340,b);
      flat([[-6,-342],[11,-405],[28,-342]],null,dark,4);
      seg(11,-405,-250,-341,dark,2);seg(11,-405,103,-341,dark,2);
      R(-260,-345,374,5,dark);R(-260,-330,374,5,b);
      for(let i=0;i<18;i++)seg(-260+i*20,i%2?-345:-329,-240+i*20,i%2?-329:-345,b,4);
      R(82,-329,32,30,'#796039');R(-29,-325,27,34,'#ae742d');R(-27,-321,20,17,'#384344');
      seg(-180,-330,-180,-253,dark,1.5);seg(-174,-330,-174,-253,dark,1.5);
      R(-181,-256,8,13,dark);ctx.restore();
    }
    const shift=rev?860:cam===cams.a?1008:cam===cams.front?190:128;
    stack(rev?230:shift+68,533,331);stack(rev?295:shift+125,533,254);
    crane(shift,532,rev?1.07:1.12,cam!==cams.a);
    for(let i=0;i<20;i++)fir(r()*W,548,66+r()*148,['#344e48','#3b5347','#495e4b'][i%3]);
    function depot(x,y,w,h,col){
      flat([[x,y],[x,y-h],[x+w*.5,y-h-37],[x+w,y-h],[x+w,y]],col);
      R(x,y-h,w,9,'#263e40');
      for(let i=x+7;i<x+w-8;i+=14)R(i,y-h+10,3,h-10,'#bcc0a01c');
      for(let i=0;i<3;i++){R(x+15+i*(w-19)/3,y-h+25,w/4,32,'#2e4240');R(x+15+i*(w-19)/3,y-h+25,w/4,5,'#839589')}
    }
    depot(-36,555,370,150,'#546562');depot(876,555,490,118,'#686859');
    if(rev)depot(386,565,470,201,'#9e7050');
    // No game assets. These roads and silhouettes only belong to the demonstration.
    function pole(x,y,h,dir){
      const top=y-h;
      flat([[x-7,y],[x-4,top],[x+4,top],[x+7,y]],'#3a423a');
      seg(x,top+50,x+dir*59,top+12,'#364139',6);seg(x,top+12,x+dir*71,top+12,'#364139',5);
      R(x+dir*67-16,top+12,36,9,'#273635');
      for(let j=0;j<2;j++){ctx.beginPath();ctx.moveTo(x,top+28+j*14);
        ctx.bezierCurveTo(x+dir*170,top+135+j*15,x+dir*500,top+145+j*13,x+dir*850,top+91+j*14);
        ctx.strokeStyle='#3b4748b9';ctx.lineWidth=2.2;ctx.stroke()}
    }
    pole(cam===cams.a?1180:61,578,435,cam===cams.a?-1:1);
    flat([[-50,600],[914,551],[1400,580],[1400,628],[330,597]],'#3839354f');
    if(!rev) {
      // 阴影、地面引导线和窗前的厂房
      q([-12,0,32],[12,0,32],[14,0,26],[-10,0,26],'#30352e89');
      for(let x=-12;x<=12;x+=6){
        for(let z=12;z<30;z+=4)q([x,0,z],[x+.10,0,z],[x+.10,0,z+2],[x,0,z+2],'#e0c6819a');
      }
      panel(-10,-5,12,14.22,36,'#5e6a5e');panel(-10.3,-4.7,14.1,14.4,36,'#353e37');
      panel(5.5,8,12,14.8,34,'#667067');panel(5.3,8.2,14.72,15.1,34,'#3e4338');
      line([-8,12,36],[-8,16.7,36],'#414c47',3);line([-9,16,36],[-7,16,36],'#414c47',2);
      for(let i=0;i<2;i++){
        const x=i?-11.8:11.8, dx=x>0?1:-1;
        if(cam.x*dx>11.8){
          side(x,32,48,0,12.7,'#62645a');
          side(x,32,48,.15,3.75,'#384b4a');
          for(let z=32;z<48;z+=.4)side(x,z,z+.09,4,12.7,'#c4b89b29');
          for(let y=4;y<13;y+=4)side(x,32,48,y-.16,y+.13,'#3f473f');
          for(let z=33;z<47;z+=3)side(x,z,z+1.8,9.5,10.9,'#2f3b38');
        }
      }
      panel(-11.8,11.8,0,12.7,32,'#b2a78b');
      panel(-11.8,11.8,4,12.6,32,grad(0,120,0,560,[[0,'#9f9580'],[.5,'#c0af8e'],[1,'#968a76']]));
      for(let i=0;i<95;i++){const x=-11.8+i*.248;
        panel(x,x+.042,4.1,12.56,32,'#53453442');panel(x+.042,x+.072,4.1,12.56,32,'#eaddb03b')}
      for(let i=0;i<72;i++){const x=-11.6+r()*23.2;
        panel(x,x+.03+r()*.12,12.5-r()*3.1,12.5,32,'#5f503a27')}
      panel(-11.8,11.8,0,4,32,'#666a59');
      for(const h of [4.05,8.1,12.52]){
        panel(-12,12,h-.19,h+.1,32,'#444941');
        panel(-12,12,h+.07,h+.18,32,'#cbc3a0');
        panel(-11.8,11.8,h-.37,h-.19,32,'#36322668');
      }
      for(let i=-2;i<=2;i++){
        const x=i*5.62;
        panel(x-.23,x+.23,0,12.4,32,'#847764');
        panel(x-.23,x-.15,0,12.4,32,'#d1bd99');
      }
      for(let i=0;i<4;i++){
        const x=bays[i],col=['#345c6f','#aa4834','#b6b5a1','#43473c'][i];
        panel(x-2.12,x+2.12,.01,3.64,32,'#383c31');
        panel(x-1.94,x+1.94,.01,3.46,32,col);
        for(let j=0;j<13;j++)panel(x-1.92,x+1.92,.18+j*.25,.226+j*.25,32,'#1d28282e');
        panel(x-.04,x+.04,.1,3.46,32,'#1c28284a');
        panel(x-2.13,x+2.13,3.56,3.77,32,'#252e2a');
        if(i===3)panel(x-1.9,x+1.9,0,2.94,32,'#1d2e2e');
      }
      // 每扇窗所在的是同一个墙面。窗格和窗框按透视逐点绘制。
      targets.forEach(({x,y,id})=>{
        panel(x-1.79,x+1.79,y-1.23,y+1.25,32,'#d7c5a4');
        panel(x-1.73,x+1.73,y-1.17,y+1.22,32,'#282f2c');
        for(let j=0;j<3;j++){
          const xx=x-1.57+j*1.06;
          panel(xx,xx+.96,y-.99,y+1.06,32,['#364b4c','#263b3e','#435858','#324343'][(id+j)%4]);
          panel(xx,xx+.96,y+.4,y+1.04,32,'#738e899e');
          panel(xx,xx+.96,y+.34,y+.42,32,'#212f30');
          q([xx,y+.96,32],[xx+.5,y+.96,32],[xx+.95,y+.15,32],[xx+.95,y-.47,32],'#c7d9c31a');
          if((j+2*id)%6===1)panel(xx,xx+.97,y-.98,y+.33,32,'#1c292a');
        }
        panel(x-1.9,x+1.92,y-1.25,y-1.08,32,'#6e6554');
        panel(x-1.9,x+1.92,y-1.12,y-1.03,32,'#dfcbab');
        panel(x-1.79,x+1.79,y-1.42,y-1.25,32,'#433e305c');
      });
      // 固定参照物，亮黄检修梯和楼顶识别牌
      for(let y=.8;y<13.4;y+=.45)line([-.41,y,31.76],[.41,y,31.76],'#7d5619',3.5);
      for(let x of [-.46,.46]){
        line([x,.5,31.76],[x,13.68,31.76],'#3c3421',6.2);
        line([x,.5,31.76],[x,13.68,31.76],'#ffbf32',4.3);
      }
      for(let y=3;y<13;y+=1.42)line([-.52,y,31.73],[.52,y,31.73],'#fec452',4);
      panel(-4,0,12.65,14.6,32,'#2d4748');
      panel(-4,-3.7,12.65,14.6,32,'#eeb24a');
      const sign=P(-2,13.58,32);
      ctx.save();ctx.fillStyle='#efe5ca';ctx.textAlign='center';ctx.textBaseline='middle';
      ctx.font='900 '+Math.round(1.7*(cam.f||995)/sign.depth)+'px Arial';ctx.fillText('07',sign.x,sign.y);ctx.restore();
    }
    function container(x,y,w,h,color){
      R(x,y,w,h,color);R(x,y,w,6,'#fbefd74d');R(x,y+h-8,w,8,'#212b25a1');
      for(let i=12;i<w-8;i+=w/14){
        R(x+i,y+8,w/30,h-18,'#241f1842');R(x+i+3,y+8,2,h-18,'#faf5df2b')
      }
      R(x+w*.72,y+h*.14,w*.18,h*.20,'#c2c5b7');
      R(x+w*.75,y+h*.17,w*.12,h*.05,'#474b40');
      flat([[x,y+h],[x+w,y+h],[x+w+90,y+h+21],[x+70,y+h+21]],'#1927214f');
    }
    if(cam===cams.a){container(947,427,365,199,'#91482e');container(1039,302,310,124,'#435e59')}
    else if(rev){container(94,458,330,158,'#7c452e');container(809,476,350,138,'#42585a')}
    else if(cam===cams.front){container(-144,471,374,157,'#406265');container(1063,492,368,114,'#8f472b')}
    else {container(-50,432,402,195,'#894830');container(4,306,310,126,'#395759')}
    function barrier(x,y,w,h){
      flat([[x,y],[x+w,y],[x+w+14,y+h],[x-14,y+h]],'#8b897b');
      flat([[x,y],[x+w,y],[x+w+12,y+8],[x-6,y+8]],'#c4bfa7');
      flat([[x-7,y+h*.48],[x+w+6,y+h*.48],[x+w+14,y+h],[x-14,y+h]],'#626358');
      for(let xx=x+15;xx<x+w-40;xx+=56){
        flat([[xx,y+12],[xx+25,y+12],[xx+9,y+h*.48],[xx-16,y+h*.48]],'#cab15f')
      }
      R(x-16,y+h-3,w+33,9,'#2b3630bd');
    }
    barrier(-24,602,301,95);barrier(1083,636,285,108);
    if(cam.wall){
      flat([[274,62],[1350,9],[1370,806],[238,806]],'#3e514e');
      for(let i=0;i<22;i++){
        const x=272+i*51, top=66-i*2.45;
        flat([[x,top],[x+12,top],[x-8,800],[x-21,800]],'#2c3a38');
        flat([[x+12,top],[x+17,top],[x-3,800],[x-8,800]],'#779085');
      }
      flat([[261,61],[1320,7],[1320,26],[258,80]],'#253331');
      flat([[239,568],[1294,525],[1294,541],[239,586]],'#23312d');
      barrier(324,608,447,136);
    }
    for(let i=0;i<205;i++){
      const x=r()*W, y=660+r()*155;
      if(x>275&&x<1050)continue;
      seg(x,y,x+20*r()-13,y-60*r(),['#787545','#443f2a','#9b9157','#333722'][i%4],1+r()*3);
    }
    const vignette=ctx.createRadialGradient(635,359,248,635,359,831);
    vignette.addColorStop(0,'#161d1500');vignette.addColorStop(1,'#0b1716a1');
    R(0,0,W,H,vignette);
    // 固定噪点令模拟画面在不同像素密度下仍有纹理
    for(let i=0;i<27000;i++)R(r()*W,r()*H,1.3,1.3,i%2?'#f9efd410':'#141b1813');
  }
  return { W,H,cams,targets,draw,visibility,projector };
})();
