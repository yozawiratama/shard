import path from 'node:path';
import fs from 'node:fs/promises';
import {spawn, spawnSync} from 'node:child_process';
const root = process.cwd();
await fs.rm(path.join(root,'artifacts/editor-host-result.json'),{force:true});
const code = process.argv[2];
if (!code) throw new Error('Usage: node tests/run-editor.mjs <Code.exe>');
const profile = path.join(root,'artifacts/vscode-test-profile-'+(process.argv[3]?'packaged':'source'));
await fs.mkdir(path.join(profile,'User'),{recursive:true});
await fs.writeFile(path.join(profile,'User/settings.json'),JSON.stringify({'telemetry.telemetryLevel':'off','workbench.startupEditor':'none','security.workspace.trust.enabled':false,'extensions.autoCheckUpdates':false,'extensions.autoUpdate':false,'update.mode':'none'}));
const env={...process.env};
delete env.ELECTRON_RUN_AS_NODE;
delete env.VSCODE_IPC_HOOK_CLI;
const child = spawn(code,[
 '--user-data-dir='+profile,
 '--extensions-dir='+path.join(root,'artifacts/vscode-test-extensions'),
 '--extensionDevelopmentPath='+(process.argv[3]||path.join(root,'editor')),
 '--extensionTestsPath='+path.join(root,'tests/editor-host.cjs'),
 '--disable-extensions','--disable-gpu','--skip-welcome','--skip-release-notes',
 '--disable-workspace-trust',path.join(root,'samples/Hello')
],{env,windowsHide:true,stdio:['ignore','pipe','pipe']});
let log='';
child.stdout.on('data',d=>{log+=d;});
child.stderr.on('data',d=>{log+=d;});
const timer=setTimeout(()=>{
  if(child.exitCode===null)spawnSync('taskkill',['/PID',String(child.pid),'/T','/F'],{windowsHide:true});
},120000);
const codeResult=await new Promise((resolve,reject)=>{child.on('error',reject);child.on('exit',resolve);});
clearTimeout(timer);
await fs.writeFile(path.join(root,'artifacts/editor-host.log'),log);
if(codeResult!==0){console.error(log.split('\n').filter(line=>/AssertionError|Error:|error is not|Shard Extension|Completion missing/.test(line)).join('\n'));throw new Error('Extension Host exit '+codeResult+'; details in artifacts/editor-host.log');}
const result=JSON.parse(await fs.readFile(path.join(root,'artifacts/editor-host-result.json'),'utf8'));
if(result.status!=='passed')throw new Error('Extension Host did not pass');
console.log(JSON.stringify(result));
