import { spawn } from 'node:child_process';
import path from 'node:path';
const project = path.resolve(process.argv[2] || 'samples/Hello/Hello.csproj');
const child = spawn('dotnet',['watch','--project',project,'--no-hot-reload','run','--','--urls','http://127.0.0.1:5088'],{stdio:'inherit',shell:false});
process.on('SIGINT',()=>child.kill());
process.on('SIGTERM',()=>child.kill());
child.on('exit',code=>process.exit(code??1));
