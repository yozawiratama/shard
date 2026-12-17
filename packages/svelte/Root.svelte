<script>
  import {onMount,setContext,untrack} from 'svelte';
  import {CONTEXT} from './context.js';
  let {initial,components,layout:Layout}=$props();
  let payload=$state(untrack(()=>initial));let Component=$derived(components[payload.key]);
  let error=$state('');let navigation=0;let controller;
  async function navigate(url,push=false){
    const destination=new URL(url,location.href);if(destination.origin!==location.origin){location.assign(destination);return;}
    const ticket=++navigation;controller?.abort();controller=new AbortController();
    try{
      const response=await fetch(destination,{headers:{'X-Shard':'1','X-Shard-Build':payload.buildId},signal:controller.signal});
      if(response.status===409){location.assign(destination);return;}
      if(!response.ok||!response.headers.get('content-type')?.includes('application/json'))throw new Error('Halaman gagal dimuat ('+response.status+').');
      const next=await response.json();if(ticket!==navigation)return;
      if(!components[next.key]){location.assign(destination);return;}
      payload=next;error='';if(push)history.pushState({},'',destination);
    }catch(e){if(e.name!=='AbortError'){error=e.message||'Koneksi gagal.';throw e;}}
  }
  setContext(CONTEXT,{get:()=>payload,navigate,refresh:()=>navigate(payload.url,false)});
  onMount(()=>{
    if(payload.static)return;
    function click(event){const anchor=event.target.closest?.('a');if(!anchor||event.defaultPrevented||event.button!==0||event.metaKey||event.ctrlKey||event.shiftKey||event.altKey||anchor.target||anchor.hasAttribute('download'))return;const url=new URL(anchor.href);if(url.origin!==location.origin||url.pathname.startsWith('/_bff/')||url.hash||!['http:','https:'].includes(url.protocol)||anchor.dataset.shardReload!==undefined)return;event.preventDefault();void navigate(url.href,true).catch(()=>{});}
    function pop(){void navigate(location.href).catch(()=>{});}
    document.addEventListener('click',click);window.addEventListener('popstate',pop);
    if(payload.pwa&&'serviceWorker'in navigator)navigator.serviceWorker.register('/shard-sw.js').then(registration=>{if(registration.waiting)window.dispatchEvent(new Event('shard:update-available'));registration.addEventListener('updatefound',()=>registration.installing?.addEventListener('statechange',()=>{if(registration.waiting)window.dispatchEvent(new Event('shard:update-available'));}));}).catch(()=>{});
    return()=>{controller?.abort();document.removeEventListener('click',click);window.removeEventListener('popstate',pop);};
  });
</script>
{#if error}<p role="alert">{error}</p>{/if}
{#snippet page()}{#key payload.key+':'+payload.url.split('?')[0]}<Component {...payload.data}/>{/key}{/snippet}
{#if Layout}<Layout {...(payload.layout||{})} children={page}/>{:else}{@render page()}{/if}
<style>:global(a){display:inline-flex;align-items:center;min-height:44px}:global(button){min-width:44px;min-height:44px}</style>
