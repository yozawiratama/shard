# Resource components

The filename is retained for old links; this is the current0.3 preview component guide.

SchemaForm reads generated scalar metadata (Required, StringLength/MaxLength, Range, Display and selected DataType annotations). A field snippet can replace controls; hidden props carry id/version, which the server still validates. Unsupported automatic controls disable submission until customized.

Table sorts, searches and pages the rows already loaded; it does not query the server or promise a total across unloaded rows. Pass bounded data from Load. Cell snippets customize rendering/actions, and CSS custom properties --shard-accent, --shard-on-accent, --shard-border, --shard-muted and --shard-error customize colors.

ResourcePage composes a heading, optional create form and Table. Toolbar, field, cell and children snippets provide escape hatches. canCreate is presentation only; every action must retain server authorization.

## Runnable example

```svelte
@{
    using Demo;
    using Shard.AspNetCore;
    using System.Security.Claims;
    using System.ComponentModel.DataAnnotations;
    using Microsoft.AspNetCore.Authorization;
    using Microsoft.AspNetCore.Mvc;
    public record Data(List<Todo> Rows);
    public record Input([property:Required,StringLength(160),Display(Name="Tugas")]string Text);
    public record DeleteInput([property:Range(1,int.MaxValue)]int Id,[property:Range(1,int.MaxValue)]int Version);
    [Authorize(Policy="SignedIn")]
    public Data Load([FromServices]Repository db)=>new(db.Todos(User.FindFirstValue("sub")!));
    [Action,Authorize(Policy="SignedIn")]
    public ShardResult Create(Input input,[FromServices]Repository db)
    {db.AddTodo(User.FindFirstValue("sub")!,input.Text.Trim());return ShardResult.Refresh();}
    [Action,Authorize(Policy="SignedIn")]
    public ShardResult Remove(DeleteInput input,[FromServices]Repository db)=>db.SetTodo(User.FindFirstValue("sub")!,input.Id,input.Version,null) switch
    {"ok"=>ShardResult.Refresh(),"missing"=>ShardResult.NotFound(),_=>ShardResult.Conflict("Data berubah. Muat ulang halaman.")};
}
<script lang="ts">
  import {ResourcePage,SchemaForm} from '@shard/svelte';
  import {create,remove,type PageData} from 'shard:pages/resources/todos';
  import Nav from '../../ui/Nav.svelte';
  let {rows}:PageData=$props();
  const columns=[{key:'text',label:'Tugas'},{key:'done',label:'Status'},{key:'actions',label:'Aksi',sortable:false}];
</script>
<main><Nav/><ResourcePage title="Resource Todo" description="Satu query dan action C#, form serta tabel dari Shard." {rows} {columns} {create} createLabel="Tambah tugas">
  {#snippet cell({row,column,value})}{#if column.key==='actions'}<SchemaForm action={remove} hidden={{id:row.id,version:row.version}} submitLabel="Hapus"/>{:else}{column.key==='done'?(value?'Selesai':'Aktif'):String(value)}{/if}{/snippet}
</ResourcePage></main>
<style>main{max-width:58rem;margin:2rem auto;padding:1rem}</style>

```
