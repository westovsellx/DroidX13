# DroidX13

DroidX13 is a lightweight Windows desktop launcher and management UI for the official Android Emulator. It is not a replacement Android virtualization engine: it manages the Android SDK emulator and ADB installed on your PC.

## Features
- Windows Forms launcher targeting .NET 8.
- Detects Android SDK from `ANDROID_SDK_ROOT`, `ANDROID_HOME`, or the standard user SDK folder.
- Lists and starts/stops Android Virtual Devices (AVDs).
- Installs APK files with ADB.
- Opens an ADB shell and displays connected devices.
- GitHub Actions workflow builds a self-contained Windows x64 publish folder.

## Requirements
- Windows 10/11 x64 with hardware virtualization enabled.
- .NET 8 SDK to build locally.
- Android SDK Command-line Tools, Android Emulator, Platform-Tools, and an Android system image.
- For best performance, enable Windows Hypervisor Platform (WHPX) where supported.

## Install Android 13 emulator
Open PowerShell in the repository and run:

```powershell
Set-ExecutionPolicy -Scope Process Bypass
.\scripts\Install-Android13.ps1
```

The script installs Android 13 (API 33), Google APIs x86_64 image, emulator and platform-tools, then creates an AVD named `DroidX13_API_33`.

If the SDK is installed in a non-standard location, set `ANDROID_SDK_ROOT` before running the script.

## Build
```powershell
dotnet restore .\src\DroidX13.Launcher\DroidX13.Launcher.csproj
dotnet publish .\src\DroidX13.Launcher\DroidX13.Launcher.csproj -c Release -r win-x64 --self-contained true
```

Output: `src/DroidX13.Launcher/bin/Release/net8.0-windows/win-x64/publish/`.

The GitHub Actions workflow also builds this output on pushes to `main`. Download it from the Actions run's Artifacts section. Tag a commit as `v1.0.0` to publish a GitHub Release containing the ZIP.

## FPS note
The launcher does not promise 999 real FPS. Emulator frame rate is constrained by the host CPU/GPU, guest workload, display refresh rate, and emulator rendering pipeline. Avoid advertising an FPS cap as guaranteed performance.

## Current scope
This is the initial functional launcher foundation. It starts the official emulator in its own window; it does not embed the emulator display, bundle proprietary Google Play images, or bypass Android/Google licensing.
