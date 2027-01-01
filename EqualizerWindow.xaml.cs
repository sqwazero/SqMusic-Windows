using System.Windows;
using System.Windows.Controls;
namespace SqMusic;
public partial class EqualizerWindow : Window
{
    private readonly Slider[] sliders=new Slider[Equalizer.Frequencies.Length];
    private readonly Action<float[],float,bool,int> changed;
    private bool ready;
    private readonly List<EqPreset> presets;
    private readonly Action persist;
    public EqualizerWindow(float[] gains,float bass,bool normalize,int fade,Action<float[],float,bool,int> changed,List<EqPreset>? presets=null,Action? persist=null)
    {
        this.changed=changed;this.presets=presets??[];this.persist=persist??(()=>{});InitializeComponent();Presets.ItemsSource=this.presets;gains=Equalizer.UpgradeGains(gains);
        for(int i=0;i<sliders.Length;i++)
        {
            var row=new Grid{Margin=new Thickness(0,0,10,9)};
            row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(58)});
            row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
            row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(45)});
            var frequency=new TextBlock{Text=Equalizer.Frequencies[i]>=1000?$"{Equalizer.Frequencies[i]/1000:0.#} кГц":$"{Equalizer.Frequencies[i]:0} Гц",VerticalAlignment=VerticalAlignment.Center};
            var value=new TextBlock{Text=$"{gains[i]:+0;-0;0} дБ",VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Right};
            var slider=new Slider{Minimum=-8,Maximum=8,Value=gains[i],TickFrequency=1,IsSnapToTickEnabled=true};sliders[i]=slider;
            slider.ValueChanged+=(_,_)=>{value.Text=$"{slider.Value:+0;-0;0} дБ";ApplySettings();};
            Grid.SetColumn(slider,1);Grid.SetColumn(value,2);row.Children.Add(frequency);row.Children.Add(slider);row.Children.Add(value);Bands.Children.Add(row);
        }
        Bass.Value=bass;Normalize.IsChecked=normalize;Crossfade.Value=fade;ready=true;DisplayValues();
    }
    private void DisplayValues(){BassValue.Text=$"+{Bass.Value:0} дБ";FadeValue.Text=Crossfade.Value==0?"Выкл.":$"{Crossfade.Value:0} с";}
    private void ApplySettings(){if(!ready)return;DisplayValues();changed(sliders.Select(s=>(float)s.Value).ToArray(),(float)Bass.Value,Normalize.IsChecked==true,(int)Crossfade.Value);}
    private void Settings_Changed(object s,RoutedPropertyChangedEventArgs<double> e)=>ApplySettings();
    private void Option_Changed(object s,RoutedEventArgs e)=>ApplySettings();
    private void Apply(float[] values){values=Equalizer.UpgradeGains(values);ready=false;for(int i=0;i<sliders.Length;i++)sliders[i].Value=values[i];ready=true;ApplySettings();}
    private void Bass_Click(object s,RoutedEventArgs e)=>Apply([5,5,4,2,0,-1,-1,0,0,0]);
    private void Vocal_Click(object s,RoutedEventArgs e)=>Apply([-3,-2,-1,0,2,4,3,1,0,-1]);
    private void Rock_Click(object s,RoutedEventArgs e)=>Apply([4,3,2,0,-2,-1,1,3,4,3]);
    private void Pop_Click(object s,RoutedEventArgs e)=>Apply([-1,1,3,2,0,1,3,2,0,-1]);
    private void Reset_Click(object s,RoutedEventArgs e)=>Apply(new float[Equalizer.Frequencies.Length]);
    private void Preset_Changed(object s,SelectionChangedEventArgs e){if(ready&&Presets.SelectedItem is EqPreset preset)Apply(Equalizer.UpgradeGains(preset.Gains));}
    private void SavePreset_Click(object s,RoutedEventArgs e)
    {
        var dialog=new NameWindow("Название пресета","Мой звук"){Owner=this};if(dialog.ShowDialog()!=true)return;
        var old=presets.FirstOrDefault(p=>StringComparer.OrdinalIgnoreCase.Equals(p.Name,dialog.Result));if(old!=null)presets.Remove(old);
        var preset=new EqPreset(dialog.Result,sliders.Select(x=>(float)x.Value).ToArray());presets.Add(preset);Presets.ItemsSource=null;Presets.ItemsSource=presets;Presets.SelectedItem=preset;persist();
    }
    private void DeletePreset_Click(object s,RoutedEventArgs e){if(Presets.SelectedItem is EqPreset p){presets.Remove(p);Presets.ItemsSource=null;Presets.ItemsSource=presets;persist();}}
    private void Done_Click(object s,RoutedEventArgs e)=>Close();
}
