# Makes the app's release signing key, once, ever. Android installs an update only if it is signed
# with the same key as the copy already on the phone.
#
# Run it in PowerShell:
#   powershell -ExecutionPolicy Bypass -File C:\Projects\plane-app-unity\tools\make-signing-key.ps1
#
# It asks you to choose a password (never shown or saved) and puts the key in your Documents
# folder, NOT in this project: the repository is public, and a key pushed to it can never be
# taken back. Afterwards back up the file and its password somewhere safe, such as a password
# manager. If they are lost, no installed copy of the app can ever be updated.

$ErrorActionPreference = "Stop"
$keyPath = Join-Path ([Environment]::GetFolderPath("MyDocuments")) "full-envelope-unity-release.p12"
if (Test-Path $keyPath) {
    Write-Host "A key already exists at $keyPath. Not making a new one: updates signed with a new key wouldn't install over the old app." -ForegroundColor Yellow
    exit 1
}
. (Join-Path $PSScriptRoot "unity.ps1")
$keytool = Join-Path (Get-UnityFolder) "Data\PlaybackEngines\AndroidPlayer\OpenJDK\bin\keytool.exe"
if (-not (Test-Path $keytool)) {
    Write-Host "Unity's Android modules aren't installed yet: README, 'Build the Android app', step 1." -ForegroundColor Red
    exit 1
}
$pw = Read-Secret "Choose a password for the signing key (8 or more characters)"
if ($pw.Length -lt 8) { Write-Host "Too short. Nothing was made." -ForegroundColor Red; exit 1 }
if ($pw -cne (Read-Secret "Type it again")) { Write-Host "The two didn't match. Nothing was made." -ForegroundColor Red; exit 1 }
# Passed through an environment variable, so it never appears on a command line.
$env:FE_KEY_PASSWORD = $pw
try {
    & $keytool -genkeypair -keystore $keyPath -storetype PKCS12 -alias fullenvelope -keyalg RSA -keysize 4096 -validity 10000 -dname "CN=Full Envelope" -storepass:env FE_KEY_PASSWORD -keypass:env FE_KEY_PASSWORD
    if ($LASTEXITCODE -ne 0) { throw "keytool failed (exit $LASTEXITCODE)" }
} finally {
    Remove-Item Env:\FE_KEY_PASSWORD -ErrorAction SilentlyContinue
}
Write-Host "Done. The key is at $keyPath" -ForegroundColor Green
Write-Host "Back it up now, with its password, somewhere outside this computer."
