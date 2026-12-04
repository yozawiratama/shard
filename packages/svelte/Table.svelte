<script>
  let {rows,columns,rowKey='id',pageSize=10,searchable=true,empty='Belum ada data.',cell,caption='Data'}=$props();
  let query=$state(''),sort=$state(''),direction=$state(1),page=$state(0);
  const size=$derived(Math.max(1,Math.min(100,Math.trunc(pageSize)||10)));
  const filtered=$derived.by(()=>{
    const needle=query.toLocaleLowerCase();let result=rows.filter(row=>!needle||columns.some(c=>String(row[c.key]??'').toLocaleLowerCase().includes(needle)));
    if(sort)result=result.toSorted((a,b)=>{const x=a[sort],y=b[sort];return direction*(typeof x==='number'&&typeof y==='number'?x-y:String(x??'').localeCompare(String(y??''),undefined,{numeric:true}));});return result;
  });
  const pages=$derived(Math.max(1,Math.ceil(filtered.length/size)));
  const current=$derived(Math.min(page,pages-1));
  const visible=$derived(filtered.slice(current*size,(current+1)*size));
  function order(column){if(column.sortable===false)return;direction=sort===column.key?-direction:1;sort=column.key;page=0;}
</script>
{#if searchable}<label class="shard-search">Cari data <input type="search" bind:value={query} oninput={()=>page=0}/></label>{/if}
<!-- svelte-ignore a11y_no_noninteractive_tabindex (keyboard access to horizontal scrolling) -->
<div class="shard-scroll" tabindex="0" role="region" aria-label={caption}>
  <table><caption>{caption}</caption><thead><tr>{#each columns as column}<th aria-sort={sort===column.key?(direction===1?'ascending':'descending'):'none'}>{#if column.sortable!==false}<button onclick={()=>order(column)}>{column.label}{sort===column.key?(direction===1?' ↑':' ↓'):''}</button>{:else}{column.label}{/if}</th>{/each}</tr></thead>
    <tbody>{#each visible as row(row[rowKey])}<tr>{#each columns as column}<td>{#if cell}{@render cell({row,column,value:row[column.key]})}{:else}{String(row[column.key]??'')}{/if}</td>{/each}</tr>{:else}<tr><td colspan={columns.length}>{empty}</td></tr>{/each}</tbody>
  </table>
</div>
<nav class="shard-pagination" aria-label="Halaman tabel"><button disabled={current===0} onclick={()=>page=current-1}>Sebelumnya</button><span aria-live="polite">{current+1} / {pages} · {filtered.length} baris</span><button disabled={current>=pages-1} onclick={()=>page=current+1}>Berikutnya</button></nav>
<style>
  .shard-search{display:grid;gap:.4rem;max-width:24rem;margin-block:1rem}input,button{font:inherit;min-height:44px;padding:.6rem;border:1px solid var(--shard-border,#b8c8c0);border-radius:.4rem;background:transparent;color:inherit;box-sizing:border-box;max-width:100%}.shard-scroll{overflow:auto;max-width:100%}table{border-collapse:collapse;width:100%;text-align:left}caption{text-align:left;font-size:.9rem;color:var(--shard-muted,#53655b);padding:.5rem 0}th,td{padding:.6rem;border-bottom:1px solid var(--shard-border,#d7dfd8);overflow-wrap:anywhere}th button{font-weight:600;border:0;text-align:left}.shard-pagination{display:flex;flex-wrap:wrap;gap:.5rem;align-items:center;margin-block:1rem}button{cursor:pointer}button:disabled{opacity:.5;cursor:default}
</style>
