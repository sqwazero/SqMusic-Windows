using System.IO;
using System.Text;
namespace SqMusic;
internal static class LibrarySearch
{
    internal static string Normalize(string? text)
    {
        if(string.IsNullOrEmpty(text))return "";
        var sb=new StringBuilder(text.Length);
        bool space=false;
        foreach(char c in text.ToLowerInvariant())
        {
            if(char.IsLetterOrDigit(c)){if(space&&sb.Length>0)sb.Append(' ');sb.Append(c=='ё'?'е':c);space=false;}
            else space=true;
        }
        return sb.ToString();
    }
    private static readonly System.Text.RegularExpressions.Regex Terms=new(
        "(?:(?<field>[\\p{L}]+):)?(?:\"(?<quoted>[^\"]*)\"|(?<word>[^\\s]+))",
        System.Text.RegularExpressions.RegexOptions.Compiled);
    private sealed record Term(string Field,string Value,bool Phrase);
    private static string Field(string value)=>value.ToLowerInvariant() switch
    {
        "artist" or "исполнитель"=>"artist","title" or "название"=>"title",
        "album" or "альбом"=>"album","genre" or "жанр"=>"genre",
        "year" or "год"=>"year","format" or "формат"=>"format","file" or "файл"=>"file",_=>""
    };
    private static Term[] Parse(string query)=>Terms.Matches(query).SelectMany(m=>
    {
        string field=Field(m.Groups["field"].Value);
        bool phrase=m.Groups["quoted"].Success;
        string raw=phrase?m.Groups["quoted"].Value:m.Groups["word"].Value;
        if(field.Length==0&&m.Groups["field"].Success)raw=m.Groups["field"].Value+" "+raw;
        string value=Normalize(raw);
        return (phrase?new[]{value}:value.Split(' ',StringSplitOptions.RemoveEmptyEntries))
            .Where(x=>x.Length>0).Select(x=>new Term(field,x,phrase));
    }).Distinct().ToArray();
    private static bool Matches(Track t,Term[] terms)
    {
        string? all=null;
        foreach(var term in terms)
        {
            string value=term.Field switch
            {
                "artist"=>Normalize(t.Artist),"title"=>Normalize(t.Title),"album"=>Normalize(t.Album),
                "genre"=>Normalize(t.Genre),"year"=>t.Year>0?t.Year.ToString():"",
                "format"=>Normalize(t.SourceLabel),"file"=>Normalize(Path.GetFileNameWithoutExtension(t.Path)),
                _=>all??=Normalize(t.Title+" "+t.Artist+" "+t.Album+" "+t.Genre+" "+(t.Year>0?t.Year.ToString():"")+" "+Path.GetFileNameWithoutExtension(t.Path)+" "+t.SourceLabel)
            };
            if(term.Field is "year" or "format"){if(value!=term.Value)return false;}
            else if(!value.Contains(term.Value,StringComparison.Ordinal))return false;
        }
        return true;
    }
    private static string SwapLayout(string s)
    {
        const string en="qwertyuiop[]asdfghjkl;'zxcvbnm,.\x60";
        const string ru="йцукенгшщзхъфывапролджэячсмитьбюё";
        var sb=new StringBuilder(s.Length);
        foreach(char c in s.ToLowerInvariant())
        {
            int i=en.IndexOf(c);if(i>=0){sb.Append(ru[i]);continue;}
            i=ru.IndexOf(c);sb.Append(i>=0?en[i]:c);
        }
        return sb.ToString();
    }
    internal static IEnumerable<Track> Filter(IEnumerable<Track> source,string query)
    {
        var terms=Parse(query);if(terms.Length==0)return source;
        var list=source as IList<Track>??source.ToList();
        var direct=list.Where(t=>Matches(t,terms)).ToList();
        if(direct.Count>0)return direct;
        // Correct a wrong keyboard layout only if the literal search found nothing.
        var corrected=terms.Select(t=>t.Field is "year" or "format"?t:t with{Value=Normalize(SwapLayout(t.Value))}).ToArray();
        if(corrected.SequenceEqual(terms)||corrected.Any(t=>t.Value.Length==0))return direct;
        return list.Where(t=>Matches(t,corrected)).ToList();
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
