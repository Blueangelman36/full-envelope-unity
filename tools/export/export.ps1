# Rebuilds Tests/Golden, the recorded flights, from the original Full Envelope's own code.
# Needs Android Studio (for its Java and Kotlin compiler) and a clone of the original, which is only read.
#
#   powershell -ExecutionPolicy Bypass -File tools\export\export.ps1 -Source C:\path\to\full-envelope -Commit b9c7253
#
# The original's compiled classes are kept in -Work and reused. The 3D models have their own script: ..\models\models.ps1.
param(
    [Parameter(Mandatory = $true)][string]$Source,
    [Parameter(Mandatory = $true)][string]$Commit,
    [string]$Work = (Join-Path $env:TEMP 'full-envelope-export'),
    [string]$Studio = 'C:\Program Files\Android\Android Studio'
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'kotlin.ps1')
$root = Split-Path (Split-Path $PSScriptRoot)

$original = Get-OriginalJar $Commit
$tool = Join-Path $Work 'export.jar'
$path = $original.Replace('\', '/')
Invoke-Kotlin @((Join-Path $PSScriptRoot 'Export.kt')) $tool @('-cp', "`"$path`"", "`"-Xfriend-paths=$path`"")
& $java -cp "$tool;$original;$kotlin\lib\kotlin-stdlib.jar" ExportKt "$root\Assets\FullEnvelope\Tests\Golden"
if ($LASTEXITCODE -ne 0) { throw 'The export failed' }
"exported from full-envelope $Commit"
