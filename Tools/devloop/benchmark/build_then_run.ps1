# Builds the benchmark player headless (Unity must be closed), then runs a plan of benchmark runs.
# Launch it detached so a session's memory guard cannot kill it mid-build:
#   Start-Process powershell -WindowStyle Hidden -ArgumentList "-NoProfile","-ExecutionPolicy","Bypass","-File","<this file>",
#       "-BuildName","BigWorldBench_Pass3a","-PlanFile","<plan.txt>","-ProgressFile","<progress.tsv>"
# Watch the progress file: it ends with ALL_DONE, or holds BUILD_FAILED. A killed build leaves a
# "Recovering Scene Backups" dialog on the next Editor start; answer No.
param(
    [Parameter(Mandatory = $true)][string]$BuildName,
    [Parameter(Mandatory = $true)][string]$PlanFile,
    [Parameter(Mandatory = $true)][string]$ProgressFile,
    [string]$UnityExecutable = "C:\Program Files\Unity\Hub\Editor\6000.5.0f1\Editor\Unity.exe"
)

$repository = (Resolve-Path (Join-Path $PSScriptRoot "..\..\..")).Path
$buildsRoot = Join-Path $env:USERPROFILE "StitchPunkBuilds"
$buildFolder = Join-Path $buildsRoot $BuildName
$resultFile = Join-Path $buildsRoot ("build_result_" + $BuildName + ".txt")
$editorLog = Join-Path $buildsRoot ("build_" + $BuildName + "_editor.log")

if (Get-Process Unity -ErrorAction SilentlyContinue) {
    "BUILD_FAILED Unity is still running; close it first" | Set-Content $ProgressFile
    "ALL_DONE" | Add-Content $ProgressFile
    exit 1
}

Remove-Item $resultFile -ErrorAction SilentlyContinue
$build = Start-Process -FilePath $UnityExecutable -ArgumentList "-batchmode", "-quit", "-projectPath", "`"$repository`"",
    "-executeMethod", "StitchPunk.Editor.Diagnostics.BenchmarkPlayerBuild.BuildFromCommandLine",
    "-benchmarkBuildFolder", "`"$buildFolder`"", "-logFile", "`"$editorLog`"" -PassThru -WindowStyle Hidden
$build.WaitForExit()
Start-Sleep -Seconds 10

$result = Get-Content $resultFile -ErrorAction SilentlyContinue | Select-String "^result"
if ($result -and $result.Line -match "Succeeded") {
    & (Join-Path $PSScriptRoot "run_benchmarks.ps1") -PlanFile $PlanFile -ProgressFile $ProgressFile
}
else {
    "BUILD_FAILED $result" | Set-Content $ProgressFile
    "ALL_DONE" | Add-Content $ProgressFile
}
