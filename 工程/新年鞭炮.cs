using System;
using System.Windows;
using System.Windows.Media;

// 两边的引线从外向内燃烧。共用主题时钟，停播时保留完整的鞭炮和元宝。
sealed class FestivalCrackers : FrameworkElement
{
    const int Count=10;
    const double Spacing=16.5;
    const double Interval=0.53;
    const double FirstPop=0.32;
    const double FirstX=31;
    const double Period=6;
    readonly ImageSource glyph;
    readonly TranslateTransform[] hooks=new TranslateTransform[Count];
    readonly RotateTransform[] angles=new RotateTransform[121];
    readonly MatrixTransform mirror=new MatrixTransform(-1,0,0,1,432,0);
    readonly StreamGeometry cord=new StreamGeometry();
    readonly Pen thread=Stroke("#BA3913",1.8);
    readonly Pen hot=Stroke("#FFF79D",1.5);
    readonly Pen gold=Stroke("#FF8C08",1.7);
    readonly Pen red=Stroke("#E22210",1.8);
    readonly Pen white=Stroke("#FFFFEA",1.5);
    readonly RadialGradientBrush glow=new RadialGradientBrush();
    double phase;
    bool moving;

    public FestivalCrackers(ImageSource image)
    {
        Width=432;
        Height=38;
        IsHitTestVisible=false;
        ClipToBounds=true;
        glyph=image;
        glyph.Freeze();
        mirror.Freeze();
        glow.GradientStops.Add(new GradientStop(Color.FromArgb(255,255,255,228),0));
        glow.GradientStops.Add(new GradientStop(Color.FromArgb(245,255,227,34),0.28));
        glow.GradientStops.Add(new GradientStop(Color.FromArgb(178,255,94,0),0.60));
        glow.GradientStops.Add(new GradientStop(Color.FromArgb(0,255,65,0),1));
        glow.Freeze();

        // 每个挂点固定，炮身绕挂点摆动。缓存变换，动画帧只选取对应角度。
        using(var line=cord.Open())
        {
            line.BeginFigure(new Point(14,14),false,false);
            line.QuadraticBezierTo(new Point(22,5),new Point(FirstX,FuseHeight(FirstX)),true,true);
            for(int i=0;i<Count;i++)
            {
                double x=FirstX+i*Spacing;
                hooks[i]=new TranslateTransform(x,FuseHeight(x));
                hooks[i].Freeze();
            }
            for(double x=FirstX+1;x<=194;x++)
            {
                line.LineTo(new Point(x,FuseHeight(x)),true,true);
            }
        }
        cord.Freeze();
        for(int i=0;i<angles.Length;i++)
        {
            angles[i]=new RotateTransform(i-60);
            angles[i].Freeze();
        }
    }

    static Pen Stroke(string hex,double width)
    {
        var pen=new Pen(new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)),width);
        pen.StartLineCap=PenLineCap.Round;
        pen.EndLineCap=PenLineCap.Round;
        pen.Freeze();
        return pen;
    }

    static double FuseHeight(double x)
    {
        return 8.2-3.2*Math.Cos((x-48)*Math.PI/100);
    }

    public void SetPhase(double seconds,bool animate)
    {
        moving=animate;
        phase=seconds%Period;
        InvalidateVisual();
    }

#if TEST
    internal bool Moving { get { return moving; } }
    internal int Ignitions;
#endif

    protected override void OnRender(DrawingContext dc)
    {
        DrawString(dc,phase,0);
        dc.PushTransform(mirror);
        DrawString(dc,(phase+Period-0.24)%Period,1);
        dc.Pop();
    }

    void DrawString(DrawingContext dc,double t,int side)
    {
        dc.DrawGeometry(null,thread,cord);
        for(int i=0;i<Count;i++)
        {
            double age=t-FirstPop-i*Interval;
            double angle=26*Math.Cos((i+0.35)*Math.PI/Count);
            if(moving)
            {
                angle+=3.2*Math.Sin(4*Math.PI*t/Period+i*0.62);
                if(age>=0 && age<0.8)
                {
                    // 点燃后受到短促冲量，摆幅随时间衰减。
                    double swing=38*Math.Exp(-5.6*age)*Math.Sin(24*age);
                    angle+=i%2==0?swing:-swing;
                }
            }
            dc.PushTransform(hooks[i]);
            int index=60+(int)Math.Round(angle);
            dc.PushTransform(angles[Math.Max(0,Math.Min(index,angles.Length-1))]);
            dc.DrawLine(thread,new Point(0,0),new Point(0,4));
            dc.DrawImage(glyph,new Rect(-5.5,3,11,22));
            dc.Pop();
            dc.Pop();
        }
        if(!moving)
        {
            Flare(dc,new Point(14,14),6);
            return;
        }

        // 左右相差 0.24 秒，点火的亮点贴着弧形引线走，到达挂点时才迸出纸屑和火星。
        double step=(t-FirstPop)/Interval;
        if(step<=Count-1)
        {
            double x=step<0?14+17*t/FirstPop:FirstX+step*Spacing;
            double y=x<FirstX?FuseHeight(FirstX)+8*Math.Pow((FirstX-x)/17,2):FuseHeight(x);
            dc.DrawLine(hot,new Point(x-7,y+0.5),new Point(x,y));
            Flare(dc,new Point(x,y),5.2+Math.Sin(t*25));
        }
        else
        {
            double settle=(t-FirstPop-(Count-1)*Interval)/(Period-FirstPop-(Count-1)*Interval);
            Flare(dc,new Point(14,14),2+4*settle);
        }
        for(int i=0;i<Count;i++)
        {
            double age=t-FirstPop-i*Interval;
            if(age<0 || age>=0.60) { continue; }
#if TEST
            Ignitions|=1<<(side*Count+i);
#endif
            DrawPop(dc,hooks[i].X,hooks[i].Y+9,age,i+side*Count);
        }
    }

    void Flare(DrawingContext dc,Point center,double size)
    {
        dc.DrawEllipse(glow,null,center,size*1.9,size*1.9);
        for(int i=0;i<8;i++)
        {
            double a=i*Math.PI/4;
            Vector ray=new Vector(Math.Cos(a),Math.Sin(a));
            dc.DrawLine(i%2==0?gold:red,center+ray*size*0.5,center+ray*size*1.5);
            dc.DrawLine(white,center,center+ray*size*0.78);
        }
    }

    void DrawPop(DrawingContext dc,double x,double y,double age,int seed)
    {
        if(age<0.22)
        {
            double strength=1-age/0.22;
            dc.PushOpacity(strength);
            Flare(dc,new Point(x,y),6+8*strength);
            dc.Pop();
        }

        // 纸片向外飞散后受重力回落。高度限制在标题行内，不遮住下面的开关。
        double travel=1-Math.Exp(-6*age);
        dc.PushOpacity(Math.Min(1,(0.60-age)*3.5));
        for(int i=0;i<15;i++)
        {
            double a=(i+seed*0.37)*2*Math.PI/15;
            double speed=0.60+0.13*((i+seed)%4);
            double dx=Math.Cos(a)*speed;
            double dy=Math.Sin(a)*speed;
            var head=new Point(x+dx*32*travel,y+dy*17*travel+44*age*age);
            if(i%3==0)
            {
                double spin=age*19+i;
                Vector chip=new Vector(Math.Cos(spin)*1.8,Math.Sin(spin)*1.8);
                dc.DrawLine(red,head-chip,head+chip);
            }
            else
            {
                double length=5.8*(1-age/0.6);
                dc.DrawLine(i%2==0?hot:gold,new Point(head.X-dx*length,head.Y-dy*length),head);
                dc.DrawEllipse(white.Brush,null,head,0.92,0.92);
            }
        }
        dc.Pop();
    }
}
