# Builds the 3D models in Resources/Models from the Kotlin files in this folder.
# Needs Android Studio (for its Java and Kotlin compiler) and a clone of the original Full Envelope,
# for the aircraft's measurements and the cockpits. The clone is only read, at the commit below.
#
#   powershell -ExecutionPolicy Bypass -File tools\models\models.ps1 -Source C:\path\to\full-envelope
#
# -Out writes them somewhere else, to look at first.
param(
    [Parameter(Mandatory = $true)][string]$Source,
    [string]$Commit = 'b9c7253',
    [string]$Out,
    [string]$Work = (Join-Path $env:TEMP 'full-envelope-export'),
    [string]$Studio = 'C:\Program Files\Android\Android Studio'
)
$ErrorActionPreference = 'Stop'
. (Join-Path (Split-Path $PSScriptRoot) 'export\kotlin.ps1')
$root = Split-Path (Split-Path $PSScriptRoot)
if (-not $Out) { $Out = Join-Path $root 'Assets\FullEnvelope\Resources\Models' }

$original = Get-OriginalJar $Commit
$tool = Join-Path $Work 'models.jar'
$path = $original.Replace('\', '/')
Invoke-Kotlin @(Get-ChildItem "$PSScriptRoot\*.kt" | ForEach-Object { $_.FullName }) $tool @('-cp', "`"$path`"", "`"-Xfriend-paths=$path`"")
# This folder's classes come first, so they stand in for the original's of the same name.
& $java -Xmx3g -cp "$tool;$original;$kotlin\lib\kotlin-stdlib.jar" jetsim.render.ExportKt $Out
if ($LASTEXITCODE -ne 0) { throw 'The export failed' }
