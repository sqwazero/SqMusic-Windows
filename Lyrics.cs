using System.Globalization;
using System.Text.RegularExpressions;
namespace SqMusic;
public sealed record LyricLine(double Seconds,string Text);
public sealed record LyricDocument(bool Timed,List<LyricLine> Lines);
public static class Lyrics
{
    private static readonly Regex Timestamp=new(@"\[(\d{1,3}):(\d{2})(?:[.:](\d{1,3}))?\]",RegexOptions.Compiled);
    public static LyricDocument Parse(string text)
    {
        double offset=0;var match=Regex.Match(text,@"\[offset:([+-]?\d+)\]",RegexOptions.IgnoreCase);
        if(match.Success&&int.TryParse(match.Groups[1].Value,out int ms))offset=ms/1000.0;
        var timed=new List<LyricLine>();var plain=new List<LyricLine>();
        foreach(string raw in text.Replace("\r","").Split('\n'))
        {
            var stamps=Timestamp.Matches(raw);string line=Timestamp.Replace(raw,"").Trim();
            if(stamps.Count==0)
            {
                if(line.Length>0&&!Regex.IsMatch(line,@"^\[[a-z]+:.*\]$",RegexOptions.IgnoreCase))plain.Add(new(0,line));
                continue;
            }
            if(line.Length==0)continue;
            foreach(Match stamp in stamps)
            {
                if(!int.TryParse(stamp.Groups[1].Value,out int min)||!int.TryParse(stamp.Groups[2].Value,out int sec)||sec>=60)continue;
                double fraction=stamp.Groups[3].Success?double.Parse("0."+stamp.Groups[3].Value,CultureInfo.InvariantCulture):0;
                timed.Add(new(Math.Max(0,min*60+sec+fraction+offset),line));
            }
        }
        return timed.Count>0?new(true,timed.OrderBy(l=>l.Seconds).ToList()):new(false,plain);
    }
    public static int ActiveIndex(IReadOnlyList<LyricLine> lines,double seconds)
    {
        int lo=0,hi=lines.Count-1,result=-1;
        while(lo<=hi){int mid=(lo+hi)/2;if(lines[mid].Seconds<=seconds){result=mid;lo=mid+1;}else hi=mid-1;}return result;
    }
}
