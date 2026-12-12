let studioSession='',studioKey='',frameKey='',deliveryKey='',activeTab='photos',editing='',drafts=new Map(),copies=new Map(),retakeSet=new Set();
const frameNames={classic:'Classic White',ivory:'Champagne Ivory',noir:'Noir'};
const filterNames={original:'Gốc',mono:'Đen trắng',warm:'Ấm',cool:'Lạnh'};
const tabs=[['photos','Ảnh'],['frames','Khung'],['filters','Filter'],['saved','Mẫu đã lưu'],['retake','Chụp lại'],['print','In ảnh']];
function node(tag,text,cls){const e=document.createElement(tag);if(text!==undefined)e.textContent=text;if(cls)e.className=cls;return e}
function button(text,fn,cls=''){const b=node('button',text,cls);b.type='button';b.onclick=fn;return b}
function picture(url,alt){const im=node('img');im.src=url;im.alt=alt;return im}
function studioUrl(path,s){return path+'?order='+encodeURIComponent(s.active.id)}
function updateShareBadge(el,s,visible=true){
 const url=visible?s.shareUrl:null;el.classList.toggle('hidden',!url);if(!url){el.replaceChildren();delete el.dataset.url;return}if(el.dataset.url===url)return;el.dataset.url=url;const a=node('a');a.href=url;a.target='_blank';a.rel='noreferrer';a.setAttribute('aria-label','Mở trang tải ảnh nội bộ');const im=picture('/api/client/share-qr?order='+encodeURIComponent(s.active.id),'QR tải ảnh');a.append(im,node('small','Lưu ảnh'));el.replaceChildren(a);
}
function shareBadge(s){const badge=node('div',undefined,'shareBadge');updateShareBadge(badge,s);return badge}
function resetStudio(){studioSession=studioKey=frameKey=deliveryKey=editing='';activeTab='photos';drafts.clear();copies.clear();retakeSet.clear();for(const id of ['studioPanel','liveDesignPreview','draftActions','deliveryItems'])$(id).replaceChildren()}
function renderFrames(s){const key=s.active.id+':'+s.initialFrame;if(key===frameKey)return;frameKey=key;$('frameCards').replaceChildren(...s.frames.map(f=>frameCard(f,f===s.initialFrame,()=>run('/api/client/frame',{frame:f}),s.active.slotCount||Math.min(4,s.active.snapshot.shots))))}
function frameCard(f,selected,fn,count){const b=button(frameNames[f]||f,fn,'frameChoice frame-'+f+(selected?' chosen':''));b.setAttribute('aria-pressed',String(selected));const art=node('div',undefined,'frameMini');for(let i=0;i<count;i++)art.append(node('span'));b.prepend(art);return b}
function getDraft(d){let v=drafts.get(d.id);if(!v||v.revision!==d.revision){v={id:d.id,revision:d.revision,name:d.name,frame:d.frame,slots:[...d.slots],filters:[...d.filters]};drafts.set(d.id,v)}return v}
function dirty(d){const v=getDraft(d);return v.name!==d.name||v.frame!==d.frame||JSON.stringify(v.slots)!==JSON.stringify(d.slots)||JSON.stringify(v.filters)!==JSON.stringify(d.filters)}
function anyDirty(s){return s.designs.some(dirty)}
function draftPayload(v,id=v.id){return {id,name:v.name.trim(),frame:v.frame,slots:[...v.slots],filters:[...v.filters],revision:v.revision}}
function renderStudio(s){if(studioSession!==s.active.id){resetStudio();studioSession=s.active.id}const ds=s.designs||[];const k=studioSession+':'+s.captured+':'+s.retakeUsed+':'+ds.map(d=>d.id+'-'+d.revision).join(',');if(k===studioKey)return;studioKey=k;
 if(!ds.length){$('studioPanel').textContent='Đang tạo mẫu mặc định…';return}
 for(const d of ds)getDraft(d);
 for(const id of [...drafts.keys()])if(!ds.some(d=>d.id===id)){drafts.delete(id);copies.delete(id)}
 if(!ds.some(d=>d.id===editing))editing=ds[0].id;
 if(!copies.size)copies.set(ds[0].id,1);
 $('studioRights').textContent=ds.length+' / '+s.active.maxDesigns+' mẫu · '+s.active.includedPrints+' bản in';
 drawStudio(s)
}
function drawStudio(s){const d=s.designs.find(x=>x.id===editing);if(!d)return;const v=getDraft(d);$('studioTabs').replaceChildren(...tabs.map(([id,label])=>{const b=button(label,()=>{if(activeTab!==id){activeTab=id;drawStudio(s);const p=$('studioPanel');p.classList.remove('enter');void p.offsetWidth;p.classList.add('enter')}},id===activeTab?'active':'');b.setAttribute('aria-pressed',String(id===activeTab));return b}));drawPreview(s,d,v);drawPanel(s,d,v)}
function drawPreview(s,d,v){const art=node('div',undefined,'designPaper frame-'+v.frame);
 for(let i=0;i<v.slots.length;i++){const im=picture(studioUrl('/api/client/photo/photo-'+v.slots[i]+'.jpg',s),'Ô '+(i+1));im.className='filter-'+v.filters[i];art.append(im)}
 art.append(node('small','DEOTISBOOTH / DEMO'),shareBadge(s));$('liveDesignPreview').replaceChildren(art);
 $('draftStatus').textContent=dirty(d)?'Có thay đổi chưa lưu: '+d.name:'Đã lưu: '+d.name+' · v'+d.revision;
 const save=button('Lưu mẫu',async()=>{if(!v.name.trim()){message('Nhập tên mẫu');return}if(await run('/api/client/designs',draftPayload(v))){studioKey='';await refresh(true)}},'primary');save.disabled=!dirty(d);
 const undo=button('Hoàn tác',()=>{drafts.delete(d.id);drawStudio(s)});undo.disabled=!dirty(d);
 const clone=button('Lưu thành mẫu mới',async()=>{if(!v.name.trim()){message('Nhập tên mẫu');return}if(await run('/api/client/designs',{...draftPayload(v,null),name:(v.name.trim()+' copy').slice(0,60)})){studioKey='';await refresh(true)}});clone.disabled=s.designs.length>=s.active.maxDesigns;
 $('draftActions').replaceChildren(save,undo,clone)
}
function drawPanel(s,d,v){const panel=$('studioPanel');panel.replaceChildren();
 if(activeTab==='photos'){
  panel.append(node('h3','Chọn ảnh và thứ tự'),node('p','Chọn ô muốn thay, rồi chọn ảnh. Nếu ảnh đã ở ô khác, hai ô sẽ đổi vị trí.','muted'));
  const slots=node('div',undefined,'slotStrip autoGrid');let selectedSlot=0;
  function drawSlots(){slots.replaceChildren(...v.slots.map((n,i)=>{const b=button('Ô '+(i+1),()=>{selectedSlot=i;drawSlots()},i===selectedSlot?'chosen':'');b.prepend(picture(studioUrl('/api/client/photo/photo-'+n+'.jpg',s),'Ảnh '+n));return b}))}
  drawSlots();panel.append(slots);const pool=node('div',undefined,'photoPool autoGrid');for(let n=1;n<=s.captured;n++){const b=button('Ảnh '+n,()=>{const old=v.slots.indexOf(n);if(old>=0){[v.slots[old],v.slots[selectedSlot]]=[v.slots[selectedSlot],v.slots[old]];[v.filters[old],v.filters[selectedSlot]]=[v.filters[selectedSlot],v.filters[old]]}else v.slots[selectedSlot]=n;drawSlots();drawPreview(s,d,v)});b.prepend(picture(studioUrl('/api/client/photo/photo-'+n+'.jpg',s),'Ảnh '+n));pool.append(b)}panel.append(pool)
 }else if(activeTab==='frames'){
  panel.append(node('h3','Chọn khung riêng cho mẫu'));const grid=node('div',undefined,'frameGrid autoGrid');for(const f of s.frames)grid.append(frameCard(f,f===v.frame,()=>{v.frame=f;drawStudio(s)},v.slots.length));panel.append(grid)
 }else if(activeTab==='filters'){
  panel.append(node('h3','Filter từng ảnh'));const slotGrid=node('div',undefined,'filterRows');for(let i=0;i<v.slots.length;i++){const row=node('div',undefined,'filterRow row');row.append(picture(studioUrl('/api/client/photo/photo-'+v.slots[i]+'.jpg',s),'Ô '+(i+1)),node('b','Ô '+(i+1)));const select=node('select');for(const f of s.filters){const o=node('option',filterNames[f]||f);o.value=f;select.append(o)}select.value=v.filters[i];select.onchange=()=>{v.filters[i]=select.value;drawPreview(s,d,v)};row.append(select);slotGrid.append(row)}panel.append(slotGrid,node('h3','Áp dụng toàn bộ'));const row=node('div',undefined,'row');for(const f of s.filters)row.append(button(filterNames[f]||f,()=>{v.filters=v.filters.map(()=>f);drawStudio(s)}));panel.append(row)
 }else if(activeTab==='saved'){
  panel.append(node('h3','Mẫu đã lưu'));const name=node('input');name.value=v.name;name.maxLength=60;name.setAttribute('aria-label','Tên mẫu');name.oninput=()=>{v.name=name.value;drawPreview(s,d,v)};panel.append(name);
  const grid=node('div',undefined,'studioGrid autoGrid');for(const item of s.designs){const card=node('div',undefined,'studioCard surface stack'+(item.id===editing?' active':''));card.append(picture(studioUrl('/api/client/design-photo/'+item.id,s)+'&rev='+item.revision,item.name),node('b',item.name+(dirty(item)?' *':'')),button('Chỉnh mẫu',()=>{editing=item.id;activeTab='photos';drawStudio(s)}));const del=button('Xóa',async()=>{if(await askDialog('Xóa mẫu '+item.name+'?','Ảnh gốc vẫn được giữ.'))run('/api/client/designs/'+item.id+'/delete')});del.disabled=s.designs.length<=1;card.append(del);grid.append(card)}panel.append(grid)
 }else if(activeTab==='retake'){
  panel.append(node('h3','Chụp lại ảnh đã chọn'),node('p',s.retakeUsed?'Đã sử dụng lượt miễn phí. Mua thêm lượt chưa có.':'Còn 1 lượt miễn phí (tối đa 4 ảnh). Mẫu đã lưu và ảnh gốc không bị thay thế.','muted'));
  const pool=node('div',undefined,'photoPool autoGrid');for(let n=1;n<=s.captured;n++){const b=button('Ảnh '+n,()=>{if(retakeSet.has(n))retakeSet.delete(n);else if(retakeSet.size<4)retakeSet.add(n);drawStudio(s)},retakeSet.has(n)?'chosen':'');b.prepend(picture(studioUrl('/api/client/photo/photo-'+n+'.jpg',s),'Ảnh '+n));b.disabled=s.retakeUsed;pool.append(b)}panel.append(pool);
  const go=button('Chụp lại '+retakeSet.size+' ảnh',async()=>{if(anyDirty(s)){message('Lưu hoặc hoàn tác thay đổi trước khi chụp lại.');return}if(await askDialog('Bắt đầu lượt chụp lại?','Sử dụng một lượt miễn phí. Ảnh gốc được giữ.')){if(await run('/api/client/retake',{photos:[...retakeSet]}))retakeSet.clear()}},'primary');go.disabled=s.retakeUsed||!retakeSet.size;panel.append(go)
 }else{
  panel.append(node('h3','Chọn mẫu và số bản in'),node('p','Gói gồm '+s.active.includedPrints+' bản. Mua thêm chưa có backend, không thể thu phụ phí.','muted'));
  const total=node('p');const go=button('Xác nhận in Demo',async()=>{if(anyDirty(s)){message('Lưu hoặc hoàn tác mọi mẫu đang chỉnh trước khi in.');return}const selections=s.designs.map(x=>({designId:x.id,copies:copies.get(x.id)||0})).filter(x=>x.copies>0);const n=selections.reduce((a,b)=>a+b.copies,0);if(n<1||n>s.active.includedPrints)return;if(await askDialog('Xác nhận '+n+' bản in?', 'Mẫu đã chọn sẽ được thêm vào trang tải ảnh. Không in vật lý.',{confirmText:'Xác nhận in'}))run('/api/client/checkout',{selections})},'primary');
  function update(){const n=s.designs.reduce((a,x)=>a+(copies.get(x.id)||0),0);total.textContent='Tổng '+n+' / '+s.active.includedPrints+' bản';go.disabled=n<1||n>s.active.includedPrints||anyDirty(s)}
  for(const x of s.designs){const row=node('div',undefined,'printRow row');row.append(picture(studioUrl('/api/client/design-photo/'+x.id,s)+'&rev='+x.revision,x.name),node('b',x.name));const minus=button('−',()=>{copies.set(x.id,Math.max(0,(copies.get(x.id)||0)-1));drawPanel(s,d,v)}),num=node('span',String(copies.get(x.id)||0)),plus=button('+',()=>{copies.set(x.id,Math.min(s.active.includedPrints,(copies.get(x.id)||0)+1));drawPanel(s,d,v)});row.append(minus,num,plus);panel.append(row)}
  if(anyDirty(s))panel.append(node('p','Có mẫu chưa lưu. Hãy lưu hoặc hoàn tác trước khi xác nhận.','message'));update();panel.append(total,go)
 }
}
function renderDelivery(s){const key=s.active.id+':'+s.checkout.map(x=>x.designId+':'+x.revision+':'+x.copies).join(',');if(key===deliveryKey)return;deliveryKey=key;$('deliveryItems').replaceChildren(...s.checkout.map(x=>{const d=s.designs.find(v=>v.id===x.designId),card=node('div',undefined,'studioCard surface stack'),url=studioUrl('/api/client/delivery/'+x.designId,s),a=node('a','Tải JPEG','downloadLink');a.href=url;a.download='DeoTisBooth-'+x.designId+'.jpg';const photo=node('div',undefined,'photoStage');photo.append(picture(url,d?.name||'Ảnh ghép'),shareBadge(s));card.append(photo,node('b',(d?.name||'Mẫu')+' · '+x.copies+' bản'),a);return card}))}
