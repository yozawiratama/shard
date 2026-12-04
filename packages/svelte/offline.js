// Explicit account scope; account data is never cached automatically.
export function createOfflineStore(accountScope){
  if(!accountScope||typeof accountScope!=='string')throw new Error('An explicit account scope is required.');
  const open=()=>new Promise((resolve,reject)=>{const r=indexedDB.open('shard-data:'+accountScope,1);r.onupgradeneeded=()=>r.result.createObjectStore('items');r.onsuccess=()=>resolve(r.result);r.onerror=()=>reject(r.error);});
  async function operation(mode,work){const db=await open();try{return await new Promise((resolve,reject)=>{const tx=db.transaction('items',mode);const request=work(tx.objectStore('items'));tx.oncomplete=()=>resolve(request?.result);tx.onerror=()=>reject(tx.error);tx.onabort=()=>reject(tx.error);});}finally{db.close();}}
  return{get:key=>operation('readonly',s=>s.get(key)),set:(key,value)=>operation('readwrite',s=>s.put(value,key)),remove:key=>operation('readwrite',s=>s.delete(key)),clear:()=>operation('readwrite',s=>s.clear())};
}
