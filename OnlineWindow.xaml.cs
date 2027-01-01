using System.Diagnostics;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;
namespace SqMusic;
public partial class OnlineWindow:Window
{
    private static readonly HttpClient client=new(){Timeout=TimeSpan.FromSeconds(15)};
    private record Result(string Title,string License,string Page);
    public string? SelectedUrl{get;private set;}
    public string SelectedTitle{get;private set;}="";
    public string SelectedArtist{get;private set;}="";
    public OnlineWindow(){InitializeComponent();}
    private async void Search_Click(object s,RoutedEventArgs e)=>await Search();
    private async void Query_KeyDown(object s,KeyEventArgs e){if(e.Key==Key.Enter)await Search();}
    private int generation;
    private async Task Search()
    {
        string q=Query.Text.Trim();if(q=="")return;
        int token=++generation;Message.Text="Поиск…";Results.ItemsSource=null;
        try
        {
            var url="https://commons.wikimedia.org/w/api.php?action=query&generator=search&gsrnamespace=6&gsrlimit=30&gsrsearch="+Uri.EscapeDataString("filetype:audio "+q)+"&prop=imageinfo&iiprop=url%7Cextmetadata%7Cmime&format=json&formatversion=2";
            using var request=new HttpRequestMessage(HttpMethod.Get,url);
            request.Headers.UserAgent.ParseAdd("SqMusic/0.2 (https://github.com/sqwazero/SqMusic-Windows)");
            using var response=await client.SendAsync(request);
            response.EnsureSuccessStatusCode();
            using var doc=JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            if(token!=generation)return;
            var list=new List<Result>();
            if(doc.RootElement.TryGetProperty("query",out var query)&&query.TryGetProperty("pages",out var pages))
            foreach(var page in pages.EnumerateArray())
            {
                if(!page.TryGetProperty("imageinfo",out var infos)||infos.GetArrayLength()==0)continue;
                var info=infos[0];
                if(!info.TryGetProperty("mime",out var mime)||!(mime.GetString()??"").StartsWith("audio/"))continue;
                if(!info.TryGetProperty("extmetadata",out var metadata)||!metadata.TryGetProperty("LicenseShortName",out var lic)||!lic.TryGetProperty("value",out var licenseValue))continue;
                string license=licenseValue.GetString()??"";
                if(!(license.StartsWith("CC BY",StringComparison.OrdinalIgnoreCase)||license.Equals("CC0",StringComparison.OrdinalIgnoreCase)||license.Contains("Public domain",StringComparison.OrdinalIgnoreCase)))continue;
                string title=(page.GetProperty("title").GetString()??"").Replace("File:","").Replace('_',' ');
                if(!info.TryGetProperty("descriptionurl",out var link))continue;
                string source=link.GetString()??"";
                if(!Uri.TryCreate(source,UriKind.Absolute,out var uri)||uri.Scheme!="https"||uri.Host!="commons.wikimedia.org")continue;
                list.Add(new(title,license,source));
            }
            Results.ItemsSource=list;Message.Text=list.Count>0?$"Найдено: {list.Count}. Выбери запись, чтобы проверить лицензию и прослушать на сайте.":"Нет записей с подходящей лицензией.";
        }
        catch(Exception ex){if(token==generation)Message.Text="Каталог недоступен: "+ex.Message;}
    }
    private void Source_Click(object s,RoutedEventArgs e){if(Results.SelectedItem is Result r)Open(r.Page);}
    private void Musopen_Click(object s,RoutedEventArgs e)=>Open("https://musopen.org/music/");
    private void Fma_Click(object s,RoutedEventArgs e)=>Open("https://freemusicarchive.org/");
    private void Open(string url){try{Process.Start(new ProcessStartInfo(url){UseShellExecute=true});}catch(Exception ex){Message.Text=ex.Message;}}
    private void Stream_Click(object s,RoutedEventArgs e)
    {
        if(!Uri.TryCreate(Url.Text.Trim(),UriKind.Absolute,out var u)||u.Scheme!="https"||!string.IsNullOrEmpty(u.UserInfo)){Message.Text="Введи прямую HTTPS-ссылку на разрешённый аудиофайл.";return;}
        if(MessageBox.Show("Подтверди, что у тебя есть право на прослушивание этой аудиоссылки.","Sq Music",MessageBoxButton.YesNo)==MessageBoxResult.Yes){SelectedUrl=u.AbsoluteUri;DialogResult=true;}
    }
}
