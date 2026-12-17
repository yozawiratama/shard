import {getContext} from 'svelte';
export const CONTEXT=Symbol.for('shard.page');
export const FORM=Symbol.for('shard.form');
export function pageContext(){const context=getContext(CONTEXT);if(!context)throw new Error('Component must be inside a Shard page.');return context;}
export function formContext(){const context=getContext(FORM);if(!context)throw new Error('Component must be inside a Shard <Form>.');return context;}
// Data returned by Load in apps/_Layout.shard. Reads stay reactive: the values follow every navigation.
export function useLayout(){
  const context=pageContext(),data=()=>context.get().layout||{};
  return new Proxy({},{get:(_,key)=>data()[key],has:(_,key)=>key in data(),ownKeys:()=>Reflect.ownKeys(data()),getOwnPropertyDescriptor:(_,key)=>key in data()?{value:data()[key],enumerable:true,configurable:true}:undefined});
}
export function actionUrl(ref,context,args){
  if(typeof ref==='string'){if(!ref.startsWith('/')||ref.startsWith('//')||ref.includes('\\'))throw new Error('Action URL must be local.');return ref;}
  const current=context.get();
  const base=ref.key===current.key?new URL(current.url,'http://shard.local').pathname:ref.route.replace(/\{([a-z][a-z0-9_]*)\}/g,(_,name)=>{if(args?.[name]===undefined)throw new Error('Missing route argument '+name);return encodeURIComponent(String(args[name]));});
  return base.replace(/\/$/,'')+'/_actions/'+ref.name;
}
export async function invoke(ref,input={},args,provided){
  const context=provided||pageContext(),current=context.get();
  const response=await fetch(actionUrl(ref,context,args),{method:'POST',headers:{'Content-Type':'application/json','X-Shard':'1','X-Shard-Build':current.buildId,'X-CSRF-TOKEN':current.csrf},body:JSON.stringify(input)});
  const result=await response.json().catch(()=>({kind:'error',errors:{_form:response.status===401?'Silakan masuk kembali.':response.status===403?'Akses ditolak.':'Permintaan gagal ('+response.status+').'}}));
  if(result.kind==='reload'){location.reload();return result;}
  if(!response.ok)return {...result,ok:false,status:response.status};
  if(result.kind==='redirect'){await context.navigate(result.url,true);return {...result,ok:true};}
  if(result.kind==='refresh')try{await context.refresh();}catch{return{ok:true,refreshFailed:true,errors:{_form:'Perubahan tersimpan, tetapi layar gagal dimuat ulang. Muat ulang halaman; jangan kirim ulang perubahan.'}};}
  return {...result,ok:true};
}
export function bindActions(refs){const context=pageContext();return Object.fromEntries(Object.entries(refs).map(([name,ref])=>[name,(input,args)=>invoke(ref,input,args,context)]));}
export function activateUpdate(){navigator.serviceWorker?.getRegistration().then(r=>r?.waiting?.postMessage('activate-update'));}
