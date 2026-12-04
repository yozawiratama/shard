import assert from 'node:assert/strict';import fs from 'node:fs/promises';import path from 'node:path';import crypto from 'node:crypto';import https from 'node:https';import net from 'node:net';import {spawn,spawnSync} from 'node:child_process';
import {browser,stop,evidence} from './harness.mjs';
const root=process.cwd(),fixture=path.resolve('artifacts/bff-fixture'),data=path.join(fixture,'data-'+Date.now());
await fs.mkdir(path.join(fixture,'apps'),{recursive:true});await fs.mkdir(data,{recursive:true});
const posix=p=>p.replaceAll('\\','/');
await fs.writeFile(path.join(fixture,'Fixture.csproj'),`<Project Sdk="Microsoft.NET.Sdk.Web"><PropertyGroup><TargetFramework>net10.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable></PropertyGroup><ItemGroup><ProjectReference Include="${posix(path.join(root,'src/Shard.AspNetCore/Shard.AspNetCore.csproj'))}"/></ItemGroup><Import Project="${posix(path.join(root,'build/Shard.targets'))}"/></Project>`);
await fs.writeFile(path.join(fixture,'apps/Profile.shard'),`@{using Microsoft.AspNetCore.Authorization;public record Data(string Name);[Authorize]public Data Load()=>new(User.Identity!.Name!);}\n<script lang="ts">import type{PageData}from'shard:pages/profile';let{name}:PageData=$props();</script><h1>{name}</h1>`);
await fs.writeFile(path.join(fixture,'apps/Login.shard'),'@{}<a href="/_bff/login?returnUrl=/profile">Masuk BFF</a>');
await fs.writeFile(path.join(fixture,'Program.cs'),`using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Shard.AspNetCore;
var builder=WebApplication.CreateBuilder(args);
var directory=builder.Configuration["DataDirectory"]!;Directory.CreateDirectory(directory);
var certificateFile=Path.Combine(directory,"local.pfx");
if(!File.Exists(certificateFile)){
 using var rsa=RSA.Create(2048);var request=new CertificateRequest("CN=localhost",rsa,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
 var san=new SubjectAlternativeNameBuilder();san.AddDnsName("localhost");san.AddIpAddress(System.Net.IPAddress.Loopback);request.CertificateExtensions.Add(san.Build());request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false,false,0,false));request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature,false));
 using var certificate=request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1),DateTimeOffset.UtcNow.AddDays(2));File.WriteAllBytes(certificateFile,certificate.Export(X509ContentType.Pfx));File.WriteAllText(Path.Combine(directory,"cert.pem"),certificate.ExportCertificatePem());File.WriteAllText(Path.Combine(directory,"key.pem"),rsa.ExportPkcs8PrivateKeyPem());
}
var tls=X509CertificateLoader.LoadPkcs12FromFile(certificateFile,null);
builder.WebHost.ConfigureKestrel(k=>k.ListenLocalhost(int.Parse(builder.Configuration["FixturePort"]!),listen=>listen.UseHttps(tls)));
builder.Services.AddShard().AddBff(o=>{o.Authority="https://127.0.0.1:5440";o.ClientId="shard-fixture";o.ClientSecret="fixture-only-not-a-production-secret";o.DatabasePath=Path.Combine(directory,"sessions.db");o.KeyDirectory=Path.Combine(directory,"keys");o.Scopes=["openid","profile","offline_access"];o.AllowedApiOrigins=["https://127.0.0.1:5440"];});
builder.Services.Configure<OpenIdConnectOptions>(BffExtensions.OidcScheme,o=>o.BackchannelHttpHandler=new HttpClientHandler{ServerCertificateCustomValidationCallback=(_,_,_,_)=>true});
builder.Services.AddHttpClient("Shard.Bff.Token").ConfigurePrimaryHttpMessageHandler(()=>new HttpClientHandler{ServerCertificateCustomValidationCallback=(_,_,_,_)=>true});
builder.Services.AddHttpClient("api",c=>c.BaseAddress=new Uri("https://127.0.0.1:5440")).ConfigurePrimaryHttpMessageHandler(()=>new HttpClientHandler{ServerCertificateCustomValidationCallback=(_,_,_,_)=>true}).AddHttpMessageHandler<BffTokenHandler>();
var app=builder.Build();app.UseAuthentication();app.UseAuthorization();app.MapShard();app.MapShardBff();
app.MapGet("/",()=>"Signed out").AllowAnonymous();
app.MapGet("/downstream",async(IHttpClientFactory factory)=>{using var response=await factory.CreateClient("api").GetAsync("/resource");return Results.Content(await response.Content.ReadAsStringAsync(),"application/json",statusCode:(int)response.StatusCode);}).RequireAuthorization();
app.MapGet("/blocked",async(IHttpClientFactory factory)=>{try{await factory.CreateClient("api").GetAsync("https://unregistered.invalid/resource");return Results.StatusCode(500);}catch(InvalidOperationException){return Results.BadRequest();}}).RequireAuthorization();
app.MapPost("/_test/expire",async(HttpContext context,IBffSessionStore store)=>{var sid=context.User.FindFirstValue("shard:sid")!;await using var lease=await store.Lease(sid);var session=(await store.Get(sid))!;await store.Set(sid,session with{AccessExpires=DateTimeOffset.UtcNow.AddMinutes(-1)});return Results.Ok();}).RequireAuthorization();
app.Run();`);
const build=spawnSync('dotnet',['build',path.join(fixture,'Fixture.csproj'),'--disable-build-servers','-m:1','-v:minimal'],{encoding:'utf8',windowsHide:true});await fs.writeFile('artifacts/bff-build.log',build.stdout+build.stderr);assert.equal(build.status,0,build.stdout+build.stderr);
const processes=[];let issuer,chrome;const checks=[];let refreshes=0,denyRefresh=false,logoutHint=false;
const codes=new Map(),refreshTokens=new Map(),accessTokens=new Map();
const pair=crypto.generateKeyPairSync('rsa',{modulusLength:2048});const jwk=pair.publicKey.export({format:'jwk'});Object.assign(jwk,{kid:'fixture-key',use:'sig',alg:'RS256'});
const encode=value=>Buffer.from(JSON.stringify(value)).toString('base64url');
function jwt(nonce){const now=Math.floor(Date.now()/1000),input=encode({alg:'RS256',kid:'fixture-key',typ:'JWT'})+'.'+encode({iss:'https://127.0.0.1:5440',aud:'shard-fixture',sub:'alice',name:'Alice fixture',roles:['Member'],nonce,iat:now,nbf:now-5,exp:now+3600});return input+'.'+crypto.sign('RSA-SHA256',Buffer.from(input),pair.privateKey).toString('base64url');}
async function listen(port){
 const child=spawn('dotnet',[path.join(fixture,'bin/Debug/net10.0/Fixture.dll')],{env:{...process.env,DataDirectory:data,FixturePort:String(port)},stdio:['ignore','pipe','pipe'],windowsHide:true});processes.push(child);let log='';child.stdout.on('data',d=>log+=d);child.stderr.on('data',d=>log+=d);
 for(let i=0;i<150;i++){if(child.exitCode!==null)throw new Error(log);const up=await new Promise(resolve=>{const socket=net.connect(port,'127.0.0.1');socket.once('connect',()=>{socket.destroy();resolve(true);});socket.once('error',()=>resolve(false));});if(up)return;await new Promise(r=>setTimeout(r,100));}throw new Error('BFF host did not start: '+log);
}
try{
 await listen(5441);
 issuer=https.createServer({cert:await fs.readFile(path.join(data,'cert.pem')),key:await fs.readFile(path.join(data,'key.pem'))},async(req,res)=>{
  const url=new URL(req.url,'https://127.0.0.1:5440');const json=value=>res.writeHead(200,{'content-type':'application/json'}).end(JSON.stringify(value));
  if(url.pathname==='/.well-known/openid-configuration')return json({issuer:'https://127.0.0.1:5440',authorization_endpoint:'https://127.0.0.1:5440/authorize',token_endpoint:'https://127.0.0.1:5440/token',jwks_uri:'https://127.0.0.1:5440/keys',end_session_endpoint:'https://127.0.0.1:5440/logout',response_types_supported:['code'],subject_types_supported:['public'],id_token_signing_alg_values_supported:['RS256'],token_endpoint_auth_methods_supported:['client_secret_post'],code_challenge_methods_supported:['S256']});
  if(url.pathname==='/keys')return json({keys:[jwk]});
  if(url.pathname==='/authorize'){assert.equal(url.searchParams.get('code_challenge_method'),'S256');const code=crypto.randomBytes(16).toString('hex');codes.set(code,{nonce:url.searchParams.get('nonce'),challenge:url.searchParams.get('code_challenge')});const redirect=new URL(url.searchParams.get('redirect_uri'));redirect.searchParams.set('code',code);redirect.searchParams.set('state',url.searchParams.get('state'));return res.writeHead(302,{location:redirect.href}).end();}
  if(url.pathname==='/token'){
   let body='';for await(const chunk of req)body+=chunk;const input=new URLSearchParams(body);if(input.get('client_secret')!=='fixture-only-not-a-production-secret')return res.writeHead(401).end();
   if(input.get('grant_type')==='authorization_code'){
    const code=codes.get(input.get('code'));codes.delete(input.get('code'));if(!code||crypto.createHash('sha256').update(input.get('code_verifier')||'').digest('base64url')!==code.challenge)return res.writeHead(400).end();
    const access=crypto.randomBytes(24).toString('hex'),refresh=crypto.randomBytes(24).toString('hex');accessTokens.set(access,'alice');refreshTokens.set(refresh,'alice');return json({access_token:access,refresh_token:refresh,id_token:jwt(code.nonce),token_type:'Bearer',expires_in:1});
   }
   if(input.get('grant_type')==='refresh_token'){
    refreshes++;if(denyRefresh||!refreshTokens.has(input.get('refresh_token')))return res.writeHead(400,{'content-type':'application/json'}).end('{"error":"invalid_grant"}');
    refreshTokens.delete(input.get('refresh_token'));const access=crypto.randomBytes(24).toString('hex'),refresh=crypto.randomBytes(24).toString('hex');accessTokens.set(access,'alice');refreshTokens.set(refresh,'alice');await new Promise(r=>setTimeout(r,150));return json({access_token:access,refresh_token:refresh,token_type:'Bearer',expires_in:300});
   }
  }
  if(url.pathname==='/resource'){const token=req.headers.authorization?.replace(/^Bearer /,'');if(!accessTokens.has(token))return res.writeHead(401).end();return json({subject:accessTokens.get(token)});}
  if(url.pathname==='/logout'){logoutHint=!!url.searchParams.get('id_token_hint');const redirect=new URL(url.searchParams.get('post_logout_redirect_uri'));if(url.searchParams.has('state'))redirect.searchParams.set('state',url.searchParams.get('state'));return res.writeHead(302,{location:redirect.href}).end();}
  res.writeHead(404).end();
 });await new Promise(resolve=>issuer.listen(5440,'127.0.0.1',resolve));await listen(5442);
 chrome=await browser();const context=await chrome.newContext({ignoreHTTPSErrors:true});const page=await context.newPage();
 await page.goto('https://127.0.0.1:5441/login');await page.getByRole('link',{name:'Masuk BFF'}).click();await page.getByRole('heading',{name:'Alice fixture'}).waitFor();checks.push('Native BFF link from Shard page; OIDC code + PKCE + signed ID token roundtrip');
 const headers={'X-Shard':'1'};const profile=await(await context.request.get('https://127.0.0.1:5441/profile',{headers})).json();
 const results=await Promise.all([5441,5442].map(port=>context.request.get(`https://127.0.0.1:${port}/downstream`)));
 for(const result of results){assert.equal(result.status(),200);assert.equal((await result.json()).subject,'alice');}
 assert.equal(refreshes,1);checks.push('two instances share protected session, rotate token and serialize refresh');
 for(const token of accessTokens.keys())assert.ok(!JSON.stringify(profile).includes(token));
 assert.equal((await context.request.get('https://127.0.0.1:5441/blocked')).status(),400);checks.push('tokens absent from page; unregistered downstream origin blocked');
 assert.equal((await context.request.post('https://127.0.0.1:5441/_bff/logout')).status(),400);
 const originalCookies=await context.cookies();
 const navigation=page.waitForURL('https://127.0.0.1:5441/');
 await page.evaluate(csrf=>{const form=document.createElement('form');form.method='post';form.action='/_bff/logout';const input=document.createElement('input');input.name='__RequestVerificationToken';input.value=csrf;form.append(input);document.body.append(form);form.submit();},profile.csrf);await navigation;
 assert.equal(logoutHint,true);const replay=await chrome.newContext({ignoreHTTPSErrors:true});await replay.addCookies(originalCookies);assert.equal((await replay.request.get('https://127.0.0.1:5442/_bff/user')).status(),401);await replay.close();checks.push('logout requires CSRF, uses ID token hint and revokes copied cookie on second instance');
 await page.goto('https://127.0.0.1:5441/_bff/login?returnUrl=/profile');await page.getByRole('heading',{name:'Alice fixture'}).waitFor();denyRefresh=true;
 assert.equal((await context.request.get('https://127.0.0.1:5441/downstream')).status(),401);assert.equal((await context.request.get('https://127.0.0.1:5441/_bff/user')).status(),401);checks.push('invalid_grant invalidates server session');
 await evidence('0.6-bff',{status:'passed',checks});console.log(checks.join('\n'));
}finally{if(chrome)await chrome.close();if(issuer)await new Promise(resolve=>issuer.close(resolve));for(const child of processes)await stop(child);}
