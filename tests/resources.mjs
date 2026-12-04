import assert from 'node:assert/strict';import fs from 'node:fs/promises';import path from 'node:path';import {startApp,browser,evidence} from './harness.mjs';
const data=path.resolve('artifacts/gate-07/data-'+Date.now());await fs.mkdir(data,{recursive:true});const app=await startApp('samples/Hello/bin/Debug/net10.0/Hello.dll',5187,{ASPNETCORE_ENVIRONMENT:'Development',DataDirectory:data});let chrome;const checks=[];
try{
 chrome=await browser();const context=await chrome.newContext();const page=await context.newPage();const errors=[];page.on('pageerror',e=>errors.push(e.message));
 await page.goto(app.url+'/demo/login');await page.getByRole('button',{name:'Masuk',exact:true}).click();await page.getByRole('heading',{name:'Todo tersimpan'}).waitFor();
 await page.goto(app.url+'/resources/todos');await page.getByRole('heading',{name:'Resource Todo'}).waitFor();await page.getByText('Belum ada data.',{exact:true}).waitFor();
 await page.locator('summary').click();await page.getByLabel('Tugas',{exact:true}).fill('   ');await page.getByRole('button',{name:'Tambah tugas',exact:true}).click();await page.getByRole('alert').waitFor();assert.equal(await page.locator('input[aria-invalid=true]').count(),1);checks.push('Generated DataAnnotations form and field errors');
 await page.getByLabel('Tugas',{exact:true}).fill('<img src=x onerror=alert(1)>');await page.getByRole('button',{name:'Tambah tugas',exact:true}).click();await page.getByRole('cell',{name:'<img src=x onerror=alert(1)>',exact:true}).waitFor();assert.equal(await page.locator('img').count(),0);assert.equal(await page.getByLabel('Tugas',{exact:true}).inputValue(),'');checks.push('Schema form create, refresh, reset and escaped table cells');
 const payload=await(await context.request.get(app.url+'/resources/todos',{headers:{'X-Shard':'1'}})).json();
 const post=(action,input,headers={})=>context.request.post(app.url+'/resources/todos/_actions/'+action,{headers:{'X-CSRF-TOKEN':payload.csrf,'X-Shard-Build':payload.buildId,...headers},data:input});
 for(let i=0;i<12;i++)assert.equal((await post('create',{text:'Task '+String(i).padStart(2,'0')})).status(),200);
 await page.reload();assert.equal(await page.locator('tbody tr').count(),10);await page.getByRole('button',{name:'Berikutnya'}).click();assert.equal(await page.locator('tbody tr').count(),3);
 await page.getByRole('button',{name:'Tugas',exact:true}).click();assert.equal(await page.locator('tbody tr').count(),10);
 await page.getByLabel('Cari data').fill('Task 11');assert.equal(await page.locator('tbody tr').count(),1);await page.getByRole('cell',{name:'Aktif',exact:true}).waitFor();checks.push('Local bounded paging, sorting, filtering and custom cell snippet');
 await page.getByRole('button',{name:'Hapus',exact:true}).click();await page.getByText('Belum ada data.',{exact:true}).waitFor();checks.push('Custom row action with hidden id/version');
 const anonymous=await chrome.newContext();assert.equal((await anonymous.request.post(app.url+'/resources/todos/_actions/create',{data:{text:'anonymous'}})).status(),401);
 assert.equal((await post('create',{text:'forged'},{'X-CSRF-TOKEN':'wrong'})).status(),400);assert.equal((await post('create',{text:'forged',owner:'other'})).status(),400);checks.push('Resource actions keep auth, CSRF and input boundaries');
 await fs.mkdir('artifacts/screenshots/0.7',{recursive:true});for(const width of [375,768,1440]){await page.setViewportSize({width,height:900});await page.screenshot({path:`artifacts/screenshots/0.7/resource-${width}.png`});assert.ok(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth));}
 assert.deepEqual(errors,[]);checks.push('Three viewport widths, no overflow or browser exceptions');await evidence('0.7',{status:'passed',checks});console.log(checks.join('\n'));
}finally{if(chrome)await chrome.close();await app.stop();await fs.writeFile('artifacts/gate-07-app.log',app.log());}
