#requires -Version 7.0
# Original vector artwork for the square MiraBox Space listings.
using namespace System.Drawing
using namespace System.Drawing.Drawing2D
Add-Type -AssemblyName System.Drawing
$ErrorActionPreference = 'Stop'
function New-StoreIcon([string]$id,[string]$accent,[string]$back) {
    $b=[Bitmap]::new(480,480)
    $g=[Graphics]::FromImage($b)
    $g.SmoothingMode=[SmoothingMode]::AntiAlias
    $g.Clear([ColorTranslator]::FromHtml($back))
    $ink=[ColorTranslator]::FromHtml('#F8F4E9')
    $color=[ColorTranslator]::FromHtml($accent)
    function Add-Stroke([float]$width,[Color]$c,[int[]]$values){
        $pen=[Pen]::new($c,$width)
        $pen.StartCap=$pen.EndCap=[LineCap]::Round
        $pen.LineJoin=[LineJoin]::Round
        $points=[Point[]]@(for($i=0;$i -lt $values.Length;$i+=2){[Point]::new($values[$i],$values[$i+1])})
        try{$g.DrawLines($pen,$points)}finally{$pen.Dispose()}
    }
    function Add-Mark([Color]$c,[int]$x,[int]$y,[int]$w,[int]$h,[int]$r,[int]$stroke=0){
        $p=[GraphicsPath]::new()
        $d=$r*2
        $p.AddArc($x,$y,$d,$d,180,90)
        $p.AddArc(($x+$w-$d),$y,$d,$d,270,90)
        $p.AddArc(($x+$w-$d),($y+$h-$d),$d,$d,0,90)
        $p.AddArc($x,($y+$h-$d),$d,$d,90,90)
        $p.CloseFigure()
        if($stroke -gt 0){
            $pen=[Pen]::new($c,$stroke)
            try{$g.DrawPath($pen,$p)}finally{$pen.Dispose()}
        }else{
            $brush=[SolidBrush]::new($c)
            try{$g.FillPath($brush,$p)}finally{$brush.Dispose()}
        }
        $p.Dispose()
    }
    try{
        switch($id) {
            'iqbattery' {
                Add-Mark $ink 125 63 230 354 106 20
                Add-Stroke 14 $ink @(127,208,353,208)
                Add-Mark $color 221 102 38 73 18
                Add-Mark $color 174 257 122 78 15 12
                Add-Mark $color 296 281 17 30 7
                foreach($x in 192,220,248){Add-Mark $color $x 275 20 42 6}
            }
            'pulse' {
                foreach($x in 161,240,319){
                    Add-Stroke 20 $color @($x,55,$x,98)
                    Add-Stroke 20 $color @($x,382,$x,425)
                    Add-Stroke 20 $color @(55,$x,98,$x)
                    Add-Stroke 20 $color @(382,$x,425,$x)
                }
                Add-Mark $color 96 96 288 288 48 22
                Add-Stroke 21 $ink @(143,252,187,252,221,163,264,317,296,231,336,231)
            }
            'lyricstrip' {
                $heights=80,161,239,138,211,118,64
                for($i=0;$i -lt 7;$i++){
                    $h=$heights[$i]
                    $c=if($i -lt 4){$color}else{$ink}
                    Add-Mark $c (78+48*$i) (207-$h/2) 36 $h 18
                }
                Add-Mark $ink 79 360 320 16 8
                Add-Mark $color 79 360 180 16 8
                Add-Mark $color 241 348 40 40 20
            }
        }
        $b.Save((Join-Path $PSScriptRoot "$id-avatar.png"),[Imaging.ImageFormat]::Png)
    } finally { $g.Dispose(); $b.Dispose() }
}
New-StoreIcon 'iqbattery' '#AEC78A' '#191F1C'
New-StoreIcon 'pulse' '#EA9168' '#221B17'
New-StoreIcon 'lyricstrip' '#EAC16F' '#201E18'
