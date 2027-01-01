using Microsoft.Data.Sqlite;
using System.Globalization;
using System.IO;
namespace SqMusic;
internal sealed record ListeningSlice(string Day,string Path,string Title,string Artist,double Seconds);
internal sealed record ListeningTotal(string Name,double Seconds);
internal sealed record ListeningReport(double Seconds,List<ListeningTotal> Periods,List<ListeningTotal> Tracks,List<ListeningTotal> Artists);
internal sealed class ListeningStore
{
    private readonly string connection;
    internal static readonly string DefaultPath=Path.Combine(Path.GetDirectoryName(LibraryState.StatePath)!,"listening.db");
    internal ListeningStore(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        connection=new SqliteConnectionStringBuilder{DataSource=path,Mode=SqliteOpenMode.ReadWriteCreate,Pooling=false}.ToString();
        using var db=Open();using var cmd=db.CreateCommand();
        cmd.CommandText="CREATE TABLE IF NOT EXISTS listening(day TEXT NOT NULL,path TEXT NOT NULL,title TEXT NOT NULL,artist TEXT NOT NULL,seconds REAL NOT NULL,PRIMARY KEY(day,path));CREATE INDEX IF NOT EXISTS ix_listening_day ON listening(day);CREATE TABLE IF NOT EXISTS tempo(path TEXT PRIMARY KEY,stamp INTEGER NOT NULL,bpm REAL NOT NULL);";cmd.ExecuteNonQuery();
    }
    private SqliteConnection Open(){var db=new SqliteConnection(connection);db.Open();return db;}
    internal static string Day(DateTime date)=>date.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
    internal void Add(IEnumerable<ListeningSlice> values)
    {
        using var db=Open();using var tx=db.BeginTransaction();using var cmd=db.CreateCommand();cmd.Transaction=tx;
        cmd.CommandText="INSERT INTO listening(day,path,title,artist,seconds) VALUES($day,$path,$title,$artist,$seconds) ON CONFLICT(day,path) DO UPDATE SET seconds=seconds+excluded.seconds,title=excluded.title,artist=excluded.artist;";
        foreach(var name in new[]{"$day","$path","$title","$artist","$seconds"})cmd.Parameters.Add(new SqliteParameter(name,DBNull.Value));
        foreach(var r in values)
        {
            if(!double.IsFinite(r.Seconds)||r.Seconds<=0)continue;
            cmd.Parameters[0].Value=r.Day;cmd.Parameters[1].Value=r.Path;cmd.Parameters[2].Value=r.Title;cmd.Parameters[3].Value=r.Artist;cmd.Parameters[4].Value=r.Seconds;cmd.ExecuteNonQuery();
        }
        tx.Commit();
    }
    internal ListeningReport Report(DateTime start,DateTime end,bool months)
    {
        using var db=Open();
        List<ListeningTotal> Query(string sql)
        {
            using var cmd=db.CreateCommand();cmd.CommandText=sql;cmd.Parameters.AddWithValue("$start",Day(start));cmd.Parameters.AddWithValue("$end",Day(end));
            using var r=cmd.ExecuteReader();var items=new List<ListeningTotal>();while(r.Read())items.Add(new(r.GetString(0),r.GetDouble(1)));return items;
        }
        string ranges=months?"substr(day,1,7)":"day";
        var totals=Query($"SELECT {ranges},SUM(seconds) FROM listening WHERE day BETWEEN $start AND $end GROUP BY {ranges} ORDER BY 1;");
        var lookup=totals.ToDictionary(x=>x.Name,x=>x.Seconds);var full=new List<ListeningTotal>();
        for(DateTime d=months?new DateTime(start.Year,start.Month,1):start.Date;d<=end;d=months?d.AddMonths(1):d.AddDays(1))
        {string key=months?d.ToString("yyyy-MM",CultureInfo.InvariantCulture):Day(d);full.Add(new(key,lookup.GetValueOrDefault(key)));}
        var tracks=Query("SELECT title||' · '||artist,SUM(seconds) FROM listening WHERE day BETWEEN $start AND $end GROUP BY path ORDER BY 2 DESC LIMIT 10;");
        var artists=Query("SELECT artist,SUM(seconds) FROM listening WHERE day BETWEEN $start AND $end GROUP BY artist ORDER BY 2 DESC LIMIT 10;");
        return new(totals.Sum(x=>x.Seconds),full,tracks,artists);
    }
    internal void MovePath(string oldPath,string newPath)
    {
        if(oldPath==newPath)return;
        using var db=Open();using var tx=db.BeginTransaction();using var cmd=db.CreateCommand();cmd.Transaction=tx;
        cmd.CommandText="INSERT INTO listening(day,path,title,artist,seconds) SELECT day,$new,title,artist,seconds FROM listening WHERE path=$old ON CONFLICT(day,path) DO UPDATE SET seconds=seconds+excluded.seconds; DELETE FROM listening WHERE path=$old; DELETE FROM tempo WHERE path=$old OR path=$new;";
        cmd.Parameters.AddWithValue("$new",newPath);cmd.Parameters.AddWithValue("$old",oldPath);cmd.ExecuteNonQuery();tx.Commit();
    }
    internal void Clear(){using var db=Open();using var cmd=db.CreateCommand();cmd.CommandText="DELETE FROM listening;";cmd.ExecuteNonQuery();}
    internal double? ReadTempo(string path,long stamp)
    {
        using var db=Open();using var cmd=db.CreateCommand();cmd.CommandText="SELECT bpm FROM tempo WHERE path=$path AND stamp=$stamp";cmd.Parameters.AddWithValue("$path",path);cmd.Parameters.AddWithValue("$stamp",stamp);
        return cmd.ExecuteScalar() is double d?d:null;
    }
    internal void SaveTempo(string path,long stamp,double bpm)
    {
        using var db=Open();using var cmd=db.CreateCommand();cmd.CommandText="INSERT INTO tempo(path,stamp,bpm) VALUES($path,$stamp,$bpm) ON CONFLICT(path) DO UPDATE SET stamp=excluded.stamp,bpm=excluded.bpm";
        cmd.Parameters.AddWithValue("$path",path);cmd.Parameters.AddWithValue("$stamp",stamp);cmd.Parameters.AddWithValue("$bpm",bpm);cmd.ExecuteNonQuery();
    }
}
