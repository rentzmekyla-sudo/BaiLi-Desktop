using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace CodexDragonPet;

public partial class DailyTokensWindow : Window
{
    private readonly DailyTokensResponse _data;
    private int _selectedDays = 7;

    private sealed class DailyTableRow
    {
        public string Date { get; set; } = "";
        public string TotalText { get; set; } = "";
        public string InputText { get; set; } = "";
        public string CachedText { get; set; } = "";
        public string OutputText { get; set; } = "";
        public string ReasoningText { get; set; } = "";
        public int Sessions { get; set; }
    }

    public DailyTokensWindow(DailyTokensResponse data)
    {
        InitializeComponent();
        _data = data;
        RenderHeatmap();
        RenderRange(7);
    }

    private void OnRangeClick(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button btn && int.TryParse(btn.Tag?.ToString(), out int days))
        {
            RenderRange(days);
        }
    }

    private void RenderRange(int days)
    {
        _selectedDays = days;
        var primaryStyle = (Style)System.Windows.Application.Current.Resources["PrimaryBtn"];
        var pillStyle = (Style)System.Windows.Application.Current.Resources["PillBtn"];
        Btn7d.Style = days == 7 ? primaryStyle : pillStyle;
        Btn14d.Style = days == 14 ? primaryStyle : pillStyle;
        Btn30d.Style = days == 30 ? primaryStyle : pillStyle;

        var summary = days <= 7 ? _data.Summary7d : (days <= 14 ? _data.Summary14d : _data.Summary30d);
        LblRangeTotal.Text = $"近 {days} 天总计";
        if (summary != null)
        {
            ValRangeTotal.Text = Formatters.FormatTokens(summary.Total);
            ValCacheHit.Text = $"{summary.CacheHitPct:0.0}%";
            ValOutput.Text = $"{Formatters.FormatTokens(summary.Output)} / {Formatters.FormatTokens(summary.Reasoning)}";
            ValActiveDays.Text = $"{summary.ActiveDays} / {summary.Days} 天";
        }

        var rows = _data.Series
            .TakeLast(days)
            .Reverse()
            .Select(r => new DailyTableRow
            {
                Date = r.Date,
                TotalText = Formatters.FormatTokens(r.Total),
                InputText = Formatters.FormatTokens(r.Input),
                CachedText = Formatters.FormatTokens(r.Cached),
                OutputText = Formatters.FormatTokens(r.Output),
                ReasoningText = Formatters.FormatTokens(r.Reasoning),
                Sessions = r.Sessions
            })
            .ToList();
        DailyList.ItemsSource = rows;
    }

    private void RenderHeatmap()
    {
        HeatmapGrid.Children.Clear();
        HeatmapGrid.RowDefinitions.Clear();
        HeatmapGrid.ColumnDefinitions.Clear();

        var series = _data.Series;
        if (series.Count == 0) return;

        long maxVal = series.Max(r => r.Total);
        if (maxVal <= 0) maxVal = 1;

        int cols = (int)Math.Ceiling(series.Count / 7.0);
        for (int r = 0; r < 7; r++) HeatmapGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        for (int c = 0; c < cols; c++) HeatmapGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var palette = new[]
        {
            System.Windows.Media.Color.FromRgb(241, 245, 249), // 0
            System.Windows.Media.Color.FromRgb(224, 231, 255), // 1
            System.Windows.Media.Color.FromRgb(165, 180, 252), // 2
            System.Windows.Media.Color.FromRgb(129, 140, 248), // 3
            System.Windows.Media.Color.FromRgb(99, 102, 241)   // 4
        };

        for (int i = 0; i < series.Count; i++)
        {
            var item = series[i];
            int col = i / 7;
            int row = i % 7;

            int level = 0;
            if (item.Total > 0)
            {
                double ratio = (double)item.Total / maxVal;
                level = ratio < 0.15 ? 1 : (ratio < 0.4 ? 2 : (ratio < 0.72 ? 3 : 4));
            }

            var cell = new Border
            {
                Width = 14,
                Height = 14,
                Margin = new Thickness(2),
                CornerRadius = new CornerRadius(3),
                Background = new SolidColorBrush(palette[level]),
                Cursor = System.Windows.Input.Cursors.Hand,
                ToolTip = $"{item.Date}\n总 Token: {Formatters.FormatTokens(item.Total)}\nInput: {Formatters.FormatTokens(item.Input)} | Cached: {Formatters.FormatTokens(item.Cached)}\nOutput: {Formatters.FormatTokens(item.Output)} | Reasoning: {Formatters.FormatTokens(item.Reasoning)}\n会话数: {item.Sessions}"
            };

            var captured = item;
            cell.MouseLeftButtonDown += (_, _) =>
            {
                TxtSelectedDay.Text = $"{captured.Date} · 总计 {Formatters.FormatTokens(captured.Total)} (In {Formatters.FormatTokens(captured.Input)} / Cache {Formatters.FormatTokens(captured.Cached)} / Out {Formatters.FormatTokens(captured.Output)})";
            };

            Grid.SetRow(cell, row);
            Grid.SetColumn(cell, col);
            HeatmapGrid.Children.Add(cell);
        }
    }
}
