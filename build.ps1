[CmdletBinding()]
param(
    [switch]$Test,
    [string]$DotnetRoot,
    [ValidateSet("publish","publish-preview2","publish-preview3","publish-preview4","publish-stable")][string]$OutputFolder = "publish"
)

$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
$cache = Join-Path $PSScriptRoot '.build'
$feed = Join-Path (Split-Path -Parent $PSScriptRoot) 'NuGetPackages'
$env:DOTNET_CLI_HOME = $cache
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
$env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = 'false'
$env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE = 'true'
$env:NUGET_PACKAGES = Join-Path $cache 'packages'
$env:APPDATA = Join-Path $cache 'appdata'

if (-not $DotnetRoot) {
    $DotnetRoot = Split-Path -Parent (Get-Command dotnet.exe).Source
}
$dotnet = Join-Path $DotnetRoot 'dotnet.exe'
$coreRoot = Join-Path $DotnetRoot 'shared\Microsoft.NETCore.App'
$desktopRoot = Join-Path $DotnetRoot 'shared\Microsoft.WindowsDesktop.App'
$runtimeVersion = Get-ChildItem -LiteralPath $desktopRoot -Directory |
    Where-Object { $_.Name -match '^10\.0\.\d+$' -and
        (Test-Path -LiteralPath (Join-Path $coreRoot $_.Name)) -and
        (Test-Path -LiteralPath (Join-Path $DotnetRoot ('host\fxr\' + $_.Name + '\hostfxr.dll'))) } |
    Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1 -ExpandProperty Name
if (-not $runtimeVersion) {
    throw ".NET 10 x64 Core and Windows Desktop runtimes were not found in $DotnetRoot"
}

if (-not (Test-Path -LiteralPath $feed -PathType Container)) {
    New-Item -ItemType Directory -Path (Join-Path $cache 'offline-feed') -Force | Out-Null
    $feed = Join-Path $cache 'offline-feed'
}

$stage = Join-Path $cache ('publish-' + [guid]::NewGuid().ToString('N'))
& $dotnet publish src/MarllersShakeNLaunch.csproj -c Release -r win-x64 --self-contained false --source $feed `
    -p:NuGetAudit=false -p:AppHostDotNetSearch=AppRelative -p:AppHostRelativeDotNet=runtime -o $stage
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

$configPath = Join-Path $stage 'MarllersShakeNLaunch.runtimeconfig.json'
$config = Get-Content -LiteralPath $configPath -Raw | ConvertFrom-Json
$config.runtimeOptions | Add-Member -NotePropertyName rollForward -NotePropertyValue 'Disable' -Force
foreach ($framework in $config.runtimeOptions.frameworks) {
    $framework.version = $runtimeVersion
}
[IO.File]::WriteAllText($configPath, ($config | ConvertTo-Json -Depth 8), [Text.UTF8Encoding]::new($false))

$runtime = Join-Path $stage 'runtime'
$hostFxrDirectory = Join-Path $runtime ('host\fxr\' + $runtimeVersion)
$core = Join-Path $runtime 'shared\Microsoft.NETCore.App'
$desktop = Join-Path $runtime 'shared\Microsoft.WindowsDesktop.App'
New-Item -ItemType Directory -Path $hostFxrDirectory,$core,$desktop -Force | Out-Null
Copy-Item -LiteralPath (Join-Path $DotnetRoot ('host\fxr\' + $runtimeVersion + '\hostfxr.dll')) -Destination $hostFxrDirectory
Copy-Item -LiteralPath (Join-Path $coreRoot $runtimeVersion) -Destination $core -Recurse
Copy-Item -LiteralPath (Join-Path $desktopRoot $runtimeVersion) -Destination $desktop -Recurse
foreach ($notice in @('LICENSE.txt', 'ThirdPartyNotices.txt')) {
    Copy-Item -LiteralPath (Join-Path $DotnetRoot $notice) -Destination $runtime
}

New-Item -ItemType Directory -Path (Join-Path $PSScriptRoot $OutputFolder) -Force | Out-Null
Copy-Item -Path (Join-Path $stage '*') -Destination (Join-Path $PSScriptRoot $OutputFolder) -Recurse -Force
$oldExe = Join-Path (Join-Path $PSScriptRoot $OutputFolder) 'MarllersShakeNLaunch.exe'
$newExe = Join-Path (Join-Path $PSScriptRoot $OutputFolder) "Marller's Shake'n'Launch.exe"
Copy-Item -LiteralPath $oldExe -Destination $newExe -Force
$resolvedStage = (Resolve-Path -LiteralPath $stage).Path
$resolvedCache = (Resolve-Path -LiteralPath $cache).Path.TrimEnd([IO.Path]::DirectorySeparatorChar)
if ((Split-Path -Parent $resolvedStage) -eq $resolvedCache -and (Split-Path -Leaf $resolvedStage) -match '^publish-[0-9a-f]{32}$') {
    Remove-Item -LiteralPath $resolvedStage -Recurse
}
Write-Output "Published Windows x64 with private .NET runtime $runtimeVersion."

if ($Test) {
    & $dotnet restore tests/Mgl.FunctionalTests.csproj --source $feed -p:NuGetAudit=false
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    & $dotnet build tests/Mgl.FunctionalTests.csproj --no-restore -c Release
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    $testDirectory = Join-Path $PSScriptRoot 'tests\bin\Release\net9.0-windows'
    $testConfigPath = Join-Path $testDirectory 'Mgl.FunctionalTests.runtimeconfig.json'
    $testConfig = Get-Content -LiteralPath $testConfigPath -Raw | ConvertFrom-Json
    $testConfig.runtimeOptions | Add-Member -NotePropertyName rollForward -NotePropertyValue 'Disable' -Force
    foreach ($framework in $testConfig.runtimeOptions.frameworks) {
        $framework.version = $runtimeVersion
    }
    [IO.File]::WriteAllText($testConfigPath, ($testConfig | ConvertTo-Json -Depth 8), [Text.UTF8Encoding]::new($false))
    & (Join-Path $testDirectory 'Mgl.FunctionalTests.exe')
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}
