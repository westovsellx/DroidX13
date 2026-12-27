using System.Diagnostics;
using System.Text.RegularExpressions;

namespace DroidX13.Launcher;

internal static class Program
{
    [STAThread] static void Main() { ApplicationConfiguration.Initialize(); Application.Run(new MainForm()); }
}

internal sealed class MainForm : Form
{
    readonly ComboBox avds = new() { DropDownStyle=ComboBoxStyle.DropDownList, Width=260 };
    readonly NumericUpDown cores = new() { Minimum=1, Maximum=16, Value=4, Width=65 };
    readonly NumericUpDown memory = new() { Minimum=1024, Maximum=32768, Increment=512, Value=4096, Width=85 };
    readonly NumericUpDown fps = new() { Minimum=15, Maximum=999, Value=60, Width=75 };
    readonly TextBox resolution = new() { Text="1080x1920", Width=100 };
    readonly TextBox command = new() { Text="devices", Width=220 };
    readonly TextBox output = new() { Multiline=true, ReadOnly=true, ScrollBars=ScrollBars.Vertical, Dock=DockStyle.Fill, BackColor=Color.FromArgb(18,22,30), ForeColor=Color.Gainsboro, Font=new Font("Consolas",9) };
    string? sdk; Process? emulator;
    string Adb => Path.Combine(sdk ?? "", "platform-tools", "adb.exe");
    string Emu => Path.Combine(sdk ?? "", "emulator", "emulator.exe");
    string AvdManager => Path.Combine(sdk ?? "", "cmdline-tools", "latest", "bin", "avdmanager.bat");

    public MainForm()
    {
        Text="DroidX13 — Android Emulator Manager"; Size=new Size(1000,700); MinimumSize=new Size(780,520);
        BackColor=Color.FromArgb(28,33,43); ForeColor=Color.White; Font=new Font("Segoe UI",9);
        var root=new TableLayoutPanel { Dock=DockStyle.Fill, RowCount=3, Padding=new Padding(12) };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute,48)); root.RowStyles.Add(new RowStyle(SizeType.Absolute,125)); root.RowStyles.Add(new RowStyle(SizeType.Percent,100)); Controls.Add(root);
        root.Controls.Add(new Label { Text="DroidX13  |  Android 13 Emulator Control", Dock=DockStyle.Fill, ForeColor=Color.DeepSkyBlue, Font=new Font("Segoe UI",16,FontStyle.Bold), TextAlign=ContentAlignment.MiddleLeft },0,0);
        var bar=new FlowLayoutPanel { Dock=DockStyle.Fill, AutoScroll=true, BackColor=Color.FromArgb(38,45,58), Padding=new Padding(5) }; root.Controls.Add(bar,0,1);
        LabelTo(bar,"SDK"); var sdkText=new Label { AutoSize=true, Text="Detecting…", Margin=new Padding(2,8,8,0) }; bar.Controls.Add(sdkText);
        ButtonTo(bar,"Refresh AVDs",async()=>await RefreshAvds());
        LabelTo(bar,"AVD"); bar.Controls.Add(avds);
        ButtonTo(bar,"Create API 33",async()=>await CreateAvd());
        ButtonTo(bar,"Delete",async()=>await DeleteAvd());
        LabelTo(bar,"CPU"); bar.Controls.Add(cores); LabelTo(bar,"RAM MB"); bar.Controls.Add(memory);
        LabelTo(bar,"FPS cap"); bar.Controls.Add(fps); LabelTo(bar,"Resolution"); bar.Controls.Add(resolution);
        ButtonTo(bar,"Start",async()=>await StartEmulator()); ButtonTo(bar,"Stop",async()=>await StopEmulator());
        ButtonTo(bar,"Install APK",async()=>await InstallApk()); ButtonTo(bar,"ADB Run",async()=>await RunAdb());
        bar.Controls.Add(command);
        root.Controls.Add(output,0,2);
        sdk=FindSdk(); sdkText.Text=sdk ?? "SDK not found"; Log(sdk is null?"Install Android SDK and set ANDROID_SDK_ROOT.":$"SDK: {sdk}");
        Shown+=async(_,_)=>await RefreshAvds();
    }
    static void LabelTo(Control p,string s)=>p.Controls.Add(new Label{Text=s,AutoSize=true,Margin=new Padding(7,9,2,0),ForeColor=Color.LightSteelBlue});
    void ButtonTo(Control p,string s,Func<Task> a){var b=new Button{Text=s,AutoSize=true,Height=29,BackColor=Color.FromArgb(0,105,150),ForeColor=Color.White,FlatStyle=FlatStyle.Flat,Margin=new Padding(3)};b.Click+=async(_,_)=>{b.Enabled=false;try{await a();}catch(Exception e){MessageBox.Show(e.Message,"DroidX13",MessageBoxButtons.OK,MessageBoxIcon.Error);}finally{b.Enabled=true;}};p.Controls.Add(b);}
    static string? FindSdk(){var c=new[]{Environment.GetEnvironmentVariable("ANDROID_SDK_ROOT"),Environment.GetEnvironmentVariable("ANDROID_HOME"),Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Android","Sdk")};return c.FirstOrDefault(x=>!string.IsNullOrWhiteSpace(x)&&File.Exists(Path.Combine(x,"platform-tools","adb.exe")));}
    void Log(string s){if(InvokeRequired){BeginInvoke(()=>Log(s));return;}output.AppendText($"[{DateTime.Now:HH:mm:ss}] {s}{Environment.NewLine}");}
    async Task<(int,string)> Exec(string exe,string args,int timeout=120000){if(!File.Exists(exe))throw new FileNotFoundException("Required Android SDK tool not found",exe);var p=new Process{StartInfo=new ProcessStartInfo(exe,args){UseShellExecute=false,RedirectStandardOutput=true,RedirectStandardError=true,CreateNoWindow=true}};p.Start();var o=p.StandardOutput.ReadToEndAsync();var e=p.StandardError.ReadToEndAsync();using var c=new CancellationTokenSource(timeout);try{await p.WaitForExitAsync(c.Token);}catch{try{p.Kill(true);}catch{}throw new TimeoutException($"{Path.GetFileName(exe)} timed out");}var text=await o+await e;Log(text.Trim().Length==0?$"Exit code {p.ExitCode}":text.Trim());return(p.ExitCode,text);}
    async Task RefreshAvds(){sdk??=FindSdk();if(sdk is null){Log("Android SDK not found.");return;}var old=avds.SelectedItem?.ToString();var r=await Exec(Emu,"-list-avds");avds.Items.Clear();foreach(var s in r.Item2.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries))avds.Items.Add(s.Trim());if(old!=null&&avds.Items.Contains(old))avds.SelectedItem=old;if(avds.SelectedIndex<0&&avds.Items.Count>0)avds.SelectedIndex=0;}
    async Task CreateAvd(){if(sdk is null)throw new Exception("SDK not detected.");await Exec(AvdManager,"create avd -n DroidX13_API_33 -k \"system-images;android-33;google_apis;x86_64\" -d pixel_6 --force");await RefreshAvds();}
    async Task DeleteAvd(){if(avds.SelectedItem is not string n)return;if(MessageBox.Show($"Delete {n}?","Confirm",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;await Exec(AvdManager,$"delete avd -n \"{n}\"");await RefreshAvds();}
    async Task StartEmulator(){if(sdk is null||avds.SelectedItem is not string n)throw new Exception("Select an AVD first.");if(!Regex.IsMatch(resolution.Text,@"^\d{3,5}x\d{3,5}$"))throw new Exception("Resolution must be like 1080x1920.");if(emulator is {HasExited:false}){Log("Emulator is already running.");return;}var args=$"-avd \"{n}\" -no-boot-anim -gpu auto -cores {(int)cores.Value} -memory {(int)memory.Value} -fps {(int)fps.Value} -skin {resolution.Text}";emulator=Process.Start(new ProcessStartInfo(Emu,args){UseShellExecute=false,CreateNoWindow=true});Log($"Launching {n}. FPS cap {fps.Value} is a request, not a guaranteed frame rate.");await Task.Delay(1000);}
    async Task StopEmulator(){if(sdk is null)return;await Exec(Adb,"emu kill",15000);if(emulator is {HasExited:false})try{await emulator.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(8));}catch{try{emulator.Kill(true);}catch{}}}
    async Task InstallApk(){if(sdk is null)throw new Exception("SDK not detected.");using var d=new OpenFileDialog{Filter="APK files (*.apk)|*.apk"};if(d.ShowDialog()==DialogResult.OK)await Exec(Adb,$"install -r \"{d.FileName}\"",300000);}
    async Task RunAdb(){if(sdk is null)throw new Exception("SDK not detected.");var s=command.Text.Trim();if(s.Length==0)return;if(s.IndexOfAny(new[]{'&','|',';','>','<'})>=0)throw new Exception("Shell operators are not allowed.");await Exec(Adb,s);}
}