using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using NAudio.Wave;
using NAudio.CoreAudioApi;
namespace SqMusic;
public partial class SettingsWindow:Window
{
    private sealed record ThemeItem(string Name,Brush Color);
    private sealed record DeviceItem(string Name,string Label);
    private readonly LibraryState state;
    private readonly ObservableCollection<string> folders;
    private readonly Action openEq;
    private bool appearanceReady;
    private readonly BitmapSource? artwork;
    public SettingsWindow(LibraryState state,Action openEq,BitmapSource? artwork=null)
    {
        this.state=state;this.openEq=openEq;this.artwork=artwork;InitializeComponent();
        var themes=ThemeService.Names.Select(n=>new ThemeItem(n,new SolidColorBrush(ThemeService.Accent(ThemeService.Preset(n))))).ToList();
        if(state.Theme?.StartsWith("#")==true)themes.Insert(0,new ThemeItem(state.Theme,new SolidColorBrush(ThemeService.Preset(state.Theme))));
        Themes.ItemsSource=themes;Themes.SelectedItem=themes.FirstOrDefault(x=>x.Name==state.Theme)??themes[0];
        CompactList.IsChecked=state.CompactList;CleanNames.IsChecked=state.CleanNames;Light.IsChecked=state.LightTheme;Auto.IsChecked=state.AutoAccent;AccentStrength.SelectedIndex=Math.Clamp(state.AccentStrength,0,2);Animations.IsChecked=state.Animations;Spectrum.IsChecked=state.Visualizer;
        VisualStyle.SelectedIndex=state.SpectrumStyle switch{"Линия"=>1,"Точки"=>2,_=>0};
        folders=new(state.MusicFolders);Folders.ItemsSource=folders;AutoScan.IsChecked=state.AutoScan;Subfolders.IsChecked=state.IncludeSubfolders;ScanInterval.SelectedIndex=state.ScanMinutes switch{1=>0,15=>2,30=>3,_=>1};SystemControls.IsChecked=state.SystemControls;MiniPin.IsChecked=state.MiniTopmost;
        MiniGlass.IsChecked=state.MiniGlass;WaveOnHome.IsChecked=state.WaveOnHome;AutoBpm.IsChecked=state.AnalyzeBpm;
        Balance.Value=Math.Clamp(state.Balance,-1,1);Speed.SelectedIndex=state.Speed switch{.75=>0,1.25=>2,1.5=>3,2=>4,_=>1};
        Engine.SelectedIndex=state.UseWasapi?1:0;LoadDevices();
        Latency.SelectedIndex=state.AudioLatency switch{80=>0,300=>2,_=>1};Gapless.IsChecked=state.Gapless;
        Tray.IsChecked=state.TrayOnClose;Keys.IsChecked=state.GlobalKeys;MediaKeys.IsChecked=state.MediaKeys;Economy.IsChecked=state.Economy;
        Glass.Value=Math.Clamp(state.GlassAmount,0,100);MiniOpacity.Value=Math.Clamp(state.MiniOpacity,80,100);AnimDuration.Value=Math.Clamp(state.AnimationMs,100,320);appearanceReady=true;PreviewAppearance();
    }
    private void PickColor_Click(object sender,RoutedEventArgs e)
    {
        var seed=ThemeService.Preset((Themes.SelectedItem as ThemeItem)?.Name);
        using var picker=new System.Windows.Forms.ColorDialog{FullOpen=true,Color=System.Drawing.Color.FromArgb(seed.R,seed.G,seed.B)};
        if(picker.ShowDialog()!=System.Windows.Forms.DialogResult.OK)return;
        var c=picker.Color;
        var custom=new ThemeItem($"#{c.R:X2}{c.G:X2}{c.B:X2}",new SolidColorBrush(Color.FromRgb(c.R,c.G,c.B)));
        Auto.IsChecked=false;
        Themes.ItemsSource=new[]{custom}.Concat(Themes.Items.OfType<ThemeItem>().Where(t=>!t.Name.StartsWith("#"))).ToList();
        Themes.SelectedItem=custom;
    }
    private void PreviewChanged(object s,RoutedEventArgs e){if(appearanceReady)PreviewAppearance();}
    private void PreviewAppearance()
    {
        GlassValue.Text=$"{Glass.Value:0}%";MiniOpacityValue.Text=$"{MiniOpacity.Value:0}%";AnimValue.Text=$"{AnimDuration.Value:0} мс";
        bool economy=Economy.IsChecked==true;
        ThemeService.Apply((Themes.SelectedItem as ThemeItem)?.Name,artwork,Auto.IsChecked==true&&!economy,Light.IsChecked==true,Math.Clamp(AccentStrength.SelectedIndex,0,2),economy?0:(int)Glass.Value,Resources);
    }
    private void Engine_Changed(object s,SelectionChangedEventArgs e){if(Devices!=null)LoadDevices();}
    private void LoadDevices()
    {
        bool wasapi=Engine.SelectedIndex==1;var devices=new List<DeviceItem>{new("","Устройство Windows по умолчанию")};
        try
        {
            if(wasapi)
            {
                using var enumerator=new MMDeviceEnumerator();
                foreach(var endpoint in enumerator.EnumerateAudioEndPoints(DataFlow.Render,DeviceState.Active)){devices.Add(new(endpoint.ID,endpoint.FriendlyName));endpoint.Dispose();}
            }
            else for(int i=0;i<WaveOut.DeviceCount;i++){var name=WaveOut.GetCapabilities(i).ProductName;devices.Add(new(name,name));}
        }catch{}
        Devices.ItemsSource=devices;Devices.SelectedItem=devices.FirstOrDefault(x=>x.Name==(wasapi?state.WasapiDeviceId:state.DeviceName))??devices[0];
    }
    private void AddFolder_Click(object s,RoutedEventArgs e)
    {
        var dialog=new OpenFolderDialog{Title="Локальная папка с музыкой"};
        if(dialog.ShowDialog()==true&&LibraryTools.IsLocal(dialog.FolderName)&&!folders.Contains(dialog.FolderName,StringComparer.OrdinalIgnoreCase))folders.Add(dialog.FolderName);
    }
    private void MusicFolder_Click(object s,RoutedEventArgs e)
    {
        string p=Environment.GetFolderPath(Environment.SpecialFolder.MyMusic);if(!string.IsNullOrEmpty(p)&&LibraryTools.IsLocal(p)&&!folders.Contains(p,StringComparer.OrdinalIgnoreCase))folders.Add(p);
    }
    private void RemoveFolder_Click(object s,RoutedEventArgs e){if(Folders.SelectedItem is string p)folders.Remove(p);}
    private void Economy_Checked(object s,RoutedEventArgs e){if(Auto!=null){Auto.IsChecked=false;Animations.IsChecked=false;Spectrum.IsChecked=false;}if(appearanceReady)PreviewAppearance();}
    private void Eq_Click(object s,RoutedEventArgs e){DialogResult=false;Dispatcher.BeginInvoke(openEq);}
    private void Cancel_Click(object s,RoutedEventArgs e)=>DialogResult=false;
    private void Save_Click(object s,RoutedEventArgs e)
    {
        state.CompactList=CompactList.IsChecked==true;state.CleanNames=CleanNames.IsChecked==true;state.Theme=(Themes.SelectedItem as ThemeItem)?.Name??"Аметист";state.LightTheme=Light.IsChecked==true;state.AutoAccent=Auto.IsChecked==true;state.AccentStrength=Math.Clamp(AccentStrength.SelectedIndex,0,2);state.Animations=Animations.IsChecked==true;state.Visualizer=Spectrum.IsChecked==true;
        state.GlassAmount=(int)Glass.Value;state.MiniOpacity=(int)MiniOpacity.Value;state.AnimationMs=(int)AnimDuration.Value;
        state.SpectrumStyle=(VisualStyle.SelectedItem as ComboBoxItem)?.Content?.ToString()??"Полосы";
        state.MusicFolders=folders.ToList();state.AutoScan=AutoScan.IsChecked==true;state.IncludeSubfolders=Subfolders.IsChecked==true;state.ScanMinutes=ScanInterval.SelectedIndex switch{0=>1,2=>15,3=>30,_=>5};state.SystemControls=SystemControls.IsChecked==true;state.MiniTopmost=MiniPin.IsChecked==true;state.UseWasapi=Engine.SelectedIndex==1;var device=(Devices.SelectedItem as DeviceItem)?.Name??"";if(state.UseWasapi)state.WasapiDeviceId=device;else state.DeviceName=device;
        state.Balance=(float)Balance.Value;state.Speed=Speed.SelectedIndex switch{0=>.75,2=>1.25,3=>1.5,4=>2,_=>1};state.MiniGlass=MiniGlass.IsChecked==true;state.WaveOnHome=WaveOnHome.IsChecked==true;state.AnalyzeBpm=AutoBpm.IsChecked==true;state.AudioLatency=Latency.SelectedIndex switch{0=>80,2=>300,_=>150};state.Gapless=Gapless.IsChecked==true;
        state.TrayOnClose=Tray.IsChecked==true;state.GlobalKeys=Keys.IsChecked==true;state.MediaKeys=MediaKeys.IsChecked==true;state.Economy=Economy.IsChecked==true;
        if(state.Economy){state.AutoAccent=false;state.Animations=false;state.Visualizer=false;}DialogResult=true;
    }
}
