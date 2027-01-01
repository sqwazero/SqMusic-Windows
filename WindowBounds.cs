using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
namespace SqMusic;
internal static class WindowBounds
{
    internal const int GetMinMaxInfo=0x0024;
    [StructLayout(LayoutKind.Sequential)]internal struct PointI{public int X,Y;}
    [StructLayout(LayoutKind.Sequential)]internal struct RectI{public int Left,Top,Right,Bottom;}
    [StructLayout(LayoutKind.Sequential)]internal struct MonitorInfo{public int Size;public RectI Monitor,Work;public uint Flags;}
    [StructLayout(LayoutKind.Sequential)]internal struct MinMaxInfo{public PointI Reserved,MaxSize,MaxPosition,MinTrackSize,MaxTrackSize;}
    [DllImport("user32.dll")]private static extern IntPtr MonitorFromWindow(IntPtr hwnd,uint flags);
    [DllImport("user32.dll",CharSet=CharSet.Auto)] [return:MarshalAs(UnmanagedType.Bool)]private static extern bool GetMonitorInfo(IntPtr monitor,ref MonitorInfo info);
    private static bool TryMonitor(IntPtr hwnd,out MonitorInfo info)
    {
        info=new MonitorInfo{Size=Marshal.SizeOf<MonitorInfo>()};
        IntPtr monitor=MonitorFromWindow(hwnd,2);
        return monitor!=IntPtr.Zero&&GetMonitorInfo(monitor,ref info);
    }
    internal static MinMaxInfo ApplyWorkArea(MinMaxInfo value,RectI monitor,RectI work)
    {
        value.MaxPosition=new PointI{X=work.Left-monitor.Left,Y=work.Top-monitor.Top};
        value.MaxSize=new PointI{X=Math.Max(1,work.Right-work.Left),Y=Math.Max(1,work.Bottom-work.Top)};
        return value;
    }
    internal static IntPtr Handle(IntPtr hwnd,int msg,IntPtr wp,IntPtr lp,ref bool handled)
    {
        if(msg==GetMinMaxInfo&&lp!=IntPtr.Zero&&TryMonitor(hwnd,out var info))
        {
            var value=Marshal.PtrToStructure<MinMaxInfo>(lp);value=ApplyWorkArea(value,info.Monitor,info.Work);
            Marshal.StructureToPtr(value,lp,false);handled=true;
        }
        return IntPtr.Zero;
    }
    internal static Rect WorkArea(Window window)
    {
        var source=PresentationSource.FromVisual(window) as HwndSource;
        if(source?.CompositionTarget!=null&&TryMonitor(source.Handle,out var info))
        {
            var transform=source.CompositionTarget.TransformFromDevice;
            var topLeft=transform.Transform(new Point(info.Work.Left,info.Work.Top));
            var bottomRight=transform.Transform(new Point(info.Work.Right,info.Work.Bottom));
            return new Rect(topLeft,bottomRight);
        }
        return SystemParameters.WorkArea;
    }
    internal static Rect Fit(Rect proposed,Rect area,double minWidth,double minHeight)
    {
        double w=Math.Clamp(double.IsFinite(proposed.Width)?proposed.Width:minWidth,Math.Min(minWidth,area.Width),area.Width);
        double h=Math.Clamp(double.IsFinite(proposed.Height)?proposed.Height:minHeight,Math.Min(minHeight,area.Height),area.Height);
        double x=Math.Clamp(double.IsFinite(proposed.X)?proposed.X:area.Left,area.Left,Math.Max(area.Left,area.Right-w));
        double y=Math.Clamp(double.IsFinite(proposed.Y)?proposed.Y:area.Top,area.Top,Math.Max(area.Top,area.Bottom-h));
        return new Rect(x,y,w,h);
    }
    internal static void FitNormal(Window window)
    {
        if(window.WindowState!=WindowState.Normal)return;
        var area=WorkArea(window);
        // Reduce minimum dimensions only on screens with a smaller usable area.
        double minWidth=Math.Min(window.MinWidth,area.Width),minHeight=Math.Min(window.MinHeight,area.Height);
        var bounds=Fit(new Rect(double.IsFinite(window.Left)?window.Left:area.Left,double.IsFinite(window.Top)?window.Top:area.Top,window.Width,window.Height),area,minWidth,minHeight);
        window.MinWidth=minWidth;window.MinHeight=minHeight;window.Width=bounds.Width;window.Height=bounds.Height;window.Left=bounds.Left;window.Top=bounds.Top;
    }
}
