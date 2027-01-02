namespace SqMusic;
internal static class Recommendations
{
    private static bool Known(string value)=>!string.IsNullOrWhiteSpace(value)&&value!="—"&&value!="Неизвестный исполнитель";
    private static string Key(string value)=>LibrarySearch.Normalize(DisplayMetadata.Clean(value));
    private static bool Same(string a,string b)=>Known(a)&&Known(b)&&Key(a).Length>0&&Key(a)==Key(b);
    internal static List<Track> Similar(IEnumerable<Track> tracks,Track seed,int limit=50)
    {
        return tracks.Where(t=>t!=seed&&(string.IsNullOrEmpty(t.Path)||!string.Equals(t.Path,seed.Path,StringComparison.OrdinalIgnoreCase))).Select(t=>
        {
            bool artist=Same(t.Artist,seed.Artist),album=artist&&Same(t.Album,seed.Album);
            double score=(artist?7:0)+(album?4:0)+(Same(t.Genre,seed.Genre)?4:0);
            if(t.Bpm>0&&seed.Bpm>0){double diff=Math.Abs(t.Bpm-seed.Bpm);score+=Math.Max(0,3-diff/10);}
            if(score>0&&t.Year>0&&seed.Year>0&&Math.Abs((long)t.Year-seed.Year)<=3)score+=.6;
            // Duration alone is not evidence that two tracks sound similar.
            if(score>0&&t.Length>0&&seed.Length>0)score+=Math.Max(0,.5-Math.Abs(t.Length-seed.Length)/360);
            return(Track:t,Score:score);
        }).Where(x=>x.Score>0).OrderByDescending(x=>x.Score).ThenByDescending(x=>x.Track.Favorite).ThenBy(x=>x.Track.Title).Take(limit).Select(x=>x.Track).ToList();
    }
    internal static List<Track> Wave(IEnumerable<Track> tracks,int limit=50,Random? random=null,DateTime? now=null)
    {
        random??=Random.Shared;var time=now??DateTime.UtcNow;var list=tracks.Distinct().ToList();
        var affinity=list.Where(t=>Known(t.Artist)).GroupBy(t=>Key(t.Artist)).ToDictionary(g=>g.Key,g=>g.Sum(t=>(t.Favorite?5.0:0)+Math.Log(1+Math.Max(0,t.PlayCount))));
        var genres=list.Where(t=>Known(t.Genre)).GroupBy(t=>Key(t.Genre)).ToDictionary(g=>g.Key,g=>g.Sum(t=>(t.Favorite?2.0:0)+Math.Log(1+Math.Max(0,t.PlayCount))));
        var ranked=list.Select(t=>
        {
            string artist=Key(t.Artist);
            double weight=1+(t.Favorite?3:0)+Math.Min(5,Math.Log(1+Math.Max(0,t.PlayCount)))+Math.Min(4,affinity.GetValueOrDefault(artist)*.25)+Math.Min(2,genres.GetValueOrDefault(Key(t.Genre))*.1)+(t.PlayCount==0?1.5:0);
            if(t.LastPlayed>time.AddHours(-2))weight*=.35;
            return(Track:t,Artist:artist,Key:-Math.Log(Math.Max(1e-10,random.NextDouble()))/weight);
        }).OrderBy(x=>x.Key).ToList();
        var result=new List<Track>();string previous="", penultimate="";
        while(result.Count<limit&&ranked.Count>0)
        {
            int pick=0;
            if(previous.Length>0&&(ranked[0].Artist==previous||ranked[0].Artist==penultimate))
            {
                int next=ranked.FindIndex(x=>x.Artist!=previous&&x.Artist!=penultimate);
                if(next<0)next=ranked.FindIndex(x=>x.Artist!=previous);
                if(next>=0)pick=next;
            }
            var item=ranked[pick];ranked.RemoveAt(pick);result.Add(item.Track);penultimate=previous;previous=item.Artist;
        }
        return result;
    }
}
