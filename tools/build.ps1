# Builds the app on this computer.
#   build.ps1 -For Windows            Build\Windows\FullEnvelope.exe
#   build.ps1 -For Android            Build\Android\full-envelope-unity.apk, signed with your key (asks for its password)
#   build.ps1 -For Android -Publish   ... and puts it on the repository's Releases page
param(
    [ValidateSet("Windows", "Android")][string]$For = "Windows",
    [switch]$Publish
)
$ErrorActionPreference = "Stop"
. (Join-Path $PSScriptRoot "unity.ps1")
$root = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$log = Join-Path $root "Logs\build-$For.log"

if ($For -eq "Android") {
    $player = Join-Path (Get-UnityFolder) "Data\PlaybackEngines\AndroidPlayer"
    if (-not (Test-Path (Join-Path $player "OpenJDK"))) {
        Write-Host "Unity's Android modules aren't installed yet: README, 'Build the Android app', step 1." -ForegroundColor Red
        exit 1
    }
    $key = Join-Path ([Environment]::GetFolderPath("MyDocuments")) "full-envelope-unity-release.p12"
    if (-not (Test-Path $key)) { Write-Host "No signing key at $key. Make it once with tools\make-signing-key.ps1." -ForegroundColor Red; exit 1 }
    if ($Publish -and (git -C $root status --porcelain)) { Write-Host "There are changes that aren't committed. Publish only what is in the repository." -ForegroundColor Red; exit 1 }
    $env:FE_KEYSTORE = $key
    $env:FE_KEY_PASSWORD = Read-Secret "Password of the signing key"
    Write-Host "Building the Android app. This takes about 10 minutes."
}
$target = if ($For -eq "Android") { "Android" } else { "Win64" }
try { $code = Invoke-Unity -Arguments @("-quit", "-buildTarget", $target, "-executeMethod", "FullEnvelope.EditorTools.Builds.$For") -Log $log }
finally { Remove-Item Env:\FE_KEYSTORE, Env:\FE_KEY_PASSWORD -ErrorAction SilentlyContinue }
Select-String -Path $log -Pattern "^BUILD |error CS" | ForEach-Object { $_.Line } | Select-Object -Unique
if ($code -ne 0) { Write-Host "The build failed. The whole story is in $log" -ForegroundColor Red; exit 1 }

if ($Publish -and $For -eq "Android") {
    # The number comes out of the finished file, so the release can't be called something the app isn't.
    $apk = Join-Path $root "Build\Android\full-envelope-unity.apk"
    $aapt = Get-ChildItem (Join-Path $player "SDK\build-tools") -Recurse -Filter aapt2.exe | Select-Object -Last 1 -ExpandProperty FullName
    $badge = & $aapt dump badging $apk | Select-Object -First 1
    if ($badge -notmatch "versionCode='(\d+)' versionName='([^']+)'") { throw "Couldn't read the version of $apk" }
    $number = $Matches[1]; $name = $Matches[2]
    Write-Host "Built. Putting $name on the Releases page..."
    git -C $root push
    if ($LASTEXITCODE -ne 0) { throw "git push failed" }
    gh release create "build-$number" $apk --repo Blueangelman36/full-envelope-unity --target (git -C $root rev-parse HEAD) --title "Full Envelope (Unity) $name" --generate-notes
    if ($LASTEXITCODE -ne 0) { throw "Publishing failed" }
}
