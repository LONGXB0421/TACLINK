(()=>{
 const bridge=window.chrome?.webview;
 if(!bridge)return;
 let work=null;
 const chunk=12288;
 const emit=(w,eventName,fields={})=>{
   if(w===work)bridge.postMessage({op:'rtc',session:w.session,eventName,...fields});
 };
 async function routeInfo(w){
   const node=document.getElementById('netRoute');
   if(work!==w||!node||node.hidden||!document.getElementById('netRoom')?.open)return;
   const items=[...w.links.values()].filter(c=>c.active);
   if(items.length===0){node.textContent=w.serving?'异地房间已就绪，等待队友加入。':'正在连接房主…';return}
   let measured=0,relayed=0,highest=0;
   for(const item of items){
      try{
        const data=await item.conn.peerConnection.getStats();
        let pair=null;
        data.forEach(s=>{if(s.type==='transport'&&s.selectedCandidatePairId)pair=data.get(s.selectedCandidatePairId)});
        if(!pair)data.forEach(s=>{if(s.type==='candidate-pair'&&s.nominated&&s.state==='succeeded')pair=s});
        if(!pair)continue;
        const local=data.get(pair.localCandidateId),other=data.get(pair.remoteCandidateId);
        if(!local||!other)continue;
        measured++;
        if(local.candidateType==='relay'||other.candidateType==='relay')relayed++;
        if(pair.currentRoundTripTime>0)highest=Math.max(highest,Math.max(1,Math.round(1000*pair.currentRoundTripTime)));
      }catch{}
   }
   if(work!==w)return;
   const path=!measured?'已建立加密连接':measured===1?(relayed?'中继连接':'直接连接'):'直连 '+(measured-relayed)+' 路 · 中继 '+relayed+' 路';
   node.textContent=path+(highest?' · '+(measured>1?'最高':'')+'往返 '+highest+' ms':'');
 }
 window.refreshRoute=()=>{if(work)routeInfo(work)};
 function finish(){
   const w=work;work=null;if(!w)return;
   clearInterval(w.routeTimer);
   clearTimeout(w.retry);
   for(const item of w.links.values()){
      clearTimeout(item.limit);
      try{item.conn.close()}catch{}
   }
   w.links.clear();
   try{w.peer.destroy()}catch{}
 }
 function retire(w,key,grace=false){
    const item=w.links.get(key);
    if(!item)return;
    w.links.delete(key);clearTimeout(item.limit);
    if(item.active)emit(w,'closed',{key});
    else if(!w.serving)emit(w,'error',{reason:'peer-unavailable'});
    const close=()=>{try{item.conn.close()}catch{}};
    if(grace)setTimeout(close,125);else close();
 }
 function attach(w,conn){
   if(w!==work||w.links.size>=8||!/^sc-[a-f0-9]{32}$/.test(conn.peer)||conn.serialization!=='raw'||
      !w.serving&&conn.peer!==w.target){conn.close();return}
   const key=++w.serial,item={active:false,conn};
   w.links.set(key,item);
   item.limit=setTimeout(()=>retire(w,key),23000);
   conn.on('open',()=>{
     if(w!==work||!w.links.has(key)||item.active)return;
     item.active=true;clearTimeout(item.limit);
     emit(w,'open',{key});
   });
   conn.on('data',packet=>{
     if(w!==work||!item.active||!w.links.has(key))return;
     if(!(packet instanceof ArrayBuffer)||packet.byteLength<1||packet.byteLength>chunk){retire(w,key);return}
     const body=btoa(String.fromCharCode(...new Uint8Array(packet)));
     emit(w,'data',{key,body});
   });
   conn.on('error',()=>retire(w,key));
   conn.on('close',()=>retire(w,key));
 }
 function begin(m){
   finish();
   const w=work={peer:null,links:new Map(),serial:0,session:m.session,serving:m.serving,target:'sc-'+m.address,initial:true,retries:0};
   try{
     const random=Array.from(crypto.getRandomValues(new Uint8Array(16)),i=>i.toString(16).padStart(2,'0')).join('');
     w.routeTimer=setInterval(()=>routeInfo(w),4000);
     const p=w.peer=new Peer(w.serving?w.target:'sc-'+random,{secure:true,debug:0});
     p.on('open',()=>{
       if(work!==w)return;
       clearTimeout(w.retry);w.retries=0;
       if(!w.initial){if(w.serving)emit(w,'online');return}
       w.initial=false;
       if(w.serving)emit(w,'listening');
       else attach(w,p.connect(w.target,{serialization:'raw',reliable:true}));
     });
     p.on('connection',conn=>{if(w.serving)attach(w,conn);else conn.close()});
     p.on('call',call=>call.close());
     p.on('disconnected',()=>{
        if(work!==w||p.destroyed||w.initial||!w.serving)return;
        emit(w,'reconnecting');
        clearTimeout(w.retry);
        const resume=()=>{
           if(work!==w||p.destroyed||!p.disconnected)return;
           try{p.reconnect()}catch{}
           w.retry=setTimeout(resume,5000);
        };
        w.retry=setTimeout(resume,1800);
     });
     p.on('error',e=>{
        if(work!==w)return;
        const why=String(e.type||'network').slice(0,48);
        if(!w.initial&&(why==='network'||why==='socket-error'||why==='socket-closed')&&!p.destroyed)return;
        if(w.serving&&!w.initial&&['peer-unavailable','webrtc','negotiation-failed'].includes(why))return;
        emit(w,'error',{reason:why});
     });
     p.on('close',()=>{if(work===w)emit(w,'error',{reason:'socket-closed'})});
   }catch{emit(w,'error',{reason:'browser-incompatible'})}
 }
 bridge.addEventListener('message',({data:m})=>{
    if(m.kind!=='rtc')return;
    if(m.eventName==='start'){begin(m);return}
    const w=work;
    if(!w||m.session!==w.session)return;
    if(m.eventName==='stop'){finish();return}
    if(m.eventName==='close'){retire(w,m.key,true);return}
    if(m.eventName!=='data')return;
    try{
       const c=w.links.get(m.key)?.conn;
       if(!c?.open||c.dataChannel?.bufferedAmount>512000){retire(w,m.key);return}
       const payload=Uint8Array.from(atob(m.body),v=>v.charCodeAt(0));
       c.send(payload.buffer);
    }catch{retire(w,m.key)}
    finally{emit(w,'sent')}
 });
 window.addEventListener('pagehide',finish);
})();
