using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;

// 所有主题共用一个低优先级的计时器。没有动效的主题传入空回调，不唤醒界面线程。
sealed class ThemeMotion
{
    readonly Window owner;
    readonly Stopwatch elapsed=new Stopwatch();
    readonly DispatcherTimer timer=new DispatcherTimer(DispatcherPriority.Background);
    Action<double> render;

    public ThemeMotion(Window window)
    {
        owner=window;
        timer.Interval=TimeSpan.FromMilliseconds(33);
        timer.Tick+=DrawNext;
        owner.StateChanged+=Refresh;
        owner.IsVisibleChanged+=VisibilityChanged;
        owner.Closed+=Close;
    }

    public bool Running { get { return timer.IsEnabled; } }

    public void SetRenderer(Action<double> frame)
    {
        render=frame;
        Refresh(null,EventArgs.Empty);
    }

    void VisibilityChanged(object sender,DependencyPropertyChangedEventArgs e)
    {
        Refresh(null,EventArgs.Empty);
    }

    void Refresh(object sender,EventArgs e)
    {
        if(render!=null && owner.IsVisible && owner.WindowState!=WindowState.Minimized)
        {
            if(!Running)
            {
                elapsed.Start();
                timer.Start();
            }
            return;
        }
        timer.Stop();
        elapsed.Stop();
    }

    void Close(object sender,EventArgs e)
    {
        SetRenderer(null);
        timer.Tick-=DrawNext;
        owner.StateChanged-=Refresh;
        owner.IsVisibleChanged-=VisibilityChanged;
        owner.Closed-=Close;
    }

#if TEST
    internal int TickCount;
#endif
    void DrawNext(object sender,EventArgs e)
    {
        if(render==null) { return; }
#if TEST
        TickCount++;
#endif
        // 用累计播放时间求值，界面忙时跳过过期帧，最小化期间不累计时长。
        render(elapsed.Elapsed.TotalSeconds);
    }
}
