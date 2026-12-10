// Studio UI is intentionally independent from network polling. Rebuild only
// when the session, design revisions or photo pool change.
let studioRenderKey='', studioEditing='', frameRenderKey='', deliveryRenderKey='';
const frameNames={classic:'Classic White',ivory:'Champagne Ivory',noir:'Noir'};
const filterNames={original:'Gốc',mono:'Đen trắng',warm:'Ấm',cool:'Lạnh'};
function node(tag,text,cls){const e=document.createElement(tag);if(text!==undefined)e.textContent=text;if(cls)e.className=cls;return e}
function studioButton(text,handler,primary=false){const b=node('button',text,primary?'primary':'');b.type='button';b.onclick=handler;return b}
function choice(items,value){const select=node('select');for(const [v,label] of items){const o=node('option',label);o.value=String(v);select.append(o)}select.value=String(value);return select}
function field(label,control){const l=node('label',label);l.append(control);return l}
function picture(url,alt){const im=node('img');im.src=url;im.alt=alt;im.loading='lazy';return im}
function studioUrl(path,s){return path+'?order='+encodeURIComponent(s.active.id)}
function renderFrames(s){
 const key=s.active.id+':'+s.initialFrame;if(key===frameRenderKey)return;frameRenderKey=key;
 $('frameCards').replaceChildren(...s.frames.map(f=>{const b=studioButton(frameNames[f]||f,()=>run('/api/client/frame',{frame:f}));b.className='frameChoice frame-'+f+(f===s.initialFrame?' chosen':'');const art=node('div',undefined,'frameMini');for(let i=0;i<Math.min(4,s.active.slotCount||s.active.snapshot.shots);i++)art.append(node('span'));b.prepend(art);return b}))
}
function renderStudio(s){
 const ds=s.designs||[];const key=s.active.id+':'+s.captured+':'+s.retakeUsed+':'+ds.map(d=>d.id+'-'+d.revision).join(',');
 if(key===studioRenderKey)return;studioRenderKey=key;
 if(!ds.length){$('savedDesigns').textContent='Đang tạo mẫu mặc định...';$('designEditor').replaceChildren();$('retakeEditor').replaceChildren();$('checkoutEditor').replaceChildren();return}
 if(!ds.some(d=>d.id===studioEditing))studioEditing=ds[0].id;
 const current=ds.find(d=>d.id===studioEditing);
 $('savedDesigns').replaceChildren(...ds.map(d=>{
  const card=node('div',undefined,'studioCard'+(d.id===studioEditing?' active':''));
  card.append(picture(studioUrl('/api/client/design-photo/'+d.id,s)+'&rev='+d.revision,d.name),node('b',d.name),node('small',frameNames[d.frame]||d.frame));
  card.append(studioButton('Chỉnh sửa',()=>{studioEditing=d.id;studioRenderKey='';renderStudio(s)}));
  const copy=studioButton('Nhân bản',async()=>{if(await run('/api/client/designs',{name:(d.name+' copy').slice(0,60),frame:d.frame,slots:d.slots,filters:d.filters})){studioRenderKey='';await refresh()}});
  copy.disabled=ds.length>=s.active.maxDesigns;card.append(copy);
  const del=studioButton('Xóa mẫu',()=>{if(confirm('Xóa mẫu này? Ảnh gốc vẫn được giữ.'))run('/api/client/designs/'+d.id+'/delete')});del.disabled=ds.length<=1;card.append(del);return card
 }));
 const editor=node('div',undefined,'studioEditor');const name=node('input');name.value=current.name;name.maxLength=60;
 const frame=choice(s.frames.map(f=>[f,frameNames[f]||f]),current.frame);editor.append(node('h3','Chỉnh mẫu'),field('Tên mẫu',name),field('Khung',frame));
 const slots=[],filters=[];const slotGrid=node('div',undefined,'grid');
 for(let i=0;i<current.slots.length;i++){
  const group=node('div',undefined,'studioSlot');const photo=choice(Array.from({length:s.captured},(_,j)=>[j+1,'Ảnh '+(j+1)]),current.slots[i]);
  const filter=choice(s.filters.map(f=>[f,filterNames[f]||f]),current.filters[i]);slots.push(photo);filters.push(filter);
  const im=picture(studioUrl('/api/client/photo/photo-'+photo.value+'.jpg',s),'Ảnh đã chọn');
  photo.onchange=()=>{im.src=studioUrl('/api/client/photo/photo-'+photo.value+'.jpg',s)};
  group.append(node('b','Ô '+(i+1)),im,field('Ảnh',photo),field('Filter',filter));slotGrid.append(group);
 }
 editor.append(slotGrid);
 const allFilters=choice(s.filters.map(f=>[f,filterNames[f]||f]),'original');
 editor.append(field('Filter cho cả mẫu',allFilters),studioButton('Áp dụng cho tất cả',()=>filters.forEach(f=>f.value=allFilters.value)));
 function draft(id){return {id,name:name.value.trim(),frame:frame.value,slots:slots.map(v=>Number(v.value)),filters:filters.map(v=>v.value),revision:current.revision}}
 const save=studioButton('Lưu thay đổi',()=>run('/api/client/designs',draft(current.id)),true);
 const asNew=studioButton('Lưu thành mẫu mới',()=>run('/api/client/designs',draft(null)));asNew.disabled=ds.length>=s.active.maxDesigns;
 editor.append(save,asNew);$('designEditor').replaceChildren(editor);
 const retake=node('div',undefined,'studioEditor');retake.append(node('h3','Chụp lại có chọn ảnh'),node('p',s.retakeUsed?'Đã dùng lượt miễn phí. Lượt trả phí chưa có trong bản demo.':'Chọn tối đa 4 ảnh cần chụp lại. Ảnh cũ và mẫu đã lưu không đổi.'));
 const checks=[];const pool=node('div',undefined,'studioGrid');
 for(let i=1;i<=s.captured;i++){const item=node('label',undefined,'studioCard');const c=node('input');c.type='checkbox';c.disabled=s.retakeUsed;checks.push(c);item.append(picture(studioUrl('/api/client/photo/photo-'+i+'.jpg',s),'Ảnh '+i),c,node('span','Ảnh '+i));pool.append(item)}
 retake.append(pool);const rb=studioButton('Chụp lại ảnh đã chọn',()=>{const photos=checks.flatMap((c,i)=>c.checked?[i+1]:[]);if(!photos.length||photos.length>4){message('Chọn từ 1 đến 4 ảnh.');return}run('/api/client/retake',{photos})});rb.disabled=s.retakeUsed;retake.append(rb);$('retakeEditor').replaceChildren(retake);
 const checkout=node('div',undefined,'studioEditor');checkout.append(node('h3','Chọn mẫu để in'),node('p','Gói có '+s.active.includedPrints+' bản in. Bản demo chưa hỗ trợ mua thêm.'));
 const quantities=[];for(let i=0;i<ds.length;i++){const input=node('input');input.type='number';input.min='0';input.max=String(s.active.includedPrints);input.step='1';input.value=i===0?'1':'0';quantities.push(input);checkout.append(field(ds[i].name,input))}
 const total=node('p','');function count(){total.textContent='Tổng: '+quantities.reduce((a,b)=>a+Number(b.value||0),0)+' / '+s.active.includedPrints+' bản'}quantities.forEach(i=>i.oninput=count);count();checkout.append(total,studioButton('Xác nhận in mô phỏng',()=>{const selections=ds.map((d,i)=>({designId:d.id,copies:Number(quantities[i].value)})).filter(x=>x.copies>0);if(!selections.length||selections.some(x=>!Number.isInteger(x.copies))||selections.reduce((a,b)=>a+b.copies,0)>s.active.includedPrints){message('Kiểm tra số bản in trong gói.');return}run('/api/client/checkout',{selections})},true));$('checkoutEditor').replaceChildren(checkout);
}
function renderDelivery(s){
 const key=s.active.id+':'+s.checkout.map(x=>x.designId+':'+x.revision+':'+x.copies).join(',');if(key===deliveryRenderKey)return;deliveryRenderKey=key;
 $('deliveryItems').replaceChildren(...s.checkout.map(x=>{const d=s.designs.find(v=>v.id===x.designId),card=node('div',undefined,'studioCard'),url=studioUrl('/api/client/delivery/'+x.designId,s),a=node('a','Tải JPEG','downloadLink');a.href=url;a.download='DeoTisBooth-'+x.designId+'.jpg';card.append(picture(url,d?.name||'Ảnh ghép'),node('b',(d?.name||'Mẫu')+' · '+x.copies+' bản'),a);return card}))
}
