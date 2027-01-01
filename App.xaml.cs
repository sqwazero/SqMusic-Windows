using System.IO;
using System.Windows;
namespace SqMusic;
public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        if(e.Args.Length==2&&e.Args[0]=="--self-test")
        {
            try{SelfTest.Run(e.Args[1]);Shutdown(0);}catch(Exception ex){File.WriteAllText(e.Args[1],ex.ToString());Shutdown(1);}
            return;
        }
        base.OnStartup(e);
        MainWindow=new MainWindow();
        MainWindow.Show();
    }
}
