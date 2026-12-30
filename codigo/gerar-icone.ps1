# Desenha o icone do programa (moldura + feixe + disco) e grava holograma.ico.
Add-Type -AssemblyName PresentationCore,WindowsBase
function New-Quadro([int]$n) {
  $v = New-Object Windows.Media.DrawingVisual; $dc = $v.RenderOpen()
  $dc.PushTransform((New-Object Windows.Media.ScaleTransform ($n/32),($n/32)))
  $cor = { param($h) (New-Object Windows.Media.SolidColorBrush ([Windows.Media.ColorConverter]::ConvertFromString($h))) }
  $dc.DrawRoundedRectangle((& $cor '#FF071A44'),$null,(New-Object Windows.Rect 0,0,32,32),7,7)
  $dc.DrawGeometry((& $cor '#FF0A78F5'),$null,[Windows.Media.Geometry]::Parse('M14,26 L18,26 L23,18 L9,18 Z'))
  $p = New-Object Windows.Media.Pen (& $cor '#FF5AD2FF'),2
  $dc.DrawGeometry((& $cor '#FF0D3C9E'),$p,[Windows.Media.Geometry]::Parse('M8,5 L24,5 L27,8 L27,16 L24,19 L8,19 L5,16 L5,8 Z'))
  $dc.DrawEllipse((& $cor '#FFD2F8FF'),$null,(New-Object Windows.Point 16,10),2.6,2.6)
  $dc.DrawGeometry((& $cor '#FFD2F8FF'),$null,[Windows.Media.Geometry]::Parse('M11,18 C11,12.6 21,12.6 21,18 Z'))
  $dc.DrawEllipse($null,$p,(New-Object Windows.Point 16,26.5),8,2.2)
  $dc.Close()
  $r = New-Object Windows.Media.Imaging.RenderTargetBitmap $n,$n,96,96,([Windows.Media.PixelFormats]::Pbgra32); $r.Render($v); $r
}
$quadros = foreach ($n in 16,20,24,32,48,256) {
  $img = New-Quadro $n
  if ($n -eq 256) {
    $m = New-Object IO.MemoryStream; $e = New-Object Windows.Media.Imaging.PngBitmapEncoder
    $e.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($img)); $e.Save($m); $dados = $m.ToArray()
  } else {
    $f = New-Object Windows.Media.Imaging.FormatConvertedBitmap $img,([Windows.Media.PixelFormats]::Bgra32),$null,0
    $px = New-Object byte[] ($n*$n*4); $f.CopyPixels($px,$n*4,0)
    $m = New-Object IO.MemoryStream; $b = New-Object IO.BinaryWriter $m
    $mascara = [int]([Math]::Ceiling($n/32.0)*4*$n)
    $b.Write([int]40); $b.Write([int]$n); $b.Write([int]($n*2)); $b.Write([int16]1); $b.Write([int16]32); $b.Write([int]0); $b.Write([int]($px.Length+$mascara)); 1..4 | % { $b.Write([int]0) }
    for ($y=$n-1; $y -ge 0; $y--) { $b.Write($px,$y*$n*4,$n*4) }
    $b.Write((New-Object byte[] $mascara)); $b.Flush(); $dados = $m.ToArray()
  }
  @{ N = $n; Dados = $dados }
}
$s = [IO.File]::Create("$PSScriptRoot\holograma.ico"); $b = New-Object IO.BinaryWriter $s
$b.Write([int16]0); $b.Write([int16]1); $b.Write([int16]$quadros.Count); $pos = 6 + 16*$quadros.Count
foreach ($q in $quadros) { $l = [byte]($q.N % 256); $b.Write($l); $b.Write($l); $b.Write([int16]0); $b.Write([int16]1); $b.Write([int16]32); $b.Write([int]$q.Dados.Length); $b.Write([int]$pos); $pos += $q.Dados.Length }
foreach ($q in $quadros) { $b.Write([byte[]]$q.Dados) }
$b.Close()
