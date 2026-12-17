// Shard declarations (@page, @use, @inject, @load, @action), varian B. After the header is rewritten
// into C#, build errors and editor features inside the user's code must still point at the right place
// in the .shard file; the runtime must behave exactly like the classic block.
import assert from 'node:assert/strict';
import fs from 'node:fs/promises';
import path from 'node:path';
import {spawn,spawnSync} from 'node:child_process';
import {startApp,browser} from './harness.mjs';
const checks=[],findings=[];
const compiler=path.resolve('src/Shard.Compiler/bin/Debug/net10.0/Shard.Compiler.dll');

// ---- rewriting rules (no build) ----
const rules=path.resolve('artifacts/syntax/rules-'+Date.now());
async function extract(name,text,message){
 const project=path.join(rules,name);await fs.mkdir(path.join(project,'apps'),{recursive:true});await fs.writeFile(path.join(project,'apps/Index.shard'),text);
 const result=spawnSync('dotnet',[compiler,'extract',project,path.join(project,'obj/shard')],{encoding:'utf8',windowsHide:true});
 if(message){assert.notEqual(result.status,0,name+' must be rejected');assert.match(result.stderr,message,name);return;}
 assert.equal(result.status,0,name+': '+result.stderr);
 const dir=path.join(project,'obj/shard');return fs.readFile(path.join(dir,(await fs.readdir(dir)).find(f=>f.endsWith('.g.cs'))),'utf8');
}
const code=await extract('types',[
 '@page requires A requires B',
 '@use System.Text',
 '// comments are allowed between declarations',
 '@inject Repository db',
 '@load anyone render server => new Data()',
 '@action go(',
 '    text: string(..200),',
 '    title: string(3..50),',
 '    id: int(1..),',
 '    score: double(0..1),',
 '    pick: "a" | "b",',
 '    note?: string,',
 '    count: int?,',
 '    slug: string(..120) matches /^[a-z0-9]+(?:-[a-z0-9]+)*$/,',
 '    [EmailAddress] email: string',
 ') anyone {',
 '}',
 '@{ public record Data(); }',
 '<h1>x</h1>'].join('\n'));
for(const expected of ['[Authorize(Policy = "A"), Authorize(Policy = "B")]','using System.Text;','[global::Shard.AspNetCore.Inject] private Repository db => Service<Repository>();','[AllowAnonymous, Render(RenderMode.Server)] public async global::System.Threading.Tasks.Task<Data> Load()','// comments are allowed',
 '[global::Shard.AspNetCore.Action, AllowAnonymous]','[Required, StringLength(200)] string text','[Required, StringLength(50, MinimumLength = 3)] string title',
 '[Range(1, int.MaxValue)] int id','[Range(0, 1)] double score','[Required, AllowedValues("a", "b")] string pick','string? note','int? count',
 'RegularExpression(@"^[a-z0-9]+(?:-[a-z0-9]+)*$")','[EmailAddress] [Required] string email','return Refresh(); }'])
 assert.ok(code.includes(expected),'generated C# lacks: '+expected+'\n'+code);
assert.ok(!(await extract('markup-only','<h1>Only markup</h1>\n')).includes('Action'),'a page without server code compiles');
checks.push('rewrite: markup-only page, comments, @load anyone/render, page clauses, @use, @inject, anyone, string/int/double ranges, choices, optional, matches, C# attribute escape hatch, implicit Refresh');
for(const [name,text,message]of[
 ['page-anyone','@page anyone\n<h1>x</h1>',/@page anyone is not supported/],
 ['page-late','@action go() anyone {}\n@page dev\n<h1>x</h1>',/Index\.shard\(2,1\): error SHARD001: @page and @use come before/],
 ['no-input-list','@action go anyone {}\n<h1>x</h1>',/@action expects/],
 ['bad-input','@action go(text string) anyone {}\n<h1>x</h1>',/Write input as name: type/],
 ['bad-choice','@action go(x: "a" | b) anyone {}\n<h1>x</h1>',/choice is written/],
 ['bad-access','@action go() public {}\n<h1>x</h1>',/Unknown clause "public"/],
 ['bad-inject','@inject Repository\n<h1>x</h1>',/@inject expects/],
 ['load-render','@load render sideways => new Data()\n@{ public record Data(); }\n<h1>x</h1>',/Unknown clause "render"/],
 ['load-no-data','@load => 1\n<h1>x</h1>',/@load returns a record named Data/],
 ['csharp-syntax','@action go() anyone {\n    var x = ;\n}\n<h1>x</h1>',/Index\.shard\(2,\d+\): error SHARD001: Invalid C# member declarations/],
 ['range-type','@action go(x: bool(1..2)) anyone {}\n<h1>x</h1>',/range applies to string, int or double/],
])await extract(name,text,message);
checks.push('rewrite errors: page anyone, late @page, missing input list, untyped input, bad choice, unknown access, bad @inject, render clause, @load without Data, C# syntax error located, range on bool');

// ---- build errors inside user code keep their .shard position ----
const todoFile=path.resolve('samples/Hello/apps/Todo.shard'),todo=await fs.readFile(todoFile,'utf8');
const position=(text,needle)=>{const at=text.indexOf(needle);const before=text.slice(0,at);return {line:before.split('\n').length,column:at-before.lastIndexOf('\n')};};
try{
 const broken=todo.replace('db.AddTodo(','db.AddTodoo(').replace('=> Outcome(db.SetTodo(Owner, id, version, done))','=> Outcomee(db.SetTodo(Owner, id, version, done))');
 await fs.writeFile(todoFile,broken);
 const result=spawnSync('dotnet',['build','samples/Hello/Hello.csproj','--disable-build-servers','-m:1','-v:minimal','-nologo'],{encoding:'utf8',windowsHide:true});assert.notEqual(result.status,0);
 const out=result.stdout+result.stderr;
 const block=position(broken,'AddTodoo'),inline=position(broken,'Outcomee');
 assert.match(out,new RegExp('Todo\\.shard\\('+block.line+','+block.column+'\\).*CS1061'),'error in a block body keeps line and column: '+out.split('\n').filter(l=>l.includes('Todo.shard')).join('\n'));
 const reported=out.match(new RegExp('Todo\\.shard\\('+inline.line+',(\\d+)\\).*CS0103'));assert.ok(reported,'error in an expression body keeps its line');
 assert.equal(Number(reported[1]),inline.column,'error in a one-line expression body keeps its column (enhanced #line)');
}finally{await fs.writeFile(todoFile,todo);}
checks.push('build: errors in block and one-line expression bodies map to exact line and column');

// ---- editor worker on the new syntax ----
const worker=spawn('dotnet',[compiler,'language',path.resolve('samples/Hello'),'--stdio'],{windowsHide:true,stdio:['pipe','pipe','pipe']});
const ask=request=>new Promise((resolve,reject)=>{let data='';const on=chunk=>{data+=chunk;if(data.includes('\n')){worker.stdout.off('data',on);resolve(JSON.parse(data));}};worker.stdout.on('data',on);worker.on('error',reject);worker.stdin.write(JSON.stringify(request)+'\n');});
const offset=(text,needle,extra=0)=>text.indexOf(needle)+extra;
const zero=(text,needle)=>{const p=position(text,needle);return {line:p.line-1,column:p.column-1};};
try{
 const loginFile=path.resolve('samples/Hello/apps/demo/Login.shard'),login=await fs.readFile(loginFile,'utf8');
 for(const [file,text]of[[loginFile,login],[todoFile,todo]])assert.deepEqual((await ask({file,text,position:0,operation:'diagnostics'})).diagnostics,[],path.basename(file)+' is clean in the editor');
 const b1=todo.replace('db.AddTodo(','db.AddTodoo('),d1=(await ask({file:todoFile,text:b1,position:0,operation:'diagnostics'})).diagnostics;
 assert.deepEqual(d1.map(d=>[d.line,d.column]),[[zero(b1,'AddTodoo').line,zero(b1,'AddTodoo').column]],'block body error position: '+JSON.stringify(d1));
 const b2=todo.replace('=> Outcome(db.SetTodo(Owner, id, version, done))','=> Outcomee(db.SetTodo(Owner, id, version, done))'),d2=(await ask({file:todoFile,text:b2,position:0,operation:'diagnostics'})).diagnostics;
 assert.deepEqual(d2.map(d=>[d.line,d.column]),[[zero(b2,'Outcomee').line,zero(b2,'Outcomee').column]],'one-line expression body error position: '+JSON.stringify(d2));
 const c=todo.replace('text.Trim()','text.'),completion=await ask({file:todoFile,text:c,position:offset(c,'text.',5),operation:'completion'});
 assert.ok(completion.completions.some(i=>i.label==='Trim'),'completion inside an action body');
 const c2=todo.replace('db.Todos(Owner)','db.'),completion2=await ask({file:todoFile,text:c2,position:offset(c2,'=> new Data(db.',15),operation:'completion'});
 assert.ok(completion2.completions.some(i=>i.label==='Todos'),'completion on an @inject service inside @load');
 const hover=await ask({file:loginFile,text:login,position:offset(login,'SignIn("Demo"',2),operation:'hover'});assert.match(hover.hover||'',/SignIn/,'hover inside an action body');
 const hover2=await ask({file:todoFile,text:todo,position:offset(todo,'Outcome(db.SetTodo(Owner, id, version, done))',2),operation:'hover'});assert.match(hover2.hover||'',/Outcome/,'hover inside a one-line expression body');
 const definition=await ask({file:todoFile,text:todo,position:offset(todo,'Outcome(db.SetTodo(Owner, id, version, done))',2),operation:'definition'});
 assert.equal(definition.definitions[0]?.line,zero(todo,'ShardResult Outcome(').line,'go to definition lands on the helper in @{ }');
 const projection=await ask({file:loginFile,text:login,position:0,operation:'projection'});
 assert.equal(projection.serverEnd,login.indexOf('<script'),'server part ends where the markup starts');
 assert.equal(projection.frontend.split('\n').length,login.split('\n').length,'markup keeps every line in place');assert.ok(!projection.frontend.slice(0,projection.serverEnd).trim(),'server part is blank in the markup projection');assert.ok(projection.frontend.includes("from 'shard:pages/demo/login'"));
}finally{worker.kill();}
checks.push('editor: clean pages, exact error positions in block and expression bodies, completion in bodies and on @inject services, hover, go to definition, markup offsets');

// ---- an @inject service that is not registered stops the application at startup ----
const ghost=path.resolve('samples/Hello/apps/Ghostprobe.shard');
try{
 await fs.writeFile(ghost,'@inject System.Text.StringBuilder notRegistered\n@load anyone => new Data(notRegistered.ToString())\n@{ public record Data(string Text); }\n<h1>Ghost</h1>\n');
 const built=spawnSync('dotnet',['build','samples/Hello/Hello.csproj','--disable-build-servers','-m:1','-v:minimal','-nologo'],{encoding:'utf8',windowsHide:true});assert.equal(built.status,0,built.stdout);
 const refused=spawnSync('dotnet',[path.resolve('samples/Hello/bin/Debug/net10.0/Hello.dll'),'--urls','http://127.0.0.1:0'],{cwd:path.resolve('samples/Hello/bin/Debug/net10.0'),encoding:'utf8',windowsHide:true,timeout:30000,env:{...process.env,ASPNETCORE_ENVIRONMENT:'Development'}});
 assert.notEqual(refused.status,0,'unregistered @inject must stop startup');assert.match(refused.stdout+refused.stderr,/ghostprobe: @inject System\.Text\.StringBuilder notRegistered is not a registered service/);
}finally{await fs.rm(ghost,{force:true});const rebuilt=spawnSync('dotnet',['build','samples/Hello/Hello.csproj','--disable-build-servers','-m:1','-v:minimal','-nologo'],{encoding:'utf8',windowsHide:true});assert.equal(rebuilt.status,0,rebuilt.stdout);}
checks.push('startup: unregistered @inject service stops the application with the page and name');

// ---- the migrated samples in a browser: Form values, labels from markup, rows as textarea ----
{
 const data=path.resolve('artifacts/syntax/data-'+Date.now());await fs.mkdir(data,{recursive:true});
 const app=await startApp('samples/Hello/bin/Debug/net10.0/Hello.dll',0,{ASPNETCORE_ENVIRONMENT:'Development',DataDirectory:data});let chrome;
 try{
  chrome=await browser();const page=await (await chrome.newContext()).newPage();const errors=[];page.on('pageerror',e=>errors.push(e.message));
  await page.goto(app.url+'/demo/login');await page.getByLabel('Akun',{exact:true}).selectOption('editor');await page.getByRole('button',{name:'Masuk',exact:true}).click();
  await page.getByRole('heading',{name:'Todo tersimpan'}).waitFor();
  await page.getByLabel('Tugas baru').fill('Uji values');await page.getByRole('button',{name:'Tambah',exact:true}).click();
  const item=page.getByRole('listitem').filter({hasText:'Uji values'});await item.waitFor();
  await item.getByRole('button',{name:'Selesai',exact:true}).click();await item.getByRole('button',{name:'Buka lagi',exact:true}).waitFor();
  assert.equal(await item.locator('.done').count(),1,'setDone with values={{...}} toggles the row');
  await item.getByRole('button',{name:'Hapus Uji values'}).click();await page.getByText('Uji values',{exact:true}).waitFor({state:'detached'});
  await page.goto(app.url+'/admin/posts');await page.getByRole('button',{name:'Buat draft'}).click();await page.getByRole('heading',{name:'Edit tulisan'}).waitFor();
  assert.equal(await page.getByLabel('Isi tulisan').evaluate(e=>e.tagName),'TEXTAREA','rows makes a textarea; label from markup');
  assert.equal(await page.getByLabel('Judul').getAttribute('maxlength'),'200','limits still come from the @action input');
  await page.getByLabel('Judul').fill('Judul uji');await page.getByLabel('Isi tulisan').fill('Isi');await page.getByLabel('Slug').fill('Bukan Slug');
  await page.getByRole('button',{name:'Simpan',exact:true}).click();await page.getByRole('alert').first().waitFor();
  assert.match(await page.getByRole('alert').first().innerText(),/Slug/,'matches /.../ validates on the server');
  assert.deepEqual(errors,[]);
 }finally{if(chrome)await chrome.close();await app.stop();await fs.rm(data,{recursive:true,force:true});}
 checks.push('browser: Form values toggles and removes rows, Field label and rows from markup, limits and matches from @action input');
}
await fs.mkdir('artifacts/gates',{recursive:true});await fs.writeFile('artifacts/gates/syntax-b.json',JSON.stringify({status:'passed',checks,findings},null,2));
console.log(checks.join('\n'));if(findings.length)console.log('FINDINGS:\n'+findings.join('\n'));
