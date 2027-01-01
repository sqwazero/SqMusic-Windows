using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace SqMusic;
public sealed record TrackMetadata(string Title,string Artist,string Album,double Length,BitmapSource? Artwork);
public static class Metadata
{
    public static TrackMetadata Read(string path, bool cover=true)
    {
        var (title,artist)=Track.ParseName(path);
        string album=""; double length=0; BitmapSource? image=null;
        try
        {
            using var file=TagLib.File.Create(path);
            if(!string.IsNullOrWhiteSpace(file.Tag.Title))title=file.Tag.Title.Trim();
            if(file.Tag.Performers.Length>0)artist=string.Join(", ",file.Tag.Performers);
            album=file.Tag.Album??"";
            length=file.Properties.Duration.TotalSeconds;
            if(cover && file.Tag.Pictures.FirstOrDefault() is { } picture && picture.Data.Count<=12*1024*1024)
            {
                using var stream=new MemoryStream(picture.Data.Data);
                var bitmap=new BitmapImage();
                bitmap.BeginInit();bitmap.CacheOption=BitmapCacheOption.OnLoad;bitmap.DecodePixelWidth=240;bitmap.StreamSource=stream;bitmap.EndInit();bitmap.Freeze();image=bitmap;
            }
        }
        catch { /* Missing tags and unsupported encodings fall back to filename. */ }
        return new(title,artist,album,length,image);
    }
}
