namespace SqMusic;
internal sealed record LibraryFilter(string? Genre=null,uint? Year=null,string? Format=null,int Listening=0,bool Favorites=false)
{
    internal bool Active=>Genre!=null||Year!=null||Format!=null||Listening!=0||Favorites;
    internal IEnumerable<Track> Apply(IEnumerable<Track> source)
    {
        return source.Where(t=>
            (Genre==null||string.Equals(t.Genre.Trim(),Genre,StringComparison.OrdinalIgnoreCase))&&
            (Year==null||t.Year==Year)&&
            (Format==null||string.Equals(t.SourceLabel,Format,StringComparison.OrdinalIgnoreCase))&&
            (Listening==0||(Listening==1?t.PlayCount==0:t.PlayCount>0))&&
            (!Favorites||t.Favorite));
    }
}
