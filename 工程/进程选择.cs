using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

partial class PanelApp
{
    sealed class Entry
    {
        public string Name { get; set; }
        public int Id { get; set; }
        public string Label { get { return Name+"  ·  "+Id; } }
    }

    readonly List<Entry> processList=new List<Entry>();
    Entry chosen;
    bool writingChoice;
    TextBox Processes { get { return Get<TextBox>("Processes"); } }
    ListBox Matches { get { return Get<ListBox>("Matches"); } }
    Border Results { get { return Get<Border>("Results"); } }

    void Reload()
    {
        processList.Clear();
        int self=Process.GetCurrentProcess().Id;
        foreach(var process in Process.GetProcesses())
        {
            using(process)
            {
                if(process.Id<=4 || process.Id==self) { continue; }
                try
                {
                    processList.Add(new Entry { Id=process.Id, Name=process.ProcessName });
                }
                catch(InvalidOperationException) { /* 枚举期间进程可能已退出。 */ }
                catch(System.ComponentModel.Win32Exception) { /* 无权读取的进程不参与匹配。 */ }
            }
        }
        if(chosen!=null && !processList.Any(p=>p.Id==chosen.Id && p.Name==chosen.Name))
        {
            chosen=null;
            Processes.Clear();
        }
    }
    static int Rank(Entry item,string query)
    {
        if(query.Length==0) { return 0; }
        string id=item.Id.ToString();
        if(id==query || item.Name.Equals(query,StringComparison.OrdinalIgnoreCase)) { return 0; }
        if(item.Name.StartsWith(query,StringComparison.OrdinalIgnoreCase) || id.StartsWith(query)) { return 1; }
        if(item.Name.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0 || id.Contains(query)) { return 2; }
        return 3;
    }
    void FindProcesses()
    {
        // 再次打开已选项时保留同名实例的切换入口，输入新字符后才解除原选择。
        string query=chosen==null?Processes.Text.Trim():chosen.Name;
        if(query.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)) { query=query.Substring(0,query.Length-4); }
        var rows=processList.Select(p=>new { Item=p, Score=Rank(p,query) })
            .Where(row=>row.Score<3).OrderBy(row=>row.Score)
            .ThenBy(row=>row.Item.Name,StringComparer.OrdinalIgnoreCase).ThenBy(row=>row.Item.Id)
            .Select(row=>row.Item).ToList();
        Matches.ItemsSource=rows;
        Get<TextBlock>("EmptyMatches").Visibility=rows.Count==0?Visibility.Visible:Visibility.Collapsed;
        if(rows.Count>0)
        {
            int index=chosen==null?0:rows.FindIndex(p=>p.Id==chosen.Id);
            Highlight(Math.Max(0,index));
        }
    }
    void Highlight(int index)
    {
        if(Matches.Items.Count==0) { return; }
        Matches.SelectedIndex=Math.Max(0,Math.Min(index,Matches.Items.Count-1));
        Matches.ScrollIntoView(Matches.SelectedItem);
    }
    void OpenResults()
    {
        if(!Processes.IsEnabled || !window.IsLoaded || exiting) { return; }
        FindProcesses();
        Results.Visibility=Visibility.Visible;
        AlignResults();
    }
    void AlignResults()
    {
        if(Results.Visibility!=Visibility.Visible) { return; }
        // 同一窗口内浮层使用客户区坐标，紧凑布局下也与缩放后的输入框对齐。
        var host=Get<Grid>("ClientArea");
        var input=Get<Border>("SearchField");
        var start=input.TranslatePoint(new Point(0,input.ActualHeight),host);
        var end=input.TranslatePoint(new Point(input.ActualWidth,input.ActualHeight),host);
        Results.Width=Math.Max(1,end.X-start.X);
        Results.Margin=new Thickness(start.X,start.Y+4,0,0);
        Matches.MaxHeight=Math.Max(36,Math.Min(264,host.ActualHeight-start.Y-30));
    }
    void HideResults()
    {
        Results.Visibility=Visibility.Collapsed;
    }
    void Choose(Entry item)
    {
        if(item==null) { return; }
        // 不依赖 SelectionChanged：首次点击默认高亮项、重复点击同一项都必须确认。
        writingChoice=true;
        try
        {
            chosen=item;
            Processes.Text=item.Label;
            Processes.CaretIndex=Processes.Text.Length;
        }
        finally { writingChoice=false; }
        HideResults();
        Keyboard.ClearFocus();
    }
    void Navigate(object sender,KeyEventArgs e)
    {
        if(e.Key==Key.Escape || e.Key==Key.Tab)
        {
            HideResults();
            if(e.Key==Key.Escape) { e.Handled=true; Keyboard.ClearFocus(); }
            return;
        }
        if(e.Key!=Key.Down && e.Key!=Key.Up && e.Key!=Key.Enter) { return; }
        e.Handled=true;
        bool open=Results.Visibility==Visibility.Visible;
        if(!open) { OpenResults(); }
        if(e.Key==Key.Enter)
        {
            Choose(Matches.SelectedItem as Entry);
            return;
        }
        if(open) { Highlight(Matches.SelectedIndex+(e.Key==Key.Down?1:-1)); }
    }
    void InitSearch()
    {
        var field=Get<Border>("SearchField");
        // Viewbox 的缩放可能在首次打开后才完成，跟随最终布局校正位置。
        field.LayoutUpdated+=delegate { AlignResults(); };
        field.PreviewMouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e)
        {
            if(!Processes.IsEnabled) { return; }
            bool wasFocused=Processes.IsKeyboardFocused;
            if(!wasFocused || !Processes.IsMouseOver)
            {
                e.Handled=true;
                Processes.Focus();
                Processes.SelectAll();
            }
            OpenResults();
        };
        Processes.GotKeyboardFocus+=delegate { OpenResults(); };
        Processes.LostKeyboardFocus+=delegate { HideResults(); };
        Processes.TextChanged+=delegate {
            if(writingChoice) { return; }
            chosen=null;
            if(Processes.IsKeyboardFocused || Results.IsVisible) { OpenResults(); }
        };
        Processes.PreviewKeyDown+=Navigate;
        Matches.PreviewMouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e)
        {
            var row=ItemsControl.ContainerFromElement(Matches,e.OriginalSource as DependencyObject) as ListBoxItem;
            if(row==null) { return; }
            e.Handled=true;
            Choose(row.Content as Entry);
        };
        window.PreviewMouseDown+=delegate(object sender,MouseButtonEventArgs e) {
            if(Results.Visibility!=Visibility.Visible) { return; }
            var hit=e.OriginalSource as DependencyObject;
            if(hit!=null && (hit==field || hit==Results || field.IsAncestorOf(hit) || Results.IsAncestorOf(hit))) { return; }
            HideResults();
            if(Processes.IsKeyboardFocused) { Keyboard.ClearFocus(); }
        };
        window.Deactivated+=delegate { HideResults(); };
        window.SizeChanged+=delegate { HideResults(); };
        Get<Button>("Refresh").Click+=delegate {
            Reload();
            Processes.Focus();
            Processes.SelectAll();
            OpenResults();
        };
    }
}
