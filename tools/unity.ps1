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
    $p = Start-Process -FilePath (Join-Path (Get-UnityFolder) "Unity.exe") -ArgumentList $all -PassThru -Wait -WindowStyle Hidden
    return $p.ExitCode
}

function Read-Secret([string]$Prompt) {
    $secure = Read-Host $Prompt -AsSecureString
    $at = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)
    try { return [Runtime.InteropServices.Marshal]::PtrToStringBSTR($at) }
    finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($at) }
}
