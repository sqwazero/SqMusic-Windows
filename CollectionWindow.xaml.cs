using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
namespace SqMusic;
public sealed record CollectionItem(string Key,string Name,string Detail,BitmapSource? Artwork);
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
    private void Refresh()
    {
        if(!ready)return;
        var q=Query.Text.Trim();var found=items.Where(i=>i.Name.Contains(q,StringComparison.CurrentCultureIgnoreCase)||i.Detail.Contains(q,StringComparison.CurrentCultureIgnoreCase)).ToList();int pages=Math.Max(1,(found.Count+PageSize-1)/PageSize);page=Math.Clamp(page,0,pages-1);List.ItemsSource=found.Skip(page*PageSize).Take(PageSize).ToList();PageText.Text=$"{page+1} / {pages}";
    }
    private void Search_Changed(object s,TextChangedEventArgs e){page=0;Refresh();}
    private void Prev_Click(object s,RoutedEventArgs e){page--;Refresh();}
    private void Next_Click(object s,RoutedEventArgs e){page++;Refresh();}
    private void DoubleClick(object s,MouseButtonEventArgs e)=>Select();
    private void Select_Click(object s,RoutedEventArgs e)=>Select();
    private void Select(){if(List.SelectedItem is CollectionItem item){Selected=item;DialogResult=true;}}
}
