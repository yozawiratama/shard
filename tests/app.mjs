import assert from 'node:assert/strict';import fs from 'node:fs/promises';import path from 'node:path';
import {startApp,browser,evidence} from './harness.mjs';
const data=path.resolve('artifacts/gate-06/data-'+Date.now());await fs.mkdir(data,{recursive:true});
const app=await startApp('samples/Hello/bin/Debug/net10.0/Hello.dll',5186,{ASPNETCORE_ENVIRONMENT:'Development',DataDirectory:data});
let chrome;const checks=[];
try{
 chrome=await browser();const errors=[];
 async function account(name){const context=await chrome.newContext();const page=await context.newPage();page.on('pageerror',e=>errors.push(e.message));await page.goto(app.url+'/demo/login');await page.getByLabel('Akun',{exact:true}).selectOption(name);await page.getByRole('button',{name:'Masuk',exact:true}).click();await page.getByRole('heading',{name:'Todo tersimpan'}).waitFor();return{context,page};}
 const alice=await account('alice'),bob=await account('bob'),editor=await account('editor');
 const get=async(user,url)=>{const response=await user.context.request.get(app.url+url,{headers:{'X-Shard':'1'}});return {response,payload:response.ok()?await response.json():null};};
 const action=async(user,url,name,input,override={})=>{const {payload}=await get(user,url);return user.context.request.post(app.url+url.replace(/\/$/,'')+'/_actions/'+name,{headers:{'X-Shard':'1','X-Shard-Build':payload.buildId,'X-CSRF-TOKEN':payload.csrf,...override},data:input});};
 assert.equal((await alice.context.request.post(app.url+'/todo/_actions/add',{data:{text:'forged'}})).status(),400);
 assert.equal((await action(alice,'/todo','add',{text:'   '})).status(),422);
 assert.equal((await action(alice,'/todo','add',{text:'forged',owner:'bob'})).status(),400);
 assert.equal((await action(alice,'/todo','add',{text:'stale'},{'X-Shard-Build':'wrong'})).status(),409);
 await alice.page.getByLabel('Tugas baru').fill('Alice persisted');await alice.page.getByRole('button',{name:'Tambah',exact:true}).click();await alice.page.getByText('Alice persisted',{exact:true}).waitFor();await alice.page.reload();await alice.page.getByText('Alice persisted',{exact:true}).waitFor();
 const a=(await get(alice,'/todo')).payload;const b=(await get(bob,'/todo')).payload;assert.equal(a.data.items.length,1);assert.equal(b.data.items.length,0);
 const item=a.data.items[0];
 assert.equal((await action(bob,'/todo','setDone',{id:item.id,version:item.version,done:true})).status(),404);
 assert.equal((await action(alice,'/todo','setDone',{id:item.id,version:item.version,done:true})).status(),200);
 assert.equal((await action(alice,'/todo','setDone',{id:item.id,version:item.version,done:false})).status(),409);
 assert.equal((await get(alice,'/todo')).payload.data.items[0].done,true);
 checks.push('Todo persistence, ownership, validation, CSRF, stale build and version conflict');
 const created=await(await action(alice,'/admin/posts','create',{})).json();const edit=created.url;
 const draft=(await get(alice,edit)).payload.data;const slug='gate-06-'+Date.now();const text='<img src=x onerror=alert(1)>\nAman sebagai teks.';
 assert.equal((await action(alice,edit,'save',{title:'Artikel Shard',slug,body:text,version:draft.version})).status(),200);
 assert.equal((await bob.context.request.get(app.url+edit,{headers:{'X-Shard':'1'}})).status(),404);
 assert.equal((await alice.context.request.get(app.url+'/blog/'+slug)).status(),404);
 const saved=(await get(alice,edit)).payload.data;
 assert.equal((await action(alice,edit,'publish',{version:saved.version})).status(),403);
 assert.equal((await action(editor,edit,'publish',{version:saved.version})).status(),200);
 assert.equal((await action(editor,edit,'save',{title:'Stale',slug,body:'stale',version:saved.version})).status(),409);
 const article=await alice.context.request.get(app.url+'/blog/'+slug);assert.equal(article.status(),200);const html=await article.text();assert.equal(await alice.page.evaluate(source=>new DOMParser().parseFromString(source,'text/html').querySelector('h1')?.textContent,html),'Artikel Shard');assert.ok(!html.includes('<img src=x'));
 await alice.page.goto(app.url+'/blog/'+slug);await alice.page.getByRole('heading',{name:'Artikel Shard'}).waitFor();assert.equal(await alice.page.locator('img').count(),0);
 checks.push('Blog draft privacy, Author/Editor policy, concurrency, SSR HTML and hydration');
 for(const route of ['/apps/Todo.shard','/_shard/server/renderer.mjs','/_shard/app.js.map'])assert.equal((await alice.context.request.get(app.url+route)).status(),404);
 const js=await(await alice.context.request.get(app.url+'/_shard/app.js')).text();assert.ok(!js.includes('User.FindFirstValue'));assert.ok(!js.includes('SELECT id,owner'));assert.ok(!js.includes('client_secret'));
 const css=await(await alice.context.request.get(app.url+'/_shard/style.css')).text();assert.ok(!css.includes('<script>'),'CSS must contain compiled CSS, not Svelte source');
 checks.push('Server source, SQL and renderer files excluded from browser assets');
 const manifest=await(await alice.context.request.get(app.url+'/manifest.webmanifest')).json();assert.equal(manifest.display,'standalone');assert.ok(manifest.icons.length>0);
 await alice.page.evaluate(async()=>{await navigator.serviceWorker.ready;});
 await alice.context.setOffline(true);await alice.page.goto(app.url+'/blog',{waitUntil:'domcontentloaded'});await alice.page.getByRole('heading',{name:'Koneksi diperlukan'}).waitFor();await alice.context.setOffline(false);
 checks.push('PWA manifest, service worker and safe offline navigation');
 await alice.page.goto(app.url+'/todo');
 await fs.mkdir('artifacts/screenshots/0.6',{recursive:true});
 for(const width of [375,768,1440]){await alice.page.setViewportSize({width,height:900});await alice.page.screenshot({path:`artifacts/screenshots/0.6/todo-${width}.png`});assert.ok(await alice.page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth));}
 assert.deepEqual(errors,[]);checks.push('No browser exceptions; three viewport widths without overflow');
 await evidence('0.6-app',{status:'passed',checks,dataDirectory:data});console.log(checks.join('\n'));
}finally{if(chrome)await chrome.close();await app.stop();await fs.writeFile('artifacts/gate-06-app.log',app.log());}
