namespace SqMusic;
internal static class Recommendations
{
    private static bool Known(string value)=>!string.IsNullOrWhiteSpace(value)&&value!="—"&&value!="Неизвестный исполнитель";
    private static bool Same(string a,string b)=>Known(a)&&Known(b)&&StringComparer.CurrentCultureIgnoreCase.Equals(a,b);
    internal static List<Track> Similar(IEnumerable<Track> tracks,Track seed,int limit=50)
    {
        return tracks.Where(t=>t!=seed).Select(t=>
        {
            double score=(Same(t.Artist,seed.Artist)?6:0)+(Same(t.Album,seed.Album)?3:0);
            if(t.Bpm>0&&seed.Bpm>0){double diff=Math.Abs(t.Bpm-seed.Bpm);score+=Math.Max(0,3-diff/10);}
            if(t.Length>0&&seed.Length>0)score+=Math.Max(0,1-Math.Abs(t.Length-seed.Length)/180);
            return(Track:t,Score:score);
        }).Where(x=>x.Score>0).OrderByDescending(x=>x.Score).ThenByDescending(x=>x.Track.Favorite).ThenBy(x=>x.Track.Title).Take(limit).Select(x=>x.Track).ToList();
    }
    internal static List<Track> Wave(IEnumerable<Track> tracks,int limit=50,Random? random=null)
    {
        random??=Random.Shared;var list=tracks.Distinct().ToList();
        var affinity=list.Where(t=>Known(t.Artist)).GroupBy(t=>t.Artist,StringComparer.CurrentCultureIgnoreCase).ToDictionary(g=>g.Key,g=>g.Sum(t=>(t.Favorite?5.0:0)+Math.Log(1+Math.Max(0,t.PlayCount))),StringComparer.CurrentCultureIgnoreCase);
        return list.Select(t=>
        {
            double weight=1+(t.Favorite?3:0)+Math.Min(5,Math.Log(1+Math.Max(0,t.PlayCount)))+Math.Min(4,affinity.GetValueOrDefault(t.Artist??"")*.25)+(t.PlayCount==0?1:0);
            if(t.LastPlayed> DateTime.UtcNow.AddHours(-2))weight*=.6;
            return(Track:t,Key:-Math.Log(Math.Max(1e-10,random.NextDouble()))/weight);
        }).OrderBy(x=>x.Key).Take(limit).Select(x=>x.Track).ToList();
    }
}
