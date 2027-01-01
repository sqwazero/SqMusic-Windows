using System.Windows;
using System.Windows.Input;
namespace SqMusic;
public partial class LibraryWindow:Window
{
    public CollectionItem? Selected{get;private set;}
    public LibraryWindow(string heading,string summary,IEnumerable<CollectionItem> items,bool selectable=true,string actionLabel="Открыть")
    {
        InitializeComponent();Heading.Text=heading;Summary.Text=summary;Items.ItemsSource=items.ToList();SelectButton.Visibility=selectable?Visibility.Visible:Visibility.Collapsed;SelectButton.Content=actionLabel;
    }
    private void Select_Click(object s,RoutedEventArgs e){if(SelectButton.Visibility==Visibility.Visible&&Items.SelectedItem is CollectionItem item){Selected=item;DialogResult=true;}}
    private void DoubleClick(object s,MouseButtonEventArgs e)=>Select_Click(s,e);
    private void Close_Click(object s,RoutedEventArgs e)=>Close();
}
