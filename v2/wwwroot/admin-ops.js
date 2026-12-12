const opsTime=t=>t?new Date(t).toLocaleString('vi-VN',{timeZone:'Asia/Ho_Chi_Minh',hour12:false}):'—';
const roomStateLabel=s=>({Idle:'Sẵn sàng',Waiting:'Chờ khách',Capturing:'Đang chụp',Retaking:'Chụp lại',Review:'Đang thiết kế',Delivery:'Nhận ảnh',Finishing:'Hoàn tất phiên',CaptureError:'Lỗi chụp',Busy:'Đang bận'}[s]||s);
const orderStateLabel=s=>({Pending:'Chờ thanh toán',Authorized:'Đã cấp quyền',Completed:'Hoàn tất',Expired:'Hết hạn',Cancelled:'Đã hủy'}[s]||s);
let opsKnown=null,opsSignature='',opsTimer,opsLatest=[],opsRead=new Set();
try{opsRead=new Set(JSON.parse(localStorage.getItem('deotis.ops.read.v1')||'[]'))}catch{}
function opsLabel(n,rooms){const room=rooms.find(r=>r.id===n.room)?.name||'Phòng '+n.room;return room+' · '+({PaymentVerified:'Đã xác nhận '+money(n.amount)+' (Demo)',CaptureComplete:'Chụp xong '+n.count+' ảnh',RetakeComplete:'Chụp lại xong '+n.count+' ảnh',SessionComplete:'Đã hoàn tất phiên',SupportRequest:'Yêu cầu hỗ trợ'}[n.kind]||n.kind)}
function renderOps(s){
 const items=s.notifications||[];opsLatest=items;
 const unseen=items.filter(n=>!opsRead.has(n.id));$('noticeCount').textContent=unseen.length||'';
 if(opsKnown!==null){const fresh=items.filter(n=>!opsKnown.has(n.id));if(fresh.length){$('opsToast').textContent=opsLabel(fresh[0],s.rooms)+(fresh.length>1?' · +'+(fresh.length-1)+' sự kiện':'');$('opsToast').classList.remove('hidden');clearTimeout(opsTimer);opsTimer=setTimeout(()=>$('opsToast').classList.add('hidden'),8000)}}
 opsKnown=new Set(items.map(n=>n.id));
 const sig=JSON.stringify([items,s.reports,unseen.map(n=>n.id),s.rooms.map(r=>[r.id,r.name])]);if(sig===opsSignature)return;opsSignature=sig;
 function markup(n){return '<div class="surface row between opsItem"><div><b>'+safe(opsLabel(n,s.rooms))+'</b><small>'+safe(opsTime(n.at))+(n.orderId?' · '+safe(n.orderId.slice(0,8)):'')+'</small></div>'+(!opsRead.has(n.id)?'<span class="pill">Mới</span>':'')+'</div>'}
 $('noticeList').innerHTML=items.length?items.map(markup).join(''):'<p class="emptyState">Chưa có thông báo.</p>';
 $('recentNotices').innerHTML=items.length?items.slice(0,5).map(markup).join(''):'<p class="emptyState">Chưa có hoạt động.</p>';
 $('roomRevenue').innerHTML=s.reports.rooms.map(r=>'<div class="surface stack"><b>'+safe(r.name)+'</b><strong>'+money(r.revenue)+'</strong><small>'+r.payments+' giao dịch Demo</small></div>').join('');
}
function resetOps(){opsKnown=null;opsSignature='';opsLatest=[];clearTimeout(opsTimer);$('opsToast').classList.add('hidden');for(const id of ['noticeList','recentNotices','roomRevenue'])$(id).replaceChildren();$('noticeCount').textContent=''}
document.getElementById('readNotices').onclick=()=>{opsRead=new Set(opsLatest.map(n=>n.id));try{localStorage.setItem('deotis.ops.read.v1',JSON.stringify([...opsRead]))}catch{}opsSignature='';if(lastState)renderOps(lastState)};
