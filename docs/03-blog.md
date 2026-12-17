# Blog with SSR and policies

/blog and /blog/[slug] return real server-rendered HTML, then hydrate Svelte. Unpublished slugs return404. An Author creates/edits owned drafts; Editor can edit and publish. Publish checks body content and version. Duplicate slugs produce a field error. Article body is rendered as text, so author input is not trusted HTML.

AddNodeRenderer() starts a child Node process bound to loopback with a random private bearer. .NET sends serialized page DTOs, never HttpContext, services or credentials. Publish includes both browser and private renderer bundles.

## Public list

```svelte
@use Demo
@inject Repository db

@load anyone render server => new Data(db.Posts().Select(p => new Link(p.Title, p.Slug)).ToList())

@{
    public record Link(string Title, string Slug);
    public record Data(List<Link> Posts);
}
<script lang="ts">
  import type { PageData } from 'shard:page';
  let { posts }: PageData = $props();
</script>

<svelte:head><title>Blog — Shard</title><meta name="description" content="Contoh blog server-rendered dengan Shard."/></svelte:head>
<h1>Blog</h1>
{#each posts as post (post.slug)}
  <article><h2><a href={`/blog/${encodeURIComponent(post.slug)}`}>{post.title}</a></h2></article>
{:else}
  <p>Belum ada artikel terbit.</p>
{/each}
<style>article { padding: 1rem; background: white; border-radius: 1rem; margin: 1rem 0; }</style>

```

## Public article

```svelte
@use Demo
@inject Repository db

@load anyone render server {
    var post = db.Published(Route.RequiredString("slug")) ?? throw new PageNotFoundException();
    return new Data(post.Title, post.Body);
}

@{
    public record Data(string Title, string Body);
}
<script lang="ts">
  import type { PageData } from 'shard:page';
  let { title, body }: PageData = $props();
</script>

<svelte:head><title>{title} — Shard</title><meta name="description" content={body.slice(0,160)}/></svelte:head>
<a href="/blog">Semua tulisan</a>
<article><h1>{title}</h1><p class="body">{body}</p></article>
<style>.body { white-space: pre-wrap; overflow-wrap: anywhere; line-height: 1.8; } h1 { font-size: clamp(2rem,5vw,3.5rem); }</style>

```

## Draft list

```svelte
@page requires Posts.Edit
@use Demo
@inject Repository db

@load {
    var editor = User.IsInRole("Editor");
    return new Data(db.Posts(Owner, editor).Select(p => new Item(p.Id, p.Title, p.Published, editor || !p.Published)).ToList());
}

@action create() => Redirect("/admin/posts/" + db.Create(Owner))

@{
    public record Item(int Id, string Title, bool Published, bool CanEdit);
    public record Data(List<Item> Posts);

    string Owner => User.FindFirstValue("sub")!;
}
<script lang="ts">
  import { Form, Submit } from '@shard/svelte';
  import { create, type PageData } from 'shard:page';
  let { posts }: PageData = $props();
</script>

<svelte:head><title>Tulisan — Shard</title></svelte:head>
<h1>Tulisan</h1>
<Form action={create}><Submit>Buat draft</Submit></Form>
<ul>
  {#each posts as post (post.id)}
    <li>{#if post.canEdit}<a href={`/admin/posts/${post.id}`}>{post.title}</a>{:else}<span>{post.title}</span>{/if}<span>{post.published ? 'Terbit' : 'Draft'}</span></li>
  {:else}
    <li>Belum ada tulisan.</li>
  {/each}
</ul>
<style>ul { list-style: none; padding: 0; } li { display: flex; gap: 1rem; align-items: center; border-bottom: 1px solid #ddd; padding: .5rem 0; }</style>

```

## Editor

```svelte
@page requires Posts.Edit
@use Demo
@inject Repository db
@inject IAuthorizationService authorization

@load {
    var post = db.Editable(Id, Owner, User.IsInRole("Editor")) ?? throw new PageNotFoundException();
    var canPublish = (await authorization.AuthorizeAsync(User, null, "Posts.Publish")).Succeeded;
    return new Data(post.Title, post.Slug, post.Body, post.Published, post.Version, canPublish);
}

@action save(
    title: string(..200),
    slug: string(..120) matches /^[a-z0-9]+(?:-[a-z0-9]+)*$/,
    body: string(..50000),
    version: int(1..)
) => Outcome(db.Save(Id, Owner, User.IsInRole("Editor"), version, title.Trim(), slug, body))

@action publish(version: int(1..)) requires Posts.Publish => Outcome(db.Publish(Id, version))

@{
    public record Data(string Title, string Slug, string Body, bool Published, int Version, bool CanPublish);

    int Id => Route.RequiredInt("id");
    string Owner => User.FindFirstValue("sub")!;

    ShardResult Outcome(string value) => value switch
    {
        "ok" => Refresh(),
        "missing" => NotFound(),
        "slug" => Invalid("slug", "Slug sudah digunakan."),
        "empty" => Invalid("_form", "Simpan isi tulisan sebelum menerbitkan."),
        _ => Conflict("Tulisan berubah. Muat ulang dahulu.")
    };
}
<script lang="ts">
  import { Form, Field, Submit } from '@shard/svelte';
  import { save, publish, type PageData } from 'shard:page';
  let { title, slug, body, published, version, canPublish }: PageData = $props();
</script>

<svelte:head><title>Edit tulisan — Shard</title></svelte:head>
<a href="/admin/posts">Daftar tulisan</a>
<h1>Edit tulisan</h1>
<p>{published ? 'Sudah terbit' : 'Draft'}</p>

<Form action={save} class="stack">
  <input type="hidden" name="version" value={version} />
  <Field name="title" label="Judul" value={title} />
  <Field name="slug" value={slug} />
  <Field name="body" label="Isi tulisan" value={body} rows="14" />
  <Submit>Simpan</Submit>
</Form>

{#if canPublish && !published}
  <p>Simpan dahulu; publish menggunakan versi tersimpan.</p>
  <Form action={publish}>
    <input type="hidden" name="version" value={version} />
    <Submit>Terbitkan versi tersimpan</Submit>
  </Form>
{/if}

```

See tests/app.mjs for persistence, author/editor isolation, draft privacy, concurrency, SSR, hydration and XSS evidence. No rich-text sanitization is provided: choosing {@html} makes sanitization the application author's responsibility.
