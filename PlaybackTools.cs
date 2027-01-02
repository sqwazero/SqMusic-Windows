namespace SqMusic;
internal static class PlaybackTools
{
    internal static void InsertNext(List<Track> queue,Track? current,IEnumerable<Track> tracks)
    {
        if(current!=null&&!queue.Contains(current))queue.Insert(0,current);
        var chosen=tracks.Distinct().Where(t=>t!=current).ToList();
        queue.RemoveAll(chosen.Contains);
        int start=current==null?0:queue.IndexOf(current)+1;
        queue.InsertRange(Math.Max(0,start),chosen);
    }
    internal static void Append(List<Track> queue,Track? current,IEnumerable<Track> tracks)
    {
        if(current!=null&&!queue.Contains(current))queue.Insert(0,current);
        foreach(var t in tracks.Distinct())if(!queue.Contains(t))queue.Add(t);
    }
    internal static bool Move(List<Track> queue,Track? current,Track track,int step)
    {
        int i=queue.IndexOf(track),j=i+step,anchor=current==null?-1:queue.IndexOf(current);
        if(i<0||j<0||j>=queue.Count||i<=anchor||j<=anchor)return false;
        (queue[i],queue[j])=(queue[j],queue[i]);return true;
    }
    internal static void ClearUpcoming(List<Track> queue,Track? current)
    {
        int i=current==null?-1:queue.IndexOf(current);
        if(i+1<queue.Count)queue.RemoveRange(i+1,queue.Count-i-1);
        if(current!=null&&!queue.Contains(current))queue.Add(current);
    }
    internal static void ShuffleUpcoming(List<Track> queue,Track? current,Random? random=null)
    {
        int start=current==null?0:queue.IndexOf(current)+1;random??=Random.Shared;
        for(int i=queue.Count-1;i>start;i--){int j=random.Next(start,i+1);(queue[i],queue[j])=(queue[j],queue[i]);}
    }
    internal static List<Track> Sort(IEnumerable<Track> tracks,string mode)=> (mode switch
    {
        "title"=>tracks.OrderBy(t=>t.TitleLabel,StringComparer.CurrentCultureIgnoreCase),
        "artist"=>tracks.OrderBy(t=>t.ArtistLabel,StringComparer.CurrentCultureIgnoreCase).ThenBy(t=>t.TitleLabel,StringComparer.CurrentCultureIgnoreCase),
        "album"=>tracks.OrderBy(t=>t.AlbumLabel,StringComparer.CurrentCultureIgnoreCase).ThenBy(t=>t.TitleLabel,StringComparer.CurrentCultureIgnoreCase),
        "length"=>tracks.OrderByDescending(t=>t.Length),
        "added"=>tracks.OrderByDescending(t=>t.AddedAt),
        "popular"=>tracks.OrderByDescending(t=>t.PlayCount),
        "year"=>tracks.OrderByDescending(t=>t.Year).ThenBy(t=>t.TitleLabel),
        "lastPlayed"=>tracks.OrderByDescending(t=>t.LastPlayed),
        _=>tracks
    }).ToList();
}
