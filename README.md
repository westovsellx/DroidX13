# DroidX13

A redesigned Windows desktop launcher and control center for the **official Android Emulator**. DroidX13 manages Android SDK virtual devices and ADB; it is not a standalone virtualization engine.

## What's new in 2.0
- Rebuilt desktop UI with a modern dark theme, responsive dashboard, navigation and activity console.
- Quick launch controls for AVD, CPU cores, RAM, display resolution and requested FPS cap.
- Android SDK discovery through ANDROID_SDK_ROOT, ANDROID_HOME and the standard Windows SDK location.
- Create Android 13 virtual devices, launch/stop the official emulator and install APK files.
- Safer process invocation using structured arguments rather than shell-concatenated commands.
- Self-contained Windows x64 publishing through GitHub Actions.

## Requirements
Windows 10/11 x64, .NET 8 SDK for local builds, Android SDK command-line tools, Android Emulator, Platform-Tools and the Android 13 (API 33) Google APIs x86_64 system image.

## Setup
Install the SDK components using Android Studio SDK Manager. Install:
- Android SDK Platform-Tools
- Android Emulator
- Android SDK Command-line Tools (latest)
- Android 13 / API 33 Google APIs x86_64 system image

Set ANDROID_SDK_ROOT if the SDK is not in the default Windows location. Launch DroidX13, create an Android 13 profile, select it and press **Start emulator**.

## Build
```powershell
dotnet publish src/DroidX13.Launcher/DroidX13.Launcher.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true
```

GitHub Actions builds a self-contained Windows x64 executable on every push and pull request. Download the `DroidX13-win-x64` artifact from the Actions run.

## Performance notes
The FPS setting is a requested emulator cap, not a guarantee of actual rendered frames per second. Real performance depends on the host CPU/GPU, guest workload, emulator renderer and monitor refresh rate. CPU/RAM options are passed to the emulator at launch.

## Scope
DroidX13 launches the official emulator in its own window. It does not embed the Android display or redistribute proprietary Google Play system images.
