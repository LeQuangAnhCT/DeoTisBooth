let selectedTicket='',supportKey='',supportLoading=false,supportPending=false;
function resetSupportUI(){selectedTicket='';supportKey='';$('supportCount').textContent=''}
async function refreshSupport(){
 if(!signed)return;if(supportLoading){supportPending=true;return}supportLoading=true;
 try{
  const epoch=adminEpoch;const tickets=await api('/api/admin/support');if(!signed||epoch!==adminEpoch)return;$('supportCount').textContent=tickets.filter(t=>t.state==='Open').length||'';
  const key=tickets.map(t=>t.id+':'+t.updated+':'+t.state).join('|')+selectedTicket;
  if(key===supportKey)return;supportKey=key;
  $('ticketList').replaceChildren(...tickets.map(t=>{const b=document.createElement('button');b.classList.toggle('chosen',t.id===selectedTicket);b.setAttribute('aria-pressed',String(t.id===selectedTicket));b.textContent='Phòng '+t.room+' · '+(t.state==='Open'?'Đang mở':'Đã đóng')+' · '+(t.orderId?t.orderId.slice(0,8):'Chưa có phiên');b.onclick=()=>{selectedTicket=t.id;supportKey='';refreshSupport()};return b}));
  if(!tickets.length){const p=document.createElement('p');p.className='emptyState';p.textContent='Chưa có yêu cầu.';$('ticketList').append(p)}const t=tickets.find(t=>t.id===selectedTicket);$('ticketChat').replaceChildren();$('replyForm').classList.toggle('hidden',!t||t.state!=='Open');
  if(!t){const p=document.createElement('p');p.className='emptyState';p.textContent='Chọn một yêu cầu hỗ trợ để xem hội thoại.';$('ticketChat').append(p)}if(t){const h=document.createElement('h2');h.textContent='Phòng '+t.room+' · '+t.state;$('ticketChat').append(h,...t.messages.map(m=>{const p=document.createElement('p');p.className='chatBubble';p.dataset.sender=m.sender==='Admin'?'admin':'guest';p.textContent=(m.sender==='Admin'?'Bạn':'Khách')+': '+m.text;return p}))}
 }catch(e){if(e.message!=='HTTP 403')message('Hỗ trợ: '+e.message)}finally{supportLoading=false;if(supportPending){supportPending=false;queueMicrotask(refreshSupport)}}
}
$('replyForm').onsubmit=async e=>{e.preventDefault();const text=$('replyText').value.trim();if(!text||!selectedTicket)return;try{await api('/api/admin/support/'+selectedTicket+'/reply',{id:crypto.randomUUID(),text});$('replyText').value='';supportKey='';await refreshSupport()}catch(e){message(e.message)}};
$('closeTicket').onclick=async()=>{if(!selectedTicket)return;try{await api('/api/admin/support/'+selectedTicket+'/close',{});supportKey='';await refreshSupport()}catch(e){message(e.message)}};
$('backupForm').onsubmit=async e=>{e.preventDefault();const passphrase=$('backupPass').value;try{const r=await fetch('/api/admin/backup/export',{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify({passphrase})});if(!r.ok)throw Error('HTTP '+r.status);const url=URL.createObjectURL(await r.blob()),a=document.createElement('a');a.href=url;a.download='DeoTis-Master-'+new Date().toISOString().slice(0,10)+'.dtbackup';document.body.append(a);a.click();a.remove();setTimeout(()=>URL.revokeObjectURL(url),1000);message('Đã tạo bản sao database mã hóa. Giữ mật khẩu để phục hồi.')}catch(e){message('Không sao lưu được: '+e.message)}finally{$('backupPass').value=''}};
if(signed)refreshSupport();
