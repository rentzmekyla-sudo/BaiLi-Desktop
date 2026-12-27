using System;
using System.Windows;
using CodexDragonPet;

var bounds = new Rect(-1600, 40, 1600, 860);
foreach (var corner in new[] { "top-left", "top-right", "bottom-left", "bottom-right" })
{
    var p = Docking.Position(bounds, 292, 310, corner);
    if (!bounds.Contains(new Rect(p.X, p.Y, 292, 310))) throw new Exception("offscreen");
    if (Docking.Nearest(bounds, p.X + 146, p.Y + 155) != corner) throw new Exception(corner);
}
if (Docking.Limit(999, -1600, 0, 292) != -292 ||
    Docking.Limit(5, 20, 100, 292) != 20 ||
    Docking.Limit(-500, 20, 1000, 292) != 20) throw new Exception("bounds");
if (Docking.Nearest(bounds, -801, 469) != "top-left") throw new Exception("midpoint");
Console.WriteLine("Dock checks passed");
if (Draft.Normalize("a\r\nb\n") != "a\nb" || Draft.Normalize("\u200b") != "") throw new Exception("draft");

// CodexAutoStart TOML roundtrip checks
var sampleToml = "model = \"gpt-5.3-codex\"\r\n\r\n[mcp_servers.godot]\r\ncommand = \"npx\"\r\n";
var withPet = CodexAutoStart.UpsertSection(sampleToml, @"C:\Users\demo\plugins\codex-dragon-pet", @"C:\Program Files\nodejs\node.exe");
if (!withPet.Contains("[mcp_servers.baili_desktop]") || !withPet.Contains("[mcp_servers.godot]"))
    throw new Exception("autostart upsert failed");
var idempotent = CodexAutoStart.UpsertSection(withPet, @"C:\Users\demo\plugins\codex-dragon-pet", @"C:\Program Files\nodejs\node.exe");
if (idempotent != withPet) throw new Exception("autostart upsert not idempotent");
var removed = CodexAutoStart.RemoveSection(withPet);
if (removed.Contains("[mcp_servers.baili_desktop]") || !removed.Contains("[mcp_servers.godot]"))
    throw new Exception("autostart remove failed");
Console.WriteLine("CodexAutoStart checks passed");

// PromptOptimizer multi-path skill resolution checks
var tmpSkillRoot = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "codex_pet_skill_test_" + Guid.NewGuid().ToString("N"));
try
{
    var fakeHome = System.IO.Path.Combine(tmpSkillRoot, "home");
    var fakePlugin = System.IO.Path.Combine(tmpSkillRoot, "plugin");
    if (PromptOptimizer.ResolveSkillPath("", fakeHome, fakePlugin, "") != null)
        throw new Exception("expected null when no skill installed");

    var geminiSkill = System.IO.Path.Combine(fakeHome, ".gemini", "config", "skills", "chat-prompt-optimizer", "SKILL.md");
    System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(geminiSkill)!);
    System.IO.File.WriteAllText(geminiSkill, "# fallback");
    if (PromptOptimizer.ResolveSkillPath("", fakeHome, fakePlugin, "") != geminiSkill)
        throw new Exception("failed to resolve gemini fallback skill");

    var codexSkill = System.IO.Path.Combine(fakeHome, ".codex", "skills", "prompt-optimizer", "SKILL.md");
    System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(codexSkill)!);
    System.IO.File.WriteAllText(codexSkill, "# codex");
    if (PromptOptimizer.ResolveSkillPath("", fakeHome, fakePlugin, "") != codexSkill)
        throw new Exception("codex skill should take precedence over gemini fallback");
    Console.WriteLine("PromptOptimizer skill checks passed");
}
finally
{
    if (System.IO.Directory.Exists(tmpSkillRoot))
        System.IO.Directory.Delete(tmpSkillRoot, true);
}
if (args.Length > 0 && args[0] == "cli")
    Console.WriteLine(await PromptOptimizer.Run("帮我写个三天的杭州旅游计划", new System.Threading.CancellationTokenSource(90000).Token));
if (args.Length > 0 && args[0] == "read")
    Console.WriteLine("Editor located, draft length " + Draft.Read().Text.Length);

if (args.Length == 2 && args[0] == "fixture")
{
    var handle = new IntPtr(int.Parse(args[1]));
    var draft = Draft.Read(handle);
    if (draft.Text != "原始草稿") throw new Exception("Unexpected fixture");
    const string next = "测试一\n第二行";
    draft.Replace(draft.Text, next);
    await System.Threading.Tasks.Task.Delay(350);
    if (Draft.Read(handle).Text != next) throw new Exception("write");
    try { draft.Replace(draft.Text, "stale"); throw new Exception("stale draft overwritten"); }
    catch (InvalidOperationException) { }
    draft.Replace(next, draft.Text);
    await System.Threading.Tasks.Task.Delay(350);
    if (Draft.Read(handle).Text != draft.Text) throw new Exception("undo");
    Console.WriteLine("Write, conflict guard and undo passed");
}
