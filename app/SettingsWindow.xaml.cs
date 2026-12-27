using System.Windows;
using System.Windows.Controls;

namespace CodexDragonPet;

public partial class SettingsWindow : Window
{
    private readonly PetPrefs _prefs;
    private readonly string _rootDir;
    private readonly SoundPlayerService _sound;
    private readonly Action _onChanged;
    private bool _loading = true;
    private void ToggleClose(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _prefs.CloseWithCodex = ChkClose.IsChecked == true;
        _prefs.Save();
    }

    public SettingsWindow(PetPrefs prefs, string rootDir, SoundPlayerService sound, Action onChanged)
    {
        InitializeComponent();
        _prefs = prefs;
        _rootDir = rootDir;
        _sound = sound;
        _onChanged = onChanged;
        LoadFromPrefs();
        _loading = false;
    }

    private void LoadFromPrefs()
    {
        SldSize.Value = _prefs.Size;
        TxtSizeVal.Text = $"{_prefs.Size}px";
        SldOpacity.Value = Math.Round(_prefs.Opacity * 100);
        TxtOpacityVal.Text = $"{Math.Round(_prefs.Opacity * 100)}%";
        SldVolume.Value = Math.Round(_prefs.Volume * 100);
        TxtVolVal.Text = $"{Math.Round(_prefs.Volume * 100)}%";

        SelectByTag(CmbCorner, _prefs.DockCorner);
        SelectByTag(CmbAutoHide, _prefs.BubbleAutoHideSec.ToString());
        SelectByTag(CmbSound, _prefs.SoundSet);

        ChkClose.IsChecked = _prefs.CloseWithCodex;
        ChkAutoStart.IsChecked = App.IsAutoStartEnabled();
        ChkTurnCost.IsChecked = _prefs.TurnCostBubble;
        ChkEasterEgg.IsChecked = _prefs.CompletionEasterEgg;

        RefreshDialoguesList();
        RefreshCustomFramesText();
    }

    private static void SelectByTag(System.Windows.Controls.ComboBox cmb, string tag)
    {
        foreach (ComboBoxItem item in cmb.Items)
        {
            if (string.Equals(item.Tag?.ToString(), tag, StringComparison.OrdinalIgnoreCase))
            {
                cmb.SelectedItem = item;
                return;
            }
        }
        if (cmb.Items.Count > 0) cmb.SelectedIndex = 0;
    }

    private void OnLiveSettingChanged(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _prefs.Size = (int)Math.Round(SldSize.Value);
        TxtSizeVal.Text = $"{_prefs.Size}px";
        _prefs.Opacity = Math.Round(SldOpacity.Value) / 100.0;
        TxtOpacityVal.Text = $"{Math.Round(SldOpacity.Value)}%";
        _prefs.Volume = Math.Round(SldVolume.Value) / 100.0;
        TxtVolVal.Text = $"{Math.Round(SldVolume.Value)}%";

        if (CmbCorner.SelectedItem is ComboBoxItem ci && ci.Tag is string corner) _prefs.DockCorner = corner;
        if (CmbAutoHide.SelectedItem is ComboBoxItem ai && int.TryParse(ai.Tag?.ToString(), out int sec)) _prefs.BubbleAutoHideSec = sec;
        if (CmbSound.SelectedItem is ComboBoxItem si && si.Tag is string snd) _prefs.SoundSet = snd;

        _prefs.TurnCostBubble = ChkTurnCost.IsChecked == true;
        _prefs.CompletionEasterEgg = ChkEasterEgg.IsChecked == true;

        _prefs.Save();
        _onChanged();
    }

    private void OnAutoStartChanged(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        App.SetAutoStart(ChkAutoStart.IsChecked == true, _rootDir);
        _onChanged();
    }

    private void OnTestSoundClick(object sender, RoutedEventArgs e)
    {
        _sound.PlayPoke(_prefs.SoundSet, _prefs.Volume, true);
    }

    private void RefreshDialoguesList()
    {
        LstDialogues.ItemsSource = null;
        LstDialogues.ItemsSource = _prefs.CustomDialogues.ToList();
    }

    private void OnAddDialogueClick(object sender, RoutedEventArgs e)
    {
        var txt = (TxtNewDialogue.Text ?? "").Trim();
        if (string.IsNullOrEmpty(txt)) return;
        if (!_prefs.CustomDialogues.Contains(txt))
        {
            _prefs.CustomDialogues.Add(txt);
            _prefs.Save();
            RefreshDialoguesList();
            _onChanged();
        }
        TxtNewDialogue.Clear();
    }

    private void OnRemoveDialogueClick(object sender, RoutedEventArgs e)
    {
        if (LstDialogues.SelectedItem is string s)
        {
            _prefs.CustomDialogues.Remove(s);
            _prefs.Save();
            RefreshDialoguesList();
            _onChanged();
        }
    }

    private void RefreshCustomFramesText()
    {
        var active = _prefs.CustomFrames.Where(kv => !string.IsNullOrWhiteSpace(kv.Value)).Select(kv => kv.Key).ToList();
        TxtCustomStatus.Text = active.Count == 0
            ? "当前状态：使用默认 16 帧白发龙娘全表情"
            : $"已自定义立绘槽位：{string.Join(", ", active)}";
    }

    private void OnPickFrameClick(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button btn || btn.Tag is not string key) return;
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = $"选择自定义立绘 ({key})",
            Filter = "图片文件|*.png;*.webp;*.jpg;*.jpeg;*.gif"
        };
        if (dlg.ShowDialog(this) == true)
        {
            _prefs.CustomFrames[key] = dlg.FileName;
            _prefs.Save();
            RefreshCustomFramesText();
            _onChanged();
        }
    }

    private void OnResetFramesClick(object sender, RoutedEventArgs e)
    {
        foreach (var k in _prefs.CustomFrames.Keys.ToList()) _prefs.CustomFrames[k] = "";
        _prefs.Save();
        RefreshCustomFramesText();
        _onChanged();
    }
}
