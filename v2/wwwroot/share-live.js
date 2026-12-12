// The token is already part of this page's address. Never expose kiosk APIs.
(() => {
 const url=location.pathname.replace(/\/$/,'');
 if(!/^\/share\/[a-fA-F0-9]{64}$/.test(url))return;
 const stream=new EventSource(url+'/events');
 let pending=false,busy=false;
 async function update(){
  if(busy){pending=true;return}busy=true;
  try{
   const r=await fetch(url,{cache:'no-store'});if(!r.ok)return;
   const doc=new DOMParser().parseFromString(await r.text(),'text/html');
   const next=doc.querySelector('main'),current=document.querySelector('main');
   if(next&&current&&next.innerHTML!==current.innerHTML)current.replaceChildren(...next.childNodes);
  }catch{}finally{busy=false;if(pending){pending=false;queueMicrotask(update)}}
 }
 stream.onmessage=update;
 window.addEventListener('pagehide',()=>stream.close(),{once:true});
})();
