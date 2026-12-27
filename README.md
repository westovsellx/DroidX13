# DroidX13

**DroidX13** is a Windows desktop control panel for Google's official Android Emulator. It manages Android Virtual Devices (AVDs) and connected emulator instances through Android SDK tools and ADB.

> DroidX13 is a launcher/manager, not an independent virtualization engine. The Android Emulator and Android system image are installed separately from the official Android SDK.

## Current features

- Detect Android SDK using `ANDROID_SDK_ROOT`, `ANDROID_HOME`, or the standard per-user Windows SDK folder.
- List, create and delete Android Virtual Devices.
- Launch an AVD with configurable virtual CPU count, RAM and display resolution.
- List connected ADB devices and select the target emulator.
- Stop the selected emulator instead of accidentally stopping an arbitrary device.
- Install APK files on the selected device.
- Run ADB commands against the selected device.
- Publish a self-contained Windows x64 app through GitHub Actions and package it as a ZIP.

## Requirements

- Windows 10/11, 64-bit.
- Android SDK command-line tools.
- Android Emulator.
- Android SDK Platform-Tools (ADB).
- Android 13 (API 33) Google APIs x86_64 system image.
- .NET 8 SDK only if building locally.

## Install Android components

1. Install Android Studio or the Android SDK command-line tools.
2. Ensure the command-line tools are installed at `<SDK>\cmdline-tools\latest\bin\sdkmanager.bat`.
3. Open PowerShell and run:

   ```powershell
   Set-ExecutionPolicy -Scope Process Bypass
   .\scripts\Install-Android13.ps1
   ```

   To use a non-default SDK directory:

   ```powershell
   .\scripts\Install-Android13.ps1 -Sdk "D:\Android\Sdk"
   ```

4. Restart the terminal after installation. The script sets `ANDROID_SDK_ROOT` for your Windows user.
5. Launch DroidX13 and click **Create API 33** (or create an AVD named `DroidX13_API_33` manually).

## Download the Windows app

1. Open the repository's [Actions page](https://github.com/westovsellx/DroidX13/actions).
2. Open the latest successful **Build DroidX13** run.
3. Download the `DroidX13-win-x64` artifact.
4. Extract the ZIP and run `DroidX13.exe`.

The application is self-contained with respect to .NET, but it does not bundle Android SDK tools or Android system images. Those components must be installed separately.

## Build locally

```powershell
dotnet publish src/DroidX13.Launcher/DroidX13.Launcher.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true
```

## Notes and limitations

- The FPS target control is informational only. The Android Emulator does not provide a portable command-line FPS-cap switch; actual frame rate depends on the host CPU/GPU, guest workload, emulator rendering and display refresh rate.
- The Android display opens in the official Emulator window; it is not embedded inside the DroidX13 control panel.
- Google Play system images and proprietary Google services are not redistributed by this project.
- ADB commands are sent directly to the selected device. Use only commands you understand.

## Project layout

- `src/DroidX13.Launcher/` — Windows Forms launcher.
- `scripts/Install-Android13.ps1` — Android 13 SDK component installer.
- `.github/workflows/build.yml` — Windows x64 build and artifact packaging.
