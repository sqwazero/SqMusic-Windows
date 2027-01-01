using System.IO;
using System.Text;
namespace SqMusic;
internal static class LibrarySearch
{
    internal static string Normalize(string text)
    {
        var sb=new StringBuilder(text.Length);
        bool space=false;
        foreach(char c in text.ToLowerInvariant())
        {
            if(char.IsLetterOrDigit(c)){if(space&&sb.Length>0)sb.Append(' ');sb.Append(c=='ё'?'е':c);space=false;}
            else space=true;
        }
        return sb.ToString();
    }
    internal static IEnumerable<Track> Filter(IEnumerable<Track> source,string query)
    {
        var tokens=Normalize(query).Split(' ',StringSplitOptions.RemoveEmptyEntries).Distinct().ToArray();
        if(tokens.Length==0)return source;
        return source.Where(t=>{
            string value=Normalize(t.Title+" "+t.Artist+" "+t.Album+" "+t.Genre+" "+(t.Year>0?t.Year.ToString():"")+" "+Path.GetFileNameWithoutExtension(t.Path));
            return tokens.All(token=>value.Contains(token,StringComparison.Ordinal));
        });
    }
}
internal static class LibraryRepair
{
    internal static bool Relink(LibraryState state,Track t,string replacement)
    {
        if(!state.Tracks.Contains(t)||!LibraryTools.IsLocal(replacement)||!File.Exists(replacement)||!LibraryTools.Extensions.Contains(Path.GetExtension(replacement)))return false;
        replacement=Path.GetFullPath(replacement);
        if(state.Tracks.Any(x=>x!=t&&string.Equals(x.Path,replacement,StringComparison.OrdinalIgnoreCase)))return false;
        string old=t.Path;
        bool Match(string p)=>string.Equals(p,old,StringComparison.OrdinalIgnoreCase);
        t.Path=replacement;t.MetadataStamp=0;t.BpmStamp=0;t.Bpm=0;t.Artwork=null;t.ArtworkLoaded=false;
        foreach(var p in state.Playlists)for(int i=0;i<p.Paths.Count;i++)if(Match(p.Paths[i]))p.Paths[i]=replacement;
        for(int i=0;i<state.Queue.Count;i++)if(Match(state.Queue[i]))state.Queue[i]=replacement;
        for(int i=0;i<state.History.Count;i++)if(Match(state.History[i].Path))state.History[i]=state.History[i] with{Path=replacement};
        if(state.CurrentPath!=null&&Match(state.CurrentPath))state.CurrentPath=replacement;
        return true;
    }
}
