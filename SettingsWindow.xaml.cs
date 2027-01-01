using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using NAudio.Wave;
namespace SqMusic;
public partial class SettingsWindow:Window
{
    private sealed record ThemeItem(string Name,Brush Color);
    private sealed record DeviceItem(string Name,string Label);
    private readonly LibraryState state;
    private readonly ObservableCollection<string> folders;
    private readonly Action openEq;
    public SettingsWindow(LibraryState state,Action openEq)
    {
        this.state=state;this.openEq=openEq;InitializeComponent();
        var themes=ThemeService.Names.Select(n=>new ThemeItem(n,new SolidColorBrush(ThemeService.Accent(ThemeService.Preset(n))))).ToList();
        Themes.ItemsSource=themes;Themes.SelectedItem=themes.FirstOrDefault(x=>x.Name==state.Theme)??themes[0];
        Light.IsChecked=state.LightTheme;Auto.IsChecked=state.AutoAccent;Animations.IsChecked=state.Animations;Spectrum.IsChecked=state.Visualizer;
        VisualStyle.SelectedIndex=state.SpectrumStyle switch{"Линия"=>1,"Точки"=>2,_=>0};
        folders=new(state.MusicFolders);Folders.ItemsSource=folders;AutoScan.IsChecked=state.AutoScan;
        var devices=new List<DeviceItem>{new("","Устройство Windows по умолчанию")};
        try{for(int i=0;i<WaveOut.DeviceCount;i++){var name=WaveOut.GetCapabilities(i).ProductName;devices.Add(new(name,name));}}catch{}
        Devices.ItemsSource=devices;Devices.SelectedItem=devices.FirstOrDefault(x=>x.Name==state.DeviceName)??devices[0];
        Latency.SelectedIndex=state.AudioLatency switch{80=>0,300=>2,_=>1};Gapless.IsChecked=state.Gapless;
        Tray.IsChecked=state.TrayOnClose;Keys.IsChecked=state.GlobalKeys;MediaKeys.IsChecked=state.MediaKeys;Economy.IsChecked=state.Economy;
    }
    private void AddFolder_Click(object s,RoutedEventArgs e)
    {
        var dialog=new OpenFolderDialog{Title="Локальная папка с музыкой"};
        if(dialog.ShowDialog()==true&&LibraryTools.IsLocal(dialog.FolderName)&&!folders.Contains(dialog.FolderName,StringComparer.OrdinalIgnoreCase))folders.Add(dialog.FolderName);
    }
    private void RemoveFolder_Click(object s,RoutedEventArgs e){if(Folders.SelectedItem is string p)folders.Remove(p);}
    private void Economy_Checked(object s,RoutedEventArgs e){if(Auto!=null){Auto.IsChecked=false;Animations.IsChecked=false;Spectrum.IsChecked=false;}}
    private void Eq_Click(object s,RoutedEventArgs e){DialogResult=false;Dispatcher.BeginInvoke(openEq);}
    private void Cancel_Click(object s,RoutedEventArgs e)=>DialogResult=false;
    private void Save_Click(object s,RoutedEventArgs e)
    {
        state.Theme=(Themes.SelectedItem as ThemeItem)?.Name??"Аметист";state.LightTheme=Light.IsChecked==true;state.AutoAccent=Auto.IsChecked==true;state.Animations=Animations.IsChecked==true;state.Visualizer=Spectrum.IsChecked==true;
        state.SpectrumStyle=(VisualStyle.SelectedItem as ComboBoxItem)?.Content?.ToString()??"Полосы";
        state.MusicFolders=folders.ToList();state.AutoScan=AutoScan.IsChecked==true;state.DeviceName=(Devices.SelectedItem as DeviceItem)?.Name??"";state.AudioLatency=Latency.SelectedIndex switch{0=>80,2=>300,_=>150};state.Gapless=Gapless.IsChecked==true;
        state.TrayOnClose=Tray.IsChecked==true;state.GlobalKeys=Keys.IsChecked==true;state.MediaKeys=MediaKeys.IsChecked==true;state.Economy=Economy.IsChecked==true;
        if(state.Economy){state.AutoAccent=false;state.Animations=false;state.Visualizer=false;}DialogResult=true;
    }
}
