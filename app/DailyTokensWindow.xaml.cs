using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace CodexDragonPet;

public partial class DailyTokensWindow : Window
{
    private readonly DailyTokensResponse _data;
    private readonly DateTime _first;
    private readonly DateTime _last;

    public DailyTokensWindow(DailyTokensResponse data)
    {
        InitializeComponent();
        _data = data;
        _first = DateTime.ParseExact(data.Series.First().Date,"yyyy-MM-dd",null);
        _last = DateTime.ParseExact(data.Series.Last().Date,"yyyy-MM-dd",null);
        foreach (var picker in new[]{FromDay,ToDay}) {
            picker.DisplayDateStart = _first;
            picker.DisplayDateEnd = _last;
        }
        RenderHeatmap();
        Loaded += (_,_)=> HeatScroll.ScrollToRightEnd();
        Preset(7);
        Metric.SelectionChanged += (_,_) => DrawPlot();
        SetMode(0);
    }

    private void OnRangeClick(object sender,RoutedEventArgs e) => Preset(int.Parse(((FrameworkElement)sender).Tag.ToString()!));
    private void Preset(int days)
    {
        var start=days==0 ? _first : _last.AddDays(1-days);
        SelectRange(start<_first?_first:start,_last,days);
    }
    private void SingleDay(object sender,RoutedEventArgs e)
    {
        if (FromDay.SelectedDate is DateTime d) SelectRange(d,d);
    }
    private void ApplyDates(object sender,RoutedEventArgs e)
    {
        if (FromDay.SelectedDate is not DateTime a || ToDay.SelectedDate is not DateTime b || a>b) {
            System.Windows.MessageBox.Show("请选好起止日期，结束日不能早于起始日。"); return;
        }
        SelectRange(a,b);
    }

    private static string Hit(long input,long cached) => input==0 ? "—" : $"{100.0*cached/input:0.0}%";
    private void SelectRange(DateTime start,DateTime end,int preset=-1)
    {
        FromDay.SelectedDate=start;
        ToDay.SelectedDate=end;
        foreach (var btn in Ranges.Children.OfType<System.Windows.Controls.Button>().Where(b=>b.Tag!=null))
            btn.Style=(Style)FindResource(btn.Tag.ToString()==preset.ToString() ? "PrimaryBtn":"PillBtn");
        int offset=(start-_first).Days, count=(end-start).Days+1;
        var days=_data.Series.Skip(offset).Take(count).ToList();
        long total=days.Sum(x=>x.Total), input=days.Sum(x=>x.Input), cached=days.Sum(x=>x.Cached);
        LblRangeTotal.Text=count==1?"当日总量":"区间总量";
        ValRangeTotal.Text=Formatters.FormatTokens(total);
        ValRangeTotal.ToolTip=total.ToString("N0");
        ValCacheHit.Text=Hit(input,cached);
        ValOutput.Text=$"{Formatters.FormatTokens(days.Sum(x=>x.Output))} / {Formatters.FormatTokens(days.Sum(x=>x.Reasoning))}";
        ValActiveDays.Text=$"{days.Count(x=>x.Total>0)} / {count} 天";
        Scope.Text=$"{start:yyyy-MM-dd} 至 {end:yyyy-MM-dd}   ·   输入 {input:N0}   ·   命中 {cached:N0}   ·   未命中 {Math.Max(0,input-cached):N0}";
        TxtSelectedDay.Text=$"本地记录 {_first:yyyy-MM-dd} 至 {_last:yyyy-MM-dd}";
        DateColumn.Header=count==1?"时段":"日期";
        _hourly=count==1;
        _points=_hourly ? Enumerable.Range(0,24).Select(h=>days[0].Hours?.GetValueOrDefault(h) ?? new DailyRow()).ToList() : days;
        TrendTitle.Text=_hourly?"每小时用量":"每日用量";
        Plot.MinWidth=_points.Count*10.0+80;
        DrawPlot();
        PlotScroll.ScrollToRightEnd();
        var rows=_hourly ? _points.AsEnumerable() : _points.AsEnumerable().Reverse();
        DailyList.ItemsSource=rows.Select((r,i)=>new {
            Date=count==1?$"{i:00}:00":r.Date,
            TotalText=Formatters.FormatTokens(r.Total), InputText=Formatters.FormatTokens(r.Input),
            CachedText=Formatters.FormatTokens(r.Cached), Miss=Formatters.FormatTokens(Math.Max(0,r.Input-r.Cached)),
            Hit=Hit(r.Input,r.Cached),OutputText=Formatters.FormatTokens(r.Output),
            ReasoningText=Formatters.FormatTokens(r.Reasoning),r.Sessions
        }).ToList();
        if(DailyList.Items.Count>0) DailyList.ScrollIntoView(DailyList.Items[0]);
        for(int i=0;i<HeatmapGrid.Children.Count;i++) {
            var cell=(Border)HeatmapGrid.Children[i];
            cell.Opacity=i>=offset && i<offset+count?1:0.38;
            cell.BorderThickness=new Thickness(i==offset||i==offset+count-1?1:0);
            cell.BorderBrush=System.Windows.Media.Brushes.Indigo;
        }
        ((Border)HeatmapGrid.Children[offset+count-1]).BringIntoView();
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

            var date = _first.AddDays(i);
            cell.MouseLeftButtonDown += (_, _) => SelectRange(date,date);
            Grid.SetRow(cell, row);
            Grid.SetColumn(cell, col);
            HeatmapGrid.Children.Add(cell);
        }
    }
}
