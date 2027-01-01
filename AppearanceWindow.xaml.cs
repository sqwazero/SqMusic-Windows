using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace SqMusic;
public partial class AppearanceWindow:Window
{
    private sealed record ThemeItem(string Name,Brush Color);
    private readonly Action<string,bool,bool,bool> change;
    private bool ready;
    public AppearanceWindow(string theme,bool auto,bool animations,bool spectrum,Action<string,bool,bool,bool> changed)
    {
        change=changed;InitializeComponent();
        var items=ThemeService.Names.Select(n=>new ThemeItem(n,new SolidColorBrush(ThemeService.Accent(ThemeService.Preset(n))))).ToList();
        Themes.ItemsSource=items;Themes.SelectedItem=items.FirstOrDefault(i=>i.Name==theme)??items[0];
        Auto.IsChecked=auto;Animations.IsChecked=animations;Spectrum.IsChecked=spectrum;ready=true;
    }
    private void Apply(){if(ready&&Themes.SelectedItem is ThemeItem item)change(item.Name,Auto.IsChecked==true,Animations.IsChecked==true,Spectrum.IsChecked==true);}
    private void Theme_Changed(object s,SelectionChangedEventArgs e)=>Apply();
    private void Option_Changed(object s,RoutedEventArgs e)=>Apply();
    private void Eco_Click(object s,RoutedEventArgs e){Auto.IsChecked=false;Animations.IsChecked=false;Spectrum.IsChecked=false;Apply();}
    private void Done_Click(object s,RoutedEventArgs e)=>Close();
}
