import assert from 'node:assert/strict';
import fs from 'node:fs/promises';
import path from 'node:path';
import {spawn, spawnSync} from 'node:child_process';
import {startApp} from './harness.mjs';
const root=process.cwd();
const fixture=path.resolve('artifacts/runtime-fixture');
await fs.mkdir(path.join(fixture,'apps/item'),{recursive:true});
const posix=p=>p.replaceAll('\\','/');
await fs.writeFile(path.join(fixture,'Fixture.csproj'),`<Project Sdk="Microsoft.NET.Sdk.Web"><PropertyGroup><TargetFramework>net10.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable></PropertyGroup><ItemGroup><ProjectReference Include="${posix(path.join(root,'src/Shard.AspNetCore/Shard.AspNetCore.csproj'))}"/></ItemGroup><Import Project="${posix(path.join(root,'build/Shard.targets'))}"/></Project>`);
await fs.writeFile(path.join(fixture,'Program.cs'),`using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using Microsoft.AspNetCore.DataProtection;
using Shard.AspNetCore;
if (Environment.GetEnvironmentVariable("SHARD_EXPORT_MARKER") is string marker) File.WriteAllText(marker,"entry point ran");
var builder=WebApplication.CreateBuilder(args);
builder.Services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(AppContext.BaseDirectory,"keys")));
builder.Services.AddShard();
builder.Services.AddScoped<RequestScope>();
builder.Services.AddAuthentication("Fixture").AddScheme<AuthenticationSchemeOptions,FixtureAuthentication>("Fixture",_=>{});
builder.Services.AddAuthorization(options=>options.AddPolicy("Members",policy=>policy.RequireAuthenticatedUser().RequireRole("Member")));
var app=builder.Build();
app.UseAuthentication();app.UseAuthorization();app.MapShard();app.Run();
public sealed class RequestScope { public string Id {get;}=Guid.NewGuid().ToString(); }
public sealed class FixtureAuthentication(IOptionsMonitor<AuthenticationSchemeOptions> options,ILoggerFactory logger,UrlEncoder encoder):AuthenticationHandler<AuthenticationSchemeOptions>(options,logger,encoder)
{
 protected override Task<AuthenticateResult> HandleAuthenticateAsync()
 {
   var user=Request.Headers["X-Test-User"].ToString();
   if(string.IsNullOrEmpty(user)) return Task.FromResult(AuthenticateResult.NoResult());
   var identity=new ClaimsIdentity(new[]{new Claim(ClaimTypes.Name,user),new Claim(ClaimTypes.Role,Request.Headers["X-Test-Role"].ToString())},"Fixture");
   return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity),"Fixture")));
 }
}`);
await fs.writeFile(path.join(fixture,'apps/Async.shard'),`@{
 using Microsoft.AspNetCore.Mvc;
 public record Data(string Scope,string UserName,bool Cancellation);
 public async Task<Data> Load([FromServices] RequestScope scope,CancellationToken ct)
 { await Task.Delay(1,ct); return new(scope.Id,User.Identity?.Name??"anonymous",ct.CanBeCanceled); }
}
<script lang="ts">import type {PageData} from 'shard:pages/async';let {scope}:PageData=$props();</script><h1>{scope}</h1>`);
await fs.writeFile(path.join(fixture,'apps/Value.shard'),`@{ public record Data(string Message); public ValueTask<Data> Load() => ValueTask.FromResult(new Data("value-task")); }
<script lang="ts">import type {PageData} from 'shard:pages/value';let {message}:PageData=$props();</script><h1>{message}</h1>`);
await fs.writeFile(path.join(fixture,'apps/Secure.shard'),`@{
 using Microsoft.AspNetCore.Authorization;
 public record Data(string UserName);
 [Authorize(Policy="Members")] public Data Load()=>new(User.Identity!.Name!);
}
<script lang="ts">import type {PageData} from 'shard:pages/secure';let {userName}:PageData=$props();</script><h1>{userName}</h1>`);
await fs.writeFile(path.join(fixture,'apps/Missing.shard'),`@{ using Shard.AspNetCore; public record Data(string Text); public Data Load()=>throw new PageNotFoundException(); }
<h1>Not found</h1>`);
await fs.writeFile(path.join(fixture,'apps/item/[id].shard'),`@{ public record Data(int Id); public Data Load()=>new(Route.RequiredInt("id")); }
<script lang="ts">import type {PageData} from 'shard:pages/item/[id]';let {id}:PageData=$props();</script><h1>{id}</h1>`);
const marker=path.join(fixture,'entrypoint-ran.txt');
await fs.rm(marker,{force:true});
const build=spawnSync('dotnet',['build',path.join(fixture,'Fixture.csproj'),'--disable-build-servers','-m:1','-v:minimal'],{env:{...process.env,SHARD_EXPORT_MARKER:marker},encoding:'utf8',windowsHide:true});
await fs.writeFile(path.join(root,'artifacts/runtime-fixture-build.log'),build.stdout+build.stderr);
assert.equal(build.status,0,build.stdout+build.stderr);
await assert.rejects(fs.access(marker),'type export must not run application entry point');
const serverEnv={...process.env};
delete serverEnv.SHARD_EXPORT_MARKER;
const app=await startApp(path.join(fixture,'bin/Debug/net10.0/Fixture.dll'),0,serverEnv);
const checks=[];
try {
 const base=app.url;
 const headers={'X-Shard':'1'};
 const get=async(url,extra={})=>fetch(base+url,{headers:{...headers,...extra}});
 assert.equal((await(await get('/value')).json()).data.message,'value-task');checks.push('ValueTask loader');
 const [a,b]=await Promise.all(['alice','bob'].map(async name=>(await(await get('/async',{'X-Test-User':name})).json()).data));
 assert.equal(a.userName,'alice');assert.equal(b.userName,'bob');assert.notEqual(a.scope,b.scope);assert.equal(a.cancellation,true);checks.push('async loader, scoped DI, cancellation and parallel user isolation');
 assert.equal((await get('/secure')).status,401);
 assert.equal((await get('/secure',{'X-Test-User':'alice','X-Test-Role':'Guest'})).status,403);
 assert.equal((await(await get('/secure',{'X-Test-User':'alice','X-Test-Role':'Member'})).json()).data.userName,'alice');checks.push('policy metadata 401/403/authorized');
 assert.equal((await get('/missing')).status,404);checks.push('loader not found exception');
 assert.equal((await get('/item/no-number')).status,400);
 assert.equal((await(await get('/item/42')).json()).data.id,42);checks.push('route integer binding 400/valid');
 checks.push('contract exporter does not execute application entry point');
 await fs.writeFile(path.join(root,'artifacts/runtime-gaps-result.json'),JSON.stringify({status:'passed',checks},null,2));
 console.log('Runtime gap checks passed: '+checks.join('; '));
}finally{await app.stop();await fs.writeFile(path.join(root,'artifacts/runtime-fixture.log'),app.log());}
