using System.IO;
using System.Text;
namespace SqMusic;
internal static class PlaylistFiles
{
    internal static (List<string> Paths,int Skipped) Read(string file)
    {
        if(!LibraryTools.IsLocal(file)||new FileInfo(file).Length>16*1024*1024)throw new IOException("Недоступный или слишком большой список.");
        var paths=new List<string>();var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);int skipped=0;
        var folder=Path.GetDirectoryName(Path.GetFullPath(file))!;
        foreach(var raw in File.ReadLines(file,Encoding.UTF8))
        {
            string value=raw.Trim().Trim('\uFEFF');
            if(value.Length==0||value.StartsWith('#'))continue;
            try
            {
                if(value.StartsWith('"')&&value.EndsWith('"'))value=value[1..^1];
                if(!LibraryTools.IsLocal(value)||value.Contains('\uFFFD')){skipped++;continue;}
                if(Uri.TryCreate(value,UriKind.Absolute,out var uri)&&uri.IsFile)value=uri.LocalPath;
                if(!LibraryTools.IsLocal(value)){skipped++;continue;}
                var candidate=Path.GetFullPath(value,folder);
                if(!LibraryTools.IsLocal(candidate)||!LibraryTools.Extensions.Contains(Path.GetExtension(candidate))||!File.Exists(candidate)){skipped++;continue;}
                if(seen.Add(candidate))paths.Add(candidate);
            }
            catch{skipped++;}
        }
        return(paths,skipped);
    }
    internal static void Write(string file,IEnumerable<string> paths)
    {
        if(!LibraryTools.IsLocal(file))throw new IOException("Выберите локальный файл.");
        var folder=Path.GetDirectoryName(Path.GetFullPath(file))!;
        var lines=new List<string>{"#EXTM3U"};
        foreach(var path in paths.Where(LibraryTools.IsLocal))
        {
            if(path.Contains('\n')||path.Contains('\r'))continue;
            try{var relative=Path.GetRelativePath(folder,Path.GetFullPath(path));lines.Add(relative);}catch{}
        }
        File.WriteAllLines(file,lines,new UTF8Encoding(false));
    }
    internal static string UniqueName(string proposed,IEnumerable<Playlist> lists)
    {
        var name=string.IsNullOrWhiteSpace(proposed)?"Новый плейлист":proposed.Trim();
        var used=lists.Select(p=>p.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if(!used.Contains(name))return name;
        for(int n=2;;n++){var candidate=$"{name} ({n})";if(!used.Contains(candidate))return candidate;}
    }
}
