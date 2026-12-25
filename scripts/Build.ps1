#requires -Version 7.0
[CmdletBinding()]
param(
    [string]$GamePath = 'G:\SteamLibrary\steamapps\common\Stardew Valley',
    [switch]$Install,
    [switch]$NoRestore
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$GamePath = (Resolve-Path -LiteralPath $GamePath).Path
if (!(Test-Path -LiteralPath (Join-Path $GamePath 'StardewModdingAPI.dll'))) { throw 'GamePath must contain SMAPI.' }
$private = Join-Path $root '.tools/dotnet/dotnet.exe'
$dotnet = if (Test-Path -LiteralPath $private) { $private } else { (Get-Command dotnet -CommandType Application).Source }
$env:DOTNET_ROOT = Split-Path -Parent $dotnet
$env:DOTNET_CLI_HOME = Join-Path $root '.tools/home'
$env:NUGET_PACKAGES = Join-Path $root '.tools/packages'
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'
Push-Location -LiteralPath $root
try {
    if (!$NoRestore) {
        & $dotnet restore StardewHoldem.slnx --configfile NuGet.Config "-p:GamePath=$GamePath"
        if ($LASTEXITCODE) {throw 'Dependency restore failed.'}
    }
    & $dotnet build StardewHoldem.slnx -c Release --no-restore "-p:GamePath=$GamePath" -p:EnableModDeploy=false
    if ($LASTEXITCODE) { throw 'Build failed.' }
    & $dotnet run --project tests/StardewHoldem.Tests --no-build -c Release
    if ($LASTEXITCODE) { throw 'Test failed.' }

    $mod = 'src/StardewHoldem.Mod'
    $manifest = Get-Content -LiteralPath "$mod/manifest.json" -Raw | ConvertFrom-Json
    $out = "$mod/bin/Release/net6.0"
    $filename = "StardewHoldem $($manifest.Version).zip"
    $source = (Resolve-Path -LiteralPath "$out/$filename").Path
    $archive = [IO.Compression.ZipFile]::OpenRead($source)
    try {
        $check = @('StardewHoldem.dll','StardewHoldem.Core.dll','manifest.json','assets/Table.tmx','assets/Felt.png','assets/Suits.png')
        $check += @('default','zh','fr','es','de','ja','ko','pt','ru') | ForEach-Object { "i18n/$_.json" }
        $allowed = $check + 'StardewHoldem.Core.pdb'
        $names = $archive.Entries.FullName
        foreach ($relative in $check) {
            if ($names -cnotcontains "StardewHoldem/$relative") { throw "Missing $relative" }
        }
        foreach ($entry in $archive.Entries) {
            if (!$entry.FullName.StartsWith('StardewHoldem/') -or $allowed -cnotcontains $entry.FullName.Substring(14)) {
                throw "Unexpected ZIP entry: $($entry.FullName)"
            }
        }
    } finally { $archive.Dispose() }
    [void][IO.Directory]::CreateDirectory((Join-Path $root 'artifacts'))
    $release = Join-Path $root "artifacts/StardewHoldem-$($manifest.Version).zip"
    Copy-Item -LiteralPath $source -Destination $release -Force
    Get-FileHash -LiteralPath $release -Algorithm SHA256 | Format-List
    if ($Install) {
        $mods = Join-Path $GamePath 'Mods'
        $dest = Join-Path $mods 'StardewHoldem'
        if (Test-Path -LiteralPath $dest) {
            $current = Get-Content -LiteralPath (Join-Path $dest 'manifest.json') -Raw | ConvertFrom-Json
            if ($current.UniqueID -ne $manifest.UniqueID) {throw 'Another mod owns the destination.'}
            foreach ($node in @($dest,(Join-Path $dest 'assets'),(Join-Path $dest 'i18n'))) {
                if ((Test-Path -LiteralPath $node) -and ((Get-Item -LiteralPath $node).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
                    throw 'Unexpected junction in destination.'
                }
            }
        }
        [IO.Compression.ZipFile]::ExtractToDirectory($release,$mods,$true)
        foreach ($relative in $check) {
            $original = (Get-FileHash -LiteralPath (Join-Path $out $relative)).Hash
            $copied = (Get-FileHash -LiteralPath (Join-Path $dest $relative)).Hash
            if ($original -ne $copied) { throw "Installed file differs: $relative" }
        }
        "Verified installation: $dest"
    }
} finally {Pop-Location}
