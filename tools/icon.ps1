# Draws ui\app.ico from the logo in src\ui\Art.cs. Only needed after a change to the logo: build once, run this, build again.
$ErrorActionPreference = 'Stop'; $here = Split-Path $PSScriptRoot; Add-Type -AssemblyName PresentationCore, WindowsBase, PresentationFramework
$a = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes("$here\build\Pulsar.exe")); $logo = $a.GetType('Pulsar.Paint').GetMethod('Logo').Invoke($null, $null)
$png = foreach ($n in 16, 20, 24, 32, 40, 48, 64, 128, 256) {
  $v = New-Object Windows.Media.DrawingVisual; $c = $v.RenderOpen(); $c.PushTransform((New-Object Windows.Media.ScaleTransform ($n / 64), ($n / 64))); $c.DrawDrawing($logo); $c.Close()
  $b = New-Object Windows.Media.Imaging.RenderTargetBitmap $n, $n, 96, 96, ([Windows.Media.PixelFormats]::Pbgra32); $b.Render($v); $e = New-Object Windows.Media.Imaging.PngBitmapEncoder; $e.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($b)); $m = New-Object IO.MemoryStream; $e.Save($m); , @($n, $m.ToArray())
}
$o = New-Object IO.MemoryStream; $w = New-Object IO.BinaryWriter $o; $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$png.Count); $at = 6 + 16 * $png.Count
foreach ($p in $png) { $w.Write([byte]($p[0] % 256)); $w.Write([byte]($p[0] % 256)); $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]$p[1].Length); $w.Write([uint32]$at); $at += $p[1].Length }
foreach ($p in $png) { $w.Write([byte[]]$p[1]) }; [IO.File]::WriteAllBytes("$here\ui\app.ico", $o.ToArray()); "Wrote ui\app.ico, $($o.Length) bytes"
