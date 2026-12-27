param([string]$Sdk="$env:LOCALAPPDATA\Android\Sdk")
$ErrorActionPreference="Stop"
$manager=Join-Path $Sdk "cmdline-tools\latest\bin\sdkmanager.bat"
if(!(Test-Path $manager)){throw "Install Android command-line tools first. Expected: $manager"}
$env:ANDROID_SDK_ROOT=$Sdk
& $manager --sdk_root=$Sdk "platform-tools" "emulator" "platforms;android-33" "system-images;android-33;google_apis;x86_64"
if($LASTEXITCODE -ne 0){throw "sdkmanager failed: $LASTEXITCODE"}
[Environment]::SetEnvironmentVariable("ANDROID_SDK_ROOT",$Sdk,"User")
Write-Host "Android 13 components installed. Restart terminal and create AVD DroidX13_API_33 in the launcher."
