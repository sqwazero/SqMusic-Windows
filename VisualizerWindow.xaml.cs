using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
namespace SqMusic;
public partial class VisualizerWindow:Window
{
    private readonly Action previous,toggle,next;
    private readonly float[] empty=new float[SpectrumMath.BandCount];
    public VisualizerWindow(Action previous,Action toggle,Action next,bool fullScreen=true)
    {
        this.previous=previous;this.toggle=toggle;this.next=next;InitializeComponent();ModeBox.SelectedIndex=0;
        if(fullScreen)WindowState=WindowState.Maximized;
    }
    public void Update(Track? track,bool playing,bool enabled)
    {
        TitleText.Text=track?.TitleLabel??"Ничего не играет";ArtistText.Text=track?.ArtistLabel??"Добавьте локальную музыку";CoverImage.Source=track?.Artwork;
        Play.Content=playing?"\uE769":"\uE768";Status.Text=enabled?playing?"Спектр звука · в реальном времени":"Пауза · спектр звука":"Визуализатор отключён в настройках";
        if(!playing||!enabled)Frame(empty,false,(Brush)FindResource("Accent"));
    }
    public void Frame(float[] values,bool smooth,Brush brush)=>Display.SetFrame(values,smooth,brush);
    public void SelectMode(int index)=>ModeBox.SelectedIndex=index;
    private void Mode_Click(object s,SelectionChangedEventArgs e)
    {
        if(Display==null||CenterCover==null)return;Display.Mode=(ModeBox.SelectedItem as ComboBoxItem)?.Content?.ToString()??"Кольцо";
        CenterCover.Visibility=Display.Mode=="Кольцо"?Visibility.Visible:Visibility.Collapsed;Display.InvalidateVisual();
    }
    private void Key_Click(object s,KeyEventArgs e)
    {
        if(e.Key==Key.Escape){Close();e.Handled=true;}
        else if(e.Key==Key.Space&&e.OriginalSource is not Button&&e.OriginalSource is not ComboBoxItem&&e.OriginalSource is not ComboBox){toggle();e.Handled=true;}
    }
    private void Previous_Click(object s,RoutedEventArgs e)=>previous();
    private void Next_Click(object s,RoutedEventArgs e)=>next();
    private void Play_Click(object s,RoutedEventArgs e)=>toggle();
    private void Close_Click(object s,RoutedEventArgs e)=>Close();
}
