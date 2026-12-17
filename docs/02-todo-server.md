# Persisted Todo

The runnable /todo sample uses SQLite through a DI service. Load queries the current account only. Add/SetDone/Remove enforce authorization separately, validate input and check row versions. The repository returns404 for another account's row and409 for stale versions. Queries cap loaded rows at100. SQL is parameterized.

The browser imports generated descriptors instead of writing fetch URLs or DTO interfaces. Form retains input and shows validation errors; it disables repeated submission while pending. Network failures never retry mutations automatically.

## Page

```svelte
@page requires SignedIn
@use Demo
@inject Repository db

@load => new Data(db.Todos(Owner))

@action add(text: string(..200)) {
    db.AddTodo(Owner, text.Trim());
}

@action setDone(id: int(1..), version: int(1..), done: bool) => Outcome(db.SetTodo(Owner, id, version, done))

@action remove(id: int(1..), version: int(1..)) => Outcome(db.SetTodo(Owner, id, version, null))

@{
    public record Data(List<Todo> Items);

    string Owner => User.FindFirstValue("sub")!;

    ShardResult Outcome(string result) => result switch
    {
        "ok" => Refresh(),
        "missing" => NotFound(),
        _ => Conflict("Tugas sudah berubah. Muat ulang dahulu.")
    };
}
<script lang="ts">
  import {Form,Field,Submit} from '@shard/svelte';
  import {add,setDone,remove,type PageData} from 'shard:page';
  import {useLayout} from 'shard:layout';

  let {items}:PageData=$props();
  const layout=useLayout();
</script>
<svelte:head><title>Todo tersimpan — Shard</title></svelte:head>
<h1>Todo tersimpan</h1><p>Data ini hanya milik {layout.name}.</p>
<Form action={add} resetOnSuccess class="row"><Field name="text" label="Tugas baru"/><Submit>Tambah</Submit></Form>
<ul>{#each items as todo(todo.id)}<li><span class:done={todo.done}>{todo.text}</span>
<Form action={setDone} values={{id:todo.id,version:todo.version,done:!todo.done}} class="row"><Submit>{todo.done?'Buka lagi':'Selesai'}</Submit></Form>
<Form action={remove} values={{id:todo.id,version:todo.version}} class="row"><Submit aria-label={`Hapus ${todo.text}`}>Hapus</Submit></Form></li>{:else}<li>Belum ada tugas.</li>{/each}</ul>
<style>li{display:flex;gap:.75rem;flex-wrap:wrap;align-items:center;padding:1rem 0;border-bottom:1px solid #ddd}ul{padding:0;list-style:none}.done{text-decoration:line-through}</style>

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
