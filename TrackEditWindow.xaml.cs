using System.IO;
using Microsoft.Win32;
using System.Windows;
namespace SqMusic;
public partial class TrackEditWindow:Window
{
    private readonly Track track;
    private string cover;
    private bool busy;
    public TrackEditWindow(Track track,bool canWrite=true)
    {
        this.track=track;cover=track.CustomCover;InitializeComponent();TrackTitle.Text=track.Title;Artist.Text=track.Artist;Album.Text=track.Album;Genre.Text=track.Genre;Year.Text=track.Year>0?track.Year.ToString():"";Number.Text=track.TrackNumber>0?track.TrackNumber.ToString():"";CoverImage.Source=track.Artwork;FilePath.Text=track.Path;FilePath.ToolTip=track.Path;
        WriteFile.IsEnabled=canWrite&&TagWriter.Supported(track.Path)&&File.Exists(track.Path);
        if(!WriteFile.IsEnabled)WriteHint.Text="Запись недоступна для текущего открытого файла или формата. Изменения в медиатеке доступны.";
        Closing+=(_,e)=>{if(busy)e.Cancel=true;};
    }
    private void Cover_Click(object s,RoutedEventArgs e)
    {
        var dialog=new OpenFileDialog{Filter="Изображения|*.png;*.jpg;*.jpeg;*.bmp;*.gif"};
        if(dialog.ShowDialog()!=true)return;
        var image=Metadata.ReadCover(dialog.FileName,640);if(image==null){MessageBox.Show("Не удалось открыть изображение (до 12 МБ).");return;}cover=dialog.FileName;CoverImage.Source=image;
    }
    private void ResetCover_Click(object s,RoutedEventArgs e){cover="";CoverImage.Source=Metadata.Read(track.Path,true,640).Artwork;}
    private void Reload_Click(object s,RoutedEventArgs e)
    {
        if(!File.Exists(track.Path))return;var info=Metadata.Read(track.Path,true,640);TrackTitle.Text=info.Title;Artist.Text=info.Artist;Album.Text=info.Album;Genre.Text=info.Genre;Year.Text=info.Year>0?info.Year.ToString():"";Number.Text=info.TrackNumber>0?info.TrackNumber.ToString():"";cover="";CoverImage.Source=info.Artwork;
    }
    private void Cancel_Click(object s,RoutedEventArgs e)=>DialogResult=false;
    private async void Save_Click(object s,RoutedEventArgs e)
    {
        if(busy)return;
        if(string.IsNullOrWhiteSpace(TrackTitle.Text)){MessageBox.Show("Введите название.");return;}
        uint year=0,number=0;
        if((Year.Text.Trim().Length>0&&(!uint.TryParse(Year.Text,out year)||year>9999))||(Number.Text.Trim().Length>0&&(!uint.TryParse(Number.Text,out number)||number>99999))){MessageBox.Show("Год и номер трека должны быть целыми неотрицательными числами.");return;}
        var values=new TagValues(TrackTitle.Text.Trim(),Artist.Text.Trim(),Album.Text.Trim(),Genre.Text.Trim(),year,number);
        bool write=WriteFile.IsChecked==true&&WriteFile.IsEnabled;
        if(write&&MessageBox.Show("Записать теги в музыкальный файл? Рядом будет создана резервная копия исходного файла. Для выбранной новой JPG/PNG обложки встроенная обложка будет заменена.","Sq Music",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
        try
        {
            busy=true;SaveButton.IsEnabled=CancelButton.IsEnabled=false;
            string? backup=null;
            if(write)backup=await Task.Run(()=>TagWriter.Write(track.Path,values,cover.Length>0&&cover!=track.CustomCover?cover:null));
            if(cover.Length>0&&cover!=track.CustomCover)
            {
                string folder=Path.Combine(Path.GetDirectoryName(LibraryState.StatePath)!,"covers");Directory.CreateDirectory(folder);
                string dest=Path.Combine(folder,Guid.NewGuid().ToString("N")+Path.GetExtension(cover));File.Copy(cover,dest);cover=dest;
            }
            track.Title=values.Title;track.Artist=values.Artist;track.Album=values.Album;track.Genre=values.Genre;track.Year=values.Year;track.TrackNumber=values.TrackNumber;track.CustomMetadata=true;track.CustomCover=cover;track.Artwork=CoverImage.Source as System.Windows.Media.Imaging.BitmapSource;track.ArtworkLoaded=true;track.MetadataStamp=0;track.MetadataSchema=1;
            if(backup!=null)MessageBox.Show("Теги записаны. Резервная копия:\n"+backup);
            busy=false;DialogResult=true;
        }
        catch(Exception ex){MessageBox.Show(ex.Message);}
        finally{busy=false;SaveButton.IsEnabled=CancelButton.IsEnabled=true;}
    }
}
