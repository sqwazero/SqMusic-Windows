using System.IO;
using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;
namespace SqMusic;
public partial class LyricsWindow:Window
{
    private Track? track;
    private LyricDocument document=new(false,[]);
    private readonly Action<Track,string> attach;
    private readonly Action<double> seek;
    private int index=-1;
    public LyricsWindow(Action<Track,string> attach,Action<double> seek){this.attach=attach;this.seek=seek;InitializeComponent();}
    public void ShowTrack(Track? next)
    {
        if(ReferenceEquals(next,track))return;
        track=next;TitleText.Text=next?.Title??"Текст песни";index=-1;
        string? path=next?.LyricsPath;
        if(string.IsNullOrEmpty(path)&&next!=null&&!next.Online)
        {
            foreach(var ext in new[]{".lrc",".txt"})
            {
                string candidate=Path.ChangeExtension(next.Path,ext);
                if(File.Exists(candidate)){path=candidate;break;}
            }
        }
        Load(path);
    }
    private void Load(string? path)
    {
        document=new(false,[]);index=-1;
        if(!string.IsNullOrWhiteSpace(path)&&File.Exists(path))
        {
            try
            {
                if(new FileInfo(path).Length>1024*1024)throw new IOException("Файл слишком большой.");
                document=Lyrics.Parse(File.ReadAllText(path));
                Footer.Text=document.Timed?"Двойной щелчок по строке — перемотка.":"Локальный текст · без синхронизации.";
            }
            catch(Exception e){Footer.Text="Не удалось прочитать: "+e.Message;}
        }
        else Footer.Text="Текст не загружается из интернета.";
        ModeText.Text=document.Timed?"Синхронный текст · LRC":document.Lines.Count>0?"Обычный текст":"Локальный файл .lrc или .txt";
        Lines.ItemsSource=document.Lines;Empty.Visibility=document.Lines.Count==0?Visibility.Visible:Visibility.Collapsed;
    }
    private void Open_Click(object s,RoutedEventArgs e)
    {
        if(track==null){Footer.Text="Сначала выбери трек.";return;}
        var picker=new OpenFileDialog{Filter="Текст песни|*.lrc;*.txt"};
        if(picker.ShowDialog()==true){attach(track,picker.FileName);Load(picker.FileName);}
    }
    public void UpdatePosition(double seconds)
    {
        if(!document.Timed)return;
        int active=Lyrics.ActiveIndex(document.Lines,seconds);
        if(active==index)return;index=active;Lines.SelectedIndex=active;
        if(active>=0)Lines.ScrollIntoView(document.Lines[active]);
    }
    private void Line_Click(object s,MouseButtonEventArgs e){if(document.Timed&&Lines.SelectedItem is LyricLine line)seek(line.Seconds);}
}
