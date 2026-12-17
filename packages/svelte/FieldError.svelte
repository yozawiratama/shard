<script>
  import {formContext} from './context.js';
  let {name,...attributes}=$props();
  const form=formContext();
</script>
{#if form.errors[name]}<p {...attributes} id={form.id+'-'+name+'-error'} role="alert">{form.errors[name]}</p>{/if}
