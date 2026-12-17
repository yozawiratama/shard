import assert from 'node:assert/strict';import fs from 'node:fs/promises';import path from 'node:path';import {spawnSync} from 'node:child_process';import {evidence} from './harness.mjs';
const root=path.resolve('artifacts/compiler-06/'+Date.now()),compiler=path.resolve(process.env.SHARD_COMPILER||'src/Shard.Compiler/bin/Debug/net10.0/Shard.Compiler.dll');await fs.mkdir(root,{recursive:true});const checks=[];
async function run(name,files,success,inspect){const project=path.join(root,name);await fs.mkdir(path.join(project,'apps'),{recursive:true});for(const [file,text]of Object.entries(files)){await fs.mkdir(path.dirname(path.join(project,'apps',file)),{recursive:true});await fs.writeFile(path.join(project,'apps',file),text);}const output=path.join(project,'obj/shard');const result=spawnSync('dotnet',[compiler,'extract',project,output],{encoding:'utf8',windowsHide:true});assert.equal(result.status===0,success,name+': '+result.stderr);if(inspect)await inspect(output);checks.push(name);}
await run('lexical-and-using',{'Index.shard':'\uFEFF \n@{\nusing Alias =\n System.String;\npublic record Data(string Text);\npublic Data Load(){using var resource=new System.IO.MemoryStream();return new("} SERVER_PRIVATE");}\nprivate string Raw()=> """{ "value": "}" }""";\nprivate string Interpolation()=> $"{{ {"nested }"} }}";\n}\n<script>let value=`${1}`;</script><h1>{value}</h1>'},true,async output=>{const pages=JSON.parse(await fs.readFile(path.join(output,'pages.json'),'utf8'));const code=await fs.readFile(path.join(output,pages[0].type.split('.').at(-1)+'.g.cs'),'utf8');const frontend=await fs.readFile(path.join(output,pages[0].component),'utf8');assert.ok(code.includes('using var resource'));assert.ok(!frontend.includes('SERVER_PRIVATE'));assert.ok(frontend.includes('let value='));});
await run('duplicate-index',{'A.shard':'@{}<h1>A</h1>','a/Index.shard':'@{}<h1>B</h1>'},false);
await run('parameter-collision',{'[id].shard':'@{}','[slug].shard':'@{}'},false);
await run('duplicate-parameter',{'[id]/[id].shard':'@{}'},false);
await run('reserved-route',{'_actions.shard':'@{}'},false);
await run('markup-only',{'Index.shard':'<h1>No block</h1>'},true);await run('missing-block',{'Index.shard':'Hello\n<h1>No block</h1>'},false);
await run('malformed-block',{'Index.shard':'@{ public string Load()=>"broken;'},false);
await run('static-state',{'Index.shard':'@{private static string UserName="";}'},false);
await run('static-property',{'Index.shard':'@{public static string UserName{get;set;}="";}'},false);
await run('overloaded-load',{'Index.shard':'@{public string Load()=>"a";public string Load(int id)=>"b";}'},false);
await run('escaped-load-overload',{'Index.shard':'@{public string @Load()=>"a";public string Load(int id)=>"b";}'},false);
await run('reserved-helper-action',{'Index.shard':'@{[Shard.AspNetCore.Action]public Shard.AspNetCore.ShardResult UseActions()=>Shard.AspNetCore.ShardResult.Refresh();}'},false);
const escape=spawnSync('dotnet',[compiler,'extract',path.join(root,'lexical-and-using'),path.join(root,'outside')],{encoding:'utf8'});assert.notEqual(escape.status,0);await assert.rejects(fs.access(path.join(root,'outside')));checks.push('output-contained-in-project-obj');
await evidence('0.6-compiler',{status:'passed',checks});console.log('Compiler checks: '+checks.join(', '));
