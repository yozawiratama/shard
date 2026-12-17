# Resource components

The filename is retained for old links; this is the current0.4 preview component guide.

SchemaForm reads generated scalar metadata (Required, StringLength/MaxLength, Range, Display and selected DataType annotations). A field snippet can replace controls; hidden props carry id/version, which the server still validates. Unsupported automatic controls disable submission until customized.

Table sorts, searches and pages the rows already loaded; it does not query the server or promise a total across unloaded rows. Pass bounded data from Load. Cell snippets customize rendering/actions, and CSS custom properties --shard-accent, --shard-on-accent, --shard-border, --shard-muted and --shard-error customize colors.

ResourcePage composes a heading, optional create form and Table. Toolbar, field, cell and children snippets provide escape hatches. canCreate is presentation only; every action must retain server authorization.

## Runnable example

```svelte
@page requires SignedIn
@use Demo
@inject Repository db

@load => new Data(db.Todos(Owner))

@action create([Display(Name = "Tugas")] text: string(..160)) {
    db.AddTodo(Owner, text.Trim());
}

@action remove(id: int(1..), version: int(1..)) => db.SetTodo(Owner, id, version, null) switch
{
    "ok" => Refresh(),
    "missing" => NotFound(),
    _ => Conflict("Data berubah. Muat ulang halaman.")
}

@{
    public record Data(List<Todo> Rows);

    string Owner => User.FindFirstValue("sub")!;
}
<script lang="ts">
  import { ResourcePage, SchemaForm } from '@shard/svelte';
  import { create, remove, type PageData } from 'shard:page';
  let { rows }: PageData = $props();
  const columns = [{key:'text',label:'Tugas'},{key:'done',label:'Status'},{key:'actions',label:'Aksi',sortable:false}];
</script>

<ResourcePage title="Resource Todo" description="Satu query dan action C#, form serta tabel dari Shard." {rows} {columns} {create} createLabel="Tambah tugas">
  {#snippet cell({row,column,value})}{#if column.key==='actions'}<SchemaForm action={remove} hidden={{id:row.id,version:row.version}} submitLabel="Hapus"/>{:else}{column.key==='done'?(value?'Selesai':'Aktif'):String(value)}{/if}{/snippet}
</ResourcePage>

```
