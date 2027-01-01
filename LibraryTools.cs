using System.IO;
using System.Security.Cryptography;
namespace SqMusic;
internal static class LibraryTools
{
    internal static readonly HashSet<string> Extensions=new(StringComparer.OrdinalIgnoreCase){".mp3",".wav",".aiff",".aif",".wma",".m4a",".aac",".flac"};
    internal static bool IsLocal(string p)=>!string.IsNullOrWhiteSpace(p)&&!Track.IsRemotePath(p)&&!p.StartsWith(@"\\",StringComparison.Ordinal);
    internal static string[] Scan(IEnumerable<string> roots,bool subfolders=true)
    {
        var found=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var root in roots.Where(IsLocal))
        {
            try
            {
                if(File.Exists(root)&&Extensions.Contains(Path.GetExtension(root)))found.Add(Path.GetFullPath(root));
                else if(Directory.Exists(root))
                    foreach(var path in Directory.EnumerateFiles(root,"*",new EnumerationOptions{RecurseSubdirectories=subfolders,IgnoreInaccessible=true,AttributesToSkip=FileAttributes.ReparsePoint}))
                        if(Extensions.Contains(Path.GetExtension(path))&&!Path.GetFileName(path).StartsWith(".sqmusic-",StringComparison.OrdinalIgnoreCase))found.Add(Path.GetFullPath(path));
            }
            catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}
        }
        return found.OrderBy(p=>p,StringComparer.OrdinalIgnoreCase).ToArray();
    }
    internal static List<Track> Smart(IEnumerable<Track> tracks,string kind)=>kind switch
    {
        "popular"=>tracks.Where(t=>t.PlayCount>0).OrderByDescending(t=>t.PlayCount).ThenBy(t=>t.Title).Take(100).ToList(),
        "recent"=>tracks.Where(t=>t.LastPlayed!=default).OrderByDescending(t=>t.LastPlayed).Take(100).ToList(),
        "unplayed"=>tracks.Where(t=>t.PlayCount==0).OrderBy(t=>t.Title).ToList(),
        _=>tracks.ToList()
    };
    internal static List<List<Track>> Duplicates(IEnumerable<Track> tracks)
    {
        var entries=new List<(Track Track,long Length)>();
        foreach(var t in tracks)
            try{if(IsLocal(t.Path)&&File.Exists(t.Path)){var size=new FileInfo(t.Path).Length;if(size>0)entries.Add((t,size));}}catch{}
        var result=new List<List<Track>>();
        foreach(var sameSize in entries.GroupBy(x=>x.Length).Where(g=>g.Count()>1))
        {
            var hashes=new Dictionary<string,List<Track>>();
            foreach(var entry in sameSize)
            {
                try{using var f=File.OpenRead(entry.Track.Path);string hash=Convert.ToHexString(SHA256.HashData(f));if(!hashes.TryGetValue(hash,out var list))hashes[hash]=list=[];list.Add(entry.Track);}catch{}
            }
            result.AddRange(hashes.Values.Where(list=>list.Count>1));
        }
        return result;
    }
}
