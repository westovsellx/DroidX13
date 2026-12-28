# DroidX13

**DroidX13** is a Windows desktop launcher and manager for Google's official Android Emulator, with a built-in first-run setup wizard for an Android 13 virtual device.

DroidX13 is not a separate virtualization engine. It installs and controls the official Android SDK components and opens the Android Emulator in its own window.

## Features

- One-click setup/repair of the Android 13 environment from inside the app.
- Automatically installs a Java 17 runtime and downloads the official Android SDK Command-line Tools when missing.
- Accepts SDK licenses and installs Android Platform-Tools (ADB), Android Emulator, Android 13 / API 33 and the Google APIs x86_64 system image.
- Creates the `DroidX13_API_33` virtual device automatically while preserving an existing device and its data.
- Detects SDK folders from `ANDROID_SDK_ROOT`, `ANDROID_HOME` and the standard Windows user SDK location.
- Lists, creates and deletes Android Virtual Devices.
- Exports a stopped AVD, including its virtual disk and settings, into a portable ZIP backup with a versioned manifest.
- Restores a DroidX13 AVD backup as a new virtual device without overwriting the existing AVD; import validates the archive, applies safe extraction and checks the restored config.
- Dedicated installation manager with a user-selected SDK drive/folder, saved installation location, free-space check and retryable setup.
- Display presets for 16:9, 16:10, 4:3, 4:2, 1:1, 9:16, 3:2, 18:9, 20:9, 21:9 and 4:5, with per-preset resolution and DPI configuration.
- Device hardware profiles for Samsung, POCO, Infinix and Redmi, plus a generic Android profile.
- Launches an AVD with configurable virtual CPU count, RAM, display resolution and GPU renderer.
- One-click **Gaming setup** profile recommends a conservative CPU/RAM allocation based on host resources, selects host GPU rendering and a lighter 720p display profile; resource validation warns against starving Windows and the game host.
- Dedicated **Экран и графика** tab: apply/reset Android display resolution, DPI and orientation over ADB.
- Configure Android window, transition and animator-duration scales, or disable all system animations.
- Select automatic, host GPU or SwiftShader software rendering for the next emulator launch.
- Lists connected ADB devices and targets the selected device for commands, APK installation and shutdown.
- Waits for Android boot completion instead of assuming the device is ready after a fixed delay.
- Includes device diagnostics (build, API level, display, memory, storage and battery), PNG screenshots, Android reboot and journal export.
- Bounds the on-screen log history to prevent unbounded memory growth during long sessions.
- Verifies that an available Java runtime is version 17 or newer before passing it to the Android SDK Manager.
- Publishes a self-contained Windows x64 application through GitHub Actions.

## Requirements

- Windows 10/11, 64-bit.
- Internet connection for the first-time Android SDK download.
- Enough free disk space for Android SDK tools and the Android 13 system image (15 GB recommended; setup stops below 8 GB free).
- A compatible CPU with hardware virtualization enabled; Windows Hyper-V/WHPX support is recommended.
- .NET 8 SDK only when building locally.

The app can bootstrap a Java 17 runtime, SDK command-line tools, Android Emulator, ADB and Android 13 system image. Android SDK downloads are provided by Google and are not bundled in the DroidX13 executable.

## AVD backups

Use **Backup AVD** in the management toolbar to export a stopped virtual device, including its virtual disk and settings, to a `.droidx13.zip` archive. Use **Restore AVD** to import that archive as a new device with a `_restored` suffix; the original device and backup file are not overwritten. Backups can be large, so save them to a drive with enough free space. Restore accepts versioned backups created by DroidX13.

## First launch

1. Download and extract `DroidX13-win-x64.zip`, then run `DroidX13.exe`.
2. Click **Install / Repair Android 13**.
3. Allow the app to download and install the official SDK components and accept their licenses.
4. When setup completes, select `DroidX13_API_33` and click **Start**.
5. Use **Install APK** to install an app, or enter an ADB command such as `shell getprop ro.build.version.release` and click **ADB Run**.

By default, the SDK is installed to `%LOCALAPPDATA%\\Android\\Sdk`. Open the **Установка** tab to choose another drive or folder. DroidX13 saves the selected SDK path in `%LOCALAPPDATA%\\DroidX13\\settings.json` and reuses it on future launches. Java 17 is installed inside the selected SDK folder when no compatible Java runtime is available.

## Download the Windows app

1. Open the repository's [Actions page](https://github.com/westovsellx/DroidX13/actions).
2. Open the latest successful **Build DroidX13** run.
3. Download the `DroidX13-win-x64` artifact.
4. Extract the ZIP and run `DroidX13.exe`.

The application is self-contained with respect to .NET. The generated avatar icon and JSON profile presets are included beside the EXE. The ZIP contains the EXE plus the required icon and Profiles folder. Android SDK components are downloaded into the selected SDK folder, not embedded in the EXE.

## Build locally

```powershell
dotnet publish src/DroidX13.Launcher/DroidX13.Launcher.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true
```

## Notes and limitations

- GPU renderer changes take effect after restarting the emulator. Resolution and DPI are also written into the selected AVD's `config.ini` for subsequent launches.
- Manufacturer/model profiles update the AVD hardware metadata and pass emulator startup system properties. They do not install Samsung/MIUI/HyperOS/XOS firmware and do not provide OEM certification or Google Play integrity. Display and animation settings are applied to the selected running ADB device.
- The Gaming setup profile is a starting point, not a universal optimum: host GPU driver, hardware virtualization, game engine, host thermals and available RAM determine actual performance. It does not overclock hardware or guarantee a fixed FPS.
- The FPS target control is informational only. The Android Emulator does not provide a portable command-line FPS-cap switch; actual frame rate depends on host hardware, guest workload, rendering and display refresh rate.
- The Android display opens in the official Emulator window; it is not embedded inside the DroidX13 control panel.
- The default image is Google APIs (not Google Play). Google Play system images and proprietary Google services are not redistributed by this project.
- SDK downloads can take a while and require several gigabytes of free disk space.
- ADB commands are sent directly to the selected device. Use only commands you understand.

## Project layout

- `src/DroidX13.Launcher/` — Windows Forms launcher and setup wizard.
- `assets/DroidX13.ico` — DroidX13 application avatar/icon.
- `Profiles/` — display-resolution and device preset JSON configurations.
- `scripts/Install-Android13.ps1` — optional command-line Android 13 SDK installer.
- `.github/workflows/build.yml` — Windows x64 build and artifact packaging.
