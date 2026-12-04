using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Shard.AspNetCore;
public enum PwaCachePolicy { AssetsOnly }
public sealed class PwaOptions
{public string Name{get;set;}="Shard App";public string StartUrl{get;set;}="/";public string ThemeColor{get;set;}="#365f52";public string? Icon{get;set;}="/_shard/icon.svg";public PwaCachePolicy CachePolicy{get;set;}=PwaCachePolicy.AssetsOnly;}
internal static class PwaEndpoints
{
    internal static void MapShardPwa(this WebApplication app,string buildId)
    {
        var options=app.Services.GetRequiredService<IOptions<ShardOptions>>().Value.Pwa;if(options is null)return;
        if(!ShardResult.LocalUrl(options.StartUrl))throw new ArgumentException("PWA StartUrl must be local.");
        app.MapGet("/manifest.webmanifest",()=>Results.Json(new{name=options.Name,short_name=options.Name,start_url=options.StartUrl,display="standalone",theme_color=options.ThemeColor,background_color="#f4f3ef",icons=options.Icon is null?Array.Empty<object>():new object[]{new{src=options.Icon,sizes=options.Icon.EndsWith(".svg")?"any":"512x512",type=options.Icon.EndsWith(".svg")?"image/svg+xml":"image/png",purpose="any maskable"}}},contentType:"application/manifest+json")).AllowAnonymous();
        app.MapGet("/shard-offline.html",()=>Results.Content("<!doctype html><meta charset=utf-8><title>Offline</title><h1>Koneksi diperlukan</h1><p>Data akun tidak disimpan offline.</p>","text/html")).AllowAnonymous();
        app.MapGet("/shard-sw.js",(HttpContext context)=>{
            context.Response.Headers.CacheControl="no-cache";context.Response.Headers["Service-Worker-Allowed"]="/";
            var name=JsonSerializer.Serialize("shard-"+buildId);
            return Results.Text("const CACHE="+name+";self.addEventListener('install',e=>e.waitUntil(caches.open(CACHE).then(c=>c.addAll(['/_shard/app.js','/_shard/style.css','/shard-offline.html']))));self.addEventListener('activate',e=>e.waitUntil(caches.keys().then(keys=>Promise.all(keys.filter(k=>k.startsWith('shard-')&&k!==CACHE).map(k=>caches.delete(k))))));self.addEventListener('fetch',e=>{const u=new URL(e.request.url);if(e.request.method!=='GET'||u.origin!==location.origin)return;if(u.pathname.startsWith('/_shard/'))e.respondWith(caches.open(CACHE).then(async c=>{const old=await c.match(e.request);if(old)return old;const r=await fetch(e.request);if(r.ok)c.put(e.request,r.clone());return r;}));else if(e.request.mode==='navigate')e.respondWith(fetch(e.request).catch(()=>caches.match('/shard-offline.html')));});self.addEventListener('message',e=>{if(e.data==='activate-update')self.skipWaiting();});","text/javascript");
        }).AllowAnonymous();
    }
}
