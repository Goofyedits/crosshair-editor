# Builds "Crosshair Editor.exe" with the C# compiler that ships with Windows. Nothing to install.
param([string]$Out = "$PSScriptRoot\Crosshair Editor.exe", [string[]]$Extra = @())
$ErrorActionPreference = 'Stop'
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$src = "$PSScriptRoot\src"

# Icon: a CS green crosshair on an olive tile, drawn separately for every size so it stays sharp
if (-not (Test-Path "$src\icon.ico")) {
    Add-Type -AssemblyName System.Drawing
    $pics = foreach ($n in 16, 20, 24, 32, 48, 64, 256) {
        $b = New-Object Drawing.Bitmap $n, $n
        $g = [Drawing.Graphics]::FromImage($b)
        $e = [Math]::Max(1, [int]($n / 32)); $t = 2 * [Math]::Max(1, [int]($n / 16)); $gap = [int]($n * 0.13); $len = [int]($n * 0.22); $m = $n / 2
        $fill = { param($hex, $x, $y, $w, $h) $br = New-Object Drawing.SolidBrush ([Drawing.ColorTranslator]::FromHtml($hex)); $g.FillRectangle($br, [int]$x, [int]$y, [int]$w, [int]$h); $br.Dispose() }
        & $fill '#889180' 0 0 $n $n
        & $fill '#20251B' $e $e ($n - $e) ($n - $e)
        & $fill '#3E4637' $e $e ($n - 2 * $e) ($n - 2 * $e)
        foreach ($pass in 0, 1) {
            $o = if ($pass -eq 0 -and $n -ge 24) { $e } else { 0 }; $c = if ($pass -eq 0) { '#14170F' } else { '#50FA50' }
            foreach ($r in @(($m + $gap), ($m - $t / 2), $len, $t), @(($m - $gap - $len), ($m - $t / 2), $len, $t), @(($m - $t / 2), ($m + $gap), $t, $len), @(($m - $t / 2), ($m - $gap - $len), $t, $len)) {
                & $fill $c ($r[0] - $o) ($r[1] - $o) ($r[2] + 2 * $o) ($r[3] + 2 * $o)
            }
        }
        $g.Dispose()
        $ms = New-Object IO.MemoryStream
        $b.Save($ms, [Drawing.Imaging.ImageFormat]::Png); $b.Dispose()
        , @($n, $ms.ToArray())
    }
    $w = New-Object IO.BinaryWriter ([IO.File]::Create("$src\icon.ico"))
    $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$pics.Count)
    $at = 6 + 16 * $pics.Count
    foreach ($p in $pics) {
        $w.Write([byte]($p[0] % 256)); $w.Write([byte]($p[0] % 256)); $w.Write([uint16]0)
        $w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]$p[1].Length); $w.Write([uint32]$at)
        $at += $p[1].Length
    }
    foreach ($p in $pics) { $w.Write([byte[]]$p[1]) }
    $w.Close()
}
& "$fw\csc.exe" /nologo /target:winexe /platform:anycpu /optimize+ "/out:$Out" "/win32icon:$src\icon.ico" `
    "/resource:$src\MainWindow.xaml,MainWindow.xaml" "/resource:$src\icon.ico,icon.ico" `
    "/lib:$fw\WPF" /r:PresentationCore.dll /r:PresentationFramework.dll /r:WindowsBase.dll `
    "/r:$fw\System.Xaml.dll" /r:System.Windows.Forms.dll `
    @Extra "$src\Game.cs" "$src\Preview.cs" "$src\Art.cs" "$src\Raster.cs" "$src\Scope.cs" "$src\Overlay.cs" "$src\Shell.cs" "$src\Custom.cs" "$src\Main.cs"
if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
"Built $Out"
