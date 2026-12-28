param([string]$Sdk="$env:LOCALAPPDATA\Android\Sdk")
$ErrorActionPreference = "Stop"
$manager = Join-Path $Sdk "cmdline-tools\latest\bin\sdkmanager.bat"
if (!(Test-Path $manager)) { throw "Install Android SDK Command-line Tools (latest) first. Expected: $manager" }

$env:ANDROID_SDK_ROOT = $Sdk
Write-Host "Accept the Android SDK component licences when prompted."
& $manager --sdk_root=$Sdk --licenses
if ($LASTEXITCODE -ne 0) { throw "Android SDK licence step failed: $LASTEXITCODE" }

# Google Play system images include Google Play services and the Play Store.
& $manager --sdk_root=$Sdk "platform-tools" "emulator" "platforms;android-33" "system-images;android-33;google_apis_playstore;x86_64"
if ($LASTEXITCODE -ne 0) { throw "Android SDK component installation failed: $LASTEXITCODE" }

[Environment]::SetEnvironmentVariable("ANDROID_SDK_ROOT", $Sdk, "User")
Write-Host ""
Write-Host "Android 13 + Google Play image installed."
Write-Host "Restart DroidX13, then create the DroidX13_API_33 virtual device."
Write-Host "Google account sign-in and Play services updates happen inside the Android guest."
