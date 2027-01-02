using System.IO;
using System.Text.Json;
namespace SqMusic;
internal static class LibraryBackup
{
    internal static LibraryState Read(string file)
    {
        if(!LibraryTools.IsLocal(file)||new FileInfo(file).Length>32*1024*1024)throw new IOException("Недоступная или слишком большая копия.");
        using var stream=File.OpenRead(file);
        var state=JsonSerializer.Deserialize<LibraryState>(stream)??throw new InvalidDataException("Пустая копия.");
        if(state.Tracks==null||state.Playlists==null||state.History==null)throw new InvalidDataException("Некорректная медиатека.");
        return state;
    }
    internal static void Export(string file,LibraryState state)
    {
        if(!LibraryTools.IsLocal(file))throw new IOException("Выберите локальный файл.");
        string tmp=file+".tmp-"+Guid.NewGuid().ToString("N");try{File.WriteAllText(tmp,JsonSerializer.Serialize(state));File.Move(tmp,file,true);}finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    internal static (int Tracks,int Playlists) Merge(LibraryState target,LibraryState incoming)
    {
        var index=target.Tracks.GroupBy(t=>t.Path,StringComparer.OrdinalIgnoreCase).ToDictionary(g=>g.Key,g=>g.First(),StringComparer.OrdinalIgnoreCase);
        int added=0,lists=0;
        foreach(var t in incoming.Tracks)
        {
            if(t==null||t.Online||t.Radio||!LibraryTools.IsLocal(t.Path)||!LibraryTools.Extensions.Contains(Path.GetExtension(t.Path)))continue;
            if(index.TryGetValue(t.Path,out var present))
            {
                present.Favorite|=t.Favorite;present.PlayCount=Math.Max(present.PlayCount,t.PlayCount);present.LastPlayed=present.LastPlayed>t.LastPlayed?present.LastPlayed:t.LastPlayed;
                continue;
            }
            t.Title??="";t.Artist??="";t.Album??="";t.Genre??="";t.CustomCover=LibraryTools.IsLocal(t.CustomCover)?t.CustomCover:"";t.LyricsPath=LibraryTools.IsLocal(t.LyricsPath)?t.LyricsPath:"";t.Length=double.IsFinite(t.Length)?Math.Clamp(t.Length,0,86400):0;t.PlayCount=Math.Max(0,t.PlayCount);t.MetadataStamp=0;
            target.Tracks.Add(t);index[t.Path]=t;added++;
        }
        foreach(var p in incoming.Playlists)
        {
            if(p==null||p.Paths==null)continue;var paths=p.Paths.Where(x=>!string.IsNullOrWhiteSpace(x)&&index.ContainsKey(x)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var name=p.Name??"Импорт";
            if(target.Playlists.Any(x=>StringComparer.OrdinalIgnoreCase.Equals(x.Name,name)&&x.Paths.SequenceEqual(paths,StringComparer.OrdinalIgnoreCase)))continue;
            target.Playlists.Add(new Playlist{Name=PlaylistFiles.UniqueName(name,target.Playlists),Paths=paths});lists++;
        }
        foreach(var rule in incoming.SmartRules??[])
        {
            if(rule==null||!Guid.TryParse(rule.Id,out _)||string.IsNullOrWhiteSpace(rule.Name)||rule.Query==null||rule.Filter==null)continue;
            if(target.SmartRules.Any(x=>x.Id==rule.Id||(x.Name==rule.Name&&x.Query==rule.Query&&x.Filter==rule.Filter)))continue;
            target.SmartRules.Add(rule);lists++;
        }
        target.History=target.History.Concat(incoming.History.Where(h=>h!=null&&!string.IsNullOrWhiteSpace(h.Path)&&index.ContainsKey(h.Path))).Distinct().OrderByDescending(h=>h.PlayedAt).Take(500).ToList();
        return(added,lists);
    }
}
