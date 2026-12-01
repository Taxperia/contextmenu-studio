# Generates the ContextMenu Studio application icon (rounded square + menu glyph).
Add-Type -AssemblyName System.Drawing

function New-IconSurface {
    param([int]$Size)

    $bitmap = New-Object System.Drawing.Bitmap -ArgumentList $Size, $Size
    $g = [System.Drawing.Graphics]::FromImage($bitmap)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.Clear([System.Drawing.Color]::Transparent)

    $inset = [Math]::Max(1, [int]($Size * 0.06))
    $edge = $Size - 2 * $inset
    $r = [int]($Size * 0.22)

    # Rounded square: solid fill + corner erasers approach via path
    $p1 = New-Object System.Drawing.Point -ArgumentList 0, $Size
    $p2 = New-Object System.Drawing.Point -ArgumentList 0, 0
    $c1 = [System.Drawing.Color]::FromArgb(255, 15, 108, 189)
    $c2 = [System.Drawing.Color]::FromArgb(255, 56, 158, 232)
    $brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush -ArgumentList $p1, $p2, $c1, $c2

    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = 2 * $r
    $x = $inset
    $y = $inset
    $w = $edge
    $h = $edge
    $null = $path.AddArc($x, $y, $d, $d, [single]180, [single]90)
    $null = $path.AddArc(($x + $w - $d), $y, $d, $d, [single]270, [single]90)
    $null = $path.AddArc(($x + $w - $d), ($y + $h - $d), $d, $d, [single]0, [single]90)
    $null = $path.AddArc($x, ($y + $h - $d), $d, $d, [single]90, [single]90)
    $null = $path.CloseFigure()
    $g.FillPath($brush, $path)

    $penWidth = [Math]::Max(2, [int]($Size * 0.055))
    $pen = [System.Drawing.Pen]::new([System.Drawing.Color]::White, [single]$penWidth)
    $pen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $pen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $x0 = [int]($Size * 0.22)
    $x1 = [int]($Size * 0.78)
    $rows = @(0.36, 0.50, 0.64)
    for ($i = 0; $i -lt 3; $i++) {
        $yy = [int]($Size * $rows[$i])
        $end = $x1
        if ($i -eq 1) { $end = [int]($x0 + ($x1 - $x0) * 0.7) }
        $g.DrawLine($pen, $x0, $yy, $end, $yy)
    }

    $pen.Dispose()
    $brush.Dispose()
    $path.Dispose()
    $g.Dispose()
    return $bitmap
}

function Get-PngBytes {
    param([System.Drawing.Bitmap]$Bitmap)
    $stream = New-Object System.IO.MemoryStream
    $Bitmap.Save($stream, [System.Drawing.Imaging.ImageFormat]::Png)
    $bytes = $stream.ToArray()
    $stream.Dispose()
    return $bytes
}

$sizes = @(16, 24, 32, 48, 64, 128, 256)
$images = @{}
foreach ($s in $sizes) {
    $surface = New-IconSurface $s
    $bytes = Get-PngBytes $surface
    $surface.Dispose()
    if ($null -eq $bytes -or $bytes.Length -lt 100) {
        throw "PNG generation failed for size $s"
    }
    $images[$s] = $bytes
    Write-Host ("size {0}: {1} bytes" -f $s, $bytes.Length)
}

$entryCount = $sizes.Count
$headerSize = 6 + 16 * $entryCount

$bytes = New-Object 'System.Collections.Generic.List[byte]'
foreach ($b in [BitConverter]::GetBytes([UInt16]0)) { $bytes.Add($b) }
foreach ($b in [BitConverter]::GetBytes([UInt16]1)) { $bytes.Add($b) }
foreach ($b in [BitConverter]::GetBytes([UInt16]$entryCount)) { $bytes.Add($b) }

$offset = $headerSize
foreach ($s in $sizes) {
    if ($s -ge 256) { $b = [byte]0 } else { $b = [byte]$s }
    $bytes.Add($b)
    $bytes.Add($b)
    $bytes.Add([byte]0)
    $bytes.Add([byte]0)
    foreach ($v in [BitConverter]::GetBytes([UInt16]1)) { $bytes.Add($v) }
    foreach ($v in [BitConverter]::GetBytes([UInt16]32)) { $bytes.Add($v) }
    foreach ($v in [BitConverter]::GetBytes([UInt32]$images[$s].Length)) { $bytes.Add($v) }
    foreach ($v in [BitConverter]::GetBytes([UInt32]$offset)) { $bytes.Add($v) }
    $offset += $images[$s].Length
}
foreach ($s in $sizes) { foreach ($v in $images[$s]) { $bytes.Add($v) } }

$outPath = Join-Path $PSScriptRoot "app.ico"
[System.IO.File]::WriteAllBytes($outPath, $bytes.ToArray())
Write-Host ("app.ico written ({0} bytes, {1} sizes)" -f $bytes.Count, $entryCount)
