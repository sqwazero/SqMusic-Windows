using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace SqMusic;
public sealed record TrackMetadata(string Title,string Artist,string Album,double Length,BitmapSource? Artwork,string Genre="",uint Year=0,uint TrackNumber=0);
public static class Metadata
{
    public static BitmapSource? ReadCover(string path,int pixels=240)
    {
        try{if(!LibraryTools.IsLocal(path)||!File.Exists(path)||new FileInfo(path).Length>12*1024*1024)return null;using var stream=File.OpenRead(path);return Decode(stream,pixels);}catch{return null;}
    }
    private static BitmapSource Decode(Stream stream,int pixels)
    {
        var decoder=BitmapDecoder.Create(stream,BitmapCreateOptions.DelayCreation,BitmapCacheOption.OnDemand);
        var frame=decoder.Frames[0];int width=frame.PixelWidth,height=frame.PixelHeight;
        if(width<=0||height<=0||(long)width*height>100_000_000)throw new IOException("Слишком большое изображение.");
        stream.Position=0;var bitmap=new BitmapImage();bitmap.BeginInit();bitmap.CacheOption=BitmapCacheOption.OnLoad;
        int limit=Math.Clamp(pixels,80,720);if(width>=height)bitmap.DecodePixelWidth=Math.Min(width,limit);else bitmap.DecodePixelHeight=Math.Min(height,limit);
        bitmap.StreamSource=stream;bitmap.EndInit();bitmap.Freeze();return bitmap;
    }
    public static TrackMetadata Read(string path, bool cover=true,int pixels=240)
    {
        var (title,artist)=Track.ParseName(path);
        string album="",genre="";uint year=0,number=0; double length=0; BitmapSource? image=null;
        try
        {
            using var file=TagLib.File.Create(path);
            if(!string.IsNullOrWhiteSpace(file.Tag.Title))title=file.Tag.Title.Trim();
            if(file.Tag.Performers.Length>0)artist=string.Join(", ",file.Tag.Performers);
            album=file.Tag.Album??"";genre=string.Join(", ",file.Tag.Genres);year=file.Tag.Year;number=file.Tag.Track;
            length=file.Properties.Duration.TotalSeconds;
            if(cover && file.Tag.Pictures.FirstOrDefault() is { } picture && picture.Data.Count<=12*1024*1024)
            {
                using var stream=new MemoryStream(picture.Data.Data);
                image=Decode(stream,pixels);
            }
        }
        catch { /* Missing tags and unsupported encodings fall back to filename. */ }
        if(cover&&image==null&&LibraryTools.IsLocal(path)&&File.Exists(path))
        {
            string? folder=Path.GetDirectoryName(Path.GetFullPath(path));
            if(folder!=null)foreach(var name in new[]{"cover.jpg","cover.png","folder.jpg","folder.png","front.jpg","front.png"})
            {image=ReadCover(Path.Combine(folder,name),pixels);if(image!=null)break;}
        }
        return new(title,artist,album,length,image,genre,year,number);
    }
}
