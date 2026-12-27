$ErrorActionPreference='Stop'
$work=Join-Path $env:TEMP ("Q101-tests-"+[guid]::NewGuid())
New-Item -ItemType Directory -Path $work | Out-Null
Copy-Item -LiteralPath "$PSScriptRoot/../src/Shared/Receiver.cs" -Destination $work
@"
<Project Sdk="Microsoft.NET.Sdk">
<PropertyGroup><TargetFramework>net8.0-windows</TargetFramework><ImplicitUsings>enable</ImplicitUsings><OutputType>Exe</OutputType><NuGetAudit>false</NuGetAudit></PropertyGroup>
</Project>
"@ | Set-Content -LiteralPath "$work/tests.csproj"
@"
using Reading=Receiver.Reading;
static void Check(bool ok,string name) {
    if (!ok) throw new Exception(name);
    Console.WriteLine("PASS "+name);
}
static Reading? Parse(string hex) {
    var data=new byte[64];
    Convert.FromHexString(hex).CopyTo(data,0);
    return Receiver.MouseReport(data);
}
var charging=new Reading(-1,true);
var absent=new Reading(-1);
var radio=new Reading(28);
Check(Parse("A10225BC")==charging,"USB charging");
Check(Parse("A102251C")==radio,"direct percentage");
Check(Parse("A10204000000000000000000000000000000000002251C022601")==radio,"wireless summary");
Check(Parse("A1020400000000000000000000000000000000000225BC022600")==charging,"USB summary");
Check(Parse("A10225BD")==new Reading(100) && Parse("A1022564")==new Reading(100),"full");
Check(Parse("A1022500")==absent && Parse("A10225FF")==absent,"offline or invalid");
Check(Parse("A15000")==null && Receiver.MouseReport(new byte[]{0xa1,2,0x25})==null,"ignore other reports");
Check(Receiver.Combine(charging,radio)==new Reading(28,true),"wireless value while charging");
Check(Receiver.Combine(charging,absent)==charging,"no false percent");
Check(Receiver.Combine(absent,radio)==radio,"unplugged");
Check(Receiver.Combine(absent,absent)==absent,"disconnected");
Check(Receiver.Combine(new Reading(100),radio)==new Reading(100),"USB full wins");
string cable=@"\\?\HID#VID_369B&PID_0163&Col05#test",dongle=cable.Replace("0163","0184"),kbd=@"\\?\HID#VID_320F&PID_5048&MI_01&Col04#test";
string[] all={dongle,kbd,cable.Replace("Col05","Col02"),cable};
Check(Receiver.Candidates(all,true).SequenceEqual(new[]{cable,dongle}),"both vendor interfaces");
Check(Receiver.Candidates(new[]{dongle,kbd},true).Single()==dongle,"wireless only");
Check(Receiver.Candidates(new[]{cable,kbd},true).Single()==cable,"wired only");
Check(!Receiver.Candidates(new[]{kbd},true).Any(),"no mouse");
Check(Receiver.Candidates(all,false).Single()==kbd,"separate keyboard");
"@ | Set-Content -LiteralPath "$work/Program.cs"
$homeBefore=$env:DOTNET_CLI_HOME
$appBefore=$env:APPDATA
$certBefore=$env:DOTNET_GENERATE_ASPNET_CERTIFICATE
try {
    $env:DOTNET_GENERATE_ASPNET_CERTIFICATE="false"
    $env:DOTNET_CLI_HOME=$work
    $env:APPDATA=$work
    dotnet run --project "$work/tests.csproj"
    if($LASTEXITCODE){ throw 'Battery tests failed' }
} finally {
    $env:DOTNET_CLI_HOME=$homeBefore
    $env:APPDATA=$appBefore
    $env:DOTNET_GENERATE_ASPNET_CERTIFICATE=$certBefore
    if ((Split-Path $work -Leaf) -match '^Q101-tests-[0-9a-f-]{36}$' -and (Split-Path $work -Parent) -eq $env:TEMP.TrimEnd('\')) {
        Remove-Item -LiteralPath $work -Recurse -Force
    }
}
