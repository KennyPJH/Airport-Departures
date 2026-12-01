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
#if PEK_HD
[assembly: System.Reflection.AssemblyTitle("PEK T3 Departures")]
[assembly: System.Reflection.AssemblyVersion("1.2.12.0")]
#else
[assembly: System.Reflection.AssemblyTitle("PEK T3 Departures")]
[assembly: System.Reflection.AssemblyVersion("1.2.12.0")]
#endif
[assembly: System.Reflection.AssemblyDescription("Beijing Capital T3 International Airport departure board")]

namespace PekDepartures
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
        private readonly ToolStripDropDownButton controls = new ToolStripDropDownButton("选项");
        private readonly ToolStripMenuItem domesticItem = new ToolStripMenuItem();
        private readonly ToolStripMenuItem internationalItem = new ToolStripMenuItem();
        private readonly ToolStripMenuItem bothItem = new ToolStripMenuItem();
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
        private List<List<BoardRow>> domesticPages = new List<List<BoardRow>>();
        private List<List<BoardRow>> internationalPages = new List<List<BoardRow>>();
        private DateTimeOffset nextRefresh = DateTimeOffset.MinValue;
        private DateTimeOffset nextPage = DateTimeOffset.MaxValue;
        private readonly AirportBoards.PlaybackCadence playback = new AirportBoards.PlaybackCadence();
        private DateTimeOffset? lastSuccess;
        private int consecutiveFailures;
        private bool initialUpdatePending = true;
        private Rectangle normalBounds;
        private FormWindowState previousState;
        private int domesticPage;
        private int internationalPage;
#if PEK_HD
        private int panelCount = 3;
#else
        private int panelCount = 3;
#endif
        private Traffic traffic = Traffic.Domestic;
        private bool refreshing;
        private bool refreshFailed;
        private bool paused;
        private bool fullScreen;
        private bool english;
        private bool nativeLanguage;
        private bool stop;
#if PEK_RENDER
        private bool screenSaver;
        private readonly System.Windows.Forms.Timer saverAnimation = new System.Windows.Forms.Timer { Interval = 15 };
#endif

        public DepartureWindow()
        {
            Rectangle workArea = Screen.PrimaryScreen.WorkingArea;
#if PEK_HD
            MinimumSize = new Size(360, 470);
            Size = new Size(Math.Min(1500, workArea.Width), Math.Min(760, workArea.Height));
#else
            int height = Math.Min(790, (int)(workArea.Height * 0.92));
            MinimumSize = new Size(360, 470);
            int width = Math.Max(370, (int)((height - 28) * BoardView.AspectForPanels(panelCount)) + 8);
            ClientSize = new Size(Math.Min(workArea.Width - 36, width), height);
#endif
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.Dpi;
            BackColor = board.BackColor;
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            KeyPreview = true;

            footer.BackColor = Color.FromArgb(22, 26, 45);
            footer.ForeColor = Color.FromArgb(211, 221, 241);
            footer.Font = BoardView.DisplayFont(12f, GraphicsUnit.Point);
            menu.Font = BoardView.DisplayFont(12f, GraphicsUnit.Point);
            footer.Padding = new Padding(10, 4, 10, 4);
            controls.Padding = new Padding(12, 5, 12, 5);
            controls.Margin = new Padding(6, 2, 2, 2);
            footer.Items.AddRange(new ToolStripItem[] { connection, clock, controls });
            Controls.Add(board);
            Controls.Add(footer);

            refreshItem.Click += async (sender, args) => await RefreshAsync();
            nextItem.Click += (sender, args) => MovePage(1);
            previousItem.Click += (sender, args) => MovePage(-1);
            pauseItem.Click += (sender, args) => TogglePause();
            languageItem.Click += (sender, args) => CycleLanguage();
            pinItem.Click += (sender, args) => TogglePin();
            fullScreenItem.Click += (sender, args) => ToggleFullScreen();
            domesticItem.Click += (sender, args) => SetTraffic(Traffic.Domestic);
            internationalItem.Click += (sender, args) => SetTraffic(Traffic.International);
            bothItem.Click += (sender, args) => SetTraffic(Traffic.Both);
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
            menu.Items.AddRange(new ToolStripItem[] { domesticItem, internationalItem, bothItem, new ToolStripSeparator(),
                refreshItem, previousItem, nextItem, pauseItem, new ToolStripSeparator(), panelCountItem, languageItem,
                pinItem, fullScreenItem });
            board.ContextMenuStrip = menu;
            board.DoubleClick += (sender, args) => ToggleFullScreen();
            board.SizeChanged += (sender, args) => UpdateFooter();

            timer.Tick += async (sender, args) => await TickAsync();
            Shown += async (sender, args) =>
            {
#if PEK_RENDER
                saverAnimation.Start();
#endif
                if (integratedRead == null)
                {
                    var cached = await Task.Run(() =>
                    {
                        List<Departure> rows;
                        DateTimeOffset fetched;
                        return feed.TryLoadCached(out rows, out fetched) ? Tuple.Create(rows, fetched) : null;
                    });
                    if (stop) return;
                    if (cached != null)
                    {
                        departures = cached.Item1; lastSuccess = cached.Item2; refreshFailed = true;
                        UpdatePages(); RenderBoard();
                    }
                }
                timer.Start();
                await RefreshAsync();
            };
            SetLabels();
            RenderBoard();
#if PEK_RENDER
            saverAnimation.Tick += (sender, args) =>
            {
                long now = BoardView.AnimationTime;
                PresentBoard(view => view.TickSaver(now));
            };
#endif
        }

#if PEK_RENDER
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

        protected virtual void PresentBoard(Action<BoardView> present)
        {
            present(board);
        }
#endif

        private void SetLabels()
        {
#if PEK_HD
            Text = "PEK T3 Departures · 北京首都国际机场 T3";
#else
            Text = english ? "Beijing Capital T3 · Departures" : "北京首都国际机场 T3 · 出港航班";
#endif
            controls.Text = english ? "Options" : "选项";
            controls.AccessibleName = controls.Text;
            refreshItem.Text = english ? "Refresh now" : "立即更新";
            nextItem.Text = english ? "Next page" : "下一页";
            previousItem.Text = english ? "Previous page" : "上一页";
            pauseItem.Text = english ? "Pause page rotation" : "暂停自动翻页";
            languageItem.Text = !english ? "English" : InternationalPanels > 0 && !nativeLanguage ? "Destination language" : "简体中文";
            languageItem.ShortcutKeyDisplayString = "E";
            domesticItem.Text = english ? "Domestic departures" : "国内出港";
            internationalItem.Text = english ? "International / HK / Macao / Taiwan" : "国际／港澳台出港";
            bothItem.Text = english ? "Domestic and international side by side" : "国内与国际／港澳台分屏";
            domesticItem.ShortcutKeyDisplayString = "F6";
            internationalItem.ShortcutKeyDisplayString = "F7";
            bothItem.ShortcutKeyDisplayString = "F8";
            panelCountItem.Text = english ? "Panels side by side" : "并排显示";
            for (int index = 0; index < panelOptions.Length; index++)
                panelOptions[index].Text = (index + 1) + (english ? (index == 0 ? " panel" : " panels") : " 屏");
            pinItem.Text = english ? "Always on top" : "窗口置顶";
            fullScreenItem.Text = english ? "Full screen" : "全屏";
            refreshItem.ShortcutKeyDisplayString = "F5";
            previousItem.ShortcutKeyDisplayString = "←";
            nextItem.ShortcutKeyDisplayString = "→";
            pauseItem.ShortcutKeyDisplayString = "Space";
            fullScreenItem.ShortcutKeyDisplayString = "F11";
        }

        private void RemoveExpiredDepartures()
        {
            DateTime now = SourceTime();
            foreach (var group in new[] { domesticPages, internationalPages })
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
            List<Departure> supplement;
            if (integratedRead == null && feed.TryGetSupplement(out supplement))
            {
                departures = supplement; UpdatePages();
                RenderBoard();
            }
            UpdateFooter();
#if PEK_HD && !PEK_RENDER
            board.Invalidate();
#endif
            DateTimeOffset now = DateTimeOffset.UtcNow;
            if (!paused && playback.Active)
                playback.Tick(now, HasFlights, TimeSpan.FromSeconds(12), InternationalPanels > 0 ? 3 : 2, () => MovePage(1), CycleLanguage);
            else if (!paused && now >= nextPage)
            {
                if (english && !nativeLanguage && InternationalPanels > 0)
                    ShowNativeLanguage();
                else if (english)
                    MovePage(1);
                else
                    ShowLanguage(true);
            }
            if (!refreshing && now >= nextRefresh)
                await RefreshAsync();
        }

        private bool integratedAllFlights = false;
        private Func<DateTime> integratedClock = null;
        private Func<CancellationToken, Task<List<Departure>>> integratedRead = null;
        private DateTime SourceTime() { return integratedClock == null ? AirportFeed.BeijingTime() : integratedClock(); }

        private async Task RefreshAsync()
        {
            if (refreshing || stop)
                return;

            refreshing = true;
            RenderBoard();
            try
            {
                List<Departure> updated = integratedRead == null ? await Task.Run(() => feed.ReadAsync(closing.Token)) : await integratedRead(closing.Token);
                if (stop)
                    return;

                departures = updated;
                lastSuccess = DateTimeOffset.UtcNow;
                refreshFailed = false; consecutiveFailures = 0;
                nextRefresh = lastSuccess.Value.AddMinutes(5);
            }
            catch (HttpRequestException error) { feed.RecordFailure(error); MarkRefreshFailed(); }
            catch (OperationCanceledException error) { feed.RecordFailure(error); MarkRefreshFailed(); }
            catch (IOException error) { feed.RecordFailure(error); MarkRefreshFailed(); }
            catch (InvalidOperationException error) { feed.RecordFailure(error); MarkRefreshFailed(); }
            catch (ArgumentException error) { feed.RecordFailure(error); MarkRefreshFailed(); }
            finally
            {
                refreshing = false; initialUpdatePending = false;
                if (!stop)
                {
                    if (!refreshFailed)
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
            consecutiveFailures++;
            nextRefresh = DateTimeOffset.UtcNow.AddSeconds(Math.Min(300, 30 * Math.Pow(2, Math.Min(4, consecutiveFailures - 1))));
        }

        private void UpdatePages()
        {
            DateTime now = SourceTime();
#if PEK_HD
            domesticPages = DepartureBoard.Pages(departures, now, Math.Max(1, DomesticPanels),
                integratedAllFlights ? (bool?)null : false,
                BoardView.HdRowsPerPanel, traffic != Traffic.International ? (int?)BoardView.HdClockRows : null);
            internationalPages = DepartureBoard.Pages(departures, now, Math.Max(1, InternationalPanels), true,
                BoardView.HdRowsPerPanel, traffic == Traffic.International ? (int?)BoardView.HdClockRows : null);
#else
            domesticPages = DepartureBoard.Pages(departures, now, Math.Max(1, DomesticPanels),
                integratedAllFlights ? (bool?)null : false);
            internationalPages = DepartureBoard.Pages(departures, now, Math.Max(1, InternationalPanels), true);
#endif
            if (!integratedAllFlights)
            {
                int domesticLimit = 6;
                int internationalLimit = traffic == Traffic.Both ? (domesticLimit + DomesticPanels - 1) / DomesticPanels : 6;
                domesticPages = FixedPageWindow(domesticPages, domesticLimit);
                internationalPages = FixedPageWindow(internationalPages, internationalLimit);
            }
            domesticPage = Math.Min(domesticPage, PageGroups(domesticPages, DomesticPanels) - 1);
            internationalPage = Math.Min(internationalPage, PageGroups(internationalPages, InternationalPanels) - 1);
            if (traffic == Traffic.Both) internationalPage = domesticPage;
            if (!HasFlights)
                nextPage = DateTimeOffset.MaxValue;
            else if (nextPage == DateTimeOffset.MaxValue)
                nextPage = DateTimeOffset.UtcNow.AddSeconds(12);
        }

        private int DomesticPanels { get { return traffic == Traffic.International ? 0 : traffic == Traffic.Both ? panelCount - 1 : panelCount; } }
        private int InternationalPanels { get { return traffic == Traffic.Domestic ? 0 : traffic == Traffic.Both ? 1 : panelCount; } }
        private bool HasFlights { get { return (DomesticPanels > 0 && HasFlightData(domesticPages)) ||
                                               (InternationalPanels > 0 && HasFlightData(internationalPages)); } }

        private static List<List<BoardRow>> FixedPageWindow(List<List<BoardRow>> pages, int count)
        {
            var result = pages.GetRange(0, Math.Min(pages.Count, count));
            while (result.Count < count) result.Add(new List<BoardRow>());
            return result;
        }

        private static bool HasFlightData(List<List<BoardRow>> pages)
        {
            foreach (var page in pages)
                foreach (var row in page)
                    if (row.Flight != null) return true;
            return false;
        }
        private static int PageGroups(List<List<BoardRow>> pages, int panels)
        {
            return panels == 0 ? 1 : Math.Max(1, (pages.Count + panels - 1) / panels);
        }

        private static void AppendPanels(List<List<BoardRow>> result, List<string> pageLabels,
            List<List<BoardRow>> pages, int count, int group)
        {
            for (int index = 0; index < count; index++)
            {
                int page = group * count + index;
                result.Add(page < pages.Count ? pages[page] : null);
                pageLabels.Add(page < pages.Count ? (page + 1) + "/" + pages.Count : "");
            }
        }

        protected void RenderBoard(bool slide = false)
        {
            string notice = "";
            if (!HasFlights)
                notice = (refreshing || initialUpdatePending) ? (english ? "Updating flight data…" : "正在更新航班数据…") : refreshFailed ? UnavailableMessage() :
                    lastSuccess.HasValue ? (english ? "No upcoming departures" : "暂无即将出港的航班") :
                    (english ? "Loading departures…" : "正在读取首都机场 T3航班…");

            string offline = "";
            if (fullScreen && refreshFailed && lastSuccess.HasValue)
            {
                offline = ((refreshing || initialUpdatePending) ? (english ? "Updating · Last data " : "正在更新 · 上次数据 ") : (english ? "Offline · Last update " : "离线 · 上次更新 ")) +
                    lastSuccess.Value.ToOffset(TimeSpan.FromHours(8)).ToString("HH:mm:ss", CultureInfo.InvariantCulture) + " UTC+8";
            }
            var panels = new List<List<BoardRow>>(panelCount);
            var pageLabels = new List<string>(panelCount);
            AppendPanels(panels, pageLabels, internationalPages, InternationalPanels, internationalPage);
            AppendPanels(panels, pageLabels, domesticPages, DomesticPanels, domesticPage);
#if PEK_RENDER
            long now = BoardView.AnimationTime;
            PresentBoard(view => view.ShowPages(panels, pageLabels, traffic, english, fullScreen, slide, notice, offline, now, board, nativeLanguage));
            if (slide)
            {
                PresentBoard(view => view.PrepareSaverSlide());
                long start = BoardView.AnimationTime;
                PresentBoard(view => view.StartSaverSlide(start));
            }
#else
            board.ShowPages(panels, pageLabels, traffic, english, fullScreen, slide, notice, offline);
#endif
            UpdateFooter();
        }

        private string UnavailableMessage()
        {
#if PEK_RENDER
            if (screenSaver)
                return english ? "Flight data unavailable. Retrying automatically." : "未能读取航班，稍后自动重试。";
#endif
            return english ? "Data unavailable. Press F5." : "未能读取航班。按 F5 重试。";
        }

        private void UpdateFooter()
        {
            string status;
            if (refreshing || initialUpdatePending)
                status = english ? "Updating…" : "正在更新";
            else if (refreshFailed)
                status = lastSuccess.HasValue ? (english ? "Offline · Last data" : "离线 · 上次数据") :
                    (english ? "Offline" : "离线");
            else if (lastSuccess.HasValue)
                status = english ? "Updated" : "更新";
            else
                status = english ? "Connecting…" : "连接中…";

            if (lastSuccess.HasValue)
                status += " " + lastSuccess.Value.ToOffset(TimeSpan.FromHours(8)).ToString("HH:mm:ss", CultureInfo.InvariantCulture);

            bool canTurn = HasFlights && (PageGroups(domesticPages, DomesticPanels) > 1 || PageGroups(internationalPages, InternationalPanels) > 1);
            if (paused)
                status += english ? "  ·  Paused" : "  ·  暂停";

            connection.Text = status;
            connection.ToolTipText = (refreshFailed ? feed.LastFailure + "\n" : "") + "连接日志：" + feed.DiagnosticPath;
            connection.ForeColor = refreshFailed ? Color.FromArgb(255, 200, 133) : footer.ForeColor;
            clock.Text = SourceTime().ToString("HH:mm", CultureInfo.InvariantCulture) + " UTC+8";
            refreshItem.Enabled = !refreshing;
            previousItem.Enabled = nextItem.Enabled = canTurn;
            pauseItem.Checked = paused;
            pinItem.Checked = TopMost;
            fullScreenItem.Checked = fullScreen;
            domesticItem.Checked = traffic == Traffic.Domestic;
            internationalItem.Checked = traffic == Traffic.International;
            bothItem.Checked = traffic == Traffic.Both;
            for (int index = 0; index < panelOptions.Length; index++)
            {
                panelOptions[index].Checked = panelCount == index + 1;
                panelOptions[index].Enabled = traffic != Traffic.Both || index != 0;
            }
        }

        internal void ConfigurePlayback(int pageSeconds, int languageSeconds)
        {
            playback.Configure(pageSeconds, languageSeconds);
            nextPage = HasFlights ? DateTimeOffset.UtcNow.Add(TimeSpan.FromSeconds(12)) : DateTimeOffset.MaxValue;
        }

        private void MovePage(int direction)
        {
            if (!refreshFailed && lastSuccess.HasValue)
                UpdatePages();
            int domesticGroups = PageGroups(domesticPages, DomesticPanels);
            int internationalGroups = PageGroups(internationalPages, InternationalPanels);
            domesticPage = (domesticPage + direction + domesticGroups) % domesticGroups;
            internationalPage = traffic == Traffic.Both ? domesticPage : (internationalPage + direction + internationalGroups) % internationalGroups;
            if (playback.Active)
            {
                playback.ResetPage();
                RenderBoard(true);
            }
            else ShowLanguage(false);
        }

        private void SetTraffic(Traffic mode)
        {
            if (traffic == mode)
                return;
            traffic = mode;
            if (traffic == Traffic.Both && panelCount == 1)
                panelCount = 2;
            domesticPage = internationalPage = 0;
            UpdatePages();
            if (!fullScreen && WindowState == FormWindowState.Normal)
                FitWindowToPanels();
            ShowLanguage(false, false);
        }

        private void SetPanelCount(int count)
        {
            if (traffic == Traffic.Both && count == 1)
                SetTraffic(Traffic.Domestic);
            if (panelCount == count)
                return;

            panelCount = count;
            domesticPage = internationalPage = 0;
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

        private void ShowLanguage(bool inEnglish, bool slide = true)
        {
            english = inEnglish;
            playback.ResetLanguage();
            nativeLanguage = false;
            if (HasFlights)
                nextPage = DateTimeOffset.UtcNow.AddSeconds(12);
            SetLabels();
            RenderBoard(slide);
        }

        private void ShowNativeLanguage()
        {
            english = true;
            nativeLanguage = true;
            playback.ResetLanguage();
            nextPage = DateTimeOffset.UtcNow.AddSeconds(12);
            SetLabels();
            RenderBoard(true);
        }

        private void CycleLanguage()
        {
            if (!english) ShowLanguage(true);
            else if (InternationalPanels > 0 && !nativeLanguage) ShowNativeLanguage();
            else ShowLanguage(false);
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
            ShowLanguage(english, false);
        }

        protected override bool ProcessCmdKey(ref Message message, Keys keyData)
        {
#if PEK_RENDER
            if (screenSaver)
                return base.ProcessCmdKey(ref message, keyData);
#endif
            switch (keyData)
            {
                case Keys.F5: RefreshItemFromKeyboard(); return true;
                case Keys.F6: SetTraffic(Traffic.Domestic); return true;
                case Keys.F7: SetTraffic(Traffic.International); return true;
                case Keys.F8: SetTraffic(Traffic.Both); return true;
                case Keys.F11: ToggleFullScreen(); return true;
                case Keys.Escape:
                    if (fullScreen) { ToggleFullScreen(); return true; }
                    break;
                case Keys.Space: TogglePause(); return true;
                case Keys.E: CycleLanguage(); return true;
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

#if PEK_RENDER
        protected override void Dispose(bool disposing)
        {
            if (disposing)
                saverAnimation.Dispose();
            base.Dispose(disposing);
        }
#endif
    }
}


