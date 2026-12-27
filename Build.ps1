#requires -Version 7.0
[CmdletBinding()]
param([switch]$RefreshPreviews)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$out = Join-Path $root 'dist'
$work = Join-Path $out ("build-" + [guid]::NewGuid())
$originalHome=$env:DOTNET_CLI_HOME
$originalData=$env:APPDATA
$originalCert=$env:DOTNET_GENERATE_ASPNET_CERTIFICATE
$uuids = [Collections.Generic.HashSet[string]]::new()
New-Item -ItemType Directory -Path $work | Out-Null
try {
    $env:DOTNET_GENERATE_ASPNET_CERTIFICATE = "false"
    $env:DOTNET_CLI_HOME = $work
    $env:APPDATA = $work
    foreach ($app in 'PowerKeys','Dashboard','LyricStrip') {
        $src = Join-Path $root "src/$app"
        $manifest = Get-Content "$src/manifest.json" -Raw | ConvertFrom-Json
        $id = $manifest.Actions[0].UUID -replace '\.[^.]+$',''
        if ($id -notmatch '^io\.github\.cyb1103\.[a-z]+$' -or $manifest.Version -notmatch '^\d+\.\d+\.\d+$' -or $manifest.CodePathWin -cne "$app.exe") {
            throw "Invalid plugin metadata for $app"
        }
        $folder = "$id.sdPlugin"
        $stage = Join-Path $work $app $folder
        $dir = Join-Path $work $app 'publish'
        New-Item -ItemType Directory -Path $stage | Out-Null
        dotnet publish "$src/$app.csproj" -c Release --no-self-contained -o $dir -p:DebugType=None -p:Version=$($manifest.Version) --nologo
        if ($LASTEXITCODE) { throw "$app publish failed" }
        Push-Location $dir
        try {
            dotnet "$app.dll" --assets
            if ($LASTEXITCODE) { throw "$app assets failed" }
        } finally { Pop-Location }
        if ($RefreshPreviews) {
            $preview = if ($app -eq 'LyricStrip') { 'demo.png' } else { 'preview.png' }
            $short = $id.Split('.')[-1]
            Copy-Item -LiteralPath (Join-Path $work $app $preview) -Destination "$root/docs/$short.png"
        }
        $icons = @($manifest.Icon,$manifest.CategoryIcon)
        foreach ($action in $manifest.Actions) {
            if (!$action.UUID.StartsWith("$id.") -or $action.UUID.Length -gt 255 -or $action.UUID.Contains(',') -or !$uuids.Add($action.UUID)) { throw "Invalid action UUID" }
            $icons += @($action.Icon) + @($action.States.Image)
        }
        Copy-Item -LiteralPath "$src/manifest.json" -Destination $stage
        $files = @("$app.exe","$app.dll","$app.runtimeconfig.json","$app.deps.json")
        foreach ($icon in ($icons | Sort-Object -Unique)) {
            if ($icon -notmatch '^[a-zA-Z0-9_-]+$') { throw "Invalid icon" }
            $files += "$icon.png"
        }
        foreach ($file in $files) { Copy-Item -LiteralPath (Join-Path $dir $file) -Destination $stage }
        $archive = Join-Path $work "$folder.zip"
        [IO.Compression.ZipFile]::CreateFromDirectory($stage,$archive,[IO.Compression.CompressionLevel]::Optimal,$true)
        if ((Get-Item $archive).Length -gt 20MB) { throw "Package exceeds 20 MB" }
        $zip = [IO.Compression.ZipFile]::OpenRead($archive)
        try {
            if ($zip.Entries.Count -ne ($files.Count+1)) { throw "Unexpected entry count" }
            foreach ($file in $files+@('manifest.json')) {
                $stream = $zip.GetEntry("$folder/$file").Open()
                try {
                    if ((Get-FileHash -InputStream $stream).Hash -ne (Get-FileHash -LiteralPath "$stage/$file").Hash) { throw "Bad ZIP entry $file" }
                } finally { $stream.Dispose() }
            }
        } finally { $zip.Dispose() }
        Copy-Item -LiteralPath $archive -Destination $out -Force
        Write-Host "Verified $folder.zip ($($manifest.Version))"
    }
    Get-ChildItem -LiteralPath $out -Filter 'io.github.cyb1103.*.sdPlugin.zip' | Sort-Object Name |
      ForEach-Object { (Get-FileHash -LiteralPath $_.FullName).Hash.ToLowerInvariant() + '  ' + $_.Name } |
      Set-Content "$out/SHA256SUMS" -Encoding ascii
} finally {
    $env:DOTNET_CLI_HOME=$originalHome
    $env:APPDATA=$originalData
    $env:DOTNET_GENERATE_ASPNET_CERTIFICATE=$originalCert
    if ($work.StartsWith("$out\build-") -and (Test-Path -LiteralPath $work)) {
        Remove-Item -LiteralPath $work -Force -Recurse
    }
}
