using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace CodexDragonPet;

public static class CodexAutoStart
{
    private const string SectionHeader = "[mcp_servers.baili_desktop]";

    public static string GetCodexConfigPath()
    {
        var codexHome = Environment.GetEnvironmentVariable("CODEX_HOME");
        if (string.IsNullOrWhiteSpace(codexHome))
        {
            codexHome = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                ".codex");
        }
        return Path.Combine(codexHome, "config.toml");
    }

    public static string GetLegacyStartupCmdPath()
    {
        var startupDir = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
        return Path.Combine(startupDir, "CodexDragonPet.cmd");
    }

    public static void RemoveLegacyWindowsStartup()
    {
        try
        {
            var legacy = GetLegacyStartupCmdPath();
            if (File.Exists(legacy)) File.Delete(legacy);
        }
        catch { }
    }

    public static bool IsEnabled(string? configPath = null)
    {
        var path = configPath ?? GetCodexConfigPath();
        if (!File.Exists(path)) return false;
        try
        {
            var content = File.ReadAllText(path, Encoding.UTF8);
            var block = ExtractSection(content, SectionHeader);
            if (block == null) return false;
            return !Regex.IsMatch(block, @"^\s*enabled\s*=\s*false\b", RegexOptions.Multiline);
        }
        catch
        {
            return false;
        }
    }

    public static void SetEnabled(bool enabled, string rootDir, string? configPath = null, string? nodeExe = null)
    {
        

        var path = configPath ?? GetCodexConfigPath();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var original = File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8) : "";

        if (File.Exists(path))
        {
            var bak = path + ".bak-dragon-pet";
            if (!File.Exists(bak))
            {
                try { File.Copy(path, bak, false); } catch { }
            }
        }

        var updated = enabled
            ? UpsertSection(original, rootDir, nodeExe)
            : RemoveSection(original);

        if (updated == original && File.Exists(path)) return;

        var tmp = $"{path}.{Environment.ProcessId}.tmp";
        File.WriteAllText(tmp, updated, new UTF8Encoding(false));
        File.Move(tmp, path, true);
    }

    public static string ResolveNodeExe()
    {
        var bundled = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "runtime", "node.exe"));
        if (File.Exists(bundled)) return bundled;
        var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var dir in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                var candidate = Path.Combine(dir.Trim().Trim('"'), "node.exe");
                if (File.Exists(candidate)) return candidate;
            }
            catch { }
        }
        var progFiles = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "nodejs", "node.exe");
        if (File.Exists(progFiles)) return progFiles;
        return "node";
    }

    public static string BuildSection(string rootDir, string? nodeExe = null)
    {
        var resolvedNode = !string.IsNullOrWhiteSpace(nodeExe)
            ? nodeExe
            : ResolveNodeExe();
        var serverJs = Path.Combine(rootDir, "server.mjs");
        var escNode = resolvedNode.Replace("'", "''");
        var escServer = serverJs.Replace("'", "''");
        return string.Join("\r\n", new[]
        {
            SectionHeader,
            $"command = '{escNode}'",
            $"args = ['{escServer}']",
            "env_vars = ['USERPROFILE', 'LOCALAPPDATA', 'APPDATA', 'CODEX_HOME', 'SystemRoot', 'PATH', 'BAILI_PROVIDER', 'BAILI_USAGE_URL', 'BAILI_USAGE_KEY']",
            "startup_timeout_sec = 20",
            "tool_timeout_sec = 60"
        });
    }

    public static string UpsertSection(string toml, string rootDir, string? nodeExe = null)
    {
        var nl = toml.Contains("\r\n") || string.IsNullOrEmpty(toml) ? "\r\n" : "\n";
        var cleaned = RemoveSection(toml);
        var block = BuildSection(rootDir, nodeExe).Replace("\r\n", nl);
        if (string.IsNullOrWhiteSpace(cleaned)) return block + nl;
        return cleaned.TrimEnd('\r', '\n') + nl + nl + block + nl;
    }

    public static string RemoveSection(string toml)
    {
        if (string.IsNullOrEmpty(toml)) return "";
        var nl = toml.Contains("\r\n") ? "\r\n" : "\n";
        var lines = toml.Replace("\r\n", "\n").Split('\n');
        var kept = new List<string>(lines.Length);
        bool skipping = false;

        foreach (var line in lines)
        {
            var trimmed = line.Trim();
            if (trimmed.StartsWith("[") && trimmed.EndsWith("]"))
            {
                if (string.Equals(trimmed, SectionHeader, StringComparison.OrdinalIgnoreCase) ||
                    trimmed.StartsWith("[mcp_servers.baili_desktop.", StringComparison.OrdinalIgnoreCase))
                {
                    skipping = true;
                    continue;
                }
                skipping = false;
            }
            if (!skipping) kept.Add(line);
        }

        // Collapse excessive trailing blank lines while keeping a single trailing newline
        while (kept.Count > 0 && string.IsNullOrWhiteSpace(kept[^1])) kept.RemoveAt(kept.Count - 1);
        return kept.Count == 0 ? "" : string.Join(nl, kept) + nl;
    }

    private static string? ExtractSection(string toml, string header)
    {
        var lines = toml.Replace("\r\n", "\n").Split('\n');
        var collected = new List<string>();
        bool inside = false;
        foreach (var line in lines)
        {
            var trimmed = line.Trim();
            if (trimmed.StartsWith("[") && trimmed.EndsWith("]"))
            {
                if (inside) break;
                if (string.Equals(trimmed, header, StringComparison.OrdinalIgnoreCase))
                {
                    inside = true;
                    continue;
                }
            }
            if (inside) collected.Add(line);
        }
        return inside ? string.Join("\n", collected) : null;
    }
}

