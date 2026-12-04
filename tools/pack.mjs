import fs from 'node:fs/promises';import path from 'node:path';import {spawnSync} from 'node:child_process';
const root=process.cwd(),release=path.resolve('artifacts/release'),stage=path.join(release,'npm');await fs.mkdir(stage,{recursive:true});
await fs.cp('packages/svelte',path.join(stage,'packages/svelte'),{recursive:true});await fs.mkdir(path.join(stage,'tools'),{recursive:true});
for(const file of ['frontend.mjs','renderer.mjs','cli.mjs','prerender.mjs'])await fs.copyFile('tools/'+file,path.join(stage,'tools',file));
await fs.copyFile('distribution/npm/package.json',path.join(stage,'package.json'));await fs.copyFile('README.md',path.join(stage,'README.md'));await fs.copyFile('LICENSE',path.join(stage,'LICENSE'));
function run(command,args,cwd=root){const result=spawnSync(command,args,{cwd,stdio:'inherit',windowsHide:true,shell:false});if(result.status!==0)throw new Error(command+' failed: '+result.status);}
// Invoke npm's JS entry directly to avoid cmd.exe quoting and shell interpolation.
const npm=process.env.npm_execpath;if(!npm)throw new Error('Run npm run pack:local so npm_execpath is available.');
run(process.execPath,[npm,'pack','--pack-destination',release],stage);
for(const project of ['Shard.AspNetCore','Shard.Build','Shard.Templates'])run('dotnet',['pack',`src/${project}/${project}.csproj`,'-c','Release','-o',release,'--nologo']);
console.log('Local packages written to artifacts/release. Nothing was published.');
