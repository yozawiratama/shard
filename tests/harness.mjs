import fs from 'node:fs/promises';import path from 'node:path';import net from 'node:net';import {spawn,spawnSync} from 'node:child_process';import {chromium} from 'playwright';
export async function startApp(assembly,port,env={}){
 const reservation=net.createServer();await new Promise((resolve,reject)=>{reservation.once('error',reject);reservation.listen(port,'127.0.0.1',resolve);});port=reservation.address().port;await new Promise(resolve=>reservation.close(resolve));
 const child=spawn('dotnet',[path.resolve(assembly),'--urls',`http://127.0.0.1:${port}`],{cwd:path.dirname(path.resolve(assembly)),env:{...process.env,...env},stdio:['ignore','pipe','pipe'],windowsHide:true});
 let log='';child.stdout.on('data',d=>log=(log+d).slice(-200000));child.stderr.on('data',d=>log=(log+d).slice(-200000));
 const url=`http://127.0.0.1:${port}`;let ready=false;
 for(let i=0;i<150;i++){if(child.exitCode!==null)break;try{if((await fetch(url,{signal:AbortSignal.timeout(1000)})).status<500){ready=true;break;}}catch{}await new Promise(r=>setTimeout(r,100));}
 if(!ready){await stop(child);throw new Error('App did not start: '+log);}
 return{child,url,log:()=>log,stop:()=>stop(child)};
}
export async function stop(child){if(child.exitCode!==null)return;if(process.platform==='win32')spawnSync('taskkill',['/PID',String(child.pid),'/T','/F'],{windowsHide:true,stdio:'ignore'});else child.kill('SIGTERM');await new Promise(resolve=>{if(child.exitCode!==null)return resolve();const timer=setTimeout(resolve,3000);child.once('exit',()=>{clearTimeout(timer);resolve();});});}
export function browser(){return chromium.launch({headless:true,...(process.platform==='win32'?{executablePath:process.env.SHARD_CHROME_PATH||'C:/Program Files/Google/Chrome/Application/chrome.exe'}:{})});}
export async function evidence(name,data){await fs.mkdir('artifacts/gates',{recursive:true});await fs.writeFile(`artifacts/gates/${name}.json`,JSON.stringify(data,null,2));}
