using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

// 记录本目录启动过的最高版本。独立于主题偏好，回退、切换主题或手动重看均不重置。
static class NoticeHistory
{
    internal const string FileName="版本记录.txt";

    // 旧版没有启动记录，只在安装成功后留下“程序名.exe.32位GUID.bak”。
    // 仅查询匹配程序的版本资源，绝不运行或加载备份中的代码。
    static Version PreviousInstall(string executable)
    {
        string folder=Path.GetDirectoryName(executable);
        string prefix=Path.GetFileName(executable)+".";
        string original=FileVersionInfo.GetVersionInfo(executable).OriginalFilename;
        if(string.IsNullOrEmpty(original)) { return null; }
        Version latest=null;
        foreach(string candidate in Directory.EnumerateFiles(folder,prefix+"*.bak"))
        {
            string name=Path.GetFileNameWithoutExtension(candidate);
            if(!name.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)) { continue; }
            Guid id;
            bool matches=Guid.TryParseExact(name.Substring(prefix.Length),"N",out id);
            if(!matches) { continue; }
            FileVersionInfo info;
            try { info=FileVersionInfo.GetVersionInfo(candidate); }
            catch(IOException) { continue; }
            catch(UnauthorizedAccessException) { continue; }
            catch(System.ComponentModel.Win32Exception) { continue; }
            if(!string.Equals(info.OriginalFilename,original,StringComparison.OrdinalIgnoreCase)) { continue; }
            var version=new Version(info.FileMajorPart,info.FileMinorPart,info.FileBuildPart);
            if(version.Major==0 && version.Minor==0 && version.Build==0) { continue; }
            if(latest==null || version>latest) { latest=version; }
        }
        return latest;
    }

    internal static bool OnLaunch(string executable,Version current,Action show)
    {
        string path=Path.Combine(Path.GetDirectoryName(executable),FileName);
        try
        {
            Version previous=null;
            if(File.Exists(path))
            {
                Version.TryParse(File.ReadAllText(path).Trim(),out previous);
            }
            if(previous==null)
            {
                previous=PreviousInstall(executable);
            }
            if(previous!=null && current<=previous) { return true; }

            // 新解压的目录只登记版本。升级则先打开公告，避免下载失败或重启失败消耗展示机会。
            if(previous!=null)
            {
                show();
            }
            File.WriteAllText(path,current.ToString(3));
            return true;
        }
        catch(IOException) { return false; }
        catch(UnauthorizedAccessException) { return false; }
        catch(System.Security.SecurityException) { return false; }
    }
}

partial class PanelApp
{
    sealed class NoticeItem
    {
        public string Number { get; set; }
        public string Title { get; set; }
        public string Body { get; set; }
    }

    // 每行“标题|正文”。文案随签名的 EXE 一起更新，离线可读，只渲染纯文本。
    static List<NoticeItem> ReadNoticeItems()
    {
        var entries=new List<NoticeItem>();
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("ReleaseNotes"))
        using(var reader=new StreamReader(stream))
        {
            string line;
            while((line=reader.ReadLine())!=null)
            {
                if(string.IsNullOrWhiteSpace(line)) { continue; }
                int split=line.IndexOf('|');
                if(split<=0 || split>=line.Length-1) { continue; }
                entries.Add(new NoticeItem {
                    Number=(entries.Count+1).ToString("00"),
                    Title=line.Substring(0,split).Trim(),
                    Body=line.Substring(split+1).Trim()
                });
            }
        }
        return entries;
    }

    void InitNotices()
    {
        Get<ItemsControl>("NoticeList").ItemsSource=ReadNoticeItems();
        Get<Button>("OpenNotice").Click+=delegate { ShowNotice(); };
        Get<Button>("ReadNotice").Click+=delegate { DismissNotice(); };
        Get<Button>("CloseNotice").Click+=delegate { DismissNotice(); };
        window.PreviewKeyDown+=delegate(object sender,KeyEventArgs e)
        {
            if(Get<Grid>("NoticeLayer").Visibility!=Visibility.Visible) { return; }
            if(e.Key==Key.Escape || e.Key==Key.Enter)
            {
                e.Handled=true;
                DismissNotice();
            }
        };
    }

    // 此入口仅在主窗口第一次渲染完成后调用。窗口激活与手动查看都不改变版本记录。
    void QueueNoticeCheck(string executable,Version version)
    {
        EventHandler firstRender=null;
        firstRender=delegate
        {
            window.ContentRendered-=firstRender;
            if(exiting) { return; }
            bool recorded=NoticeHistory.OnLaunch(executable,version,ShowNotice);
            if(!recorded)
            {
                Get<TextBlock>("NoticeHint").Text="无法保存版本记录，请检查程序目录的写入权限。";
            }
        };
        window.ContentRendered+=firstRender;
    }

    void ShowNotice()
    {
        if(exiting) { return; }
        if(Get<Grid>("SettingsLayer").Visibility==Visibility.Visible)
        {
            ShowSettings(false);
        }
        HideResults();
        Get<DockPanel>("MainPanel").IsEnabled=false;
        Get<Grid>("NoticeLayer").Visibility=Visibility.Visible;
        Get<ScrollViewer>("NoticeScroll").ScrollToTop();
        Get<Button>("ReadNotice").Focus();
    }

    void DismissNotice()
    {
        Get<Grid>("NoticeLayer").Visibility=Visibility.Collapsed;
        Get<DockPanel>("MainPanel").IsEnabled=true;
        Get<Button>("OpenNotice").Focus();
    }
}
