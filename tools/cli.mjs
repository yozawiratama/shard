#!/usr/bin/env node
import {spawn} from 'node:child_process';import fs from 'node:fs/promises';import path from 'node:path';
const [command,...args]=process.argv.slice(2);
function run(executable,arguments_){const child=spawn(executable,arguments_,{stdio:'inherit',windowsHide:true});process.on('SIGINT',()=>child.kill('SIGINT'));process.on('SIGTERM',()=>child.kill('SIGTERM'));child.on('error',e=>{console.error(e.message);process.exitCode=1;});child.on('exit',code=>process.exitCode=code??1);}
if(command==='build'||command==='dev'||command==='publish'){
 const files=(await fs.readdir(process.cwd())).filter(f=>f.endsWith('.csproj'));if(files.length!==1)throw new Error('Run Shard inside a directory containing one .csproj.');
 run('dotnet',command==='dev'?['watch','--project',files[0],'--no-hot-reload','run',...args]:[command,files[0],...args]);
}else if(command==='prerender'){
 const {prerender}=await import('./prerender.mjs');await prerender(args);
}else if(command==='create'){
 if(!args[0]||args[0].startsWith('-'))throw new Error('Usage: shard create <project-name>');run('dotnet',['new','shard','--name',args[0],'--output',path.resolve(args[0]),...args.slice(1)]);
}else if(command==='--version'){console.log('0.3.0-preview.1');}
else{console.log('Shard 0.3.0-preview.1\nshard create <name>\nshard dev [dotnet watch arguments]\nshard build [dotnet arguments]\nshard publish [dotnet arguments]\nshard prerender --url <local-server> --out dist --routes /,/about');if(command)process.exitCode=1;}
