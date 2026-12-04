<script>
  import Table from './Table.svelte';import SchemaForm from './SchemaForm.svelte';
  let {title,description,rows,columns,create,canCreate=true,createLabel='Tambah',cell,field,toolbar,children,pageSize=10,rowKey='id'}=$props();
</script>
<section class="shard-resource"><header><h1>{title}</h1>{#if description}<p>{description}</p>{/if}{@render toolbar?.()}</header>
  {#if create&&canCreate}<details><summary>{createLabel}</summary><SchemaForm action={create} submitLabel={createLabel} resetOnSuccess {field}/></details>{/if}
  <Table {rows} {columns} {cell} {pageSize} {rowKey} caption={title}/>{@render children?.()}
</section>
<style>.shard-resource{min-width:0;max-width:100%}header p{color:var(--shard-muted,#53655b)}details{border:1px solid var(--shard-border,#d7dfd8);border-radius:.6rem;padding:.5rem 1rem;margin-block:1rem}summary{cursor:pointer;min-height:44px;display:list-item;align-content:center}</style>
