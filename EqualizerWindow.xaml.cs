using System.Windows;
using System.Windows.Controls;
namespace SqMusic;
public partial class EqualizerWindow : Window
{
    private readonly Slider[] sliders=new Slider[5];
    public EqualizerWindow(float[] gains,Action<float[]> changed)
    {
        InitializeComponent();
        for(int i=0;i<5;i++)
        {
            var row=new Grid{Margin=new Thickness(0,0,0,11)};
            row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(65)});
            row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
            row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(46)});
            var frequency=new TextBlock{Text=$"{Equalizer.Frequencies[i]:0} Гц",VerticalAlignment=VerticalAlignment.Center};
            var value=new TextBlock{Text=$"{gains[i]:+0;-0;0} дБ",VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Right};
            var slider=new Slider{Minimum=-8,Maximum=8,Value=gains[i],TickFrequency=1,IsSnapToTickEnabled=true}; sliders[i]=slider;
            slider.ValueChanged+=(_,_)=>{value.Text=$"{slider.Value:+0;-0;0} дБ";changed(sliders.Select(s=>(float)(s?.Value??0)).ToArray());};
            Grid.SetColumn(slider,1);Grid.SetColumn(value,2);row.Children.Add(frequency);row.Children.Add(slider);row.Children.Add(value);Bands.Children.Add(row);
        }
    }
    private void Apply(float[] values){for(int i=0;i<5;i++)sliders[i].Value=values[i];}
    private void Bass_Click(object s,RoutedEventArgs e)=>Apply([5,3,0,-1,-1]);
    private void Vocal_Click(object s,RoutedEventArgs e)=>Apply([-2,1,4,3,0]);
    private void Reset_Click(object s,RoutedEventArgs e)=>Apply([0,0,0,0,0]);
}
