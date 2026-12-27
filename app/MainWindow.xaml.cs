using System.Drawing;
using System.IO;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace CodexDragonPet;

public partial class MainWindow : Window
{
    private readonly string _rootDir;
    private readonly bool _followCodex;
    private readonly DateTime _startedAt = DateTime.UtcNow;
    private bool _hasSeenCodex = false;
    private DateTime? _stoppedSince;
    private readonly PetPrefs _prefs;
    private readonly TelemetryClient _telemetry;
    private readonly SoundPlayerService _sound;
    private readonly BitmapImage[] _expressions = new BitmapImage[16];
    private readonly Dictionary<string, BitmapImage?> _customCache = new();
    private readonly Random _rng = new();

    private readonly DispatcherTimer _dockTimer = new();
    private readonly DispatcherTimer _telemetryTimer = new();
    private readonly DispatcherTimer _animTimer = new();

    private NotifyIcon? _trayIcon;
    private TelemetryCardWindow? _cardWindow;
    private DailyTokensWindow? _dailyWindow;
    private SettingsWindow? _settingsWindow;

    private System.Windows.Input.Cursor? _grabCursor;
    private System.Windows.Input.Cursor? _grabbingCursor;

    private SnapshotResponse? _snapshot;
    private int _bubbleStage = 0; // 0=hidden, 1=quota bars, 2=dialogue, 3=turn-end summary
    private DateTime _bubbleHideAt = DateTime.MaxValue;
    private bool _bubbleHovering = false;
    private TimeSpan _remainingHideSpan = TimeSpan.Zero;

    private int _currentExprIndex = 1;
    private int _prevPokeExpr = -1;
    private DateTime _pokeExprUntil = DateTime.MinValue;
    private DateTime _comboUntil = DateTime.MinValue;
    private int _rapidPokeCount = 0;
    private DateTime _lastPokeAt = DateTime.MinValue;

    // Turn tracking for automatic turn-end cost broadcast
    private bool _wasThinking = false;
    private string _thinkingSessionId = "";
    private long _turnStartTokens = 0;
    private double? _turnStart5hUsed = null;
    private double _breathPhase = 0;
    private int _thinkToggle = 0;

    // Drag tracking
    private System.Windows.Point? _dragStartScreen;
    private double _dragStartLeft;
    private double _dragStartTop;
    private bool _isDragging = false;
    private Rect _dockArea;
    private bool _pollingBusy = false;

    private static readonly string[] DragonDialogues =
    {
        "你来啦，今天白璃值班～",
        "我在呢，慢慢说。",
        "嘿嘿，再摸一会儿嘛。",
        "刚才想到一个好主意……咦？",
        "再戳，尾巴要扫到键盘啦！",
        "我们先歇一小会儿吧。",
        "让我想想……",
        "伸个懒腰，休息一下吧。",
        "耳朵也跟着动了一下！",
        "再睡五分钟，龙角借你挂耳机。",
        "这回缓存命中了 {cache_hit}%。",
        "别盯着看嘛，龙龙也会害羞。",
        "喝口水吧，我也捧杯热茶。",
        "抱抱～翅膀也给你盖上。",
        "星星眼准备好啦！",
        "白璃在认真听。"
    };

    private static readonly int[] PokeExprPool = { 0, 2, 4, 7, 8, 10, 11, 12, 14 };

    public MainWindow(string rootDir, bool followCodex = false)
    {
        InitializeComponent();
        _rootDir = rootDir;
        _followCodex = followCodex;
        _prefs = PetPrefs.Load();
        _telemetry = new TelemetryClient(rootDir);
        _sound = new SoundPlayerService(rootDir);

        LoadAssets();
        ApplyVisualPrefs();
        SetupTrayIcon();

        _dockTimer.Interval = TimeSpan.FromMilliseconds(90);
        _dockTimer.Tick += (_, _) => UpdateDockPosition();

        _telemetryTimer.Interval = TimeSpan.FromSeconds(2);
        _telemetryTimer.Tick += async (_, _) => await RefreshTelemetryAsync();

        _animTimer.Interval = TimeSpan.FromMilliseconds(120);
        _animTimer.Tick += (_, _) => TickAnimationAndTimers();
    }

    private void LoadAssets()
    {
        var exprDir = Path.Combine(_rootDir, "assets", "expressions");
        for (int i = 0; i < 16; i++)
        {
            var p = Path.Combine(exprDir, $"expression-{i:D2}.png");
            var bmp = LoadBitmapFrozen(p);
            if (bmp != null) _expressions[i] = bmp;
        }

        var grabPath = Path.Combine(_rootDir, "assets", "cursors", "grab.cur");
        var grabbingPath = Path.Combine(_rootDir, "assets", "cursors", "grabbing.cur");
        if (File.Exists(grabPath)) _grabCursor = new System.Windows.Input.Cursor(grabPath);
        if (File.Exists(grabbingPath)) _grabbingCursor = new System.Windows.Input.Cursor(grabbingPath);
        PetImage.Cursor = _grabCursor ?? System.Windows.Input.Cursors.Hand;

        ReloadCustomFrames();
    }

    private void ReloadCustomFrames()
    {
        _customCache.Clear();
        foreach (var kv in _prefs.CustomFrames)
        {
            if (!string.IsNullOrWhiteSpace(kv.Value) && File.Exists(kv.Value))
            {
                _customCache[kv.Key] = LoadBitmapFrozen(kv.Value);
            }
        }
    }

    private static BitmapImage? LoadBitmapFrozen(string path)
    {
        if (!File.Exists(path)) return null;
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.UriSource = new Uri(path, UriKind.Absolute);
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch
        {
            return null;
        }
    }

    private void SetupTrayIcon()
    {
        try
        {
            var iconPath = Path.Combine(_rootDir, "assets", "pet-icon.png");
            Icon trayIco = SystemIcons.Application;
            if (File.Exists(iconPath))
            {
                using var bmp = new Bitmap(iconPath);
                var hIcon = bmp.GetHicon();
                trayIco = System.Drawing.Icon.FromHandle(hIcon);
            }

            var menu = new ContextMenuStrip();
            var follow = new ToolStripMenuItem("跟随 Codex 窗口");
            menu.Opening += (_,_) => follow.Checked = _prefs.FollowWindow;
            follow.Click += (_,_) => {
                _prefs.FollowWindow = !_prefs.FollowWindow;
                _prefs.Save();
                _cardWindow?.Close();
                ApplyVisualPrefs();
            };
            menu.Items.Add(follow);
            menu.Items.Add("🐉 显示额度气泡", null, (_, _) => Dispatcher.Invoke(() => ShowQuotaBubble()));
            menu.Items.Add("📅 每日 Token 统计", null, (_, _) => Dispatcher.Invoke(() => OpenDailyWindow()));
            menu.Items.Add("⚙️ 挂件设置", null, (_, _) => Dispatcher.Invoke(() => OpenSettingsWindow()));
            menu.Items.Add("❌ 退出桌宠", null, (_, _) => Dispatcher.Invoke(() => Close()));

            _trayIcon = new NotifyIcon
            {
                Icon = trayIco,
                Text = "白璃桌宠",
                Visible = true,
                ContextMenuStrip = menu
            };
            _trayIcon.DoubleClick += (_, _) => Dispatcher.Invoke(() =>
            {
                if (!IsVisible || WindowState == WindowState.Minimized) return;
                ShowQuotaBubble();
            });
        }
        catch { }
    }

    public async void Start()
    {
        var hwnd = new WindowInteropHelper(this).EnsureHandle();
        NativeWin32.HideFromAltTab(hwnd);

        UpdateDockPosition();
        _dockTimer.Start();
        _animTimer.Start();

        await RefreshTelemetryAsync();
        _telemetryTimer.Start();
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _dockTimer.Stop();
        _telemetryTimer.Stop();
        _animTimer.Stop();
        try { _cardWindow?.Close(); } catch { }
        try { _dailyWindow?.Close(); } catch { }
        try { _settingsWindow?.Close(); } catch { }
        if (_trayIcon != null)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            _trayIcon = null;
        }
        _telemetry.Dispose();
    }

    private void ApplyVisualPrefs()
    {
        ReloadCustomFrames();
        PetImage.Width = _prefs.Size;
        PetImage.Height = _prefs.Size;
        PetImage.Opacity = _prefs.Opacity;
        PetScale.CenterX = _prefs.Size / 2.0;
        PetScale.CenterY = _prefs.Size;

        Height = Math.Max(310, _prefs.Size + 176);
        Width = Math.Max(292, _prefs.Size + 40);

        bool alignLeft = _prefs.DockCorner.EndsWith("left", StringComparison.OrdinalIgnoreCase);
        PetHost.HorizontalAlignment = alignLeft ? System.Windows.HorizontalAlignment.Left : System.Windows.HorizontalAlignment.Right;
        bool top = _prefs.DockCorner.StartsWith("top");
        PetHost.Margin = new Thickness(12, 10, 12, 10);
        PetHost.VerticalAlignment = top ? VerticalAlignment.Top : VerticalAlignment.Bottom;
        BubbleBorder.VerticalAlignment = top ? VerticalAlignment.Top : VerticalAlignment.Bottom;
        System.Windows.Controls.Grid.SetRow(PetHost, top ? 0 : 1);
        System.Windows.Controls.Grid.SetRow(BubbleBorder, top ? 1 : 0);
        RootGrid.RowDefinitions[0].Height = new GridLength(top ? Height - 156 : 156);

        UpdateSpriteVisual();
        UpdateDockPosition();
    }

    private Rect WorkArea(Screen screen)
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        var r = screen.WorkingArea;
        return new Rect(r.Left / dpi.DpiScaleX, r.Top / dpi.DpiScaleY,
                        r.Width / dpi.DpiScaleX, r.Height / dpi.DpiScaleY);
    }

    private void HideWithPanels(IntPtr pet)
    {
        NativeWin32.ShowOwnedPopups(pet, false);
        Hide();
    }

    private void UpdateDockPosition()
    {
        var pet = new WindowInteropHelper(this).Handle;
        if (pet == 0) return;
        if (!_prefs.FollowWindow)
        {
            _stoppedSince = null;
            if (NativeWin32.IsIconic(pet)) WindowState = WindowState.Normal;
            var screen = Screen.AllScreens.FirstOrDefault(s => s.DeviceName == _prefs.DesktopScreen) ?? Screen.PrimaryScreen!;
            _dockArea = WorkArea(screen);
            if (!_dragStartScreen.HasValue)
            {
                var point = Docking.Position(_dockArea, Width, Height, _prefs.DockCorner);
                Left = point.X;
                Top = point.Y;
            }
            Topmost = true;
            if (!IsVisible) Show();
            return;
        }
        Topmost = false;
        var codex = NativeWin32.FindCodexWindow();
        if (codex.State == HostState.Stopped)
        {
            if (_followCodex)
            {
                var now = DateTime.UtcNow;
                _stoppedSince ??= now;
                if ((_hasSeenCodex && (now - _stoppedSince.Value).TotalSeconds >= 8) ||
                    (!_hasSeenCodex && (now - _startedAt).TotalSeconds >= 45))
                {
                    Close();
                    return;
                }
            }
        }
        else
        {
            _hasSeenCodex = true;
            _stoppedSince = null;
        }
        if (codex.State is HostState.Stopped or HostState.Pending)
        {
            if (!IsVisible) Show();
            var fallback = WorkArea(Screen.PrimaryScreen!);
            _dockArea = fallback;
            var posWait = Docking.Position(fallback, Width, Height, _prefs.DockCorner);
            Left = posWait.X;
            Top = posWait.Y;
            return;
        }
        if (codex.State != HostState.Visible)
        {
            if (_dragStartScreen.HasValue)
            {
                _dragStartScreen = null;
                _isDragging = false;
                PetImage.ReleaseMouseCapture();
            }
            if (codex.State == HostState.Minimized && IsVisible)
                NativeWin32.SyncLayer(pet, codex.Handle, true);
            else if (IsVisible) HideWithPanels(pet);
            return;
        }
        if (_isDragging) return;
        var r = codex.Rect;
        var dpi = VisualTreeHelper.GetDpi(this);
        _dockArea = new Rect(r.Left / dpi.DpiScaleX, r.Top / dpi.DpiScaleY,
                             r.Width / dpi.DpiScaleX, r.Height / dpi.DpiScaleY);
        _dockArea.Intersect(WorkArea(Screen.FromHandle(codex.Handle)));
        if (_dockArea.Width < _prefs.Size + 24 || _dockArea.Height < _prefs.Size + 20)
        {
            HideWithPanels(pet);
            return;
        }
        var pos = Docking.Position(_dockArea, Width, Height, _prefs.DockCorner);
        if (Left != pos.X) Left = pos.X;
        if (Top != pos.Y) Top = pos.Y;
        if (!IsVisible)
        {
            Show();
            NativeWin32.ShowOwnedPopups(pet, true);
        }
        NativeWin32.SyncLayer(pet, codex.Handle, false);
    }

    private async Task RefreshTelemetryAsync(bool force=false)
    {
        if (_pollingBusy) return;
        _pollingBusy = true;
        try
        {
            var snap = await _telemetry.GetSnapshotAsync(force);
            if (snap == null || !snap.Ok) return;

            var prevThinking = _wasThinking;
            var curSession = snap.Session;
            bool nowThinking = curSession?.IsThinking == true;

            if (!prevThinking && nowThinking && curSession != null)
            {
                _thinkingSessionId = curSession.Id;
                _turnStartTokens = curSession.TotalTokens;
                _turnStart5hUsed = snap.Quota?.Primary?.UsedPct;
            }
            else if (prevThinking && !nowThinking && curSession != null)
            {
                // Turn just completed!
                if (_prefs.CompletionEasterEgg)
                {
                    _comboUntil = DateTime.UtcNow.AddSeconds(4);
                }
                if (_prefs.TurnCostBubble)
                {
                    long deltaTok = curSession.Id == _thinkingSessionId
                        ? Math.Max(0, curSession.TotalTokens - _turnStartTokens)
                        : 0;
                    double delta5h = (snap.Quota?.Primary != null && _turnStart5hUsed.HasValue)
                        ? Math.Max(0, Math.Round((snap.Quota.Primary.UsedPct - _turnStart5hUsed.Value) * 10) / 10)
                        : 0;
                    ShowTurnEndBubble(snap, deltaTok, delta5h);
                }
            }

            _wasThinking = nowThinking;
            _snapshot = snap;

            if (_bubbleStage == 1 && BubbleBorder.Visibility == Visibility.Visible)
            {
                RenderQuotaBubbleContent();
            }
            if (_cardWindow != null && _cardWindow.IsVisible)
            {
                _cardWindow.UpdateSnapshot(_snapshot);
            }
            UpdateSpriteVisual();
        }
        finally
        {
            _pollingBusy = false;
        }
    }

    private void TickAnimationAndTimers()
    {
        // Breathing / thinking bob
        _breathPhase += _wasThinking ? 0.42 : 0.14;
        double amp = _wasThinking ? 3.2 : 1.6;
        PetTranslate.Y = Math.Sin(_breathPhase) * amp;

        if (_wasThinking)
        {
            _thinkToggle++;
            if (_thinkToggle % 18 == 0) UpdateSpriteVisual();
        }

        // Revert temporary poke / combo expression
        var now = DateTime.UtcNow;
        if (_pokeExprUntil != DateTime.MinValue && now >= _pokeExprUntil)
        {
            _pokeExprUntil = DateTime.MinValue;
            UpdateSpriteVisual();
        }
        if (_comboUntil != DateTime.MinValue && now >= _comboUntil)
        {
            _comboUntil = DateTime.MinValue;
            UpdateSpriteVisual();
        }

        // Bubble auto-hide (pauses while hovered)
        if (BubbleBorder.Visibility == Visibility.Visible && !_bubbleHovering && _bubbleHideAt != DateTime.MaxValue && now >= _bubbleHideAt)
        {
            HideBubble();
        }
    }

    private void UpdateSpriteVisual()
    {
        var now = DateTime.UtcNow;
        string stateKey = "idle";
        int exprIdx = 1;
        string pillText = "";

        if (now < _comboUntil)
        {
            stateKey = "grin";
            exprIdx = 14; // Starry eyes!
            pillText = "✨ 好耶！";
        }
        else if (now < _pokeExprUntil)
        {
            stateKey = "poke";
            exprIdx = _currentExprIndex;
        }
        else if (_wasThinking)
        {
            stateKey = "thinking";
            exprIdx = ((_thinkToggle / 18) % 2 == 0) ? 6 : 3; // chin-rest thinking / ? wondering
            pillText = "思考中…";
        }
        else if ((_snapshot?.Balance?.Percent ?? _snapshot?.Quota?.Primary?.RemainPct) <= 10)
        {
            stateKey = "wait";
            exprIdx = 5; // crying low quota!
            pillText = "额度告急";
        }
        else if ((_snapshot?.Balance?.Percent ?? _snapshot?.Quota?.Primary?.RemainPct) <= 20)
        {
            stateKey = "wait";
            exprIdx = 8; // ! alert
            pillText = "额度偏低";
        }
        else if (_snapshot != null && _snapshot.IdleMinutes >= 8)
        {
            stateKey = "idle";
            exprIdx = 9; // sleeping with plushie Zzz
        }
        else
        {
            stateKey = "idle";
            exprIdx = 1; // calm default dragon girl
        }

        if (_customCache.TryGetValue(stateKey, out var customBmp) && customBmp != null)
        {
            PetImage.Source = customBmp;
        }
        else if (exprIdx >= 0 && exprIdx < _expressions.Length && _expressions[exprIdx] != null)
        {
            PetImage.Source = _expressions[exprIdx];
        }

        if (!string.IsNullOrEmpty(pillText))
        {
            StatePillText.Text = pillText;
            StatePill.Visibility = Visibility.Visible;
        }
        else
        {
            StatePill.Visibility = Visibility.Collapsed;
        }
    }

    // ---- Bubble logic (3-stage cycle + turn-end broadcast) ----

    private void ShowQuotaBubble()
    {
        _bubbleStage = 1;
        RenderQuotaBubbleContent();
        BubbleQuotaPanel.Visibility = Visibility.Visible;
        BubbleTextPanel.Visibility = Visibility.Collapsed;
        BubbleBorder.BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(196, 181, 253));
        BubbleBorder.Visibility = Visibility.Visible;
        ScheduleBubbleAutoHide(_prefs.BubbleAutoHideSec);
    }

    private void RenderQuotaBubbleContent()
    {
        const double barW = 240.0;
        var s = _snapshot?.Session;
        var q = _snapshot?.Quota;

        var planStr = _snapshot?.Balance is BalanceInfo info ? $" · {info.Name}" : string.IsNullOrWhiteSpace(q?.PlanType) ? "" : $" · {q.PlanType.ToUpperInvariant()}";
        BblModelBadge.Text = $"{(s?.Model ?? "Codex")}{planStr}";

        if (q?.Primary != null)
        {
            Bbl5hText.Text = $"{q.Primary.RemainPct:0.0}% ({q.Primary.ResetCountdown})";
            Bbl5hBar.Width = barW * Math.Clamp(q.Primary.RemainPct / 100.0, 0, 1);
            Bbl5hBar.Background = PickBarBrush(q.Primary.RemainPct);
        }
        else
        {
            Bbl5hText.Text = "暂无数据";
            Bbl5hBar.Width = 0;
        }

        if (q?.Secondary != null)
        {
            BblWeekText.Text = $"{q.Secondary.RemainPct:0.0}% ({q.Secondary.ResetCountdown})";
            BblWeekBar.Width = barW * Math.Clamp(q.Secondary.RemainPct / 100.0, 0, 1);
            BblWeekBar.Background = PickBarBrush(q.Secondary.RemainPct);
        }
        else
        {
            BblWeekText.Text = "暂无数据";
            BblWeekBar.Width = 0;
        }

        BblBalancePanel.Visibility = _snapshot?.Balance == null ? Visibility.Collapsed : Visibility.Visible;
        BblOfficialQuotaPanel.Visibility = _snapshot?.Balance == null ? Visibility.Visible : Visibility.Collapsed;
        if (_snapshot?.Balance is BalanceInfo r)
        {
            BblBalanceText.Text = r.Text + (r.Today == null ? "" : $" · 今日 {r.Today}");
        }
        if (s != null && s.CtxMax > 0)
        {
            BblCtxText.Text = $"{s.CtxPct:0.0}% ({Formatters.FormatTokens(s.CtxUsed)}/{Formatters.FormatTokens(s.CtxMax)})";
            BblCtxBar.Width = barW * Math.Clamp(s.CtxPct / 100.0, 0, 1);
            BblCtxBar.Background = s.CtxPct >= 80
                ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(244, 63, 94))
                : new SolidColorBrush(System.Windows.Media.Color.FromRgb(56, 189, 248));
        }
        else
        {
            BblCtxText.Text = "--";
            BblCtxBar.Width = 0;
        }

        var totTxt = s != null ? Formatters.FormatTokens(s.TotalTokens) : "--";
        var cacheTxt = s != null ? $"{s.CacheHitPct:0.0}%" : "--";
        var todayTxt = _snapshot?.Today != null ? Formatters.FormatTokens(_snapshot.Today.Total) : "--";
        BblFootStats.Text = $"本会话 {totTxt} · 缓存 {cacheTxt} · 今日 {todayTxt}";
    }

    private void ShowDialogueBubble(int exprIdx)
    {
        _bubbleStage = 2;
        var pool = new List<string>(DragonDialogues);
        if (_prefs.CustomDialogues.Count > 0) pool.AddRange(_prefs.CustomDialogues);

        string line;
        if (_prefs.CustomDialogues.Count > 0 && _rng.Next(100) < 40)
        {
            line = _prefs.CustomDialogues[_rng.Next(_prefs.CustomDialogues.Count)];
        }
        else
        {
            line = DragonDialogues[exprIdx % DragonDialogues.Length];
        }

        BblTextTitle.Text = "🐉 白璃";
        BblTextHint.Text = "再点收起";
        BblMessageText.Text = InterpolateLine(line);
        BubbleQuotaPanel.Visibility = Visibility.Collapsed;
        BubbleTextPanel.Visibility = Visibility.Visible;
        BubbleBorder.BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(196, 181, 253));
        BubbleBorder.Visibility = Visibility.Visible;
        ScheduleBubbleAutoHide(_prefs.BubbleAutoHideSec);
    }

    private void ShowTurnEndBubble(SnapshotResponse snap, long deltaTok, double delta5h)
    {
        _bubbleStage = 3;
        var q5 = snap.Quota?.Primary;
        var q5Txt = snap.Balance?.Text ?? (q5 != null ? $"5h 剩 {q5.RemainPct:0.0}% ({q5.ResetCountdown})" : "5h 额度待刷新");
        var delta5hTxt = delta5h > 0 ? $" · 本轮 5h -{delta5h:0.0}%" : "";
        var tokTxt = deltaTok > 0 ? $"本轮 +{Formatters.FormatTokens(deltaTok)} Token" : $"本会话累计 {Formatters.FormatTokens(snap.Session?.TotalTokens ?? 0)}";

        BblTextTitle.Text = "✨ 本轮对话完成！";
        BblTextHint.Text = "10s 自动收起";
        BblMessageText.Text = $"{tokTxt}{delta5hTxt}\n{q5Txt} · 上下文 {snap.Session?.CtxPct ?? 0:0.0}%";
        BubbleQuotaPanel.Visibility = Visibility.Collapsed;
        BubbleTextPanel.Visibility = Visibility.Visible;
        BubbleBorder.BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(52, 211, 153));
        BubbleBorder.Visibility = Visibility.Visible;
        ScheduleBubbleAutoHide(10);
    }

    private string InterpolateLine(string raw)
    {
        var q = _snapshot?.Quota;
        var s = _snapshot?.Session;
        return raw
            .Replace("{quota_5h}", q?.Primary != null ? $"{q.Primary.RemainPct:0.0}" : "--")
            .Replace("{quota_week}", q?.Secondary != null ? $"{q.Secondary.RemainPct:0.0}" : "--")
            .Replace("{ctx_pct}", s != null ? $"{s.CtxPct:0.0}" : "--")
            .Replace("{ctx_used}", s != null ? Formatters.FormatTokens(s.CtxUsed) : "--")
            .Replace("{ctx_max}", s != null ? Formatters.FormatTokens(s.CtxMax) : "--")
            .Replace("{tokens}", s != null ? Formatters.FormatTokens(s.TotalTokens) : "--")
            .Replace("{cache_hit}", s != null ? $"{s.CacheHitPct:0.0}" : "--")
            .Replace("{model}", s?.Model ?? "Codex");
    }

    private void ScheduleBubbleAutoHide(int seconds)
    {
        if (seconds <= 0)
        {
            _bubbleHideAt = DateTime.MaxValue;
            _remainingHideSpan = TimeSpan.Zero;
        }
        else
        {
            _remainingHideSpan = TimeSpan.FromSeconds(seconds);
            _bubbleHideAt = DateTime.UtcNow.Add(_remainingHideSpan);
        }
    }

    private void HideBubble()
    {
        _bubbleStage = 0;
        _bubbleHideAt = DateTime.MaxValue;
        BubbleBorder.Visibility = Visibility.Collapsed;
    }

    private static SolidColorBrush PickBarBrush(double remainPct)
    {
        if (remainPct <= 15) return new SolidColorBrush(System.Windows.Media.Color.FromRgb(225, 29, 72));
        if (remainPct <= 40) return new SolidColorBrush(System.Windows.Media.Color.FromRgb(217, 119, 6));
        return new SolidColorBrush(System.Windows.Media.Color.FromRgb(16, 185, 129));
    }

    // ---- Mouse interactions ----

    private void OnBubbleMouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        _bubbleHovering = true;
        if (_bubbleHideAt != DateTime.MaxValue)
        {
            var left = _bubbleHideAt - DateTime.UtcNow;
            _remainingHideSpan = left > TimeSpan.FromSeconds(1) ? left : TimeSpan.FromSeconds(2);
        }
    }

    private void OnBubbleMouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        _bubbleHovering = false;
        if (_remainingHideSpan > TimeSpan.Zero && _bubbleStage > 0)
        {
            _bubbleHideAt = DateTime.UtcNow.Add(_remainingHideSpan);
        }
    }

    private void OnBubbleClick(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (_bubbleStage == 1)
        {
            int nextExpr = PickNextPokeExpression();
            _currentExprIndex = nextExpr;
            _pokeExprUntil = DateTime.UtcNow.AddSeconds(4);
            UpdateSpriteVisual();
            ShowDialogueBubble(nextExpr);
        }
        else
        {
            HideBubble();
        }
    }

    private void OnPetLeftDown(object sender, MouseButtonEventArgs e)
    {
        _dragStartScreen = PointToScreen(e.GetPosition(this));
        _dragStartLeft = Left;
        _dragStartTop = Top;
        _isDragging = false;
        PetImage.CaptureMouse();

        PetScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        PetScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        PetScale.ScaleX = 1.07;
        PetScale.ScaleY = 0.88;
        _sound.PlayPoke(_prefs.SoundSet, _prefs.Volume, isRelease: false);
    }

    private void OnPetMouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_dragStartScreen.HasValue) return;
        var curScreen = PointToScreen(e.GetPosition(this));
        var dpi = VisualTreeHelper.GetDpi(this);
        double dx = (curScreen.X - _dragStartScreen.Value.X) / (dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1.0);
        double dy = (curScreen.Y - _dragStartScreen.Value.Y) / (dpi.DpiScaleY > 0 ? dpi.DpiScaleY : 1.0);

        if (!_isDragging && Math.Abs(dx) + Math.Abs(dy) < 6) return;
        if (!_isDragging)
        {
            HideBubble();
            _isDragging = true;
            PetScale.ScaleX = 1;
            PetScale.ScaleY = 1;
            PetImage.Cursor = _grabbingCursor ?? System.Windows.Input.Cursors.SizeAll;
        }

        var origin = PetHost.TranslatePoint(new System.Windows.Point(), this);
        Left = Docking.Limit(_dragStartLeft + dx + origin.X, _dockArea.Left, _dockArea.Right, _prefs.Size) - origin.X;
        Top = Docking.Limit(_dragStartTop + dy + origin.Y, _dockArea.Top, _dockArea.Bottom, _prefs.Size) - origin.Y;
    }

    private void OnPetLeftUp(object sender, MouseButtonEventArgs e)
    {
        if (!_dragStartScreen.HasValue) return;
        PetImage.ReleaseMouseCapture();
        PetImage.Cursor = _grabCursor ?? System.Windows.Input.Cursors.Hand;
        _dragStartScreen = null;

        if (_isDragging)
        {
            _isDragging = false;
            SaveDraggedPosition();
            return;
        }

        // Q-bounce spring release
        var ease = new ElasticEase { EasingMode = EasingMode.EaseOut, Oscillations = 2, Springiness = 5 };
        var dur = new Duration(TimeSpan.FromMilliseconds(420));
        PetScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.07, 1.0, dur) { EasingFunction = ease });
        PetScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.88, 1.0, dur) { EasingFunction = ease });

        var now = DateTime.UtcNow;
        if ((now - _lastPokeAt).TotalSeconds <= 1.2) _rapidPokeCount++;
        else _rapidPokeCount = 1;
        _lastPokeAt = now;

        _prefs.PatCount++;
        _prefs.Save();

        if (_prefs.CompletionEasterEgg && _rapidPokeCount >= 3)
        {
            _rapidPokeCount = 0;
            _comboUntil = now.AddSeconds(3.5);
            _sound.PlayCombo(_prefs.SoundSet, _prefs.Volume);
        }
        else
        {
            _sound.PlayPoke(_prefs.SoundSet, _prefs.Volume, isRelease: true);
        }

        int expr = PickNextPokeExpression();
        _currentExprIndex = expr;
        _pokeExprUntil = now.AddSeconds(4);
        UpdateSpriteVisual();

        // 3-stage cycle: Hidden/TurnEnd -> Quota Bars -> Dragon Dialogue -> Hidden
        if (_bubbleStage == 0 || _bubbleStage == 3)
        {
            ShowQuotaBubble();
            _ = RefreshTelemetryAsync();
        }
        else if (_bubbleStage == 1)
        {
            ShowDialogueBubble(expr);
        }
        else
        {
            HideBubble();
        }
    }

    private void OnPetMouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (_dragStartScreen.HasValue) return;
        PetScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        PetScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        PetScale.ScaleX = 1;
        PetScale.ScaleY = 1;
    }

    private void SaveDraggedPosition()
    {
        var center = PetHost.TranslatePoint(new System.Windows.Point(_prefs.Size / 2.0, _prefs.Size / 2.0), this);
        _prefs.DockCorner = Docking.Nearest(_dockArea, Left + center.X, Top + center.Y);
        _prefs.Save();
        ApplyVisualPrefs();
    }

    private int PickNextPokeExpression()
    {
        var cands = PokeExprPool.Where(i => i != _currentExprIndex && i != _prevPokeExpr).ToArray();
        _prevPokeExpr = _currentExprIndex;
        return cands[_rng.Next(cands.Length)];
    }

    private void OnPetRightUp(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        OpenTelemetryCard();
    }

    private void OpenTelemetryCard()
    {
        try { _cardWindow?.Close(); } catch { }
        _cardWindow = new TelemetryCardWindow(
            _snapshot,
            _prefs,
            _rootDir,
            ApplyVisualPrefs,
            OpenDailyWindow,
            OpenSettingsWindow,
            () => RefreshTelemetryAsync(true),
            () => Close());

        var card = _cardWindow;
        card.SizeChanged += (_, _) =>
        {
            var wa = WorkArea(Screen.FromHandle(new WindowInteropHelper(this).Handle));
            card.MaxHeight = wa.Height;
            card.Left = Docking.Limit(Left + Width / 2 - card.ActualWidth / 2, wa.Left, wa.Right, card.ActualWidth);
            card.Top = Docking.Limit(Top + Height / 2 - card.ActualHeight / 2, wa.Top, wa.Bottom, card.ActualHeight);
        };
        card.Owner = this;
        card.Show();
        _ = RefreshTelemetryAsync();
    }

    private async void OpenDailyWindow()
    {
        var daily = await _telemetry.GetDailyAsync(126);
        if (!IsVisible || WindowState == WindowState.Minimized || daily == null || !daily.Ok) return;
        try { _dailyWindow?.Close(); } catch { }
        _dailyWindow = new DailyTokensWindow(daily);
        _dailyWindow.Owner = this;
        _dailyWindow.ShowActivated = false;
        _dailyWindow.Show();
    }

    private void OpenSettingsWindow()
    {
        if (!IsVisible || WindowState == WindowState.Minimized) return;
        if (_settingsWindow != null && _settingsWindow.IsVisible)
        {
            _settingsWindow.Activate();
            return;
        }
        _settingsWindow = new SettingsWindow(_prefs, _rootDir, _sound, ApplyVisualPrefs);
        _settingsWindow.Owner = this;
        _settingsWindow.Show();
    }
}

