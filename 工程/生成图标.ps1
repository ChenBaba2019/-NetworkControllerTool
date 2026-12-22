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
    $blue=[Windows.Media.LinearGradientBrush]::new([Windows.Media.ColorConverter]::ConvertFromString('#159AFE'),[Windows.Media.ColorConverter]::ConvertFromString('#1045C8'),90.0)
    $g.DrawRoundedRectangle($blue,$null,[Windows.Rect]::new(0,0,32,32),7,7)
    $pen=[Windows.Media.Pen]::new([Windows.Media.Brushes]::White,3.3)
    $pen.StartLineCap=$pen.EndLineCap='Round'
    $g.DrawGeometry($null,$pen,[Windows.Media.Geometry]::Parse('M 5,12 Q 16,2 27,12 M 9,17 Q 16,10.5 23,17'))
    $yellow=[Windows.Media.SolidColorBrush]::new([Windows.Media.ColorConverter]::ConvertFromString('#FFDF46'))
    $g.DrawEllipse($yellow,$null,[Windows.Point]::new(16,23),3.6,3.6)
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
