Add-Type -AssemblyName System.Drawing
$bitmap = [System.Drawing.Bitmap]::new(64,64)
$canvas = [System.Drawing.Graphics]::FromImage($bitmap)
$canvas.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
function Add-RoundedTile([int]$X,[int]$Y,[int]$Size,[int]$Diameter,[string]$Color) {
    $brush = [System.Drawing.SolidBrush]::new([System.Drawing.ColorTranslator]::FromHtml($Color))
    $shape = [System.Drawing.Drawing2D.GraphicsPath]::new()
    $endX = $X + $Size - $Diameter
    $endY = $Y + $Size - $Diameter
    $shape.AddArc($X,$Y,$Diameter,$Diameter,180,90)
    $shape.AddArc($endX,$Y,$Diameter,$Diameter,270,90)
    $shape.AddArc($endX,$endY,$Diameter,$Diameter,0,90)
    $shape.AddArc($X,$endY,$Diameter,$Diameter,90,90)
    $shape.CloseFigure()
    $canvas.FillPath($brush,$shape)
    $shape.Dispose()
    $brush.Dispose()
}
Add-RoundedTile 1 1 62 30 '#15273B'
Add-RoundedTile 13 14 26 10 '#63D5C7'
Add-RoundedTile 24 23 29 12 '#15273B'
Add-RoundedTile 27 26 24 9 '#F5FAFF'
$stream = [System.IO.MemoryStream]::new()
$bitmap.Save($stream,[System.Drawing.Imaging.ImageFormat]::Png)
$icon = [System.IO.BinaryWriter]::new([System.IO.File]::Create((Join-Path $PSScriptRoot '..\dist\duo.ico')))
try {
    $icon.Write([byte[]](0,0,1,0,1,0,64,64,0,0,1,0,32,0))
    $icon.Write([int]$stream.Length)
    $icon.Write([int]22)
    $icon.Write($stream.ToArray())
} finally {
    $icon.Dispose()
    $stream.Dispose()
    $canvas.Dispose()
    $bitmap.Dispose()
}
