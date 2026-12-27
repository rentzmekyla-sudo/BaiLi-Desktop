using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Brushes = System.Windows.Media.Brushes;
using Button = System.Windows.Controls.Button;
using Point = System.Windows.Point;
using Rectangle = System.Windows.Shapes.Rectangle;

namespace CodexDragonPet;

public partial class DailyTokensWindow
{
    private List<DailyRow> _points = new();
    private bool _hourly;
    private int _mode;

    private void ChangeMode(object sender, RoutedEventArgs e) => SetMode(Modes.Children.IndexOf((Button)sender));
    private void SetMode(int mode)
    {
        _mode = mode;
        for (int i=0; i<Modes.Children.Count; i++)
            ((Button)Modes.Children[i]).Style=(Style)FindResource(i==mode?"PrimaryBtn":"PillBtn");
        DailyList.Visibility=mode==3?Visibility.Visible:Visibility.Collapsed;
        PlotScroll.Visibility=mode==3?Visibility.Collapsed:Visibility.Visible;
        Legend.Visibility=mode==0?Visibility.Visible:Visibility.Collapsed;
        Metric.Visibility=mode is 1 or 2?Visibility.Visible:Visibility.Collapsed;
        DrawPlot();
    }

    private void ResizePlot(object sender, SizeChangedEventArgs e) => DrawPlot();

    private void DrawPlot()
    {
        if (_mode==3 || _points.Count==0 || Plot.ActualHeight<50) return;
        Plot.Children.Clear();
        bool combined=_mode==0;
        int metric=combined?0:Metric.SelectedIndex;
        double Value(DailyRow r) => metric switch {
            1 => r.Input, 2 => r.Cached, 3 => Math.Max(0,r.Input-r.Cached),
            4 => r.Input==0 ? double.NaN : 100.0*r.Cached/r.Input,
            5 => r.Output, 6 => r.Reasoning, 7 => r.Sessions, _ => r.Total
        };
        var values=_points.Select(Value).ToArray();
        double peak=values.Where(double.IsFinite).DefaultIfEmpty().Max();
        double unit=Math.Pow(10,Math.Floor(Math.Log10(Math.Max(1,peak/4))));
        double tick=metric==4?25:Math.Max(1,Math.Ceiling(peak/4/unit))*unit;
        double height=Plot.ActualHeight-40, width=Plot.ActualWidth-(combined?116:80);
        if(width<=0) return;
        double step=width/values.Length, baseline=height+12;
        var ink=new SolidColorBrush(System.Windows.Media.Color.FromRgb(99,102,241));
        var green=new SolidColorBrush(System.Windows.Media.Color.FromRgb(4,120,87));
        void Place(FrameworkElement item,double x,double y){
            Canvas.SetLeft(item,x);
            Canvas.SetTop(item,y);
            Plot.Children.Add(item);
        }
        void Label(string text,double x,double y,bool right=false){
            var label=new TextBlock{Text=text,FontSize=11,Foreground=Brushes.SlateGray};
            label.Measure(new System.Windows.Size(200,30));
            Place(label,x-label.DesiredSize.Width*(right?1:0.5),y);
        }
        for(int j=0;j<=4;j++){
            double y=baseline-height*j/4;
            Place(new Line{X2=width,Stroke=Brushes.AliceBlue,StrokeThickness=1.5},58,y);
            string label=metric==4?$"{tick*j}%":Formatters.FormatTokens((long)(tick*j));
            Label(label,52,y-8,true);
            if(combined)
                Place(new TextBlock{Text=$"{25*j}%",Foreground=green,FontSize=11},66+width,y-8);
        }
        int stride=(int)Math.Ceiling(54/step);
        for(int i=0;i<values.Length;i++){
            var row=_points[i];
            double x=58+(i+0.5)*step;
            string date=_hourly?$"{i:00}:00":row.Date;
            if(i%stride==0) Label(_hourly?date:date.Substring(5),x,baseline+6);
            if(_mode!=1 && values[i]>0){
                double h=height*values[i]/(tick*4);
                double w=Math.Min(48,step*0.68);
                Place(new Rectangle{Width=w,Height=h,RadiusX=3,RadiusY=3,Fill=ink,Opacity=combined?0.68:1},x-w/2,baseline-h);
            }
        }
        if(combined || _mode==1){
            Point? previous=null;
            var stroke=combined?green:ink;
            for(int i=0;i<values.Length;i++){
                var row=_points[i];
                double ratio=combined ? (row.Input>0 ? (double)row.Cached/row.Input : double.NaN) : values[i]/(tick*4);
                if(double.IsNaN(ratio)){ previous=null; continue; }
                double x=58+(i+0.5)*step, y=baseline-height*ratio;
                if(previous is Point p)
                    Place(new Line{X1=p.X,Y1=p.Y,X2=x,Y2=y,Stroke=stroke,StrokeThickness=2.4},0,0);
                Place(new Ellipse{Width=7,Height=7,Fill=stroke,Stroke=Brushes.White},x-3.5,y-3.5);
                previous=new Point(x,y);
            }
        }
        if(values.All(double.IsNaN)) Label("暂无输入记录",58+width/2,baseline-height/2-8);
        for(int i=0;i<values.Length;i++){
            var r=_points[i];
            string date=_hourly?$"{i:00}:00":r.Date;
            var zone=new Border{Width=step,Height=baseline+4,Background=Brushes.Transparent,
                ToolTip=$"{date}    总 Token  {r.Total:N0}\n输入  {r.Input:N0}    命中率  {Hit(r.Input,r.Cached)}\n命中  {r.Cached:N0}    未命中  {Math.Max(0,r.Input-r.Cached):N0}\n输出  {r.Output:N0}    推理  {r.Reasoning:N0}    会话  {r.Sessions}"};
            ToolTipService.SetInitialShowDelay(zone,60);
            Place(zone,58+i*step,0);
        }
    }
}
