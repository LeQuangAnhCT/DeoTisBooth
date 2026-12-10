const $=id=>document.getElementById(id);let state=null,selected='basic',requesting=false,loading=false,lastQr='',lastPhotos='',lastResult='',reconfigure=false;
const money=n=>Number(n).toLocaleString('vi-VN')+' đ';
async function api(path,body){const r=await fetch(path,body===undefined?{}:{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify(body)});if(!r.ok)throw Error('HTTP '+r.status);return r.json().catch(()=>null)}
function show(id,yes){$(id).classList.toggle('hidden',!yes)}
function message(m){$('msg').textContent=m}
async function run(path,body={}){if(requesting)return false;requesting=true;render();try{await api(path,body);message('');return true}catch(e){message('Chưa thực hiện được: '+e.message+' — kiểm tra kết nối hoặc trạng thái đơn.');return false}finally{requesting=false;await refresh()}}
function render(){
 const s=state;if(!s)return;
 show('guestHelp',s.paired&&!reconfigure);if(typeof syncGuestSupportContext==='function')syncGuestSupportContext(s);show('pair',!s.paired||reconfigure);show('flow',s.paired&&!reconfigure);$('status').textContent=s.paired?'PHÒNG '+s.room+' · '+(s.online?'MASTER ONLINE':'MASTER OFFLINE'):'CHƯA GHÉP NỐI';
 if(!s.paired||reconfigure)return;
 const o=s.active,t=o?.snapshot||s.theme,stage=s.stage,id=o?.id||'';
 $('title').textContent=t.title;$('guest').style.backgroundColor=t.background;$('guest').style.backgroundImage=t.image?'url("'+t.image+'")':'';
 const waiting=o?.state==='Pending',expired=o?.state==='Expired'||o?.state==='Cancelled',review=stage==='Review',delivery=stage==='Delivery'||stage==='Finishing',capturing=stage==='Capturing'||stage==='Retaking',error=stage==='CaptureError',frameSelection=o?.state==='Authorized'&&stage==='Waiting';
 $('steps').textContent=!o?'01 / CHỌN GÓI':waiting?'02 / THANH TOÁN':delivery?'05 / NHẬN ẢNH':review?'04 / THIẾT KẾ':frameSelection?'03 / CHỌN KHUNG':'03 / CHỤP ẢNH';
 show('packages',!o);show('sampleSettings',!o);
 if(!o){
  if(!s.packages.some(p=>p.id===selected))selected=s.packages[0]?.id||'';
  $('packages').replaceChildren(...s.packages.map(p=>{const b=document.createElement('button');b.className='package '+(p.id===selected?'chosen':'');const h=document.createElement('b');h.textContent=p.name;const v=document.createElement('strong');v.textContent=p.price?money(p.price):'Miễn phí';const sub=document.createElement('span');sub.textContent=p.shots+' ảnh · '+(p.slots||Math.min(4,p.shots))+' ô · '+(p.includedPrints||1)+' bản in';b.append(h,v,sub);b.onclick=()=>{selected=p.id;render()};b.disabled=requesting;return b}));
  $('source').textContent=s.sample?'Đang dùng ảnh bạn đã chọn':'Đang dùng camera ảnh mẫu tích hợp';
 }
 show('start',!o||o.state==='Creating');$('start').textContent=o?'Thử tạo đơn lại':'Tiếp tục';$('start').disabled=!s.online||requesting;
 show('frameSelect',frameSelection);if(frameSelection)renderFrames(s);show('capture',frameSelection&&!!s.initialFrame);show('cancel',waiting||expired);show('retry',error);show('finish',delivery);['capture','cancel','retry','finish'].forEach(k=>$(k).disabled=requesting);
 show('payment',waiting);
 if(waiting){if(lastQr!==id){$('qr').src='/api/client/qr?order='+encodeURIComponent(id);lastQr=id;}$('amount').textContent=money(o.price);$('orderId').textContent='Mã đơn: '+id;$('expiry').textContent='Hết hạn: '+new Date(o.expires).toLocaleTimeString('vi-VN');}
 else if(lastQr){$('qr').removeAttribute('src');lastQr='';}
 if(!o)$('info').textContent='Chọn trải nghiệm của bạn';
 else if(o.state==='Creating')$('info').textContent='Đang tạo đơn';
 else if(waiting)$('info').textContent='Đang chờ giao dịch được xác thực';
 else if(expired)$('info').textContent='Đơn đã hết hạn hoặc đã hủy. Quay lại chọn gói.';
 else if(stage==='Waiting')$('info').textContent='Đã cấp quyền chụp · Chọn khung trước khi bắt đầu';
 else if(capturing)$('info').textContent=stage==='Retaking'?'Đang chụp lại '+s.retakeDone+' / '+s.retakeTargets.length:'Đã chụp '+s.captured+' / '+t.shots+' ảnh';
 else if(error)$('info').textContent='Lỗi xử lý ảnh. Có thể thử lại cùng phiên: '+s.error;
 else if(review)$('info').textContent='Tạo và chọn mẫu ảnh của bạn';
 else if(stage==='Delivery')$('info').textContent='Sản phẩm mô phỏng đã sẵn sàng';
 else if(stage==='Finishing')$('info').textContent='Đang đồng bộ hoàn tất phiên';
 tick();
 const photoKey=id+':'+s.captured+':'+review+':'+delivery;
 if(lastPhotos!==photoKey){lastPhotos=photoKey;$('photos').replaceChildren(...Array.from({length:review||delivery?0:s.captured||0},(_,i)=>{const im=document.createElement('img');im.src='/api/client/photo/photo-'+(i+1)+'.jpg?order='+encodeURIComponent(id);im.alt='Ảnh '+(i+1);return im}));}
 show('studio',review);if(review)renderStudio(s);show('result',delivery);if(delivery)renderDelivery(s);
}
function tick(){if(!state||state.stage!=='Capturing'&&state.stage!=='Retaking'){$('count').textContent='';return;}const n=Math.ceil((Date.parse(state.nextCapture)-Date.now())/1000);$('count').textContent=n>0?n:'…';}
async function refresh(){if(loading)return;loading=true;try{state=await api('/api/client/state');render()}catch(e){message(e.message)}finally{loading=false}}
$('pairMode').onchange=()=>{const secure=$('pairMode').value==='secure';$('master').value=secure?'https://127.0.0.1:5443':'http://127.0.0.1:5080';$('key').minLength=secure?6:64;$('key').maxLength=secure?6:64;$('key').value='';show('fingerprintLabel',secure);$('fingerprint').required=secure;};
$('rePair').onclick=()=>{if(!state?.active){reconfigure=true;$('room').value=state.room;$('pairMode').value='secure';$('pairMode').onchange();render()}};
$('pairForm').onsubmit=e=>{e.preventDefault();const secure=$('pairMode').value==='secure';const data={master:$('master').value,room:$('room').value};run(secure?'/api/client/pair-secure':'/api/client/pair',secure?{...data,code:$('key').value,fingerprint:$('fingerprint').value.trim()}:{...data,key:$('key').value}).then(ok=>{if(ok){$('key').value='';reconfigure=false;refresh()}})};
$('start').onclick=()=>run('/api/client/start',{packageId:selected});$('capture').onclick=()=>run('/api/client/capture');$('cancel').onclick=()=>run('/api/client/cancel');$('finish').onclick=()=>run('/api/client/finish');$('retry').onclick=()=>run('/api/client/retry-capture');
$('sampleFile').onchange=async()=>{const f=$('sampleFile').files[0];if(!f)return;if(f.size>2000000){message('Ảnh tối đa 2 MB');return}try{const res=await fetch('/api/client/sample',{method:'POST',body:f});if(!res.ok)throw Error('HTTP '+res.status);message('Đã chọn ảnh demo');await refresh()}catch(e){message(e.message)}};
$('sampleReset').onclick=()=>run('/api/client/sample/reset');
if(window.chrome?.webview){show('fullscreen',true);$('fullscreen').onclick=()=>window.chrome.webview.postMessage('fullscreen');}
refresh();setInterval(refresh,650);setInterval(tick,200);
