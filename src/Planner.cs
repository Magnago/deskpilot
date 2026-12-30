using System.Diagnostics;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
namespace DeskPilot;

internal enum Provider { Subscription, Api, Offline, Terra, TerraLow, TerraFast }

internal static class ModelSettings
{
    internal const string HaikuEffort="medium";
    internal static bool IsTerra(this Provider mode)=>mode is Provider.Terra or Provider.TerraLow or Provider.TerraFast;
    internal static string Effort(this Provider mode)=>mode switch{
        Provider.TerraLow=>"low",Provider.Terra or Provider.TerraFast=>"medium",
        Provider.Subscription or Provider.Api=>HaikuEffort,
        _=>throw new InvalidOperationException("No model selected.")
    };
    internal static string Label(this Provider mode)=>mode switch{
        Provider.Terra or Provider.TerraLow or Provider.TerraFast=>"GPT-6.1 Terra / Codex",
        Provider.Subscription=>"Haiku 5.5 / Claude Code",
        Provider.Api=>"Haiku 5.5 / API",
        _=>"Offline"
    };
}

internal sealed class VisualModel(Provider provider, HttpClient? testClient=null) : IDisposable
{
    const string Model="claude-haiku-5-5";
    static readonly HttpClient Http=new(new HttpClientHandler { AllowAutoRedirect=false });
    ReadingProcess? reading;
    TerraProcess? terra;
    internal string? Tier=>terra?.Tier;
    string? sessionGuide;
    public UsageMeter Meter{get;}=new();
    internal void PrepareSession(string guide,CancellationToken stop)=>PrepareSession(guide,stop,false);
    void PrepareSession(string guide,CancellationToken stop,bool draft){
        stop.ThrowIfCancellationRequested();
        if(sessionGuide!=null&&sessionGuide!=guide)throw new InvalidOperationException("Use a separate session for this task.");
        sessionGuide=guide;
        if(provider.IsTerra()&&terra==null){
            // Also cover cold submissions and restarts. Only initialize the
            // isolated thread while the controller checks the current view.
            terra=new TerraProcess(stop,Meter,provider);
            terra.Prepare(guide,stop,draft);
        }
        if(provider==Provider.Subscription&&reading==null){
            reading=new ReadingProcess(ClaudeStart(guide),stop,Meter);
            Meter.NewProcess();
        }
    }
    internal void Warm(string guide,CancellationToken life){
        if(!provider.IsTerra())return;
        PrepareSession(guide,life,true);
    }
    internal bool Failed=>terra?.Failed==true;
    internal bool Restart(CancellationToken life){
        if(!provider.IsTerra()||sessionGuide==null)return false;
        terra?.Dispose();terra=null;
        PrepareSession(sessionGuide,life);
        return true;
    }
    public void Dispose(){terra?.Dispose();terra=null;reading?.Dispose();reading=null;}
    public Task<string> Ask(string system,string request,byte[]? jpeg,CancellationToken stop)=>
        AskImages(system,request,jpeg==null?[]:[jpeg],stop);
    public Task<string> AskImages(string system,string request,byte[][] images,CancellationToken stop,PlanStream? stream=null)=>
        AskCore(system,request,images,stop,stream,false);
    internal Task<string> AskIsolated(string system,string request,byte[][] images,CancellationToken stop){
        if(terra==null||images.Length!=1||terra.Failed)throw new InvalidOperationException("Missing isolated review context.");
        return AskCore(system,request,images,stop,null,true);
    }
    async Task<string> AskCore(string system,string request,byte[][] images,CancellationToken stop,PlanStream? stream,bool isolated)
    {
        if(images.Length>15||images.Sum(x=>(long)x.Length)>18_000_000||images.Any(x=>x.Length==0))
            throw new ArgumentException("Visual packet too large or invalid.");
        stop.ThrowIfCancellationRequested();
        if(provider==Provider.Offline) throw new InvalidOperationException("Select Haiku for visual help.");
        var content=new List<object>();
        if(!provider.IsTerra())foreach(var jpeg in images) content.Add(new {type="image",source=new {type="base64",media_type="image/jpeg",data=Convert.ToBase64String(jpeg)}});
        content.Add(new {type="text",text=request});
        var message=new {role="user",content};
        string result;
        var started=Stopwatch.GetTimestamp();
        try{
            if(provider.IsTerra()){
                if(terra!=null&&system!=sessionGuide)throw new InvalidOperationException("Terra session mismatch.");
                using var once=isolated||terra==null?new TerraProcess(stop,Meter,provider):null;
                result=await (once??terra!).Exchange(system,request,images,stop,stream);

            }else result=await Exchange(system,message,stop);
        }finally{Meter.Timed(Stopwatch.GetElapsedTime(started));}
        stop.ThrowIfCancellationRequested();
        result=result.Trim();
        string fence=new((char)96,3);
        if(result.StartsWith(fence)&&result.EndsWith(fence)&&result.Contains('\n')&&result.Length>7)
            result=result[(result.IndexOf('\n')+1)..^3].Trim();
        return result;
    }
    async Task<string> Exchange(string system,object message,CancellationToken stop){
        if(provider==Provider.Subscription){
            var payload=JsonSerializer.Serialize(new {type="user",message});
            if(reading!=null&&system!=sessionGuide)
                throw new InvalidOperationException("The reading session cannot be shared with another task.");
            var result=reading==null?await Subscription(system,payload,stop):await reading.Exchange(payload,stop);

            return result;
        }
        return await Api(system,message,stop);
    }

    async Task<string> Api(string system,object message,CancellationToken stop)
    {
        string? key=Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY")??
            Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY",EnvironmentVariableTarget.User);
        if(string.IsNullOrWhiteSpace(key)) throw new InvalidOperationException("Set ANTHROPIC_API_KEY for API billing.");
        using var call=new HttpRequestMessage(HttpMethod.Post,"https://api.anthropic.com/v1/messages");
        call.Headers.Add("x-api-key",key.Trim());
        call.Headers.Add("anthropic-version","2023-06-01");
        call.Content=new StringContent(JsonSerializer.Serialize(new {model=Model,max_tokens=2048,output_config=new{effort=ModelSettings.HaikuEffort},system,messages=new[]{message}}),Encoding.UTF8,"application/json");
        using var response=await (testClient??Http).SendAsync(call,stop);
        if(!response.IsSuccessStatusCode) throw new InvalidOperationException($"Anthropic API returned HTTP {(int)response.StatusCode}. Check billing and access.");
        using var doc=JsonDocument.Parse(await response.Content.ReadAsStringAsync(stop));
        var root=doc.RootElement;
        Meter.Observe(root);
        if(root.GetProperty("stop_reason").GetString()!="end_turn") throw new InvalidOperationException("Incomplete Haiku response.");
        return string.Concat(root.GetProperty("content").EnumerateArray().Where(c=>c.GetProperty("type").GetString()=="text").Select(c=>c.GetProperty("text").GetString()));
    }

    static ProcessStartInfo ClaudeStart(string guide)
    {
        var exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".local","bin","claude.exe");
        if (!File.Exists(exe)) throw new InvalidOperationException("Claude Code was not found in your user profile.");
        var start = new ProcessStartInfo(exe) {
            RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,
            UseShellExecute=false, CreateNoWindow=true, StandardOutputEncoding=Encoding.UTF8,
            StandardInputEncoding=new UTF8Encoding(false), WorkingDirectory=AppContext.BaseDirectory
        };
        foreach(var key in start.Environment.Keys.ToArray())
            if(key.StartsWith("ANTHROPIC_",StringComparison.OrdinalIgnoreCase)||key.StartsWith("CLAUDE_CODE_USE_",StringComparison.OrdinalIgnoreCase))
                start.Environment.Remove(key);
        foreach(var arg in new[]{"--print","--model",Model,"--effort",ModelSettings.HaikuEffort,"--safe-mode","--tools","","--no-chrome","--strict-mcp-config","--disable-slash-commands","--no-session-persistence","--system-prompt",guide,"--input-format","stream-json","--output-format","stream-json","--verbose"})
            start.ArgumentList.Add(arg);
        return start;
    }
    static async Task<string> Subscription(string guide,string request,CancellationToken stop)
    {
        var start=ClaudeStart(guide);
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(stop);
        deadline.CancelAfter(TimeSpan.FromSeconds(45));
        using var p=Process.Start(start) ?? throw new InvalidOperationException("Could not launch Claude.");
        using var registration=deadline.Token.Register(()=>{try{if(!p.HasExited)p.Kill(true);}catch(InvalidOperationException){}});
        var output=p.StandardOutput.ReadToEndAsync();
        var errors=p.StandardError.ReadToEndAsync();
        try {
            await p.StandardInput.WriteLineAsync(request.AsMemory(),deadline.Token);
            p.StandardInput.Close();
        } catch(Exception) when(deadline.IsCancellationRequested) {throw new OperationCanceledException();}
        await p.WaitForExitAsync();
        await errors;
        stop.ThrowIfCancellationRequested();
        if (deadline.IsCancellationRequested) throw new TimeoutException("Haiku took over 45 seconds. No input sent.");
        if (p.ExitCode!=0) throw new InvalidOperationException("Claude Code could not plan this request. Check sign-in and usage.");
        foreach(var part in (await output).Split('\n',StringSplitOptions.RemoveEmptyEntries)){
            using var entry=JsonDocument.Parse(part);
            var item=entry.RootElement;
            if(item.GetProperty("type").GetString()=="result" && !item.GetProperty("is_error").GetBoolean())
                return item.GetProperty("result").GetString()??"";
        }
        throw new InvalidOperationException("No response from Claude. Check subscription access.");
    }
}
