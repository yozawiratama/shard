// EXT-1: the language worker answers completion and hover inside Shard declaration headers
// (@page, @use, @inject, @load, @action), also while the page does not parse yet, and leaves
// C# bodies, classic @{ } pages and markup exactly as they were. Needs samples/Hello built.
import assert from 'node:assert/strict';
import fs from 'node:fs/promises';
import path from 'node:path';
import readline from 'node:readline';
import {spawn} from 'node:child_process';
const checks=[];
const compiler=path.resolve('src/Shard.Compiler/bin/Debug/net10.0/Shard.Compiler.dll');
const project=path.resolve('samples/Hello');
const file=path.join(project,'apps/Todo.shard');
const todo=(await fs.readFile(file,'utf8')).replaceAll('\r\n','\n');
const worker=spawn('dotnet',[compiler,'language',project,'--stdio'],{windowsHide:true,stdio:['pipe','pipe','inherit']});
const waiting=[];readline.createInterface({input:worker.stdout}).on('line',line=>waiting.shift()?.(JSON.parse(line)));
const ask=(text,position,operation)=>new Promise(resolve=>{waiting.push(resolve);worker.stdin.write(JSON.stringify({file,text,position,operation})+'\n');});
// The cursor is written as "|" in the text.
async function at(text,operation){const position=text.indexOf('|');assert.ok(position>=0,'cursor missing');return ask(text.replace('|',''),position,operation);}
const labels=result=>(result.completions||[]).map(c=>c.label);
const edit=(needle,replacement)=>{assert.ok(todo.includes(needle),'sample changed: '+needle);return todo.replace(needle,replacement);};
try{
 // ---- normal: completion ----
 let result=await at(edit('@inject Repository db','@inject Repository db\n@|'),'completion');
 assert.deepEqual(labels(result),['@page','@use','@inject','@load','@action'],'directives after @');
 assert.equal(result.completions[0].length,1,'the typed "@" is replaced, not doubled');
 assert.match(result.completions[4].snippet,/^@action /,'@action inserts a skeleton');
 result=await at('@|','completion');
 assert.deepEqual(labels(result),['@page','@use','@inject','@load','@action'],'directives in an empty page');
 result=await at(edit('@inject Repository db','@inject Repository db\n@ac|'),'completion');
 assert.equal(result.completions[0].length,3,'a partial directive is replaced as a whole');
 checks.push('directive completion, also on a page that does not parse yet');

 assert.deepEqual(labels(await at(edit('@page requires SignedIn','@page |'),'completion')),['requires','dev']);
 assert.deepEqual(labels(await at(edit('@page requires SignedIn','@page requires |'),'completion')),[],'policy names are not guessed');
 assert.deepEqual(labels(await at(edit('@load =>','@load | =>'),'completion')),['anyone','requires','render']);
 assert.deepEqual(labels(await at(edit('@load =>','@load render | =>'),'completion')),['server','prerender']);
 assert.deepEqual(labels(await at(edit('@action add(text: string(..200)) {','@action add(text: string(..200)) | {'),'completion')),['anyone','requires']);
 assert.deepEqual(labels(await at(edit('@action add(text: string(..200)) {','@action add(text: string(..200)) an|'),'completion')),['anyone','requires'],'clause while the body is not written yet');
 checks.push('access and render clauses per directive');

 result=await at(edit('@action add(text: string(..200)) {','@action add(text: | {'),'completion');
 assert.ok(labels(result).includes('string')&&labels(result).includes('int')&&!labels(result).includes('Console'),'input types, not C# symbols: '+labels(result).slice(0,5));
 assert.ok(labels(await at(edit('remove(id: int(1..), version: int(1..))','remove(id: int(1..), version: |)'),'completion')).includes('int'),'second input');
 assert.deepEqual(labels(await at(edit('@action add(text: string(..200)) {','@action add(text: string(..200) |) {'),'completion')),['matches']);
 assert.deepEqual(labels(await at(edit('@action add(text: string(..200)) {','@action add(te|'),'completion')),[],'an input name gets no suggestions');
 checks.push('input types inside the @action list');

 // ---- normal: hover and definition ----
 result=await at(edit('@inject Repository db','@inject Repository d|b'),'hover');
 assert.equal(result.hover,'Demo.Repository db','hover on the injected name shows the real C# type');
 result=await at(edit('@inject Repository db','@inject Repo|sitory db'),'definition');
 assert.ok(result.definitions.length>0&&result.definitions[0].file.endsWith('.cs'),'definition of the injected type opens its C# file');
 result=await at(edit('@action add(text','@action add(te|xt'),'hover');
 assert.equal(result.hover,'[Required, StringLength(200)] string text','hover on an input shows the C# it stands for');
 result=await at(edit('@action add(text','@action a|dd(text'),'hover');
 assert.match(result.hover,/^add\(\[Required, StringLength\(200\)\] string text\)$/,'hover on the action name');
 assert.match((await at(edit('@load =>','@lo|ad =>'),'hover')).note,/Data/,'@load explains itself');
 assert.match((await at(edit('@page requires SignedIn','@page requ|ires SignedIn'),'hover')).note,/policy/,'requires explains itself');
 result=await at(edit('@page requires SignedIn','@page requires Sign|edIn'),'hover');
 assert.ok(!result.hover&&!result.note,'a policy name has no hover');
 checks.push('hover: directives, clauses, injected type, action inputs; definition of the injected type');

 // ---- edge: everything outside the headers is untouched ----
 result=await at(edit('db.AddTodo(Owner, text.Trim());','db.|AddTodo(Owner, text.Trim());'),'completion');
 assert.ok(labels(result).includes('AddTodo')&&result.serverEnd<todo.length,'C# member completion inside an action body');
 result=await at(edit('@load => new Data(db.Todos(Owner))','@load => new Data(db.|Todos(Owner))'),'completion');
 assert.ok(labels(result).includes('Todos'),'C# completion inside an expression body');
 result=await at(edit('string Owner =>','string Owner => User.|;//'),'completion');
 assert.ok(labels(result).includes('Identity'),'C# completion inside @{ }');
 result=await at(edit('<h1>Todo tersimpan</h1>','<h1>@|Todo tersimpan</h1>'),'completion');
 assert.ok(!labels(result).includes('@action'),'no directives in markup');
 result=await at(edit('db.AddTodo(Owner, text.Trim());','var mail="a@|";'),'completion');
 assert.ok(!labels(result).includes('@action'),'no directives inside a body');
 result=await at(edit('@inject Repository db','@inject Repository d|b'),'rename');
 assert.deepEqual(result.edits,[],'rename inside a header changes nothing instead of editing generated code');
 const classic='@{\npublic record Data(string Message);\npublic Data Load()=>new("hello");\nprivate string Probe()=>"hello".|;\n}\n<h1>Hello</h1>';
 assert.ok(labels(await at(classic,'completion')).includes('Length'),'classic @{ } page keeps C# completion');
 assert.ok(!labels(await at('@{\n// @|\n}\n<h1>Hello</h1>','completion')).includes('@action'),'no directives inside a classic block');
 result=await ask(todo,0,'diagnostics');
 assert.deepEqual(result.diagnostics,[],'the sample page stays clean');
 result=await ask(todo,0,'projection');
 assert.ok(result.frontend.includes('<h1>Todo tersimpan</h1>')&&result.serverEnd<todo.length,'projection is unchanged');
 // A Windows checkout has CRLF line endings.
 const crlf=text=>text.replaceAll('\n','\r\n');
 assert.deepEqual(labels(await at(crlf(edit('@inject Repository db','@inject Repository db\n@|')),'completion')),['@page','@use','@inject','@load','@action'],'directives with CRLF');
 assert.equal((await at(crlf(edit('@inject Repository db','@inject Repository d|b')),'hover')).hover,'Demo.Repository db','hover with CRLF');
 assert.deepEqual(labels(await at(crlf(edit('@page requires SignedIn','@page |')),'completion')),['requires','dev'],'clauses at a CRLF line end');
 assert.ok(labels(await at(crlf(edit('db.AddTodo(Owner, text.Trim());','db.|AddTodo(Owner, text.Trim());')),'completion')).includes('AddTodo'),'C# body with CRLF');
 // Folding: each body folds from its header, keeping the closing line visible.
 const lines=todo.split("\n"),lineOf=needle=>lines.findIndex(l=>l.includes(needle));
 const folds=(await ask(todo,0,"folding")).folds.map(f=>[f.start,f.end]);
 assert.deepEqual(folds.find(f=>f[0]===lineOf("@action add(")),[lineOf("@action add("),lineOf("db.AddTodo(")],"@action body folds up to before its }");
 assert.ok(folds.some(f=>f[0]===lineOf("@{")&&f[1]===lineOf("@{")+lines.slice(lineOf("@{")).findIndex(l=>l==="}")-1),"@{ } folds: "+JSON.stringify(folds));
 assert.ok(!folds.some(f=>f[0]===lineOf("@action setDone")),"a one-line action does not fold");
 assert.ok(folds.every(f=>f[1]<lineOf("<script")),"no server folds inside the markup");
 assert.deepEqual((await ask(todo.replace("@action add(text: string(..200)) {","@action add(text: string(..200)) {{"),0,"folding")).folds.length>=0,true,"unfinished text does not throw");
 assert.deepEqual((await ask(crlf(todo),0,"folding")).folds.map(f=>[f.start,f.end]),folds,"same folds with CRLF");
 checks.push("folding of @action, @load and @{ } bodies");
 checks.push('bodies, @{ }, classic pages, markup, diagnostics and projection are unaffected');
}finally{worker.kill();}
await fs.mkdir('artifacts/gates',{recursive:true});
await fs.writeFile('artifacts/gates/editor-declarations.json',JSON.stringify({status:'passed',checks},null,2));
console.log('Editor declaration checks passed: '+checks.join('; '));
