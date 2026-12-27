using System.IO;
using System.Threading;
using System.Windows;

namespace CodexDragonPet;

public partial class App : System.Windows.Application
{
    private Mutex? _singleInstanceMutex;

    public static string ResolvePluginRoot()
    {
        var baseDir = AppContext.BaseDirectory;
        var dir = new DirectoryInfo(baseDir);
        for (int i = 0; i < 6 && dir != null; i++)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "assets", "expressions"))
                && File.Exists(Path.Combine(dir.FullName, "scripts", "telemetry.mjs")))
            {
                return dir.FullName;
            }
            dir = dir.Parent;
        }
        return baseDir;
    }

    public static bool IsAutoStartEnabled() => CodexAutoStart.IsEnabled();

    public static void SetAutoStart(bool enabled, string rootDir) =>
        CodexAutoStart.SetEnabled(enabled, rootDir);

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var rootDir = ResolvePluginRoot();

        if (e.Args.Any(a => a.Equals("--self-test", StringComparison.OrdinalIgnoreCase)))
        {
            int code = RunSelfTest(rootDir);
            Shutdown(code);
            return;
        }

        if (e.Args.Any(a => a.Equals("--enable-codex-autostart", StringComparison.OrdinalIgnoreCase)))
        {
            CodexAutoStart.SetEnabled(true, rootDir);
            Shutdown(0);
            return;
        }

        if (e.Args.Any(a => a.Equals("--disable-codex-autostart", StringComparison.OrdinalIgnoreCase)))
        {
            CodexAutoStart.SetEnabled(false, rootDir);
            Shutdown(0);
            return;
        }

        bool followCodex = e.Args.Any(a => a.Equals("--follow-codex", StringComparison.OrdinalIgnoreCase));

        bool createdNew;
        _singleInstanceMutex = new Mutex(true, "Local\\BaiLiDesktop_SingleInstance_v1", out createdNew);
        if (!createdNew)
        {
            Shutdown(0);
            return;
        }

        var win = new MainWindow(rootDir, followCodex);
        MainWindow = win;
        win.Start();
    }

    private static int RunSelfTest(string rootDir)
    {
        try
        {
            for (int i = 0; i < 16; i++)
            {
                var p = Path.Combine(rootDir, "assets", "expressions", $"expression-{i:D2}.png");
                if (!File.Exists(p))
                {
                    Console.Error.WriteLine($"Missing expression sprite: {p}");
                    return 2;
                }
            }
            var reqFiles = new[]
            {
                Path.Combine(rootDir, "assets", "sounds", "dragon_poke.wav"),
                Path.Combine(rootDir, "scripts", "telemetry.mjs"),
                Path.Combine(rootDir, "scripts", "telemetry_server.mjs")
            };
            foreach (var rf in reqFiles)
            {
                if (!File.Exists(rf))
                {
                    Console.Error.WriteLine($"Missing asset/script: {rf}");
                    return 3;
                }
            }

            using var client = new TelemetryClient(rootDir);
            var snap = client.GetSnapshotAsync().GetAwaiter().GetResult();
            if (snap == null || !snap.Ok)
            {
                Console.Error.WriteLine("Telemetry snapshot failed in self-test");
                return 4;
            }
            var daily = client.GetDailyAsync(126).GetAwaiter().GetResult();
            if (daily == null || !daily.Ok || daily.Series.Count != 126)
            {
                Console.Error.WriteLine("Daily tokens 18-week check failed in self-test");
                return 5;
            }
            Console.WriteLine($"SELF-TEST OK: 16 expressions, telemetry ok, 126-day heatmap ok");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Self-test exception: {ex.Message}");
            return 1;
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try { _singleInstanceMutex?.ReleaseMutex(); } catch { }
        try { _singleInstanceMutex?.Dispose(); } catch { }
        base.OnExit(e);
    }
}
