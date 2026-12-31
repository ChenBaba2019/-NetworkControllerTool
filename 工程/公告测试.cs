#if TEST
using System;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

partial class PanelApp
{
    // 测试使用隔离的版本记录。每次重新创建不可见窗口，走和正式启动相同的首次渲染事件。
    static void CheckNoticeLaunch(string path,Version version,bool expected)
    {
        var panel=new PanelApp();
        panel.Init();
        var form=panel.window;
        form.ShowActivated=false;
        form.ShowInTaskbar=false;
        form.Opacity=0;
        panel.QueueNoticeCheck(path,version);
        var frame=new DispatcherFrame();
        bool rendered=false;
        form.ContentRendered+=delegate { rendered=true; frame.Continue=false; };
        var timeout=new DispatcherTimer { Interval=TimeSpan.FromSeconds(3) };
        timeout.Tick+=delegate { frame.Continue=false; };
        timeout.Start();
        try
        {
            form.Show();
            if(!rendered) { Dispatcher.PushFrame(frame); }
            var layer=panel.Get<Grid>("NoticeLayer");
            var main=panel.Get<DockPanel>("MainPanel");
            var settings=panel.Get<Grid>("SettingsLayer");
            form.UpdateLayout();
            Check(rendered && layer.IsVisible==expected && main.IsEnabled!=expected,"启动时公告状态 "+version+" "+expected);
            if(!expected) { return; }
            Check(!settings.IsVisible && panel.Get<ItemsControl>("NoticeList").Items.Count>0,"公告内容和互斥");
            var keyboard=Keyboard.PrimaryDevice;
            var source=PresentationSource.FromVisual(form);
            var escape=new KeyEventArgs(keyboard,source,0,Key.Escape) { RoutedEvent=Keyboard.PreviewKeyDownEvent };
            form.RaiseEvent(escape);
            Check(escape.Handled && !layer.IsVisible && main.IsEnabled,"Esc 返回主界面");
            panel.OpenResults();
            panel.Get<Button>("OpenNotice").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(layer.IsVisible && !panel.Results.IsVisible,"查看公告时收回进程列表");
            panel.Get<Button>("CloseNotice").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(!layer.IsVisible && main.IsEnabled,"关闭重看的公告");
            panel.ShowNotice();
            var enter=new KeyEventArgs(keyboard,source,0,Key.Enter) { RoutedEvent=Keyboard.PreviewKeyDownEvent };
            form.RaiseEvent(enter);
            Check(enter.Handled && !layer.IsVisible && main.IsEnabled,"回车关闭公告");
        }
        finally
        {
            timeout.Stop();
            form.Close();
        }
    }

    static void TestNotices()
    {
        // 仅使用本次创建的测试副本，不接触用户的应用、备份、主题或版本记录。
        string folder=Path.Combine(Path.GetTempPath(),"公告验证-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        string path=Path.Combine(folder,"网络控制工具.exe");
        string record=Path.Combine(folder,NoticeHistory.FileName);
        string backup=null;
        try
        {
            byte[] bytes=File.ReadAllBytes(Assembly.GetExecutingAssembly().Location);
            File.WriteAllBytes(path,bytes);
            var current=Updates.Current;
            var next=new Version(current.Major,current.Minor,current.Build+1);
            var later=new Version(current.Major,current.Minor+1,0);
            CheckNoticeLaunch(path,current,false);
            Check(File.ReadAllText(record)==current.ToString(),"新安装建立版本记录");
            CheckNoticeLaunch(path,current,false);
            CheckNoticeLaunch(path,next,true);
            CheckNoticeLaunch(path,next,false);
            CheckNoticeLaunch(path,current,false);
            CheckNoticeLaunch(path,next,false);
            CheckNoticeLaunch(path,later,true);
            CheckNoticeLaunch(path,later,false);

            // 模拟没有版本记录的旧安装，通过原本的安装函数生成真实 GUID 备份。
            File.Delete(record);
            backup=Updates.Install(path,bytes);
            CheckNoticeLaunch(path,next,true);
            CheckNoticeLaunch(path,next,false);
            Check(File.ReadAllText(record)==next.ToString(),"从旧版迁移");
        }
        finally
        {
            if(backup!=null) { File.Delete(backup); }
            File.Delete(record);
            File.Delete(path);
            Directory.Delete(folder);
        }
    }
}
#endif
