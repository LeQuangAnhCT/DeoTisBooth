function askDialog(title,body,{value=null,readOnly=false,confirmText='Xác nhận'}={}){
 const d=document.getElementById('appDialog');if(d.open)return Promise.resolve(null);
 const input=d.querySelector('input'),yes=d.querySelector('[data-yes]'),no=d.querySelector('[data-no]');
 d.querySelector('h2').textContent=title;d.querySelector('p').textContent=body;
 input.hidden=value===null;input.value=value??'';input.readOnly=readOnly;yes.textContent=confirmText;no.hidden=readOnly;
 return new Promise(resolve=>{d.addEventListener('close',()=>{resolve(d.returnValue==='yes'?(value===null?true:input.value):null);input.value='';},{once:true});d.returnValue='';d.showModal();if(value!==null){input.focus();input.select()}else yes.focus()});
}
