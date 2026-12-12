// Shared realtime transport for both local WebView2 pages. HTTP snapshots and
// mutations retain their original auth/validation. Poll only while disconnected.
function connectRealtime(path,onChange,onDown=()=>{}){
 let closed=false,connected=false,scheduled=false;
 const source=new EventSource(path);
 function update(){
  if(closed||scheduled)return;scheduled=true;
  queueMicrotask(()=>{scheduled=false;if(!closed)onChange()});
 }
 source.onopen=()=>{connected=true;document.body.dataset.realtime='connected';update()};
 source.onmessage=update;
 source.onerror=()=>{if(closed)return;const was=connected;connected=false;document.body.dataset.realtime='reconnecting';if(was)onDown();update()};
 const fallback=setInterval(()=>{if(!connected)update()},5000);
 return ()=>{closed=true;clearInterval(fallback);source.close();document.body.dataset.realtime='disconnected'};
}
