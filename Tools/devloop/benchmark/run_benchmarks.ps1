# Runs benchmark player builds one after another with an idle gap, and records which table each run wrote.
# Usage: powershell -NoProfile -File run_benchmarks.ps1 -PlanFile plan.txt -ProgressFile progress.tsv
# Plan file: one run a line, "label|build folder name|extra arguments" (extra arguments may be empty).
param(
    [Parameter(Mandatory = $true)][string]$PlanFile,
    [Parameter(Mandatory = $true)][string]$ProgressFile,
    [int]$IdleSecondsBetweenRuns = 120,
    [int]$RunTimeoutSeconds = 1200
)

$buildsRoot = Join-Path $env:USERPROFILE "StitchPunkBuilds"
$perfFolder = Join-Path $env:USERPROFILE "AppData\LocalLow\DefaultCompany\StitchPunkv0\perf"
$commonArguments = "-benchmark -screen-width 1920 -screen-height 1080 -screen-fullscreen 0 -job-worker-count 6"

"label`tbuild`textra`tstarted`tended`texit_code`ttable" | Out-File -FilePath $ProgressFile -Encoding utf8
$planLines = Get-Content $PlanFile | Where-Object { $_.Trim() -ne "" -and -not $_.StartsWith("#") }
$runNumber = 0
foreach ($planLine in $planLines) {
    $runNumber++
    $parts = $planLine.Split("|")
    $label = $parts[0].Trim()
    $buildName = $parts[1].Trim()
    $extraArguments = if ($parts.Length -gt 2) { $parts[2].Trim() } else { "" }
    $executable = Join-Path (Join-Path $buildsRoot $buildName) "StitchPunk.exe"
    $logFile = Join-Path $buildsRoot ("bench_{0:D2}_{1}.log" -f $runNumber, $label)
    $started = Get-Date
    if (-not (Test-Path $executable)) {
        "$label`t$buildName`t$extraArguments`t$($started.ToString('s'))`t`tMISSING_EXE`t" | Out-File -FilePath $ProgressFile -Append -Encoding utf8
        continue
    }
    $arguments = "$commonArguments $extraArguments -logFile `"$logFile`""
    $process = Start-Process -FilePath $executable -ArgumentList $arguments -PassThru
    $finishedInTime = $process.WaitForExit($RunTimeoutSeconds * 1000)
    if (-not $finishedInTime) { Stop-Process -Id $process.Id -Force -ErrorAction SilentlyContinue }
    $ended = Get-Date
    $exitCode = if ($finishedInTime) { $process.ExitCode } else { "TIMEOUT" }
    $table = Get-ChildItem $perfFolder -Filter "benchmark_*.tsv" |
        Where-Object { $_.Name -match '^benchmark_\d{4}-\d{2}-\d{2}_\d{2}-\d{2}-\d{2}\.tsv$' -and $_.LastWriteTime -ge $started } |
        Sort-Object LastWriteTime | Select-Object -Last 1
    $tableName = if ($table) { $table.Name } else { "" }
    "$label`t$buildName`t$extraArguments`t$($started.ToString('s'))`t$($ended.ToString('s'))`t$exitCode`t$tableName" | Out-File -FilePath $ProgressFile -Append -Encoding utf8
    Start-Sleep -Seconds $IdleSecondsBetweenRuns
}
"ALL_DONE`t`t`t$((Get-Date).ToString('s'))`t`t`t" | Out-File -FilePath $ProgressFile -Append -Encoding utf8
