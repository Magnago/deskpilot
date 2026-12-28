using System.Diagnostics;
using System.Text.Json;

namespace DeskPilot;

// One active Claude process per worker. Only one request may be in flight. Never
// retry after dispatch: this could double-charge a turn or accept a stale link.
internal sealed class ReadingProcess:IDisposable
{
    readonly Process child;
    readonly UsageMeter meter;
    readonly CancellationTokenRegistration registration;
    int busy;
    internal bool Busy=>Volatile.Read(ref busy)!=0;
    bool closed;
    internal ReadingProcess(ProcessStartInfo start,CancellationToken lifetime,UsageMeter meter){
        this.meter=meter;
        child=Process.Start(start)??throw new InvalidOperationException("Cannot open the reading session.");
        child.ErrorDataReceived+=(_,_)=>{};
        child.BeginErrorReadLine();
        registration=lifetime.Register(Stop);
    }
    void Stop(){
        try{if(!child.HasExited)child.Kill(entireProcessTree:true);}
        catch(Exception e) when(e is InvalidOperationException or System.ComponentModel.Win32Exception){}
    }
    internal static string? Result(string line,UsageMeter? usage=null){
        using var json=JsonDocument.Parse(line);
        var msg=json.RootElement;
        if(!msg.TryGetProperty("type",out var type)||type.GetString()!="result")return null;
        usage?.Observe(msg);
        if(!msg.TryGetProperty("is_error",out var error)||error.ValueKind!=JsonValueKind.False||
           !msg.TryGetProperty("result",out var value)||value.ValueKind!=JsonValueKind.String||string.IsNullOrWhiteSpace(value.GetString()))
            throw new InvalidOperationException("Claude could not finish this observation. Check access or usage.");
        return value.GetString();
    }
    public async Task<string> Exchange(string payload,CancellationToken ct){
        ct.ThrowIfCancellationRequested();
        if(closed||Interlocked.Exchange(ref busy,1)!=0)
            throw new InvalidOperationException("Reading session unavailable.");
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(45));
        using var abort=deadline.Token.Register(Stop);
        try{
            await child.StandardInput.WriteLineAsync(payload.AsMemory(),deadline.Token).ConfigureAwait(false);
            await child.StandardInput.FlushAsync(deadline.Token).ConfigureAwait(false);
            while(await child.StandardOutput.ReadLineAsync(deadline.Token).ConfigureAwait(false) is { } line){
                deadline.Token.ThrowIfCancellationRequested();
                if(string.IsNullOrWhiteSpace(line))continue;
                if(Result(line,meter) is { } result)return result;
            }
            throw new InvalidOperationException("The reading session ended before a reply.");
        }catch(Exception) when(deadline.IsCancellationRequested){
            ct.ThrowIfCancellationRequested();
            throw new TimeoutException("The reading session timed out after 45 seconds.");
        }finally{Interlocked.Exchange(ref busy,0);}
    }
    public void Dispose(){
        if(closed)return;
        closed=true;
        registration.Dispose();
        try{child.StandardInput.Close();}catch(IOException){}
        if(!child.WaitForExit(200))Stop();
        child.Dispose();
    }
}
