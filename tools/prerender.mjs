import fs from 'node:fs/promises';import path from 'node:path';
export async function prerender(args){
 const options={};for(let i=0;i<args.length;i+=2){if(!['--url','--out','--routes','--assets'].includes(args[i])||!args[i+1])throw new Error('Invalid prerender arguments.');options[args[i]]=args[i+1];}
 const server=new URL(options['--url']||'http://127.0.0.1:5088');if(!['127.0.0.1','localhost','[::1]'].includes(server.hostname))throw new Error('Prerender requires a local build server.');
 const root=await fs.realpath(process.cwd()),output=path.resolve(options['--out']||'dist');if(!output.startsWith(root+path.sep)||output===root||path.relative(root,output).split(path.sep).some(p=>['node_modules','apps','ui','.git','src'].includes(p)))throw new Error('Output must be a separate child directory of the project.');
 let existing=output;const missing=[];while(true){try{const actual=path.resolve(await fs.realpath(existing),...missing);if(!actual.startsWith(root+path.sep))throw new Error('Output symlink escapes the project.');break;}catch(e){if(e.code!=='ENOENT')throw e;missing.unshift(path.basename(existing));existing=path.dirname(existing);}}
 const assets=path.resolve(options['--assets']||'bin/Release/net10.0/shard-assets/public');
 const routes=(options['--routes']||'/').split(',');const files=[];
 for(const route of routes){
  if(!route.startsWith('/')||route.startsWith('//')||route.includes('\\')||route.includes('?')||route.includes('#')||decodeURIComponent(route).split('/').some(p=>p==='..'||p==='.'))throw new Error('Invalid static route.');
  const response=await fetch(new URL(route,server),{redirect:'error',signal:AbortSignal.timeout(15000)});
  if(!response.ok||response.headers.get('X-Shard-Prerender')!=='public')throw new Error('Route must explicitly allow anonymous prerender: '+route);
  let html=await response.text();const marker=/<script id="shard-data" type="application\/json">([^<]*)<\/script>/;const match=html.match(marker);if(!match)throw new Error('Missing Shard payload.');const payload=JSON.parse(match[1]);payload.csrf=null;payload.static=true;payload.pwa=false;
  const json=JSON.stringify(payload).replaceAll('<','\\u003c').replaceAll('>','\\u003e').replaceAll('&','\\u0026');html=html.replace(marker,()=>'<script id="shard-data" type="application/json">'+json+'</script>');
  const relative=decodeURIComponent(route).split('/').filter(Boolean).join(path.sep);const file=path.resolve(output,relative,'index.html');if(!file.startsWith(output+path.sep))throw new Error('Route outside output.');files.push({file,html});
 }
 await fs.mkdir(output,{recursive:true});await fs.cp(assets,path.join(output,'_shard'),{recursive:true});for(const {file,html}of files){await fs.mkdir(path.dirname(file),{recursive:true});await fs.writeFile(file,html);}console.log('Prerendered '+files.length+' public route(s) to '+output);
}
