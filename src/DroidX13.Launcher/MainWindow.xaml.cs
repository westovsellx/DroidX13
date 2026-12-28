using Microsoft.Win32;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace DroidX13.Launcher;

public partial class MainWindow : Window
{
    private string? _sdk;
    private Process? _emulator;
    private readonly List<string> _logs = new();
    private string Adb => Path.Combine(_sdk ?? "", "platform-tools", "adb.exe");
    private string EmulatorExe => Path.Combine(_sdk ?? "", "emulator", "emulator.exe");
    private string AvdManager => Path.Combine(_sdk ?? "", "cmdline-tools", "latest", "bin", "avdmanager.bat");

    public MainWindow()
    {
        InitializeComponent();
        Loaded += async (_, _) =>
        {
            ApplyRecommendedProfile();
            Log("DroidX13 adaptive runtime initialized. Host-aware settings are preselected.");
            await RefreshAsync();
        };
    }

    private static string? FindSdk()
    {
        var candidates = new[] { Environment.GetEnvironmentVariable("ANDROID_SDK_ROOT"), Environment.GetEnvironmentVariable("ANDROID_HOME"), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Android", "Sdk") };
        return candidates.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x) && File.Exists(Path.Combine(x, "platform-tools", "adb.exe")));
    }

    private void Log(string message)
    {
        _logs.Add($"[{DateTime.Now:HH:mm:ss}] {message}");
        while (_logs.Count > 120) _logs.RemoveAt(0);
        ConsoleText.Text = string.Join(Environment.NewLine, _logs);
    }

    private async Task<(int ExitCode, string Output)> RunAsync(string executable, IEnumerable<string> args, int timeoutMs = 120000)
    {
        if (!File.Exists(executable)) throw new FileNotFoundException("Android SDK tool not found. Install Android SDK Platform Tools and Emulator.", executable);
        var start = new ProcessStartInfo(executable) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        if (Path.GetExtension(executable).Equals(".bat", StringComparison.OrdinalIgnoreCase))
        {
            start.FileName = Environment.GetEnvironmentVariable("ComSpec") ?? "cmd.exe";
            start.ArgumentList.Add("/d");
            start.ArgumentList.Add("/c");
            start.ArgumentList.Add(executable);
        }
        foreach (var arg in args) start.ArgumentList.Add(arg);
        using var process = new Process { StartInfo = start };
        process.Start();
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(timeoutMs);
        try { await process.WaitForExitAsync(timeout.Token); }
        catch { try { process.Kill(true); } catch { } throw new TimeoutException($"{Path.GetFileName(executable)} did not respond in time."); }
        var output = (await stdout) + (await stderr);
        if (!string.IsNullOrWhiteSpace(output)) Log(output.Trim());
        if (process.ExitCode != 0) Log($"Command finished with exit code {process.ExitCode}.");
        return (process.ExitCode, output);
    }

    private async Task RefreshAsync()
    {
        try
        {
            _sdk = FindSdk();
            if (_sdk is null)
            {
                SdkStatus.Text = "SDK not found";
                SdkVersion.Text = "Not detected";
                StatusText.Text = "SDK required";
                StatusDot.Fill = new SolidColorBrush(Color.FromRgb(230, 173, 89));
                Log("Android SDK not found. Install Android Studio SDK tools or set ANDROID_SDK_ROOT.");
                AvdCount.Text = "0";
                return;
            }
            SdkStatus.Text = _sdk;
            SdkVersion.Text = "Ready";
            StatusText.Text = "SDK connected";
            StatusDot.Fill = new SolidColorBrush(Color.FromRgb(82, 214, 160));
            var result = await RunAsync(EmulatorExe, new[] { "-list-avds" });
            var devices = result.Output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).Where(x => x.Length > 0).ToArray();
            var selected = AvdPicker.SelectedItem as string;
            AvdPicker.ItemsSource = devices;
            if (selected is not null && devices.Contains(selected)) AvdPicker.SelectedItem = selected;
            else if (devices.Length > 0) AvdPicker.SelectedIndex = 0;
            AvdCount.Text = devices.Length.ToString();
            Log($"System ready. Found {devices.Length} virtual device(s).");
        }
        catch (Exception ex) { Log(ex.Message); StatusText.Text = "Needs attention"; }
    }

    private void ApplyRecommendedProfile()
    {
        var profile = EngineProfile.Detect();
        CpuPicker.SelectedIndex = Array.IndexOf(new[] { 2, 4, 6, 8 }, profile.CpuCores);
        MemoryPicker.SelectedIndex = Array.IndexOf(new[] { 2048, 3072, 4096, 6144, 8192 }, profile.MemoryMb);
        FpsPicker.SelectedIndex = Array.IndexOf(new[] { 30, 60, 90, 120 }, profile.Fps);
        ResolutionPicker.SelectedIndex = profile.Resolution == "720x1280" ? 0 : 1;
        Log($"Adaptive profile: {profile.HostMemoryGb} GB host RAM · {Environment.ProcessorCount} logical CPU threads · guest {profile.CpuCores} cores / {profile.MemoryMb} MB · {profile.Resolution} · {profile.Fps} FPS cap.");
    }\n\n    private int SelectedNumber(ComboBox picker, int[] values, int fallback) => picker.SelectedIndex >= 0 && picker.SelectedIndex < values.Length ? values[picker.SelectedIndex] : fallback;

    private async Task LaunchAsync()
    {
        if (_sdk is null) { await RefreshAsync(); if (_sdk is null) return; }
        if (AvdPicker.SelectedItem is not string avd) { MessageBox.Show("Create or select a virtual device first.", "DroidX13", MessageBoxButton.OK, MessageBoxImage.Information); return; }
        if (_emulator is { HasExited: false }) { Log("An emulator process is already running."); return; }
        var cpu = SelectedNumber(CpuPicker, new[] { 2, 4, 6, 8 }, 4);
        var ram = SelectedNumber(MemoryPicker, new[] { 2048, 3072, 4096, 6144, 8192 }, 4096);
        var fps = SelectedNumber(FpsPicker, new[] { 30, 60, 90, 120 }, 60);
        var resolution = (ResolutionPicker.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "1080x1920";
        var parts = resolution.Split('x');
        if (parts.Length != 2 || !int.TryParse(parts[0], out var width) || !int.TryParse(parts[1], out var height) || width is < 480 or > 4096 || height is < 800 or > 8192) throw new InvalidOperationException("Invalid display resolution.");
        var start = new ProcessStartInfo(EmulatorExe) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(EmulatorExe)! };
        foreach (var arg in new[] { "-avd", avd, "-no-boot-anim", "-gpu", "auto", "-cores", cpu.ToString(), "-memory", ram.ToString(), "-fps", fps.ToString(), "-skin", resolution }) start.ArgumentList.Add(arg);
        _emulator = Process.Start(start) ?? throw new InvalidOperationException("Could not start the emulator process.");
        StatusText.Text = "Launching device";
        StatusDot.Fill = new SolidColorBrush(Color.FromRgb(139, 124, 255));
        Log($"Launching {avd} · {cpu} CPU cores · {ram} MB RAM · requested {fps} FPS · {resolution}.");
        Log("FPS is a requested emulator cap; actual performance depends on your hardware and workload.");
    }

    private async Task StopAsync()
    {
        if (_sdk is null) return;
        try { await RunAsync(Adb, new[] { "emu", "kill" }, 15000); }
        catch (Exception ex) { Log(ex.Message); }
        if (_emulator is { HasExited: false }) { try { await _emulator.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(8)); } catch { try { _emulator.Kill(true); } catch { } } }
        StatusText.Text = "Emulator stopped";
        StatusDot.Fill = new SolidColorBrush(Color.FromRgb(230, 173, 89));
        Log("Stop request sent.");
    }

    private async Task CreateAsync()
    {
        if (_sdk is null) { await RefreshAsync(); if (_sdk is null) return; }
        var result = await RunAsync(AvdManager, new[] { "create", "avd", "-n", "DroidX13_API_33", "-k", "system-images;android-33;google_apis_playstore;x86_64", "-d", "pixel_6", "--force" });
        if (result.ExitCode == 0) await RefreshAsync();
        else MessageBox.Show("Could not create the Android 13 profile. Run scripts\\Install-Android13.ps1 to install the API 33 Google Play x86_64 image.", "DroidX13", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    private async Task InstallAsync()
    {
        if (_sdk is null) { await RefreshAsync(); if (_sdk is null) return; }
        var dialog = new OpenFileDialog { Filter = "Android package (*.apk)|*.apk", Title = "Choose APK to install" };
        if (dialog.ShowDialog(this) != true) return;
        var result = await RunAsync(Adb, new[] { "install", "-r", dialog.FileName }, 300000);
        if (result.ExitCode == 0) Log("APK installation completed.");
    }

    private async Task SafeAction(Func<Task> action)
    {
        try { await action(); }
        catch (Exception ex) { Log(ex.Message); MessageBox.Show(ex.Message, "DroidX13", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e) => await SafeAction(RefreshAsync);
    private async void Launch_Click(object sender, RoutedEventArgs e) => await SafeAction(LaunchAsync);
    private async void Stop_Click(object sender, RoutedEventArgs e) => await SafeAction(StopAsync);
    private async void CreateAvd_Click(object sender, RoutedEventArgs e) => await SafeAction(CreateAsync);
    private async void InstallApk_Click(object sender, RoutedEventArgs e) => await SafeAction(InstallAsync);
    private void OpenSdk_Click(object sender, RoutedEventArgs e) { if (_sdk is not null) Process.Start(new ProcessStartInfo("explorer.exe", _sdk) { UseShellExecute = true }); }
    private async void Dashboard_Click(object sender, RoutedEventArgs e) { PageEyebrow.Text = "YOUR ANDROID SPACE"; PageTitle.Text = "Good to see you."; await SafeAction(RefreshAsync); }
    private void Library_Click(object sender, RoutedEventArgs e) { PageEyebrow.Text = "YOUR COLLECTION"; PageTitle.Text = "Game library"; Log("Install APK to add Android games and apps to your active virtual device."); }
    private void Performance_Click(object sender, RoutedEventArgs e) { PageEyebrow.Text = "TUNE YOUR SESSION"; PageTitle.Text = "Performance"; Log("Choose CPU, memory, display size and requested frame cap in Quick launch."); }
    private void Settings_Click(object sender, RoutedEventArgs e) { PageEyebrow.Text = "PREFERENCES"; PageTitle.Text = "Settings"; Log("SDK path: " + (_sdk ?? "Not detected") + ". Set ANDROID_SDK_ROOT to change SDK location."); }
}
