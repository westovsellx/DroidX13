using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace DroidX13.Launcher;

internal static class Program
{
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
    }
}

internal sealed class MainForm : Form
{
    readonly ComboBox avds = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 220 };
    readonly ComboBox devices = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 180 };
    readonly NumericUpDown cores = new() { Minimum = 1, Maximum = 16, Value = 4, Width = 60 };
    readonly NumericUpDown memory = new() { Minimum = 1024, Maximum = 32768, Increment = 512, Value = 4096, Width = 80 };
    readonly NumericUpDown fps = new() { Minimum = 15, Maximum = 999, Value = 60, Width = 65 };
    readonly TextBox resolution = new() { Text = "1080x1920", Width = 95 };
    readonly TextBox command = new() { Text = "shell getprop ro.build.version.release", Width = 235 };
    readonly TextBox output = new()
    {
        Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill,
        BackColor = Color.FromArgb(18, 22, 30), ForeColor = Color.Gainsboro, Font = new Font("Consolas", 9)
    };

    string? sdk;
    Process? emulator;
    string Adb => Path.Combine(sdk ?? "", "platform-tools", "adb.exe");
    string Emu => Path.Combine(sdk ?? "", "emulator", "emulator.exe");
    string AvdManager => Path.Combine(sdk ?? "", "cmdline-tools", "latest", "bin", "avdmanager.bat");

    public MainForm()
    {
        Text = "DroidX13 — Android Emulator Manager";
        Size = new Size(1100, 720);
        MinimumSize = new Size(820, 560);
        BackColor = Color.FromArgb(28, 33, 43);
        ForeColor = Color.White;
        Font = new Font("Segoe UI", 9);

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 3, Padding = new Padding(12) };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 155));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(root);

        root.Controls.Add(new Label
        {
            Text = "DroidX13  |  Android 13 Emulator Control",
            Dock = DockStyle.Fill, ForeColor = Color.DeepSkyBlue,
            Font = new Font("Segoe UI", 16, FontStyle.Bold), TextAlign = ContentAlignment.MiddleLeft
        }, 0, 0);

        var bar = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, AutoScroll = true,
            BackColor = Color.FromArgb(38, 45, 58), Padding = new Padding(5)
        };
        root.Controls.Add(bar, 0, 1);

        LabelTo(bar, "SDK");
        var sdkText = new Label { AutoSize = true, Text = "Detecting…", Margin = new Padding(2, 8, 8, 0) };
        bar.Controls.Add(sdkText);
        ButtonTo(bar, "Install / Repair Android 13", SetupAndroid);
        ButtonTo(bar, "Refresh AVDs", RefreshAvds);
        LabelTo(bar, "AVD");
        bar.Controls.Add(avds);
        ButtonTo(bar, "Create API 33", CreateAvd);
        ButtonTo(bar, "Delete AVD", DeleteAvd);

        LabelTo(bar, "Device");
        bar.Controls.Add(devices);
        ButtonTo(bar, "Refresh devices", RefreshDevices);

        LabelTo(bar, "CPU");
        bar.Controls.Add(cores);
        LabelTo(bar, "RAM MB");
        bar.Controls.Add(memory);
        LabelTo(bar, "FPS target*");
        bar.Controls.Add(fps);
        LabelTo(bar, "Resolution");
        bar.Controls.Add(resolution);

        ButtonTo(bar, "Start", StartEmulator);
        ButtonTo(bar, "Stop selected", StopEmulator);
        ButtonTo(bar, "Install APK", InstallApk);
        ButtonTo(bar, "ADB Run", RunAdb);
        bar.Controls.Add(command);

        root.Controls.Add(output, 0, 2);
        sdk = FindSdk() ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Android", "Sdk");
        sdkText.Text = sdk;
        Log($"Android SDK directory: {sdk}");
        Log("Use Install / Repair Android 13 to install or repair ADB, Emulator, API 33 and the Google APIs x86_64 image.");
        Log("* FPS target is informational: the Android Emulator does not expose a portable FPS-cap command-line switch.");
        Shown += async (_, _) => { await RefreshAvds(); await RefreshDevices(); };
    }

    static void LabelTo(Control parent, string text) =>
        parent.Controls.Add(new Label { Text = text, AutoSize = true, Margin = new Padding(7, 9, 2, 0), ForeColor = Color.LightSteelBlue });

    void ButtonTo(Control parent, string text, Func<Task> action)
    {
        var button = new Button
        {
            Text = text, AutoSize = true, Height = 29,
            BackColor = Color.FromArgb(0, 105, 150), ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat, Margin = new Padding(3)
        };
        button.Click += async (_, _) =>
        {
            button.Enabled = false;
            try { await action(); }
            catch (Exception ex) { MessageBox.Show(ex.Message, "DroidX13", MessageBoxButtons.OK, MessageBoxIcon.Error); Log($"ERROR: {ex.Message}"); }
            finally { button.Enabled = true; }
        };
        parent.Controls.Add(button);
    }

    static string? FindSdk()
    {
        var candidates = new[]
        {
            Environment.GetEnvironmentVariable("ANDROID_SDK_ROOT"),
            Environment.GetEnvironmentVariable("ANDROID_HOME"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Android", "Sdk")
        };
        return candidates.FirstOrDefault(path =>
            !string.IsNullOrWhiteSpace(path) && Directory.Exists(path));
    }

    void Log(string message)
    {
        if (InvokeRequired) { BeginInvoke(() => Log(message)); return; }
        output.AppendText($"[{DateTime.Now:HH:mm:ss}] {message}{Environment.NewLine}");
    }

    static IEnumerable<string> ParseArguments(string commandLine)
    {
        foreach (Match match in Regex.Matches(commandLine, @"""(?:\\.|[^""\\])*""|\\S+"))
        {
            var value = match.Value;
            if (value.Length >= 2 && value[0] == '"' && value[^1] == '"')
                value = value[1..^1].Replace("\\\"", "\"").Replace("\\\\", "\\");
            yield return value;
        }
    }

    async Task<(int ExitCode, string Output)> Exec(string executable, string arguments, int timeoutMs = 120000)
    {
        if (!File.Exists(executable)) throw new FileNotFoundException("Required Android SDK tool not found.", executable);

        var isBatch = executable.EndsWith(".bat", StringComparison.OrdinalIgnoreCase) ||
                      executable.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase);
        var start = isBatch
            ? new ProcessStartInfo(Environment.GetEnvironmentVariable("ComSpec") ?? "cmd.exe")
            : new ProcessStartInfo(executable);
        start.UseShellExecute = false;
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;
        start.CreateNoWindow = true;

        if (isBatch)
        {
            start.ArgumentList.Add("/d");
            start.ArgumentList.Add("/c");
            start.ArgumentList.Add($"call \"{executable}\" {arguments}");
        }
        else
        {
            foreach (var argument in ParseArguments(arguments)) start.ArgumentList.Add(argument);
        }

        using var process = new Process { StartInfo = start };
        process.Start();
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(timeoutMs);
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException)
        {
            try { process.Kill(true); } catch { }
            throw new TimeoutException($"{Path.GetFileName(executable)} timed out after {timeoutMs / 1000} seconds.");
        }

        var text = (await stdout) + (await stderr);
        if (!string.IsNullOrWhiteSpace(text)) Log(text.Trim());
        if (process.ExitCode != 0) Log($"Process exited with code {process.ExitCode}.");
        return (process.ExitCode, text);
    }

    string? SelectedSerial => devices.SelectedItem?.ToString()?.Split(' ', 2)[0];

    string SdkManager
    {
        get
        {
            if (sdk is null) throw new InvalidOperationException("SDK directory is not configured.");
            var latest = Path.Combine(sdk, "cmdline-tools", "latest", "bin", "sdkmanager.bat");
            if (File.Exists(latest)) return latest;
            var toolsRoot = Path.Combine(sdk, "cmdline-tools");
            if (Directory.Exists(toolsRoot))
            {
                var found = Directory.GetDirectories(toolsRoot)
                    .OrderByDescending(Path.GetFileName)
                    .Select(path => Path.Combine(path, "bin", "sdkmanager.bat"))
                    .FirstOrDefault(File.Exists);
                if (found is not null) return found;
            }
            throw new FileNotFoundException(
                "Android SDK Command-line Tools are missing. Install Android Studio or the official command-line tools, then run this setup again.",
                latest);
        }
    }

    async Task EnsureJavaRuntime()
    {
        var candidates = new List<string>();
        var javaHome = Environment.GetEnvironmentVariable("JAVA_HOME");
        if (!string.IsNullOrWhiteSpace(javaHome)) candidates.Add(Path.Combine(javaHome, "bin", "java.exe"));
        candidates.AddRange(new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Android", "Android Studio", "jbr", "bin", "java.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Android Studio", "jbr", "bin", "java.exe")
        });
        candidates.AddRange((Environment.GetEnvironmentVariable("PATH") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(path => Path.Combine(path.Trim('"'), "java.exe")));
        var javaExe = candidates.FirstOrDefault(File.Exists);

        var runtimeRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DroidX13", "Java17");
        if (javaExe is null && Directory.Exists(runtimeRoot))
            javaExe = Directory.GetFiles(runtimeRoot, "java.exe", SearchOption.AllDirectories).FirstOrDefault();

        if (javaExe is null)
        {
            Log("Java runtime not found. Downloading Eclipse Temurin 17 JRE...");
            Directory.CreateDirectory(runtimeRoot);
            var zipPath = Path.Combine(Path.GetTempPath(), "droidx13-temurin17.zip");
            const string javaUrl = "https://api.adoptium.net/v3/binary/latest/17/ga/windows/x64/jre/hotspot/normal/eclipse";
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
                using var response = await http.GetAsync(javaUrl, HttpCompletionOption.ResponseHeadersRead);
                response.EnsureSuccessStatusCode();
                await using (var file = File.Create(zipPath))
                    await response.Content.CopyToAsync(file);
                ZipFile.ExtractToDirectory(zipPath, runtimeRoot, true);
            }
            finally { try { if (File.Exists(zipPath)) File.Delete(zipPath); } catch { } }
            javaExe = Directory.GetFiles(runtimeRoot, "java.exe", SearchOption.AllDirectories).FirstOrDefault();
        }

        if (javaExe is null)
            throw new FileNotFoundException("Could not install or locate Java 17, which Android SDK Manager requires.");
        var javaBin = Path.GetDirectoryName(javaExe)!;
        var resolvedHome = Directory.GetParent(javaBin)!.FullName;
        Environment.SetEnvironmentVariable("JAVA_HOME", resolvedHome);
        Environment.SetEnvironmentVariable("PATH", javaBin + Path.PathSeparator + (Environment.GetEnvironmentVariable("PATH") ?? ""));
        Log($"Java runtime ready: {javaExe}");
    }

    async Task EnsureCommandLineTools()
    {
        var toolsRoot = Path.Combine(sdk!, "cmdline-tools");
        if (Directory.Exists(toolsRoot) &&
            Directory.GetDirectories(toolsRoot).Any(path => File.Exists(Path.Combine(path, "bin", "sdkmanager.bat"))))
            return;

        var latest = Path.Combine(toolsRoot, "latest");
        Log("Android SDK Command-line Tools not found. Downloading official Google tools...");
        Directory.CreateDirectory(sdk!);
        var zipPath = Path.Combine(Path.GetTempPath(), "droidx13-commandlinetools.zip");
        var extractPath = Path.Combine(Path.GetTempPath(), "droidx13-commandlinetools-" + Guid.NewGuid().ToString("N"));
        const string downloadUrl = "https://dl.google.com/android/repository/commandlinetools-win-15859902_latest.zip";
        const string expectedSha256 = "90ae805d20434428bffcb699c290860f19bb5f66a67e6b330067e3de801fb04a";
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
            using var response = await http.GetAsync(downloadUrl, HttpCompletionOption.ResponseHeadersRead);
            response.EnsureSuccessStatusCode();
            await using (var file = File.Create(zipPath))
                await response.Content.CopyToAsync(file);
            await using (var verifyStream = File.OpenRead(zipPath))
            {
                var actualSha256 = Convert.ToHexString(await SHA256.HashDataAsync(verifyStream)).ToLowerInvariant();
                if (!actualSha256.Equals(expectedSha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Android command-line tools archive failed SHA-256 verification.");
            }
            Directory.CreateDirectory(extractPath);
            ZipFile.ExtractToDirectory(zipPath, extractPath, true);
            var extracted = Path.Combine(extractPath, "cmdline-tools");
            if (!File.Exists(Path.Combine(extracted, "bin", "sdkmanager.bat")))
                throw new InvalidDataException("Google command-line tools archive has an unexpected layout.");
            Directory.CreateDirectory(Path.GetDirectoryName(latest)!);
            if (Directory.Exists(latest)) Directory.Delete(latest, true);
            Directory.Move(extracted, latest);
            Log("Official Android SDK Command-line Tools installed.");
        }
        finally
        {
            try { if (File.Exists(zipPath)) File.Delete(zipPath); } catch { }
            try { if (Directory.Exists(extractPath)) Directory.Delete(extractPath, true); } catch { }
        }
    }

    async Task<(int ExitCode, string Output)> RunSdkManager(params string[] arguments)
    {
        var manager = SdkManager;
        var comspec = Environment.GetEnvironmentVariable("ComSpec") ?? "cmd.exe";
        var start = new ProcessStartInfo(comspec)
        {
            UseShellExecute = false, RedirectStandardOutput = true,
            RedirectStandardError = true, RedirectStandardInput = true, CreateNoWindow = true
        };
        start.ArgumentList.Add("/d");
        start.ArgumentList.Add("/c");
        var commandLine = $"call \"{manager}\" --sdk_root=\"{sdk}\" " +
                          string.Join(" ", arguments.Select(a => $"\"{a.Replace("\"", "\\\"")}\""));
        start.ArgumentList.Add(commandLine);
        using var process = new Process { StartInfo = start };
        process.Start();
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        await process.StandardInput.WriteAsync(string.Concat(Enumerable.Repeat("y" + Environment.NewLine, 100)));
        process.StandardInput.Close();
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(45));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException)
        {
            try { process.Kill(true); } catch { }
            throw new TimeoutException("Android SDK installation exceeded 45 minutes.");
        }
        var text = (await stdout) + (await stderr);
        if (!string.IsNullOrWhiteSpace(text)) Log(text.Trim());
        if (process.ExitCode != 0) Log($"sdkmanager exited with code {process.ExitCode}.");
        return (process.ExitCode, text);
    }

    async Task SetupAndroid()
    {
        sdk ??= Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Android", "Sdk");
        Directory.CreateDirectory(sdk);
        Environment.SetEnvironmentVariable("ANDROID_SDK_ROOT", sdk);
        Environment.SetEnvironmentVariable("ANDROID_HOME", sdk);
        Environment.SetEnvironmentVariable("ANDROID_SDK_ROOT", sdk, EnvironmentVariableTarget.User);
        Log("Starting Android 13 environment setup. Several gigabytes may be downloaded.");
        await EnsureJavaRuntime();
        await EnsureCommandLineTools();
        Log("Accepting Android SDK licenses...");
        var licenses = await RunSdkManager("--licenses");
        if (licenses.ExitCode != 0)
            throw new InvalidOperationException("Could not accept SDK licenses. Review the log and retry.");
        Log("Installing Platform-Tools (ADB), Android Emulator, API 33 and Google APIs x86_64 image...");
        var install = await RunSdkManager("--install", "platform-tools", "emulator", "platforms;android-33", "system-images;android-33;google_apis;x86_64");
        if (install.ExitCode != 0)
            throw new InvalidOperationException("Android components installation failed. Review the log, check internet access and available disk space, then retry.");
        var missing = new[] { Adb, Emu }.Where(path => !File.Exists(path)).ToArray();
        if (missing.Length > 0)
            throw new InvalidOperationException("SDK installation completed but required files are missing: " + string.Join(", ", missing));
        Log("Android SDK components installed successfully.");
        var existingAvds = await Exec(Emu, "-list-avds");
        var alreadyExists = existingAvds.Output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
            .Any(line => line.Trim().Equals("DroidX13_API_33", StringComparison.OrdinalIgnoreCase));
        if (alreadyExists)
            Log("AVD DroidX13_API_33 already exists; keeping its data.");
        else
        {
            var avdResult = await Exec(AvdManager, "create avd -n DroidX13_API_33 -k \"system-images;android-33;google_apis;x86_64\" -d pixel_6");
            if (avdResult.ExitCode != 0)
                throw new InvalidOperationException("SDK is ready, but AVD creation failed. Use Create API 33 after checking the log.");
        }
        await RefreshAvds();
        await RefreshDevices();
        Log("Setup complete. Select DroidX13_API_33 and click Start.");
    }

    async Task RefreshAvds()
    {
        sdk ??= FindSdk();
        if (sdk is null || !File.Exists(Emu)) { Log("Android Emulator is not installed yet. Click Install / Repair Android 13."); return; }
        var previous = avds.SelectedItem?.ToString();
        var result = await Exec(Emu, "-list-avds");
        avds.Items.Clear();
        foreach (var line in result.Output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            if (!line.StartsWith("INFO", StringComparison.OrdinalIgnoreCase) && !line.StartsWith("WARNING", StringComparison.OrdinalIgnoreCase))
                avds.Items.Add(line.Trim());
        if (previous is not null && avds.Items.Contains(previous)) avds.SelectedItem = previous;
        if (avds.SelectedIndex < 0 && avds.Items.Count > 0) avds.SelectedIndex = 0;
        Log($"AVDs found: {avds.Items.Count}.");
    }

    async Task RefreshDevices()
    {
        if (sdk is null || !File.Exists(Adb)) { Log("ADB is not installed yet. Click Install / Repair Android 13."); return; }
        var result = await Exec(Adb, "devices");
        var previous = SelectedSerial;
        devices.Items.Clear();
        foreach (var line in result.Output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Skip(1))
        {
            var trimmed = line.Trim();
            if (trimmed.Length == 0 || trimmed.StartsWith("*")) continue;
            devices.Items.Add(trimmed);
        }
        for (var i = 0; i < devices.Items.Count; i++)
            if (previous is not null && devices.Items[i]!.ToString()!.StartsWith(previous, StringComparison.Ordinal))
                devices.SelectedIndex = i;
        if (devices.SelectedIndex < 0 && devices.Items.Count > 0) devices.SelectedIndex = 0;
        Log($"ADB devices found: {devices.Items.Count}.");
    }

    async Task CreateAvd()
    {
        if (sdk is null) throw new InvalidOperationException("SDK not detected.");
        var result = await Exec(AvdManager, "create avd -n DroidX13_API_33 -k \"system-images;android-33;google_apis;x86_64\" -d pixel_6 --force");
        if (result.ExitCode != 0) throw new InvalidOperationException("AVD creation failed. Check that the Android 13 Google APIs x86_64 system image is installed.");
        await RefreshAvds();
    }

    async Task DeleteAvd()
    {
        if (avds.SelectedItem is not string name) return;
        if (MessageBox.Show($"Delete AVD '{name}' and its local data?", "Confirm deletion", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
        var result = await Exec(AvdManager, $"delete avd -n \"{name}\"");
        if (result.ExitCode != 0) throw new InvalidOperationException("AVD deletion failed.");
        await RefreshAvds();
    }

    async Task StartEmulator()
    {
        if (sdk is null || avds.SelectedItem is not string name) throw new InvalidOperationException("Select an AVD first.");
        if (!Regex.IsMatch(resolution.Text, @"^\d{3,5}x\d{3,5}$")) throw new InvalidOperationException("Resolution must look like 1080x1920.");
        if (emulator is { HasExited: false }) { Log("The emulator process launched by this app is already running."); return; }

        var start = new ProcessStartInfo(Emu)
        {
            UseShellExecute = false, CreateNoWindow = true,
            WorkingDirectory = Path.GetDirectoryName(Emu)!
        };
        foreach (var arg in new[] { "-avd", name, "-no-boot-anim", "-gpu", "auto", "-cores", ((int)cores.Value).ToString(), "-memory", ((int)memory.Value).ToString(), "-skin", resolution.Text })
            start.ArgumentList.Add(arg);

        emulator = Process.Start(start) ?? throw new InvalidOperationException("Windows could not start the Android Emulator.");
        Log($"Launching '{name}' (CPU {cores.Value}, RAM {memory.Value} MB, {resolution.Text}).");
        Log("The FPS target field is informational; actual frame rate depends on emulator, host GPU and display.");
        await Task.Delay(1500);
        await RefreshDevices();
    }

    async Task StopEmulator()
    {
        if (sdk is null) return;
        var serial = SelectedSerial;
        if (string.IsNullOrWhiteSpace(serial)) throw new InvalidOperationException("No ADB device selected. Refresh devices after the emulator boots.");
        var result = await Exec(Adb, $"-s \"{serial}\" emu kill", 20000);
        if (result.ExitCode != 0) throw new InvalidOperationException("Could not stop the selected emulator. It may still be booting.");
        if (emulator is { HasExited: false })
        {
            try { await emulator.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(8)); }
            catch { try { emulator.Kill(true); } catch { } }
        }
        await RefreshDevices();
    }

    async Task InstallApk()
    {
        if (sdk is null) throw new InvalidOperationException("SDK not detected.");
        if (string.IsNullOrWhiteSpace(SelectedSerial)) throw new InvalidOperationException("Start an emulator and select its device first.");
        using var dialog = new OpenFileDialog { Filter = "Android packages (*.apk)|*.apk", Title = "Select APK to install" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        var result = await Exec(Adb, $"-s \"{SelectedSerial}\" install -r \"{dialog.FileName}\"", 300000);
        if (result.ExitCode != 0) throw new InvalidOperationException("APK installation failed. Check the log for ADB details.");
    }

    async Task RunAdb()
    {
        if (sdk is null) throw new InvalidOperationException("SDK not detected.");
        var input = command.Text.Trim();
        if (input.Length == 0) return;
        var args = ParseArguments(input).ToList();
        if (args.Count == 0) return;
        if (args[0].Equals("devices", StringComparison.OrdinalIgnoreCase))
        {
            await RefreshDevices();
            return;
        }
        var serial = SelectedSerial;
        if (string.IsNullOrWhiteSpace(serial)) throw new InvalidOperationException("Select a connected device, or run 'devices' to list devices.");
        args.InsertRange(0, new[] { "-s", serial });
        var start = new ProcessStartInfo(Adb) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        foreach (var arg in args) start.ArgumentList.Add(arg);
        using var process = new Process { StartInfo = start };
        process.Start();
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        var result = (await stdout) + (await stderr);
        Log(string.IsNullOrWhiteSpace(result) ? $"ADB exit code: {process.ExitCode}" : result.Trim());
        if (process.ExitCode != 0) throw new InvalidOperationException($"ADB command failed with exit code {process.ExitCode}.");
    }
}
