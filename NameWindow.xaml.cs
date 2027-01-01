using System.Windows;
namespace SqMusic;
public partial class NameWindow:Window
{
    public string Result=>NameInput.Text.Trim();
    public NameWindow(string heading,string value){InitializeComponent();Heading.Text=heading;NameInput.Text=value;Loaded+=(_,_)=>{NameInput.Focus();NameInput.SelectAll();};}
    private void Save_Click(object s,RoutedEventArgs e){if(Result.Length>0)DialogResult=true;}
}
