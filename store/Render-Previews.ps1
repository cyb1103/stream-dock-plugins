#requires -Version 7.0
# Render marketplace cards from the plugin-generated samples in docs/.
# The previews are placed at their native size. Run after building the plugins.
using namespace System.Drawing
using namespace System.Drawing.Drawing2D
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

function Write-Label([string]$text,[int]$x,[int]$y,[int]$size,[Color]$color,
                     [StringAlignment]$align = 'Near',[FontStyle]$style = 'Regular',
                     [string]$family = 'Microsoft YaHei UI') {
    $font = [Font]::new($family,$size,$style,[GraphicsUnit]::Pixel)
    $brush = [SolidBrush]::new($color)
    $fmt = [StringFormat]::new()
    try {
        $fmt.Alignment = $align
        $fmt.LineAlignment = 'Center'
        $canvas.DrawString($text,$font,$brush,[PointF]::new($x,$y),$fmt)
    } finally { $font.Dispose(); $brush.Dispose(); $fmt.Dispose() }
}

function Add-Panel([int]$x,[int]$y,[int]$w,[int]$h,[int]$r,[Color]$color) {
    $p = [GraphicsPath]::new()
    $fill = [SolidBrush]::new($color)
    try {
        $d = 2*$r
        $p.AddArc($x,$y,$d,$d,180,90)
        $p.AddArc($x+$w-$d,$y,$d,$d,270,90)
        $p.AddArc($x+$w-$d,$y+$h-$d,$d,$d,0,90)
        $p.AddArc($x,$y+$h-$d,$d,$d,90,90)
        $p.CloseFigure()
        $canvas.FillPath($fill,$p)
    } finally { $p.Dispose(); $fill.Dispose() }
}

function Add-Knob([int]$x,[int]$y) {
    $rect = [Rectangle]::new(($x-39),($y-39),78,78)
    $metal = [LinearGradientBrush]::new($rect,[Color]::FromArgb(103,103,101),
                                       [Color]::FromArgb(39,39,38),45)
    try {
        $canvas.FillEllipse([Brushes]::Black,($x-43),($y-41),86,86)
        $canvas.FillEllipse($metal,$rect)
        $canvas.FillEllipse([Brushes]::Black,($x-34),($y-34),68,68)
        $canvas.FillEllipse($metal,($x-33),($y-33),66,66)
        Add-Panel ($x-2) ($y-29) 4 13 2 $paper
    } finally { $metal.Dispose() }
}

function New-StoreCard([string]$id,[string]$title,[string]$intro,[string]$note,
                       [string]$background,[string]$accent,[int]$width,[int]$height) {
    $source = Join-Path $PSScriptRoot "../docs/$id.png"
    $preview = [Image]::FromFile($source)
    $bitmap = [Bitmap]::new(1280,720,[Imaging.PixelFormat]::Format24bppRgb)
    $canvas = [Graphics]::FromImage($bitmap)
    $paper = [ColorTranslator]::FromHtml($background)
    $brand = [ColorTranslator]::FromHtml($accent)
    $ink = [Color]::FromArgb(31,33,32)
    $panel = [Color]::FromArgb(35,36,35)
    $faint = [Color]::FromArgb(80,$ink)
    $line = [Pen]::new($faint,1)
    try {
        if ($preview.Width -ne $width -or $preview.Height -ne $height) {
            throw "Unexpected sample dimensions in $source"
        }
        $canvas.SmoothingMode = 'AntiAlias'
        $canvas.TextRenderingHint = 'AntiAliasGridFit'
        $canvas.Clear($paper)
        # Three parallel keys form the common mark across the collection.
        foreach ($x in 86,99,112) { Add-Panel $x 44 9 18 3 $brand }
        Write-Label 'STREAM DOCK    /    WINDOWS' 136 52 17 $brand Near Bold 'Segoe UI'
        Write-Label $title 81 121 54 $ink Near Bold
        Write-Label $intro 1198 123 24 $ink Far
        for ($i=18;$i -ge 1;$i--) {
            Add-Panel (208-$i) (205-$i) (864+2*$i) (378+2*$i) (33+$i) ([Color]::FromArgb(3,$ink))
        }
        Add-Panel 208 193 864 383 33 ([Color]::FromArgb(14,15,14))
        Add-Panel 208 190 864 380 33 $panel
        switch ($id) {
            'pulse' { $canvas.DrawImageUnscaled($preview,233,213) }
            'iqbattery' {
                Add-Panel 321 263 638 182 24 ([Color]::FromArgb(14,20,31))
                $canvas.DrawImageUnscaled($preview,352,282)
                $labels = '无线鼠标','无线键盘','有线充电','低电量'
                for ($i=0;$i -lt 4;$i++) {
                    Write-Label $labels[$i] (424+144*$i) 480 19 $paper Center
                }
            }
            'lyricstrip' {
                Add-Panel 263 232 754 137 18 ([Color]::Black)
                $canvas.DrawImageUnscaled($preview,288,245)
                $labels = '上一首','播放 / 暂停','下一首','静音'
                for ($i=0;$i -lt 4;$i++) {
                    $center = 376+176*$i
                    Add-Knob $center 447
                    Write-Label $labels[$i] $center 519 19 $paper Center
                }
            }
        }
        $canvas.DrawLine($line,86,622,1194,622)
        Write-Label $note 84 660 20 $brand
        Write-Label 'cyb1103' 1198 658 21 $brand Far Bold 'Segoe UI'
        $target = Join-Path $PSScriptRoot "$id.png"
        $bitmap.Save($target,[Imaging.ImageFormat]::Png)
        Write-Output $target
    } finally { $line.Dispose(); $canvas.Dispose(); $bitmap.Dispose(); $preview.Dispose() }
}

New-StoreCard 'iqbattery' '键鼠电量' '每分钟自动更新，按键即可刷新' '适配 IQUNIX Q101 MS 和指定键盘接收器。鼠标只上报充电状态时，显示「充电中」。' '#DEE5D9' '#465D49' 576 144
New-StoreCard 'pulse' 'Pulse 桌面仪表盘' '负载、温度、网速和电量，十个按键一览' '轻按时钟可切换游戏模式。进入游戏模式后，仪表盘每三秒刷新一次。' '#EEE4D9' '#8B4B31' 814 334
New-StoreCard 'lyricstrip' '长屏歌词' '保留 QQ 音乐的逐字配色，旋转旋钮调音量' '适配 N4 四段旋钮屏。请开启 QQ 音乐桌面歌词，插件会把歌词窗口移出主屏。' '#EFE7CC' '#705A2B' 704 112
