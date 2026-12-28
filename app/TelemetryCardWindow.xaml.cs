using System.Windows;
using System.Windows.Media;

namespace CodexDragonPet;

public partial class TelemetryCardWindow : Window
{
    private readonly PetPrefs _prefs;
    private readonly string _rootDir;
    private readonly Action _onPrefsChanged;
    private readonly Action _onOpenDaily;
    private readonly Action _onOpenSettings;
    private readonly Func<Task> _onRefresh;
    private readonly Action _onQuit;
    private bool _loading = true;
    private bool _allowCloseOnDeactivate = true;

    public TelemetryCardWindow(
        SnapshotResponse? snap,
        PetPrefs prefs,
        string rootDir,
        Action onPrefsChanged,
        Action onOpenDaily,
        Action onOpenSettings,
        Func<Task> onRefresh,
        Action onQuit)
    {
        InitializeComponent();
        _prefs = prefs;
        _rootDir = rootDir;
        _onPrefsChanged = onPrefsChanged;
        _onOpenDaily = onOpenDaily;
        _onOpenSettings = onOpenSettings;
        _onRefresh = onRefresh;
        _onQuit = onQuit;

        ChkAutoStart.IsChecked = App.IsAutoStartEnabled();
        TxtPatCount.Text = $"摸头 {_prefs.PatCount} 次";
        UpdateSnapshot(snap);
        FollowWindow.IsChecked = prefs.FollowWindow;
        ScreenChoice.IsEnabled = !prefs.FollowWindow;
        foreach (var screen in System.Windows.Forms.Screen.AllScreens.OrderByDescending(x=>x.Primary))
        {
            var item = new System.Windows.Controls.ComboBoxItem {
                Content = (screen.Primary ? "主屏" : "副屏") + " · " + screen.DeviceName.Split('\\').Last(),
                Tag = screen.DeviceName
            };
            ScreenChoice.Items.Add(item);
            if (screen.DeviceName == prefs.DesktopScreen) ScreenChoice.SelectedItem = item;
        }
        if(ScreenChoice.SelectedIndex < 0) ScreenChoice.SelectedIndex=0;
        _loading = false;
    }

    private void ChangeFollow(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _prefs.FollowWindow = FollowWindow.IsChecked == true;
        ScreenChoice.IsEnabled = !_prefs.FollowWindow;
        _prefs.Save();
        _onPrefsChanged();
    }

    private void ChangeScreen(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_loading || ScreenChoice.SelectedItem is not System.Windows.Controls.ComboBoxItem item) return;
        _prefs.DesktopScreen = (string)item.Tag;
        _prefs.Save();
        _onPrefsChanged();
    }

    public void UpdateSnapshot(SnapshotResponse? snap)
    {
        const double maxBarWidth = 282.0;
        var q = snap?.Quota;
        var s = snap?.Session;

        TxtPlanBadge.Text = string.IsNullOrWhiteSpace(q?.PlanType) ? "Codex" : q.PlanType.ToUpperInvariant();
        TxtSessionTitle.Text = s != null
            ? $"{s.ProjectName} · {s.Title}"
            : "暂无活跃会话（等待 Codex 对话）";

        if (q?.Primary != null)
        {
            Txt5hMeta.Text = $"剩 {q.Primary.RemainPct:0.0}% ({q.Primary.ResetCountdown})";
            Bar5h.Width = maxBarWidth * Math.Clamp(q.Primary.RemainPct / 100.0, 0, 1);
            Bar5h.Background = PickQuotaBrush(q.Primary.RemainPct);
            Txt5hMeta.Foreground = PickQuotaBrush(q.Primary.RemainPct);
        }
        else
        {
            Txt5hMeta.Text = "暂无数据";
            Bar5h.Width = 0;
        }

        if (q?.Secondary != null)
        {
            TxtWeekMeta.Text = $"剩 {q.Secondary.RemainPct:0.0}% ({q.Secondary.ResetCountdown})";
            BarWeek.Width = maxBarWidth * Math.Clamp(q.Secondary.RemainPct / 100.0, 0, 1);
            BarWeek.Background = PickQuotaBrush(q.Secondary.RemainPct);
        }
        else
        {
            TxtWeekMeta.Text = "暂无数据";
            BarWeek.Width = 0;
        }

        BalanceLabel.Text = "5 小时剩余";
        WeekLabel.Text = "每周剩余";
        BalancePanel.Visibility = snap?.Balance == null ? Visibility.Collapsed : Visibility.Visible;
        OfficialQuotaWindows.Visibility = snap?.Balance == null ? Visibility.Visible : Visibility.Collapsed;
        if (snap?.Balance is BalanceInfo r)
        {
            TxtPlanBadge.Text = r.Name;
            TxtBalanceProvider.Text = "余额  ";
            TxtBalanceAmount.Text = r.Text;
            ((FrameworkElement)BarBalance.Parent).Visibility = r.Percent == null ? Visibility.Collapsed : Visibility.Visible;
            BarBalance.Width = maxBarWidth * (r.Percent ?? 0) / 100;
            TxtBalanceMeta.Text = (r.Today == null ? "" : $"今日消费 {r.Today} · ") + $"检查 {DateTimeOffset.FromUnixTimeMilliseconds(r.CheckedAt).ToLocalTime():HH:mm} · 每两分钟自动查询";
        }
        if (s != null && s.CtxMax > 0)
        {
            TxtCtxMeta.Text = $"{s.CtxPct:0.0}% ({Formatters.FormatTokens(s.CtxUsed)} / {Formatters.FormatTokens(s.CtxMax)})";
            BarCtx.Width = maxBarWidth * Math.Clamp(s.CtxPct / 100.0, 0, 1);
            BarCtx.Background = s.CtxPct >= 80
                ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(244, 63, 94))
                : (s.CtxPct >= 55
                    ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(245, 158, 11))
                    : new SolidColorBrush(System.Windows.Media.Color.FromRgb(56, 189, 248)));
        }
        else
        {
            TxtCtxMeta.Text = "--";
            BarCtx.Width = 0;
        }

        TxtTotalTok.Text = s != null ? $"{Formatters.FormatTokens(s.TotalTokens)} ({s.Rounds} 轮)" : "--";
        TxtCacheHit.Text = s != null ? $"{s.CacheHitPct:0.0}%" : "--";
        TxtTodayTok.Text = snap?.Today != null ? $"{Formatters.FormatTokens(snap.Today.Total)} ({snap.Today.Sessions} 会话)" : "--";

        var modelTxt = s?.Model ?? "Codex";
        var credTxt = q?.Credits?.Unlimited == true ? "无限" : (q?.Credits?.Balance ?? "0");
        TxtModelCredits.Text = q?.Credits?.HasCredits != true ? modelTxt : $"{modelTxt} · 积分 {credTxt}";
        TxtPatCount.Text = $"摸头 {_prefs.PatCount} 次";
    }

    private static SolidColorBrush PickQuotaBrush(double remainPct)
    {
        if (remainPct <= 15) return new SolidColorBrush(System.Windows.Media.Color.FromRgb(225, 29, 72));
        if (remainPct <= 40) return new SolidColorBrush(System.Windows.Media.Color.FromRgb(217, 119, 6));
        return new SolidColorBrush(System.Windows.Media.Color.FromRgb(16, 185, 129));
    }

    private void OnToggleAutoStart(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        App.SetAutoStart(ChkAutoStart.IsChecked == true, _rootDir);
        _onPrefsChanged();
    }

    private void OnOptimize(object sender, RoutedEventArgs e)
    {
        _allowCloseOnDeactivate = false;
        Close();
        var window = System.Windows.Application.Current.Windows.OfType<PromptWindow>().FirstOrDefault();
        if (window == null) new PromptWindow { Owner = System.Windows.Application.Current.MainWindow }.Show();
        else { window.WindowState = WindowState.Normal; window.Activate(); }
    }

    private void OnCompare(object sender, RoutedEventArgs e)
    {
        _allowCloseOnDeactivate = false;
        Close();
        FingerprintWindow.Open();
    }

    private void OnDailyClick(object sender, RoutedEventArgs e)
    {
        _allowCloseOnDeactivate = false;
        Close();
        _onOpenDaily();
    }

    private void OnSettingsClick(object sender, RoutedEventArgs e)
    {
        _allowCloseOnDeactivate = false;
        Close();
        _onOpenSettings();
    }

    private void OnBalanceHelp(object sender, RoutedEventArgs e)
    {
        var doc = System.IO.Path.Combine(_rootDir, "Balance.txt");
        if (System.IO.File.Exists(doc))
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("notepad.exe") {ArgumentList={doc},UseShellExecute=false});
    }

    private async void OnRefreshClick(object sender, RoutedEventArgs e)
    {
        await _onRefresh();
    }

    private void OnQuitClick(object sender, RoutedEventArgs e)
    {
        _allowCloseOnDeactivate = false;
        Close();
        _onQuit();
    }

    private void OnWindowDeactivated(object sender, EventArgs e)
    {
        if (_allowCloseOnDeactivate)
        {
            try { Close(); } catch { }
        }
    }
}

