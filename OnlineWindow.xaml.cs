using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Controls;
namespace SqMusic;
public partial class OnlineWindow:Window
{
    private CancellationTokenSource? searchCancel;
    private bool radio,loaded,preview;
    private string tag="";
    public CatalogResult? SelectedResult{get;private set;}
    public OnlineWindow(bool openRadio=false)
    {
        InitializeComponent();loaded=true;SetMode(openRadio);
        Closed+=(_,_)=>searchCancel?.Cancel();
        Loaded+=async (_,_)=>{if(radio&&!preview)await Search();};
    }
    public void PreparePreview(bool isRadio)
    {
        preview=true;SetMode(isRadio);
        Results.ItemsSource=isRadio?new List<CatalogResult>{
            new("Лунная волна","Демо","Россия · MP3 · 128 кбит/с","","https://example.org/one",true),
            new("Ночной джаз","Демо","MP3 · 192 кбит/с","","https://example.org/two",true),
            new("Город FM","Демо","AAC · 96 кбит/с","","https://example.org/three",true),
            new("Мягкий свет","Демо","MP3 · 128 кбит/с","","https://example.org/four",true)
        }:new List<CatalogResult>{
            new("Открытая запись · фортепиано","Демо","Public domain","","https://example.org/one",false),
            new("Камерная музыка","Демо","CC BY-SA 4.0","","",false)
        };
        Message.Text="Демонстрационные результаты · не реальные станции.";Results.SelectedIndex=0;
    }
    private void SetMode(bool isRadio)
    {
        searchCancel?.Cancel();radio=isRadio;tag="";Results.ItemsSource=null;
        PageTitle.Text=radio?"Интернет-радио":"Онлайн-музыка";
        PageSubtitle.Text=radio?"Открытые радиостанции · Radio Browser":"Wikimedia Commons · открытые записи";
        Hint.Text=radio?"Название радиостанции":"Название записи или исполнитель";
        MusicTab.Background=(Brush)new BrushConverter().ConvertFrom(radio?"#2A2938":"#52416B")!;
        RadioTab.Background=(Brush)new BrushConverter().ConvertFrom(radio?"#52416B":"#2A2938")!;
        RadioFilters.Visibility=radio?Visibility.Visible:Visibility.Collapsed;
        MusicLinks.Visibility=radio?Visibility.Collapsed:Visibility.Visible;
        Message.Text=radio?"Поиск прямых HTTPS-потоков MP3/AAC.":"Введи название для поиска.";
    }
    private async void Music_Click(object s,RoutedEventArgs e){SetMode(false);if(Query.Text.Trim()!="")await Search();}
    private async void Radio_Click(object s,RoutedEventArgs e){SetMode(true);await Search();}
    private async void Filter_Click(object s,RoutedEventArgs e){tag=(s as Button)?.Tag?.ToString()??"";await Search();}
    private async void Search_Click(object s,RoutedEventArgs e)=>await Search();
    private async void Query_KeyDown(object s,KeyEventArgs e){if(e.Key==Key.Enter){e.Handled=true;await Search();}}
    private void Query_Changed(object s,TextChangedEventArgs e){if(loaded)Hint.Visibility=Query.Text.Length==0?Visibility.Visible:Visibility.Collapsed;}
    private void Url_Changed(object s,TextChangedEventArgs e){if(loaded)UrlHint.Visibility=Url.Text.Length==0?Visibility.Visible:Visibility.Collapsed;}
    private async Task Search()
    {
        string q=Query.Text.Trim();if(!radio&&q==""){Message.Text="Введи название.";return;}
        searchCancel?.Cancel();var tokenSource=new CancellationTokenSource();searchCancel=tokenSource;
        Message.Text="Поиск…";Results.ItemsSource=null;
        try
        {
            var list=radio?await CatalogService.SearchRadio(q,tag,tokenSource.Token):await CatalogService.SearchCommons(q,tokenSource.Token);
            if(tokenSource.IsCancellationRequested)return;
            Results.ItemsSource=list;Message.Text=list.Count>0?$"Найдено: {list.Count}. Выбери запись.":"Подходящих результатов нет. Попробуй другое название.";
        }
        catch(OperationCanceledException) when(tokenSource.IsCancellationRequested){}
        catch(Exception ex){if(!tokenSource.IsCancellationRequested)Message.Text="Каталог недоступен: "+ex.Message;}
        finally{if(searchCancel==tokenSource)searchCancel=null;tokenSource.Dispose();}
    }
    private void Result_Changed(object s,SelectionChangedEventArgs e)
    {
        if(!loaded)return;
        var item=Results.SelectedItem as CatalogResult;
        SourceButton.IsEnabled=item?.Source.Length>0;
        PlayResultButton.IsEnabled=item?.CanPlay==true;
        if(item!=null)Message.Text=item.CanPlay?"Можно слушать в плеере.":"Открой страницу источника для проверки лицензии и прослушивания.";
    }
    private void Result_DoubleClick(object s,MouseButtonEventArgs e){if(Results.SelectedItem is CatalogResult r){if(r.CanPlay)Select(r);else Open(r.Source);}}
    private void PlayResult_Click(object s,RoutedEventArgs e){if(Results.SelectedItem is CatalogResult r&&r.CanPlay)Select(r);}
    private void Select(CatalogResult result){SelectedResult=result;DialogResult=true;}
    private void Source_Click(object s,RoutedEventArgs e){if(Results.SelectedItem is CatalogResult r)Open(r.Source);}
    private void Musopen_Click(object s,RoutedEventArgs e)=>Open("https://musopen.org/music/");
    private void Fma_Click(object s,RoutedEventArgs e)=>Open("https://freemusicarchive.org/");
    private void Open(string url){if(string.IsNullOrWhiteSpace(url))return;try{Process.Start(new ProcessStartInfo(url){UseShellExecute=true});}catch(Exception ex){Message.Text=ex.Message;}}
    private void Stream_Click(object s,RoutedEventArgs e)
    {
        if(!Uri.TryCreate(Url.Text.Trim(),UriKind.Absolute,out var u)||u.Scheme!="https"||!string.IsNullOrEmpty(u.UserInfo)){Message.Text="Введи прямую HTTPS-ссылку на разрешённый аудиофайл.";return;}
        if(MessageBox.Show("Подтверди, что у тебя есть право на прослушивание этой аудиоссылки.","Sq Music",MessageBoxButton.YesNo)==MessageBoxResult.Yes)Select(new("","","Пользовательская ссылка","",u.AbsoluteUri,false));
    }
}
