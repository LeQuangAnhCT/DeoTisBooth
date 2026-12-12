const $=id=>document.getElementById(id);
let phaseKey='',shotKey='';
let state=null,selected='',requesting=false,loading=false,lastQr='',reconfigure=false,choosing=false,packageKey='',lastSession='',localFailure=false;
const money=n=>Number(n).toLocaleString('vi-VN')+' đ';
async function api(path,body){const r=await fetch(path,body===undefined?{cache:'no-store'}:{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify(body)});if(!r.ok){let detail;try{detail=(await r.json()).error}catch{}const e=Error(detail||({400:'Dữ liệu chưa hợp lệ',403:'Không có quyền',404:'Không tìm thấy',409:'Trạng thái đã thay đổi hoặc chưa đủ quyền lợi',503:'Chưa kết nối được Master'}[r.status]||'HTTP '+r.status));e.status=r.status;throw e}return r.json().catch(()=>null)}
function show(id,yes){const el=$(id);const changed=el.classList.contains('hidden')===!!yes;el.classList.toggle('hidden',!yes);if(changed&&yes&&['welcome','maintenance','packages','payment','frameSelect','captureArea','studio','result','pair','guestSupport'].includes(id)){el.classList.remove('enter');void el.offsetWidth;el.classList.add('enter')}}
function message(m){$('msg').textContent=m}
async function run(path,body={}){if(requesting)return false;requesting=true;document.body.classList.add('requesting');render();let ok=false;try{await api(path,body);message('');ok=true;return true}catch(e){message(e.message);return false}finally{requesting=false;document.body.classList.remove('requesting');await refresh(true)}}
function renderPackages(s){if(!s.packages.some(p=>p.id===selected))selected=s.packages[0]?.id||'';const key=JSON.stringify(s.packages);if(key!==packageKey){packageKey=key;$('packages').replaceChildren(...s.packages.map(p=>{const b=document.createElement('button');b.dataset.package=p.id;b.className='package';const h=document.createElement('b'),v=document.createElement('strong'),sub=document.createElement('span');h.textContent=p.name;v.textContent=p.price?money(p.price):'Miễn phí';sub.textContent=p.shots+' ảnh · '+(p.slots||Math.min(4,p.shots))+' ô · '+(p.includedPrints||1)+' bản in';b.append(h,v,sub);b.onclick=()=>{selected=p.id;render();scheduleQuote(0)};return b}))}for(const b of $('packages').children){b.classList.toggle('chosen',b.dataset.package===selected);b.setAttribute('aria-pressed',String(b.dataset.package===selected));b.disabled=requesting||!s.online||localFailure}}
let quoteTimer,quoteSerial=0,quoteKey='',quoteValue=null,quoteBusy=false,quoteValid=false,confirmBusy=false;
function quoteContext(){return state&&!state.active&&choosing&&state.online&&!localFailure&&state.theme.accepting!==false&&selected&&!reconfigure?JSON.stringify([selected,$('voucherCode').value.trim().toUpperCase(),state.theme.version,state.room]):''}
function invalidateQuote(){clearTimeout(quoteTimer);quoteSerial++;quoteKey='';quoteValue=null;quoteBusy=false;quoteValid=false;show('quoteTotals',false)}
function quoteStatus(text,kind=''){const el=$('voucherStatus');el.textContent=text;el.dataset.state=kind;$('voucherCode').setAttribute('aria-invalid',String(kind==='error'))}
function updateStart(){if(!state||state.active)return;$('start').disabled=requesting||confirmBusy||quoteBusy||!quoteValid||!quoteContext()||quoteKey!==quoteContext()}
function displayQuote(q,key){quoteKey=key;quoteValue=q;quoteValid=true;const code=$('voucherCode').value.trim();$('quoteBase').textContent=money(q.basePrice);$('quoteDiscount').textContent='−'+money(q.basePrice-q.price);$('quotePrice').textContent=q.price?money(q.price):'Miễn phí';show('quoteTotals',true);quoteStatus(q.voucher?'Voucher hợp lệ · '+q.label:code?(q.discountId?'Đang áp dụng ưu đãi tốt hơn: '+q.label:'Voucher hợp lệ · Không giảm thêm cho gói này'):q.label?'Ưu đãi tự động · '+q.label:'Giá đã được xác nhận', 'ok')}
function scheduleQuote(delay=300,force=false){
 const key=quoteContext();if(!key){invalidateQuote();return}
 if(!force&&key===quoteKey&&(quoteBusy||quoteValid))return;
 clearTimeout(quoteTimer);const serial=++quoteSerial;quoteKey=key;quoteValue=null;quoteValid=false;quoteBusy=true;show('quoteTotals',false);quoteStatus('Đang kiểm tra giá…');updateStart();
 quoteTimer=setTimeout(async()=>{try{const q=await api('/api/client/quote',{packageId:selected,voucher:$('voucherCode').value.trim().toUpperCase()});if(serial!==quoteSerial||key!==quoteContext())return;displayQuote(q,key)}catch(e){if(serial!==quoteSerial||key!==quoteContext())return;quoteStatus(e.message,'error')}finally{if(serial===quoteSerial){quoteBusy=false;updateStart()}}},delay);
}
function render(){
 const s=state;if(!s)return;
 const o=s.active,stage=s.stage,id=o?.id||'',t=o?.snapshot||s.theme,offline=!s.online||localFailure||(!o&&s.theme.accepting===false);
 if(lastSession&&lastSession!==id&&!id){choosing=false;selected='';$('voucherCode').value='';invalidateQuote();resetStudio();message('')}
 lastSession=id;
 show('guestHelp',s.paired&&!reconfigure);if(typeof syncGuestSupportContext==='function')syncGuestSupportContext(s);
 show('pair',!s.paired||reconfigure);show('flow',s.paired&&!reconfigure);
 $('status').textContent=s.paired?'PHÒNG '+s.room+' · '+(offline?'MẤT KẾT NỐI':'SẴN SÀNG KẾT NỐI'):'THIẾT LẬP CLIENT';
 $('status').dataset.online=String(!offline&&s.paired);
 if(!s.paired||reconfigure){syncPairMode();return;}
 $('guest').style.backgroundColor=t.background;$('guest').style.backgroundImage=t.image?'url("'+t.image+'")':'';
 const waiting=o?.state==='Pending',expired=o?.state==='Expired'||o?.state==='Cancelled',review=stage==='Review',delivery=stage==='Delivery'||stage==='Finishing',capturing=stage==='Capturing'||stage==='Retaking',error=stage==='CaptureError',frameSelection=o?.state==='Authorized'&&stage==='Waiting';
 document.body.dataset.stage=review?'studio':delivery?'delivery':capturing?'capture':frameSelection?'frame':waiting?'payment':!o?(offline?'maintenance':choosing?'packages':'idle'):'other';
 $('title').textContent=review?'Thiết kế ảnh':delivery?'Ảnh của bạn':capturing||error?'Chụp ảnh':frameSelection?'Chọn khung ảnh':waiting?'Thanh toán':!o&&choosing&&!offline?'Chọn gói chụp':t.title;
 const step=delivery?5:review?4:capturing||error?3:frameSelection?2:o?1:0;
 $('steps').textContent=['01 / CHỌN GÓI','02 / THANH TOÁN','03 / CHỌN KHUNG','04 / CHỤP ẢNH','05 / THIẾT KẾ','06 / NHẬN ẢNH'][step];
 [...$('journey').children].forEach((li,i)=>{li.classList.toggle('current',i===step);li.classList.toggle('done',i<step);if(i===step)li.setAttribute('aria-current','step');else li.removeAttribute('aria-current')});
 show('journey',!!o||choosing);show('welcome',!o&&!offline&&!choosing);show('maintenance',!o&&offline);
 show('packages',!o&&choosing&&!offline);show('voucherField',!o&&choosing&&!offline);show('backWelcome',!o&&choosing&&!offline);show('sampleSettings',!o&&!choosing);
 if(!o){renderPackages(s);$('source').textContent=s.sample?'Đang dùng ảnh đã chọn':'Camera ảnh mẫu tích hợp'}
 show('start',!o&&choosing&&!offline||o?.state==='Creating');$('start').textContent=o?'Thử tạo đơn lại':'Xác nhận gói';$('start').disabled=offline||requesting||!selected;if(!o){const key=quoteContext();if(key&&key!==quoteKey)scheduleQuote(0);else if(!key&&quoteKey)invalidateQuote();updateStart();}
 show('frameSelect',frameSelection);if(frameSelection)renderFrames(s);show('capture',frameSelection&&!!s.initialFrame);
 show('cancel',waiting||expired);show('retry',error);show('finish',delivery);
 for(const k of ['capture','cancel','retry','finish'])$(k).disabled=requesting||(k==='cancel'&&offline);
 show('payment',waiting);if(waiting){if(lastQr!==id){$('qr').src='/api/client/qr?order='+encodeURIComponent(id);lastQr=id}$('amount').textContent=money(o.price);$('orderId').textContent='Mã đơn: '+id;$('paymentStatus').textContent=offline?'Mất kết nối. Không thanh toán lại; chờ Master đối soát.':'Chờ Master xác nhận QR Demo hoặc tiền mặt Demo.'}else if(lastQr){$('qr').removeAttribute('src');lastQr=''}
 $('info').textContent=!o?(offline?'':choosing?'Chọn gói phù hợp':''):o.state==='Creating'?'Đang tạo đơn, không tạo đơn khác':waiting?'Thanh toán trước khi chụp':expired?'Đơn đã hết hạn hoặc đã hủy':frameSelection?'Đã cấp quyền chụp · Chọn khung ảnh':capturing?(stage==='Retaking'?'Chụp lại · '+s.retakeDone+' / '+s.retakeTargets.length:'Đã chụp '+s.captured+' / '+t.shots+' ảnh'):error?'Lỗi camera Demo. Có thể thử lại cùng phiên: '+s.error:review?'Tạo những mẫu ảnh của riêng bạn':stage==='Delivery'?'Sản phẩm mô phỏng đã sẵn sàng':'Đang đồng bộ hoàn tất phiên';
 show('captureArea',capturing);if(capturing)renderCapturePhase(s);$('captureProgress').max=stage==='Retaking'?s.retakeTargets.length||1:t.shots;$('captureProgress').value=stage==='Retaking'?s.retakeDone:s.captured;
 renderCaptureThumbs(s,capturing);tick();
 show('studio',review);if(review)renderStudio(s);show('result',delivery);if(delivery)renderDelivery(s);
}
let captureAudio=null;
function captureTone(s,phase){if(!(s.active?.snapshot?.studioOptions?.audio))return;try{captureAudio??=new AudioContext();if(captureAudio.state!=='running')return;const osc=captureAudio.createOscillator(),gain=captureAudio.createGain();osc.frequency.value=phase==='After'?740:440;gain.gain.setValueAtTime(.05,captureAudio.currentTime);gain.gain.exponentialRampToValueAtTime(.001,captureAudio.currentTime+.18);osc.connect(gain).connect(captureAudio.destination);osc.start();osc.stop(captureAudio.currentTime+.2)}catch{}}
function renderCapturePhase(s){
 const p=s.capturePhase||'Prepare',id=s.active.id,after=p==='After';const key=id+':'+p+':'+s.captured;
 if(key!==phaseKey){finishShotFlight();$('lastShot').classList.remove('shotLanded');phaseKey=key;captureTone(s,p);const area=$('captureArea');area.dataset.phase=p.toLowerCase();$('capturePhaseTitle').textContent=p==='Prepare'?'Chuẩn bị tạo dáng':p==='Countdown'?'Chụp ảnh '+(s.stage==='Retaking'?s.retakeDone+1:s.captured+1)+' / '+(s.stage==='Retaking'?s.retakeTargets.length:s.active.snapshot.shots):'Đã chụp ảnh!';const more=s.stage==='Retaking'?s.retakeDone<s.retakeTargets.length:s.captured<s.active.snapshot.shots;$('captureHint').textContent=after?(more?'Tiếp theo: ảnh '+(s.stage==='Retaking'?s.retakeDone+1:s.captured+1)+' / '+(s.stage==='Retaking'?s.retakeTargets.length:s.active.snapshot.shots):'Đã chụp đủ ảnh · chuyển sang thiết kế'):p==='Prepare'?'Sẵn sàng trước khi đếm ngược':'Giữ dáng đến khi chụp';show('lastShot',after);if(after&&s.captured>0){const path='/api/client/photo/photo-'+s.captured+'.jpg?order='+encodeURIComponent(id);if(shotKey!==path){shotKey=path;$('lastShot').src=path;}}$('capturePhaseTitle').classList.remove('enter');void $('capturePhaseTitle').offsetWidth;$('capturePhaseTitle').classList.add('enter');}
}

// The camera owns the capture count. This view only animates an already saved JPEG.
let captureListKey='',shotFlight=null,shotTarget=null,shotClone=null,shotPop=null,flashAnimation=null,flightDue=0;
function finishShotFlight(){
 const target=shotTarget,clone=shotClone,animation=shotFlight;
 shotTarget=shotClone=shotFlight=null;flightDue=0;
 if(shotPop){shotPop.cancel();shotPop=null}if(flashAnimation){flashAnimation.cancel();flashAnimation=null}
 if(animation){animation.onfinish=null;animation.oncancel=null;animation.cancel()}
 if(clone)clone.remove();
 if(target){target.dataset.state='ready';$('lastShot').classList.add('shotLanded');}
}
function renderCaptureThumbs(s,active){
 const list=$('photos');if(!active){finishShotFlight();captureListKey='';return}
 const retake=s.stage==='Retaking',total=retake?s.retakeTargets.length:s.active.snapshot.shots,done=retake?s.retakeDone:s.captured,base=retake?s.captured-s.retakeDone:0;
 const key=s.active.id+':'+s.stage+':'+total+':'+base;
 if(key!==captureListKey){finishShotFlight();captureListKey=key;delete $('captureArea').dataset.lastFlight;delete $('captureArea').dataset.lastFlash;list.replaceChildren(...Array.from({length:total},(_,i)=>{const slot=document.createElement('div');slot.className='captureThumb';slot.dataset.photo=String(base+i+1);slot.dataset.state='empty';const label=document.createElement('span');label.textContent='Ảnh '+(i+1);slot.append(label);return slot}));}
 for(let i=0;i<done&&i<total;i++){
  const slot=list.children[i];if(slot.dataset.state==='empty'){
   const im=document.createElement('img');im.alt='Ảnh '+(i+1);im.src='/api/client/photo/photo-'+(base+i+1)+'.jpg?order='+encodeURIComponent(s.active.id);slot.prepend(im);
   slot.dataset.state=s.capturePhase==='After'&&i===done-1?'pending':'ready';
  }
  if(slot.dataset.state==='pending'&&s.capturePhase!=='After')slot.dataset.state='ready';
 }
}
function maybeFlyShot(s){
 if(s.capturePhase!=='After'||shotFlight||!s.captured)return;
 const target=$('photos').querySelector('[data-photo="'+s.captured+'"][data-state=pending]');
 if(!target)return;
 const remaining=Date.parse(s.nextCapture)-Date.now();
 const source=$('lastShot'),im=target.querySelector('img'),area=$('captureArea');
 if(!source.complete||!source.naturalWidth){if(remaining<120)target.dataset.state='ready';return}
 if(matchMedia('(prefers-reduced-motion: reduce)').matches){target.dataset.state='ready';return}
 if(remaining<120){target.dataset.state='ready';source.classList.add('shotLanded');return}
 if(!flightDue){
  // One flash per saved JPEG. A short review or late reconnect skips the
  // extended presentation rather than extending the server's capture deadline.
  if(remaining>=1650){
   flashAnimation=$('shutterFlash').animate([{opacity:0},{opacity:.86,offset:.16},{opacity:0}],{duration:150,easing:'ease-out'});
   shotPop=source.animate([{transform:'scale(.90)',opacity:.7},{transform:'scale(1)',opacity:1}],{delay:150,duration:200,easing:'cubic-bezier(.22,.8,.25,1)',fill:'both'});
   area.dataset.lastFlash=String(s.captured);
   flightDue=performance.now()+850; // 150ms flash + 200ms pop + 500ms hold
   return;
  }
  flightDue=performance.now();
 }
 if(performance.now()<flightDue)return;
 const a=source.getBoundingClientRect(),b=im.getBoundingClientRect();
 if(!a.width||!b.width){target.dataset.state='ready';source.classList.add('shotLanded');return}
 const clone=source.cloneNode();clone.removeAttribute('id');clone.className='captureFlight';clone.alt='';clone.setAttribute('aria-hidden','true');document.body.append(clone);
 shotTarget=target;shotClone=clone;if(shotPop){shotPop.cancel();shotPop=null}source.classList.add('shotLanded');
 const duration=Math.min(650,remaining-100);
 // Geometry is measured from the actual source and thumbnail, not hardcoded offsets.
 const start={left:a.left+'px',top:a.top+'px',width:a.width+'px',height:a.height+'px'};
 const end={left:b.left+'px',top:b.top+'px',width:b.width+'px',height:b.height+'px'};
 shotFlight=clone.animate([start,end],{duration,easing:'cubic-bezier(.22,.8,.25,1)',fill:'both'});
 $('captureArea').dataset.lastFlight=String(s.captured);
 shotFlight.onfinish=finishShotFlight;shotFlight.oncancel=finishShotFlight;
}
function tick(){if(!state)return;const o=state.active;if(o?.state==='Pending'){const n=Math.max(0,Math.ceil((Date.parse(o.expires)-Date.now())/1000));$('expiry').textContent=n?'Còn '+Math.floor(n/60)+':'+String(n%60).padStart(2,'0'):'Đang chờ đối soát hết hạn';}if(state.stage!=='Capturing'&&state.stage!=='Retaking'){$('count').textContent='';return}if(state.capturePhase==='After'){if($('count').textContent)$('count').textContent='';maybeFlyShot(state);return}const n=Math.ceil((Date.parse(state.nextCapture)-Date.now())/1000);const text=n>0?String(n):'…';if($('count').textContent!==text){$('count').textContent=text;$('count').classList.remove('enter');void $('count').offsetWidth;$('count').classList.add('enter')}}
let refreshPending=false;
async function refresh(force=false){if(loading){refreshPending=true;return}loading=true;try{state=await api('/api/client/state');localFailure=false;render()}catch(e){localFailure=true;if(state)render();message(e.message)}finally{loading=false;if(refreshPending){refreshPending=false;queueMicrotask(()=>refresh(true))}}}
$('begin').onclick=()=>{choosing=true;render()};$('backWelcome').onclick=()=>{choosing=false;invalidateQuote();$('voucherCode').value='';render()};
$('voucherCode').oninput=e=>{e.target.value=e.target.value.toUpperCase();scheduleQuote(300,true)};
let previousPairMode='secure';
function syncPairMode(){
 const secure=$('pairMode').value==='secure';
 const mode=secure?'secure':'legacy';
 if(mode!==previousPairMode){
  const oldDefault=previousPairMode==='secure'?'https://127.0.0.1:5443':'http://127.0.0.1:5080';
  if($('master').value===oldDefault)$('master').value=secure?'https://127.0.0.1:5443':'http://127.0.0.1:5080';
  $('key').value='';previousPairMode=mode;
 }
 // Keep the maximum at 64 in both modes. Validate exact format explicitly
 // at submission, rather than silently truncating a pasted credential.
 $('key').maxLength=64;$('key').inputMode=secure?'numeric':'text';
 $('pairKeyLabel').textContent=secure?'Mã ghép nối 6 số':'Khóa Demo 64 ký tự';
 $('pairHint').textContent=secure?'Nhập mã và fingerprint từ Master.':'Chỉ dùng khi thử nghiệm localhost.';
 show('fingerprintLabel',secure);
 $('fingerprint').required=secure;$('fingerprint').disabled=!secure;
}
$('pairMode').addEventListener('input',syncPairMode);
$('pairMode').addEventListener('change',syncPairMode);
syncPairMode();
$('rePair').onclick=()=>{if(!state?.active){reconfigure=true;$('room').value=state.room;$('pairMode').value='secure';syncPairMode();render()}};
$('pairForm').onsubmit=async e=>{
 e.preventDefault();if(requesting)return;
 const secure=$('pairMode').value==='secure',key=$('key').value.trim(),fingerprint=$('fingerprint').value.trim();
 const data={master:$('master').value.trim(),room:$('room').value.trim()};
 if(!/^[0-9]{2,12}$/.test(data.room)){message('Mã phòng phải có 2–12 chữ số.');return}
 if(!data.master.startsWith(secure?'https://':'http://')){message('Địa chỉ Master không đúng phương thức kết nối.');return}
 if(secure&&!/^[0-9]{6}$/.test(key)){message('Nhập đúng 6 chữ số.');return}
 if(!secure&&!/^[0-9a-f]{64}$/i.test(key)){message('Nhập đủ khóa Demo 64 ký tự.');return}
 if(secure&&!/^[0-9a-f]{64}$/i.test(fingerprint)){message('Nhập đủ fingerprint SHA-256 (64 ký tự).');return}
 if(await run(secure?'/api/client/pair-secure':'/api/client/pair',secure?{...data,code:key,fingerprint}:{...data,key})){reconfigure=false;$('key').value='';await refresh(true)}
};
$('start').onclick=async()=>{
 if(requesting||confirmBusy||!state)return;
 if(state.active?.state==='Creating'){await run('/api/client/start',{packageId:selected});return}
 const key=quoteContext(),shown=quoteValue;if(!key||!quoteValid||!shown||key!==quoteKey)return;
 const [packageId,voucher]=JSON.parse(key);confirmBusy=true;updateStart();
 try{
  const q=await api('/api/client/quote',{packageId,voucher});if(key!==quoteContext())return;
  displayQuote(q,key);
  if(q.price!==shown.price||q.discountId!==shown.discountId){quoteStatus('Giá vừa thay đổi. Kiểm tra và xác nhận lại.','ok');return}
  const ok=await run('/api/client/start',{packageId,voucher,expectedPrice:q.price});if(!ok&&!state?.active)scheduleQuote(0,true);
 }catch(e){if(key===quoteContext()){quoteValid=false;quoteStatus(e.message,'error')}}finally{confirmBusy=false;updateStart()}
};
$('capture').onclick=()=>{try{if(state?.active?.snapshot?.studioOptions?.audio){captureAudio??=new AudioContext();captureAudio.resume().catch(()=>{})}}catch{}run('/api/client/capture')};$('cancel').onclick=async()=>{if(await askDialog('Hủy đơn chưa thanh toán?','Master sẽ kiểm tra giao dịch trước khi cho quay lại.'))run('/api/client/cancel')};
$('finish').onclick=async()=>{if(state?.stage==='Finishing'||await askDialog('Kết thúc phiên?','Bạn có thể lưu ảnh bằng QR nội bộ cả sau khi kết thúc, miễn máy phòng chụp vẫn truy cập được.',{confirmText:'Hoàn tất'}))run('/api/client/finish')};$('retry').onclick=()=>run('/api/client/retry-capture');
$('sampleFile').onchange=async()=>{const f=$('sampleFile').files[0];if(!f)return;if(f.size>2000000){message('Ảnh tối đa 2 MB');return}try{const res=await fetch('/api/client/sample',{method:'POST',body:f});if(!res.ok)throw Error('Không đổi được ảnh mẫu');message('Đã chọn ảnh demo');await refresh(true)}catch(e){message(e.message)}};
$('sampleReset').onclick=()=>run('/api/client/sample/reset');
if(window.chrome?.webview){show('fullscreen',true);$('fullscreen').onclick=()=>window.chrome.webview.postMessage('fullscreen')}
refresh();connectRealtime('/api/client/events',()=>{refresh(true).then(()=>{if(quoteContext()&&!confirmBusy&&!requesting)scheduleQuote(200,true)});if(typeof pollGuestSupport==='function')pollGuestSupport()});setInterval(tick,50);
