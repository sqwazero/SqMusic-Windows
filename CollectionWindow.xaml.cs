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
    public CollectionItem? Selected{get;private set;}
    public CollectionWindow(string title,List<CollectionItem> items)
    {
        this.items=items;InitializeComponent();Header.Text=title;ready=true;Refresh();
    }
    private void Refresh()
    {
        if(!ready)return;
        var q=Query.Text.Trim();List.ItemsSource=items.Where(i=>i.Name.Contains(q,StringComparison.CurrentCultureIgnoreCase)||i.Detail.Contains(q,StringComparison.CurrentCultureIgnoreCase)).ToList();
    }
    private void Search_Changed(object s,TextChangedEventArgs e)=>Refresh();
    private void DoubleClick(object s,MouseButtonEventArgs e)=>Select();
    private void Select_Click(object s,RoutedEventArgs e)=>Select();
    private void Select(){if(List.SelectedItem is CollectionItem item){Selected=item;DialogResult=true;}}
}
