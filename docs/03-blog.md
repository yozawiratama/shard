# Blog with SSR and policies

/blog and /blog/[slug] return real server-rendered HTML, then hydrate Svelte. Unpublished slugs return404. An Author creates/edits owned drafts; Editor can edit and publish. Publish checks body content and version. Duplicate slugs produce a field error. Article body is rendered as text, so author input is not trusted HTML.

AddNodeRenderer() starts a child Node process bound to loopback with a random private bearer. .NET sends serialized page DTOs, never HttpContext, services or credentials. Publish includes both browser and private renderer bundles.

## Public list

```svelte
@{
    using Demo;
    using Shard.AspNetCore;
    using Microsoft.AspNetCore.Mvc;
    using Microsoft.AspNetCore.Authorization;
    public record Link(string Title,string Slug);
    public record Data(List<Link> Posts);
    [AllowAnonymous,Render(RenderMode.Server)]
    public Data Load([FromServices]Repository db)=>new(db.Posts().Select(p=>new Link(p.Title,p.Slug)).ToList());
}
<script lang="ts">import type {PageData} from 'shard:pages/blog';import Nav from '../ui/Nav.svelte';let {posts}:PageData=$props();</script>
<svelte:head><title>Blog — Shard</title><meta name="description" content="Contoh blog server-rendered dengan Shard."/></svelte:head>
<main><Nav/><h1>Blog</h1>{#each posts as post(post.slug)}<article><h2><a href={`/blog/${encodeURIComponent(post.slug)}`}>{post.title}</a></h2></article>{:else}<p>Belum ada artikel terbit.</p>{/each}</main>
<style>main{max-width:50rem;margin:2rem auto;padding:1rem}article{padding:1rem;background:white;border-radius:1rem;margin:1rem 0}</style>

```

## Public article

```svelte
@{
    using Demo;
    using Shard.AspNetCore;
    using Microsoft.AspNetCore.Mvc;
    using Microsoft.AspNetCore.Authorization;
    public record Data(string Title,string Body);
    [AllowAnonymous,Render(RenderMode.Server)]
    public Data Load([FromServices]Repository db)
    {var post=db.Published(Route.RequiredString("slug"))??throw new PageNotFoundException();return new(post.Title,post.Body);}
}
<script lang="ts">import type {PageData} from 'shard:pages/blog/[slug]';import Nav from '../../ui/Nav.svelte';let {title,body}:PageData=$props();</script>
<svelte:head><title>{title} — Shard</title><meta name="description" content={body.slice(0,160)}/></svelte:head>
<main><Nav/><a href="/blog">Semua tulisan</a><article><h1>{title}</h1><p class="body">{body}</p></article></main>
<style>main{max-width:46rem;margin:2rem auto;padding:1rem}.body{white-space:pre-wrap;overflow-wrap:anywhere;line-height:1.8}h1{font-size:clamp(2rem,5vw,3.5rem)}</style>

```

## Draft list

```svelte
@{
    using Demo;
    using Shard.AspNetCore;
    using System.Security.Claims;
    using Microsoft.AspNetCore.Mvc;
    using Microsoft.AspNetCore.Authorization;
    public record Item(int Id,string Title,bool Published,bool CanEdit);
    public record Data(string Name,List<Item> Posts);
    [Authorize(Policy="Posts.Edit")]
    public Data Load([FromServices]Repository db)
    {var editor=User.IsInRole("Editor");return new(User.Identity!.Name!,db.Posts(User.FindFirstValue("sub")!,editor).Select(p=>new Item(p.Id,p.Title,p.Published,editor||!p.Published)).ToList());}
    [Action,Authorize(Policy="Posts.Edit")]
    public ShardResult Create([FromServices]Repository db)=>ShardResult.Redirect("/admin/posts/"+db.Create(User.FindFirstValue("sub")!));
}
<script lang="ts">import {Form} from '@shard/svelte';import {create} from 'shard:pages/admin/posts';import type {PageData} from 'shard:pages/admin/posts';import Nav from '../../ui/Nav.svelte';let {name,posts}:PageData=$props();</script>
<svelte:head><title>Tulisan — Shard</title></svelte:head>
<main><Nav {name}/><h1>Tulisan</h1><Form action={create}>{#snippet children({pending})}<button disabled={pending}>Buat draft</button>{/snippet}</Form>
<ul>{#each posts as post(post.id)}<li>{#if post.canEdit}<a href={`/admin/posts/${post.id}`}>{post.title}</a>{:else}<span>{post.title}</span>{/if}<span>{post.published?'Terbit':'Draft'}</span></li>{:else}<li>Belum ada tulisan.</li>{/each}</ul></main>
<style>main{max-width:50rem;margin:2rem auto;padding:1rem}ul{list-style:none;padding:0}li{display:flex;gap:1rem;align-items:center;border-bottom:1px solid #ddd;padding:.5rem 0}</style>

```

## Editor

```svelte
@{
    using Demo;
    using Shard.AspNetCore;
    using System.ComponentModel.DataAnnotations;
    using System.Security.Claims;
    using Microsoft.AspNetCore.Mvc;
    using Microsoft.AspNetCore.Authorization;
    public record Data(string Name,string Title,string Slug,string Body,bool Published,int Version,bool CanPublish);
    public record SaveInput([property:Required,StringLength(200)]string Title,[property:Required,StringLength(120),RegularExpression("^[a-z0-9]+(?:-[a-z0-9]+)*$")]string Slug,[property:Required,StringLength(50000)]string Body,[property:Range(1,int.MaxValue)]int Version);
    public record PublishInput([property:Range(1,int.MaxValue)]int Version);
    [Authorize(Policy="Posts.Edit")]
    public async Task<Data> Load([FromServices]Repository db,[FromServices]IAuthorizationService authorization)
    {var post=db.Editable(Route.RequiredInt("id"),User.FindFirstValue("sub")!,User.IsInRole("Editor"))??throw new PageNotFoundException();return new(User.Identity!.Name!,post.Title,post.Slug,post.Body,post.Published,post.Version,(await authorization.AuthorizeAsync(User,null,"Posts.Publish")).Succeeded);}
    [Action,Authorize(Policy="Posts.Edit")]
    public ShardResult Save(SaveInput input,[FromServices]Repository db)=>Outcome(db.Save(Route.RequiredInt("id"),User.FindFirstValue("sub")!,User.IsInRole("Editor"),input.Version,input.Title.Trim(),input.Slug,input.Body));
    [Action,Authorize(Policy="Posts.Publish")]
    public ShardResult Publish(PublishInput input,[FromServices]Repository db)=>Outcome(db.Publish(Route.RequiredInt("id"),input.Version));
    private ShardResult Outcome(string value)=>value switch{"ok"=>ShardResult.Refresh(),"missing"=>ShardResult.NotFound(),"slug"=>ShardResult.Invalid("slug","Slug sudah digunakan."),"empty"=>ShardResult.Invalid("_form","Simpan isi tulisan sebelum menerbitkan."),_=>ShardResult.Conflict("Tulisan berubah. Muat ulang dahulu.")};
}
<script lang="ts">
 import {Form} from '@shard/svelte';import {save,publish} from 'shard:pages/admin/posts/[id]';import type {PageData} from 'shard:pages/admin/posts/[id]';import Nav from '../../../ui/Nav.svelte';
 let {name,title,slug,body,published,version,canPublish}:PageData=$props();
</script>
<svelte:head><title>Edit tulisan — Shard</title></svelte:head>
<main><Nav {name}/><a href="/admin/posts">Daftar tulisan</a><h1>Edit tulisan</h1><p>{published?'Sudah terbit':'Draft'}</p>
<Form action={save}>{#snippet children({pending,errors})}
<input type="hidden" name="version" value={version}/><label for="title">Judul</label><input id="title" name="title" value={title} required maxlength="200"/>{#if errors.title}<p role="alert">{errors.title}</p>{/if}
<label for="slug">Slug</label><input id="slug" name="slug" value={slug} required maxlength="120"/>{#if errors.slug}<p role="alert">{errors.slug}</p>{/if}
<label for="body">Isi tulisan</label><textarea id="body" name="body" value={body} rows="14" required maxlength="50000"></textarea>{#if errors.body}<p role="alert">{errors.body}</p>{/if}
<button disabled={pending}>Simpan</button>{/snippet}</Form>
{#if canPublish&&!published}<p>Simpan dahulu; publish menggunakan versi tersimpan.</p><Form action={publish}>{#snippet children({pending})}<input type="hidden" name="version" value={version}/><button disabled={pending}>Terbitkan versi tersimpan</button>{/snippet}</Form>{/if}</main>
<style>main{max-width:50rem;margin:2rem auto;padding:1rem}label,input:not([type=hidden]),textarea{display:block}input:not([type=hidden]),textarea{box-sizing:border-box;width:100%;padding:.6rem;margin:.4rem 0 1rem}button{padding:.7rem 1rem}</style>

```

See tests/app.mjs for persistence, author/editor isolation, draft privacy, concurrency, SSR, hydration and XSS evidence. No rich-text sanitization is provided: choosing {@html} makes sanitization the application author's responsibility.
