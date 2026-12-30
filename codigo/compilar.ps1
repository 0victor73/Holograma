# Compila o Holograma.exe com o compilador que ja vem no Windows. Nao precisa instalar nada.
$aqui = $PSScriptRoot
$net = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
if (-not (Test-Path "$aqui\holograma.ico")) { & "$aqui\gerar-icone.ps1" }
$opcoes = @('/nologo', '/target:winexe', '/optimize+', '/platform:x64', '/codepage:65001', '/warn:4',
  "/out:$aqui\..\Holograma.exe", "/win32manifest:$aqui\app.manifest", "/win32icon:$aqui\holograma.ico", "/lib:$net\WPF",
  '/r:PresentationFramework.dll', '/r:PresentationCore.dll', '/r:WindowsBase.dll', "/r:$net\System.Xaml.dll", '/r:System.Windows.Forms.dll', '/r:System.Drawing.dll',
  "/r:$net\System.Runtime.dll", "/r:$net\System.Runtime.WindowsRuntime.dll", "/r:$net\System.Runtime.InteropServices.WindowsRuntime.dll")
# Windows ML e detector de rostos, para recortar pessoas do fundo
foreach ($m in 'AI','Foundation','Storage','Graphics','Media') { $opcoes += "/r:$env:WINDIR\System32\WinMetadata\Windows.$m.winmd" }
$opcoes += "/resource:$aqui\modelo\modnet.onnx,modnet.onnx"
foreach ($r in 'demo.png','moldura.png','disco.png','raios1.png','raios2.png','holograma.ico') { $opcoes += "/resource:$aqui\$r,$r" }
& "$net\csc.exe" $opcoes (Get-ChildItem $aqui -Filter *.cs | ForEach-Object FullName)
if ($LASTEXITCODE -eq 0) { "Pronto: $((Resolve-Path "$aqui\..\Holograma.exe").Path)" } else { exit 1 }
