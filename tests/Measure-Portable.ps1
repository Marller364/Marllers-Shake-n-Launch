[CmdletBinding()]
param(
    [ValidateRange(2, 60)]
    [int]$Seconds = 15,
    [string]$Exe = (Join-Path (Split-Path -Parent $PSScriptRoot) 'publish\MarllersShakeNLaunch.exe')
)

$ErrorActionPreference = 'Stop'
$exePath = (Resolve-Path -LiteralPath $Exe).Path
$arguments = @{
    FilePath = $exePath
    WorkingDirectory = Split-Path -Parent $exePath
    WindowStyle = 'Hidden'
    PassThru = $true
}
$instance = $null
$duplicate = $null
try {
    $instance = Start-Process @arguments
    Start-Sleep -Seconds 3
    $instance.Refresh()
    if ($instance.HasExited) {
        throw "MGL stopped during startup (code $($instance.ExitCode)). Verify that MGL is not already running."
    }
    if ($instance.MainWindowHandle -ne 0) {
        throw 'MGL exposed a main window at startup.'
    }

    $core = $instance.Modules | Where-Object ModuleName -eq 'coreclr.dll' | Select-Object -First 1
    $runtimeDirectory = Join-Path (Split-Path -Parent $exePath) 'runtime'
    if (-not $core -or -not $core.FileName.StartsWith($runtimeDirectory + '\', [StringComparison]::OrdinalIgnoreCase)) {
        throw 'MGL did not load the bundled runtime.'
    }
    Write-Output ('Runtime: ' + $core.FileName.Substring($runtimeDirectory.Length + 1))
    $duplicate = Start-Process @arguments
    if (-not $duplicate.WaitForExit(5000) -or $duplicate.ExitCode -ne 0) {
        throw 'The duplicate process did not exit cleanly.'
    }
    if ($instance.HasExited) {
        throw 'The first instance stopped when a second one started.'
    }
    Write-Output 'PASS startup with hidden window and single-instance mutex'

    $watch = [Diagnostics.Stopwatch]::StartNew()
    $initialCpu = $instance.TotalProcessorTime.TotalMilliseconds
    Start-Sleep -Seconds $Seconds
    $instance.Refresh()
    if ($instance.HasExited) {
        throw 'MGL stopped during measurement.'
    }
    $percent = 100 * ($instance.TotalProcessorTime.TotalMilliseconds - $initialCpu) /
        ($watch.Elapsed.TotalMilliseconds * [Environment]::ProcessorCount)
    Write-Output ('Seconds={0:F1}; logical CPUs={1}; CPU average={2:F3}%; working set={3:F1} MiB; private bytes={4:F1} MiB' -f
        $watch.Elapsed.TotalSeconds, [Environment]::ProcessorCount, $percent, ($instance.WorkingSet64 / 1MB),
        ($instance.PrivateMemorySize64 / 1MB))
} finally {
    foreach ($process in @($duplicate, $instance)) {
        if (-not $process) { continue }
        if (-not $process.HasExited) {
            $process.Kill()
            $process.WaitForExit(5000) | Out-Null
        }
        $process.Dispose()
    }
}
