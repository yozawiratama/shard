// FMT-1: the language worker formats the server part of a .shard page (declaration headers by Shard's
// rules, C# with Roslyn) and leaves the markup to the editor. It never changes what a page compiles to:
// pages that do not parse, or results that would, are not touched. Needs src/Shard.Compiler built.
import assert from 'node:assert/strict';
import fs from 'node:fs/promises';
import path from 'node:path';
import readline from 'node:readline';
import {spawn} from 'node:child_process';
const checks=[];
const compiler=path.resolve('src/Shard.Compiler/bin/Debug/net10.0/Shard.Compiler.dll');
const project=path.resolve('samples/Hello');
const file=path.join(project,'apps/Todo.shard');
const worker=spawn('dotnet',[compiler,'language',project,'--stdio'],{windowsHide:true,stdio:['pipe','pipe','inherit']});
const waiting=[];readline.createInterface({input:worker.stdout}).on('line',line=>waiting.shift()?.(JSON.parse(line)));
const format=text=>new Promise(resolve=>{waiting.push(resolve);worker.stdin.write(JSON.stringify({file,text,position:0,operation:'format'})+'\n');});
const markup='<script lang="ts">\n  let x = 1;\n</script>\n\n<p>{x} — café</p>\n';
try{
 // ---- normal: messy declarations and bodies become tidy ----
 const messy='\n\n@page   dev\n@use  System.Text\n\n\n@inject   Repository    db\n@load anyone{\nvar n=db.Count();\n  return new Data(n);}\n@action  login( account :"alice"|"bob" , remember? : bool )   anyone   {\nif(account==""){return Invalid("x");}\nfor(var i=0;i<2;i++){\nn++;}\n        await SignIn("Demo",account);\n}\n@action ping() anyone => Refresh( );\n'+markup;
 const tidy='@page dev\n@use System.Text\n\n@inject Repository db\n\n@load anyone {\n    var n = db.Count();\n    return new Data(n);\n}\n\n@action login(account: "alice" | "bob", remember?: bool) anyone {\n    if (account == "") { return Invalid("x"); }\n    for (var i = 0; i < 2; i++)\n    {\n        n++;\n    }\n    await SignIn("Demo", account);\n}\n\n@action ping() anyone => Refresh();\n\n'+markup;
 let result=await format(messy);
 assert.equal(result.text,tidy,'declarations and C# bodies are formatted');
 assert.equal(result.markupStart,tidy.indexOf('<script'),'markup start points at the markup');
 assert.equal((await format(tidy)).text,tidy,'formatting is idempotent');
 checks.push('declaration headers and C# bodies formatted, idempotent');

 // ---- normal: @{ } blocks keep usings first and members at one indent ----
 result=await format('@{\nusing System.Text;\npublic   int Count( )=>1;\n}\n'+markup);
 assert.equal(result.text,'@{\n    using System.Text;\n\n    public int Count() => 1;\n}\n\n'+markup,'@{ } members');
 checks.push('@{ } blocks formatted with usings first');

 // ---- normal: every sample page formats, stays stable and keeps its markup ----
 for(const dir of ['samples/Hello/apps','templates']){
  for(const entry of await fs.readdir(dir,{recursive:true}).catch(()=>[])){
   if(!entry.endsWith('.shard'))continue;
   const text=await fs.readFile(path.join(dir,entry),'utf8');const once=await format(text);
   assert.ok(typeof once.text==='string',entry+' formats');
   assert.equal(once.text.slice(once.markupStart),text.slice(text.length-(once.text.length-once.markupStart)),entry+' keeps its markup verbatim');
   assert.equal((await format(once.text)).text,once.text,entry+' is stable');
  }
 }
 checks.push('all sample and template pages format and are stable');

 // ---- edge: CRLF stays CRLF, BOM stays ----
 const crlf=messy.replaceAll('\n','\r\n');result=await format(crlf);
 assert.equal(result.text,tidy.replaceAll('\n','\r\n'),'CRLF kept');
 assert.equal(result.markupStart,result.text.indexOf('<script'),'markup start in CRLF text');
 result=await format('﻿@page dev\n'+markup);assert.ok(result.text.startsWith('﻿@page dev\n\n<script'),'BOM kept');
 checks.push('CRLF and BOM preserved');

 // ---- gagal: a page that does not parse is not touched ----
 for(const broken of ['@action save( anyone {\n'+markup,'@load anyone {\n  var x = 1;\n'+markup,'@frobnicate\n'+markup]){
  result=await format(broken);assert.equal(result.text,null,'unparsable page untouched: '+broken.split('\n')[0]);
 }
 checks.push('unparsable pages are not touched');

 // ---- keamanan: literals and regexes keep their exact text ----
 const literal='@action save(code: string matches /^[a-z]{2,3}  $/ , note: "a  b" | "c") anyone {\n    var s = @"  two  spaces\n   next line";\n    var r = """\n        raw  text\n        """;\n    return Refresh();\n}\n'+markup;
 result=await format(literal);
 assert.ok(typeof result.text==='string'&&result.text.includes('matches /^[a-z]{2,3}  $/')&&result.text.includes('"a  b"')&&result.text.includes('@"  two  spaces\n   next line"')&&result.text.includes('        raw  text\n        """'),'regex, choice and multi-line string text unchanged');
 result=await format('@action add(title: string) anyone {\n    // keep   this comment\n    /* and this */ return Refresh();\n}\n'+markup);
 assert.match(result.text,/\/\/ keep {3}this comment/,'comments kept');assert.match(result.text,/\/\* and this \*\//,'block comments kept');
 checks.push('regexes, choices, multi-line strings and comments unchanged');
 console.log(JSON.stringify({status:'passed',checks}));
}finally{worker.stdin.end();worker.kill();}
