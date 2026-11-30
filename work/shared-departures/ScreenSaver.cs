using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Forms;

#if PKX_SAVER
namespace PkxDepartures
#else
namespace HkgDepartures
#endif
{
    internal static class ScreenSaver
    {
#if PKX_SAVER
        internal const string Name = "PKX-Departures-HD";
        private const string Description = "每台显示器均显示完整的大兴机场 HD 国内出港航班板，并同步切换语言及页面。\n\n" +
            "请在 Windows 屏幕保护程序设置中调整等待时间。";
#else
        internal const string Name = "HKG Departures";
        private const string Description = "每台顯示器均顯示完整三屏航班板，並同步切換語言及頁面。\n\n" +
            "請在 Windows 螢幕保護程式設定中調整等待時間。";
#endif

        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            string[] option = args.Length == 0 ? new[] { "s" } : args[0].TrimStart('/', '-').Split(new[] { ':' }, 2);
            string value = option.Length > 1 && option[1].Length > 0 ? option[1] : args.Length > 1 ? args[1] : "";
            switch (option[0].ToLowerInvariant())
            {
                case "s":
                    Application.Run(new ScreenSaverWindow(IntPtr.Zero));
                    break;
                case "p":
                    IntPtr preview = WindowHandle(value);
                    if (preview != IntPtr.Zero)
                        RunPreview(preview);
                    break;
                case "c":
                    MessageBox.Show(Description, Name, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    break;
            }
        }

        private static void RunPreview(IntPtr host)
        {
            IntPtr previous = IntPtr.Zero;
            try
            {
                previous = SetThreadDpiAwarenessContext(GetWindowDpiAwarenessContext(host));
            }
            catch (EntryPointNotFoundException) { }

            try { Application.Run(new ScreenSaverWindow(host)); }
            finally
            {
                if (previous != IntPtr.Zero)
                    SetThreadDpiAwarenessContext(previous);
            }
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetWindowDpiAwarenessContext(IntPtr hwnd);

        [DllImport("user32.dll")]
        private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);

        private static IntPtr WindowHandle(string value)
        {
            ulong handle;
            NumberStyles style = NumberStyles.Integer;
            if (value.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            {
                value = value.Substring(2);
                style = NumberStyles.AllowHexSpecifier;
            }
            if (!ulong.TryParse(value, style, CultureInfo.InvariantCulture, out handle) ||
                (IntPtr.Size == 4 && handle > uint.MaxValue))
                return IntPtr.Zero;

            IntPtr hwnd = IntPtr.Size == 4 ? new IntPtr(unchecked((int)handle)) : new IntPtr(unchecked((long)handle));
            return ScreenSaverWindow.IsWindow(hwnd) ? hwnd : IntPtr.Zero;
        }
    }

    internal sealed class ScreenSaverWindow : DepartureWindow, IMessageFilter
    {
        private const int WsChild = 0x40000000;
        private const int WsPopup = unchecked((int)0x80000000);
        private const int WmDisplayChange = 0x007E;
        private const int WmDpiChanged = 0x02E0;
        private const int WmKeyDown = 0x0100;
        private const int WmSysKeyDown = 0x0104;
        private const int WmLeftButtonDown = 0x0201;
        private const int WmRightButtonDown = 0x0204;
        private const int WmMiddleButtonDown = 0x0207;
        private const int WmMouseWheel = 0x020A;
        private const int WmExtraButtonDown = 0x020B;
        private const int WmHorizontalWheel = 0x020E;
        private const int MouseThreshold = 6;
        private readonly IntPtr previewHost;
        private readonly Timer monitor = new Timer { Interval = 125 };
        private readonly Dictionary<IntPtr, MonitorWindow> extraWindows = new Dictionary<IntPtr, MonitorWindow>();
        private Point initialCursor;
        private bool cursorHidden;
        private bool displayChanged;
        private int checksUntilDisplayScan;

        public ScreenSaverWindow(IntPtr previewHost)
        {
            this.previewHost = previewHost;
            UseScreenSaverLayout();
            BackColor = Color.Black;
            AutoScaleMode = AutoScaleMode.None;
            MinimumSize = Size.Empty;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;

            if (previewHost == IntPtr.Zero)
            {
                TopMost = true;
                Bounds = Screen.PrimaryScreen.Bounds;
            }
            else
            {
                TopLevel = false;
                FitPreview();
            }
            monitor.Tick += CheckWindow;
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams parameters = base.CreateParams;
                if (previewHost != IntPtr.Zero)
                {
                    parameters.Parent = previewHost;
                    parameters.Style = (parameters.Style & ~WsPopup) | WsChild;
                }
                return parameters;
            }
        }

        protected override void OnShown(EventArgs e)
        {
            if (previewHost == IntPtr.Zero)
            {
                FitDisplays();
                initialCursor = Cursor.Position;
                Cursor.Hide();
                cursorHidden = true;
                Application.AddMessageFilter(this);
            }
            monitor.Start();
            base.OnShown(e);
        }

        public bool PreFilterMessage(ref Message message)
        {
            switch (message.Msg)
            {
                case WmKeyDown:
                case WmSysKeyDown:
                case WmLeftButtonDown:
                case WmRightButtonDown:
                case WmMiddleButtonDown:
                case WmMouseWheel:
                case WmExtraButtonDown:
                case WmHorizontalWheel:
                    Close();
                    return true;
                default:
                    return false;
            }
        }

        private void CheckWindow(object sender, EventArgs args)
        {
            if (previewHost != IntPtr.Zero)
            {
                if (!FitPreview())
                    Close();
                return;
            }

            if (displayChanged || --checksUntilDisplayScan <= 0)
            {
                displayChanged = false;
                checksUntilDisplayScan = 8;
                FitDisplays();
            }
            Point cursor = Cursor.Position;
            if (Math.Abs(cursor.X - initialCursor.X) >= MouseThreshold ||
                Math.Abs(cursor.Y - initialCursor.Y) >= MouseThreshold)
                Close();
        }

        protected override void WndProc(ref Message message)
        {
            if (previewHost == IntPtr.Zero && (message.Msg == WmDisplayChange || message.Msg == WmDpiChanged))
                displayChanged = true;
            if (previewHost == IntPtr.Zero && message.Msg == WmDpiChanged)
                return;
            base.WndProc(ref message);
        }

        private void FitDisplays()
        {
            var displays = new Dictionary<IntPtr, Rectangle>();
            Rectangle primary = Rectangle.Empty;
            EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero,
                delegate(IntPtr handle, IntPtr dc, ref NativeRectangle region, IntPtr data)
                {
                    var info = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
                    if (GetMonitorInfo(handle, ref info))
                    {
                        if ((info.Flags & 1) != 0)
                            primary = info.Monitor.Bounds;
                        else
                            displays.Add(handle, info.Monitor.Bounds);
                    }
                    return true;
                }, IntPtr.Zero);
            if (primary.IsEmpty)
                return;

            FitWindow(this, primary);
            foreach (IntPtr handle in new List<IntPtr>(extraWindows.Keys))
            {
                if (displays.ContainsKey(handle))
                    continue;
                extraWindows[handle].Dispose();
                extraWindows.Remove(handle);
            }

            bool added = false;
            foreach (KeyValuePair<IntPtr, Rectangle> display in displays)
            {
                MonitorWindow window;
                if (!extraWindows.TryGetValue(display.Key, out window))
                {
                    window = new MonitorWindow { Bounds = display.Value };
                    extraWindows.Add(display.Key, window);
                    window.Show();
                    added = true;
                }
                FitWindow(window, display.Value);
            }
            if (added)
                RenderBoard();
        }

        protected override void PresentBoard(Action<BoardView> present)
        {
            base.PresentBoard(present);
            foreach (MonitorWindow window in extraWindows.Values)
                present(window.Board);
        }

        private static void FitWindow(Form window, Rectangle area)
        {
            NativeRectangle current;
            if (!GetWindowRect(window.Handle, out current) || current.Bounds != area)
                SetWindowPos(window.Handle, IntPtr.Zero, area.X, area.Y, area.Width, area.Height, 0x0014);
        }

        private bool FitPreview()
        {
            NativeRectangle rectangle;
            if (!GetClientRect(previewHost, out rectangle))
                return false;

            var target = Rectangle.FromLTRB(rectangle.Left, rectangle.Top, rectangle.Right, rectangle.Bottom);
            if (Bounds != target)
                Bounds = target;
            return true;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (monitor != null)
                    monitor.Dispose();
                foreach (MonitorWindow window in extraWindows.Values)
                    window.Dispose();
                extraWindows.Clear();
                if (cursorHidden)
                {
                    Application.RemoveMessageFilter(this);
                    Cursor.Show();
                    cursorHidden = false;
                }
            }
            base.Dispose(disposing);
        }

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool IsWindow(IntPtr hwnd);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetClientRect(IntPtr hwnd, out NativeRectangle rectangle);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetWindowRect(IntPtr hwnd, out NativeRectangle rectangle);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);

        private delegate bool MonitorCallback(IntPtr handle, IntPtr dc, ref NativeRectangle region, IntPtr data);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorCallback callback, IntPtr data);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetMonitorInfo(IntPtr handle, ref MonitorInfo info);

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRectangle
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
            public Rectangle Bounds { get { return Rectangle.FromLTRB(Left, Top, Right, Bottom); } }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MonitorInfo
        {
            public int Size;
            public NativeRectangle Monitor;
            public NativeRectangle WorkArea;
            public uint Flags;
        }

        private sealed class MonitorWindow : Form
        {
            public readonly BoardView Board = new BoardView { Dock = DockStyle.Fill, BackColor = Color.Black };

            public MonitorWindow()
            {
                FormBorderStyle = FormBorderStyle.None;
                StartPosition = FormStartPosition.Manual;
                ShowInTaskbar = false;
                TopMost = true;
                AutoScaleMode = AutoScaleMode.None;
                Text = ScreenSaver.Name;
                Controls.Add(Board);
            }

            protected override bool ShowWithoutActivation { get { return true; } }

            protected override void WndProc(ref Message message)
            {
                if (message.Msg != WmDpiChanged)
                    base.WndProc(ref message);
            }
        }
    }
}
