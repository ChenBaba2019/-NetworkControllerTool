using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Interop;
using System.Runtime.InteropServices;
using Microsoft.Win32;

partial class PanelApp
{
    enum Theme { SystemTheme, LightTheme, DarkTheme }
    Theme selectedTheme;
    readonly string themePath=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"主题设置.txt");
    HwndSource source;
    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd,int attribute,ref int value,int size);

    static bool WindowsDark()
    {
        try
        {
            object light=Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","AppsUseLightTheme",1);
            return light is int && (int)light==0;
        }
        catch(System.Security.SecurityException) { return false; }
        catch(UnauthorizedAccessException) { return false; }
        catch(IOException) { return false; }
    }

    static Theme ReadTheme(string file)
    {
        try
        {
            string value=File.ReadAllText(file).Trim();
            if(value=="浅色") { return Theme.LightTheme; }
            if(value=="深色") { return Theme.DarkTheme; }
        }
        catch(IOException) { }
        catch(UnauthorizedAccessException) { }
        return Theme.SystemTheme;
    }
    void Paint(string key,string light,string dark,bool night)
    {
        var brush=new SolidColorBrush((Color)ColorConverter.ConvertFromString(night?dark:light));
        brush.Freeze();
        window.Resources[key]=brush;
    }
    void ApplyTheme(bool systemDark)
    {
        bool dark=selectedTheme==Theme.DarkTheme || (selectedTheme==Theme.SystemTheme && systemDark);
        // 动态资源同时覆盖模板和下拉菜单，切换时不重建窗口或重置网络控制。
        Paint("Canvas","#F2F5FA","#0D1320",dark);
        Paint("Surface","#FFFFFF","#171F2E",dark);
        Paint("Ink","#142440","#F1F5FF",dark);
        Paint("Muted","#566A84","#A9B9D0",dark);
        Paint("Edge","#DFE6EF","#2C3A50",dark);
        Paint("Field","#F8FAFD","#101827",dark);
        Paint("Accent","#1659CA","#83B6FF",dark);
        Paint("Tint","#EAF2FF","#203755",dark);
        Paint("Track","#EBF0F7","#0D1522",dark);
        Paint("ScrollIdle","#89ACDF","#5076AE",dark);
        Paint("Rail","#A3B1C4","#536783",dark);
        Paint("Action","#1861D7","#2465D6",dark);
        if(source!=null)
        {
            int enabled=dark?1:0;
            int result=DwmSetWindowAttribute(source.Handle,20,ref enabled,4);
            if(result!=0) { DwmSetWindowAttribute(source.Handle,19,ref enabled,4); }
        }
        Get<TextBlock>("ThemeNote").Text=selectedTheme==Theme.SystemTheme?
            "跟随 Windows 应用颜色，当前为"+(dark?"深色。":"浅色。"):"已选"+(dark?"深色":"浅色")+"，不随系统颜色变化。";
    }
    IntPtr OnSystemChange(IntPtr hwnd,int message,IntPtr w,IntPtr l,ref bool handled)
    {
        // Windows 在更改应用颜色时广播 WM_SETTINGCHANGE。
        if(message==0x1A && selectedTheme==Theme.SystemTheme && !exiting)
        {
            window.Dispatcher.BeginInvoke(new Action(delegate {
                if(!exiting && selectedTheme==Theme.SystemTheme) { ApplyTheme(WindowsDark()); }
            }));
        }
        return IntPtr.Zero;
    }
    void ChangeTheme(object sender,RoutedEventArgs e)
    {
        var choice=(RadioButton)sender;
        selectedTheme=(Theme)Enum.Parse(typeof(Theme),choice.Name);
        ApplyTheme(WindowsDark());
        try { File.WriteAllText(themePath,choice.Content.ToString()); }
        catch(IOException) { ThemeWriteFailed(); }
        catch(UnauthorizedAccessException) { ThemeWriteFailed(); }
    }
    void ThemeWriteFailed()
    {
        Get<TextBlock>("ThemeNote").Text="主题已切换。无法保存到程序目录，仅本次生效。";
    }
    void ShowSettings(bool open)
    {
        var layer=Get<Grid>("SettingsLayer");
        Get<DockPanel>("MainPanel").IsEnabled=!open;
        layer.Visibility=open?Visibility.Visible:Visibility.Collapsed;
        if(open) { Get<RadioButton>(selectedTheme.ToString()).Focus(); }
        else { Get<Button>("Settings").Focus(); }
    }
    void UpdateCount(object sender,RoutedEventArgs e)
    {
        int count=0;
        for(int i=0;i<8;i++)
        {
            if(Get<CheckBox>("Use"+i).IsChecked==true) { count++; }
        }
        Get<TextBlock>("Count").Text=count==0?"可同时启用多项":"已启用 "+count+" 项";
    }
    void FitLayout(double width,double height)
    {
        // 小屏先减少留白，保留字号。低于最小可读布局时才交给 Viewbox 整体缩放。
        if(width<=0 || height<=0) { return; }
        bool compact=height<715 || width<880;
        height=Math.Max(1,height-61);
        double baseHeight=compact?546:662;
        double baseWidth=compact?815:920;
        double scale=Math.Min(1,Math.Min(width/baseWidth,height/baseHeight));
        var root=Get<Grid>("CanvasRoot");
        root.Width=Math.Min(1320,width/scale);
        root.Height=compact?Math.Max(baseHeight,Math.Min(height/scale,651)):662;
        Get<Grid>("Gutter").Margin=compact?new Thickness(14,0,14,10):new Thickness(22,0,22,18);
        Get<Grid>("StatusBand").Height=compact?72:94;
        var range=Get<Border>("ScopeBox");
        range.Padding=compact?new Thickness(14,8,14,8):new Thickness(18,14,18,14);
        range.Margin=new Thickness(0,0,0,compact?8:14);
        foreach(FrameworkElement row in Get<System.Windows.Controls.Primitives.UniformGrid>("Rows").Children)
        {
            row.Height=compact?Math.Min(63,49+Math.Floor((root.Height-baseHeight)/4)):63;
        }
    }

    void InitTheme()
    {
        // 先按工作区限制初始大小。小窗口完整缩放，宽屏把额外空间分配给两列。
        window.Height=Math.Min(window.Height,SystemParameters.WorkArea.Height);
        window.Width=Math.Min(window.Width,SystemParameters.WorkArea.Width);
        window.SizeChanged+=delegate {
            var client=(FrameworkElement)window.Content;
            FitLayout(client.ActualWidth,client.ActualHeight);
        };
        selectedTheme=ReadTheme(themePath);
        Get<RadioButton>(selectedTheme.ToString()).IsChecked=true;
        foreach(Theme theme in Enum.GetValues(typeof(Theme)))
        {
            Get<RadioButton>(theme.ToString()).Checked+=ChangeTheme;
        }
        Get<Button>("Settings").Click+=delegate { ShowSettings(true); };
        Get<Button>("Done").Click+=delegate { ShowSettings(false); };
        window.PreviewKeyDown+=delegate(object sender,KeyEventArgs e)
        {
            if(e.Key==Key.Escape && Get<Grid>("SettingsLayer").Visibility==Visibility.Visible)
            {
                ShowSettings(false);
                e.Handled=true;
            }
        };
        // 从最小化恢复时再次核对，兼顾未收到系统广播的会话。
        window.Activated+=delegate {
            if(!exiting && selectedTheme==Theme.SystemTheme) { ApplyTheme(WindowsDark()); }
        };
        window.SourceInitialized+=delegate {
            source=HwndSource.FromHwnd(new WindowInteropHelper(window).Handle);
            source.AddHook(OnSystemChange);
            ApplyTheme(WindowsDark());
        };
        window.Closed+=delegate { if(source!=null && !source.IsDisposed) { source.RemoveHook(OnSystemChange); } };
        for(int i=0;i<8;i++)
        {
            var box=Get<CheckBox>("Use"+i);
            box.Checked+=UpdateCount;
            box.Unchecked+=UpdateCount;
        }
        UpdateCount(null,null);
        ApplyTheme(WindowsDark());
    }
}
