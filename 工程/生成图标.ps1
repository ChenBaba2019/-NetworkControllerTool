# 用同一套矢量轮廓逐尺寸绘制，避免小图标从大图反复缩放。
Add-Type -AssemblyName PresentationCore,WindowsBase
$sizes=16,20,24,32,40,48,64,96,128,256
$icon=[IO.BinaryWriter]::new([IO.MemoryStream]::new())
$icon.Write([uint16]0)
$icon.Write([uint16]1)
$icon.Write([uint16]$sizes.Count)
$offset=6+16*$sizes.Count
$frames=@()
foreach($n in $sizes){
    $visual=[Windows.Media.DrawingVisual]::new()
    $g=$visual.RenderOpen()
    $scale=$n/32.0
    $g.PushTransform([Windows.Media.ScaleTransform]::new($scale,$scale))
    # 用折线连接两个端点。小尺寸加粗连线，保留任务栏上的识别度。
    $blue=[Windows.Media.LinearGradientBrush]::new([Windows.Media.ColorConverter]::ConvertFromString('#168DFA'),[Windows.Media.ColorConverter]::ConvertFromString('#1636AB'),58.0)
    $blue.GradientStops.Add([Windows.Media.GradientStop]::new([Windows.Media.ColorConverter]::ConvertFromString('#235CE3'),0.58))
    $g.DrawRoundedRectangle($blue,$null,[Windows.Rect]::new(0,0,32,32),8,8)
    $mint=[Windows.Media.SolidColorBrush]::new([Windows.Media.ColorConverter]::ConvertFromString('#54FAD6'))
    $weight=3.6
    if($n -le 24){ $weight=4 }
    $pen=[Windows.Media.Pen]::new([Windows.Media.Brushes]::White,$weight)
    $pen.StartLineCap=$pen.EndLineCap='Round'
    $pen.LineJoin='Round'
    $g.DrawGeometry($null,$pen,[Windows.Media.Geometry]::Parse('M 8,22 V9 Q8,6 10,9 L22,23 Q24,26 24,23 V10'))
    $g.DrawEllipse($mint,$null,[Windows.Point]::new(8,24),3.6,3.6)
    $g.DrawEllipse($mint,$null,[Windows.Point]::new(24,8),3.6,3.6)
    $g.Pop()
    $g.Close()
    $bmp=[Windows.Media.Imaging.RenderTargetBitmap]::new($n,$n,96,96,[Windows.Media.PixelFormats]::Pbgra32)
    $bmp.Render($visual)
    $png=[Windows.Media.Imaging.PngBitmapEncoder]::new()
    $png.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bmp))
    $buffer=[IO.MemoryStream]::new()
    $png.Save($buffer)
    $frames+=,$buffer.ToArray()
    if($n -in 16,24,32,128){ [IO.File]::WriteAllBytes((Join-Path $PSScriptRoot "..\验证\图标$n.png"),$buffer.ToArray()) }
    $icon.Write([byte]($n%256))
    $icon.Write([byte]($n%256))
    $icon.Write([uint16]0)
    $icon.Write([uint16]1)
    $icon.Write([uint16]32)
    $icon.Write([uint32]$buffer.Length)
    $icon.Write([uint32]$offset)
    $offset+=$buffer.Length
    $buffer.Dispose()
}
foreach($frame in $frames){ $icon.Write([byte[]]$frame) }
[IO.File]::WriteAllBytes((Join-Path $PSScriptRoot '网络.ico'),$icon.BaseStream.ToArray())
$icon.Dispose()
