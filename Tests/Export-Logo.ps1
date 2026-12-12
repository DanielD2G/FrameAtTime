# Export the single-path logo to the Windows icon and documentation PNG.
# Run with PowerShell on Windows after changing docs/FrameAtTime.svg.
$ErrorActionPreference='Stop'
Add-Type -AssemblyName PresentationCore,PresentationFramework,WindowsBase
$root=Split-Path $PSScriptRoot -Parent
[xml]$logo=Get-Content -LiteralPath "$root\docs\FrameAtTime.svg" -Raw
$geometry=[Windows.Media.Geometry]::Parse($logo.svg.path.d)
$gradient=$logo.svg.defs.linearGradient
$brush=[Windows.Media.LinearGradientBrush]::new()
$brush.StartPoint=[Windows.Point]::new($gradient.x1,$gradient.y1)
$brush.EndPoint=[Windows.Point]::new($gradient.x2,$gradient.y2)
foreach($stop in $gradient.stop) {
    $brush.GradientStops.Add([Windows.Media.GradientStop]::new(
        [Windows.Media.ColorConverter]::ConvertFromString($stop.'stop-color'),[double]$stop.offset))
}
$sizes=16,20,24,32,40,48,64,96,128,256
$frames=@{}
foreach($size in ($sizes+512)) {
    $visual=[Windows.Media.DrawingVisual]::new()
    $dc=$visual.RenderOpen()
    $dc.PushTransform([Windows.Media.ScaleTransform]::new($size/64,$size/64))
    $dc.DrawGeometry($brush,$null,$geometry)
    $dc.Pop()
    $dc.Close()
    $bitmap=[Windows.Media.Imaging.RenderTargetBitmap]::new($size,$size,96,96,[Windows.Media.PixelFormats]::Pbgra32)
    $bitmap.Render($visual)
    $encoder=[Windows.Media.Imaging.PngBitmapEncoder]::new()
    $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
    $png=[IO.MemoryStream]::new()
    $encoder.Save($png)
    $frames[$size]=$png.ToArray()
    $png.Dispose()
}
[IO.File]::WriteAllBytes("$root\docs\FrameAtTime.png",$frames[512])
$icon=[IO.MemoryStream]::new()
$writer=[IO.BinaryWriter]::new($icon)
try {
    $writer.Write([uint16]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]$sizes.Count)
    $offset=6+16*$sizes.Count
    foreach($size in $sizes) {
        $side=$size % 256
        $writer.Write([byte[]]($side,$side,0,0))
        $writer.Write([uint16]1)
        $writer.Write([uint16]32)
        $writer.Write([int]$frames[$size].Length)
        $writer.Write([int]$offset)
        $offset+=$frames[$size].Length
    }
    foreach($size in $sizes) { $writer.Write([byte[]]$frames[$size]) }
    $writer.Flush()
    [IO.File]::WriteAllBytes("$root\App\FrameAtTime.ico",$icon.ToArray())
} finally { $writer.Dispose() }
