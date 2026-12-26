#requires -Version 7.0
param([string]$GamePath = 'G:\SteamLibrary\steamapps\common\Stardew Valley', [switch]$SecondClient)
$ErrorActionPreference='Stop'
Push-Location -LiteralPath (Join-Path $PSScriptRoot '..')
try {
    $clients = @(Get-Process -Name 'StardewModdingAPI','Stardew Valley' -ErrorAction SilentlyContinue)
    if ($clients.Count -gt 1 -or ($clients.Count -eq 1 -and !$SecondClient)) {
        throw 'Close the game first, or use -SecondClient for an isolated parallel test.'
    }
    $GamePath = (Resolve-Path -LiteralPath $GamePath).Path
    $private = Join-Path $PWD '.tools/dotnet/dotnet.exe'
    $dotnet = if(Test-Path -LiteralPath $private){$private}else{(Get-Command dotnet -CommandType Application).Source}
    $env:DOTNET_ROOT = Split-Path -Parent $dotnet
    $env:DOTNET_CLI_HOME = Join-Path $PWD '.tools/home'
    $env:NUGET_PACKAGES = Join-Path $PWD '.tools/packages'
    $env:DOTNET_NOLOGO = '1'
    $env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
    $test = Join-Path $PWD ('.tools/check-' + [guid]::NewGuid().ToString('N'))
    $mods = Join-Path $test 'Mods'
    [void][IO.Directory]::CreateDirectory((Join-Path $mods 'Probe'))
    $ver = (Get-Content -LiteralPath 'src/StardewHoldem.Mod/manifest.json' -Raw | ConvertFrom-Json).Version
    [IO.Compression.ZipFile]::ExtractToDirectory((Join-Path $PWD "artifacts/StardewHoldem-$ver.zip"),$mods)
    [void][IO.Directory]::CreateDirectory((Join-Path $test 'Harness'))
    Copy-Item -LiteralPath 'scripts/GameProbe.cs' -Destination (Join-Path $test 'Harness/Probe.cs')
    @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <EnableModDeploy>false</EnableModDeploy>
    <EnableModZip>false</EnableModZip>
  </PropertyGroup>
  <ItemGroup><PackageReference Include="Pathoschild.Stardew.ModBuildConfig" Version="4.4.0" /></ItemGroup>
</Project>
"@ | Set-Content -LiteralPath (Join-Path $test 'Harness/Probe.csproj') -Encoding utf8
    & $dotnet build "$test/Harness" -c Release "-p:GamePath=$GamePath" -p:NuGetAudit=false
    if ($LASTEXITCODE) { throw 'Failed to compile probe.' }
    Copy-Item -LiteralPath "$test/Harness/bin/Release/net6.0/Probe.dll" -Destination "$mods/Probe"
    @{
        Name='LocalProbe'
        Author='local'
        UniqueID='local.HoldemProbe'
        Version='1.0.0'
        Description='In-memory saloon integration test'
        EntryDll='Probe.dll'
        Dependencies=@(@{UniqueID='st2eam.StardewHoldem'})
    } | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath "$mods/Probe/manifest.json" -Encoding utf8
    [IO.File]::WriteAllText((Join-Path $test 'isolated-test.flag'),'local')
    $proc=Start-Process -FilePath (Join-Path $GamePath 'StardewModdingAPI.exe') -WorkingDirectory $GamePath -ArgumentList @('--no-terminal','--mods-path',('"' + $mods + '"')) -WindowStyle Hidden -PassThru -RedirectStandardOutput "$test/out.txt" -RedirectStandardError "$test/err.txt"
    if (!$proc.WaitForExit(90000)){ throw "Timed out waiting for probe, PID $($proc.Id)" }
    $details = Get-Content -LiteralPath "$test/probe.txt" -Raw
    $details
    if($proc.ExitCode -ne 0 -or $details -notmatch 'Done' -or $details -notmatch 'Actual room action: st2eam.StardewHoldem_Play' -or
        $details -notmatch 'Sam Fri pool action: False' -or $details -notmatch 'Showdown after' -or
        $details -notmatch 'Arrived at goal: ([1-5])/\1') {throw 'Integration probe failed.'}
    $saved = Get-Content -LiteralPath "$mods/StardewHoldem/config.json" -Raw | ConvertFrom-Json
    if ($saved.FreezeTime -ne $true -or $saved.Sound -ne $true -or $saved.ReduceMotion -ne $false) {
        throw 'Freeze time must persist without changing the other settings.'
    }
    foreach ($image in @('preview.png','showdown.png','history.png','compact.png','compact-history.png','allin.png','payouts.png','deal.png','review.png','settings.png','frozen-settings.png','frozen.png','farewell.png','compact-farewell-1.png','invitations.png','compact-invitations.png')) {
        Copy-Item -LiteralPath "$test/$image" -Destination 'artifacts' -Force
    }
    "PASS isolated SMAPI $test"
} finally {Pop-Location}
