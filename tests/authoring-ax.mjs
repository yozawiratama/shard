// AX: authoring experience. Default usings, root layout, page attributes, plain-parameter
// input, inferred services, Form helpers and the page's own module ('shard:page').
import assert from 'node:assert/strict';
import fs from 'node:fs/promises';
import path from 'node:path';
import {spawn,spawnSync} from 'node:child_process';
import {request} from 'playwright';
import {startApp,browser,evidence} from './harness.mjs';
const root=process.cwd(),checks=[];
const posix=p=>p.replaceAll('\\','/');
const compiler=path.resolve('src/Shard.Compiler/bin/Debug/net10.0/Shard.Compiler.dll');

// ---- compiler rules (no build needed) ----
const rules=path.resolve('artifacts/ax/rules-'+Date.now());
async function extract(name,files,success,message){
 const project=path.join(rules,name);
 for(const [file,text]of Object.entries(files)){await fs.mkdir(path.dirname(path.join(project,'apps',file)),{recursive:true});await fs.writeFile(path.join(project,'apps',file),text);}
 const result=spawnSync('dotnet',[compiler,'extract',project,path.join(project,'obj/shard')],{encoding:'utf8',windowsHide:true});
 assert.equal(result.status===0,success,name+': '+result.stderr);
 if(message)assert.match(result.stderr,message,name);
 return path.join(project,'obj/shard');
}
{
 const output=await extract('attribute-ok',{'Index.shard':'@{\n  @attribute [Authorize(Policy="A")]\n  // comment\n  using System.Text;\n  @attribute [DevelopmentOnly]\n  public record Data(string Text);\n  public Data Load()=>new("x");\n}\n<h1>x</h1>','_Layout.shard':'@{}\n<script>let {children}=$props();</script>{@render children()}'},true);
 const pages=JSON.parse(await fs.readFile(path.join(output,'pages.json'),'utf8'));assert.equal(pages.length,1,'layout is not a page');
 const code=await fs.readFile(path.join(output,pages[0].type.split('.').at(-1)+'.g.cs'),'utf8');
 assert.match(code,/#line 2 "[^"]+Index\.shard"\n\[Authorize\(Policy="A"\)\]/,'attribute keeps its source line');
 assert.ok(code.includes('[DevelopmentOnly]')&&code.includes('using Shard.AspNetCore;')&&code.includes('using System.Text;'));
 assert.ok(!code.includes('@attribute'),'attribute lines leave the member block');
 const layout=JSON.parse(await fs.readFile(path.join(output,'layout.json'),'utf8'));assert.equal(layout.source,'apps/_Layout.shard');
 await fs.rm(path.join(rules,'attribute-ok/apps/_Layout.shard'));await extract('attribute-ok',{},true);
 await assert.rejects(fs.access(path.join(output,'layout.json')),'removed layout leaves no stale manifest');
 await extract('page-allow-anonymous',{'Index.shard':'@{\n @attribute [AllowAnonymous]\n}\n<h1>x</h1>'},false,/Page-level \[AllowAnonymous\]/);
 await extract('attribute-malformed',{'Index.shard':'@{\n @attribute Authorize\n}\n<h1>x</h1>'},false,/@attribute expects/);
 await extract('attribute-not-attribute',{'Index.shard':'@{\n @attribute [Authorize(]\n}\n<h1>x</h1>'},false,/Invalid @attribute/);
 await extract('layout-nested',{'Index.shard':'@{}','admin/_Layout.shard':'@{}'},false,/root layout/);
 await extract('layout-action',{'Index.shard':'@{}','_Layout.shard':'@{[Action]public ShardResult Go()=>Refresh();}'},false,/cannot declare actions/);
 await extract('layout-attribute',{'Index.shard':'@{}','_Layout.shard':'@{\n@attribute [Authorize]\n}'},false,/cannot declare @attribute/);
 checks.push('compiler: @attribute placement/line mapping, layout manifest, page-level AllowAnonymous and layout misuse rejected');
}

// ---- fixture application ----
const fixture=path.resolve('artifacts/ax/fixture');await fs.rm(path.join(fixture,'apps'),{recursive:true,force:true});await fs.mkdir(path.join(fixture,'apps'),{recursive:true});
const csproj=name=>`<Project Sdk="Microsoft.NET.Sdk.Web"><PropertyGroup><TargetFramework>net10.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable><AssemblyName>${name}</AssemblyName></PropertyGroup><ItemGroup><ProjectReference Include="${posix(path.join(root,'src/Shard.AspNetCore/Shard.AspNetCore.csproj'))}"/></ItemGroup><Import Project="${posix(path.join(root,'build/Shard.targets'))}"/></Project>`;
const program=`using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using Microsoft.AspNetCore.DataProtection;
using Shard.AspNetCore;
var builder=WebApplication.CreateBuilder(args);
builder.Services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(AppContext.BaseDirectory,"keys")));
builder.Services.AddShard().AddNodeRenderer();
builder.Services.AddSingleton<Greeter>();
builder.Services.AddAuthentication("Fixture").AddScheme<AuthenticationSchemeOptions,FixtureAuthentication>("Fixture",_=>{});
builder.Services.AddAuthorization(options=>options.AddPolicy("Members",policy=>policy.RequireAuthenticatedUser().RequireRole("Member")));
var app=builder.Build();
app.UseAuthentication();app.UseAuthorization();app.MapShard();app.Run();
public sealed class Greeter { public string Name(ClaimsPrincipal user)=>user.Identity?.Name??"anonymous"; }
public sealed class Ghost { }
public sealed class FixtureAuthentication(IOptionsMonitor<AuthenticationSchemeOptions> options,ILoggerFactory logger,UrlEncoder encoder):AuthenticationHandler<AuthenticationSchemeOptions>(options,logger,encoder)
{
 protected override Task<AuthenticateResult> HandleAuthenticateAsync()
 {
   var user=Request.Headers["X-Test-User"].ToString();
   if(string.IsNullOrEmpty(user)) return Task.FromResult(AuthenticateResult.NoResult());
   var claims=new List<Claim>{new(ClaimTypes.Name,user)};
   claims.AddRange(Request.Headers["X-Test-Role"].ToString().Split(',',StringSplitOptions.RemoveEmptyEntries).Select(role=>new Claim(ClaimTypes.Role,role)));
   return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity(claims,"Fixture")),"Fixture")));
 }
}`;
await fs.writeFile(path.join(fixture,'Fixture.csproj'),csproj('Fixture'));await fs.writeFile(path.join(fixture,'Program.cs'),program);
const pages={
 // No using at all: the default set must cover attributes, claims, results and services.
 '_Layout.shard':`@{
  public record Data(string User);
  public Data Load(Greeter greeter) => new(greeter.Name(User));
}
<script lang="ts">import type {LayoutProps} from 'shard:layout';let {user,children}:LayoutProps=$props();</script>
<header data-layout>{user}</header>{@render children()}`,
 'Plain.shard':`@{
  public record Data(string Text);
  public record Item([Required, StringLength(3)] string Title);
  [AllowAnonymous] public Data Load(Greeter greeter, CancellationToken ct) => new(greeter.Name(User));
  [Action, AllowAnonymous]
  public ShardResult Echo([Required, RegularExpression("^a+$", ErrorMessage = "Hanya huruf a.")] string code, int count = 1, string? note = null)
    => code == "aaa" ? Redirect("/other") : Invalid("_form", code + ":" + count + ":" + (note ?? "-"));
  [Action, AllowAnonymous] public ShardResult Save(Item input, Greeter greeter) => Refresh();
  [Action, AllowAnonymous] public ShardResult Pick([Required, AllowedValues("red", "blue")] string colour) => Refresh();
}
<script lang="ts">
  import {Form,Field,Submit} from '@shard/svelte';
  import {echo,pick,type PageData} from 'shard:page';
  import {useLayout} from 'shard:layout';
  let {text}:PageData=$props();const layout=useLayout();
</script>
<h1>Plain {text}</h1><p id="who">{layout.user}</p>
<Form action={echo}><Field name="code" label="Kode"/><Submit>Kirim</Submit></Form>
<Form action={pick}><Field name="colour"/><Submit>Pilih</Submit></Form>
<a href="/other">Ke lain</a>`,
 'Other.shard':`@{}
<h1>Other</h1><a href="/plain">Kembali</a>`,
 'Members.shard':`@{
  @attribute [Authorize(Policy = "Members")]
  public record Data(string Name);
  public Data Load() => new(User.Identity!.Name!);
  [Action] public ShardResult Touch() => Refresh();
  [Action, AllowAnonymous] public ShardResult Open() => Refresh();
  [Action, Authorize(Roles = "Admin")] public ShardResult Admin() => Refresh();
}
<h1>Members</h1>`,
 'Dev.shard':`@{
  @attribute [DevelopmentOnly]
  [Action, AllowAnonymous] public ShardResult Ping() => Refresh();
}
<h1>Dev only</h1>`,
 'Public.shard':`@{
  public record Data(string Text);
  [AllowAnonymous, Render(RenderMode.Prerender)] public Data Load() => new("public");
}
<script lang="ts">import {useLayout} from 'shard:layout';const layout=useLayout();</script>
<h1>Public</h1><p>{layout.user}</p>`
};
for(const [file,text]of Object.entries(pages))await fs.writeFile(path.join(fixture,'apps',file),text);
const build=project=>spawnSync('dotnet',['build',project,'--disable-build-servers','-m:1','-v:minimal'],{encoding:'utf8',windowsHide:true});

// ---- build-time and startup rejections ----
await fs.writeFile(path.join(fixture,'apps/Bad.shard'),'@{\n  @attribute [NoSuchAttribute]\n}\n<h1>Bad</h1>');
let failed=build(path.join(fixture,'Fixture.csproj'));assert.notEqual(failed.status,0);
assert.match(failed.stdout+failed.stderr,/Bad\.shard\(2,\d+\).*error CS0246/,'unknown page attribute maps to its .shard line');
await fs.writeFile(path.join(fixture,'apps/Bad.shard'),'@{\n  public record Data(string T);\n  public Data Load(string id) => new(id);\n}\n<h1>Bad</h1>');
failed=build(path.join(fixture,'Fixture.csproj'));assert.notEqual(failed.status,0);assert.match(failed.stdout+failed.stderr,/Load takes services only/);
await fs.writeFile(path.join(fixture,'apps/Bad.shard'),'@{\n  public record A(string T);\n  [Action] public ShardResult Mix(A input, string extra) => Refresh();\n}\n<h1>Bad</h1>');
failed=build(path.join(fixture,'Fixture.csproj'));assert.notEqual(failed.status,0);assert.match(failed.stdout+failed.stderr,/either one record or plain parameters/);
checks.push('build: unknown @attribute mapped to source line; Load input and mixed record+parameters rejected');
// A class that is neither a record nor registered must stop the application, never bind request data.
await fs.writeFile(path.join(fixture,'apps/Bad.shard'),'@{\n  [Action, AllowAnonymous] public ShardResult Haunt(Ghost ghost) => Refresh();\n}\n<h1>Bad</h1>');
let built=build(path.join(fixture,'Fixture.csproj'));assert.equal(built.status,0,built.stdout+built.stderr);
const refused=spawnSync('dotnet',[path.join(fixture,'bin/Debug/net10.0/Fixture.dll'),'--urls','http://127.0.0.1:0'],{cwd:path.join(fixture,'bin/Debug/net10.0'),encoding:'utf8',windowsHide:true,timeout:30000});
assert.notEqual(refused.status,0,'unregistered service parameter must stop startup');assert.match(refused.stdout+refused.stderr,/Ghost.*is not a registered service/);
checks.push('startup: unregistered class parameter refused instead of bound from the request');
await fs.rm(path.join(fixture,'apps/Bad.shard'));
built=build(path.join(fixture,'Fixture.csproj'));await fs.writeFile('artifacts/ax/fixture-build.log',built.stdout+built.stderr);assert.equal(built.status,0,built.stdout+built.stderr);
const types=await fs.readFile(path.join(fixture,'obj/shard/shard.d.ts'),'utf8');
assert.ok(types.includes('declare module "shard:layout" { export type LayoutData = { "user": string }'),'layout data is typed');
assert.ok(types.includes('ActionRef<{ "code": string; "count"?: number; "note"?: string | null }>'),'parameter input is typed: '+types);
const contracts=JSON.parse(await fs.readFile(path.join(fixture,'obj/shard/contracts.json'),'utf8'));
const plain=contracts.find(p=>p.key==='plain');
assert.deepEqual(plain.actions.find(a=>a.name==='pick').fields.map(f=>[f.name,f.type,f.options]),[['colour','select',['red','blue']]]);
assert.equal(plain.actions.find(a=>a.name==='save').fields[0].required,true,'record parameter annotations reach the contract without property:');
checks.push('contracts: typed layout, parameter inputs, AllowedValues select, record parameter annotations');

// ---- editor worker sees the same page as the build ----
{
 // The classic block form stays supported next to Shard declarations; check it on a fixed text.
 const file=path.resolve('samples/Hello/apps/demo/Login.shard'),text="@{\n    @attribute [DevelopmentOnly]\n\n    [Action, AllowAnonymous]\n    public async Task<ShardResult> Login([Required, AllowedValues(\"alice\", \"bob\", \"editor\")] string account)\n    {\n        await SignIn(\"Demo\", account, roles: [account == \"editor\" ? \"Editor\" : \"Author\"]);\n        return Redirect(\"/todo\");\n    }\n\n    [Action, Authorize(Policy = \"SignedIn\")]\n    public async Task<ShardResult> Logout()\n    {\n        await SignOut(\"Demo\");\n        return Redirect(\"/demo/login\");\n    }\n}\n\n"+(await fs.readFile(file,'utf8')).slice((await fs.readFile(file,'utf8')).indexOf('<script'));
 const worker=spawn('dotnet',[compiler,'language',path.resolve('samples/Hello'),'--stdio'],{windowsHide:true,stdio:['pipe','pipe','pipe']});
 const ask=request=>new Promise((resolve,reject)=>{let data='';const on=chunk=>{data+=chunk;if(data.includes('\n')){worker.stdout.off('data',on);resolve(JSON.parse(data));}};worker.stdout.on('data',on);worker.on('error',reject);worker.stdin.write(JSON.stringify(request)+'\n');});
 try{
  const diagnostics=await ask({file,text,position:0,operation:'diagnostics'});assert.deepEqual(diagnostics.diagnostics,[],'Login.shard has no C# errors in the editor without any using');
  const broken=await ask({file,text:text.replace('[DevelopmentOnly]','[NoSuchAttribute]'),position:0,operation:'diagnostics'});assert.ok(broken.diagnostics.length>0&&broken.diagnostics.every(d=>d.line===1),'editor maps a page attribute error to its line: '+JSON.stringify(broken.diagnostics));
  const projection=await ask({file,text,position:0,operation:'projection'});assert.ok(projection.frontend.includes("from 'shard:pages/demo/login'"));assert.ok(!projection.frontend.includes("'shard:page'"));
  assert.equal(projection.frontend.split('\n').length,text.split('\n').length,'projection keeps every line in place');
 }finally{worker.kill();}
 checks.push('editor worker: default usings and @attribute match the build; shard:page resolves to the route module');
}

// ---- runtime ----
const run=environment=>startApp(path.join(fixture,'bin/Debug/net10.0/Fixture.dll'),0,{...process.env,ASPNETCORE_ENVIRONMENT:environment});
const production=await run('Production');
try{
 assert.equal((await fetch(production.url+'/dev')).status,404);assert.equal((await fetch(production.url+'/dev/_actions/ping',{method:'POST'})).status,404);
 assert.equal((await fetch(production.url+'/other')).status,200);
 checks.push('DevelopmentOnly page and its action do not exist outside Development');
}finally{await production.stop();}
const app=await run('Development');let chrome;
try{
 const client=async(user,role)=>{const api=await request.newContext({baseURL:app.url,extraHTTPHeaders:{'X-Shard':'1',...(user?{'X-Test-User':user}:{}),...(role?{'X-Test-Role':role}:{})}});
  const page=async url=>{const response=await api.get(url);return{status:response.status(),payload:response.ok()?await response.json():null};};
  const post=async(url,name,data,options={})=>{const {payload}=await page(options.token??url);return api.post(url+'/_actions/'+name,{headers:{'X-CSRF-TOKEN':payload.csrf,'X-Shard-Build':payload.buildId},...(options.form?{form:{...data,__RequestVerificationToken:payload.csrf}}:{data})});};
  return{api,page,post};};
 const anonymous=await client(),alice=await client('alice','Guest'),member=await client('mia','Member'),admin=await client('ada','Member,Admin');
 assert.equal((await fetch(app.url+'/dev')).status,200);checks.push('DevelopmentOnly page exists in Development');
 // layout data
 assert.equal((await anonymous.page('/plain')).payload.layout.user,'anonymous');
 const signed=(await alice.page('/plain')).payload;assert.equal(signed.layout.user,'alice');assert.equal(signed.data.text,'alice');
 const publicPage=await alice.api.get('/public');assert.equal(publicPage.headers()['x-shard-prerender'],'public');assert.equal((await publicPage.json()).layout.user,'anonymous','prerendered page never carries the signed-in user');
 const html=await(await fetch(app.url+'/public',{headers:{'X-Test-User':'alice'}})).text();assert.ok(html.includes('<header data-layout')&&!html.includes('alice'),'server-rendered public HTML includes the layout without user data');
 checks.push('layout Load: per-user data on pages, anonymous on prerendered pages, rendered on the server');
 // page-level authorization matrix
 assert.equal((await anonymous.page('/members')).status,401);assert.equal((await alice.page('/members')).status,403);assert.equal((await member.page('/members')).status,200);
 assert.equal((await anonymous.post('/members','touch',{},{token:'/plain'})).status(),401);assert.equal((await alice.post('/members','touch',{},{token:'/plain'})).status(),403);assert.equal((await member.post('/members','touch',{})).status(),200);
 assert.equal((await anonymous.post('/members','open',{},{token:'/plain'})).status(),200,'explicit AllowAnonymous on one action is visible and wins');
 assert.equal((await member.post('/members','admin',{})).status(),403,'page policy and action policy both apply');assert.equal((await admin.post('/members','admin',{})).status(),200);
 checks.push('@attribute authorization: 401/403/200 for Load and actions, action AllowAnonymous override, combined policies');
 // plain-parameter input
 const echo=async(data,options)=>{const response=await anonymous.post('/plain','echo',data,options);return{status:response.status(),body:await response.json().catch(()=>null)};};
 assert.deepEqual((await echo({code:'aa'})).body.errors,{_form:'aa:1:-'},'defaults apply to missing optional parameters');
 assert.deepEqual((await echo({code:'aa',count:'3',note:'n'})).body.errors,{_form:'aa:3:n'});
 assert.deepEqual((await echo({code:'aa',note:null})).body.errors,{_form:'aa:1:-'});
 let invalid=await echo({code:'b'});assert.equal(invalid.status,422);assert.deepEqual(invalid.body.errors,{code:'Hanya huruf a.'});
 assert.equal((await echo({code:'   '})).status,422);
 assert.equal((await echo({})).status,400,'missing required parameter');assert.equal((await echo({code:null})).status,400,'null for a non-nullable parameter');
 assert.equal((await echo({code:'aa',extra:1})).status,400,'unknown field');assert.equal((await echo({code:'aa',count:'x'})).status,400,'wrong type');
 assert.equal((await anonymous.api.post('/plain/_actions/echo',{data:{code:'aa'}})).status(),400,'antiforgery still required');
 assert.deepEqual((await echo({code:'aa',count:'2'},{form:true})).body.errors,{_form:'aa:2:-'},'form transport binds parameters');
 assert.equal((await echo({code:'aa',extra:'1'},{form:true})).status,400,'form transport rejects unknown fields');
 assert.equal((await anonymous.post('/plain','pick',{colour:'green'})).status(),422);assert.equal((await anonymous.post('/plain','pick',{colour:'blue'})).status(),200);
 const save=await anonymous.post('/plain','save',{title:'toolong'});assert.equal(save.status(),422);assert.ok((await save.json()).errors.title,'record parameter annotation validates without property:');
 assert.equal((await anonymous.post('/plain','save',{title:'ok'})).status(),200);assert.equal((await anonymous.post('/plain','save',{title:'ok',owner:'x'})).status(),400);
 checks.push('parameter input: defaults, nullable, validation 422, missing/null/unknown/wrong type 400, CSRF, form transport; record annotations without property:');
 // browser: layout persists, Field/Submit, own-module import
 chrome=await browser();const context=await chrome.newContext({extraHTTPHeaders:{'X-Test-User':'alice'}});const page=await context.newPage();const errors=[];page.on('pageerror',e=>errors.push(e.message));
 await page.goto(app.url+'/plain');await page.getByRole('heading',{name:'Plain alice'}).waitFor();assert.equal(await page.locator('#who').textContent(),'alice');
 await page.evaluate(()=>{document.querySelector('header[data-layout]').dataset.mark='kept';});
 await page.getByRole('link',{name:'Ke lain'}).click();await page.getByRole('heading',{name:'Other'}).waitFor();
 assert.equal(await page.locator('header[data-layout]').getAttribute('data-mark'),'kept','layout is not remounted by navigation');
 await page.getByRole('link',{name:'Kembali'}).click();await page.getByRole('heading',{name:'Plain alice'}).waitFor();
 assert.equal(await page.getByLabel('Kode').getAttribute('required'),'','Field takes required from the C# parameter');
 assert.deepEqual(await page.getByLabel('Colour').locator('option').allTextContents(),['red','blue'],'Field renders AllowedValues as a select with the parameter name as label');
 await page.getByLabel('Kode').fill('b');await page.getByRole('button',{name:'Kirim'}).click();await page.getByText('Hanya huruf a.').waitFor();
 assert.equal(await page.getByLabel('Kode').getAttribute('aria-invalid'),'true');
 await page.getByLabel('Kode').fill('aaa');await page.getByRole('button',{name:'Kirim'}).click();await page.getByRole('heading',{name:'Other'}).waitFor();
 assert.deepEqual(errors,[]);
 checks.push('browser: layout survives navigation, useLayout data, Field/Submit from C# metadata, field error, redirect through shard:page action');
 await evidence('ax-authoring',{status:'passed',checks,independentQA:'NOT REQUESTED'});console.log(checks.join('\n'));
}finally{if(chrome)await chrome.close();await app.stop();await fs.writeFile('artifacts/ax/fixture-app.log',app.log());}
