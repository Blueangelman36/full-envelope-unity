# Rebuilds Resources/Models and Tests/Golden from the original Full Envelope's own code.
# Needs Android Studio (for its Java and Kotlin compiler) and a clone of the original.
#
#   powershell -ExecutionPolicy Bypass -File tools\export\export.ps1 -Source C:\path\to\full-envelope
#
# The original's compiled classes are kept in -Work and reused while its commit is the same.
param(
    [Parameter(Mandatory = $true)][string]$Source,
    [string]$Work = (Join-Path $env:TEMP 'full-envelope-export'),
    [string]$Studio = 'C:\Program Files\Android\Android Studio'
)
$ErrorActionPreference = 'Stop'
$root = Split-Path (Split-Path $PSScriptRoot)
$java = Join-Path $Studio 'jbr\bin\java.exe'
$home2 = Join-Path $Studio 'plugins\Kotlin\kotlinc'
New-Item -ItemType Directory -Force $Work | Out-Null

function Invoke-Kotlin([string[]]$Files, [string]$Jar, [string[]]$More) {
    $list = Join-Path $Work 'args.txt'
    # An argument file, because the command line would be too long. Forward slashes: a backslash is an escape in it.
    $lines = @('-nowarn', '-d', ('"' + $Jar.Replace('\', '/') + '"')) + $More + ($Files | ForEach-Object { '"' + $_.Replace('\', '/') + '"' })
    [IO.File]::WriteAllLines($list, $lines)
    # Java's own warnings go to stderr, which PowerShell 5.1 would take for a failure.
    $ErrorActionPreference = 'Continue'
    & $java -cp "$home2\lib\kotlin-compiler.jar" org.jetbrains.kotlin.cli.jvm.K2JVMCompiler -kotlin-home $home2 "@$($list.Replace('\', '/'))" 2>&1 |
        ForEach-Object { "$_" } | Where-Object { $_ -match 'error:' }
    if ($LASTEXITCODE -ne 0) { throw "The Kotlin compiler failed on $Jar" }
}

$commit = (git -C $Source rev-parse --short HEAD).Trim()
$sim = Join-Path $Work "sim-$commit.jar"
if (-not (Test-Path $sim)) {
    $main = Join-Path $Source 'app\src\main\java\jetsim'
    # Everything but the two files that need Android.
    $files = @(Get-ChildItem "$main\physics\*.kt") + @(Get-ChildItem "$main\render\*.kt" | Where-Object { $_.Name -notin 'Gl.kt', 'SceneRenderer.kt' })
    Invoke-Kotlin ($files | ForEach-Object { $_.FullName }) $sim @()
}
$tool = Join-Path $Work 'export.jar'
$simPath = $sim.Replace('\', '/')
Invoke-Kotlin @((Join-Path $PSScriptRoot 'Export.kt')) $tool @('-cp', "`"$simPath`"", "`"-Xfriend-paths=$simPath`"")

& $java -cp "$tool;$sim;$home2\lib\kotlin-stdlib.jar" ExportKt "$root\Assets\FullEnvelope\Resources\Models" "$root\Assets\FullEnvelope\Tests\Golden"
if ($LASTEXITCODE -ne 0) { throw 'The export failed' }
"exported from full-envelope $commit"
