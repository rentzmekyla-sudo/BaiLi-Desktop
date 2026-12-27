using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CodexDragonPet;

public sealed class PetPrefs
{
    public bool CloseWithCodex { get; set; } = true;
    public bool FollowWindow { get; set; }
    public string DesktopScreen { get; set; } = "";
    public int PrefsVersion { get; set; } = 1;
    public int Size { get; set; } = 138;
    public double Opacity { get; set; } = 1.0;
    public int BubbleAutoHideSec { get; set; } = 8;
    public string SoundSet { get; set; } = "dragon"; // dragon, boing, nya, duck, off
    public double Volume { get; set; } = 0.65;
    public bool TurnCostBubble { get; set; } = true;
    public bool CompletionEasterEgg { get; set; } = true;
    public string DockCorner { get; set; } = "bottom-right"; // bottom-right, bottom-left, top-right, top-left
    public int PatCount { get; set; } = 0;
    public List<string> CustomDialogues { get; set; } = new();
    public Dictionary<string, string> CustomFrames { get; set; } = new()
    {
        ["idle"] = "",
        ["thinking"] = "",
        ["poke"] = "",
        ["grin"] = "",
        ["wait"] = ""
    };

    public void Normalize()
    {
        Size = Math.Clamp(Size, 72, 220);
        Opacity = Math.Clamp(Opacity, 0.35, 1.0);
        BubbleAutoHideSec = BubbleAutoHideSec <= 0 ? 0 : Math.Clamp(BubbleAutoHideSec, 3, 60);
        Volume = Math.Clamp(Volume, 0.0, 1.0);
        if (SoundSet is not ("dragon" or "boing" or "nya" or "duck" or "off")) SoundSet = "dragon";
        if (DockCorner is not ("bottom-right" or "bottom-left" or "top-right" or "top-left")) DockCorner = "bottom-right";
        CustomDialogues ??= new();
        CustomFrames ??= new();
        foreach (var k in new[] { "idle", "thinking", "poke", "grin", "wait" })
        {
            if (!CustomFrames.ContainsKey(k)) CustomFrames[k] = "";
        }
    }

    public static string GetDataDir()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Path.Combine(Path.GetDirectoryName(CodexAutoStart.GetCodexConfigPath())!, "baili-desktop");
    }

    public static string GetPrefsPath() => Path.Combine(GetDataDir(), "prefs.json");

    public static PetPrefs Load()
    {
        var path = GetPrefsPath();
        try
        {
            if (File.Exists(path))
            {
                var p = JsonSerializer.Deserialize<PetPrefs>(File.ReadAllText(path), JsonOpts);
                if (p != null)
                {
                    p.Normalize();
                    return p;
                }
            }
        }
        catch { }
        var def = new PetPrefs();
        def.Normalize();
        return def;
    }

    public void Save()
    {
        try
        {
            Normalize();
            var path = GetPrefsPath();
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var tmp = $"{path}.{Environment.ProcessId}.tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(this, JsonOpts));
            File.Move(tmp, path, true);
        }
        catch { }
    }

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };
}

public sealed class SnapshotResponse
{
    [JsonPropertyName("ok")] public bool Ok { get; set; }
    [JsonPropertyName("ts")] public long Ts { get; set; }
    [JsonPropertyName("hasSessions")] public bool HasSessions { get; set; }
    [JsonPropertyName("idleMinutes")] public int IdleMinutes { get; set; }
    [JsonPropertyName("session")] public SessionInfo? Session { get; set; }
    [JsonPropertyName("quota")] public QuotaInfo? Quota { get; set; }
    [JsonPropertyName("balance")] public BalanceInfo? Balance { get; set; }
    [JsonPropertyName("today")] public DailyRow? Today { get; set; }
    [JsonPropertyName("recentSessions")] public List<RecentSessionInfo>? RecentSessions { get; set; }
}

public sealed class BalanceInfo
{
    [JsonPropertyName("today")] public string? Today {get;set;}
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("status")] public string Status { get; set; } = "";
    [JsonPropertyName("text")] public string Text { get; set; } = "";
    [JsonPropertyName("percent")] public double? Percent { get; set; }
    [JsonPropertyName("checkedAt")] public long CheckedAt { get; set; }
}

public sealed class SessionInfo
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("title")] public string Title { get; set; } = "";
    [JsonPropertyName("projectName")] public string ProjectName { get; set; } = "";
    [JsonPropertyName("model")] public string Model { get; set; } = "";
    [JsonPropertyName("effort")] public string Effort { get; set; } = "";
    [JsonPropertyName("rounds")] public int Rounds { get; set; }
    [JsonPropertyName("steps")] public int Steps { get; set; }
    [JsonPropertyName("isThinking")] public bool IsThinking { get; set; }
    [JsonPropertyName("totalTokens")] public long TotalTokens { get; set; }
    [JsonPropertyName("inputTokens")] public long InputTokens { get; set; }
    [JsonPropertyName("cachedInputTokens")] public long CachedInputTokens { get; set; }
    [JsonPropertyName("outputTokens")] public long OutputTokens { get; set; }
    [JsonPropertyName("reasoningOutputTokens")] public long ReasoningOutputTokens { get; set; }
    [JsonPropertyName("ctxUsed")] public long CtxUsed { get; set; }
    [JsonPropertyName("ctxMax")] public long CtxMax { get; set; }
    [JsonPropertyName("ctxPct")] public double CtxPct { get; set; }
    [JsonPropertyName("cacheHitPct")] public double CacheHitPct { get; set; }
}

public sealed class QuotaInfo
{
    [JsonPropertyName("planType")] public string PlanType { get; set; } = "";
    [JsonPropertyName("primary")] public WindowBucket? Primary { get; set; }
    [JsonPropertyName("secondary")] public WindowBucket? Secondary { get; set; }
    [JsonPropertyName("credits")] public CreditsInfo? Credits { get; set; }
}

public sealed class WindowBucket
{
    [JsonPropertyName("usedPct")] public double UsedPct { get; set; }
    [JsonPropertyName("remainPct")] public double RemainPct { get; set; }
    [JsonPropertyName("windowMinutes")] public int WindowMinutes { get; set; }
    [JsonPropertyName("resetsAtMs")] public long ResetsAtMs { get; set; }
    [JsonPropertyName("resetCountdown")] public string ResetCountdown { get; set; } = "";
}

public sealed class CreditsInfo
{
    [JsonPropertyName("hasCredits")] public bool HasCredits { get; set; }
    [JsonPropertyName("unlimited")] public bool Unlimited { get; set; }
    [JsonPropertyName("balance")] public string Balance { get; set; } = "0";
}

public sealed class DailyRow
{
    [JsonPropertyName("hours")] public Dictionary<int,DailyRow>? Hours {get;set;}
    [JsonPropertyName("date")] public string Date { get; set; } = "";
    [JsonPropertyName("total")] public long Total { get; set; }
    [JsonPropertyName("input")] public long Input { get; set; }
    [JsonPropertyName("cached")] public long Cached { get; set; }
    [JsonPropertyName("output")] public long Output { get; set; }
    [JsonPropertyName("reasoning")] public long Reasoning { get; set; }
    [JsonPropertyName("sessions")] public int Sessions { get; set; }
}

public sealed class DailySummary
{
    [JsonPropertyName("days")] public int Days { get; set; }
    [JsonPropertyName("total")] public long Total { get; set; }
    [JsonPropertyName("input")] public long Input { get; set; }
    [JsonPropertyName("cached")] public long Cached { get; set; }
    [JsonPropertyName("output")] public long Output { get; set; }
    [JsonPropertyName("reasoning")] public long Reasoning { get; set; }
    [JsonPropertyName("activeDays")] public int ActiveDays { get; set; }
    [JsonPropertyName("cacheHitPct")] public double CacheHitPct { get; set; }
}

public sealed class DailyTokensResponse
{
    [JsonPropertyName("ok")] public bool Ok { get; set; }
    [JsonPropertyName("days")] public int Days { get; set; }
    [JsonPropertyName("today")] public DailyRow? Today { get; set; }
    [JsonPropertyName("summary7d")] public DailySummary? Summary7d { get; set; }
    [JsonPropertyName("summary14d")] public DailySummary? Summary14d { get; set; }
    [JsonPropertyName("summary30d")] public DailySummary? Summary30d { get; set; }
    [JsonPropertyName("series")] public List<DailyRow> Series { get; set; } = new();
}

public sealed class RecentSessionInfo
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("title")] public string Title { get; set; } = "";
    [JsonPropertyName("projectName")] public string ProjectName { get; set; } = "";
    [JsonPropertyName("model")] public string Model { get; set; } = "";
    [JsonPropertyName("totalTokens")] public long TotalTokens { get; set; }
    [JsonPropertyName("ctxPct")] public double CtxPct { get; set; }
    [JsonPropertyName("cacheHitPct")] public double CacheHitPct { get; set; }
    [JsonPropertyName("rounds")] public int Rounds { get; set; }
}

public static class Formatters
{
    public static string FormatTokens(long n)
    {
        if (n >= 1_000_000_000) return $"{n / 1_000_000_000.0:0.00}B";
        if (n >= 1_000_000) return $"{n / 1_000_000.0:0.00}M";
        if (n >= 1_000) return $"{n / 1_000.0:0.0}K";
        return n.ToString();
    }
}
