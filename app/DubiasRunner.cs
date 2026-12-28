using System.IO;
using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace CodexDragonPet;

internal static class DubiasRunner
{
    internal record Probe(string prompt, int expected_count);
    internal static async Task<T> Run<T>(object input, CancellationToken token)
    {
        var info = new ProcessStartInfo(CodexAutoStart.ResolveNodeExe())
        {
            UseShellExecute=false, CreateNoWindow=true, RedirectStandardInput=true,
            RedirectStandardOutput=true, StandardInputEncoding=new UTF8Encoding(false),
            StandardOutputEncoding=Encoding.UTF8
        };
        info.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory,"Dubias","run.mjs"));
        using var p=Process.Start(info) ?? throw new InvalidOperationException();
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        using var registration=timeout.Token.Register(()=>{try{p.Kill();}catch(InvalidOperationException){}});
        var output=p.StandardOutput.ReadToEndAsync();
        await p.StandardInput.WriteAsync(JsonSerializer.Serialize(input));
        p.StandardInput.Close();
        await p.WaitForExitAsync(timeout.Token);
        if(p.ExitCode!=0)throw new InvalidOperationException();
        return JsonSerializer.Deserialize<T>(await output) ?? throw new JsonException();
    }
}
