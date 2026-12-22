using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using System.Windows.Media.Imaging;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;

partial class PanelApp
{
    Window window;
    T Get<T>(string name) where T:class { return (T)window.FindName(name); }

    bool Single { get { return Get<RadioButton>("Single").IsChecked==true; } }
    Engine engine;
    Process target;
    bool weak;
    readonly Stopwatch elapsed=new Stopwatch();
    readonly DispatcherTimer timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(200)};
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern bool SetDllDirectory(string path);

    [STAThread] static int Main(string[] args)
    {
        string path=AppDomain.CurrentDomain.BaseDirectory;
        SetDllDirectory(path);
        ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
        bool restartAfterExit=false;
        #if TEST
        bool testing=args.Contains("--test");
#else
        bool testing=false;
#endif
        string report=Path.GetFullPath(Path.Combine(path,@"结果.txt"));
        try
        {
            bool first;
            using(var instance=new Mutex(true,testing?"NetworkPanelTest":"NetworkPanelLocal_v1",out first))
            {
                if(!first) { MessageBox.Show("网络控制工具已经运行，请使用原窗口。"); return 1; }
                var app=new PanelApp();
                app.Init();
                if(testing)
                {
                    app.Test(Path.GetDirectoryName(report));
#if TEST
                    TestFrame();
#endif
                    File.WriteAllText(report,"通过：进程点击展开、输入检索、回车、重复单击和切换同名进程、空白点击收起、原生圆角、无边框窗口最大化工作区、还原、最小化和关闭、主题保存和切换、断网状态关闭消息、版本显示、窗口多尺寸图标、界面渲染、输入检查、过滤器编译、IPv4 双向连接、IPv6 监听、双栈 UDP 归属、延迟队列、重复、断网与恢复、丢包。未加载驱动。");
                    return 0;
                }
                new Application().Run(app.window);
                restartAfterExit=app.restart;
                instance.ReleaseMutex();
            }
            // 释放单实例锁后再启动新版，避免新版误判为重复运行。
            if(restartAfterExit) { Process.Start(Assembly.GetExecutingAssembly().Location); }
            return 0;
        }
        catch(Exception e)
        {
            if(testing) { File.WriteAllText(report,e.ToString()); }
            else { MessageBox.Show("启动或运行失败。"+e.Message,"网络控制工具"); }
            return 1;
        }
    }
    void Init()
    {
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("UI"))
        { window=(Window)XamlReader.Load(stream); }
        // 共享可执行文件的多尺寸图标，让任务栏根据系统缩放选择合适的帧。
        using(var icon=Assembly.GetExecutingAssembly().GetManifestResourceStream("AppIcon"))
        {
            window.Icon=BitmapFrame.Create(icon,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
        }
        Get<Image>("Brand").Source=((BitmapFrame)window.Icon).Decoder.Frames.OrderByDescending(f=>f.PixelWidth).First();
        InitWindowFrame();
        InitTheme();
        window.Title="网络控制工具  v"+Updates.Current;
        Get<TextBlock>("Version").Text="v"+Updates.Current;
        Get<Button>("Update").Click+=CheckUpdate;
        InitSearch();
        Get<RadioButton>("Single").Checked+=delegate { Scope(); };
        Get<RadioButton>("All").Checked+=delegate { Scope(); };
        Get<Button>("Clear").Click+=delegate { for(int i=0;i<8;i++) { Get<CheckBox>("Use"+i).IsChecked=false; } };
        Get<Button>("Start").Click+=delegate { Begin(true); };
        Get<Button>("Cut").Click+=delegate
        {
            if(engine==null) { Begin(false); return; }
            if(engine.Offline && !weak) { End(); return; }
            engine.Switch(!engine.Offline);
            Display();
        };
        Get<Button>("Stop").Click+=delegate { End(); };
        window.Closing+=delegate { exiting=true; End(); };
        timer.Tick+=delegate
        {
            if(exiting || engine==null) { return; }
            string problem=engine.Error;
            if(target!=null && target.HasExited) { problem="目标进程已退出，模拟已停止。"; }
            if(problem!=null) { End(); MessageBox.Show(window,problem,"网络控制工具"); return; }
            Stats();
        };
        Reload();
        Scope();
        Display();
    }
    void Scope()
    {
        Get<Border>("SearchField").IsEnabled=Single;
        HideResults();
        Get<Button>("Refresh").IsEnabled=Single;
        Get<TextBlock>("Hint").Text=Single?"选择进程或输入进程编号。仅控制该进程可识别的网络连接，不含子进程和本机回环。":"整机模式影响所有程序，可能中断远程桌面。断网时无需勾选弱网设置。";
    }
    double Value(int i)
    {
        var box=Get<CheckBox>("Use"+i);
        if(box.IsChecked!=true) { return 0; }
        bool percent=i==2 || i==3 || i==4 || i==7;
        int max=percent?100:(i==6?1000000:10000);
        double n;
        bool valid=double.TryParse(Get<TextBox>("Val"+i).Text.Trim(),percent?NumberStyles.AllowDecimalPoint:NumberStyles.None,CultureInfo.InvariantCulture,out n);
        if(!valid || n<=0 || n>max) { throw new Exception(box.Content+"请输入大于零且不超过 "+max+" 的"+(percent?"数值。":"整数。")); }
        return n;
    }
    Rules Settings(bool effects)
    {
        var r=new Rules{Direction=Get<ComboBox>("Direction").SelectedIndex};
        if(Single)
        {
            string text=Processes.Text.Trim();
            if(chosen!=null) { text=chosen.Id.ToString(); }
            bool ok=int.TryParse(text,out r.Pid);
            if(!ok || r.Pid<=4 || r.Pid==Process.GetCurrentProcess().Id) { throw new Exception("请从列表选择目标进程，或输入有效的进程编号。"); }
        }
        if(effects)
        {
            r.Delay=(int)Value(0); r.Jitter=(int)Value(1); r.Loss=Value(2); r.Duplicate=Value(3);
            r.Shuffle=Value(4); r.Burst=(int)Value(5); r.Rate=(int)Value(6); r.Corrupt=Value(7);
            if(r.Delay+r.Jitter+r.Loss+r.Duplicate+r.Shuffle+r.Burst+r.Rate+r.Corrupt==0)
            { throw new Exception("请至少勾选一项弱网设置，或直接点击立即断网。"); }
        }
        return r;
    }
    void Begin(bool effects)
    {
        try
        {
            Rules rules=Settings(effects);
            string label="整台电脑";
            if(rules.Pid!=0)
            {
                target=Process.GetProcessById(rules.Pid);
                label=target.ProcessName+"（"+rules.Pid+"）";
                if(target.HasExited || (chosen!=null && chosen.Name!=target.ProcessName))
                { throw new Exception("目标进程已变化，请刷新列表。"); }
            }
            if(rules.Pid==0 || rules.Corrupt>0)
            {
                string warning=(rules.Pid==0?"将影响整台电脑，远程连接可能中断。\n":"")+(rules.Corrupt>0?"篡改可能损坏传输数据，请只在测试环境使用。\n":"");
                var reply=MessageBox.Show(window,warning+"确定继续吗？","确认模拟范围",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No);
                if(reply!=MessageBoxResult.Yes) { End(); return; }
            }
            weak=effects;
            engine=new Engine(rules,!effects);
            engine.Start();
            Get<TextBlock>("Summary").Text=label+"  ·  "+((ComboBoxItem)Get<ComboBox>("Direction").SelectedItem).Content;
            elapsed.Restart();
            Stats();
            Display();
            timer.Start();
        }
        catch(Exception e)
        {
            End();
            MessageBox.Show(window,e is ArgumentException?"进程不存在，请刷新后重新选择。":e.Message,"无法开始模拟");
        }
    }
    void Display()
    {
        bool active=engine!=null,cut=active && engine.Offline;
        Get<StackPanel>("Options").IsEnabled=!active;
        Get<Button>("Start").IsEnabled=!active;
        Get<Button>("Stop").IsEnabled=active;
        var button=Get<Button>("Cut");
        Get<TextBlock>("CutLabel").Text=cut?(weak?"恢复弱网模拟":"恢复联网"):"立即断网";
        System.Windows.Automation.AutomationProperties.SetName(button,Get<TextBlock>("CutLabel").Text);
        Get<System.Windows.Shapes.Path>("CutGlyph").Data=Geometry.Parse(cut?"M2 9 Q12 0 22 9 M6 13 Q12 8 18 13 M11 18 L12 19 13 18":"M3 3 L21 21 M2 9 Q4 7 6 7 M10 5 Q16 4 22 9 M6 13 Q9 10 12 11 M11 18 L12 19 13 18");
        button.Background=new SolidColorBrush(cut?Color.FromRgb(12,127,104):Color.FromRgb(195,60,78));
        Get<TextBlock>("State").Text=cut?"模拟断网中":active?"弱网模拟中":"未启用控制";
        Get<System.Windows.Shapes.Ellipse>("Dot").Fill=cut?Brushes.Salmon:active?Brushes.Gold:Brushes.Turquoise;
        if(active) { Get<TextBlock>("Hint").Text="停止全部模拟或关闭窗口即可解除控制。调整范围和参数前请先停止。"; }
        else { Scope(); Get<TextBlock>("Summary").Text="当前未拦截网络流量"; }
    }
    void Stats()
    {
        Get<TextBlock>("Stat0").Text=engine.Seen.ToString("N0");
        Get<TextBlock>("Stat1").Text=engine.Dropped.ToString("N0");
        Get<TextBlock>("Stat2").Text=engine.Waiting.ToString("N0");
        Get<TextBlock>("Stat3").Text=elapsed.Elapsed.ToString(@"hh\:mm\:ss");
    }
    void End()
    {
        timer.Stop();
        // 任务栏关闭、窗口关闭和手动停止共用释放流程，关闭时不再刷新界面。
        var running=engine;
        engine=null;
        if(running!=null) { running.Dispose(); }
        if(target!=null) { target.Dispose(); target=null; }
        if(exiting) { return; }
        Get<TextBlock>("Stat2").Text="0";
        Display();
    }
    static void Check(bool ok,string message) { if(!ok) { throw new Exception(message); } }
    [DllImport("user32.dll")]
    static extern IntPtr SendMessage(IntPtr hwnd,uint message,IntPtr w,IntPtr l);
    void RenderTheme(string folder,string file,int width=920,int height=723)
    {
        var content=(FrameworkElement)window.Content;
        FitLayout(width,height);
        content.Measure(new Size(width,height));
        content.Arrange(new Rect(0,0,width,height));
        content.UpdateLayout();
        Check(Get<StackPanel>("Options").DesiredSize.Height<=Get<Grid>("Body").ActualHeight,"完整布局 "+file);
        var mask=Get<Grid>("SettingsLayer");
        if(mask.Visibility==Visibility.Visible)
        {
            var origin=mask.TranslatePoint(new Point(0,0),content);
            Check(origin.X==0 && origin.Y==0 && mask.ActualWidth==width && mask.ActualHeight==height,"遮罩应覆盖整个客户区");
        }
        var backdrop=new DrawingVisual();
        using(var dc=backdrop.RenderOpen()) { dc.DrawRectangle(window.Background,null,new Rect(0,0,width,height)); }
        var bitmap=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
        bitmap.Render(backdrop);
        bitmap.Render(content);
        var encoder=new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using(var output=File.Create(Path.Combine(folder,file))) { encoder.Save(output); }
    }
    // 只在测试进程中创建不可见的原生窗口，验证窗口状态和工作区，不改变网络。
#if TEST
    [DllImport("user32.dll")] static extern int GetWindowRgn(IntPtr hwnd,IntPtr region);
    [DllImport("gdi32.dll")] static extern IntPtr CreateRectRgn(int left,int top,int right,int bottom);
    [DllImport("gdi32.dll")] static extern bool PtInRegion(IntPtr region,int x,int y);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
    static void CheckCorners(IntPtr hwnd)
    {
        IntPtr region=CreateRectRgn(0,0,1,1);
        try
        {
            int kind=GetWindowRgn(hwnd,region);
            Check(kind>1 && !PtInRegion(region,0,0) && PtInRegion(region,10,10),"窗口原生小圆角 "+kind);
        }
        finally { DeleteObject(region); }
    }
    void CheckPicker()
    {
        processList.Clear();
        processList.Add(new Entry{Name="Unity Hub",Id=1300});
        processList.Add(new Entry{Name="Unity",Id=1200});
        processList.Add(new Entry{Name="Unity",Id=1100});
        processList.Add(new Entry{Name="Other",Id=1400});
        var openClick=new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0,System.Windows.Input.MouseButton.Left);
        openClick.RoutedEvent=System.Windows.Input.Mouse.PreviewMouseDownEvent;
        Processes.RaiseEvent(openClick);
        Check(Results.IsVisible,"点击展开");
        Processes.Text="u";
        Processes.Text="uNiTy";
        window.UpdateLayout();
        Check(Results.IsVisible && Matches.Items.Count==3 && Matches.SelectedIndex==0,"输入实时过滤 "+window.IsLoaded);
        Processes.Text="Unity";
        window.UpdateLayout();
        RenderTheme(AppDomain.CurrentDomain.BaseDirectory,"进程搜索.png",(int)window.ActualWidth,(int)window.ActualHeight);
        var field=Get<Border>("SearchField");
        var host=Get<Grid>("ClientArea");
        var bottom=field.TranslatePoint(new Point(0,field.ActualHeight),host);
        var top=Results.TranslatePoint(new Point(),host);
        Check(top.Y>=bottom.Y && Math.Abs(top.X-bottom.X)<2,"候选列表位置");
        var keyboard=System.Windows.Input.Keyboard.PrimaryDevice;
        var source=PresentationSource.FromVisual(window);
        var enter=new System.Windows.Input.KeyEventArgs(keyboard,source,0,System.Windows.Input.Key.Enter);
        enter.RoutedEvent=System.Windows.Input.Keyboard.PreviewKeyDownEvent;
        Processes.RaiseEvent(enter);
        Check(enter.Handled && !Results.IsVisible && Settings(false).Pid==1100,"回车确认首项");
        foreach(int index in new[]{0,1,0})
        {
            OpenResults();
            window.UpdateLayout();
            var row=(ListBoxItem)Matches.ItemContainerGenerator.ContainerFromIndex(index);
            Check(row!=null && row.ActualHeight>0,"候选行可见");
            var click=new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0,System.Windows.Input.MouseButton.Left);
            click.RoutedEvent=System.Windows.Input.Mouse.PreviewMouseDownEvent;
            // 从具体行派发事件，走与外部点击收起逻辑相同的路由。
            row.RaiseEvent(click);
            Check(click.Handled && !Results.IsVisible && Settings(false).Pid==1100+index*100,"单击候选行 "+index);
        }
        OpenResults();
        Processes.Text="1200";
        Check(chosen==null && Matches.Items.Count==1 && Settings(false).Pid==1200,"按编号检索");
        Processes.Text="无匹配测试";
        Check(Matches.Items.Count==0 && Matches.SelectedIndex<0,"清空过期结果");
        Processes.Clear();
        Check(Matches.Items.Count==4,"清空检索");
        var outside=new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0,System.Windows.Input.MouseButton.Left);
        outside.RoutedEvent=System.Windows.Input.Mouse.PreviewMouseDownEvent;
        Get<Grid>("StatusBand").RaiseEvent(outside);
        Check(!Results.IsVisible,"点击空白区域收起");
    }

    static void TestFrame()
    {
        var panel=new PanelApp();
        panel.Init();
        var form=panel.window;
        form.ShowActivated=false;
        form.ShowInTaskbar=false;
        form.Opacity=0;
        form.Show();
        form.UpdateLayout();
        Check(form.WindowStyle==WindowStyle.None,"系统框仍可见");
        var maximize=panel.Get<Button>("Maximize");
        var minimize=panel.Get<Button>("Minimize");
        var close=panel.Get<Button>("CloseWindow");
        // 验证原生命中区域，避免按钮被标题栏拖动逻辑吞掉。
        var handle=new System.Windows.Interop.WindowInteropHelper(form).Handle;
        CheckCorners(handle);
        panel.CheckPicker();
        foreach(string name in new[]{"Minimize","Maximize","CloseWindow","Settings","Update"})
        {
            var control=panel.Get<Button>(name);
            Point point=control.PointToScreen(new Point(control.ActualWidth/2,control.ActualHeight/2));
            var packed=new IntPtr(((int)point.Y<<16)|((int)point.X&65535));
            var hit=SendMessage(handle,0x84,IntPtr.Zero,packed);
            Check(hit.ToInt32()==1,"顶栏按钮命中 "+name+" "+hit);
        }
        var headerPoint=form.PointToScreen(new Point(320,30));
        var titleHit=SendMessage(handle,0x84,IntPtr.Zero,new IntPtr(((int)headerPoint.Y<<16)|((int)headerPoint.X&65535)));
        Check(titleHit.ToInt32()==2,"标题栏拖动区域 "+titleHit);
        maximize.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        form.UpdateLayout();
        Check(form.WindowState==WindowState.Maximized && (string)maximize.ToolTip=="还原","最大化");
        var hwnd=new System.Windows.Interop.WindowInteropHelper(form).Handle;
        var info=new MonitorInfo { Size=Marshal.SizeOf(typeof(MonitorInfo)) };
        bool found=GetMonitorInfo(MonitorFromWindow(hwnd,2),ref info);
        var client=panel.Get<Grid>("ClientArea");
        var start=client.PointToScreen(new Point());
        var end=client.PointToScreen(new Point(client.ActualWidth,client.ActualHeight));
        Check(found && Math.Abs(start.X-info.Work.Left)<=2 && Math.Abs(start.Y-info.Work.Top)<=2 &&
            Math.Abs(end.X-info.Work.Right)<=2 && Math.Abs(end.Y-info.Work.Bottom)<=2,
            "最大化区域 "+start+" - "+end+"，目标 "+info.Work.Left+","+info.Work.Top+" - "+info.Work.Right+","+info.Work.Bottom);
        maximize.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(form.WindowState==WindowState.Normal && (string)maximize.ToolTip=="最大化","还原");
        minimize.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(form.WindowState==WindowState.Minimized,"最小化");
        form.WindowState=WindowState.Normal;
        panel.engine=new Engine(new Rules{Pid=Process.GetCurrentProcess().Id},true);
        close.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(panel.exiting && panel.engine==null && !form.IsVisible,"自定义关闭");
    }
#endif
    void Test(string folder)
    {
        var frame=window.Icon as BitmapFrame;
        Check(frame!=null && frame.Decoder.Frames.Count==10,"窗口多尺寸图标");
        Get<RadioButton>("LightTheme").IsChecked=true;
        Check(ReadTheme(themePath)==Theme.LightTheme,"浅色保存");
        RenderTheme(folder,"界面.png");
        Check(Get<StackPanel>("Options").DesiredSize.Height<=Get<Grid>("Body").ActualHeight,"默认尺寸应当完整显示");
        var picker=Processes;
        var entry=picker;
        Check(entry!=null && entry.Visibility==Visibility.Visible,"目标输入框");
        int samplePid=Process.GetCurrentProcess().Id+1;
        entry.Text=samplePid.ToString();
        Check(picker.Text==entry.Text && Settings(false).Pid==samplePid,"进程编号输入");

        Get<ComboBox>("Direction").SelectedIndex=2;
        Check(Settings(false).Direction==2,"收发方向");
        Get<ComboBox>("Direction").SelectedIndex=0;
        picker.Text="";
        Get<CheckBox>("Use0").IsChecked=true;
        Get<RadioButton>("DarkTheme").IsChecked=true;
        Check(ReadTheme(themePath)==Theme.DarkTheme,"深色保存");
        ApplyTheme(false);
        Check(window.Background==window.Resources["Canvas"] && ((SolidColorBrush)window.Background).Color.R==13,"固定深色");
        RenderTheme(folder,"深色.png");
        RenderTheme(folder,"紧凑.png",780,535);
        ShowSettings(true);
        RenderTheme(folder,"深色设置.png");
        Get<RadioButton>("LightTheme").IsChecked=true;
        RenderTheme(folder,"设置.png");
        RenderTheme(folder,"小窗设置.png",780,535);
        RenderTheme(folder,"宽屏设置.png",1450,875);
        ShowSettings(false);
        Check(Get<CheckBox>("Use0").IsChecked==true,"保留参数");
        Get<RadioButton>("SystemTheme").IsChecked=true;
        Check(ReadTheme(themePath)==Theme.SystemTheme,"跟随系统保存");
        ApplyTheme(true);
        Check(((SolidColorBrush)window.Background).Color.R==13,"系统深色");
        ApplyTheme(false);
        Check(((SolidColorBrush)window.Background).Color.R==242,"系统浅色");
        bool rejected=false;
        try { Settings(false); } catch { rejected=true; }
        Check(rejected,"未选择目标");
        Get<RadioButton>("All").IsChecked=true;
        Get<CheckBox>("Use0").IsChecked=true;
        Rules r=Settings(true);
        Check(r.Delay==100 && r.Pid==0,"输入");
        DriverFiles.Prepare();
        foreach(int pid in new[]{0,123})
        foreach(int direction in new[]{0,1,2})
        {
            r.Pid=pid; r.Direction=direction;
            bool compiled=Driver.WinDivertHelperCompileFilter(r.Filter,0,IntPtr.Zero,0,IntPtr.Zero,IntPtr.Zero);
            Check(compiled,r.Filter);
        }
        var modules=Process.GetCurrentProcess().Modules.Cast<ProcessModule>().Where(m=>m.ModuleName.EndsWith("WinDivert.dll",StringComparison.OrdinalIgnoreCase)).ToArray();
        Check(modules.Length==1 && modules[0].FileName.Contains("网络控制工具运行依赖"),"驱动库所在位置");
        var table=new Owners(false,false);
        table.Add("a",1); table.Add("a",2);
        Check(table.Resolve("a","b",null)==-1,"共享端口");
        foreach(bool six in new[]{false,true})
        {
            var ip=six?IPAddress.IPv6Loopback:IPAddress.Loopback;
            var listener=new TcpListener(ip,0);
            listener.Start();
            try
            {
                if(six)
                {
                    int dst=((IPEndPoint)listener.LocalEndpoint).Port;
                    byte[] sample=new byte[64];
                    ip.GetAddressBytes().CopyTo(sample,24);
                    sample[42]=(byte)(dst>>8); sample[43]=(byte)dst;
                    int listening=new Owners(true,true).Find(sample,40,false,0);
                    Check(listening==Process.GetCurrentProcess().Id,"六版地址监听归属");
                }
                else using(var client=new TcpClient(ip.AddressFamily))
                {
                    client.Connect((IPEndPoint)listener.LocalEndpoint);
                    using(var accepted=listener.AcceptTcpClient())
                    {
                        int src=((IPEndPoint)client.Client.LocalEndPoint).Port;
                        int dst=((IPEndPoint)listener.LocalEndpoint).Port;
                        byte[] packet=new byte[64];
                        ip.GetAddressBytes().CopyTo(packet,six?8:12);
                        ip.GetAddressBytes().CopyTo(packet,six?24:16);
                        packet[40]=(byte)(src>>8); packet[41]=(byte)src;
                        packet[42]=(byte)(dst>>8); packet[43]=(byte)dst;
                        var tcp=new Owners(true,six);
                        int outgoing=tcp.Find(packet,40,true,0);
                        int incoming=tcp.Find(packet,40,false,0);
                        Check(outgoing==Process.GetCurrentProcess().Id && incoming==outgoing,"双向连接归属");
                    }
                }
            }
            finally { listener.Stop(); }
            using(var udp=new UdpClient(new IPEndPoint(ip,0)))
            {
                int port=((IPEndPoint)udp.Client.LocalEndPoint).Port;
                byte[] sample=new byte[64];
                ip.GetAddressBytes().CopyTo(sample,six?8:12);
                sample[40]=(byte)(port>>8); sample[41]=(byte)port;
                int owner=new Owners(false,six).Find(sample,40,true,0);
                Check(owner==Process.GetCurrentProcess().Id,"本机端口归属");
            }
        }
        r.Duplicate=100;
        using(var e=new Engine(r,false))
        {
            byte[] b=new byte[80];
            e.Schedule(b,60,b,0,0);
            Check(e.Waiting==2,"重复");
            e.Switch(true);
            e.Schedule(b,60,b,0,0);
            Check(e.Waiting==0 && e.Dropped==3,"断网");
            e.Switch(false);
            e.Schedule(b,60,b,0,0);
            Check(e.Waiting==2,"恢复");
            r.Loss=100;
            e.Schedule(b,60,b,0,0);
            Check(e.Dropped==4,"丢包");
        }
        Check(Get<TextBlock>("Version").Text=="v"+Updates.Current,"版本信息");
        // 模拟任务栏发送关闭消息时仍处于进程断网状态，不加载内核驱动。
        target=Process.GetCurrentProcess();
        engine=new Engine(new Rules{Pid=target.Id},true);
        timer.Start();
        IntPtr hwnd=new System.Windows.Interop.WindowInteropHelper(window).EnsureHandle();
        SendMessage(hwnd,0x10,IntPtr.Zero,IntPtr.Zero);
        Check(exiting && engine==null && target==null && !timer.IsEnabled,"进程断网时关闭");
    }
}



