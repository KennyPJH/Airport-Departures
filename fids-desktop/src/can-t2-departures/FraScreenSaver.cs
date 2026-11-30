using System;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace PkxDepartures
{
    internal static class FraScreenSaver
    {
        private const int DefaultWindowHours = 4;
        private const string OptionsKey = @"Software\FIDS Desktop\ScreenSaver";
        private const string SecondarySourceValue = "SecondaryItamiSource";
        private const string DisplayValuePrefix = "Display:";
        private const string SettingsValuePrefix = "DisplaySettings:";

        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            var mode = (args.Length == 0 ? "/c" : args[0]).Split(new[] { ':' }, 2);
            switch (mode[0].ToLowerInvariant())
            {
                case "/s":
                case "-s":
                    RunFullScreen(args.Any(arg => arg.Equals("--demo", StringComparison.OrdinalIgnoreCase)));
                    break;
                case "/p":
                case "-p":
                    var handle = mode.Length > 1 ? mode[1] : args.ElementAtOrDefault(1);
                    long parent;
                    if (long.TryParse(handle, NumberStyles.Integer, CultureInfo.InvariantCulture, out parent) &&
                        parent > 0 && (IntPtr.Size == 8 || parent <= int.MaxValue) && IsWindow(new IntPtr(parent)))
                    {
                        using (var options = Registry.CurrentUser.OpenSubKey(OptionsKey))
                        using (var sources = new ItamiSources())
                        using (var preview = new SaverWindow(new IntPtr(parent), true, ReadDisplaySettings(options, Screen.PrimaryScreen, sources), sources))
                            Application.Run(preview);
                    }
                    break;
                case "/c":
                case "-c":
                    ShowSettings();
                    break;
                case "/watch":
                    WatchIdle();
                    break;
            }
        }

        private static DisplaySettings ReadDisplaySettings(RegistryKey options, Screen screen, ItamiSources sources)
        {
            if (options != null && screen != null)
            {
                var raw = options.GetValue(SettingsValuePrefix + screen.DeviceName) as string;
                var fields = (raw ?? "").Split('|');
                DisplayStyle style;
                DisplayLayout layout;
                int hours;
                FlapSource source;
                if (fields.Length == 4 && Enum.TryParse(fields[0], out style) && Enum.IsDefined(typeof(DisplayStyle), style) &&
                    (source = sources.Find(fields[1])) != null && int.TryParse(fields[2], out hours) &&
                    DisplaySettings.HourOptions.Contains(hours) && Enum.TryParse(fields[3], out layout) &&
                    Enum.IsDefined(typeof(DisplayLayout), layout))
                    return new DisplaySettings(style, source, hours, layout);

                var legacy = options.GetValue(DisplayValuePrefix + screen.DeviceName) as string ??
                    (screen.Primary ? "" : options.GetValue(SecondarySourceValue, "") as string ?? "");
                if (legacy == "XMN-native")
                    return new DisplaySettings(DisplayStyle.Xiamen, sources.Find("XMN"), DefaultWindowHours);
                var itamiSource = sources.Find(legacy == "HND" ? "HND-domestic" : legacy);
                if (itamiSource != null)
                    return new DisplaySettings(DisplayStyle.Itami, itamiSource, DefaultWindowHours);
            }
            return new DisplaySettings(DisplayStyle.Frankfurt, sources.Find("FRA T1"), DefaultWindowHours);
        }

        private static string StoreDisplaySettings(DisplaySettings settings)
        {
            return string.Join("|", settings.Style.ToString(), settings.Source.Id,
                settings.Hours.ToString(CultureInfo.InvariantCulture), settings.Layout.ToString());
        }

        private static string DisplayLabel(Screen screen)
        {
            return string.Format("{0}{1}  ·  {2} × {3}", screen.Primary ? "主屏 · " : "",
                screen.DeviceName.TrimStart('\\', '.'), screen.Bounds.Width, screen.Bounds.Height);
        }

        private static void ShowSettings()
        {
            var screens = Screen.AllScreens.OrderByDescending(screen => screen.Primary).ThenBy(screen => screen.DeviceName).ToArray();
            if (screens.Length == 0) return;
            var logicalSize = new Size(530, 255);
            using (var sources = new ItamiSources())
            using (var font = new Font("Microsoft YaHei UI", 9f))
            using (var dialog = new Form
            {
                Text = "FIDS 屏幕保护程序设置", Font = font,
                AutoScaleDimensions = new SizeF(96, 96), AutoScaleMode = AutoScaleMode.Dpi,
                ClientSize = logicalSize, FormBorderStyle = FormBorderStyle.FixedDialog,
                StartPosition = FormStartPosition.CenterScreen, MaximizeBox = false, MinimizeBox = false
            })
            {
                var choices = sources.Options;
                var saved = new DisplaySettings[screens.Length];
                var tabs = new TabControl { Dock = DockStyle.Fill, Multiline = true };
                using (var key = Registry.CurrentUser.OpenSubKey(OptionsKey))
                {
                    for (int i = 0; i < screens.Length; i++)
                    {
                        var profile = ReadDisplaySettings(key, screens[i], sources);
                        saved[i] = profile;
                        tabs.TabPages.Add(CreateDisplayTab(DisplayLabel(screens[i]), profile, choices));
                    }
                }
                var buttons = new FlowLayoutPanel
                {
                    Dock = DockStyle.Bottom, AutoSize = true, WrapContents = false,
                    FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(8)
                };
                var ok = new Button { Text = "确定", DialogResult = DialogResult.OK, AutoSize = true };
                var cancel = new Button { Text = "取消", DialogResult = DialogResult.Cancel, AutoSize = true };
                buttons.Controls.AddRange(new Control[] { cancel, ok });
                dialog.Controls.Add(tabs);
                dialog.Controls.Add(buttons);
                dialog.AcceptButton = ok;
                dialog.CancelButton = cancel;
                if (dialog.ShowDialog() != DialogResult.OK) return;
                using (var key = Registry.CurrentUser.CreateSubKey(OptionsKey))
                    for (int i = 0; i < screens.Length; i++)
                        key.SetValue(SettingsValuePrefix + screens[i].DeviceName, StoreDisplaySettings(saved[i]));
            }
        }

        private static TabPage CreateDisplayTab(string name, DisplaySettings profile, FlapSource[] choices)
        {
            var tab = new TabPage(name);
            var table = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(14, 13, 14, 6) };
            table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            var style = AddChoice(table, "UI 版式", DisplaySettings.StyleLabels, 0);
            var source = AddChoice(table, "数据源", choices.Select(choice => choice.Label).ToArray(), 1);
            var hours = AddChoice(table, "时间窗", DisplaySettings.HourOptions.Select(value => value + " 小时").ToArray(), 2);
            var layout = AddChoice(table, "屏幕布局", new string[0], 3);
            DisplayLayout[] available = new DisplayLayout[0];
            bool reloadingLayout = false;
            Action updateLayout = () =>
            {
                reloadingLayout = true;
                available = Enum.GetValues(typeof(DisplayLayout)).Cast<DisplayLayout>()
                    .Where(value => DisplaySettings.Supports(profile.Style, value)).ToArray();
                layout.Items.Clear();
                layout.Items.AddRange(available.Select(value => DisplaySettings.LayoutLabels[(int)value]).ToArray());
                layout.SelectedIndex = Array.IndexOf(available, profile.EffectiveLayout);
                reloadingLayout = false;
            };
            style.SelectedIndex = (int)profile.Style;
            source.SelectedIndex = Array.FindIndex(choices, option => option.Id == profile.Source.Id);
            hours.SelectedIndex = Array.IndexOf(DisplaySettings.HourOptions, profile.Hours);
            updateLayout();
            style.SelectedIndexChanged += (sender, args) =>
            {
                profile.Style = (DisplayStyle)style.SelectedIndex;
                string defaultSource = DisplaySettings.DefaultSourceId(profile.Style);
                source.SelectedIndex = Array.FindIndex(choices, option => option.Id == defaultSource);
                updateLayout();
            };
            source.SelectedIndexChanged += (sender, args) =>
            {
                if (source.SelectedIndex >= 0) profile.Source = choices[source.SelectedIndex];
            };
            hours.SelectedIndexChanged += (sender, args) => profile.Hours = DisplaySettings.HourOptions[hours.SelectedIndex];
            layout.SelectedIndexChanged += (sender, args) =>
            {
                if (!reloadingLayout && layout.SelectedIndex >= 0) profile.Layout = available[layout.SelectedIndex];
            };
            tab.Controls.Add(table);
            return tab;
        }

        private static ComboBox AddChoice(TableLayoutPanel table, string title, string[] values, int row)
        {
            table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var combo = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Top, AccessibleName = title,
                Margin = new Padding(5, 0, 0, 8)
            };
            combo.Items.AddRange(values);
            table.Controls.Add(new Label { Text = title, AutoSize = true, Anchor = AnchorStyles.Left }, 0, row);
            table.Controls.Add(combo, 1, row);
            return combo;
        }

        private static void WatchIdle()
        {
            bool ownsGuard;
            using (var guard = new System.Threading.Mutex(true, "Local\\FIDS-FRA-IdleWatcher", out ownsGuard))
            using (var timer = new Timer { Interval = 1500 })
            {
                if (!ownsGuard) return;
                uint? lastLaunch = null;
                timer.Tick += (sender, args) =>
                {
                    using (var key = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop"))
                    {
                        if (key == null || !SelectedScreenSaver(key.GetValue("SCRNSAVE.EXE") as string) ||
                            Convert.ToString(key.GetValue("ScreenSaveActive")) != "1")
                        {
                            Application.ExitThread();
                            return;
                        }
                    }
                    if (!HasAcPower()) { lastLaunch = null; return; }
                    int timeout, secure, running;
                    var input = new LastInput { Size = (uint)Marshal.SizeOf(typeof(LastInput)) };
                    if (!GetLastInputInfo(ref input) || lastLaunch == input.Tick ||
                        !SystemParametersInfo(0x0e, 0, out timeout, 0) || timeout < 1 ||
                        unchecked((uint)Environment.TickCount - input.Tick) < timeout * 1000L ||
                        !SystemParametersInfo(0x76, 0, out secure, 0) || secure != 0 ||
                        !SystemParametersInfo(0x72, 0, out running, 0) || running != 0 || !OnUserDesktop()) return;
                    lastLaunch = input.Tick;
                    var launch = new ProcessStartInfo(Application.ExecutablePath, "/s") { UseShellExecute = false };
                    using (Process.Start(launch)) { }
                };
                timer.Start();
                Application.Run();
            }
        }

        private static bool SelectedScreenSaver(string registeredPath)
        {
            if (string.IsNullOrWhiteSpace(registeredPath)) return false;
            string currentPath = Application.ExecutablePath;
            if (string.Equals(registeredPath, currentPath, StringComparison.OrdinalIgnoreCase)) return true;
            // Windows may rewrite the selected executable as an 8.3 path when settings are applied.
            var registered = new StringBuilder(1024);
            var current = new StringBuilder(1024);
            uint registeredLength = GetLongPathName(registeredPath, registered, (uint)registered.Capacity);
            uint currentLength = GetLongPathName(currentPath, current, (uint)current.Capacity);
            return registeredLength > 0 && registeredLength < registered.Capacity &&
                currentLength > 0 && currentLength < current.Capacity &&
                string.Equals(registered.ToString(), current.ToString(), StringComparison.OrdinalIgnoreCase);
        }

        private static bool OnUserDesktop()
        {
            IntPtr desktop = OpenInputDesktop(0, false, 1);
            if (desktop == IntPtr.Zero) return false;
            try
            {
                var name = new StringBuilder(64);
                int needed;
                return GetUserObjectInformation(desktop, 2, name, name.Capacity * 2, out needed) &&
                    string.Equals(name.ToString(), "Default", StringComparison.OrdinalIgnoreCase);
            }
            finally { CloseDesktop(desktop); }
        }

        private static void RunFullScreen(bool demo)
        {
            if (!HasAcPower()) return;
            bool ownsGuard;
            using (var guard = new System.Threading.Mutex(true, "Local\\FIDS-FRA-Display", out ownsGuard))
            using (var sources = new ItamiSources(true))
            using (var options = Registry.CurrentUser.OpenSubKey(OptionsKey))
            using (var stop = new Timer { Interval = 125 })
            {
                if (!ownsGuard) return;
                var screens = Screen.AllScreens.OrderBy(screen => screen.Primary).ToArray();
                var windows = screens.Select(screen => CreateFullScreenWindow(screen, demo,
                    ReadDisplaySettings(options, screen, sources), sources)).ToArray();
                if (windows.Length == 0) return;
                var main = windows[windows.Length - 1];
                var input = new ExitOnInput(main);
                Point start = Cursor.Position;
                stop.Tick += (sender, args) =>
                {
                    var cursor = Cursor.Position;
                    if (!HasAcPower() || Math.Abs(cursor.X - start.X) >= 6 || Math.Abs(cursor.Y - start.Y) >= 6)
                        main.Close();
                };
                Application.AddMessageFilter(input);
                Cursor.Hide();
                try
                {
                    foreach (var window in windows.Take(windows.Length - 1)) window.Show();
                    main.Shown += (sender, args) => { start = Cursor.Position; stop.Start(); };
                    Application.Run(main);
                }
                finally
                {
                    Cursor.Show();
                    Application.RemoveMessageFilter(input);
                    foreach (var window in windows) window.Dispose();
                }
            }
        }

        private static SaverWindow CreateFullScreenWindow(Screen screen, bool demo, DisplaySettings settings, ItamiSources sources)
        {
            return new SaverWindow(IntPtr.Zero, demo, settings, sources) { Bounds = screen.Bounds };
        }

        private static bool HasAcPower()
        {
            return SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Online;
        }

        private sealed class SaverWindow : Form
        {
            private readonly IntPtr previewParent;
            private readonly DepartureWindow display;
            private readonly Timer previewTimer;

            internal SaverWindow(IntPtr previewParent, bool demo, DisplaySettings settings, ItamiSources sources)
            {
                this.previewParent = previewParent;
                Text = "FIDS · " + settings.Source.Code;
                FormBorderStyle = FormBorderStyle.None;
                StartPosition = FormStartPosition.Manual;
                ShowInTaskbar = false;
                TopMost = previewParent == IntPtr.Zero;
                display = new DepartureWindow(sources);
                display.ConfigureScreenSaver(settings, demo);
                Controls.Add(display);
                if (previewParent != IntPtr.Zero)
                {
                    previewTimer = new Timer { Interval = 125 };
                    previewTimer.Tick += (sender, args) => { if (!FitPreview()) Close(); };
                }
                Shown += (sender, args) =>
                {
                    if (previewParent != IntPtr.Zero)
                    {
                        const int windowStyle = -16;
                        const int child = 0x40000000;
                        const int popup = unchecked((int)0x80000000);
                        SetWindowLong(Handle, windowStyle, (GetWindowLong(Handle, windowStyle) & ~popup) | child);
                        SetParent(Handle, previewParent);
                        if (GetParent(Handle) != previewParent || !FitPreview()) { Close(); return; }
                        previewTimer.Start();
                    }
                    display.Show();
                };
            }

            protected override bool ShowWithoutActivation { get { return previewParent != IntPtr.Zero; } }

            private bool FitPreview()
            {
                Rect client;
                if (!GetClientRect(previewParent, out client)) return false;
                var size = new Size(Math.Max(1, client.Right), Math.Max(1, client.Bottom));
                if (Location != Point.Empty || Size != size) SetBounds(0, 0, size.Width, size.Height);
                return true;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing && previewTimer != null) previewTimer.Dispose();
                base.Dispose(disposing);
            }
        }

        private sealed class ExitOnInput : IMessageFilter
        {
            private readonly Form window;
            internal ExitOnInput(Form window) { this.window = window; }

            public bool PreFilterMessage(ref Message message)
            {
                switch (message.Msg)
                {
                    case 0x0100: // WM_KEYDOWN
                    case 0x0104: // WM_SYSKEYDOWN
                    case 0x0201: // WM_LBUTTONDOWN
                    case 0x0204: // WM_RBUTTONDOWN
                    case 0x0207: // WM_MBUTTONDOWN
                    case 0x020A: // WM_MOUSEWHEEL
                    case 0x020B: // WM_XBUTTONDOWN
                    case 0x020E: // WM_MOUSEHWHEEL
                    case 0x0246: // WM_POINTERDOWN
                        window.Close();
                        return true;
                    default:
                        return false;
                }
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Rect
        {
            public int Left, Top, Right, Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct LastInput
        {
            public uint Size, Tick;
        }

        [DllImport("user32.dll")]
        private static extern bool IsWindow(IntPtr handle);

        [DllImport("user32.dll")]
        private static extern uint GetDpiForWindow(IntPtr handle);

        [DllImport("user32.dll")]
        private static extern bool GetClientRect(IntPtr handle, out Rect client);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
        private static extern int GetWindowLong(IntPtr handle, int index);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
        private static extern int SetWindowLong(IntPtr handle, int index, int value);

        [DllImport("user32.dll")]
        private static extern IntPtr SetParent(IntPtr child, IntPtr parent);

        [DllImport("user32.dll")]
        private static extern IntPtr GetParent(IntPtr child);

        [DllImport("user32.dll")]
        private static extern bool GetLastInputInfo(ref LastInput input);

        [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
        private static extern bool SystemParametersInfo(uint action, uint parameter, out int value, uint flags);

        [DllImport("user32.dll")]
        private static extern IntPtr OpenInputDesktop(uint flags, bool inherit, uint access);

        [DllImport("user32.dll", EntryPoint = "GetUserObjectInformationW", CharSet = CharSet.Unicode)]
        private static extern bool GetUserObjectInformation(IntPtr handle, int index, StringBuilder value, int length, out int needed);

        [DllImport("user32.dll")]
        private static extern bool CloseDesktop(IntPtr desktop);

        [DllImport("kernel32.dll", EntryPoint = "GetLongPathNameW", CharSet = CharSet.Unicode)]
        private static extern uint GetLongPathName(string path, StringBuilder buffer, uint length);
    }
}
