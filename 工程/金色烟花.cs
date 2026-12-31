using System;
using System.Windows;
using System.Windows.Media;

// 烟花和灯笼使用与鞭炮相同的主题播放时间。
sealed class GoldenSky : FrameworkElement
{
    const double Period=6.0;
    const double LaunchTime=0.54;
    double phase;
    bool enabled;
    readonly UIElement lanternBloom;
    readonly Pen gold=Stroke("#FFEB92",1.35);
    readonly Pen bright=Stroke("#FFF8DB",1.5);
    readonly Pen amber=Stroke("#FFBC50",1.1);
    readonly Pen trail=Stroke("#FBA23E",0.85);
    readonly Brush halo=Glow();

    struct Spark
    {
        public double X,Y,Lifetime;
    }
    sealed class Shell
    {
        public double When,X,Y,Radius;
        public Spark[] Sparks;
    }
    // 六秒一轮，大花、小花和环形花错开。首尾也连成一组，最密处仍留出下落的空间。
    readonly Shell[] shells={
        Burst(0.00,0.51,0.41,0.42,56,11),
        Burst(0.13,0.16,0.49,0.28,31,21),
        Burst(0.51,0.71,0.61,0.20,24,17),
        Burst(0.83,0.31,0.29,0.24,29,27),
        Burst(1.17,0.80,0.39,0.36,47,9),
        Burst(1.38,0.48,0.58,0.24,30,35),
        Burst(1.69,0.19,0.42,0.33,40,19),
        Burst(2.05,0.62,0.39,0.39,51,43),
        Burst(2.27,0.87,0.53,0.21,25,12),
        Burst(2.59,0.38,0.37,0.31,37,76),
        Burst(2.88,0.14,0.58,0.24,28,52),
        Burst(3.04,0.76,0.30,0.26,32,22),
        Burst(3.41,0.52,0.48,0.43,55,31),
        Burst(3.65,0.22,0.34,0.31,37,64),
        Burst(3.96,0.85,0.51,0.25,28,42),
        Burst(4.28,0.32,0.53,0.24,31,14),
        Burst(4.49,0.68,0.40,0.40,49,74),
        Burst(4.86,0.14,0.36,0.21,24,86),
        Burst(5.12,0.50,0.26,0.23,26,38),
        Burst(5.44,0.32,0.55,0.24,28,94),
        Burst(5.77,0.82,0.38,0.36,42,65)
    };
    static Pen Stroke(string hex,double width)
    {
        var pen=new Pen(new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)),width);
        pen.StartLineCap=PenLineCap.Round;
        pen.EndLineCap=PenLineCap.Round;
        pen.Freeze();
        return pen;
    }
    static Brush Glow()
    {
        var glow=new RadialGradientBrush(Color.FromArgb(205,255,208,95),Color.FromArgb(0,255,129,38));
        glow.Freeze();
        return glow;
    }
    static Shell Burst(double when,double x,double y,double radius,int count,int seed)
    {
        var box=new Shell{When=when,X=x,Y=y,Radius=radius,Sparks=new Spark[count]};
        var random=new Random(seed);
        for(int i=0;i<count;i++)
        {
            double angle=(i+random.NextDouble()*0.45)*Math.PI*2/count;
            // 小花收成细金环，大花保留内外两层，重叠时仍能分辨轮廓。
            double speed=count<30?0.94+random.NextDouble()*0.06:(i%3==0?0.48:0.84)+random.NextDouble()*0.22;
            box.Sparks[i]=new Spark{X=Math.Cos(angle)*speed,Y=Math.Sin(angle)*speed,Lifetime=1.05+random.NextDouble()*0.62};
        }
        return box;
    }
    public GoldenSky(UIElement bloom)
    {
        lanternBloom=bloom;
        IsHitTestVisible=false;
        ClipToBounds=true;
    }

    public void SetEnabled(bool show)
    {
        enabled=show;
        if(!show)
        {
            lanternBloom.Opacity=0.88;
        }
        Visibility=show?Visibility.Visible:Visibility.Collapsed;
    }
#if TEST
    internal int BrightBursts;
    internal int VisibleSparks;
#endif
    internal void SetPhase(double seconds)
    {
        phase=seconds%Period;
        double turn=2*Math.PI*phase/Period;
        lanternBloom.Opacity=0.75+0.18*Math.Sin(2*turn)+0.06*Math.Sin(5*turn);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if(!enabled || ActualHeight<1 || ActualWidth<1) { return; }
#if TEST
        BrightBursts=0;
        VisibleSparks=0;
#endif
        foreach(var shell in shells)
        {
            double age=(phase-shell.When+Period+LaunchTime)%Period-LaunchTime;
            if(age>1.7) { continue; }
            double x=ActualWidth*shell.X;
            double y=ActualHeight*shell.Y;
            if(age<0)
            {
                // 上升阶段逐渐减速，尾焰从底部延伸到爆点。
                double t=-age/LaunchTime;
                double top=y+(ActualHeight-y)*t*t;
                double length=8+18*t;
                dc.DrawLine(trail,new Point(x,top),new Point(x,top+length));
                dc.DrawLine(gold,new Point(x,top),new Point(x,top+length*0.37));
                dc.DrawEllipse(halo,null,new Point(x,top),6,7);
                dc.DrawEllipse(bright.Brush,null,new Point(x,top),1.3,1.7);
                continue;
            }
            // 小窗口也要保留烟花外沿。按左右两侧的真实余量限制半径，避免边缘截断。
            double sideRoom=Math.Min(x,ActualWidth-x)-2;
            double radius=Math.Min(ActualHeight*shell.Radius,Math.Max(0,sideRoom/1.06));
            if(age<0.7)
            {
                dc.PushOpacity(0.8*(1-age/0.7));
                dc.DrawEllipse(halo,null,new Point(x,y),radius*0.88,radius*0.88);
                dc.DrawEllipse(bright.Brush,null,new Point(x,y),2,2);
                dc.Pop();
            }
            // 水平速度衰减，重力使余烬下坠。使用一小段真实轨迹形成拖尾。
            double distance=radius*(1-Math.Exp(-2.9*age));
            double earlier=Math.Max(0,age-0.225);
            double tailDistance=radius*(1-Math.Exp(-2.9*earlier));
            double gravity=radius*0.31;
#if TEST
            int lit=0;
#endif
            for(int i=0;i<shell.Sparks.Length;i++)
            {
                Spark s=shell.Sparks[i];
                if(age>=s.Lifetime) { continue; }
                Point head=new Point(x+s.X*distance,y+s.Y*distance+gravity*age*age);
                Point tail=new Point(x+s.X*tailDistance,y+s.Y*tailDistance+gravity*earlier*earlier);
                double fade=Math.Min(1,(s.Lifetime-age)*1.45);
                if(age>0.54) { fade*=0.7+0.3*Math.Cos(age*19+i*7.1); }
#if TEST
                if(fade>0.30 && head.X>=0 && head.X<ActualWidth && head.Y>=0 && head.Y<ActualHeight)
                {
                    lit++;
                }
#endif
                dc.PushOpacity(fade);
                dc.DrawLine(i%4==0?amber:gold,tail,head);
                if(i%3!=0)
                {
                    dc.DrawEllipse(bright.Brush,null,head,0.85,0.85);
                }
                if(i%7==0)
                {
                    dc.DrawEllipse(halo,null,head,3.4,3.4);
                }
                dc.Pop();
            }
#if TEST
            VisibleSparks+=lit;
            if(lit>=10 && age>=0.1)
            {
                BrightBursts++;
            }
#endif
        }
    }
}
