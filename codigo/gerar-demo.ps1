# Desenha o astronauta que aparece na primeira vez que o programa abre e grava demo.png.
Add-Type -AssemblyName PresentationCore,WindowsBase
$G = [Windows.Media.Geometry]
function Cor($h) { [Windows.Media.ColorConverter]::ConvertFromString($h) }
function Solido($h) { New-Object Windows.Media.SolidColorBrush (Cor $h) }
function Linear($x1,$y1,$x2,$y2,$paradas) {
  $b = New-Object Windows.Media.LinearGradientBrush; $b.MappingMode = 'Absolute'
  $b.StartPoint = New-Object Windows.Point $x1,$y1; $b.EndPoint = New-Object Windows.Point $x2,$y2
  for ($i=0; $i -lt $paradas.Count; $i+=2) { $b.GradientStops.Add((New-Object Windows.Media.GradientStop (Cor $paradas[$i]),$paradas[$i+1])) }; $b
}
function Radial($cx,$cy,$r,$paradas) {
  $b = New-Object Windows.Media.RadialGradientBrush; $b.MappingMode = 'Absolute'
  $b.Center = New-Object Windows.Point $cx,$cy; $b.GradientOrigin = $b.Center; $b.RadiusX = $r; $b.RadiusY = $r
  for ($i=0; $i -lt $paradas.Count; $i+=2) { $b.GradientStops.Add((New-Object Windows.Media.GradientStop (Cor $paradas[$i]),$paradas[$i+1])) }; $b
}
function Caneta($h,$e) { $p = New-Object Windows.Media.Pen (Solido $h),$e; $p.StartLineCap='Round'; $p.EndLineCap='Round'; $p.LineJoin='Round'; $p }

$v = New-Object Windows.Media.DrawingVisual; $dc = $v.RenderOpen()
function Forma($brush,$pen,$d) { $dc.DrawGeometry($brush,$pen,$G::Parse($d)) }

# mochila, ombros e peito
Forma (Linear 0 380 0 760 @('#FF6A6A6A',0,'#FF2E2E2E',1)) $null 'M250,470 C250,400 290,380 340,380 L660,380 C710,380 750,400 750,470 L770,760 L230,760 Z'
Forma (Linear 0 520 1000 700 @('#FF8E8E8E',0,'#FFD8D8D8',0.30,'#FFB0B0B0',0.62,'#FF565656',1)) $null 'M0,700 C30,610 130,575 270,552 C330,542 360,520 380,500 L620,500 C640,520 670,542 730,552 C870,575 970,610 1000,700 L1000,760 L0,760 Z'
Forma $null (Caneta '#FF4A4A4A' 5) 'M205,760 C200,700 190,640 165,590 M795,760 C800,700 810,640 835,590'
Forma $null (Caneta '#FFF0F0F0' 4) 'M60,650 C110,610 180,590 255,576'
# painel do peito
$dc.DrawRoundedRectangle((Solido '#FF3A3A3A'),(Caneta '#FFC8C8C8' 4),(New-Object Windows.Rect 400,640,200,120),14,14)
foreach ($i in 0..2) { $dc.DrawEllipse((Solido @('#FFFFFFFF','#FF9A9A9A','#FFFFFFFF')[$i]),$null,(New-Object Windows.Point (440+$i*34),675),9,9) }
$dc.DrawRoundedRectangle((Solido '#FFE8E8E8'),$null,(New-Object Windows.Rect 540,662,42,26),5,5)
Forma $null (Caneta '#FFB8B8B8' 5) 'M428,715 L572,715'
# mangueira
Forma $null (Caneta '#FF3C3C3C' 26) 'M690,760 C700,690 680,620 640,560'
Forma $null (Caneta '#FFBEBEBE' 14) 'M690,760 C700,690 680,620 640,560'
# anel do pescoco
Forma (Linear 340 0 660 0 @('#FF5A5A5A',0,'#FFF4F4F4',0.32,'#FF9C9C9C',0.66,'#FF3E3E3E',1)) $null 'M345,505 C345,560 655,560 655,505 L640,560 C600,600 400,600 360,560 Z'
# capacete
$dc.DrawEllipse((Radial 420 190 420 @('#FFFFFFFF',0,'#FFD6D6D6',0.35,'#FF8C8C8C',0.72,'#FF3C3C3C',1)),$null,(New-Object Windows.Point 500,305),248,245)
Forma (Linear 225 0 300 0 @('#FF4E4E4E',0,'#FFC2C2C2',1)) $null 'M262,250 C228,255 222,290 222,315 C222,345 228,375 262,382 Z'
Forma (Linear 700 0 780 0 @('#FF7A7A7A',0,'#FF2C2C2C',1)) $null 'M738,250 C772,255 778,290 778,315 C778,345 772,375 738,382 Z'
# visor: moldura, vidro escuro e reflexos
$visor = 'M500,140 C620,140 690,205 690,312 C690,425 612,482 500,482 C388,482 310,425 310,312 C310,205 380,140 500,140 Z'
Forma (Solido '#FFE6E6E6') $null 'M500,122 C632,122 708,196 708,312 C708,436 624,500 500,500 C376,500 292,436 292,312 C292,196 368,122 500,122 Z'
Forma (Radial 560 380 330 @('#FF4C4C4C',0,'#FF1C1C1C',0.55,'#FF050505',1)) $null $visor
$dc.PushClip($G::Parse($visor))
$dc.DrawEllipse((Radial 610 470 210 @('#FFB4B4B4',0,'#FF6A6A6A',0.45,'#006A6A6A',1)),$null,(New-Object Windows.Point 610,470),210,150)      # planeta
Forma $null (Caneta '#FFEDEDED' 5) 'M425,455 C470,372 590,325 700,372'
foreach ($e in @(395,235,3.5),@(560,200,3),@(610,262,4),@(470,300,2.6),@(655,300,2.8),@(530,262,2.4),@(372,330,2.8)) { $dc.DrawEllipse((Solido '#FFFFFFFF'),$null,(New-Object Windows.Point $e[0],$e[1]),$e[2],$e[2]) }
Forma (Linear 340 180 470 330 @('#E6FFFFFF',0,'#10FFFFFF',1)) $null 'M352,300 C350,235 385,182 455,166 C420,200 392,250 388,318 Z'
$dc.Pop()
# luz e antena
Forma $null (Caneta '#FFDADADA' 7) 'M658,158 L735,52'
$dc.DrawEllipse((Solido '#FFFFFFFF'),$null,(New-Object Windows.Point 737,48),12,12)
$dc.Close()

$r = New-Object Windows.Media.Imaging.RenderTargetBitmap 1000,760,96,96,([Windows.Media.PixelFormats]::Pbgra32); $r.Render($v)
$e = New-Object Windows.Media.Imaging.PngBitmapEncoder; $e.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($r))
$s = [IO.File]::Create("$PSScriptRoot\demo.png"); $e.Save($s); $s.Close()
