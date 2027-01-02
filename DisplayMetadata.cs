using System.Text.RegularExpressions;
namespace SqMusic;
internal static class DisplayMetadata
{
    // Deliberately limited to known download-site labels. Other bracketed
    // text (live, remaster, featuring, etc.) is kept exactly as entered.
    private const string Sites=@"(?:https?://)?(?:www\.)?(?:muzmo\.ru|drivemusic\.me|mp3party\.net|zaycev\.net|mp3uk\.net|hitmo\.ru|muzofond\.fm|zvukipro\.com|mp3uks\.ru|muzofond\.com)/?";
    private static readonly Regex Bracketed=new(@"\[\s*"+Sites+@"\s*\]|\(\s*"+Sites+@"\s*\)",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant|RegexOptions.Compiled);
    private static readonly Regex Edge=new(@"^(?:"+Sites+@")(?:\s*[-–—|:]\s*|\s+|$)|(?:\s*[-–—|:]\s*|\s+|^)(?:"+Sites+@")$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant|RegexOptions.Compiled);
    private static readonly Regex Spaces=new(@"\s{2,}",RegexOptions.Compiled);
    internal static string Clean(string? source)
    {
        if(string.IsNullOrWhiteSpace(source))return "";
        var text=source.Trim();
        if(!text.Contains('.'))return text;
        var clean=Bracketed.Replace(text," ").Trim();
        string previous;
        do{previous=clean;clean=Edge.Replace(clean,"").Trim();}while(previous!=clean);
        return clean==text?text:Spaces.Replace(clean," ").Trim();
    }
    internal static string AlbumKey(Track t)=>t.ArtistLabel.Length+":"+t.ArtistLabel+t.AlbumLabel;
}
