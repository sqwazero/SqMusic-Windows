using System.IO;
using Microsoft.Win32;
using System.Windows;
namespace SqMusic;
public partial class TrackEditWindow:Window
{
    private readonly Track track;
    private string cover;
    public TrackEditWindow(Track track)
    {
        this.track=track;cover=track.CustomCover;InitializeComponent();TrackTitle.Text=track.Title;Artist.Text=track.Artist;Album.Text=track.Album;CoverImage.Source=track.Artwork;FilePath.Text=track.Path;FilePath.ToolTip=track.Path;
    }
    private void Cover_Click(object s,RoutedEventArgs e)
    {
        var dialog=new OpenFileDialog{Filter="Изображения|*.png;*.jpg;*.jpeg;*.bmp;*.gif"};
        if(dialog.ShowDialog()!=true)return;
        var image=Metadata.ReadCover(dialog.FileName);if(image==null){MessageBox.Show("Не удалось открыть изображение (до 12 МБ).");return;}cover=dialog.FileName;CoverImage.Source=image;
    }
    private void ResetCover_Click(object s,RoutedEventArgs e){cover="";CoverImage.Source=Metadata.Read(track.Path).Artwork;}
    private void Cancel_Click(object s,RoutedEventArgs e)=>DialogResult=false;
    private void Save_Click(object s,RoutedEventArgs e)
    {
        if(string.IsNullOrWhiteSpace(TrackTitle.Text)){MessageBox.Show("Введите название.");return;}
        try
        {
            if(cover.Length>0&&cover!=track.CustomCover)
            {
                string folder=Path.Combine(Path.GetDirectoryName(LibraryState.StatePath)!,"covers");Directory.CreateDirectory(folder);
                string dest=Path.Combine(folder,Guid.NewGuid().ToString("N")+Path.GetExtension(cover));File.Copy(cover,dest);cover=dest;
            }
            track.Title=TrackTitle.Text.Trim();track.Artist=Artist.Text.Trim();track.Album=Album.Text.Trim();track.CustomMetadata=true;track.CustomCover=cover;track.Artwork=CoverImage.Source as System.Windows.Media.Imaging.BitmapSource;track.ArtworkLoaded=true;DialogResult=true;
        }
        catch(Exception ex){MessageBox.Show(ex.Message);}
    }
}
