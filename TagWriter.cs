using System.IO;
namespace SqMusic;
internal sealed record TagValues(string Title,string Artist,string Album,string Genre,uint Year,uint TrackNumber);
internal static class TagWriter
{
    internal static bool Supported(string path)=>LibraryTools.IsLocal(path)&&new[]{".mp3",".flac",".wav"}.Contains(Path.GetExtension(path),StringComparer.OrdinalIgnoreCase);
    // Edit a same-directory temporary copy. Replace original only after save succeeds.
    internal static string Write(string path,TagValues values,string? newCover=null)
    {
        if(!Supported(path)||!File.Exists(path))throw new IOException("Запись тегов доступна для локальных MP3, FLAC и WAV.");
        var fileInfo=new FileInfo(path);
        if((fileInfo.Attributes&FileAttributes.ReparsePoint)!=0)throw new IOException("Запись в символические ссылки не поддерживается.");
        long stamp=fileInfo.LastWriteTimeUtc.Ticks,length=fileInfo.Length;
        string folder=Path.GetDirectoryName(Path.GetFullPath(path))!;
        string tmp=Path.Combine(folder,".sqmusic-"+Guid.NewGuid().ToString("N")+Path.GetExtension(path));
        string backup=path+".sqmusic-backup-"+Guid.NewGuid().ToString("N")+".bak";
        try
        {
            File.Copy(path,tmp);
            using(var file=TagLib.File.Create(tmp))
            {
                file.Tag.Title=values.Title;file.Tag.Performers=values.Artist.Length==0?[]:[values.Artist];file.Tag.Album=values.Album;file.Tag.Genres=values.Genre.Length==0?[]:[values.Genre];file.Tag.Year=values.Year;file.Tag.Track=values.TrackNumber;
                if(!string.IsNullOrEmpty(newCover))
                {
                    if(!LibraryTools.IsLocal(newCover)||!File.Exists(newCover)||new FileInfo(newCover).Length>12*1024*1024||!new[]{".jpg",".jpeg",".png"}.Contains(Path.GetExtension(newCover),StringComparer.OrdinalIgnoreCase))throw new IOException("Для записи обложки в файл выберите JPG или PNG до 12 МБ.");
                    var image=new TagLib.Picture(newCover){Type=TagLib.PictureType.FrontCover};file.Tag.Pictures=[image];
                }
                file.Save();
            }
            fileInfo.Refresh();if(fileInfo.Length!=length||fileInfo.LastWriteTimeUtc.Ticks!=stamp)throw new IOException("Исходный файл изменился во время редактирования.");
            File.Replace(tmp,path,backup);return backup;
        }
        finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
}
