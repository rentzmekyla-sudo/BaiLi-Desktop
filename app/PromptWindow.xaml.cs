using System.Windows;

namespace CodexDragonPet;

public partial class PromptWindow : Window
{
    private Draft? _draft;
    private string? _written;
    private readonly CancellationTokenSource _closed = new();

    public PromptWindow() => InitializeComponent();

    private void OnClosed(object? sender, EventArgs e) => _closed.Cancel();

    private async void OnRead(object sender, RoutedEventArgs e)
    {
        ReadButton.IsEnabled = RunButton.IsEnabled = ApplyButton.IsEnabled = false;
        SourceBox.IsReadOnly = true;
        try
        {
            try { _draft = Draft.Read(); }
            catch (Exception)
            {
                await Task.Delay(400);
                if (!IsVisible) return;
                _draft = Draft.Read();
            }
            SourceBox.Text = _draft.Text;
            Status.Text = "开始优化会将上方草稿交给 Codex CLI，消耗模型额度。回填不会发送消息。";
        }
        catch (Exception)
        {
            _draft = null;
            Status.Text = "未能读取唯一的 Codex 草稿。可手动粘贴，优化后复制。";
        }
        finally
        {
            ReadButton.IsEnabled = RunButton.IsEnabled = true;
            SourceBox.IsReadOnly = false;
        }
    }

    private void SourceChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        PreviewBox.Clear();
        ApplyButton.IsEnabled = false;
    }

    private async void OnRun(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(SourceBox.Text)) { Status.Text = "请先输入草稿。"; return; }
        RunButton.IsEnabled = ReadButton.IsEnabled = ApplyButton.IsEnabled = false;
        SourceBox.IsReadOnly = true;
        PreviewBox.Clear();
        Status.Text = "正在优化，关闭窗口可取消…";
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_closed.Token);
        timeout.CancelAfter(TimeSpan.FromMinutes(2));
        try
        {
            PreviewBox.Text = await PromptOptimizer.Run(SourceBox.Text, timeout.Token);
            ApplyButton.IsEnabled = _draft != null;
            Status.Text = _draft == null ? "请复制预览到 Codex。" : "请检查预览，确认后仅替换输入框文字。";
        }
        catch (OperationCanceledException) { Status.Text = "优化超时或已取消。"; }
        catch (Exception ex) { Status.Text = ex.Message; }
        finally
        {
            RunButton.IsEnabled = ReadButton.IsEnabled = true;
            SourceBox.IsReadOnly = false;
        }
    }

    private void OnCopy(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(PreviewBox.Text)) return;
        try { System.Windows.Clipboard.SetText(PreviewBox.Text); Status.Text = "已复制预览。"; }
        catch (Exception) { Status.Text = "剪贴板正忙，请重试。"; }
    }

    private void OnApply(object sender, RoutedEventArgs e) => Write(false);
    private void OnUndo(object sender, RoutedEventArgs e) => Write(true);

    private async void Write(bool undo)
    {
        if (_draft == null) return;
        if (undo && _written == null) return;
        var target = undo ? _draft.Text : Draft.Normalize(PreviewBox.Text);
        if (!undo && string.IsNullOrWhiteSpace(target)) return;
        ApplyButton.IsEnabled = UndoButton.IsEnabled = ReadButton.IsEnabled = RunButton.IsEnabled = false;
        SourceBox.IsReadOnly = true;
        try
        {
            _draft.Replace(undo ? _written! : _draft.Text, target);
            await Task.Delay(200);
            var after = Draft.Read(_draft.Handle);
            if (!System.Windows.Automation.Automation.Compare(after.Editor, _draft.Editor) || after.Text != target)
            {
                Status.Text = "未能验证写入结果，请核对 Codex 草稿，必要时手动复制。";
                return;
            }
            _written = undo ? null : target;
            Status.Text = undo ? "已恢复原文。" : "已回填，未发送。关闭窗口前可撤销。";
        }
        catch (InvalidOperationException ex) { Status.Text = ex.Message; }
        catch (Exception) { Status.Text = "无法写入，请检查输入框或手动复制。"; }
        finally
        {
            UndoButton.IsEnabled = SourceBox.IsReadOnly = _written != null;
            ApplyButton.IsEnabled = ReadButton.IsEnabled = RunButton.IsEnabled = _written == null;
        }
    }
}
