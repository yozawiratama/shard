const fs=require('node:fs');const path=require('node:path');const {spawn}=require('node:child_process');const readline=require('node:readline');
class Bridge{
 constructor(compiler,project,output){
  this.queue=[];this.child=spawn('dotnet',[compiler,'language',project,'--stdio'],{windowsHide:true,stdio:['pipe','pipe','pipe']});
  readline.createInterface({input:this.child.stdout}).on('line',line=>{const next=this.queue.shift();if(!next)return;try{const value=JSON.parse(line);value.error?next.reject(new Error(value.error)):next.resolve(value);}catch(e){next.reject(e);}});
  this.child.stderr.on('data',d=>output.appendLine(String(d).slice(0,2048)));
  this.child.on('error',e=>{for(const item of this.queue.splice(0))item.reject(e);});
  this.child.on('exit',()=>{for(const item of this.queue.splice(0))item.reject(new Error('Shard language worker stopped.'));});
 }
 request(document,position,operation='completion'){return new Promise((resolve,reject)=>{this.queue.push({resolve,reject});this.child.stdin.write(JSON.stringify({file:document.uri.fsPath,text:document.getText(),position:typeof position==='number'?position:document.offsetAt(position),operation})+'\n');});}
 dispose(){this.child.kill();}
}
function projectFor(file,workspace){let dir=path.dirname(file);while(dir.startsWith(workspace)){const name=fs.readdirSync(dir).find(n=>n.endsWith('.csproj'));if(name)return path.join(dir,name);const parent=path.dirname(dir);if(parent===dir)break;dir=parent;}throw new Error('No project found inside this workspace.');}
module.exports={Bridge,projectFor};
