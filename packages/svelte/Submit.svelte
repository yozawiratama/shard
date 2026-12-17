<script>
  import {formContext} from './context.js';
  let {children,disabled=false,...attributes}=$props();
  const form=formContext();
</script>
<button {...attributes} disabled={form.pending||disabled}>{@render children?.()}</button>
