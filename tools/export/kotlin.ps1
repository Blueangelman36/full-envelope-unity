# Shared by export.ps1 and ..\models\models.ps1, which set $Source, $Work and $Studio first.
$java = Join-Path $Studio 'jbr\bin\java.exe'
$kotlin = Join-Path $Studio 'plugins\Kotlin\kotlinc'
New-Item -ItemType Directory -Force $Work | Out-Null

function Invoke-Kotlin([string[]]$Files, [string]$Jar, [string[]]$More) {
    $list = Join-Path $Work 'args.txt'
    # An argument file, because the command line would be too long. Forward slashes: a backslash is an escape in it.
    $lines = @('-nowarn', '-d', ('"' + $Jar.Replace('\', '/') + '"')) + $More + ($Files | ForEach-Object { '"' + $_.Replace('\', '/') + '"' })
    [IO.File]::WriteAllLines($list, $lines)
    # Java's own warnings go to stderr, which PowerShell 5.1 would take for a failure.
    $ErrorActionPreference = 'Continue'
    & $java -cp "$kotlin\lib\kotlin-compiler.jar" org.jetbrains.kotlin.cli.jvm.K2JVMCompiler -kotlin-home $kotlin "@$($list.Replace('\', '/'))" 2>&1 |
        ForEach-Object { "$_" } | Where-Object { $_ -match 'error:' } | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "The Kotlin compiler failed on $Jar" }
}

# The original's classes at one commit, taken from its history: its working files are neither used nor touched.
function Get-OriginalJar([string]$Commit) {
    $jar = Join-Path $Work "sim-$Commit.jar"
    if (Test-Path $jar) { return $jar }
    $copy = Join-Path $Work "src-$Commit"
    New-Item -ItemType Directory -Force $copy | Out-Null
    git -C $Source archive --format=tar -o "$copy\src.tar" $Commit app/src/main/java/jetsim
    if ($LASTEXITCODE -ne 0) { throw "$Source has no commit $Commit" }
    # Windows' own tar: Git's, if it comes first in the path, takes "C:" for another computer.
    & "$env:SystemRoot\System32\tar.exe" -xf "$copy\src.tar" -C $copy
    if ($LASTEXITCODE -ne 0) { throw "Couldn't unpack $copy\src.tar" }
    $main = Join-Path $copy 'app\src\main\java\jetsim'
    # Everything but the two files that need Android.
    $files = @(Get-ChildItem "$main\physics\*.kt") + @(Get-ChildItem "$main\render\*.kt" | Where-Object { $_.Name -notin 'Gl.kt', 'SceneRenderer.kt' })
    Invoke-Kotlin ($files | ForEach-Object { $_.FullName }) $jar @()
    return $jar
}
