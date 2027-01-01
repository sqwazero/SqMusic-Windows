using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
namespace SqMusic;
public sealed record CatalogResult(string Title,string Artist,string Detail,string Source,string Stream,bool IsRadio)
{
    public bool CanPlay => !string.IsNullOrEmpty(Stream);
    public string ActionLabel => CanPlay ? "Слушать" : "Источник";
}
public static class CatalogService
{
    private static readonly HttpClient Client=new(){Timeout=TimeSpan.FromSeconds(12)};
    private static readonly string[] RadioHosts=["https://de1.api.radio-browser.info","https://fi1.api.radio-browser.info","https://all.api.radio-browser.info"];
    private static string Get(JsonElement obj,string name)=>obj.TryGetProperty(name,out var val)?val.ValueKind==JsonValueKind.String?val.GetString()??"":val.ToString():"";
    private static string LicenseValue(JsonElement meta,string field)=>meta.TryGetProperty(field,out var obj)?Get(obj,"value"):"";
    private static bool Https(string url)=>Uri.TryCreate(url,UriKind.Absolute,out var uri)&&uri.Scheme=="https"&&string.IsNullOrEmpty(uri.UserInfo)&&!string.IsNullOrEmpty(uri.Host);
    private static bool CommonsUrl(string url,string host)=>Https(url)&&new Uri(url).Host.Equals(host,StringComparison.OrdinalIgnoreCase);
    private static string Plain(string text)=>WebUtility.HtmlDecode(Regex.Replace(text,"<[^>]+>"," ")).Trim();
    private static async Task<string> Request(string url,CancellationToken cancel)
    {
        using var request=new HttpRequestMessage(HttpMethod.Get,url);
        request.Headers.UserAgent.ParseAdd("SqMusic/0.3 (https://github.com/sqwazero/SqMusic-Windows)");
        using var response=await Client.SendAsync(request,cancel);
        response.EnsureSuccessStatusCode();return await response.Content.ReadAsStringAsync(cancel);
    }
    public static async Task<List<CatalogResult>> SearchCommons(string query,CancellationToken cancel)
    {
        var url="https://commons.wikimedia.org/w/api.php?action=query&generator=search&gsrnamespace=6&gsrlimit=40&gsrsearch="+Uri.EscapeDataString("filetype:audio "+query)+"&prop=imageinfo&iiprop=url%7Cextmetadata%7Cmime&format=json&formatversion=2";
        return ParseCommons(await Request(url,cancel));
    }
    public static List<CatalogResult> ParseCommons(string json)
    {
        using var doc=JsonDocument.Parse(json);var list=new List<CatalogResult>();
        if(!doc.RootElement.TryGetProperty("query",out var query)||!query.TryGetProperty("pages",out var pages))return list;
        foreach(var page in pages.EnumerateArray())
        {
            if(!page.TryGetProperty("imageinfo",out var infos)||infos.GetArrayLength()==0)continue;
            var info=infos[0];var mime=Get(info,"mime");
            if(!mime.StartsWith("audio/",StringComparison.OrdinalIgnoreCase)||!info.TryGetProperty("extmetadata",out var meta))continue;
            var license=Plain(LicenseValue(meta,"LicenseShortName"));
            if(!(license.StartsWith("CC BY",StringComparison.OrdinalIgnoreCase)||license.StartsWith("CC0",StringComparison.OrdinalIgnoreCase)||license.Contains("Public domain",StringComparison.OrdinalIgnoreCase)))continue;
            var source=Get(info,"descriptionurl");if(!CommonsUrl(source,"commons.wikimedia.org"))continue;
            var title=Get(page,"title");if(title.StartsWith("File:"))title=title[5..];
            title=title.Replace('_',' ');
            string stream="";
            // Only rights-cleared public-domain/CC0 records with Windows-compatible media
            // receive direct playback. Other licensed results stay on their source pages.
            bool pd=license.Equals("Public domain",StringComparison.OrdinalIgnoreCase)||license.Equals("CC0",StringComparison.OrdinalIgnoreCase)||license.Equals("CC0 1.0",StringComparison.OrdinalIgnoreCase);
            var file=Get(info,"url");
            if(pd&&CommonsUrl(file,"upload.wikimedia.org")&&(mime=="audio/mpeg"||mime=="audio/wav"||mime=="audio/x-wav"||mime=="audio/mp4"))stream=file;
            list.Add(new(title,Plain(LicenseValue(meta,"Artist")),license,source,stream,false));
        }
        return list;
    }
    public static async Task<List<CatalogResult>> SearchRadio(string query,string filter,CancellationToken cancel)
    {
        // Public directory mirrors; fail over if a server is unavailable.
        var search="?hidebroken=true&order=votes&reverse=true&limit=100";
        if(!string.IsNullOrWhiteSpace(query))search+="&name="+Uri.EscapeDataString(query);
        if(!string.IsNullOrWhiteSpace(filter))search+="&tag="+Uri.EscapeDataString(filter);
        Exception? last=null;
        foreach(string host in RadioHosts)
        {
            cancel.ThrowIfCancellationRequested();
            try{return ParseRadio(await Request(host+"/json/stations/search"+search,cancel));}
            catch(Exception e) when(!cancel.IsCancellationRequested){last=e;}
        }
        throw new HttpRequestException("Каталог радио недоступен.",last);
    }
    public static List<CatalogResult> ParseRadio(string json)
    {
        using var doc=JsonDocument.Parse(json);var list=new List<CatalogResult>();var seen=new HashSet<string>();
        foreach(var row in doc.RootElement.EnumerateArray())
        {
            string name=Get(row,"name").Trim(),stream=Get(row,"url_resolved"),source=Get(row,"homepage"),codec=Get(row,"codec").ToUpperInvariant();
            if(name.Length==0||!Https(stream)||!seen.Add(stream)||!(codec is "MP3" or "AAC" or "AAC+" or "AACPLUS"))continue;
            if(Get(row,"lastcheckok")=="0"||Get(row,"hls")=="1")continue;
            var country=Get(row,"country");var bitrate=Get(row,"bitrate");var detail=string.Join(" · ",new[]{country,codec,bitrate=="0"||bitrate==""?"":bitrate+" кбит/с"}.Where(s=>s.Length>0));
            list.Add(new(name,string.IsNullOrWhiteSpace(country)?"Интернет-радио":country,detail,Https(source)?source:"",stream,true));
        }
        return list;
    }
}
