(()=>{
 const bridge=window.chrome?.webview;
 if(!bridge)return;
 let work=null;
 const chunk=12288,highWater=128*1024,lowWater=64*1024;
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
 // Only the pasted short-lived TURN credential is supplied to the browser's
 // ICE engine. Never pass it over the WebView bridge, in an invitation or in logs.
 let pendingRelay=null;
 function prepare(host,username,credential,only){
   pendingRelay=null;
   const parts=/^(?:turns:)?([a-z0-9.-]{1,253})(?::([0-9]{1,5}))?(?:\?transport=tcp)?$/i.exec(host);
   const validLabel=s=>/^[a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?$/i.test(s);
   if(!parts||!parts[1].includes('.')||!parts[1].split('.').every(validLabel)||
      !username||username.length>256||!credential||credential.length>512||
      /[\x00-\x1f\x7f]/.test(username+credential))return false;
   const port=Number(parts[2]||443);
   if(port<1||port>65535)return false;
   pendingRelay={only:!!only,server:{urls:'turns:'+parts[1].toLowerCase()+':'+port+'?transport=tcp',username,credential}};
   return true;
 }
 window.taclinkRoutes=Object.freeze({prepare,reset:()=>{pendingRelay=null}});
 function routeConfig(custom){
   const defaults=window.peerjs.util.defaultConfig;
   if(custom?.only)return {...defaults,iceServers:[custom.server],iceTransportPolicy:'relay'};
   const servers=defaults.iceServers.map(s=>{
      const urls=[s.urls].flat();
      const tcp=urls.filter(url=>/^turn:[^?]+$/i.test(url)).map(url=>url+'?transport=tcp');
      return tcp.length?{...s,urls:[...new Set([...urls,...tcp])]}:s;
   });
   return {...defaults,iceServers:custom?[custom.server,...servers]:servers,iceTransportPolicy:'all'};
 }
 function dropAttempt(w){
   clearTimeout(w.retry);clearTimeout(w.deadline);
   const p=w.peer;w.peer=null;
   const links=[...w.links.values()];w.links.clear();
   for(const item of links){
      clearTimeout(item.limit);clearTimeout(item.flushTimer);item.backlog.length=0;
      try{item.conn.close()}catch{}
   }
   try{p?.destroy()}catch{}
 }
 function finish(){
   const w=work;work=null;if(!w)return;
   clearInterval(w.routeTimer);dropAttempt(w);w.custom=null;
 }
 function step(w,n){
   if(w.serving||w!==work||w.terminal||n<=w.stage)return;
   w.stage=n;
   emit(w,'progress',{stage:n,retry:w.round>0});
 }
 function issue(w,reason){
   if(w!==work||w.terminal)return;
   w.terminal=true;
   emit(w,'error',{reason});dropAttempt(w);
 }
 function retryGuest(w){
   if(w!==work||w.terminal||w.serving||w.stage>=4||!w.peer)return;
   if(w.round===0){
     dropAttempt(w);w.round=1;w.stage=0;
     // Identify the failure of this attempt. A relay or an answer from the
     // abandoned connection cannot establish progress for the replacement.
     w.matched=w.answered=w.relay=w.relayError=false;step(w,1);
     w.retry=setTimeout(()=>{if(w===work&&!w.terminal)connect(w)},600);
     return;
   }
   const reason=!w.matched?'match-timeout':!w.answered?'host-timeout':
      w.custom?.only&&!w.relay?'custom-unavailable':w.relay?'channel-timeout':
      w.relayError?'relay-error':'no-relay';
   issue(w,reason);
 }
 function retire(w,key,grace=false){
    const item=w.links.get(key);
    if(!item)return;
    w.links.delete(key);clearTimeout(item.limit);clearTimeout(item.flushTimer);item.backlog.length=0;
    if(item.active)emit(w,'closed',{key});
    const close=()=>{try{item.conn.close()}catch{}};
    if(grace)setTimeout(close,125);else close();
    if(!item.active&&!w.serving)retryGuest(w);
 }
 // Accept at most one native credit window. Resume on bufferedamountlow,
 // including when the settings window is minimized and JS timers are throttled.
 function flush(w,key,item){
   if(w!==work||w.links.get(key)!==item)return;
   clearTimeout(item.flushTimer);
   const c=item.conn;
   try{
     while(item.backlog.length){
       if(!c.open){retire(w,key);return}
       if(c.dataChannel?.bufferedAmount>highWater){
         item.flushTimer=setTimeout(()=>flush(w,key,item),120);
         return;
       }
       const body=item.backlog.shift();
       const binary=atob(body),payload=new Uint8Array(binary.length);
       for(let i=0;i<binary.length;i++)payload[i]=binary.charCodeAt(i);
       c.send(payload.buffer);
       emit(w,'sent',{key});
     }
   }catch{retire(w,key)}
 }
 function attach(w,conn){
   if(!conn){if(!w.serving)retryGuest(w);return}
   if(w!==work||w.links.size>=8||!/^sc-[a-f0-9]{32}$/.test(conn.peer)||conn.serialization!=='raw'||
      !w.serving&&conn.peer!==w.target){conn.close();return}
   const key=++w.serial,item={active:false,conn,backlog:[]};
   w.links.set(key,item);
   const alive=()=>w===work&&w.links.get(key)===item;
   if(w.serving)item.limit=setTimeout(()=>retire(w,key),27000);
   else{
      const pc=conn.peerConnection;
      const answer=()=>{
         if(!alive()||!pc?.remoteDescription)return;
         w.answered=true;step(w,3);
      };
      answer();
      pc?.addEventListener('signalingstatechange',answer);
      pc?.addEventListener('icecandidate',event=>{
         if(alive()&&event.candidate?.type==='relay')w.relay=true;
      });
      pc?.addEventListener('icecandidateerror',event=>{
         if(alive()&&/^turns?:/i.test(event.url||''))w.relayError=true;
      });
   }
   conn.on('open',()=>{
     if(!alive()||item.active)return;
     item.active=true;clearTimeout(item.limit);
     if(conn.dataChannel){
        conn.dataChannel.bufferedAmountLowThreshold=lowWater;
        conn.dataChannel.addEventListener('bufferedamountlow',()=>flush(w,key,item));
     }
     if(!w.serving){clearTimeout(w.deadline);step(w,4)}
     emit(w,'open',{key});
   });
   conn.on('data',packet=>{
     if(!item.active||!alive())return;
     if(!(packet instanceof ArrayBuffer)||packet.byteLength<1||packet.byteLength>chunk){retire(w,key);return}
     const body=btoa(String.fromCharCode(...new Uint8Array(packet)));
     emit(w,'data',{key,body});
   });
   conn.on('error',()=>retire(w,key));
   conn.on('close',()=>retire(w,key));
 }
 function connect(w){
   try{
     const random=Array.from(crypto.getRandomValues(new Uint8Array(16)),i=>i.toString(16).padStart(2,'0')).join('');
     const p=w.peer=new Peer(w.serving?w.target:'sc-'+random,{secure:true,debug:0,config:routeConfig(w.custom)});
     const current=()=>work===w&&w.peer===p&&!w.terminal;
     let initial=true;
     if(!w.serving){
       step(w,1);
       w.deadline=setTimeout(()=>{if(current())retryGuest(w)},w.round?23000:17000);
     }
     p.on('open',()=>{
       if(!current())return;
       clearTimeout(w.retry);
       if(!initial){if(w.serving)emit(w,'online');return}
       initial=false;
       if(w.serving)emit(w,'listening');
       else{
         w.matched=true;step(w,2);
         try{attach(w,p.connect(w.target,{serialization:'raw',reliable:true}))}catch{retryGuest(w)}
       }
     });
     p.on('connection',conn=>{if(current()&&w.serving)attach(w,conn);else conn.close()});
     p.on('call',call=>call.close());
     p.on('disconnected',()=>{
        if(!current()||p.destroyed)return;
        if(!w.serving){if(w.stage<3)retryGuest(w);return}
        if(initial)return;
        emit(w,'reconnecting');
        clearTimeout(w.retry);
        const resume=()=>{
           if(!current()||p.destroyed||!p.disconnected)return;
           try{p.reconnect()}catch{}
           w.retry=setTimeout(resume,5000);
        };
        w.retry=setTimeout(resume,1800);
     });
     p.on('error',e=>{
        if(!current())return;
        const why=String(e.type||'network').slice(0,48);
        const network=['network','socket-error','socket-closed','server-error'].includes(why);
        if(!w.serving){
          if(why==='peer-unavailable'){issue(w,why);return}
          if(network&&w.stage>=3)return; // signaling loss need not end a negotiated data channel
          if(network||['webrtc','negotiation-failed','unavailable-id'].includes(why)){
            if(w.stage<4)retryGuest(w);
            return;
          }
        }else if(!initial){
          if(network&&!p.destroyed)return;
          if(['peer-unavailable','webrtc','negotiation-failed'].includes(why))return;
        }
        issue(w,why);
     });
     p.on('close',()=>{
        if(!current())return;
        if(!w.serving&&w.stage<4)retryGuest(w);
        else issue(w,'socket-closed');
     });
   }catch{issue(w,'browser-incompatible')}
 }
 function begin(m){
   finish();
   const w=work={peer:null,links:new Map(),serial:0,session:m.session,serving:m.serving,target:'sc-'+m.address,
     custom:pendingRelay,round:0,stage:0,matched:false,answered:false,terminal:false,relay:false,relayError:false};
   pendingRelay=null;
   w.routeTimer=setInterval(()=>routeInfo(w),4000);
   connect(w);
 }
 bridge.addEventListener('message',({data:m})=>{
    if(m.kind!=='rtc')return;
    if(m.eventName==='start'){begin(m);return}
    const w=work;
    if(!w||m.session!==w.session)return;
    if(m.eventName==='stop'){finish();return}
    if(m.eventName==='close'){retire(w,m.key,true);return}
    if(m.eventName!=='data')return;
    const item=w.links.get(m.key);
    if(!item?.active)return;
    if(item.backlog.length>=12){retire(w,m.key);return}
    item.backlog.push(m.body);
    if(item.backlog.length===1)flush(w,m.key,item);
 });
 window.addEventListener('pagehide',finish);
})();
