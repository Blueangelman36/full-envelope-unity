# Runs every check on this computer: the simulation by itself, then the same and the rest inside Unity,
# then, if there is a Windows build, the real app flown by a script (Tryout.cs).
$ErrorActionPreference = "Stop"
. (Join-Path $PSScriptRoot "unity.ps1")
$root = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
# .NET 10: installed by itself, or the one that comes with some versions of Unity.
$dotnet = Get-Command dotnet -ErrorAction SilentlyContinue | Where-Object { (& $_.Source --list-sdks) -match "^10\." } | Select-Object -First 1 -ExpandProperty Source
if (-not $dotnet) { $dotnet = Get-Item "C:\Program Files\Unity\Hub\Editor\*\Editor\Data\DotNetSdk\dotnet.exe" -ErrorAction SilentlyContinue | Select-Object -First 1 -ExpandProperty FullName }
if ($dotnet) {
    & $dotnet run -c Release --project (Join-Path $PSScriptRoot "simtests")
    if ($LASTEXITCODE -ne 0) { Write-Host "The simulation's checks failed." -ForegroundColor Red; exit 1 }
} else { Write-Host "No .NET 10 SDK here, so the simulation's checks run only inside Unity." }
$results = Join-Path $root "Logs\tests.xml"
if (Test-Path $results) { Remove-Item $results }
Invoke-Unity -Arguments @("-runTests", "-testPlatform", "EditMode", "-testResults", "`"$results`"") -Log (Join-Path $root "Logs\tests.log") | Out-Null
if (-not (Test-Path $results)) { Write-Host "Unity didn't get as far as the tests: see Logs\tests.log" -ForegroundColor Red; exit 1 }
$run = ([xml](Get-Content $results -Raw)).'test-run'
Write-Host "In Unity: $($run.passed) passed, $($run.failed) failed, $($run.skipped) skipped"
if ([int]$run.failed -gt 0) {
    Select-Xml -Path $results -XPath "//test-case[@result='Failed']" | ForEach-Object { Write-Host "  $($_.Node.name): $($_.Node.failure.message.InnerText)" -ForegroundColor Red }
    exit 1
}
$app = Join-Path $root "Build\Windows\FullEnvelope.exe"
if (-not (Test-Path $app)) { Write-Host "Not flown: there is no Windows build. Make one with tools\build.ps1."; exit 0 }
$log = Join-Path $root "Logs\try.log"
$p = Start-Process $app -ArgumentList "-try", "-screen-width", "1280", "-screen-height", "720", "-screen-fullscreen", "0", "-logFile", "`"$log`"" -PassThru
$null = $p.Handle # without this Windows PowerShell forgets the exit code
if (-not $p.WaitForExit(150000)) { $p.Kill(); Write-Host "The app didn't finish its flight: see Logs\try.log" -ForegroundColor Red; exit 1 }
Select-String -Path $log -Pattern "^TRY FAILED|^TRY everything|^TRY \d|Exception" | ForEach-Object { Write-Host $_.Line }
if ($p.ExitCode -ne 0) { Write-Host "The app failed its flight: see Logs\try.log" -ForegroundColor Red; exit 1 }
