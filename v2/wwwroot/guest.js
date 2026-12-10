const $=id=>document.getElementById(id);let state=null,animating=false,done=false,requesting=false,finishing=false;
async function api(path,body){const r=await fetch(path,body===undefined?{}:{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify(body)});if(!r.ok)throw Error('HTTP '+r.status);return r.json().catch(()=>null)}
function show(id,yes){$(id).classList.toggle('hidden',!yes)}
function message(m){$('msg').textContent=m}
async function run(path,body={}){if(requesting)return false;requesting=true;try{await api(path,body);message('');return true}catch(e){message('Chưa thực hiện được: '+e.message+' — thử lại khi kết nối phục hồi.');return false}finally{requesting=false;await refresh()}}
function render(){
const s=state;if(!s)return;show('pair',!s.paired);show('flow',s.paired);$('status').textContent=s.paired?'PHÒNG '+s.room+' · '+(s.online?'MASTER ONLINE':'MASTER OFFLINE'):'CHƯA GHÉP NỐI';
const t=s.active?.snapshot||s.theme;$('title').textContent=t.title;$('guest').style.backgroundColor=t.background;$('guest').style.backgroundImage=t.image?'url("'+t.image+'")':'';
show('start',!s.active||s.active.state==='Creating');$('start').textContent=s.active?'Thử tạo đơn lại':'Bắt đầu chụp';$('start').disabled=!s.online||requesting;
show('capture',s.active?.state==='Authorized'&&s.stage==='Waiting'&&!animating);show('cancel',s.active?.state==='Pending');
show('finish',s.stage==='Finishing'||s.stage==='Capturing'&&done);
if(!s.active){done=false;$('count').textContent='';$('info').textContent=t.shots+' ảnh · '+(t.price?Number(t.price).toLocaleString('vi-VN')+' đ (demo)':'Miễn phí');}
else if(s.active.state==='Creating')$('info').textContent='Đang tạo đơn';
else if(s.active.state==='Pending')$('info').textContent='Chờ Admin xác nhận thanh toán DEMO · '+Number(s.active.price).toLocaleString('vi-VN')+' đ';
else if(s.stage==='Waiting')$('info').textContent='Đã cấp quyền chụp';
else if(s.stage==='Finishing')$('info').textContent='Chờ Master xác nhận hoàn tất';
else if(done)$('info').textContent='Đã mô phỏng đủ ảnh';
if(s.stage==='Capturing'&&!animating&&!done)countdown(t);
}
async function refresh(){try{state=await api('/api/client/state');render()}catch(e){message(e.message)}}
async function countdown(t){animating=true;for(let i=1;i<=t.shots;i++){for(let n=t.seconds;n>0;n--){$('count').textContent=n;$('info').textContent='Ảnh '+i+' / '+t.shots+' (mô phỏng)';await new Promise(r=>setTimeout(r,1000))}$('count').textContent='✓';await new Promise(r=>setTimeout(r,350))}animating=false;done=true;$('count').textContent='';render()}
$('pairForm').onsubmit=e=>{e.preventDefault();run('/api/client/pair',{master:$('master').value,room:$('room').value,key:$('key').value}).then(ok=>{if(ok)$('key').value=''})};
$('start').onclick=()=>run('/api/client/start');$('capture').onclick=()=>run('/api/client/capture');$('cancel').onclick=()=>run('/api/client/cancel');$('finish').onclick=()=>run('/api/client/finish');
refresh();setInterval(refresh,1200);

if(window.chrome?.webview){show('fullscreen',true);$('fullscreen').onclick=()=>window.chrome.webview.postMessage('fullscreen');}
