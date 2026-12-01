using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]
[assembly: System.Reflection.AssemblyTitle("HKG Departures")]
[assembly: System.Reflection.AssemblyDescription("Hong Kong International Airport departure board")]
[assembly: System.Reflection.AssemblyVersion("1.5.5.0")]

namespace HkgDepartures
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new DepartureWindow());
        }
    }

    internal class DepartureWindow : Form
    {
        private readonly AirportFeed feed = new AirportFeed();
        private readonly CancellationTokenSource closing = new CancellationTokenSource();
        private readonly BoardView board = new BoardView { Dock = DockStyle.Fill };
        private readonly StatusStrip footer = new StatusStrip { SizingGrip = true, Dock = DockStyle.Bottom };
        private readonly ToolStripStatusLabel connection = new ToolStripStatusLabel { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
        private readonly ToolStripStatusLabel clock = new ToolStripStatusLabel();
        private readonly ToolStripDropDownButton controls = new ToolStripDropDownButton("選項");
        private readonly ToolStripMenuItem refreshItem = new ToolStripMenuItem();
        private readonly ToolStripMenuItem nextItem = new ToolStripMenuItem();
        private readonly ToolStripMenuItem previousItem = new ToolStripMenuItem();
        private readonly ToolStripMenuItem pauseItem = new ToolStripMenuItem();
        private readonly ToolStripMenuItem languageItem = new ToolStripMenuItem();
        private readonly ToolStripMenuItem panelCountItem = new ToolStripMenuItem();
        private readonly ToolStripMenuItem[] panelOptions = new ToolStripMenuItem[4];
        private readonly ToolStripMenuItem pinItem = new ToolStripMenuItem();
        private readonly ToolStripMenuItem fullScreenItem = new ToolStripMenuItem();
        private readonly ContextMenuStrip menu = new ContextMenuStrip();
        private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 1000 };
        private List<Departure> departures = new List<Departure>();
        private List<List<BoardRow>> pages = new List<List<BoardRow>>();
        private DateTimeOffset nextRefresh = DateTimeOffset.MinValue;
        private DateTimeOffset nextPage = DateTimeOffset.MaxValue;
        private readonly AirportBoards.PlaybackCadence playback = new AirportBoards.PlaybackCadence();
        private DateTimeOffset? lastSuccess;
        private Rectangle normalBounds;
        private FormWindowState previousState;
        private int pageIndex;
        private int panelCount = 1;
        private bool refreshing;
        private bool refreshFailed;
        private bool paused;
        private bool fullScreen;
        private bool english;
        private bool stop;
        private bool screenSaver;

        public DepartureWindow()
        {
            Rectangle workArea = Screen.PrimaryScreen.WorkingArea;
            int height = Math.Min(790, (int)(workArea.Height * 0.92));
            MinimumSize = new Size(360, 470);
            ClientSize = new Size(Math.Max(370, (int)((height - 28) * BoardView.AspectForPanels(panelCount)) + 8), height);
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.Dpi;
            BackColor = board.BackColor;
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            KeyPreview = true;

            footer.BackColor = Color.FromArgb(22, 26, 45);
            footer.ForeColor = Color.FromArgb(211, 221, 241);
            footer.Font = new Font("Arial", 12f, FontStyle.Regular, GraphicsUnit.Point);
            menu.Font = new Font("Arial", 12f, FontStyle.Regular, GraphicsUnit.Point);
            footer.Padding = new Padding(10, 4, 10, 4);
            footer.Items.AddRange(new ToolStripItem[] { connection, clock, controls });
            AirportBoards.StatusFooterLayout.Attach(footer, connection, clock, controls);
            Controls.Add(board);
            Controls.Add(footer);

            refreshItem.Click += async (sender, args) => await RefreshAsync();
            nextItem.Click += (sender, args) => MovePage(1);
            previousItem.Click += (sender, args) => MovePage(-1);
            pauseItem.Click += (sender, args) => TogglePause();
            languageItem.Click += (sender, args) => ShowLanguage(!english);
            pinItem.Click += (sender, args) => TogglePin();
            fullScreenItem.Click += (sender, args) => ToggleFullScreen();
            controls.DropDown = menu;
            controls.DropDownDirection = ToolStripDropDownDirection.AboveLeft;
            for (int index = 0; index < panelOptions.Length; index++)
            {
                int count = index + 1;
                var option = new ToolStripMenuItem { ShortcutKeyDisplayString = "Ctrl+" + count };
                option.Click += (sender, args) => SetPanelCount(count);
                panelOptions[index] = option;
                panelCountItem.DropDownItems.Add(option);
            }
            menu.Items.AddRange(new ToolStripItem[] { refreshItem, previousItem, nextItem, pauseItem,
                new ToolStripSeparator(), panelCountItem, languageItem, pinItem, fullScreenItem });
            board.ContextMenuStrip = menu;
            board.DoubleClick += (sender, args) =>
            {
                if (!screenSaver)
                    ToggleFullScreen();
            };
            board.SizeChanged += (sender, args) => UpdateFooter();

            timer.Tick += async (sender, args) => await TickAsync();
            Shown += async (sender, args) =>
            {
                timer.Start();
                await RefreshAsync();
            };
            SetLabels();
            UpdateFooter();
        }

        protected void UseScreenSaverLayout()
        {
            screenSaver = true;
            fullScreen = true;
            panelCount = 3;
            footer.Hide();
            board.BackColor = Color.Black;
            board.ContextMenuStrip = null;
            RenderBoard();
        }

        private void SetLabels()
        {
            Text = english ? "Hong Kong Airport Departures" : "香港國際機場 · 離港航班";
            controls.Text = english ? "Options" : "選項";
            controls.AccessibleName = controls.Text;
            refreshItem.Text = english ? "Refresh now" : "立即更新";
            nextItem.Text = english ? "Next page" : "下一頁";
            previousItem.Text = english ? "Previous page" : "上一頁";
            pauseItem.Text = english ? "Pause page rotation" : "暫停自動翻頁";
            languageItem.Text = english ? "繁體中文" : "English";
            panelCountItem.Text = english ? "Panels side by side" : "並排顯示";
            for (int index = 0; index < panelOptions.Length; index++)
                panelOptions[index].Text = (index + 1) + (english ? (index == 0 ? " panel" : " panels") : " 屏");
            pinItem.Text = english ? "Always on top" : "視窗置頂";
            fullScreenItem.Text = english ? "Full screen" : "全螢幕";
            refreshItem.ShortcutKeyDisplayString = "F5";
            previousItem.ShortcutKeyDisplayString = "←";
            nextItem.ShortcutKeyDisplayString = "→";
            pauseItem.ShortcutKeyDisplayString = "Space";
            fullScreenItem.ShortcutKeyDisplayString = "F11";
        }

        private void RemoveExpiredDepartures()
        {
            DateTime now = SourceTime();
            foreach (var group in new[] { pages })
                foreach (var page in group)
                    foreach (var row in page)
                        if (row.Flight != null && AirportBoards.FlightDisplayRules.HideDeparted(row.Flight.Scheduled, now, row.Flight.Status, row.Flight.EnglishStatus))
                        {
                            UpdatePages(); RenderBoard(); return;
                        }
        }
        private async Task TickAsync()
        {
            RemoveExpiredDepartures();
            UpdateFooter();
            DateTimeOffset now = DateTimeOffset.UtcNow;
            if (!paused && playback.Active)
                playback.Tick(now, pages.Count > 0, TimeSpan.FromSeconds(12), 2, () => MovePage(1), () => ShowLanguage(!english));
            else if (!paused && now >= nextPage)
            {
                if (english)
                    MovePage(1);
                else
                    ShowLanguage(true);
            }
            if (!refreshing && now >= nextRefresh)
                await RefreshAsync();
        }

        private Func<DateTime> integratedClock = null;
        private Func<CancellationToken, Task<List<Departure>>> integratedRead = null;
        private DateTime SourceTime() { return integratedClock == null ? AirportFeed.HongKongTime() : integratedClock(); }

        private async Task RefreshAsync()
        {
            if (refreshing || stop)
                return;

            refreshing = true;
            UpdateFooter();
            try
            {
                List<Departure> updated = integratedRead == null ? await feed.ReadAsync(closing.Token) : await integratedRead(closing.Token);
                if (stop)
                    return;

                departures = updated;
                lastSuccess = DateTimeOffset.UtcNow;
                refreshFailed = false;
                nextRefresh = lastSuccess.Value.AddMinutes(1);
            }
            catch (HttpRequestException) { MarkRefreshFailed(); }
            catch (OperationCanceledException) { MarkRefreshFailed(); }
            catch (IOException) { MarkRefreshFailed(); }
            catch (InvalidOperationException) { MarkRefreshFailed(); }
            catch (ArgumentException) { MarkRefreshFailed(); }
            finally
            {
                refreshing = false;
                if (!stop)
                {
                    if (!refreshFailed && (pages.Count == 0 || paused))
                        UpdatePages();
                    RenderBoard();
                }
            }
        }

        private void MarkRefreshFailed()
        {
            if (stop)
                return;

            refreshFailed = true;
            nextRefresh = DateTimeOffset.UtcNow.AddSeconds(30);
        }

        private void UpdatePages()
        {
            pages = DepartureBoard.Pages(departures, SourceTime(), panelCount, integratedRead != null);
            int step = panelCount;
            pageIndex = Math.Min(pageIndex / step, Math.Max(0, pages.Count - 1) / step) * step;
            if (pages.Count == 0)
                nextPage = DateTimeOffset.MaxValue;
            else if (nextPage == DateTimeOffset.MaxValue)
                nextPage = DateTimeOffset.UtcNow.AddSeconds(12);
        }

        protected void RenderBoard()
        {
            string notice = english ? "No upcoming departures" : "暫無即將離港航班";
            if (refreshFailed)
                notice = screenSaver
                    ? (english ? "Flight data unavailable. Retrying automatically." : "未能載入航班，稍後自動重試。")
                    : (english ? "Flight data unavailable. Press F5 to retry." : "未能載入航班。按 F5 重試。");
            else if (!lastSuccess.HasValue)
                notice = english ? "Loading departures…" : "正在載入離港航班…";

            string offline = "";
            if (fullScreen && refreshFailed && lastSuccess.HasValue)
            {
                offline = (english ? "Offline · Last update " : "離線 · 上次更新 ") +
                    lastSuccess.Value.ToOffset(TimeSpan.FromHours(8)).ToString("HH:mm:ss", CultureInfo.InvariantCulture) + " HKT";
            }
            long now = BoardView.AnimationTime;
            PresentBoard(view => view.ShowPages(pages, pageIndex, panelCount, english, fullScreen, notice, offline, now));
            UpdateFooter();
        }

        protected virtual void PresentBoard(Action<BoardView> present)
        {
            present(board);
        }

        private void UpdateFooter()
        {
            string status;
            if (refreshFailed)
                status = lastSuccess.HasValue ? (english ? "Offline · Last data" : "離線 · 上次資料") :
                    (english ? "Offline" : "離線");
            else if (lastSuccess.HasValue)
                status = english ? "Updated" : "更新";
            else
                status = english ? "Connecting…" : "連線中…";

            if (lastSuccess.HasValue)
                status += " " + lastSuccess.Value.ToOffset(TimeSpan.FromHours(8)).ToString("HH:mm:ss", CultureInfo.InvariantCulture);

            int step = panelCount;
            bool canTurn = pages.Count > step;
            if (canTurn && paused)
                status += english ? "  ·  Paused" : "  ·  暫停";

            connection.Text = status;
            connection.ForeColor = refreshFailed ? Color.FromArgb(255, 200, 133) : footer.ForeColor;
            clock.Tag = SourceTime().ToString("HH:mm", CultureInfo.InvariantCulture) + " HKT";
            clock.Text = (string)clock.Tag;
            refreshItem.Enabled = !refreshing;
            previousItem.Enabled = nextItem.Enabled = canTurn;
            pauseItem.Checked = paused;
            pinItem.Checked = TopMost;
            fullScreenItem.Checked = fullScreen;
            for (int index = 0; index < panelOptions.Length; index++)
                panelOptions[index].Checked = panelCount == index + 1;
        }

        internal void ConfigurePlayback(int pageSeconds, int languageSeconds)
        {
            playback.Configure(pageSeconds, languageSeconds);
            nextPage = pages.Count > 0 ? DateTimeOffset.UtcNow.Add(TimeSpan.FromSeconds(12)) : DateTimeOffset.MaxValue;
        }

        private void MovePage(int direction)
        {
            if (!refreshFailed && lastSuccess.HasValue)
                UpdatePages();
            int step = panelCount;
            int groupCount = Math.Max(1, (pages.Count + step - 1) / step);
            int nextGroup = (pageIndex / step + direction + groupCount) % groupCount;
            pageIndex = nextGroup * step;
            if (playback.Active)
            {
                playback.ResetPage();
                RenderBoard();
            }
            else ShowLanguage(false);
        }

        private void SetPanelCount(int count)
        {
            if (panelCount == count)
                return;

            panelCount = count;
            pageIndex = pageIndex / count * count;
            if (lastSuccess.HasValue)
                UpdatePages();
            if (!fullScreen && WindowState == FormWindowState.Normal)
                FitWindowToPanels();
            RenderBoard();
        }

        private void FitWindowToPanels()
        {
            Rectangle area = Screen.FromControl(this).WorkingArea;
            int nonClientWidth = Width - ClientSize.Width;
            int desiredWidth = (int)(Math.Max(board.Height, 1) * BoardView.AspectForPanels(panelCount)) + 8;
            int width = Math.Max(MinimumSize.Width, Math.Min(area.Width, desiredWidth + nonClientWidth));
            int x = Math.Max(area.Left, Math.Min(Left, area.Right - width));
            SetBounds(x, Top, width, Height);
        }

        private void TogglePause()
        {
            paused = !paused;
            playback.Reset();
            nextPage = DateTimeOffset.UtcNow.AddSeconds(12);
            UpdateFooter();
        }

        private void TogglePin()
        {
            TopMost = !TopMost;
            UpdateFooter();
        }

        private void ShowLanguage(bool inEnglish)
        {
            english = inEnglish;
            playback.ResetLanguage();
            if (pages.Count > 0)
                nextPage = DateTimeOffset.UtcNow.AddSeconds(12);
            SetLabels();
            RenderBoard();
        }

        private void ToggleFullScreen()
        {
            fullScreen = !fullScreen;
            if (fullScreen)
            {
                Screen screen = Screen.FromControl(this);
                previousState = WindowState;
                normalBounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
                WindowState = FormWindowState.Normal;
                FormBorderStyle = FormBorderStyle.None;
                footer.Hide();
                Bounds = screen.Bounds;
            }
            else
            {
                FormBorderStyle = FormBorderStyle.Sizable;
                Bounds = normalBounds;
                WindowState = previousState;
                footer.Show();
                if (WindowState == FormWindowState.Normal)
                    FitWindowToPanels();
            }
            pageIndex = 0;
            ShowLanguage(false);
        }

        protected override bool ProcessCmdKey(ref Message message, Keys keyData)
        {
            if (screenSaver)
                return base.ProcessCmdKey(ref message, keyData);

            switch (keyData)
            {
                case Keys.E: ShowLanguage(!english); return true;
                case Keys.F5: RefreshItemFromKeyboard(); return true;
                case Keys.F11: ToggleFullScreen(); return true;
                case Keys.Escape:
                    if (fullScreen) { ToggleFullScreen(); return true; }
                    break;
                case Keys.Space: TogglePause(); return true;
                case Keys.Control | Keys.D1: SetPanelCount(1); return true;
                case Keys.Control | Keys.D2: SetPanelCount(2); return true;
                case Keys.Control | Keys.D3: SetPanelCount(3); return true;
                case Keys.Control | Keys.D4: SetPanelCount(4); return true;
                case Keys.Right:
                case Keys.PageDown: MovePage(1); return true;
                case Keys.Left:
                case Keys.PageUp: MovePage(-1); return true;
            }
            return base.ProcessCmdKey(ref message, keyData);
        }

        private async void RefreshItemFromKeyboard()
        {
            await RefreshAsync();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            stop = true;
            timer.Dispose();
            closing.Cancel();
            feed.Dispose();
            closing.Dispose();
            menu.Dispose();
            base.OnFormClosed(e);
        }
    }
}
