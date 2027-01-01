using System.Windows;
using System.Windows.Controls;
namespace SqMusic;
public partial class QueueWindow:Window
{
    private sealed record Entry(int Number,Track Track);
    private readonly Action<Track?,string> action;
    public QueueWindow(Action<Track?,string> action){this.action=action;InitializeComponent();}
    public void Update(IReadOnlyList<Track> queue,Track? current)
    {
        var selected=(Items.SelectedItem as Entry)?.Track;int index=current==null?-1:queue.ToList().IndexOf(current);
        var upcoming=queue.Skip(index+1).Where(t=>t!=current).Select((t,i)=>new Entry(i+1,t)).ToList();
        Items.ItemsSource=upcoming;Items.SelectedItem=upcoming.FirstOrDefault(e=>e.Track==selected);
        Summary.Text=$"{upcoming.Count} следующих треков";
        CurrentTitle.Text=current?.TitleLabel??"Ничего не играет";CurrentArtist.Text=current?.ArtistLabel??"Добавьте музыку в очередь";CurrentArt.Source=current?.Artwork;
        UpdateButtons();
    }
    private Track? Selected=>(Items.SelectedItem as Entry)?.Track;
    private void UpdateButtons(){if(UpButton==null)return;int n=Items.SelectedIndex;UpButton.IsEnabled=n>0;DownButton.IsEnabled=n>=0&&n<Items.Items.Count-1;RemoveButton.IsEnabled=PlayButton.IsEnabled=n>=0;}
    private void Selection_Changed(object s,SelectionChangedEventArgs e)=>UpdateButtons();
    private void Up_Click(object s,RoutedEventArgs e)=>action(Selected,"up");
    private void Down_Click(object s,RoutedEventArgs e)=>action(Selected,"down");
    private void Remove_Click(object s,RoutedEventArgs e)=>action(Selected,"remove");
    private void Clear_Click(object s,RoutedEventArgs e)=>action(null,"clear");
    private void Save_Click(object s,RoutedEventArgs e)=>action(null,"save");
    private void Play_Click(object s,RoutedEventArgs e){if(Selected!=null)action(Selected,"play");}
}
