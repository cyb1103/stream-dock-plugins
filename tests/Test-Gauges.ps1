#requires -Version 7.0
# Measure the graphic regions only. Different digit shapes must not count as progress.
$ErrorActionPreference='Stop'
$dir=Join-Path $PSScriptRoot '../dist/gauge-test'
New-Item -ItemType Directory -Path $dir -Force | Out-Null
Copy-Item "$PSScriptRoot/../src/Dashboard/Tile.cs" -Destination $dir
@"
<Project Sdk="Microsoft.NET.Sdk">
 <PropertyGroup>
  <TargetFramework>net8.0-windows</TargetFramework>
  <UseWindowsForms>true</UseWindowsForms>
  <OutputType>Exe</OutputType>
  <ImplicitUsings>enable</ImplicitUsings>
  <NuGetAudit>false</NuGetAudit>
 </PropertyGroup>
</Project>
"@ |Set-Content "$dir/test.csproj"
@"
using System.Drawing.Imaging;
using var preview = new Bitmap(5*148, 2*148);
using var g = Graphics.FromImage(preview);
g.Clear(Color.FromArgb(36,36,36));
string[] keys = {"cpu","gpu","ram","vram","down","up","mouse","keyboard"};
int[] values = {0,25,50,75,100};
foreach(var key in keys){
    var readings = new List<int>();
    foreach(var n in values){
        using var b = Tile.Draw(key,n);
        if(key=="gpu"||key=="up")
            g.DrawImageUnscaled(b,2+148*readings.Count,key=="gpu"?2:150);
        int bright=0;
        for(int x=0;x<b.Width;x++) for(int y=0;y<b.Height;y++){
            int r2=(x-72)*(x-72)+(y-70)*(y-70);
            bool inMeter = key switch {
                "cpu" => y>=102 && y<=112,
                "gpu" => r2>=48*48 && y<109,
                "ram" => y>=114 && y<=124,
                "vram" => y>=119 && y<=130,
                "down" => x>=25 && x<=32 && y<104,
                "up" => y<88,
                "mouse" => y>=117 && y<=123,
                "keyboard" => y>=115 && y<=121,
                _ => false
            };
            if(!inMeter) continue;
            var c=b.GetPixel(x,y);
            if(key=="up" ? c.G>110 && c.G>c.R : c.GetBrightness()>0.42) bright++;
        }
        readings.Add(bright);
    }
    Console.WriteLine(key+" "+string.Join(" ",readings));
    for(int i=1;i<readings.Count;i++)
        if(readings[i]<=readings[i-1]) throw new Exception(key+" gauge is not increasing");
}
preview.Save(args[0],ImageFormat.Png);
"@|Set-Content "$dir/Program.cs"
$homeBefore=$env:DOTNET_CLI_HOME
$appBefore=$env:APPDATA
$certBefore=$env:DOTNET_GENERATE_ASPNET_CERTIFICATE
try{
    $env:DOTNET_CLI_HOME=$dir
    $env:APPDATA=$dir
    $env:DOTNET_GENERATE_ASPNET_CERTIFICATE='false'
    dotnet run --project "$dir/test.csproj" -- "$dir/gauges.png"
    if($LASTEXITCODE){throw 'Gauge test failed'}
}finally{
    $env:DOTNET_CLI_HOME=$homeBefore
    $env:APPDATA=$appBefore
    $env:DOTNET_GENERATE_ASPNET_CERTIFICATE=$certBefore
}
