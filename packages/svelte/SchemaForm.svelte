<script>
  import Form from './Form.svelte';
  let {action,values={},hidden={},routeArgs,submitLabel='Simpan',resetOnSuccess=false,field,onresult,...attributes}=$props();
  const id=$props.id();
</script>
<Form {...attributes} {action} {routeArgs} {resetOnSuccess} {onresult}>
  {#snippet children({errors,pending})}
    {#each Object.entries(hidden) as [name,value]}<input type="hidden" {name} value={String(value)}/>{/each}
    {#each action.fields.filter(f=>!(f.name in hidden)) as item(item.name)}
      {@const inputId=id+'-'+item.name}
      <div class="shard-field">
        {#if field}{@render field({field:item,value:values[item.name],error:errors[item.name],id:inputId,pending})}
        {:else}
          <label for={inputId}>{item.label}</label>
          {#if item.type==='unsupported'}<p role="alert">Field “{item.name}” membutuhkan snippet field khusus.</p>
          {:else if item.type==='textarea'}<textarea id={inputId} name={item.name} required={item.required} maxlength={item.maxLength??undefined} value={values[item.name]??''} aria-invalid={!!errors[item.name]} aria-describedby={errors[item.name]?inputId+'-error':undefined}></textarea>
          {:else}<input id={inputId} name={item.name} type={item.type} required={item.type==='checkbox'?false:item.required} maxlength={item.maxLength??undefined} min={item.min??undefined} max={item.max??undefined} step={item.type==='number'?'any':undefined} checked={item.type==='checkbox'?!!values[item.name]:undefined} value={item.type==='checkbox'?'true':values[item.name]??''} aria-invalid={!!errors[item.name]} aria-describedby={errors[item.name]?inputId+'-error':undefined}/>{/if}
        {/if}
        {#if errors[item.name]}<p id={inputId+'-error'} class="shard-error" role="alert">{errors[item.name]}</p>{/if}
      </div>
    {/each}
    <button disabled={pending||(!field&&action.fields.some(f=>f.type==='unsupported'&&!(f.name in hidden)))}>{pending?'Menyimpan…':submitLabel}</button>
  {/snippet}
</Form>
<style>
  .shard-field{display:grid;gap:.4rem;margin-block:1rem}label{font-weight:600}input,textarea,button{font:inherit;box-sizing:border-box;min-height:44px;border:1px solid var(--shard-border,#b8c8c0);border-radius:.45rem;padding:.65rem;max-width:100%}textarea{min-height:8rem;resize:vertical}input[type=checkbox]{width:44px}button{cursor:pointer;background:var(--shard-accent,#365f52);color:var(--shard-on-accent,#fff);padding-inline:1.25rem}button:disabled{opacity:.6;cursor:wait}.shard-error{color:var(--shard-error,#a42727);margin:0}[aria-invalid=true]{border-color:var(--shard-error,#a42727)}
</style>
