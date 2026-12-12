let helpOpen=false,helpContext='',guestTicket=null,helpBusy=false,helpPoll=false,helpPending=false,helpKey='',pendingMessage=null;
function syncGuestSupportContext(s){
 const key=(s.room||'')+':'+(s.active?.id||'idle');
 if(helpContext&&key!==helpContext){helpOpen=false;guestTicket=null;helpKey='';pendingMessage=null;$('guestSupport').classList.add('hidden');$('guestChat').replaceChildren();$('guestText').value=''}
 helpContext=key;
}
function drawSupport(){
 show('guestSupport',helpOpen);if(!helpOpen)return;
 const t=guestTicket;show('supportReasons',!t||t.state!=='Open');show('guestReply',!!t&&t.state==='Open');
 $('supportStatus').textContent=t?(t.state==='Open'?'Đã kết nối hỗ trợ với Master':'Yêu cầu đã đóng'):'Chọn nội dung cần trợ giúp';
 const key=t?t.id+':'+t.updated+':'+t.state:'none';if(key===helpKey)return;helpKey=key;
 $('guestChat').replaceChildren(...(t?.messages||[]).map(m=>{const p=document.createElement('p');p.className='chatBubble';p.dataset.sender=m.sender==='Admin'?'admin':'guest';p.textContent=(m.sender==='Admin'?'Admin':'Bạn')+': '+m.text;return p}));
}
async function pollGuestSupport(){
 if(!helpOpen)return;if(helpPoll||helpBusy){helpPending=true;return}helpPoll=true;const ctx=helpContext;
 try{const r=await api('/api/client/support');if(ctx!==helpContext||!helpOpen)return;guestTicket=r.ticket;drawSupport()}
 catch(e){if(ctx===helpContext)$('supportStatus').textContent='Chưa liên lạc được Master. Vui lòng thử lại.'}finally{helpPoll=false;if(helpPending){helpPending=false;queueMicrotask(pollGuestSupport)}}
}
$('guestHelp').onclick=()=>{helpOpen=true;drawSupport();pollGuestSupport()};
document.querySelectorAll('[data-reason]').forEach(b=>b.onclick=async()=>{if(helpBusy)return;helpBusy=true;const ctx=helpContext;try{const t=await api('/api/client/support/open',{reason:b.dataset.reason});if(ctx===helpContext){guestTicket=t;drawSupport()}}catch(e){if(ctx===helpContext)$('supportStatus').textContent='Chưa gửi được yêu cầu: '+e.message}finally{helpBusy=false;if(helpPending){helpPending=false;queueMicrotask(pollGuestSupport)}}});
$('guestReply').onsubmit=async e=>{e.preventDefault();if(helpBusy)return;const text=$('guestText').value.trim();if(!text)return;helpBusy=true;const ctx=helpContext;try{if(!pendingMessage||pendingMessage.text!==text)pendingMessage={id:crypto.randomUUID(),text};const t=await api('/api/client/support/message',pendingMessage);if(ctx===helpContext){guestTicket=t;pendingMessage=null;$('guestText').value='';drawSupport()}}catch(e){if(ctx===helpContext)$('supportStatus').textContent='Tin nhắn chưa được xác nhận. Có thể gửi lại.'}finally{helpBusy=false;if(helpPending){helpPending=false;queueMicrotask(pollGuestSupport)}}};
$('guestCloseSupport').onclick=async()=>{if(helpBusy)return;helpBusy=true;try{await api('/api/client/support/close',{})}catch{}finally{helpOpen=false;guestTicket=null;pendingMessage=null;helpKey='';$('guestText').value='';drawSupport();helpBusy=false}};
// Updates are delivered by the shared Client realtime stream.
