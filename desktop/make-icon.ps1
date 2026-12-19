Add-Type -AssemblyName System.Drawing

$outPath = Join-Path (Split-Path $PSScriptRoot -Parent) "EWUVault.ico"
$size = 256
$bmp = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
$g.Clear([System.Drawing.Color]::Transparent)

# Rounded navy square background
$navy = [System.Drawing.Color]::FromArgb(255, 35, 49, 84)
$peach = [System.Drawing.Color]::FromArgb(255, 242, 194, 130)
$white = [System.Drawing.Color]::FromArgb(245, 255, 255, 255)
$peri = [System.Drawing.Color]::FromArgb(220, 168, 185, 235)

$path = New-Object System.Drawing.Drawing2D.GraphicsPath
$r = 56
$rect = New-Object System.Drawing.Rectangle(0, 0, $size, $size)
$path.AddArc($rect.X, $rect.Y, $r, $r, 180, 90)
$path.AddArc($rect.Right - $r, $rect.Y, $r, $r, 270, 90)
$path.AddArc($rect.Right - $r, $rect.Bottom - $r, $r, $r, 0, 90)
$path.AddArc($rect.X, $rect.Bottom - $r, $r, $r, 90, 90)
$path.CloseFigure()

$navyBrush = New-Object System.Drawing.SolidBrush($navy)
$g.FillPath($navyBrush, $path)

# Graduation cap top diamond (peach)
$peachBrush = New-Object System.Drawing.SolidBrush($peach)
$capPts = @(
  (New-Object System.Drawing.PointF(54, 96)),
  (New-Object System.Drawing.PointF(128, 56)),
  (New-Object System.Drawing.PointF(202, 96)),
  (New-Object System.Drawing.PointF(128, 136))
)
$g.FillPolygon($peachBrush, $capPts)

# Cap base (white shield/book)
$whiteBrush = New-Object System.Drawing.SolidBrush($white)
$basePath = New-Object System.Drawing.Drawing2D.GraphicsPath
$basePath.AddLine(76, 122, 128, 150)
$basePath.AddLine(128, 150, 180, 122)
$basePath.AddLine(180, 122, 180, 168)
$basePath.AddBezier(180, 168, 158, 190, 98, 190, 76, 168)
$basePath.CloseFigure()
$g.FillPath($whiteBrush, $basePath)

# Center spine line
$spinePen = New-Object System.Drawing.Pen($navy, 8)
$spinePen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
$spinePen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
$g.DrawLine($spinePen, 128, 148, 128, 184)

# Tassel
$tasselPen = New-Object System.Drawing.Pen($peach, 11)
$tasselPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
$tasselPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
$g.DrawLine($tasselPen, 200, 96, 200, 156)
$g.FillEllipse($peachBrush, 188, 150, 24, 24)

# Bottom vault bar
$periBrush = New-Object System.Drawing.SolidBrush($peri)
$g.FillRectangle($periBrush, 92, 198, 72, 12)

$g.Dispose()

# Save as valid PNG-encoded .ico file (supported by Windows Vista+ & csc /win32icon)
$pngStream = New-Object System.IO.MemoryStream
$bmp.Save($pngStream, [System.Drawing.Imaging.ImageFormat]::Png)
$pngBytes = $pngStream.ToArray()
$pngStream.Dispose()
$bmp.Dispose()

$fs = [System.IO.File]::Create($outPath)
$bw = New-Object System.IO.BinaryWriter($fs)
# ICONDIR header
$bw.Write([uint16]0) # reserved
$bw.Write([uint16]1) # type: icon
$bw.Write([uint16]1) # count: 1 image
# ICONDIRENTRY
$bw.Write([byte]0)   # width (0 = 256)
$bw.Write([byte]0)   # height (0 = 256)
$bw.Write([byte]0)   # color count
$bw.Write([byte]0)   # reserved
$bw.Write([uint16]1) # planes
$bw.Write([uint16]32) # bpp
$bw.Write([uint32]$pngBytes.Length)
$bw.Write([uint32]22) # offset
# PNG payload
$bw.Write($pngBytes)
$bw.Close()
$fs.Close()

Write-Host "Generated icon: $outPath ($((Get-Item $outPath).Length) bytes)"
