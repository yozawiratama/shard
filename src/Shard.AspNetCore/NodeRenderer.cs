using System.Diagnostics;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Shard.AspNetCore;

public sealed record RenderedPage(string Body,string Head);
public sealed class NodeRenderer(IOptions<ShardOptions> options):IHostedService,IDisposable
{
    Process? process;readonly HttpClient client=new();int disposed;
    public async Task StartAsync(CancellationToken ct)
    {
        if(!options.Value.ServerRendering)return;
        var script=Path.Combine(AppContext.BaseDirectory,"shard-assets","server","renderer.mjs");
        if(!File.Exists(script))throw new InvalidOperationException("SSR bundle is missing. Rebuild the application.");
        var start=new ProcessStartInfo(options.Value.NodeExecutable){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
        start.ArgumentList.Add(script);
        start.Environment["SHARD_PARENT_PID"]=Environment.ProcessId.ToString();
        var token=Convert.ToHexString(RandomNumberGenerator.GetBytes(32));start.Environment["SHARD_RENDER_TOKEN"]=token;
        process=Process.Start(start)??throw new InvalidOperationException("Cannot start renderer.");
        process.ErrorDataReceived+=(_,_)=>{};process.BeginErrorReadLine();
        try{
            var line=await process.StandardOutput.ReadLineAsync(ct).AsTask().WaitAsync(options.Value.RenderTimeout,ct);
            if(line is null||!line.StartsWith("SHARD_RENDERER:"))throw new InvalidOperationException("Invalid renderer startup response.");
            var port=int.Parse(line[15..]);client.BaseAddress=new Uri($"http://127.0.0.1:{port}");client.Timeout=options.Value.RenderTimeout;client.DefaultRequestHeaders.Authorization=new("Bearer",token);
            _=Drain(process.StandardOutput);
        }catch{StopRenderer();throw;}
    }
    static async Task Drain(StreamReader reader){while(await reader.ReadLineAsync() is not null){}}
    public async Task<RenderedPage> RenderAsync(string payload,CancellationToken ct)
    {
        if(client.BaseAddress is null)throw new InvalidOperationException("Renderer is not started.");
        using var request=new StringContent(payload,System.Text.Encoding.UTF8,"application/json");
        using var response=await client.PostAsync("/render",request,ct);response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<RenderedPage>(cancellationToken:ct)??throw new InvalidOperationException("Renderer returned no result.");
    }
    void StopRenderer(){var owned=Interlocked.Exchange(ref process,null);if(owned is null)return;try{if(!owned.HasExited)owned.Kill(true);}catch(InvalidOperationException){}finally{owned.Dispose();}}
    public Task StopAsync(CancellationToken ct){StopRenderer();return Task.CompletedTask;}
    public void Dispose(){if(Interlocked.Exchange(ref disposed,1)!=0)return;StopRenderer();client.Dispose();}
}
