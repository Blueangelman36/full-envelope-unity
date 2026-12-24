# Shared by the other scripts: finds the Unity editor this project was made with, and runs it.

function Get-UnityFolder {
    $line = Get-Content (Join-Path $PSScriptRoot "..\ProjectSettings\ProjectVersion.txt") | Select-Object -First 1
    $version = $line.Split(":")[1].Trim()
    $folder = "C:\Program Files\Unity\Hub\Editor\$version\Editor"
    if (-not (Test-Path (Join-Path $folder "Unity.exe"))) { throw "Unity $version isn't installed. In Unity Hub: Installs, Install Editor, $version." }
    return $folder
}

# Runs a method of the project's editor scripts without opening the editor. The project must not be open in Unity.
function Invoke-Unity([string[]]$Arguments, [string]$Log) {
    $project = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
    New-Item -ItemType Directory -Force (Split-Path $Log) | Out-Null
    $all = @("-batchmode", "-projectPath", "`"$project`"", "-logFile", "`"$Log`"") + $Arguments
    # Not -Wait: that also waits for every program Unity leaves behind, such as Gradle's, which stays for hours.
    $p = Start-Process -FilePath (Join-Path (Get-UnityFolder) "Unity.exe") -ArgumentList $all -PassThru -WindowStyle Hidden
    $null = $p.Handle   # without this, Windows PowerShell forgets the exit code
    $clock = [Diagnostics.Stopwatch]::StartNew()
    $live = -not [Console]::IsOutputRedirected
    Write-Host "Unity is working. Leave this window open. The details go to $Log"
    $said = 0
    while (-not $p.WaitForExit(1000)) {
        $minutes = [int][Math]::Floor($clock.Elapsed.TotalMinutes)
        if ($live) { Write-Host ("`r  still working: {0} min {1:00} s " -f $minutes, $clock.Elapsed.Seconds) -NoNewline }
        elseif ($minutes -gt $said) { $said = $minutes; Write-Host "  still working: $minutes min" }
    }
    if ($live) { Write-Host "" }
    return $p.ExitCode
}

function Read-Secret([string]$Prompt) {
    $secure = Read-Host $Prompt -AsSecureString
    $at = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)
    try { return [Runtime.InteropServices.Marshal]::PtrToStringBSTR($at) }
    finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($at) }
}
