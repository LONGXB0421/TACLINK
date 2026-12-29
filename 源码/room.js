// 这里演示单个页面的界面状态，既不是联网房间，也不会保存密码。
function setRoomMessage(text,bad=false){
 txt('roomFeedback',text);$('roomFeedback').classList.toggle('error',bad);
}
function roomView(page){
 for(const el of document.querySelectorAll('[data-room]')){
  el.setAttribute('aria-pressed',String(el.dataset.room===page));
  $(el.dataset.room).hidden=el.dataset.room!==page;
 }
 $('joinPass').value='';$('newPass').value='';$('passChange').value='';
 if(page==='join'){$('joinCode').value=room.code;$('joinName').value='队友'+room.people.length}
 setRoomMessage('');
}
function roomUI(){
 txt('roomTitle',room.title+' · '+room.people.length+'/5');
 txt('roomName',room.title+' · '+room.code);txt('roomDetails',room.locked?'已锁定':room.password?'有密码':'无密码');
 $('lock').checked=room.locked;
 $('members').replaceChildren();
 room.people.forEach((p,i)=>{
   const li=document.createElement('li');li.className='split';
   const name=document.createElement('span');name.textContent=p;li.append(name);
   if(i===0){const mark=document.createElement('small');mark.textContent='房主';li.append(mark)}
   else{
    const btn=document.createElement('button');btn.className='smallbtn';btn.textContent='移出';
    btn.setAttribute('aria-label','移出 '+p);
    btn.addEventListener('click',()=>{room.people.splice(i,1);peerN=0;roomUI();setRoomMessage('已移出 '+p)});
    li.append(btn);
   }
   $('members').append(li);
 });
}
function clearRoom(){
 feed=[];chosen=null;paused=false;unseen=0;peerN=0;hidden=true;voiceAt=-1e5;
 clearTimeout(autoId);clearTimeout(flashId);$('flash').hidden=true;$('liveHelp').hidden=false;
 showFull(false);display();moves=[{pos,time:performance.now()-1000}];
}
$('roomBtn').addEventListener('click',()=>{
 bindName='';drawKeys();keyInfo();roomUI();roomView('manage');$('rooms').showModal();
});
$('closeRoom').addEventListener('click',()=>$('rooms').close());
$('rooms').addEventListener('close',()=>{roomView('manage')});
for(const b of document.querySelectorAll('[data-room]'))b.addEventListener('click',()=>roomView(b.dataset.room));
$('lock').addEventListener('change',()=>{
 room.locked=$('lock').checked;roomUI();setRoomMessage(room.locked?'已暂停加入。':'已恢复加入。');
});
$('passForm').addEventListener('submit',e=>{
 e.preventDefault();
 room.password=$('passChange').value;$('passChange').value='';roomUI();
 setRoomMessage(room.password?'已更新测试密码，新成员需验证。':'已取消房间密码。');
});
$('create').addEventListener('submit',e=>{
 e.preventDefault();
 const title=$('newName').value.trim();
 if(!title){setRoomMessage('请填写房间名。',true);return}
 const code=String(100000+Math.floor(Math.random()*900000));
 room={title,people:['我'],code,password:$('newPass').value,locked:false};
 clearRoom();roomUI();roomView('manage');setRoomMessage('本机已创建 '+code+' 号房，可用「模拟加入」测试密码。');
});
$('join').addEventListener('submit',e=>{
 e.preventDefault();
 const name=$('joinName').value.trim(),pass=$('joinPass').value;
 $('joinPass').value='';
 if($('joinCode').value.trim()!==room.code){setRoomMessage('当前页面没有这个房间。',true);return}
 if(room.locked){setRoomMessage('房间已锁定，暂时不能加入。',true);return}
 if(room.people.length>=5){setRoomMessage('模拟房间已满。',true);return}
 if(room.password!==pass){setRoomMessage('密码不正确，未加入。',true);return}
 if(!name||room.people.includes(name)){setRoomMessage('昵称不能为空或与其他人重复。',true);return}
 room.people.push(name);roomUI();roomView('manage');setRoomMessage(name+' 已加入。关闭后可以模拟队友发图。');
});
function loadExercise(){
 if(!window.chrome?.webview)$('duration').value='3';
 paint($('live'),pos);appearance();drawKeys();if(!window.chrome?.webview)roomUI();
 const then=performance.now();
 addFrame({user:'阿澈',type:'队友',point:anchor('angle',1),at:then-65000});
 addFrame({user:'大熊',type:'队友',point:anchor('front',7),at:then-16300});
 addFrame({user:'阿澈',type:'队友',point:anchor('a',2),at:then-7500});
 addFrame({user:'大熊',type:'队友',point:anchor('angle',6),at:then-300});
 switchPanel(!window.chrome?.webview&&location.hash!=='#settings');
}
if(!window.chrome?.webview)loadExercise();
else{
 $('duration').value='3';appearance();drawKeys();switchPanel(false);
}
