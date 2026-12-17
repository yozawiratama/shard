import {build} from 'vite';
import {svelte} from '@sveltejs/vite-plugin-svelte';
import fs from 'node:fs/promises';
import path from 'node:path';
import crypto from 'node:crypto';
import {fileURLToPath} from 'node:url';
let [generated,output,assembly]=process.argv.slice(2);
if(!generated||!output)throw new Error('Usage: frontend.mjs <generated> <output> [assembly]');
// Vite and Svelte cache IDs are case-sensitive even on Windows.
// Canonicalize every entry before Vite resolves real paths from the file system.
process.chdir(await fs.realpath(process.cwd()));
generated=await fs.realpath(generated);
await fs.mkdir(output,{recursive:true});output=await fs.realpath(output);
if(assembly)assembly=await fs.realpath(assembly);
const pages=JSON.parse(await fs.readFile(path.join(generated,'pages.json'),'utf8'));
const contracts=JSON.parse(await fs.readFile(path.join(generated,'contracts.json'),'utf8'));
const packageRoot=await fs.realpath(fileURLToPath(new URL('../packages/svelte/',import.meta.url)));
const rootComponent=path.join(packageRoot,'Root.svelte').replaceAll('\\','/');
const buildId='SHARD_BUILD_ID_PLACEHOLDER_495a59e4';
// apps/_Layout.shard, when present, wraps every page.
const layout=await fs.readFile(path.join(generated,'layout.json'),'utf8').then(JSON.parse,()=>null);
const sources=layout?[...pages,layout]:pages;
const imports=pages.map((p,i)=>`import Page${i} from ${JSON.stringify('./'+p.component)};`).join('\n')+(layout?`\nimport Layout from ${JSON.stringify('./'+layout.component)};`:'');
const components='{'+pages.map((p,i)=>`${JSON.stringify(p.key)}:Page${i}`).join(',')+'}'+(layout?',layout:Layout':'');
await fs.writeFile(path.join(generated,'entry.js'),`import {mount,hydrate} from 'svelte';import Root from ${JSON.stringify(rootComponent)};${imports}\nconst payload=JSON.parse(document.querySelector('#shard-data').textContent);if(payload.buildId!==${JSON.stringify(buildId)})throw new Error('Shard build mismatch');(payload.ssr?hydrate:mount)(Root,{target:document.querySelector('#app'),props:{initial:payload,components:${components}}});`);
await fs.writeFile(path.join(generated,'server-entry.js'),`import {render} from 'svelte/server';import Root from ${JSON.stringify(rootComponent)};${imports}\nexport async function renderPage(payload){if(payload.buildId!==${JSON.stringify(buildId)})throw new Error('Build mismatch');const result=await render(Root,{props:{initial:payload,components:${components}}});return {body:result.body,head:result.head};}`);
const projectRoot=path.resolve(generated,'../..');
function shardPlugin(){
  return {
    name:'shard',enforce:'pre',
    resolveId(id,importer){
      if(id.startsWith('shard:pages/')||id==='shard:layout')return '\0'+id;
      if(id==='shard:page'){
        // A page's own actions: the compiler knows which page is importing.
        const self=importer&&pages.find(p=>p.component===path.basename(importer.split('?')[0]));
        if(!self)throw new Error("'shard:page' can only be imported from a .shard page; use 'shard:pages/<route>' elsewhere.");
        return '\0shard:pages/'+self.key;
      }
      if(id.startsWith('.')&&!id.includes('?')&&importer&&!importer.includes('?')){
        const page=sources.find(p=>p.component===path.basename(importer));
        if(page)return path.resolve(projectRoot,path.dirname(page.source),id).replaceAll('\\','/');
      }
    },
    load(id){
      if(id==='\0shard:layout')return `export {useLayout} from '@shard/svelte';`;
      if(!id.startsWith('\0shard:pages/'))return;
      const key=id.slice('\0shard:pages/'.length),page=contracts.find(p=>p.key===key);
      if(!page)throw new Error('Unknown Shard page '+key);
      const refs=page.actions.map(a=>({...a,key:page.key,route:page.route}));
      const declarations=refs.map((ref,i)=>`const _action${i}=${JSON.stringify(ref)};export {_action${i} as ${JSON.stringify(ref.name)}};`).join('\n');
      const bindings=refs.map((ref,i)=>`[${JSON.stringify(ref.name)}]:_action${i}`).join(',');
      return `import {bindActions} from '@shard/svelte';${declarations}export const useActions=()=>bindActions({${bindings}});`;
    }
  };
}
const base={configFile:false,root:process.cwd(),resolve:{alias:{'@shard/svelte':path.join(packageRoot,'index.js')}},plugins:[shardPlugin(),svelte()],build:{sourcemap:false,cssCodeSplit:false,target:'es2022'}};
async function compile(config){try{return await build(config);}catch(error){const location=error.loc||error.start||{},file=error.id||error.filename||location.file||'';const page=sources.find(p=>p.component===path.basename(file.split('?')[0]));if(page)console.error(path.join(projectRoot,page.source)+`(${location.line||1},${(location.column||0)+1}): error SHARD200: ${error.message}`);throw error;}}
await compile({...base,build:{...base.build,outDir:path.join(output,'public'),emptyOutDir:true,rollupOptions:{input:path.join(generated,'entry.js'),output:{entryFileNames:'app.js',assetFileNames:a=>a.names?.some(n=>n.endsWith('.css'))?'style.css':'assets/[name]-[hash][extname]'}}}});
await compile({...base,plugins:[shardPlugin(),svelte()],ssr:{noExternal:true},build:{...base.build,ssr:path.join(generated,'server-entry.js'),outDir:path.join(output,'server'),emptyOutDir:true,rollupOptions:{output:{entryFileNames:'render.mjs'}}}});
await fs.copyFile(fileURLToPath(new URL('./renderer.mjs',import.meta.url)),path.join(output,'server/renderer.mjs'));
await fs.writeFile(path.join(output,'public/icon.svg'),'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 512 512"><rect width="512" height="512" rx="96" fill="#365f52"/><path d="M256 80 400 368 256 304 112 368Z" fill="#f4f3ef"/></svg>');
try{await fs.access(path.join(output,'public/style.css'));}catch{await fs.writeFile(path.join(output,'public/style.css'),'/* Shard */');}
// Hash compiled output, including imported components/styles and dependency code.
// A fixed placeholder avoids a circular hash while keeping all bundles in sync.
async function files(dir){let result=[];for(const item of await fs.readdir(dir,{withFileTypes:true})){const file=path.join(dir,item.name);result.push(...(item.isDirectory()?await files(file):[file]));}return result.sort();}
const assets=[...await files(path.join(output,'public')),...await files(path.join(output,'server'))];const hash=crypto.createHash('sha256');if(assembly)hash.update(await fs.readFile(assembly));
for(const asset of assets){hash.update(path.relative(output,asset).replaceAll('\\','/'));hash.update(await fs.readFile(asset));}const finalId=hash.digest('hex');
for(const asset of assets.filter(f=>/\.(js|mjs)$/.test(f))){const text=await fs.readFile(asset,'utf8');if(text.includes(buildId))await fs.writeFile(asset,text.replaceAll(buildId,finalId));}
await fs.writeFile(path.join(output,'build-id.txt'),finalId);
