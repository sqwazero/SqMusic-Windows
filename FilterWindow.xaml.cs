using System.Windows;
using System.Windows.Controls;
namespace SqMusic;
public partial class FilterWindow:Window
{
    private sealed record Choice<T>(string Label,T Value);
    private readonly List<Track> source;
    private bool ready;
    internal LibraryFilter Result{get;private set;}
    internal FilterWindow(IEnumerable<Track> tracks,LibraryFilter initial)
    {
        source=tracks.ToList();Result=initial;InitializeComponent();
        var genres=source.Select(t=>t.Genre.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(g=>g).ToList();
        if(initial.Genre!=null&&!genres.Contains(initial.Genre,StringComparer.OrdinalIgnoreCase))genres.Add(initial.Genre);
        var years=source.Select(t=>t.Year).Distinct().OrderByDescending(y=>y).ToList();
        if(initial.Year is uint year&&!years.Contains(year))years.Add(year);
        var formats=source.Select(t=>t.SourceLabel).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(f=>f).ToList();
        if(initial.Format!=null&&!formats.Contains(initial.Format,StringComparer.OrdinalIgnoreCase))formats.Add(initial.Format);
        Genres.ItemsSource=new[]{new Choice<string?>("Все жанры",null)}.Concat(genres.Select(g=>new Choice<string?>(g.Length==0?"Не указан":g,g))).ToList();
        Years.ItemsSource=new[]{new Choice<uint?>("Все годы",null)}.Concat(years.Select(y=>new Choice<uint?>(y==0?"Не указан":y.ToString(),y))).ToList();
        Formats.ItemsSource=new[]{new Choice<string?>("Все форматы",null)}.Concat(formats.Select(f=>new Choice<string?>(f.Length==0?"Неизвестный":f,f))).ToList();
        Genres.SelectedItem=Genres.Items.Cast<Choice<string?>>().First(x=>string.Equals(x.Value,initial.Genre,StringComparison.OrdinalIgnoreCase));
        Years.SelectedItem=Years.Items.Cast<Choice<uint?>>().First(x=>x.Value==initial.Year);
        Formats.SelectedItem=Formats.Items.Cast<Choice<string?>>().First(x=>string.Equals(x.Value,initial.Format,StringComparison.OrdinalIgnoreCase));
        Listening.SelectedIndex=Math.Clamp(initial.Listening,0,2);Favorites.IsChecked=initial.Favorites;ready=true;Refresh();
    }
    private void Changed(object s,RoutedEventArgs e)=>Refresh();
    private void Refresh()
    {
        if(!ready)return;
        Result=new((Genres.SelectedItem as Choice<string?>)?.Value,(Years.SelectedItem as Choice<uint?>)?.Value,(Formats.SelectedItem as Choice<string?>)?.Value,Math.Max(0,Listening.SelectedIndex),Favorites.IsChecked==true);
        ResultCount.Text=$"Найдено: {Result.Apply(source).Count()} из {source.Count}";
    }
    private void Reset_Click(object s,RoutedEventArgs e){Genres.SelectedIndex=Years.SelectedIndex=Formats.SelectedIndex=Listening.SelectedIndex=0;Favorites.IsChecked=false;Refresh();}
    private void Apply_Click(object s,RoutedEventArgs e){Refresh();DialogResult=true;}
}
