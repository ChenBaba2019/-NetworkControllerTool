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
    // 界面主题对应设置中的同名单选按钮。
    enum Theme
    {
        // 读取 Windows 应用颜色。
        SystemTheme,
        // 固定浅色。
        LightTheme,
        // 固定深色。
        DarkTheme,
        // 新年夜景，所有动画跟随主题动效开关。
        NewYearTheme
    }
    ThemeMotion motion;
    GoldenSky sky;
    FestivalCrackers firecrackers;
    Brush regularSky;
    CheckBox MotionSwitch { get { return Get<CheckBox>("ShowMotion"); } }

    void StyleFestival(bool festive)
    {
        var strip=Get<Border>("StatusPanel");
        var column=Get<ColumnDefinition>("StateColumn");
        var title=Get<StackPanel>("StateText");
        var brand=Get<Image>("Brand");
        var show=festive?Visibility.Visible:Visibility.Collapsed;
        Get<Border>("FestivalMark").Visibility=show;
        Get<StackPanel>("NewYearGreeting").Visibility=show;
        Get<Grid>("FestivalArt").Visibility=show;
        Get<Canvas>("LuckyClouds").Visibility=show;
        brand.Visibility=festive?Visibility.Collapsed:Visibility.Visible;
        Get<System.Windows.Shapes.Path>("BlueWave").Visibility=brand.Visibility;
        strip.Background=festive?(Brush)window.Resources["RedSky"]:regularSky;
        // 给烟花留出独立空间，避免长进程名与统计数据被覆盖。
        column.Width=new GridLength(festive?2.73:1.6,GridUnitType.Star);
        title.Margin=festive?new Thickness(79,0,9,0):new Thickness(23,0,10,0);
        title.HorizontalAlignment=festive?HorizontalAlignment.Left:HorizontalAlignment.Stretch;
        title.MaxWidth=festive?145:double.PositiveInfinity;
        if(festive)
        {
            window.Resources["Canvas"]=window.Resources["Vermilion"];
            window.Resources["Action"]=window.Resources["GoldLeaf"];
            Get<TextBlock>("ThemeNote").Text="关闭动效后，烟花停止播放，鞭炮保持静止，灯笼常亮。";
        }
        ApplyMotion();
    }

    void DrawFestival(double seconds)
    {
        double time=seconds+0.42;
        sky.SetPhase(time);
        firecrackers.SetPhase(time,true);
    }

    void ApplyMotion()
    {
        // 全局偏好和当前主题分开判断。切到静态主题不改变用户的开关选择。
        bool play=MotionSwitch.IsChecked==true && selectedTheme==Theme.NewYearTheme;
        sky.SetEnabled(play);
        if(play)
        {
            motion.SetRenderer(DrawFestival);
        }
        else
        {
            motion.SetRenderer(null);
            firecrackers.SetPhase(0,false);
        }
    }

    // 首行保留原有的中文主题名，第二行保存所有主题共用的动效偏好。
    void SaveAppearance()
    {
        var choice=Get<RadioButton>(selectedTheme.ToString());
        string text=choice.Content.ToString();
        if(MotionSwitch.IsChecked!=true)
        {
            text+=Environment.NewLine+"主题动效=关";
        }
        try { File.WriteAllText(themePath,text); }
        catch(IOException) { ThemeWriteFailed(); }
        catch(UnauthorizedAccessException) { ThemeWriteFailed(); }
    }
    void ChangeMotion(object sender,RoutedEventArgs e)
    {
        ApplyMotion();
        SaveAppearance();
    }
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
        bool motionEnabled;
        return ReadTheme(file,out motionEnabled);
    }
    static Theme ReadTheme(string file,out bool motionEnabled)
    {
        motionEnabled=true;
        try
        {
            string[] lines=File.ReadAllLines(file);
            if(lines.Length==0) { return Theme.SystemTheme; }
            // 旧预览版只有烟花开关。曾经关闭过动画的用户在升级后仍保持静态。
            motionEnabled=Array.IndexOf(lines,"主题动效=关")<0 && Array.IndexOf(lines,"烟花=关")<0;
            string value=lines[0].Trim();
            if(value=="新年") { return Theme.NewYearTheme; }
            if(value=="浅色") { return Theme.LightTheme; }
            if(value=="深色") { return Theme.DarkTheme; }
        }
        catch(IOException) { }
        catch(UnauthorizedAccessException) { }
        return Theme.SystemTheme;
    }
    void Paint(string key,string light,string dark,string festive,bool night)
    {
        var brush=new SolidColorBrush((Color)ColorConverter.ConvertFromString(selectedTheme==Theme.NewYearTheme?festive:(night?dark:light)));
        brush.Freeze();
        window.Resources[key]=brush;
    }
    void ApplyTheme(bool systemDark)
    {
        bool festive=selectedTheme==Theme.NewYearTheme;
        bool dark=festive || selectedTheme==Theme.DarkTheme || (selectedTheme==Theme.SystemTheme && systemDark);
        // 动态资源同时覆盖模板和下拉菜单，切换时不重建窗口或重置网络控制。
        Paint("Canvas","#F2F5FA","#0D1320","#D31F1D",dark);
        Paint("Surface","#FFFFFF","#171F2E","#FFDF96",dark);
        Paint("Ink","#142440","#F1F5FF","#591712",dark);
        Paint("Muted","#566A84","#A9B9D0","#783721",dark);
        Paint("Edge","#DFE6EF","#2C3A50","#EB9D53",dark);
        Paint("Field","#F8FAFD","#101827","#FFE8B2",dark);
        Paint("Accent","#1659CA","#83B6FF","#A30D17",dark);
        Paint("Tint","#EAF2FF","#203755","#FFDE88",dark);
        Paint("Track","#EBF0F7","#0D1522","#F9B36A",dark);
        Paint("ScrollIdle","#89ACDF","#5076AE","#AD4E2D",dark);
        Paint("Rail","#A3B1C4","#536783","#B37953",dark);
        Paint("Action","#1861D7","#2465D6","#F6AB32",dark);
        Paint("SummaryInk","#D0E1FA","#D0E1FA","#FFF0BE",dark);
        Paint("StatInk","#C0D7F6","#C0D7F6","#FFE8AA",dark);
        Paint("StartInk","#FFFFFF","#FFFFFF","#7E240A",dark);
        Paint("SwitchOn","#1861D7","#2465D6","#D81417",dark);
        // 主面板用杏金色底，输入框与文字分别取色，避免红底上的标题和提示跟随正文变暗。
        Paint("IconPlate","#EAF2FF","#203755","#CE1B18",dark);
        Paint("IconLine","#1659CA","#83B6FF","#FFEB97",dark);
        Paint("SelectedFill","#FFFFFF","#171F2E","#BF1515",dark);
        Paint("SelectedInk","#1659CA","#83B6FF","#FFF0A2",dark);
        Paint("PanelEdge","#DFE6EF","#2C3A50","#FFE477",dark);
        window.Resources["PanelFill"]=festive?window.Resources["ApricotPaper"]:window.Resources["Surface"];
        Paint("HeaderInk","#142440","#F1F5FF","#FFF8DA",dark);
        Paint("HintInk","#566A84","#A9B9D0","#FFF6DD",dark);
        Paint("CutFill","#C33C4E","#C33C4E","#AB101C",dark);
        Paint("CutEdge","#00000000","#00000000","#FFDE85",dark);
        Paint("Veil","#82061022","#82061022","#8C460C0C",dark);
        if(source!=null)
        {
            int enabled=dark?1:0;
            int result=DwmSetWindowAttribute(source.Handle,20,ref enabled,4);
            if(result!=0) { DwmSetWindowAttribute(source.Handle,19,ref enabled,4); }
        }
        Get<TextBlock>("ThemeNote").Text=selectedTheme==Theme.SystemTheme?
            "跟随 Windows 应用颜色，当前为"+(dark?"深色。":"浅色。"):"已选"+(dark?"深色":"浅色")+"，不随系统颜色变化。";
        StyleFestival(festive);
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
        SaveAppearance();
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
        regularSky=Get<Border>("StatusPanel").Background;
        motion=new ThemeMotion(window);
        sky=new GoldenSky(Get<Border>("LanternBloom"));
        firecrackers=new FestivalCrackers((ImageSource)window.Resources["CrackerGlyph"]);
        Get<Canvas>("CrackerArt").Children.Add(firecrackers);
        Get<Grid>("SkyHost").Children.Add(sky);
        bool motionEnabled;
        selectedTheme=ReadTheme(themePath,out motionEnabled);
        MotionSwitch.IsChecked=motionEnabled;
        MotionSwitch.Checked+=ChangeMotion;
        MotionSwitch.Unchecked+=ChangeMotion;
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
