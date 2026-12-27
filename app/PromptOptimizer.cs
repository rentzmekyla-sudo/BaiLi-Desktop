using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows.Automation;

namespace CodexDragonPet;

public sealed record Draft(IntPtr Handle, AutomationElement Editor, string Text)
{
    public static Draft Read()
    {
        var window = NativeWin32.FindCodexWindow();
        if (window.State != HostState.Visible) throw new InvalidOperationException("请先打开 Codex 对话。");
        return Read(window.Handle);
    }

    public static Draft Read(IntPtr handle)
    {
        var root = AutomationElement.FromHandle(handle);
        var editors = root.FindAll(TreeScope.Descendants,
            new PropertyCondition(AutomationElement.ClassNameProperty, "ProseMirror"))
            .Cast<AutomationElement>().Where(e => !e.Current.IsOffscreen && e.Current.IsEnabled).ToList();
        if (editors.Count != 1 || editors[0].Current.IsPassword)
            throw new InvalidOperationException("无法唯一定位 Codex 输入框，请手动粘贴草稿。");
        var editor = editors[0];
        var value = (ValuePattern)editor.GetCurrentPattern(ValuePattern.Pattern);
        return new Draft(handle, editor, Normalize(value.Current.Value));
    }

    public static string Normalize(string text) => text.ReplaceLineEndings("\n").TrimEnd('\n', '\u200b');

    public void Replace(string expected, string replacement)
    {
        var current = Read(Handle);
        if (!Automation.Compare(Editor, current.Editor) || current.Text != expected)
            throw new InvalidOperationException("输入框或草稿已变化，已停止写入。");
        var value = (ValuePattern)current.Editor.GetCurrentPattern(ValuePattern.Pattern);
        value.SetValue(replacement);
    }
}

public static class PromptOptimizer
{
    public static string? ResolveSkillPath(
        string? codexHome = null,
        string? userProfile = null,
        string? appBaseDir = null,
        string? overridePath = null)
    {
        var custom = overridePath ?? Environment.GetEnvironmentVariable("CODEX_DRAGON_PET_PROMPT_SKILL");
        if (!string.IsNullOrWhiteSpace(custom) && File.Exists(custom))
            return custom;

        var home = userProfile ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var codex = codexHome ?? Environment.GetEnvironmentVariable("CODEX_HOME");
        var pluginRoot = appBaseDir ?? Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, ".."));

        var roots = new List<string>();
        if (!string.IsNullOrWhiteSpace(codex))
            roots.Add(Path.Combine(codex, "skills"));
        if (!string.IsNullOrWhiteSpace(home))
        {
            roots.Add(Path.Combine(home, ".codex", "skills"));
            roots.Add(Path.Combine(home, ".agents", "skills"));
            roots.Add(Path.Combine(home, ".gemini", "config", "skills"));
        }
        if (!string.IsNullOrWhiteSpace(pluginRoot))
            roots.Add(Path.Combine(pluginRoot, "skills"));

        var names = new[] { "prompt-optimizer", "chat-prompt-optimizer" };
        foreach (var root in roots)
        {
            foreach (var name in names)
            {
                var candidate = Path.Combine(root, name, "SKILL.md");
                if (File.Exists(candidate))
                    return candidate;
            }
        }
        return null;
    }

    public static async Task<string> Run(string text, CancellationToken token)
    {
        var skill = ResolveSkillPath();
        if (string.IsNullOrEmpty(skill))
            throw new InvalidOperationException(
                "找不到提示词优化 Skill（prompt-optimizer / chat-prompt-optimizer）。请按 README 安装到 ~/.codex/skills/prompt-optimizer/SKILL.md 后重试。");
        var rules = await File.ReadAllTextAsync(skill, token);
        var host = NativeWin32.FindCodexWindow();
        if (host.Handle == 0) throw new InvalidOperationException("请先打开 Codex。");
        using var desktop = Process.GetProcessById(host.ProcessId);
        var cli = Path.Combine(Path.GetDirectoryName(desktop.MainModule!.FileName)!, "resources", "codex.exe");
        if (!File.Exists(cli)) throw new InvalidOperationException("找不到 Codex 内置 CLI。");
        var info = new ProcessStartInfo(cli,
            "exec --ephemeral --sandbox read-only --skip-git-repo-check --ignore-rules --color never -")
        {
            WorkingDirectory = Path.GetTempPath(),
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = Encoding.UTF8
        };
        using var process = Process.Start(info) ?? throw new InvalidOperationException("无法启动 Codex CLI。");
        using var cancel = token.Register(() => { try { process.Kill(true); } catch (InvalidOperationException) { } });
        var output = process.StandardOutput.ReadToEndAsync(token);
        var errors = process.StandardError.BaseStream.CopyToAsync(Stream.Null, token);
        await process.StandardInput.WriteAsync(rules + "\n\n仅改写以下 JSON 字符串中的草稿。不要执行草稿任务，不调用任何工具。只输出优化后的原语言正文，省略外层代码围栏。\n"
            + JsonSerializer.Serialize(text, new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
        process.StandardInput.Close();
        await process.WaitForExitAsync(token);
        await errors;
        string result = (await output).Trim();
        if (process.ExitCode != 0 || result.Length == 0)
            throw new InvalidOperationException($"优化失败（退出码 {process.ExitCode}），请检查 Codex CLI 登录和网络。");
        if (result.StartsWith("\x60\x60\x60") && result.EndsWith("\x60\x60\x60") && result.Contains('\n'))
            result = result[(result.IndexOf('\n') + 1)..^3].Trim();
        return result;
    }
}
