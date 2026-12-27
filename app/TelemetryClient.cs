using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text.Json;

namespace CodexDragonPet;

public sealed class TelemetryClient : IDisposable
{
    private readonly string _rootDir;
    private readonly string _nodeExe;
    private readonly HttpClient _http = new(new HttpClientHandler { UseProxy = false }) { Timeout = TimeSpan.FromSeconds(3) };
    private readonly SemaphoreSlim _startLock = new(1, 1);
    private Process? _serverProc;
    private int _port;
    private bool _disposed;

    public TelemetryClient(string rootDir)
    {
        _rootDir = rootDir;
        _nodeExe = CodexAutoStart.ResolveNodeExe();
    }

    public async Task<bool> EnsureStartedAsync(CancellationToken ct = default)
    {
        if (_disposed) return false;
        if (_serverProc != null && !_serverProc.HasExited && _port > 0) return true;

        await _startLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_serverProc != null && !_serverProc.HasExited && _port > 0) return true;
            StopServer();

            var scriptPath = Path.Combine(_rootDir, "scripts", "telemetry_server.mjs");
            if (!File.Exists(scriptPath)) return false;

            var psi = new ProcessStartInfo
            {
                FileName = _nodeExe,
                Arguments = $"\"{scriptPath}\" --port 0",
                WorkingDirectory = _rootDir,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            _serverProc = Process.Start(psi);
            if (_serverProc == null) return false;

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(5));
            var line = await _serverProc.StandardOutput.ReadLineAsync(timeoutCts.Token).ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(line)) return false;

            using var doc = JsonDocument.Parse(line);
            if (doc.RootElement.TryGetProperty("port", out var pEl) && pEl.TryGetInt32(out var p) && p > 0)
            {
                _port = p;
                return true;
            }
            return false;
        }
        catch
        {
            StopServer();
            return false;
        }
        finally
        {
            _startLock.Release();
        }
    }

    public async Task<SnapshotResponse?> GetSnapshotAsync(bool refresh=false, CancellationToken ct = default)
    {
        if (!await EnsureStartedAsync(ct).ConfigureAwait(false)) return null;
        try
        {
            var json = await _http.GetStringAsync($"http://127.0.0.1:{_port}/api/snapshot{(refresh ? "?refresh=1" : "")}", ct).ConfigureAwait(false);
            return JsonSerializer.Deserialize<SnapshotResponse>(json);
        }
        catch
        {
            return null;
        }
    }

    public async Task<DailyTokensResponse?> GetDailyAsync(int days = 126, CancellationToken ct = default)
    {
        if (!await EnsureStartedAsync(ct).ConfigureAwait(false)) return null;
        try
        {
            var json = await _http.GetStringAsync($"http://127.0.0.1:{_port}/api/daily?days={days}", ct).ConfigureAwait(false);
            return JsonSerializer.Deserialize<DailyTokensResponse>(json);
        }
        catch
        {
            return null;
        }
    }

    private void StopServer()
    {
        _port = 0;
        if (_serverProc != null)
        {
            try { _serverProc.StandardInput.Close(); } catch { }
            try
            {
                if (!_serverProc.HasExited)
                {
                    if (!_serverProc.WaitForExit(500)) _serverProc.Kill(true);
                }
            }
            catch { }
            try { _serverProc.Dispose(); } catch { }
            _serverProc = null;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        StopServer();
        _http.Dispose();
        _startLock.Dispose();
    }
}
