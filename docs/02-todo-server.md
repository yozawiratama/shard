# Persisted Todo

The runnable /todo sample uses SQLite through a DI service. Load queries the current account only. Add/SetDone/Remove enforce authorization separately, validate input and check row versions. The repository returns404 for another account's row and409 for stale versions. Queries cap loaded rows at100. SQL is parameterized.

The browser imports generated descriptors instead of writing fetch URLs or DTO interfaces. Form retains input and shows validation errors; it disables repeated submission while pending. Network failures never retry mutations automatically.

## Page

```svelte
@{
    using Demo;
    using Shard.AspNetCore;
    using System.ComponentModel.DataAnnotations;
    using System.Security.Claims;
    using Microsoft.AspNetCore.Authorization;
    using Microsoft.AspNetCore.Mvc;
    public record Data(string Name,List<Todo> Items);
    public record AddInput([property:Required,StringLength(200)]string Text);
    public record SetInput([property:Range(1,int.MaxValue)]int Id,bool Done,[property:Range(1,int.MaxValue)]int Version);
    public record RemoveInput([property:Range(1,int.MaxValue)]int Id,[property:Range(1,int.MaxValue)]int Version);
    [Authorize(Policy="SignedIn")]
    public Data Load([FromServices]Repository db)=>new(User.Identity!.Name!,db.Todos(User.FindFirstValue("sub")!));
    [Action,Authorize(Policy="SignedIn")]
    public ShardResult Add(AddInput input,[FromServices]Repository db){db.AddTodo(User.FindFirstValue("sub")!,input.Text.Trim());return ShardResult.Refresh();}
    [Action,Authorize(Policy="SignedIn")]
    public ShardResult SetDone(SetInput input,[FromServices]Repository db)=>Outcome(db.SetTodo(User.FindFirstValue("sub")!,input.Id,input.Version,input.Done));
    [Action,Authorize(Policy="SignedIn")]
    public ShardResult Remove(RemoveInput input,[FromServices]Repository db)=>Outcome(db.SetTodo(User.FindFirstValue("sub")!,input.Id,input.Version,null));
    private ShardResult Outcome(string result)=>result=="ok"?ShardResult.Refresh():result=="missing"?ShardResult.NotFound():ShardResult.Conflict("Tugas sudah berubah. Muat ulang dahulu.");
}
<script lang="ts">
  import {Form} from '@shard/svelte';import {add,setDone,remove} from 'shard:pages/todo';import type {PageData} from 'shard:pages/todo';import Nav from '../ui/Nav.svelte';let {name,items}:PageData=$props();
</script>
<svelte:head><title>Todo tersimpan — Shard</title></svelte:head>
<main><Nav {name}/><h1>Todo tersimpan</h1><p>Data ini hanya milik {name}.</p>
<Form action={add} resetOnSuccess>{#snippet children({pending,errors})}<label for="text">Tugas baru</label><input id="text" name="text" required maxlength="200"/>{#if errors.text}<p role="alert">{errors.text}</p>{/if}<button disabled={pending}>Tambah</button>{/snippet}</Form>
<ul>{#each items as todo(todo.id)}<li><span class:done={todo.done}>{todo.text}</span>
<Form action={setDone}>{#snippet children({pending})}<input type="hidden" name="id" value={todo.id}/><input type="hidden" name="version" value={todo.version}/><input type="hidden" name="done" value={String(!todo.done)}/><button disabled={pending}>{todo.done?'Buka lagi':'Selesai'}</button>{/snippet}</Form>
<Form action={remove}>{#snippet children({pending})}<input type="hidden" name="id" value={todo.id}/><input type="hidden" name="version" value={todo.version}/><button disabled={pending} aria-label={`Hapus ${todo.text}`}>Hapus</button>{/snippet}</Form></li>{:else}<li>Belum ada tugas.</li>{/each}</ul></main>
<style>main{max-width:50rem;margin:2rem auto;padding:1rem}main :global(form),li{display:flex;gap:.75rem;flex-wrap:wrap;align-items:center}ul{padding:0;list-style:none}li{padding:1rem 0;border-bottom:1px solid #ddd}.done{text-decoration:line-through}input:not([type=hidden]){padding:.6rem}</style>

```

## Host

Demo login exists only in Development. Configure real authentication in your application. The service can move into another project without changing the .shard format.

```csharp
using Demo;
using Shard.AspNetCore;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
var builder=WebApplication.CreateBuilder(args);
var data=builder.Configuration["DataDirectory"]??Path.Combine(builder.Environment.ContentRootPath,"App_Data");
builder.Services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(data,"keys")));
builder.Services.AddSingleton(new Repository(Path.Combine(data,"shard.db")));
builder.Services.AddAuthentication("Demo").AddCookie("Demo",o=>{
    o.Cookie.Name="Shard.Demo";o.Cookie.HttpOnly=true;o.Cookie.SameSite=SameSiteMode.Lax;o.Cookie.SecurePolicy=builder.Environment.IsDevelopment()?CookieSecurePolicy.SameAsRequest:CookieSecurePolicy.Always;o.LoginPath="/demo/login";
    o.Events.OnRedirectToLogin=c=>{if(c.Request.Headers["X-Shard"]=="1"||c.Request.Path.Value?.Contains("/_actions/")==true)c.Response.StatusCode=401;else c.Response.Redirect(c.RedirectUri);return Task.CompletedTask;};
    o.Events.OnRedirectToAccessDenied=c=>{c.Response.StatusCode=403;return Task.CompletedTask;};
});
builder.Services.AddAuthorization(o=>{
    o.AddPolicy("SignedIn",p=>p.RequireAuthenticatedUser().RequireClaim("sub"));
    o.AddPolicy("Posts.Edit",p=>p.RequireAuthenticatedUser().RequireClaim("sub").RequireRole("Author","Editor"));
    o.AddPolicy("Posts.Publish",p=>p.RequireAuthenticatedUser().RequireClaim("sub").RequireRole("Editor"));
});
builder.Services.AddShard().AddNodeRenderer().AddPwa(o=>{o.Name="Shard Example";o.StartUrl="/";});
var app=builder.Build();
app.UseExceptionHandler(error=>error.Run(context=>Results.Problem(title:"Terjadi kesalahan server.",statusCode:500).ExecuteAsync(context)));
app.UseAuthentication();app.UseAuthorization();app.MapShard();app.Run();

```

Persistence implementation: [Repository.cs](../samples/Hello/Data/Repository.cs). Auth, CSRF, ownership, overposting and stale-version tests live in tests/app.mjs.
