using Forms=System.Windows.Forms;
using System.Windows;
namespace SqMusic;
internal sealed class TrayService:IDisposable
{
    private readonly Forms.NotifyIcon icon;
    private readonly Forms.ToolStripMenuItem play;
    private readonly System.Drawing.Icon appIcon;
    public TrayService(Action open,Action prev,Action toggle,Action next,Action exit)
    {
        var menu=new Forms.ContextMenuStrip();
        void Add(string name,Action action)=>menu.Items.Add(name,null,(_,_)=>Application.Current.Dispatcher.BeginInvoke(action));
        Add("Открыть Sq Music",open);menu.Items.Add(new Forms.ToolStripSeparator());
        Add("Предыдущий трек",prev);play=new Forms.ToolStripMenuItem("Воспроизвести",null,(_,_)=>Application.Current.Dispatcher.BeginInvoke(toggle));menu.Items.Add(play);Add("Следующий трек",next);
        menu.Items.Add(new Forms.ToolStripSeparator());Add("Выход",exit);
        try{appIcon=System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!)??(System.Drawing.Icon)System.Drawing.SystemIcons.Application.Clone();}catch{appIcon=(System.Drawing.Icon)System.Drawing.SystemIcons.Application.Clone();}
        icon=new Forms.NotifyIcon{Icon=appIcon,Text="Sq Music",ContextMenuStrip=menu,Visible=true};
        icon.DoubleClick+=(_,_)=>Application.Current.Dispatcher.BeginInvoke(open);
    }
    public void Update(string? title,bool playing){var text=string.IsNullOrWhiteSpace(title)?"Sq Music":"Sq Music · "+title;icon.Text=text.Length>63?text[..63]:text;play.Text=playing?"Пауза":"Воспроизвести";}
    public void Dispose(){icon.Visible=false;icon.ContextMenuStrip?.Dispose();icon.Dispose();appIcon.Dispose();}
}
