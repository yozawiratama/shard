<script>
  import {formContext} from './context.js';
  let {name,label,value,options,type,...attributes}=$props();
  const form=formContext();
  // Label, control type, limits and options come from the action's C# input; props override them.
  const known=$derived(typeof form.action==='string'?undefined:form.action.fields);
  const meta=$derived(known?.find(field=>field.name===name));
  $effect.pre(()=>{if(known&&!meta)throw new Error('Field "'+name+'" is not an input of action "'+form.action.name+'".');});
  const declared=$derived(type??(options?'select':meta?.type==='unsupported'?'text':meta?.type??'text'));
  // rows on a text input asks for a textarea, so the label and shape stay in the markup.
  const kind=$derived(declared==='text'&&attributes.rows!==undefined?'textarea':declared);
  const choices=$derived((options??meta?.options??[]).map(option=>typeof option==='string'?{value:option,label:option}:option));
  const id=$derived(form.id+'-'+name);
  const error=$derived(form.errors[name]);
  const described=$derived(error?id+'-error':undefined);
</script>
{#if kind==='hidden'}<input type="hidden" {name} value={value??''}/>
{:else}
  <label for={id}>{label??meta?.label??name}</label>
  {#if kind==='select'}
    <select {...attributes} {id} {name} required={meta?.required} aria-invalid={!!error} aria-describedby={described}>
      {#each choices as choice(choice.value)}<option value={choice.value} selected={choice.value===value}>{choice.label}</option>{/each}
    </select>
  {:else if kind==='textarea'}
    <textarea {...attributes} {id} {name} required={meta?.required} maxlength={meta?.maxLength??undefined} value={value??''} aria-invalid={!!error} aria-describedby={described}></textarea>
  {:else if kind==='checkbox'}
    <input {...attributes} {id} {name} type="checkbox" value="true" checked={!!value} aria-invalid={!!error} aria-describedby={described}/>
  {:else}
    <input {...attributes} {id} {name} type={kind} required={meta?.required} maxlength={meta?.maxLength??undefined} min={meta?.min??undefined} max={meta?.max??undefined} step={kind==='number'?'any':undefined} value={value??''} aria-invalid={!!error} aria-describedby={described}/>
  {/if}
  {#if error}<p id={id+'-error'} role="alert">{error}</p>{/if}
{/if}
