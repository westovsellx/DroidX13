# DroidX13

A Windows desktop control panel for the official Android Emulator. It manages Android SDK AVDs and ADB; it is not a standalone Android virtualization engine.

## Features
- Detect Android SDK from ANDROID_SDK_ROOT, ANDROID_HOME or the default Windows SDK folder.
- List, create and delete Android Virtual Devices.
- Start/stop emulator with CPU, RAM, resolution and requested FPS-cap settings.
- Install APK files and run ADB commands.
- GitHub Actions builds a self-contained Windows x64 executable artifact.

## Requirements
Windows 10/11 x64, Android SDK command-line tools, Android Emulator, Platform-Tools and the Android 13 (API 33) Google APIs x86_64 image. .NET 8 SDK is needed for local builds.

## Setup
Install the Android SDK components in Android Studio SDK Manager, or run `scripts/Install-Android13.ps1` after installing command-line tools. Then set ANDROID_SDK_ROOT if the SDK is not in the default path.

Create an AVD named DroidX13_API_33 in the app, or run:
`avdmanager create avd -n DroidX13_API_33 -k "system-images;android-33;google_apis;x86_64" -d pixel_6`

## Build
`dotnet publish src/DroidX13.Launcher/DroidX13.Launcher.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true`

Download the `DroidX13-win-x64` artifact from the repository's Actions tab after a successful workflow run.

## FPS
999 is the configurable requested cap only. Actual FPS depends on host CPU/GPU, emulator rendering, guest workload and monitor refresh rate. No software setting can guarantee 999 real frames per second.

This is an initial launcher foundation. It opens the official emulator in its own window; it does not embed the Android display or bundle proprietary Google Play system images.
