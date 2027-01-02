using System.Windows;
namespace SqMusic;
public partial class StatsWindow:Window
{
    private sealed record Bar(string Label,double Height,string Tip);
    private sealed record Row(string Name,string Duration);
    private readonly Func<DateTime,DateTime,bool,ListeningReport> report;
    internal StatsWindow(Func<DateTime,DateTime,bool,ListeningReport> report){this.report=report;InitializeComponent();ShowPeriod(7);}
    private static string Time(double seconds)=>seconds>=3600?$"{(int)(seconds/3600)} ч {(int)(seconds%3600/60)} мин":seconds>=60?$"{(int)(seconds/60)} мин":$"{(int)seconds} сек";
    private void ShowPeriod(int days)
    {
        DateTime end=DateTime.Today,start=days==365?new DateTime(end.Year,1,1):end.AddDays(1-days);bool months=days==365;
        var data=report(start,end,months);RangeText.Text=$"{start:dd.MM.yyyy} — {end:dd.MM.yyyy}";TotalText.Text=Time(data.Seconds);
        AverageText.Text="В среднем за день · "+Time(data.Seconds/((end-start).Days+1));
        double max=Math.Max(1,data.Periods.Select(x=>x.Seconds).DefaultIfEmpty().Max());
        Bars.ItemsSource=data.Periods.Select((x,i)=>new Bar(months?x.Name[^2..]:days==30&&i%5!=0?"":x.Name[^2..],Math.Max(1,100*x.Seconds/max),x.Name+" · "+Time(x.Seconds))).ToList();
        Tracks.ItemsSource=data.Tracks.Select(x=>new Row(x.Name,Time(x.Seconds)));Artists.ItemsSource=data.Artists.Select(x=>new Row(x.Name,Time(x.Seconds)));Empty.Visibility=data.Seconds<=0?Visibility.Visible:Visibility.Collapsed;
    }
    private void Week_Click(object s,RoutedEventArgs e)=>ShowPeriod(7);
    private void Month_Click(object s,RoutedEventArgs e)=>ShowPeriod(30);
    private void Year_Click(object s,RoutedEventArgs e)=>ShowPeriod(365);
}
