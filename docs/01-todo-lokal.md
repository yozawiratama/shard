# Local Todo

This page uses normal Svelte state. Refresh resets the list. The C# block can be empty, and its file name maps to /list.

Source: samples/Hello/apps/List.shard.

```svelte
@{}
<script lang="ts">
  let text = $state('');
  let items = $state<{id:number;text:string;done:boolean}[]>([]);
  let next = 1;
  function add(event: SubmitEvent) { event.preventDefault(); if(text.trim()) { items.push({id:next++,text:text.trim(),done:false}); text=''; } }
</script>
<svelte:head><title>Shard — Todo</title></svelte:head>
<main>
  <a href="/">← Beranda</a><h1>Todo lokal</h1>
  <form onsubmit={add}><label for="text">Tugas baru</label><input id="text" bind:value={text} required /><button>Tambah</button></form>
  <ul>{#each items as item (item.id)}<li><label><input type="checkbox" bind:checked={item.done}/><span class:done={item.done}>{item.text}</span></label><button onclick={() => items=items.filter(t=>t.id!==item.id)}>Hapus</button></li>{:else}<li>Belum ada tugas.</li>{/each}</ul>
</main>
<style>main{max-width:46rem;margin:8vh auto;padding:2rem}form,li{display:flex;gap:1rem;flex-wrap:wrap;align-items:center}button{min-height:44px}.done{text-decoration:line-through}ul{padding:0;list-style:none}li{padding:.5rem 0}</style>

```
