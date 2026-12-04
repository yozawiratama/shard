import http from 'node:http';
import {renderPage} from './render.mjs';
const token=process.env.SHARD_RENDER_TOKEN;if(!token)throw new Error('Renderer token is required.');
const server=http.createServer(async(request,response)=>{
  if(request.headers.authorization!=='Bearer '+token){response.writeHead(401).end();return;}
  if(request.method!=='POST'||request.url!=='/render'){response.writeHead(404).end();return;}
  try{let data='';for await(const chunk of request){data+=chunk;if(Buffer.byteLength(data)>1048576){response.writeHead(413).end();return;}}const result=await renderPage(JSON.parse(data));response.writeHead(200,{'content-type':'application/json'}).end(JSON.stringify(result));}
  catch{response.writeHead(500,{'content-type':'application/json'}).end('{"error":"Render failed"}');}
});
server.requestTimeout=15000;server.headersTimeout=10000;
server.listen(0,'127.0.0.1',()=>console.log('SHARD_RENDERER:'+server.address().port));
const parent=Number(process.env.SHARD_PARENT_PID);if(parent)setInterval(()=>{try{process.kill(parent,0);}catch{server.close();process.exit(0);}},1000).unref();
