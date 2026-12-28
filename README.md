# DroidX13

DroidX13 is a Windows launcher and adaptive runtime manager for the official Android Emulator. It provides a modern desktop control center, hardware-aware guest sizing, ADB workflows and an Android 13 Google Play image setup path.

> Technical scope: DroidX13 owns its launcher, host detection and runtime orchestration. The Android virtual machine, device compatibility and graphics backend are provided by the official Android Emulator. This repository does not claim to contain a new hypervisor or redistribute Google proprietary components.

## Features
- Modern WPF dashboard, library/performance/settings navigation and activity console.
- Host-aware runtime profile: detects logical CPU count and available host memory, then recommends conservative guest CPU/RAM and display settings.
- Manual override of CPU cores, guest RAM, resolution and requested FPS cap.
- Launch/stop virtual devices, refresh AVD inventory and install APKs through ADB.
- Android 13 / API 33 Google Play x86_64 image installation script.
- Self-contained Windows x64 build in GitHub Actions.

## Requirements
- Windows 10/11 x64 with hardware virtualization enabled in firmware.
- Android SDK Command-line Tools (latest), Android Emulator and Platform-Tools.
- Android 13 (API 33) Google Play x86_64 system image.
- .NET 8 SDK only when building locally.

## Setup with Google Play
1. Install Android Studio or Android SDK Command-line Tools (latest).
2. Open PowerShell in the repository and run:
   `powershell -ExecutionPolicy Bypass -File .\scripts\Install-Android13.ps1`
3. Accept the SDK component licences when prompted. The script installs the official Android 13 Google Play system image.
4. Start DroidX13, click **Create virtual device**, select the generated AVD and launch it.
5. Sign in to your Google account inside the Android guest. Google Play services are supplied by the official Google Play image; they are not bundled or redistributed by DroidX13.

Set `ANDROID_SDK_ROOT` if the SDK is installed outside the standard Windows path.

## Adaptive performance
The initial profile reserves host resources instead of assigning all cores and memory to Android. It targets a requested 60 FPS cap and selects a conservative display size on smaller hosts. Users can still change every exposed setting.

Actual frame rate and input latency depend on CPU/GPU generation, host drivers, virtualization availability, Android workload and emulator renderer. No universal configuration can guarantee stable 60 FPS on every PC. For best results, keep GPU rendering on **Auto**, update graphics drivers and close heavy host applications.

## Build
```powershell
dotnet publish src/DroidX13.Launcher/DroidX13.Launcher.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true
```

GitHub Actions publishes the self-contained Windows x64 app as the `DroidX13-win-x64` artifact for pushes and pull requests.

## Google and licensing
DroidX13 downloads Google Play system images through Google's Android SDK package manager. Users must accept the applicable SDK licences and use Google services under Google's terms. The repository does not package Google Play APKs, proprietary images or credentials.
