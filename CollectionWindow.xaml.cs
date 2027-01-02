using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
namespace SqMusic;
public sealed record CollectionItem(string Key,string Name,string Detail,BitmapSource? Artwork) { public double Radius {get;init;}=12; }
public partial class CollectionWindow:Window
{
    private readonly List<CollectionItem> items;
    private bool ready;
    private int page;
    private const int PageSize=60;
    public CollectionItem? Selected{get;private set;}
    public CollectionWindow(string title,List<CollectionItem> items)
    {
        this.items=items;InitializeComponent();Header.Text=title;ready=true;Refresh();
    }
    internal static List<CollectionItem> BuildItems(IEnumerable<Track> tracks,bool byArtist)
    {
        return tracks.GroupBy(t=>byArtist?t.ArtistLabel:DisplayMetadata.AlbumKey(t),StringComparer.OrdinalIgnoreCase)
            .Select(g=>{
                var first=g.First();string name=byArtist?first.ArtistLabel:first.AlbumLabel=="—"?"Без альбома":first.AlbumLabel;
                string detail=byArtist?$"{g.Count()} треков":$"{first.ArtistLabel} · {g.Count()} треков";
                int minutes=(int)(g.Sum(t=>Math.Max(0,t.Length))/60);
                if(minutes>0)detail+=$" · {minutes} мин";
                return new CollectionItem(g.Key,name,detail,g.FirstOrDefault(t=>t.Artwork!=null)?.Artwork){Radius=byArtist?71:12};
            }).OrderBy(i=>i.Name,StringComparer.CurrentCultureIgnoreCase).ThenBy(i=>i.Detail).ToList();
    }
    private void Refresh()
    {
        if(!ready)return;
        var q=LibrarySearch.Normalize(Query.Text);var tokens=q.Split(' ',StringSplitOptions.RemoveEmptyEntries);
        Hint.Visibility=q.Length==0?Visibility.Visible:Visibility.Collapsed;
        var found=items.Where(i=>{var name=LibrarySearch.Normalize(i.Name+" "+i.Detail);return tokens.All(t=>name.Contains(t,StringComparison.Ordinal));}).ToList();
        int pages=Math.Max(1,(found.Count+PageSize-1)/PageSize);page=Math.Clamp(page,0,pages-1);
        List.ItemsSource=found.Skip(page*PageSize).Take(PageSize).ToList();
        Count.Text=$"Найдено: {found.Count} из {items.Count}";PageText.Text=$"{page+1} / {pages}";
        Empty.Visibility=found.Count==0?Visibility.Visible:Visibility.Collapsed;
        PrevButton.IsEnabled=page>0;NextButton.IsEnabled=page+1<pages;OpenButton.IsEnabled=List.SelectedItem!=null;
    }
    private void Selection_Changed(object s,SelectionChangedEventArgs e){if(ready)OpenButton.IsEnabled=List.SelectedItem!=null;}
    private void Search_Changed(object s,TextChangedEventArgs e){page=0;Refresh();}
    private void Prev_Click(object s,RoutedEventArgs e){page--;Refresh();}
    private void Next_Click(object s,RoutedEventArgs e){page++;Refresh();}
    private void DoubleClick(object s,MouseButtonEventArgs e)=>Select();
    private void Select_Click(object s,RoutedEventArgs e)=>Select();
    private void Select(){if(List.SelectedItem is CollectionItem item){Selected=item;DialogResult=true;}}
}
