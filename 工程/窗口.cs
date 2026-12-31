using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;

partial class PanelApp
{
    [StructLayout(LayoutKind.Sequential)]
    struct Bounds { public int Left,Top,Right,Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    struct MonitorInfo { public int Size; public Bounds Display,Work; public uint Flags; }
    [DllImport("user32.dll")]
    static extern IntPtr MonitorFromWindow(IntPtr hwnd,uint flags);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    static extern bool GetMonitorInfo(IntPtr monitor,ref MonitorInfo info);

    static IntPtr FitMonitor(IntPtr hwnd,int message,IntPtr w,IntPtr l,ref bool handled)
    {
        // 无边框窗口最大化时只使用当前屏幕工作区，兼容任务栏在左侧或上方的布局。
        const int WM_GETMINMAXINFO=0x24;
        if(message!=WM_GETMINMAXINFO || l==IntPtr.Zero) { return IntPtr.Zero; }
        var info=new MonitorInfo { Size=Marshal.SizeOf(typeof(MonitorInfo)) };
        IntPtr display=MonitorFromWindow(hwnd,2);
        bool found=GetMonitorInfo(display,ref info);
        if(found)
        {
            // MINMAXINFO 的前一个 POINT 保留，随后是最大尺寸和位置，保留其余拖动约束。
            Marshal.WriteInt32(l,8,info.Work.Right-info.Work.Left);
            Marshal.WriteInt32(l,12,info.Work.Bottom-info.Work.Top);
            Marshal.WriteInt32(l,16,info.Work.Left-info.Display.Left);
            Marshal.WriteInt32(l,20,info.Work.Top-info.Display.Top);
            handled=true;
        }
        return IntPtr.Zero;
    }
    void RefreshWindowActions()
    {
        bool maximized=window.WindowState==WindowState.Maximized;
        var button=Get<Button>("Maximize");
        string label=maximized?"还原":"最大化";
        button.ToolTip=label;
        System.Windows.Automation.AutomationProperties.SetName(button,label);
        Get<System.Windows.Shapes.Path>("MaxGlyph").Data=Geometry.Parse(maximized?
            "M8 8 H16 V19 H5 V8 Z M9 5 H19 V15":
            "M7 5 H17 Q19 5 19 7 V17 Q19 19 17 19 H7 Q5 19 5 17 V7 Q5 5 7 5 Z");
    }
    void InitWindowFrame()
    {
        // 让系统处理拖动、双击、贴靠和边框缩放，仅将可点击控件交还给 WPF。
        WindowChrome.SetWindowChrome(window,new WindowChrome {
            CaptionHeight=54, ResizeBorderThickness=new Thickness(6),
            GlassFrameThickness=new Thickness(0), CornerRadius=new CornerRadius(9),
            UseAeroCaptionButtons=false
        });
        WindowChrome.SetIsHitTestVisibleInChrome(Get<StackPanel>("WindowActions"),true);
        WindowChrome.SetIsHitTestVisibleInChrome(Get<Button>("Settings"),true);
        WindowChrome.SetIsHitTestVisibleInChrome(Get<Button>("Update"),true);
        WindowChrome.SetIsHitTestVisibleInChrome(Get<Button>("OpenNotice"),true);
        window.SourceInitialized+=delegate {
            HwndSource.FromHwnd(new WindowInteropHelper(window).Handle).AddHook(FitMonitor);
        };
        window.StateChanged+=delegate { RefreshWindowActions(); };
        Get<Button>("Minimize").Click+=delegate { window.WindowState=WindowState.Minimized; };
        Get<Button>("Maximize").Click+=delegate {
            window.WindowState=window.WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized;
        };
        // 与任务栏关闭走同一个 Closing 事件，确保退出时结束模拟。
        Get<Button>("CloseWindow").Click+=delegate { window.Close(); };
    }
}
