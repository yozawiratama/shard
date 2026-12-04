<script>
  import {pageContext,actionUrl,invoke} from './context.js';
  let {action,routeArgs,resetOnSuccess=false,enhance=true,children,onresult,...attributes}=$props();
  const context=pageContext();let pending=$state(false);let errors=$state({});
  async function submit(event){
    if(!enhance)return;event.preventDefault();if(pending)return;
    pending=true;errors={};const form=event.currentTarget;
    try{
      const input=Object.fromEntries(new FormData(form,event.submitter));delete input.__RequestVerificationToken;
      for(const field of action.fields||[])if(field.type==='checkbox'){const element=form.elements.namedItem(field.name);input[field.name]=element?.type==='checkbox'?element.checked:element?.value==='true';}
      const result=await invoke(action,input,routeArgs,context);errors=result.errors||{};onresult?.(result);
      if(result.ok&&!result.refreshFailed&&resetOnSuccess)form.reset();
    }catch{errors={_form:'Koneksi gagal. Periksa hasil sebelum mencoba lagi.'};}finally{pending=false;}
  }
</script>
<form {...attributes} method="post" action={actionUrl(action,context,routeArgs)} onsubmit={submit} aria-busy={pending}>
  <input type="hidden" name="__RequestVerificationToken" value={context.get().csrf}/>
  {#if errors._form}<p role="alert">{errors._form}</p>{/if}
  {@render children?.({errors,pending})}
</form>
