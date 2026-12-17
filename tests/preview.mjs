import assert from 'node:assert/strict';import fs from 'node:fs/promises';import path from 'node:path';import crypto from 'node:crypto';import {spawnSync} from 'node:child_process';import {evidence} from './harness.mjs';
const root=process.cwd(),checks=[];await fs.mkdir('artifacts/gates',{recursive:true});
if(process.argv.includes('--packages-only')){const result=spawnSync(process.execPath,['tests/packages.mjs','--no-browser'],{stdio:'inherit',env:process.env,windowsHide:true});process.exit(result.status??1);}
async function run(name,command,args){console.log('Running '+name);const result=spawnSync(command,args,{encoding:'utf8',env:process.env,windowsHide:true,maxBuffer:16*1024*1024});await fs.writeFile(path.resolve('artifacts/gates/preview-'+name+'.log'),result.stdout+result.stderr);assert.equal(result.status,0,name+'\n'+result.stdout.slice(-2000)+'\n'+result.stderr.slice(-3000));checks.push(name);}
await run('build','dotnet',['build','samples/Hello/Hello.csproj','--nologo']);
for(const [name,file] of [['compiler','compiler.mjs'],['runtime','runtime-gaps.mjs'],['app','app.mjs'],['resources','resources.mjs'],['authoring','authoring-ax.mjs'],['syntax','syntax-b.mjs'],['declarations','editor-declarations.mjs'],['format','editor-format.mjs'],['markup','editor-markup.mjs'],['bff','bff.mjs'],['packages','packages.mjs']])await run(name,process.execPath,['tests/'+file]);
await run('watch',process.execPath,['tests/watch.mjs']);
if(!process.argv.includes('--ci')){
 const code=process.env.SHARD_CODE_EXE;if(!code)throw new Error('Set SHARD_CODE_EXE for the real editor gate, or use --ci (editor explicitly excluded).');
 await run('editor-source',process.execPath,['tests/run-editor.mjs',code]);
 await run('editor-package',process.execPath,['tests/editor-package.mjs']);
}
const files=(await fs.readdir('artifacts/release')).filter(f=>/\.(nupkg|tgz|vsix)$/.test(f));const hashes={};for(const file of files)hashes[file]=crypto.createHash('sha256').update(await fs.readFile(path.join('artifacts/release',file))).digest('hex');await fs.writeFile('artifacts/release/SHA256SUMS',Object.entries(hashes).map(([file,hash])=>hash+'  '+file).join('\n')+'\n');
await evidence('preview-full-'+process.platform,{status:'passed',checks,hashes,independentQA:'NOT REQUESTED',remoteCI:'NOT RUN'});console.log('Final local gate passed: '+checks.join(', '));
