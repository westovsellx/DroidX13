using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Text.Json;
using System.Runtime.InteropServices;

namespace DroidX13.Launcher;

internal sealed record DisplayPreset(string Name, int Width, int Height, int Density);
internal sealed record DevicePreset(string Name, string Manufacturer, string Brand, string Model, string Device);

internal static class Program
{
    private static readonly object LogLock = new();

    [STAThread]
    static void Main()
    {
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => ReportFatal("Windows Forms UI thread", e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            var exception = e.ExceptionObject as Exception
                ?? new Exception(e.ExceptionObject?.ToString() ?? "Unknown fatal error");
            ReportFatal("AppDomain", exception, showDialog: !e.IsTerminating);
        };
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            WriteStartupLog("Unobserved task exception", e.Exception);
            e.SetObserved();
        };

        try
        {
            WriteStartupLog("Starting DroidX13");
            ApplicationConfiguration.Initialize();
            WriteStartupLog("WinForms initialized; creating main window");
            Application.Run(new MainForm());
            WriteStartupLog("DroidX13 exited normally");
        }
        catch (Exception ex)
        {
            ReportFatal("Application startup", ex);
        }
    }

    private static string LogPath
    {
        get
        {
            try
            {
                var folder = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "DroidX13", "Logs");
                Directory.CreateDirectory(folder);
                return Path.Combine(folder, "startup.log");
            }
            catch
            {
                return Path.Combine(Path.GetTempPath(), "DroidX13-startup.log");
            }
        }
    }

    private static void WriteStartupLog(string message, Exception? exception = null)
    {
        try
        {
            lock (LogLock)
            {
                File.AppendAllText(LogPath,
                    $"[{DateTimeOffset.Now:O}] {message}{Environment.NewLine}" +
                    (exception is null ? "" : exception.ToString() + Environment.NewLine + Environment.NewLine));
            }
        }
        catch { }
    }

    private static void ReportFatal(string source, Exception exception, bool showDialog = true)
    {
        WriteStartupLog($"FATAL: {source}", exception);
        if (!showDialog) return;

        try
        {
            MessageBox.Show(
                $"DroidX13 не удалось запустить или произошла критическая ошибка.\n\n" +
                $"{exception.GetType().Name}: {exception.Message}\n\n" +
                $"Диагностический журнал:\n{LogPath}",
                "DroidX13 — ошибка запуска",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
        catch { }
    }
}

internal sealed class MainForm : Form
{
    readonly ComboBox avds = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 220 };
    readonly ComboBox resolutionProfile = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 230 };
    readonly ComboBox deviceProfile = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 230 };
    readonly Label sdkPathLabel = new() { AutoSize = true, ForeColor = Color.White, MaximumSize = new Size(700, 0) };
    readonly Label setupStatus = new() { AutoSize = true, ForeColor = Color.LightGreen, Text = "Готов к установке" };
    readonly ProgressBar setupProgress = new() { Width = 520, Height = 18, Visible = false };
    readonly SemaphoreSlim operationGate = new(1, 1);
    List<DisplayPreset> displayPresets = new();
    List<DevicePreset> devicePresets = new();
    readonly ComboBox devices = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 180 };
    readonly NumericUpDown cores = new() { Minimum = 1, Maximum = 16, Value = 4, Width = 60 };
    readonly NumericUpDown memory = new() { Minimum = 1024, Maximum = 32768, Increment = 512, Value = 4096, Width = 80 };
    readonly NumericUpDown fps = new() { Minimum = 15, Maximum = 999, Value = 60, Width = 65 };
    readonly TextBox resolution = new() { Text = "1080x1920", Width = 95 };
    readonly TextBox displayResolution = new() { Text = "1080x1920", Width = 110 };
    readonly NumericUpDown displayDensity = new() { Minimum = 100, Maximum = 1000, Increment = 10, Value = 420, Width = 85 };
    readonly ComboBox orientation = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 150 };
    readonly ComboBox gpuMode = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 190 };
    readonly ComboBox windowAnimation = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 110 };
    readonly ComboBox transitionAnimation = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 110 };
    readonly ComboBox animatorDuration = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 110 };
    readonly TextBox command = new() { Text = "shell getprop ro.build.version.release", Width = 235 };
    readonly TextBox output = new()
    {
        Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill,
        BackColor = Color.FromArgb(15, 15, 21), ForeColor = Color.FromArgb(205, 199, 210), Font = new Font("Consolas", 9)
    };

    string? sdk;
    Process? emulator;
    string Adb => Path.Combine(sdk ?? "", "platform-tools", "adb.exe");
    string Emu => Path.Combine(sdk ?? "", "emulator", "emulator.exe");
    string AvdManager => Path.Combine(sdk ?? "", "cmdline-tools", "latest", "bin", "avdmanager.bat");

    public MainForm()
    {
        Text = "DroidX13 — Android Emulator Studio";
        Size = new Size(1536, 900);
        MinimumSize = new Size(1180, 720);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(13, 13, 18);
        ForeColor = Color.White;
        Font = new Font("Segoe UI", 9);
        DoubleBuffered = true;
        var appIconPath = Path.Combine(AppContext.BaseDirectory, "DroidX13.ico");
        if (File.Exists(appIconPath))
        {
            try { Icon = new Icon(appIconPath); }
            catch (Exception ex) { Log($"Could not load app icon: {ex.Message}"); }
        }
        LoadConfigurationData();

        orientation.Items.AddRange(new object[] { "Авто", "Портрет", "Альбомная" });
        SelectFirstIfAvailable(orientation);
        gpuMode.Items.AddRange(new object[] { "auto", "host", "swiftshader_indirect" });
        SelectFirstIfAvailable(gpuMode);
        var animationChoices = new object[] { "0", "0.5", "1", "1.5", "2" };
        windowAnimation.Items.AddRange(animationChoices);
        transitionAnimation.Items.AddRange(animationChoices);
        animatorDuration.Items.AddRange(animationChoices);
        windowAnimation.SelectedItem = "1";
        transitionAnimation.SelectedItem = "1";
        animatorDuration.SelectedItem = "1";

        // Modern Xeno-style desktop shell: dedicated pages, card-based layouts and compact navigation.
        AutoScaleMode = AutoScaleMode.Dpi;
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 1, BackColor = Color.FromArgb(13, 13, 18), Margin = Padding.Empty, Padding = Padding.Empty };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 64));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(root);

        var header = new Panel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(17, 17, 23), Padding = new Padding(18, 7, 22, 7) };
        var logo = new PictureBox { Size = new Size(38, 38), Location = new Point(18, 12), SizeMode = PictureBoxSizeMode.Zoom };
        if (Icon is not null) logo.Image = Icon.ToBitmap();
        header.Controls.Add(logo);
        header.Controls.Add(new Label { Text = "DroidX13", Location = new Point(68, 7), AutoSize = true, ForeColor = Color.FromArgb(244, 151, 185), Font = new Font("Segoe UI", 18, FontStyle.Bold) });
        header.Controls.Add(new Label { Text = "ANDROID EMULATOR STUDIO", Location = new Point(70, 37), AutoSize = true, ForeColor = Color.FromArgb(151, 145, 158), Font = new Font("Segoe UI", 7.5f, FontStyle.Bold) });
        var headerStatus = new Label { Text = "●  ГОТОВ К РАБОТЕ", AutoSize = true, Anchor = AnchorStyles.Top | AnchorStyles.Right, ForeColor = Color.FromArgb(122, 214, 177), Font = new Font("Segoe UI", 9, FontStyle.Bold), Location = new Point(Math.Max(300, ClientSize.Width - 210), 23) };
        header.Controls.Add(headerStatus);
        header.Resize += (_, _) => headerStatus.Location = new Point(Math.Max(300, header.ClientSize.Width - headerStatus.Width - 24), 23);
        root.Controls.Add(header, 0, 0);

        var workspace = new Panel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(13, 13, 18) };
        root.Controls.Add(workspace, 0, 1);
        var sidebar = new FlowLayoutPanel { Dock = DockStyle.Left, Width = 82, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Padding = new Padding(12, 14, 10, 12), BackColor = Color.FromArgb(17, 17, 23) };
        workspace.Controls.Add(sidebar);

        var tabs = new TabControl { Dock = DockStyle.Fill, Appearance = TabAppearance.FlatButtons, SizeMode = TabSizeMode.Fixed, ItemSize = new Size(1, 1), Padding = new Point(0, 0) };
        var homePage = new TabPage("Библиотека") { BackColor = Color.FromArgb(13, 13, 18), Padding = new Padding(0) };
        var performancePage = new TabPage("Производительность") { BackColor = Color.FromArgb(13, 13, 18), Padding = new Padding(0) };
        var graphicsPage = new TabPage("Графика") { BackColor = Color.FromArgb(13, 13, 18), Padding = new Padding(0) };
        var devicePage = new TabPage("Устройство") { BackColor = Color.FromArgb(13, 13, 18), Padding = new Padding(0) };
        var profilesPage = new TabPage("Профили") { BackColor = Color.FromArgb(13, 13, 18), Padding = new Padding(0) };
        var toolsPage = new TabPage("Управление") { BackColor = Color.FromArgb(13, 13, 18), Padding = new Padding(0) };
        var installPage = new TabPage("Установка") { BackColor = Color.FromArgb(13, 13, 18), Padding = new Padding(0) };
        tabs.TabPages.AddRange(new[] { homePage, performancePage, graphicsPage, devicePage, profilesPage, toolsPage, installPage });
        workspace.Controls.Add(tabs);
        tabs.BringToFront();
        sidebar.BringToFront();

        FlowLayoutPanel MakePage(Control page, string title, string subtitle)
        {
            var content = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(28, 24, 28, 30), BackColor = Color.FromArgb(13, 13, 18) };
            page.Controls.Add(content);
            content.Controls.Add(new Label { Text = title, AutoSize = true, ForeColor = Color.FromArgb(244, 240, 246), Font = new Font("Segoe UI", 22, FontStyle.Bold), Margin = new Padding(0, 0, 0, 4) });
            content.Controls.Add(new Label { Text = subtitle, AutoSize = true, ForeColor = Color.FromArgb(145, 139, 153), Font = new Font("Segoe UI", 9), Margin = new Padding(2, 0, 0, 18) });
            return content;
        }
        Panel MakeCard(string title, int width, params Control[] items)
        {
            var card = new Panel { Width = width, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = Color.FromArgb(25, 24, 32), Padding = new Padding(18), Margin = new Padding(0, 0, 18, 18), MinimumSize = new Size(width, 90) };
            var heading = new Label { Text = title, AutoSize = true, ForeColor = Color.FromArgb(244, 151, 185), Font = new Font("Segoe UI", 11, FontStyle.Bold), Dock = DockStyle.Top, Margin = new Padding(0, 0, 0, 12) };
            card.Controls.Add(heading);
            var body = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, FlowDirection = FlowDirection.LeftToRight, BackColor = Color.Transparent, Margin = new Padding(0, 10, 0, 0) };
            foreach (var item in items) { item.Margin = new Padding(0, 7, 12, 7); body.Controls.Add(item); }
            card.Controls.Add(body);
            card.Height = heading.Height + body.PreferredSize.Height + 54;
            return card;
        }
        Button ActionButton(string caption, Func<Task> action, bool primary = false)
        {
            var button = new Button { Text = caption, AutoSize = true, MinimumSize = new Size(132, 40), Height = 40, FlatStyle = FlatStyle.Flat, BackColor = primary ? Color.FromArgb(236, 151, 185) : Color.FromArgb(42, 40, 51), ForeColor = primary ? Color.FromArgb(35, 22, 30) : Color.FromArgb(232, 225, 236), Font = new Font("Segoe UI", 9, FontStyle.Bold), Cursor = Cursors.Hand, Padding = new Padding(12, 4, 12, 4) };
            button.FlatAppearance.BorderSize = 0;
            button.FlatAppearance.MouseOverBackColor = primary ? Color.FromArgb(247, 169, 199) : Color.FromArgb(61, 48, 62);
            button.Click += async (_, _) => await action();
            return button;
        }
        Label FieldLabel(string caption) => new Label { Text = caption, AutoSize = true, ForeColor = Color.FromArgb(183, 176, 190), Font = new Font("Segoe UI", 9), Margin = new Padding(0, 10, 10, 0) };

        var home = MakePage(homePage, "Библиотека", "Запускай Android-устройства и управляй установленными приложениями.");
        var quickLaunch = MakeCard("Быстрый запуск", 790,
            FieldLabel("Виртуальное устройство"), avds,
            ActionButton("▶  Запустить", StartEmulator, true),
            ActionButton("■  Остановить", StopEmulator),
            ActionButton("Обновить список", RefreshAvds));
        home.Controls.Add(quickLaunch);
        var appTools = MakeCard("Инструменты устройства", 790,
            FieldLabel("Подключённое устройство"), devices,
            ActionButton("Обновить устройства", RefreshDevices),
            ActionButton("Установить APK", InstallApk, true),
            ActionButton("Диагностика", RunDiagnostics),
            ActionButton("Снимок экрана", CaptureScreenshot),
            ActionButton("Перезагрузить Android", RebootDevice));
        home.Controls.Add(appTools);
        var homeLog = MakeCard("Состояние и журнал", 790, output, ActionButton("Сохранить журнал", SaveLog));
        output.Width = 720; output.Height = 170;
        home.Controls.Add(homeLog);

        var performance = MakePage(performancePage, "Производительность", "Настрой ресурсы виртуального устройства для стабильной игры.");
        performance.Controls.Add(MakeCard("Процессор и память", 790,
            FieldLabel("Ядра CPU"), cores, FieldLabel("Оперативная память, МБ"), memory,
            ActionButton("Применить игровой профиль", ApplyGamingProfile, true)));
        performance.Controls.Add(MakeCard("Частота кадров", 790,
            FieldLabel("Целевой FPS (информационный)"), fps,
            new Label { Text = "Лимит FPS зависит от настроек Android и возможностей хоста; значение здесь используется как целевой профиль.", AutoSize = true, MaximumSize = new Size(720, 0), ForeColor = Color.FromArgb(145, 139, 153) }));

        BuildDisplaySettingsPage(graphicsPage);
        var device = MakePage(devicePage, "Устройство", "Разрешение, плотность пикселей и ориентация Android.");
        device.Controls.Add(MakeCard("Экран и DPI", 790,
            FieldLabel("Профиль разрешения"), resolutionProfile,
            FieldLabel("Разрешение"), displayResolution,
            FieldLabel("Плотность DPI"), displayDensity,
            FieldLabel("Ориентация"), orientation));
        device.Controls.Add(MakeCard("Текущее разрешение", 790, resolution));

        var profiles = MakePage(profilesPage, "Профили", "Готовые конфигурации виртуальных устройств.");
        profiles.Controls.Add(MakeCard("Модель устройства", 790, FieldLabel("Профиль"), deviceProfile));
        profiles.Controls.Add(MakeCard("Экранные пресеты", 790, resolutionProfile));
        BuildSetupPage(installPage);

        var tools = MakePage(toolsPage, "Управление", "Создание, резервное копирование и диагностика Android Virtual Device.");
        tools.Controls.Add(MakeCard("Менеджер AVD", 790,
            ActionButton("Создать API 33", CreateAvd, true),
            ActionButton("Удалить AVD", DeleteAvd),
            ActionButton("Резервная копия", BackupAvd),
            ActionButton("Восстановить AVD", RestoreAvd)));
        tools.Controls.Add(MakeCard("ADB-команды", 790, FieldLabel("Команда"), command, ActionButton("Выполнить", RunAdb, true)));

        AddNavigationButton(sidebar, "▦", () => tabs.SelectedTab = homePage, true);
        AddNavigationButton(sidebar, "◈", () => tabs.SelectedTab = performancePage);
        AddNavigationButton(sidebar, "◴", () => tabs.SelectedTab = performancePage);
        AddNavigationButton(sidebar, "▱", () => tabs.SelectedTab = graphicsPage);
        AddNavigationButton(sidebar, "▯", () => tabs.SelectedTab = devicePage);
        AddNavigationButton(sidebar, "⌘", () => tabs.SelectedTab = toolsPage);
        AddNavigationButton(sidebar, "☷", () => tabs.SelectedTab = profilesPage);
        AddNavigationButton(sidebar, "♙", () => tabs.SelectedTab = profilesPage);
        AddNavigationButton(sidebar, "▤", () => tabs.SelectedTab = installPage);
        sidebar.Controls.Add(new Panel { Height = 10, Width = 56 });
        sidebar.Controls.Add(new Label { Text = "DX13", AutoSize = true, ForeColor = Color.FromArgb(112, 106, 120), Font = new Font("Segoe UI", 8, FontStyle.Bold), Margin = new Padding(12, 12, 4, 4) });

        ApplyVisualTheme(this);
        sdk = FindSdk() ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Android", "Sdk");
        sdkPathLabel.Text = sdk;
        SelectFirstIfAvailable(resolutionProfile);
        SelectFirstIfAvailable(deviceProfile);
        if (resolutionProfile.SelectedItem is DisplayPreset initialPreset)
        {
            resolution.Text = $"{initialPreset.Width}x{initialPreset.Height}";
            displayResolution.Text = resolution.Text;
            displayDensity.Value = initialPreset.Density;
        }
        Log($"Android SDK directory: {sdk}");
        Log("Use Install / Repair Android 13 to install or repair ADB, Emulator, API 33 and the Google APIs x86_64 image.");
        Log("* FPS target is informational: the Android Emulator does not expose a portable FPS-cap command-line switch.");
        Shown += async (_, _) => { await RefreshAvds(); await RefreshDevices(); };
    }

    void ApplyVisualTheme(Control parent)
    {
        foreach (Control control in parent.Controls)
        {
            switch (control)
            {
                case Button button:
                    button.FlatStyle = FlatStyle.Flat;
                    button.FlatAppearance.BorderSize = 0;
                    button.BackColor = button.Tag is true ? Color.FromArgb(61, 38, 51) : button.Text.Contains("Start", StringComparison.OrdinalIgnoreCase) ||
                                       button.Text.Contains("Применить", StringComparison.OrdinalIgnoreCase) ||
                                       button.Text.Contains("УСТАНОВИТЬ", StringComparison.OrdinalIgnoreCase)
                        ? Color.FromArgb(224, 139, 173) : Color.FromArgb(39, 38, 48);
                    button.ForeColor = button.Tag is true ? Color.FromArgb(248, 164, 195) :
                        button.BackColor == Color.FromArgb(224, 139, 173)
                        ? Color.FromArgb(35, 22, 30) : Color.FromArgb(230, 224, 234);
                    button.Font = new Font("Segoe UI", 9, FontStyle.Bold);
                    button.Cursor = Cursors.Hand;
                    break;
                case ComboBox combo:
                    combo.BackColor = Color.FromArgb(37, 36, 46);
                    combo.ForeColor = Color.FromArgb(236, 229, 239);
                    combo.FlatStyle = FlatStyle.Flat;
                    break;
                case TextBox textBox:
                    textBox.BackColor = Color.FromArgb(24, 23, 31);
                    textBox.ForeColor = Color.FromArgb(235, 229, 238);
                    textBox.BorderStyle = BorderStyle.FixedSingle;
                    break;
                case NumericUpDown numeric:
                    numeric.BackColor = Color.FromArgb(37, 36, 46);
                    numeric.ForeColor = Color.FromArgb(236, 229, 239);
                    break;
                case GroupBox group:
                    group.ForeColor = Color.FromArgb(244, 151, 185);
                    group.BackColor = Color.FromArgb(25, 24, 32);
                    break;
                case TabPage page:
                    page.BackColor = Color.FromArgb(13, 13, 18);
                    page.ForeColor = Color.FromArgb(230, 224, 234);
                    break;
            }
            if (control.HasChildren) ApplyVisualTheme(control);
        }
    }

    void AddNavigationButton(Control parent, string caption, Action navigate, bool selected = false)
    {
        var button = new Button
        {
            Text = caption, Width = 54, Height = 54, TextAlign = ContentAlignment.MiddleCenter,
            FlatStyle = FlatStyle.Flat, BackColor = selected ? Color.FromArgb(236, 151, 185) : Color.FromArgb(29, 28, 37),
            ForeColor = selected ? Color.FromArgb(35, 22, 30) : Color.FromArgb(202, 190, 205),
            Font = new Font("Segoe UI Symbol", 17, selected ? FontStyle.Bold : FontStyle.Regular),
            Margin = new Padding(2, 5, 2, 5), Padding = new Padding(0), Cursor = Cursors.Hand
        };
        button.FlatAppearance.BorderSize = selected ? 0 : 1;
        button.FlatAppearance.BorderColor = Color.FromArgb(44, 42, 54);
        button.FlatAppearance.MouseOverBackColor = Color.FromArgb(62, 42, 55);
        button.Click += (_, _) => navigate();
        parent.Controls.Add(button);
    }

    static void SelectFirstIfAvailable(ComboBox combo)
    {
        // Data-bound ComboBoxes may not have populated their items yet.
        if (combo.Items.Count > 0)
            combo.SelectedIndex = 0;
        else
            combo.SelectedIndex = -1;
    }

    void LoadConfigurationData()
    {
        var profilesDirectory = Path.Combine(AppContext.BaseDirectory, "Profiles");
        try
        {
            var displayFile = Path.Combine(profilesDirectory, "display-profiles.json");
            if (File.Exists(displayFile))
                displayPresets = JsonSerializer.Deserialize<List<DisplayPreset>>(File.ReadAllText(displayFile)) ?? new();
            var deviceFile = Path.Combine(profilesDirectory, "device-profiles.json");
            if (File.Exists(deviceFile))
                devicePresets = JsonSerializer.Deserialize<List<DevicePreset>>(File.ReadAllText(deviceFile)) ?? new();
        }
        catch (Exception ex) { Log($"Profile configuration could not be loaded: {ex.Message}"); }

        if (displayPresets.Count == 0)
            displayPresets = new()
            {
                new("9:16 • Full HD",1080,1920,420), new("16:9 • Full HD",1920,1080,320),
                new("16:10 • WUXGA",1920,1200,320), new("4:3 • Classic",1440,1080,320),
                new("4:2 • Wide",1600,800,280), new("1:1 • Square",1080,1080,320),
                new("3:2 • Photo",1620,1080,320), new("18:9 • Modern",2160,1080,420),
                new("20:9 • Tall",2400,1080,440), new("21:9 • Ultra-wide",2520,1080,320),
                new("4:5 • Social",1080,1350,360)
            };
        if (devicePresets.Count == 0)
            devicePresets = new()
            {
                new("Samsung Galaxy S24", "samsung", "samsung", "Galaxy S24", "e1q"),
                new("POCO F6", "Xiaomi", "POCO", "POCO F6", "peridot"),
                new("Infinix GT 20 Pro", "Infinix", "Infinix", "GT 20 Pro", "x6871"),
                new("Redmi Note 13 Pro", "Xiaomi", "Redmi", "Redmi Note 13 Pro", "garnet"),
                new("Generic Android", "Google", "google", "DroidX13 Virtual Device", "droidx13")
            };
        resolutionProfile.DataSource = displayPresets;
        resolutionProfile.DisplayMember = nameof(DisplayPreset.Name);
        deviceProfile.DataSource = devicePresets;
        deviceProfile.DisplayMember = nameof(DevicePreset.Name);
        resolutionProfile.SelectedIndexChanged += (_, _) =>
        {
            if (resolutionProfile.SelectedItem is DisplayPreset preset)
            {
                resolution.Text = $"{preset.Width}x{preset.Height}";
                displayResolution.Text = resolution.Text;
                displayDensity.Value = Math.Clamp(preset.Density, (int)displayDensity.Minimum, (int)displayDensity.Maximum);
            }
        };
    }

    void BuildSetupPage(Control page)
    {
        var panel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(24),
            FlowDirection = FlowDirection.TopDown, WrapContents = false,
            BackColor = Color.FromArgb(18, 18, 25)
        };
        page.Controls.Add(panel);
        panel.Controls.Add(new Label
        {
            Text = "Менеджер установки Android 13",
            AutoSize = true, ForeColor = Color.FromArgb(244, 151, 185),
            Font = new Font("Segoe UI", 18, FontStyle.Bold), Margin = new Padding(4, 4, 4, 8)
        });
        panel.Controls.Add(new Label
        {
            Text = "Выбери диск или папку для Android SDK. В выбранное место будут загружены ADB, Android Emulator, Java tools и образ Android 13.",
            AutoSize = true, MaximumSize = new Size(900, 0), ForeColor = Color.Gainsboro,
            Margin = new Padding(4, 0, 4, 16)
        });
        var location = new GroupBox
        {
            Text = "Папка установки SDK", Width = 920, Height = 150,
            ForeColor = Color.FromArgb(190, 177, 194), BackColor = Color.FromArgb(28, 27, 36),
            Padding = new Padding(14)
        };
        var locationLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2 };
        locationLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        locationLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        location.Controls.Add(locationLayout);
        locationLayout.Controls.Add(sdkPathLabel, 0, 0);
        locationLayout.SetColumnSpan(sdkPathLabel, 2);
        var choose = new Button { Text = "Выбрать диск / папку…", AutoSize = true, BackColor = Color.FromArgb(220, 137, 171), ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
        choose.Click += async (_, _) => await ChooseSdkFolder();
        locationLayout.Controls.Add(choose, 0, 1);
        var open = new Button { Text = "Открыть папку", AutoSize = true, BackColor = Color.FromArgb(50, 66, 91), ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
        open.Click += (_, _) =>
        {
            if (sdk is not null && Directory.Exists(sdk))
                Process.Start(new ProcessStartInfo("explorer.exe", sdk) { UseShellExecute = true });
        };
        locationLayout.Controls.Add(open, 1, 1);
        panel.Controls.Add(location);

        var actions = new FlowLayoutPanel { Width = 920, Height = 70, WrapContents = true, Padding = new Padding(4) };
        var install = new Button
        {
            Text = "УСТАНОВИТЬ / ВОССТАНОВИТЬ ANDROID 13", AutoSize = true, Height = 42,
            BackColor = Color.FromArgb(220, 137, 171), ForeColor = Color.White,
            Font = new Font("Segoe UI", 10, FontStyle.Bold), FlatStyle = FlatStyle.Flat,
            Padding = new Padding(12, 4, 12, 4)
        };
        install.Click += async (_, _) =>
        {
            install.Enabled = false;
            if (!await operationGate.WaitAsync(0))
            {
                install.Enabled = true;
                setupStatus.Text = "Другая операция уже выполняется";
                return;
            }
            try { await SetupAndroid(); }
            catch (Exception ex)
            {
                setupStatus.Text = "Установка не завершена — смотри журнал";
                setupStatus.ForeColor = Color.OrangeRed;
                Log($"SETUP ERROR: {ex}");
                MessageBox.Show(ex.Message, "DroidX13 — установка", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally { operationGate.Release(); install.Enabled = true; }
        };
        actions.Controls.Add(install);
        actions.Controls.Add(setupProgress);
        panel.Controls.Add(actions);
        panel.Controls.Add(setupStatus);
        panel.Controls.Add(new Label
        {
            Text = "Установка скачивает официальные компоненты Google и Eclipse Temurin. Рекомендуется не менее 15 ГБ свободного места и стабильное интернет-соединение.",
            AutoSize = true, MaximumSize = new Size(900, 0), ForeColor = Color.FromArgb(151, 145, 158),
            Margin = new Padding(4, 14, 4, 4)
        });
        panel.Controls.Add(new Label
        {
            Text = "Все действия выполняются в фоне, окно остаётся отзывчивым. Если загрузка оборвётся, запусти восстановление повторно.",
            AutoSize = true, MaximumSize = new Size(900, 0), ForeColor = Color.Silver
        });
    }

    async Task ChooseSdkFolder()
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = "Выбери папку установки Android SDK. Можно выбрать диск и создать папку Android\\Sdk.",
            UseDescriptionForTitle = true,
            ShowNewFolderButton = true,
            SelectedPath = sdk is not null && Directory.Exists(sdk) ? sdk : Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        SetSdkDirectory(dialog.SelectedPath);
        await Task.CompletedTask;
    }

    static void LabelTo(Control parent, string text) =>
        parent.Controls.Add(new Label { Text = text, AutoSize = true, Margin = new Padding(7, 9, 2, 0), ForeColor = Color.LightSteelBlue });

    void ButtonTo(Control parent, string text, Func<Task> action)
    {
        var button = new Button
        {
            Text = text, AutoSize = true, Height = 29,
            BackColor = Color.FromArgb(211, 125, 160), ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat, Margin = new Padding(3)
        };
        button.Click += async (_, _) =>
        {
            button.Enabled = false;
            if (!await operationGate.WaitAsync(0))
            {
                button.Enabled = true;
                Log("Another operation is already running. Please wait until it finishes.");
                return;
            }
            try { await action(); }
            catch (Exception ex) { MessageBox.Show(ex.Message, "DroidX13", MessageBoxButtons.OK, MessageBoxIcon.Error); Log($"ERROR: {ex.Message}"); }
            finally { operationGate.Release(); button.Enabled = true; }
        };
        parent.Controls.Add(button);
    }

    string SettingsFile => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DroidX13", "settings.json");

    string? ReadSavedSdkPath()
    {
        try
        {
            if (!File.Exists(SettingsFile)) return null;
            using var json = JsonDocument.Parse(File.ReadAllText(SettingsFile));
            return json.RootElement.TryGetProperty("sdkPath", out var value) ? value.GetString() : null;
        }
        catch { return null; }
    }

    void SaveSdkPath()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsFile)!);
        File.WriteAllText(SettingsFile, JsonSerializer.Serialize(new { sdkPath = sdk }, new JsonSerializerOptions { WriteIndented = true }));
    }

    void SetSdkDirectory(string path)
    {
        sdk = Path.GetFullPath(path);
        Directory.CreateDirectory(sdk);
        Environment.SetEnvironmentVariable("ANDROID_SDK_ROOT", sdk);
        Environment.SetEnvironmentVariable("ANDROID_HOME", sdk);
        Environment.SetEnvironmentVariable("ANDROID_SDK_ROOT", sdk, EnvironmentVariableTarget.User);
        Environment.SetEnvironmentVariable("ANDROID_HOME", sdk, EnvironmentVariableTarget.User);
        SaveSdkPath();
        sdkPathLabel.Text = sdk;
        Log($"SDK installation location set to: {sdk}");
    }

    static string? FindSdk()
    {
        var saved = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DroidX13", "settings.json");
        string? configured = null;
        try
        {
            if (File.Exists(saved))
            {
                using var json = JsonDocument.Parse(File.ReadAllText(saved));
                if (json.RootElement.TryGetProperty("sdkPath", out var value)) configured = value.GetString();
            }
        }
        catch { }
        var candidates = new[]
        {
            configured,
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
        if (output.Lines.Length > 3000)
            output.Lines = output.Lines.TakeLast(2500).ToArray();
        output.SelectionStart = output.TextLength;
        output.ScrollToCaret();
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

    async Task<bool> IsJava17OrNewer(string javaExecutable)
    {
        try
        {
            var start = new ProcessStartInfo(javaExecutable, "-version")
            {
                UseShellExecute = false, RedirectStandardOutput = true,
                RedirectStandardError = true, CreateNoWindow = true
            };
            using var process = new Process { StartInfo = start };
            process.Start();
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
            var versionText = (await stdout) + (await stderr);
            var match = Regex.Match(versionText, @"(?:version ""(?:1\.)?|openjdk )(?<major>\d+)");
            return process.ExitCode == 0 && match.Success &&
                   int.TryParse(match.Groups["major"].Value, out var major) && major >= 17;
        }
        catch { return false; }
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
        string? javaExe = null;
        foreach (var candidate in candidates.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (File.Exists(candidate) && await IsJava17OrNewer(candidate))
            {
                javaExe = candidate;
                break;
            }
        }

        var legacyRuntimeRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DroidX13", "Java17");
        if (javaExe is null && Directory.Exists(legacyRuntimeRoot))
        {
            foreach (var candidate in Directory.GetFiles(legacyRuntimeRoot, "java.exe", SearchOption.AllDirectories))
                if (await IsJava17OrNewer(candidate)) { javaExe = candidate; break; }
        }
        var runtimeRoot = Path.Combine(sdk ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Android", "Sdk"), ".droidx13-java17");
        if (javaExe is null && Directory.Exists(runtimeRoot))
        {
            foreach (var candidate in Directory.GetFiles(runtimeRoot, "java.exe", SearchOption.AllDirectories))
                if (await IsJava17OrNewer(candidate)) { javaExe = candidate; break; }
        }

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
            foreach (var candidate in Directory.GetFiles(runtimeRoot, "java.exe", SearchOption.AllDirectories))
                if (await IsJava17OrNewer(candidate)) { javaExe = candidate; break; }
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
        SetSdkDirectory(sdk);
        setupProgress.Visible = true;
        setupProgress.Style = ProgressBarStyle.Marquee;
        setupProgress.MarqueeAnimationSpeed = 24;
        setupStatus.Text = "Подготовка SDK и загрузка компонентов…";
        setupStatus.ForeColor = Color.FromArgb(244, 151, 185);
        try
        {
            var driveRoot = Path.GetPathRoot(Path.GetFullPath(sdk));
            if (!string.IsNullOrWhiteSpace(driveRoot))
            {
                try
                {
                    var drive = new DriveInfo(driveRoot);
                    var freeGb = drive.AvailableFreeSpace / 1024d / 1024d / 1024d;
                    Log($"Free space on {driveRoot}: {freeGb:F1} GB.");
                    if (freeGb < 8)
                        throw new IOException($"На диске {driveRoot} осталось только {freeGb:F1} ГБ. Освободи место или выбери другой диск (рекомендуется 15 ГБ и более).");
                    if (freeGb < 15)
                        Log("WARNING: Less than 15 GB free. Setup may fail if the SDK grows or temporary files accumulate.");
                }
                catch (DriveNotFoundException) { throw new IOException($"Не удалось определить диск установки: {driveRoot}"); }
            }
            Directory.CreateDirectory(sdk);
            Environment.SetEnvironmentVariable("ANDROID_SDK_ROOT", sdk);
            Environment.SetEnvironmentVariable("ANDROID_HOME", sdk);
            Environment.SetEnvironmentVariable("ANDROID_SDK_ROOT", sdk, EnvironmentVariableTarget.User);
            Environment.SetEnvironmentVariable("ANDROID_HOME", sdk, EnvironmentVariableTarget.User);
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
            setupStatus.Text = "Android 13 установлен и готов к запуску";
            setupStatus.ForeColor = Color.LightGreen;
            Log($"Setup complete. SDK path: {sdk}");
        }
        catch
        {
            setupStatus.Text = "Установка не завершена — проверь журнал и повтори";
            setupStatus.ForeColor = Color.OrangeRed;
            throw;
        }
        finally
        {
            setupProgress.Style = ProgressBarStyle.Blocks;
            setupProgress.MarqueeAnimationSpeed = 0;
            setupProgress.Visible = false;
        }
    }

    void BuildDisplaySettingsPage(Control page)
    {
        var panel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(18),
            FlowDirection = FlowDirection.TopDown, WrapContents = false,
            BackColor = Color.FromArgb(17, 17, 24)
        };
        page.Controls.Add(panel);

        panel.Controls.Add(new Label
        {
            Text = "Настройки дисплея и рендеринга Android",
            AutoSize = true, Font = new Font("Segoe UI", 15, FontStyle.Bold),
            ForeColor = Color.DeepSkyBlue, Margin = new Padding(4, 4, 4, 14)
        });
        panel.Controls.Add(new Label
        {
            Text = "Выбери запущенное устройство в разделе «Управление». Изменения экрана и анимаций применяются сразу через ADB.",
            AutoSize = true, MaximumSize = new Size(850, 0), ForeColor = Color.Gainsboro,
            Margin = new Padding(4, 0, 4, 14)
        });

        var displayGroup = new GroupBox
        {
            Text = "Экран", ForeColor = Color.LightSteelBlue, Width = 850, Height = 145,
            Padding = new Padding(12), BackColor = Color.FromArgb(38, 45, 58)
        };
        var displayRow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = true, AutoScroll = true };
        displayGroup.Controls.Add(displayRow);
        AddSettingLabel(displayRow, "Готовый формат");
        displayRow.Controls.Add(resolutionProfile);
        AddSettingLabel(displayRow, "Разрешение");
        displayRow.Controls.Add(displayResolution);
        AddSettingLabel(displayRow, "DPI");
        displayRow.Controls.Add(displayDensity);
        AddSettingLabel(displayRow, "Ориентация");
        displayRow.Controls.Add(orientation);
        AddSettingButton(displayRow, "Применить профиль", ApplyDisplaySettings);
        AddSettingButton(displayRow, "Применить экран", ApplyDisplaySettings);
        AddSettingButton(displayRow, "Сбросить экран", ResetDisplaySettings);
        AddSettingButton(displayRow, "Прочитать", ReadDisplaySettings);
        panel.Controls.Add(displayGroup);

        var deviceGroup = new GroupBox
        {
            Text = "Профиль устройства", ForeColor = Color.LightSteelBlue, Width = 850, Height = 105,
            Padding = new Padding(12), BackColor = Color.FromArgb(38, 45, 58)
        };
        var deviceRow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = true };
        deviceGroup.Controls.Add(deviceRow);
        AddSettingLabel(deviceRow, "Производитель / модель");
        deviceRow.Controls.Add(deviceProfile);
        deviceRow.Controls.Add(new Label
        {
            Text = "Профиль меняет аппаратные метаданные AVD и стартовые свойства Android. Это не OEM-прошивка и не сертификация Play Protect.",
            AutoSize = true, MaximumSize = new Size(780, 0), ForeColor = Color.Gainsboro,
            Margin = new Padding(8, 8, 4, 4)
        });
        panel.Controls.Add(deviceGroup);

        var graphicsGroup = new GroupBox
        {
            Text = "Графика эмулятора", ForeColor = Color.LightSteelBlue, Width = 850, Height = 115,
            Padding = new Padding(12), BackColor = Color.FromArgb(38, 45, 58)
        };
        var graphicsRow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = true };
        graphicsGroup.Controls.Add(graphicsRow);
        AddSettingLabel(graphicsRow, "GPU renderer");
        graphicsRow.Controls.Add(gpuMode);
        graphicsRow.Controls.Add(new Label
        {
            Text = "auto — выбор автоматически; host — GPU компьютера; swiftshader_indirect — программный рендеринг. Режим вступит в силу после перезапуска AVD.",
            AutoSize = true, MaximumSize = new Size(780, 0), ForeColor = Color.Gainsboro,
            Margin = new Padding(8, 8, 4, 4)
        });
        panel.Controls.Add(graphicsGroup);

        var animationGroup = new GroupBox
        {
            Text = "Анимация Android", ForeColor = Color.LightSteelBlue, Width = 850, Height = 145,
            Padding = new Padding(12), BackColor = Color.FromArgb(38, 45, 58)
        };
        var animationRow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = true };
        animationGroup.Controls.Add(animationRow);
        AddSettingLabel(animationRow, "Оконная");
        animationRow.Controls.Add(windowAnimation);
        AddSettingLabel(animationRow, "Переходы");
        animationRow.Controls.Add(transitionAnimation);
        AddSettingLabel(animationRow, "Длительность");
        animationRow.Controls.Add(animatorDuration);
        AddSettingButton(animationRow, "Применить анимации", ApplyAnimationSettings);
        AddSettingButton(animationRow, "Отключить всё", DisableAnimations);
        panel.Controls.Add(animationGroup);
    }

    static void AddSettingLabel(Control parent, string text) =>
        parent.Controls.Add(new Label
        {
            Text = text, AutoSize = true, ForeColor = Color.LightSteelBlue,
            Margin = new Padding(8, 9, 3, 0)
        });

    void AddSettingButton(Control parent, string text, Func<Task> action)
    {
        var button = new Button
        {
            Text = text, AutoSize = true, Height = 30,
            BackColor = Color.FromArgb(0, 105, 150), ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat, Margin = new Padding(5, 3, 5, 3)
        };
        button.Click += async (_, _) =>
        {
            button.Enabled = false;
            if (!await operationGate.WaitAsync(0))
            {
                button.Enabled = true;
                Log("Another operation is already running. Please wait until it finishes.");
                return;
            }
            try { await action(); }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "DroidX13", MessageBoxButtons.OK, MessageBoxIcon.Error);
                Log($"ERROR: {ex.Message}");
            }
            finally { operationGate.Release(); button.Enabled = true; }
        };
        parent.Controls.Add(button);
    }

    string RequireSelectedDevice()
    {
        if (sdk is null || !File.Exists(Adb))
            throw new InvalidOperationException("ADB is not installed. Run Install / Repair Android 13 first.");
        var serial = SelectedSerial;
        if (string.IsNullOrWhiteSpace(serial))
            throw new InvalidOperationException("Start the emulator and select its device in the «Управление» tab.");
        return serial;
    }

    async Task<string> RunAdbForSelected(params string[] arguments)
    {
        var serial = RequireSelectedDevice();
        var start = new ProcessStartInfo(Adb)
        {
            UseShellExecute = false, RedirectStandardOutput = true,
            RedirectStandardError = true, CreateNoWindow = true
        };
        start.ArgumentList.Add("-s");
        start.ArgumentList.Add(serial);
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = new Process { StartInfo = start };
        process.Start();
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        try { await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(60)); }
        catch (TimeoutException)
        {
            try { process.Kill(true); } catch { }
            throw new TimeoutException("ADB did not respond within 60 seconds. Check whether the emulator is still booting.");
        }
        var result = (await stdout) + (await stderr);
        if (process.ExitCode != 0)
            throw new InvalidOperationException($"ADB command failed ({process.ExitCode}): {result.Trim()}");
        return result.Trim();
    }

    async Task ApplyDisplaySettings()
    {
        if (!Regex.IsMatch(displayResolution.Text.Trim(), @"^\d{3,5}x\d{3,5}$"))
            throw new InvalidOperationException("Разрешение должно быть в формате 1080x1920.");
        await RunAdbForSelected("shell", "wm", "size", displayResolution.Text.Trim());
        await RunAdbForSelected("shell", "wm", "density", ((int)displayDensity.Value).ToString());
        resolution.Text = displayResolution.Text.Trim();
        if (avds.SelectedItem is string avdName)
        {
            var dimensions = displayResolution.Text.Trim().Split('x');
            var selectedDevice = deviceProfile.SelectedItem as DevicePreset ?? devicePresets.First();
            ApplyAvdConfiguration(avdName, int.Parse(dimensions[0]), int.Parse(dimensions[1]), (int)displayDensity.Value, selectedDevice);
        }
        var mode = orientation.SelectedIndex;
        if (mode == 0)
            await RunAdbForSelected("shell", "settings", "put", "system", "accelerometer_rotation", "1");
        else
        {
            await RunAdbForSelected("shell", "settings", "put", "system", "accelerometer_rotation", "0");
            await RunAdbForSelected("shell", "settings", "put", "system", "user_rotation", mode == 1 ? "0" : "1");
        }
        Log($"Display applied: {displayResolution.Text}, {displayDensity.Value} DPI, {orientation.SelectedItem}.");
    }

    async Task ResetDisplaySettings()
    {
        await RunAdbForSelected("shell", "wm", "size", "reset");
        await RunAdbForSelected("shell", "wm", "density", "reset");
        await RunAdbForSelected("shell", "settings", "put", "system", "accelerometer_rotation", "1");
        await ReadDisplaySettings();
        Log("Display size and density restored to Android defaults.");
    }

    async Task ReadDisplaySettings()
    {
        var size = await RunAdbForSelected("shell", "wm", "size");
        var density = await RunAdbForSelected("shell", "wm", "density");
        var sizeMatch = Regex.Matches(size, @"\d{3,5}x\d{3,5}").Cast<Match>().LastOrDefault();
        var densityMatch = Regex.Matches(density, @"\d{2,4}").Cast<Match>().LastOrDefault();
        if (sizeMatch is not null) { displayResolution.Text = sizeMatch.Value; resolution.Text = sizeMatch.Value; }
        if (densityMatch is not null && int.TryParse(densityMatch.Value, out var dpi))
            displayDensity.Value = Math.Clamp(dpi, (int)displayDensity.Minimum, (int)displayDensity.Maximum);
        Log($"Current display: {size}; {density}.");
    }

    async Task ApplyAnimationSettings()
    {
        var values = new[]
        {
            ("window_animation_scale", windowAnimation.SelectedItem?.ToString() ?? "1"),
            ("transition_animation_scale", transitionAnimation.SelectedItem?.ToString() ?? "1"),
            ("animator_duration_scale", animatorDuration.SelectedItem?.ToString() ?? "1")
        };
        foreach (var (key, value) in values)
            await RunAdbForSelected("shell", "settings", "put", "global", key, value);
        Log($"Animation scales applied: window {values[0].Item2}x, transition {values[1].Item2}x, animator {values[2].Item2}x.");
    }

    async Task DisableAnimations()
    {
        foreach (var key in new[] { "window_animation_scale", "transition_animation_scale", "animator_duration_scale" })
            await RunAdbForSelected("shell", "settings", "put", "global", key, "0");
        windowAnimation.SelectedItem = "0";
        transitionAnimation.SelectedItem = "0";
        animatorDuration.SelectedItem = "0";
        Log("All Android system animations disabled.");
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

    string FindAvdDirectory(string avdName)
    {
        var configPath = FindAvdConfigPath(avdName);
        return Path.GetDirectoryName(configPath) ?? throw new InvalidOperationException("Could not locate AVD directory.");
    }

    string AvdRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".android", "avd");

    async Task BackupAvd()
    {
        if (avds.SelectedItem is not string name)
            throw new InvalidOperationException("Select an AVD to back up.");
        var source = FindAvdDirectory(name);
        if (!Directory.Exists(source) || !File.Exists(Path.Combine(source, "config.ini")))
            throw new DirectoryNotFoundException($"AVD data directory was not found: {source}");
        if (emulator is { HasExited: false })
            throw new InvalidOperationException("Stop the emulator launched by DroidX13 before backing up its AVD.");
        if (File.Exists(Adb))
        {
            var connected = await Exec(Adb, "devices");
            foreach (var line in connected.Output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Skip(1))
            {
                var serial = line.Trim().Split(' ', 2)[0];
                if (!serial.StartsWith("emulator-", StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    var avdInfo = await Exec(Adb, $"-s {serial} emu avd name");
                    if (avdInfo.Output.Trim().Equals(name, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException($"AVD '{name}' is currently running as {serial}. Stop it before creating a backup.");
                }
                catch (InvalidOperationException ex) when (!ex.Message.StartsWith("AVD '", StringComparison.Ordinal))
                {
                    Log($"Could not identify running emulator {serial}: {ex.Message}");
                }
            }
        }
        using var dialog = new SaveFileDialog
        {
            Title = "Экспортировать резервную копию AVD",
            Filter = "DroidX13 AVD backup (*.droidx13.zip)|*.droidx13.zip|ZIP archive (*.zip)|*.zip",
            FileName = $"{name}-{DateTime.Now:yyyyMMdd-HHmm}.droidx13.zip",
            AddExtension = true,
            DefaultExt = "zip"
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        if (File.Exists(dialog.FileName)) File.Delete(dialog.FileName);
        Log("Creating AVD backup. This can take several minutes for large virtual disks...");
        await Task.Run(() => ZipFile.CreateFromDirectory(source, dialog.FileName, CompressionLevel.Optimal, false));
        using (var archive = ZipFile.Open(dialog.FileName, ZipArchiveMode.Update))
        {
            var entry = archive.CreateEntry(".droidx13-backup.json", CompressionLevel.Optimal);
            await using var stream = entry.Open();
            await JsonSerializer.SerializeAsync(stream, new { format = "DroidX13.AvdBackup", version = 1, avdName = name, exportedUtc = DateTime.UtcNow });
        }
        Log($"AVD backup created: {dialog.FileName} ({new FileInfo(dialog.FileName).Length / 1024d / 1024d:F1} MB).");
        MessageBox.Show("Резервная копия AVD создана. Храни её отдельно от папки SDK.", "DroidX13", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    async Task RestoreAvd()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Выбрать резервную копию DroidX13 AVD",
            Filter = "DroidX13 AVD backup (*.droidx13.zip;*.zip)|*.droidx13.zip;*.zip|All files (*.*)|*.*"
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        JsonDocument manifest;
        using (var archive = ZipFile.OpenRead(dialog.FileName))
        {
            var manifestEntry = archive.GetEntry(".droidx13-backup.json")
                ?? throw new InvalidDataException("This ZIP is not a DroidX13 AVD backup (manifest is missing).");
            if (manifestEntry.Length > 64 * 1024 || archive.Entries.Count > 20000 ||
                archive.Entries.Sum(e => e.Length) > 40L * 1024 * 1024 * 1024)
                throw new InvalidDataException("Backup archive exceeds the safety limits.");
            using var manifestStream = manifestEntry.Open();
            manifest = await JsonDocument.ParseAsync(manifestStream);
        }
        using (manifest)
        {
        var root = manifest.RootElement;
        if (!root.TryGetProperty("format", out var format) || format.GetString() != "DroidX13.AvdBackup" ||
            !root.TryGetProperty("version", out var version) || version.GetInt32() != 1 ||
            !root.TryGetProperty("avdName", out var originalName))
            throw new InvalidDataException("Unsupported or damaged DroidX13 AVD backup.");
        var safeBase = Regex.Replace(originalName.GetString() ?? "DroidX13", @"[^A-Za-z0-9_.-]", "_").Trim('.');
        if (safeBase.Length == 0) safeBase = "DroidX13";
        var restoredName = safeBase + "_restored";
        var targetRoot = AvdRoot;
        Directory.CreateDirectory(targetRoot);
        for (var suffix = 2; File.Exists(Path.Combine(targetRoot, restoredName + ".ini")) || Directory.Exists(Path.Combine(targetRoot, restoredName + ".avd")); suffix++)
            restoredName = safeBase + "_restored_" + suffix;
        var targetDirectory = Path.Combine(targetRoot, restoredName + ".avd");
        var stagingDirectory = Path.Combine(targetRoot, ".droidx13-restore-" + Guid.NewGuid().ToString("N"));
        try
        {
            Log("Restoring AVD files. Large backups may take several minutes...");
            await Task.Run(() => ZipFile.ExtractToDirectory(dialog.FileName, stagingDirectory, false));
            var manifestFile = Path.Combine(stagingDirectory, ".droidx13-backup.json");
            if (File.Exists(manifestFile)) File.Delete(manifestFile);
            var restoredConfig = Path.Combine(stagingDirectory, "config.ini");
            if (!File.Exists(restoredConfig))
                throw new InvalidDataException("Backup does not contain a valid AVD config.ini.");
            var configLines = File.ReadAllLines(restoredConfig).Where(line =>
                !line.StartsWith("avd.ini.displayname=", StringComparison.OrdinalIgnoreCase)).ToList();
            configLines.Add("avd.ini.displayname=" + restoredName);
            File.WriteAllLines(restoredConfig, configLines);
            var target = configLines.FirstOrDefault(line => line.StartsWith("target=", StringComparison.OrdinalIgnoreCase))
                ?? "target=android-33";
            Directory.Move(stagingDirectory, targetDirectory);
            var pointer = Path.Combine(targetRoot, restoredName + ".ini");
            File.WriteAllLines(pointer, new[]
            {
                "avd.ini.encoding=UTF-8",
                "path=" + targetDirectory,
                "path.rel=avd\\" + restoredName + ".avd",
                target
            });
            Log($"AVD restored as '{restoredName}'. Original backup was not modified.");
            await RefreshAvds();
            avds.SelectedItem = restoredName;
            MessageBox.Show($"AVD restored successfully as '{restoredName}'. The original virtual device was left untouched.", "DroidX13", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch
        {
            try { if (Directory.Exists(stagingDirectory)) Directory.Delete(stagingDirectory, true); } catch { }
            try { if (Directory.Exists(targetDirectory)) Directory.Delete(targetDirectory, true); } catch { }
            try { var pointer = Path.Combine(targetRoot, restoredName + ".ini"); if (File.Exists(pointer)) File.Delete(pointer); } catch { }
            throw;
        }
        }
    }

    string FindAvdConfigPath(string avdName)
    {
        var avdRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".android", "avd");
        var pointerFile = Path.Combine(avdRoot, avdName + ".ini");
        if (File.Exists(pointerFile))
        {
            foreach (var line in File.ReadAllLines(pointerFile))
            {
                if (line.StartsWith("path=", StringComparison.OrdinalIgnoreCase))
                {
                    var path = line[5..].Trim();
                    if (Directory.Exists(path)) return Path.Combine(path, "config.ini");
                }
            }
        }
        return Path.Combine(avdRoot, avdName + ".avd", "config.ini");
    }

    void ApplyAvdConfiguration(string avdName, int width, int height, int density, DevicePreset device)
    {
        var configPath = FindAvdConfigPath(avdName);
        if (!File.Exists(configPath))
        {
            Log($"AVD config.ini not found for {avdName}; using emulator launch properties only.");
            return;
        }
        var values = new Dictionary<string, string>
        {
            ["hw.lcd.width"] = width.ToString(),
            ["hw.lcd.height"] = height.ToString(),
            ["hw.lcd.density"] = density.ToString(),
            ["hw.device.manufacturer"] = device.Manufacturer,
            ["hw.device.name"] = device.Model,
            ["hw.device"] = device.Device,
            ["hw.gpu.enabled"] = "yes"
        };
        var lines = File.ReadAllLines(configPath).Where(line =>
        {
            var separator = line.IndexOf('=');
            return separator < 0 || !values.ContainsKey(line[..separator].Trim());
        }).ToList();
        lines.AddRange(values.Select(pair => $"{pair.Key}={pair.Value}"));
        var temp = configPath + ".droidx13.tmp";
        File.WriteAllLines(temp, lines);
        File.Move(temp, configPath, true);
        Log($"Saved display/device profile to {Path.GetFileName(configPath)}.");
    }

    [StructLayout(LayoutKind.Sequential)]
    struct MemoryStatus
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhysical;
        public ulong AvailablePhysical;
        public ulong TotalPageFile;
        public ulong AvailablePageFile;
        public ulong TotalVirtual;
        public ulong AvailableVirtual;
        public ulong AvailableExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);

    static (ulong TotalMb, ulong AvailableMb) GetHostMemoryMb()
    {
        var status = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
        if (!GlobalMemoryStatusEx(ref status) || status.TotalPhysical == 0)
            return (0, 0);
        return (status.TotalPhysical / 1024 / 1024, status.AvailablePhysical / 1024 / 1024);
    }

    async Task ApplyGamingProfile()
    {
        var logicalCores = Math.Max(1, Environment.ProcessorCount);
        var recommendedCores = Math.Clamp(logicalCores / 2, 1, 8);
        var (totalMemoryMb, _) = GetHostMemoryMb();
        var recommendedMemoryMb = totalMemoryMb > 0
            ? (int)Math.Clamp(totalMemoryMb * 0.25, 2048, 8192)
            : 4096;
        cores.Value = Math.Clamp(recommendedCores, (int)cores.Minimum, (int)cores.Maximum);
        memory.Value = Math.Clamp(recommendedMemoryMb / 512 * 512, (int)memory.Minimum, (int)memory.Maximum);
        fps.Value = Math.Min(60, (int)fps.Maximum);
        gpuMode.SelectedItem = "host";
        resolution.Text = "720x1280";
        displayResolution.Text = resolution.Text;
        displayDensity.Value = 320;
        windowAnimation.SelectedItem = "0";
        transitionAnimation.SelectedItem = "0";
        animatorDuration.SelectedItem = "0";
        Log($"Gaming profile prepared: {cores.Value} vCPU, {memory.Value} MB RAM, 720x1280, host GPU. Host memory detection uses Windows physical-memory data.");
        Log("The profile reserves roughly half the logical CPU threads and about 75% of RAM for Windows, the game host and background services. FPS target remains informational.");
        await Task.CompletedTask;
    }

    void ApplyAvdPerformanceConfiguration(string avdName)
    {
        var configPath = FindAvdConfigPath(avdName);
        if (!File.Exists(configPath)) return;
        var values = new Dictionary<string, string>
        {
            ["hw.cpu.ncore"] = ((int)cores.Value).ToString(),
            ["hw.ramSize"] = ((int)memory.Value).ToString(),
            ["hw.gpu.enabled"] = "yes",
            ["hw.gpu.mode"] = gpuMode.SelectedItem?.ToString() == "host" ? "host" : "auto"
        };
        var lines = File.ReadAllLines(configPath).Where(line =>
        {
            var separator = line.IndexOf('=');
            return separator < 0 || !values.ContainsKey(line[..separator].Trim());
        }).ToList();
        lines.AddRange(values.Select(pair => $"{pair.Key}={pair.Value}"));
        var temp = configPath + ".droidx13-performance.tmp";
        File.WriteAllLines(temp, lines);
        File.Move(temp, configPath, true);
    }

    static string? ParseAvdName(string output) =>
        output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Trim())
            .FirstOrDefault(line => line.Length > 0 && !line.Equals("OK", StringComparison.OrdinalIgnoreCase));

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
        var selectedGpu = gpuMode.SelectedItem?.ToString() ?? "auto";
        var selectedDevice = deviceProfile.SelectedItem as DevicePreset ?? devicePresets.First();
        var size = resolution.Text.Split('x');
        var (totalHostMemoryMb, availableHostMemoryMb) = GetHostMemoryMb();
        if (totalHostMemoryMb > 0)
        {
            var reserveMb = 1536UL;
            var availableAfterReserve = availableHostMemoryMb > reserveMb ? availableHostMemoryMb - reserveMb : 0;
            var safeMemoryMb = Math.Min((ulong)(totalHostMemoryMb * 0.65), availableAfterReserve);
            if ((ulong)memory.Value > safeMemoryMb)
                throw new InvalidOperationException($"Для эмулятора выбрано {memory.Value} MB, но сейчас безопасный лимит около {safeMemoryMb} MB (RAM всего {totalHostMemoryMb} MB, свободно {availableHostMemoryMb} MB). Уменьши RAM или закрой фоновые приложения, чтобы Windows и игра не ушли в активную подкачку.");
        }
        if ((int)cores.Value > Math.Max(1, Environment.ProcessorCount / 2))
            Log("WARNING: Emulator CPU allocation exceeds half of the logical host threads and may reduce Windows/game responsiveness.");

        ApplyAvdConfiguration(name, int.Parse(size[0]), int.Parse(size[1]), (int)displayDensity.Value, selectedDevice);
        ApplyAvdPerformanceConfiguration(name);
        var existingEmulatorSerials = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var existingDevices = await Exec(Adb, "devices", 15000);
        foreach (var line in existingDevices.Output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Skip(1))
        {
            var serial = line.Trim().Split(' ', 2)[0];
            if (serial.StartsWith("emulator-", StringComparison.OrdinalIgnoreCase))
                existingEmulatorSerials.Add(serial);
        }

        foreach (var arg in new[] { "-avd", name, "-no-boot-anim", "-accel", "auto", "-netdelay", "none", "-netspeed", "full", "-gpu", selectedGpu, "-cores", ((int)cores.Value).ToString(), "-memory", ((int)memory.Value).ToString(), "-skin", resolution.Text })
            start.ArgumentList.Add(arg);
        foreach (var property in new[]
        {
            $"ro.product.manufacturer={selectedDevice.Manufacturer}",
            $"ro.product.brand={selectedDevice.Brand}",
            $"ro.product.model={selectedDevice.Model}",
            $"ro.product.device={selectedDevice.Device}"
        })
        {
            start.ArgumentList.Add("-prop");
            start.ArgumentList.Add(property);
        }

        emulator = Process.Start(start) ?? throw new InvalidOperationException("Windows could not start the Android Emulator.");
        Log($"Launching '{name}' (CPU {cores.Value}, RAM {memory.Value} MB, {resolution.Text}, GPU {selectedGpu}, device {selectedDevice.Name}).");
        Log("Waiting for the ADB instance that reports this exact AVD name; unrelated emulators will be ignored.");

        string? emulatorSerial = null;
        var adbDeadline = DateTime.UtcNow.AddMinutes(3);
        while (DateTime.UtcNow < adbDeadline && emulatorSerial is null)
        {
            if (emulator.HasExited)
                throw new InvalidOperationException($"Android Emulator exited during startup (code {emulator.ExitCode}). Check the emulator log and GPU/virtualization drivers.");
            var listed = await Exec(Adb, "devices", 15000);
            var candidates = listed.Output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Skip(1).Select(line => line.Trim().Split(' ', 2))
                .Where(parts => parts.Length == 2 &&
                    parts[0].StartsWith("emulator-", StringComparison.OrdinalIgnoreCase) &&
                    parts[1] == "device" && !existingEmulatorSerials.Contains(parts[0]))
                .Select(parts => parts[0]).ToArray();

            foreach (var candidate in candidates)
            {
                var avdInfo = await Exec(Adb, $"-s {candidate} emu avd name", 10000);
                if (string.Equals(ParseAvdName(avdInfo.Output), name, StringComparison.OrdinalIgnoreCase))
                {
                    emulatorSerial = candidate;
                    break;
                }
            }
            if (emulatorSerial is null) await Task.Delay(1500);
        }
        if (emulatorSerial is null)
        {
            if (emulator.HasExited)
                throw new InvalidOperationException($"Android Emulator exited before registering with ADB (code {emulator.ExitCode}).");
            throw new TimeoutException($"AVD '{name}' did not register with ADB within 3 minutes. The emulator process is still running; check virtualization and GPU drivers, then use Refresh devices.");
        }

        Log($"Correct AVD '{name}' connected as {emulatorSerial}; waiting up to 5 minutes for Android framework boot...");
        var booted = false;
        var bootDeadline = DateTime.UtcNow.AddMinutes(5);
        while (DateTime.UtcNow < bootDeadline)
        {
            if (emulator.HasExited)
                throw new InvalidOperationException($"Android Emulator exited while Android was booting (code {emulator.ExitCode}).");
            var boot = await Exec(Adb, $"-s {emulatorSerial} shell getprop sys.boot_completed", 15000);
            if (boot.Output.Trim().EndsWith("1", StringComparison.Ordinal))
            {
                booted = true;
                break;
            }
            await Task.Delay(2000);
        }
        if (!booted)
            Log("BOOT WARNING: Android is connected to ADB but has not reported sys.boot_completed=1 after 5 minutes. The emulator remains open; use Refresh devices and inspect diagnostics.");
        else
            Log("Android boot completed. The selected virtual device is ready.");

        await RefreshDevices();
        var selectedIndex = devices.Items.Cast<object>().Select((item, index) => (item, index))
            .Where(pair => pair.item.ToString()?.StartsWith(emulatorSerial, StringComparison.OrdinalIgnoreCase) == true)
            .Select(pair => pair.index).DefaultIfEmpty(-1).First();
        if (selectedIndex >= 0) devices.SelectedIndex = selectedIndex;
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

    async Task RunDiagnostics()
    {
        var serial = RequireSelectedDevice();
        Log($"========== DEVICE DIAGNOSTICS: {serial} ==========");
        var commands = new (string Label, string[] Args)[]
        {
            ("Device", new[] { "shell", "getprop", "ro.product.manufacturer" }),
            ("Model", new[] { "shell", "getprop", "ro.product.model" }),
            ("Android", new[] { "shell", "getprop", "ro.build.version.release" }),
            ("API level", new[] { "shell", "getprop", "ro.build.version.sdk" }),
            ("Build fingerprint", new[] { "shell", "getprop", "ro.build.fingerprint" }),
            ("Display size", new[] { "shell", "wm", "size" }),
            ("Display density", new[] { "shell", "wm", "density" }),
            ("Data storage", new[] { "shell", "df", "-h", "/data" }),
            ("Memory", new[] { "shell", "cat", "/proc/meminfo" }),
            ("Battery", new[] { "shell", "dumpsys", "battery" })
        };
        foreach (var (label, args) in commands)
        {
            try
            {
                var value = await RunAdbForSelected(args);
                if (label == "Memory")
                    value = string.Join(Environment.NewLine, value.Split('\n').Take(5));
                Log($"{label}: {value}");
            }
            catch (Exception ex) { Log($"{label}: unavailable ({ex.Message})"); }
        }
        Log($"========== END DIAGNOSTICS: {serial} ==========");
    }

    async Task CaptureScreenshot()
    {
        var serial = RequireSelectedDevice();
        using var dialog = new SaveFileDialog
        {
            Title = "Сохранить снимок экрана Android",
            Filter = "PNG image (*.png)|*.png",
            FileName = $"DroidX13-{DateTime.Now:yyyyMMdd-HHmmss}.png",
            AddExtension = true,
            DefaultExt = "png"
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        var start = new ProcessStartInfo(Adb)
        {
            UseShellExecute = false, RedirectStandardOutput = true,
            RedirectStandardError = true, CreateNoWindow = true
        };
        foreach (var arg in new[] { "-s", serial, "exec-out", "screencap", "-p" })
            start.ArgumentList.Add(arg);
        using var process = new Process { StartInfo = start };
        process.Start();
        var errorTask = process.StandardError.ReadToEndAsync();
        try
        {
            await using var file = new FileStream(dialog.FileName, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true);
            await process.StandardOutput.BaseStream.CopyToAsync(file);
            await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(45));
            await file.FlushAsync();
        }
        catch (TimeoutException)
        {
            try { process.Kill(true); } catch { }
            try { File.Delete(dialog.FileName); } catch { }
            throw new TimeoutException("Screenshot capture exceeded 45 seconds.");
        }
        if (process.ExitCode != 0 || !File.Exists(dialog.FileName) || new FileInfo(dialog.FileName).Length < 8)
        {
            var error = await errorTask;
            try { File.Delete(dialog.FileName); } catch { }
            throw new InvalidOperationException("Screenshot capture failed: " + error);
        }
        Log($"Screenshot saved: {dialog.FileName}");
    }

    async Task RebootDevice()
    {
        var serial = RequireSelectedDevice();
        var answer = MessageBox.Show($"Перезагрузить Android-устройство {serial}?", "DroidX13", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (answer != DialogResult.Yes) return;
        await RunAdbForSelected("reboot");
        Log($"Reboot command sent to {serial}. Wait for Android to reconnect, then refresh devices.");
    }

    Task SaveLog()
    {
        using var dialog = new SaveFileDialog
        {
            Title = "Сохранить журнал DroidX13",
            Filter = "Text file (*.txt)|*.txt",
            FileName = $"DroidX13-log-{DateTime.Now:yyyyMMdd-HHmmss}.txt",
            AddExtension = true,
            DefaultExt = "txt"
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return Task.CompletedTask;
        File.WriteAllText(dialog.FileName, output.Text);
        Log($"Log exported: {dialog.FileName}");
        return Task.CompletedTask;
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
        try { await process.WaitForExitAsync().WaitAsync(TimeSpan.FromMinutes(2)); }
        catch (TimeoutException)
        {
            try { process.Kill(true); } catch { }
            throw new TimeoutException("ADB command exceeded the 2-minute safety limit.");
        }
        var result = (await stdout) + (await stderr);
        Log(string.IsNullOrWhiteSpace(result) ? $"ADB exit code: {process.ExitCode}" : result.Trim());
        if (process.ExitCode != 0) throw new InvalidOperationException($"ADB command failed with exit code {process.ExitCode}.");
    }
}
