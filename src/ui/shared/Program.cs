using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

#if !CHN_HOST
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]
#if FIDS_SCREEN_SAVER
[assembly: System.Reflection.AssemblyTitle("FIDS")]
[assembly: System.Reflection.AssemblyDescription("FIDS Screen Saver")]
#else
[assembly: System.Reflection.AssemblyTitle("FIDS Desktop")]
[assembly: System.Reflection.AssemblyDescription("Airport departure boards and Itami split-flap template")]
#endif
[assembly: System.Reflection.AssemblyVersion("1.4.0.0")]
#endif

namespace PkxDepartures
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            if (args.Length >= 2 && args[0] == "--itami-preview")
            {
                ItamiBoard.SavePreview(args[1]);
                return;
            }
            if (args.Length >= 2 && args[0] == "--xmn-preview")
            {
                XmnBoard.SavePreview(args[1], args.Contains("--en"), args.Contains("--portrait"));
                return;
            }
            if (args.Length >= 2 && args[0] == "--xmn-check")
            {
                try
                {
                    using (var feed = new XmnFeed())
                    {
                        var snapshot = args.Length == 3 ? XmnFeed.Parse(File.ReadAllText(args[2])) :
                            feed.ReadAsync(AirportFeed.BeijingTime(), CancellationToken.None).GetAwaiter().GetResult();
                        if (args.Length == 3) XmnFeed.AssignDepartureDates(snapshot);
                        var lines = new[] { "Published " + snapshot.Published.ToString("s"), "Rows " + snapshot.Flights.Count,
                            "Domestic " + snapshot.Flights.Count(flight => flight.International == false),
                            "International/regional " + snapshot.Flights.Count(flight => flight.International == true),
                            "Unclassified " + snapshot.Flights.Count(flight => !flight.International.HasValue),
                            "Flight\tTerminal\tVia\tDestination\tDeparture\tEst. boarding\tGate\tStatus\tCategory\tDeparture date\tActual departure\tCodeshares" };
                        File.WriteAllLines(args[1], lines.Concat(snapshot.Flights.Select(flight =>
                            string.Join("\t", flight.Number, flight.Terminal, flight.Via, flight.Destination,
                                XmnFlight.FormatTime(flight.Planned), XmnFlight.FormatTime(flight.Boarding), flight.Gate, flight.Status,
                                flight.International == true ? "International/regional" :
                                    flight.International == false ? "Domestic" : "Unclassified",
                                flight.PlannedAt.HasValue ? flight.PlannedAt.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "",
                                flight.ActualDepartureAt.HasValue ? flight.ActualDepartureAt.Value.ToString("s", CultureInfo.InvariantCulture) : "",
                                string.Join(" / ", flight.SharedNumbers)))));
                    }
                }
                catch (Exception error)
                {
                    File.WriteAllText(args[1], error.ToString());
                    Environment.ExitCode = 1;
                }
                return;
            }
            Application.Run(new DepartureWindow(args.Contains("--can"), args.Contains("--demo"), args.Contains("--fra"),
                args.Contains("--fra-t1-only"), args.Contains("--itami"), args.Contains("--xmn")));
        }
    }

    internal partial class DepartureWindow : Form
    {
        private readonly AirportFeed feed = new AirportFeed();
        private readonly CancellationTokenSource closing = new CancellationTokenSource();
        private CancellationTokenSource canRequest;
        private readonly BoardView board = new BoardView { Dock = DockStyle.Fill };
        private readonly XmnBoard xmn = new XmnBoard { Dock = DockStyle.Fill };
        private readonly StatusStrip footer = new StatusStrip { SizingGrip = false };
        private readonly ToolStripStatusLabel connection = new ToolStripStatusLabel { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
        private readonly ToolStripStatusLabel clock = new ToolStripStatusLabel();
        private readonly ToolStripDropDownButton controls = new ToolStripDropDownButton();
        private readonly ToolStripMenuItem styleItem = new ToolStripMenuItem("UI 版式");
        private readonly ToolStripMenuItem sourceItem = new ToolStripMenuItem("数据源");
        private readonly ToolStripMenuItem windowItem = new ToolStripMenuItem("时间窗");
        private readonly ToolStripMenuItem layoutItem = new ToolStripMenuItem("屏幕布局");
        private readonly ToolStripMenuItem xmnFilterItem = new ToolStripMenuItem("航站楼 / 航班");
        private readonly ToolStripMenuItem[] xmnFilterOptions = new ToolStripMenuItem[4];
        private bool showXmn, showFra, showItami;
        private readonly FraBoard fra = new FraBoard { Dock = DockStyle.Fill };
        private readonly ItamiSources itamiSources;
        private readonly bool ownsSources;
        private readonly ItamiBoard itamiBoard = new ItamiBoard { Dock = DockStyle.Fill };
        private readonly HanedaBoard haneda = new HanedaBoard { Dock = DockStyle.Fill };
        private bool ShowHaneda { get { return settings.Style == DisplayStyle.Haneda; } }
        private ItamiBoard itami { get { return ShowHaneda ? haneda : itamiBoard; } }
        private readonly DisplaySettings settings;
        private const int AutomaticPanels = 3;
        private bool released;
        private readonly ToolStripMenuItem domesticItem = new ToolStripMenuItem();
        private readonly ToolStripMenuItem internationalItem = new ToolStripMenuItem();
        private readonly ToolStripMenuItem bothItem = new ToolStripMenuItem();
        private readonly ToolStripMenuItem refreshItem = new ToolStripMenuItem();
        private readonly ToolStripMenuItem nextItem = new ToolStripMenuItem();
        private readonly ToolStripMenuItem previousItem = new ToolStripMenuItem();
        private readonly ToolStripMenuItem pauseItem = new ToolStripMenuItem();
        private readonly ToolStripMenuItem languageItem = new ToolStripMenuItem();
        private readonly ToolStripMenuItem pinItem = new ToolStripMenuItem();
        private readonly ToolStripMenuItem fullScreenItem = new ToolStripMenuItem();
        private readonly ContextMenuStrip menu = new ContextMenuStrip();
        private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 1000 };
        private List<Departure> departures = new List<Departure>();
        private List<List<BoardRow>> domesticPages = new List<List<BoardRow>>();
        private List<List<BoardRow>> internationalPages = new List<List<BoardRow>>();
        private DateTimeOffset nextRefresh = DateTimeOffset.MinValue;
        private DateTimeOffset nextPage = DateTimeOffset.MaxValue;
        private DateTimeOffset? lastSuccess;
        private Rectangle normalBounds;
        private Rectangle? landscapeBounds;
        private FormWindowState previousState;
        private int domesticPage;
        private int internationalPage;
        private int panelCount = AutomaticPanels;
        private Traffic traffic = Traffic.Domestic;
        private bool refreshing;
        private bool refreshFailed;
        private bool paused;
        private bool fullScreen;
        private bool english;
        private bool nativeLanguage;
        private bool stop;
        private bool NativeCan { get { return settings == null || settings.Source.Id == "CAN"; } }
        private DateTime SourceNow { get { return settings == null ? AirportFeed.BeijingTime() :
            settings.Source.LocalTime(DateTimeOffset.UtcNow).DateTime; } }
        private bool SaverMode
        {
            get
            {
#if PKX_SAVER
                return screenSaver;
#else
                return false;
#endif
            }
        }
#if PKX_SAVER
        private bool screenSaver;
        private readonly System.Windows.Forms.Timer saverAnimation = new System.Windows.Forms.Timer { Interval = 15 };
#endif

        public DepartureWindow(bool startCan = false, bool startDemo = false)
            : this(startCan, startDemo, false) { }

        public DepartureWindow(bool startCan, bool startDemo, bool startFra) : this(startCan, startDemo, startFra, false) { }

        public DepartureWindow(bool startCan, bool startDemo, bool startFra, bool fraTerminalOnly)
            : this(startCan, startDemo, startFra, fraTerminalOnly, false, false) { }

        public DepartureWindow(bool startCan, bool startDemo, bool startFra, bool fraTerminalOnly,
            bool startItami, bool itamiXmn)
            : this(startCan, startDemo, startFra, fraTerminalOnly, startItami, itamiXmn, null) { }

        internal DepartureWindow(ItamiSources sources)
            : this(false, false, false, false, false, false, sources) { }

        private DepartureWindow(bool startCan, bool startDemo, bool startFra, bool fraTerminalOnly,
            bool startItami, bool itamiXmn, ItamiSources sources)
        {
            itamiSources = sources ?? new ItamiSources();
            ownsSources = sources == null;
            DisplayStyle style = startItami ? DisplayStyle.Itami : startFra ? DisplayStyle.Frankfurt :
                startCan ? DisplayStyle.Guangzhou : DisplayStyle.Xiamen;
            string sourceId = startItami ? (startDemo ? "ITM-demo" : itamiXmn ? "XMN" : "CAN") :
                startFra ? (startDemo ? "FRA-demo" : fraTerminalOnly ? "FRA T1" : "FRA") :
                startCan ? "CAN" : startDemo ? "XMN-demo" : "XMN";
            settings = new DisplaySettings(style, itamiSources.Find(sourceId), startFra && !startItami ? 2 : startCan && !startItami ? 6 : 4);
            Rectangle workArea = Screen.PrimaryScreen.WorkingArea;
#if PKX_HD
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
            footer.Font = BoardView.DisplayFont(14f);
            footer.Items.AddRange(new ToolStripItem[] { connection, clock, controls });
            Controls.Add(board);
            Controls.Add(xmn);
            Controls.Add(fra);
            Controls.Add(itamiBoard);
            Controls.Add(haneda);
            Controls.Add(footer);

            refreshItem.Click += async (sender, args) => await RefreshVisibleAsync(true);
            nextItem.Click += (sender, args) => TurnVisible(1);
            previousItem.Click += (sender, args) => TurnVisible(-1);
            pauseItem.Click += (sender, args) => PauseVisible();
            languageItem.Click += (sender, args) => ChangeVisibleLanguage();
            styleItem.ShortcutKeyDisplayString = "F9";
            for (int index = 0; index < DisplaySettings.StyleLabels.Length; index++)
            {
                var selected = (DisplayStyle)index;
                var item = new ToolStripMenuItem(DisplaySettings.StyleLabels[index]) { Tag = selected };
                item.Click += async (sender, args) => await SelectStyleAsync(selected);
                styleItem.DropDownItems.Add(item);
            }
            foreach (var source in itamiSources.Options)
            {
                var option = new ToolStripMenuItem(source.Label) { Tag = source };
                option.Click += async (sender, args) => await SelectSourceAsync(source);
                sourceItem.DropDownItems.Add(option);
            }
            foreach (int hours in DisplaySettings.HourOptions)
            {
                var option = new ToolStripMenuItem(hours + " 小时") { Tag = hours };
                option.Click += async (sender, args) => await SelectWindowAsync(hours);
                windowItem.DropDownItems.Add(option);
            }
            for (int index = 0; index < DisplaySettings.LayoutLabels.Length; index++)
            {
                var selected = (DisplayLayout)index;
                var item = new ToolStripMenuItem(DisplaySettings.LayoutLabels[index]) { Tag = selected };
                item.Click += (sender, args) => SelectLayout(selected);
                layoutItem.DropDownItems.Add(item);
            }
            string[] xmnFilters = { "全部航班", "T3 国内", "T3 国际／港澳台", "T4 航班" };
            for (int i = 0; i < xmnFilterOptions.Length; i++)
            {
                XmnFilter filter = (XmnFilter)i;
                var option = new ToolStripMenuItem(xmnFilters[i]);
                option.Click += (sender, args) => { xmn.SelectFilter(filter); UpdateFooter(); };
                xmnFilterOptions[i] = option;
                xmnFilterItem.DropDownItems.Add(option);
            }
            pinItem.Click += (sender, args) => TogglePin();
            fullScreenItem.Click += (sender, args) => ToggleFullScreen();
            domesticItem.Click += (sender, args) => SetTraffic(Traffic.Domestic);
            internationalItem.Click += (sender, args) => SetTraffic(Traffic.International);
            bothItem.Click += (sender, args) => SetTraffic(Traffic.Both);
            controls.DropDown = menu;
            controls.DropDownDirection = ToolStripDropDownDirection.AboveLeft;
            menu.Items.AddRange(new ToolStripItem[] { styleItem, sourceItem, windowItem, layoutItem, xmnFilterItem,
                new ToolStripSeparator(), domesticItem, internationalItem, bothItem, new ToolStripSeparator(),
                refreshItem, previousItem, nextItem, pauseItem, new ToolStripSeparator(), languageItem, pinItem, fullScreenItem });
            board.ContextMenuStrip = menu;
            xmn.ContextMenuStrip = menu;
            fra.ContextMenuStrip = menu;
            itamiBoard.ContextMenuStrip = haneda.ContextMenuStrip = menu;
            itamiBoard.DoubleClick += (sender, args) => ToggleFullScreen();
            haneda.DoubleClick += (sender, args) => ToggleFullScreen();
            fra.DoubleClick += (sender, args) => ToggleFullScreen();
            board.DoubleClick += (sender, args) => ToggleFullScreen();
            xmn.DoubleClick += (sender, args) => ToggleFullScreen();
            board.SizeChanged += (sender, args) => UpdateFooter();

            timer.Tick += async (sender, args) => await TickAsync();
            Shown += async (sender, args) =>
            {
#if PKX_SAVER
                saverAnimation.Start();
#endif
                timer.Start();
                await RefreshVisibleAsync();
            };
            ApplySource();
            ConfigureWindowAsync().GetAwaiter().GetResult();
            SelectStyle();
#if PKX_SAVER
            saverAnimation.Tick += (sender, args) =>
            {
                if (showXmn || showItami) return;
                long now = BoardView.AnimationTime;
                PresentBoard(view => view.TickSaver(now));
            };
#endif
        }

        private async Task SelectStyleAsync(DisplayStyle style)
        {
            if (!ChangeStyle(style)) return;
            await RefreshVisibleAsync();
            UpdateFooter();
        }

        private bool ChangeStyle(DisplayStyle style)
        {
            if (settings.Style == style) return false;
            settings.Style = style;
            var source = itamiSources.Find(DisplaySettings.DefaultSourceId(style));
            if (settings.Source != source)
            {
                settings.Source = source;
                ApplySource();
            }
            SelectStyle();
            return true;
        }

        private void SelectStyle()
        {
            showXmn = settings.Style == DisplayStyle.Xiamen;
            showFra = settings.Style == DisplayStyle.Frankfurt;
            showItami = settings.Style == DisplayStyle.Itami || ShowHaneda;
            fra.Visible = showFra;
            fra.Activate(showFra);
            bool showItamiBoard = showItami && !ShowHaneda;
            itamiBoard.Visible = showItamiBoard;
            itamiBoard.Activate(showItamiBoard);
            haneda.Visible = ShowHaneda;
            haneda.Activate(ShowHaneda);
            if ((showXmn || showFra || showItami) && canRequest != null) canRequest.Cancel();
            board.Visible = !showXmn && !showFra && !showItami;
            xmn.Visible = showXmn;
            xmn.Activate(showXmn);
            ApplyLayout();
            SetLabels();
            RenderBoard();
        }

        private async Task SelectSourceAsync(FlapSource source)
        {
            if (settings.Source == source) return;
            settings.Source = source;
            ApplySource();
            RenderBoard();
            await RefreshVisibleAsync();
            UpdateFooter();
        }

        private void ApplySource()
        {
            if (canRequest != null) canRequest.Cancel();
            departures.Clear();
            lastSuccess = null;
            refreshFailed = false;
            nextRefresh = DateTimeOffset.MinValue;
            domesticPage = internationalPage = 0;
            var selected = settings.Source;
            fra.SelectFeed(selected.Code, selected.Zone, selected.Live, selected.RefreshInterval, selected.Id == "FRA T1",
                (hours, token) => ItamiSources.ReadForFraAsync(selected, hours, token));
            if (selected.Id == "FRA-demo") fra.LoadDemo();
            xmn.SelectSource(settings.Source);
            itamiBoard.SelectSource(settings.Source);
            haneda.SelectSource(settings.Source);
            board.SourceClock = () => SourceNow;
            UpdatePages();
        }

        private async Task SelectWindowAsync(int hours)
        {
            if (settings.Hours == hours) return;
            settings.Hours = hours;
            if (canRequest != null) canRequest.Cancel();
            nextRefresh = DateTimeOffset.MinValue;
            domesticPage = internationalPage = 0;
            await ConfigureWindowAsync();
            UpdatePages();
            RenderBoard();
            if (!showItami && !showFra) await RefreshVisibleAsync();
            UpdateFooter();
        }

        private Task ConfigureWindowAsync()
        {
            xmn.SelectWindow(settings.Hours);
            return Task.WhenAll(fra.SelectWindowAsync(settings.Hours), itamiBoard.SelectWindowAsync(settings.Hours),
                haneda.SelectWindowAsync(settings.Hours));
        }

        private void SelectLayout(DisplayLayout selected)
        {
            if (!DisplaySettings.Supports(settings.Style, selected)) return;
            settings.Layout = selected;
            ApplyLayout();
            if (!showXmn && !showFra && !showItami && !fullScreen && WindowState == FormWindowState.Normal)
                FitWindowToPanels();
            RenderBoard();
        }

        private void ApplyLayout()
        {
            DisplayLayout layout = settings.EffectiveLayout;
            itami.SelectLayout(layout == DisplayLayout.Across ? ItamiLayout.SideBySide :
                layout == DisplayLayout.Stacked ? ItamiLayout.Stacked : ItamiLayout.Single);
            fra.SelectLayout(settings.HorizontalPanels(SaverMode ? 1 : 2), layout == DisplayLayout.Stacked);
            board.Stacked = layout == DisplayLayout.Stacked;
            xmn.ConfigureLayout(layout, layout == DisplayLayout.Portrait ||
                (layout == DisplayLayout.Automatic && (SaverMode ? ClientSize.Width < ClientSize.Height : false)));
            panelCount = settings.HorizontalPanels(SaverMode ? 1 : AutomaticPanels);
            if (panelCount == 1 && traffic == Traffic.Both) traffic = Traffic.Domestic;
            UpdatePages();
            FitXmnLayout();
        }

        private void FitXmnLayout()
        {
            if (fullScreen || WindowState != FormWindowState.Normal) return;
            if (!showXmn || !xmn.Portrait)
            {
                if (landscapeBounds.HasValue)
                {
                    Bounds = landscapeBounds.Value;
                    landscapeBounds = null;
                }
                return;
            }
            if (landscapeBounds.HasValue) return;
            landscapeBounds = Bounds;
            Rectangle area = Screen.FromControl(this).WorkingArea;
            int width = Math.Min(area.Width, Math.Max(MinimumSize.Width,
                (int)Math.Round(xmn.Height * 9.0 / 16) + Width - ClientSize.Width));
            int left = Math.Max(area.Left, Math.Min(area.Right - width, Left + (Width - width) / 2));
            SetBounds(left, Top, width, Height);
        }

        private Task RefreshVisibleAsync(bool manual = false)
        {
            if (showItami) return itami.RefreshAsync(manual);
            return showFra ? fra.RefreshAsync(manual) : showXmn ? xmn.RefreshAsync() : RefreshAsync();
        }
        private void TurnVisible(int direction)
        {
            if (showItami) itami.Turn(direction);
            else if (showFra) fra.Turn(direction);
            else if (showXmn) xmn.Turn(direction);
            else MovePage(direction);
            UpdateFooter();
        }

        private void PauseVisible()
        {
            if (showFra) fra.TogglePause();
            else if (showItami) itami.TogglePause();
            else if (showXmn) xmn.TogglePause();
            else TogglePause();
            UpdateFooter();
        }
        private void ChangeVisibleLanguage()
        {
            if (showItami && ShowHaneda) { haneda.ToggleHanedaLanguage(); return; }
            if (showFra || showItami) return;
            if (showXmn) { xmn.ToggleLanguage(); SetLabels(); }
            else CycleLanguage();
        }

#if PKX_SAVER
        internal void ConfigureScreenSaver(DisplaySettings profile, bool demo)
        {
            screenSaver = true;
            fullScreen = true;
            TopLevel = false;
            FormBorderStyle = FormBorderStyle.None;
            Dock = DockStyle.Fill;
            footer.Hide();
            foreach (var view in new Control[] { board, fra, xmn, itamiBoard, haneda })
                view.ContextMenuStrip = null;
            settings.Style = profile.Style;
            settings.Source = demo ? itamiSources.Preview(profile.Source) : profile.Source;
            settings.Hours = profile.Hours;
            settings.Layout = profile.Layout;
            ApplySource();
            ConfigureWindowAsync().GetAwaiter().GetResult();
            SelectStyle();
            SizeChanged += (sender, args) =>
            {
                if (settings.Style == DisplayStyle.Xiamen && settings.EffectiveLayout == DisplayLayout.Automatic)
                    xmn.ConfigureLayout(DisplayLayout.Automatic, ClientSize.Width < ClientSize.Height);
            };
        }

        protected virtual void PresentBoard(Action<BoardView> present)
        {
            present(board);
        }
#endif

        private void SetLabels()
        {
#if PKX_HD
            Text = "CAN T2 Departures HD · 广州白云国际机场 T2";
#else
            Text = english ? "Guangzhou Baiyun T2 · Departures" : "广州白云国际机场 T2 · 出港航班";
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
            pinItem.Text = english ? "Always on top" : "窗口置顶";
            fullScreenItem.Text = english ? "Full screen" : "全屏";
            refreshItem.ShortcutKeyDisplayString = "F5";
            previousItem.ShortcutKeyDisplayString = "←";
            nextItem.ShortcutKeyDisplayString = "→";
            pauseItem.ShortcutKeyDisplayString = "Space";
            fullScreenItem.ShortcutKeyDisplayString = "F11";
            if (showXmn)
            {
                Text = "厦门样式 · " + settings.Source.Code;
                controls.Text = controls.AccessibleName = "选项";
                refreshItem.Text = "立即更新";
                nextItem.Text = "下一页";
                previousItem.Text = "上一页";
                pauseItem.Text = "暂停自动翻页";
                fullScreenItem.Text = "全屏";
                languageItem.Text = xmn.English ? "简体中文" : "English";
            }
        }

        private async Task TickAsync()
        {
            if (showItami) { await itami.TickAsync(); UpdateFooter(); return; }
            if (showFra) { await fra.TickAsync(); UpdateFooter(); return; }
            if (showXmn)
            {
                await xmn.TickAsync();
                if (showXmn) languageItem.Text = xmn.English ? "简体中文" : "English";
                UpdateFooter();
                return;
            }
            List<Departure> renamed;
            if (NativeCan && !refreshing && feed.TryGetDestinationUpdates(out renamed))
            {
                departures = renamed;
                UpdatePages();
                if (paused) RenderBoard();
            }
            UpdateFooter();
#if PKX_HD && !PKX_SAVER
            board.Invalidate();
#endif
            DateTimeOffset now = DateTimeOffset.UtcNow;
            if (!paused && now >= nextPage)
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

        private async Task RefreshAsync()
        {
            if (refreshing || stop)
                return;

            refreshing = true;
            var current = CancellationTokenSource.CreateLinkedTokenSource(closing.Token);
            canRequest = current;
            UpdateFooter();
            try
            {
                var selected = settings.Source;
                List<Departure> updated;
                if (NativeCan) updated = await feed.ReadAsync(current.Token);
                else
                {
                    var rows = await selected.Read(settings.Hours, current.Token);
                    bool tomorrow;
                    updated = ItamiSources.SelectWindow(selected, rows, settings.Hours, out tomorrow).Select(row =>
                    {
                        var local = selected.LocalTime(row.Time).DateTime;
                        return new Departure
                        {
                            Scheduled = local,
                            RelevantUntil = selected.LocalTime(row.WindowTime).DateTime,
                            Codes = new[] { new FlightCode { Number = row.Number, Airline = row.Airline } }
                                .Concat(ItamiSources.Codeshares(row).Where(code => code.Length >= 2)
                                    .Select(code => new FlightCode { Number = code, Airline = code.Substring(0, 2) })).ToArray(),
                            Destination = row.Destination, EnglishDestination = row.English,
                            NativeDestination = row.Destination, Locale = "", Gate = row.Gate,
                            Status = row.Revised == "欠航" ? "取消" : row.Remarks,
                            EnglishStatus = row.Revised == "欠航" ? "Cancelled" : row.RemarksEnglish,
                            BoardingTime = row.XmnFlight == null ? row.CanFlight == null ? row.BoardingTime ?? "" : row.CanFlight.BoardingTime
                                : XmnFlight.FormatTime(row.XmnFlight.Boarding)
                        };
                    }).ToList();
                }
                if (stop || current.IsCancellationRequested || selected != settings.Source)
                    return;

                departures = updated;
                lastSuccess = DateTimeOffset.UtcNow;
                refreshFailed = false;
                nextRefresh = selected.Live ? lastSuccess.Value.Add(selected.RefreshInterval) : DateTimeOffset.MaxValue;
            }
            catch (HttpRequestException) { if (!current.IsCancellationRequested) MarkRefreshFailed(); }
            catch (OperationCanceledException) { if (!current.IsCancellationRequested) MarkRefreshFailed(); }
            catch (IOException) { if (!current.IsCancellationRequested) MarkRefreshFailed(); }
            catch (InvalidOperationException) { if (!current.IsCancellationRequested) MarkRefreshFailed(); }
            catch (ArgumentException) { if (!current.IsCancellationRequested) MarkRefreshFailed(); }
            finally
            {
                canRequest = null;
                current.Dispose();
                refreshing = false;
                if (!stop && !showXmn && !showItami && !showFra)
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
            nextRefresh = DateTimeOffset.UtcNow.AddSeconds(30);
        }

        private void UpdatePages()
        {
            DateTime now = SourceNow;
            var rows = departures.AsEnumerable();
            if (!settings.Source.Live && departures.Count > 0) now = departures.Min(f => f.Scheduled);
            if (NativeCan)
            {
                var upcoming = departures.Where(flight => flight.RelevantUntil >= now.AddMinutes(-30)).ToList();
                if (!upcoming.Any(flight => flight.Scheduled.Date == now.Date && flight.RelevantUntil >= now))
                {
                    upcoming = upcoming.Where(flight => flight.Scheduled.Date == now.Date.AddDays(1)).ToList();
                    if (upcoming.Count > 0) now = upcoming.Min(flight => flight.Scheduled);
                }
                rows = upcoming.Where(flight => flight.Scheduled < now.AddHours(settings.Hours));
            }
            if (settings.Source.Windowed && departures.Count > 0)
                now = departures.Min(flight => flight.Scheduled);
#if PKX_HD
            domesticPages = DepartureBoard.Pages(rows, now, Math.Max(1, DomesticPanels), false, BoardView.HdRowsPerPanel, windowed: true);
            internationalPages = DepartureBoard.Pages(rows, now, Math.Max(1, InternationalPanels), true, BoardView.HdRowsPerPanel, windowed: true);
#else
            domesticPages = DepartureBoard.Pages(rows, now, Math.Max(1, DomesticPanels), false, windowed: true);
            internationalPages = DepartureBoard.Pages(rows, now, Math.Max(1, InternationalPanels), true, windowed: true);
#endif
            domesticPage = Math.Min(domesticPage, PageGroups(domesticPages, DomesticPanels) - 1);
            internationalPage = Math.Min(internationalPage, PageGroups(internationalPages, InternationalPanels) - 1);
            if (!HasFlights)
                nextPage = DateTimeOffset.MaxValue;
            else if (nextPage == DateTimeOffset.MaxValue)
                nextPage = DateTimeOffset.UtcNow.AddSeconds(12);
        }

        private int DomesticPanels { get { return !NativeCan ? panelCount : traffic == Traffic.International ? 0 : traffic == Traffic.Both ? panelCount - 1 : panelCount; } }
        private int InternationalPanels { get { return !NativeCan ? 0 : traffic == Traffic.Domestic ? 0 : traffic == Traffic.Both ? 1 : panelCount; } }
        private bool HasFlights { get { return (DomesticPanels > 0 && domesticPages.Count > 0) ||
                                               (InternationalPanels > 0 && internationalPages.Count > 0); } }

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
            if (showFra || showItami) { UpdateFooter(); return; }
            if (showXmn)
            {
                xmn.Invalidate();
                UpdateFooter();
                return;
            }
            string notice = "";
            if (!HasFlights)
                notice = refreshFailed ? UnavailableMessage() :
                    lastSuccess.HasValue ? (english ? "No upcoming departures" : "暂无即将出港的航班") :
                    (english ? "Loading departures…" : "正在读取出港航班…");

            string offline = "";
            if (fullScreen && refreshFailed && lastSuccess.HasValue)
            {
                offline = (english ? "Offline · Last update " : "离线 · 上次更新 ") +
                    settings.Source.LocalTime(lastSuccess.Value).ToString("HH:mm:ss", CultureInfo.InvariantCulture) + " " + settings.Source.Code;
            }
            var renderTraffic = NativeCan ? traffic : Traffic.Domestic;
            var panels = new List<List<BoardRow>>(panelCount);
            var pageLabels = new List<string>(panelCount);
            AppendPanels(panels, pageLabels, internationalPages, InternationalPanels, internationalPage);
            AppendPanels(panels, pageLabels, domesticPages, DomesticPanels, domesticPage);
#if PKX_SAVER
            long now = BoardView.AnimationTime;
            PresentBoard(view => view.ShowPages(panels, pageLabels, renderTraffic, english, fullScreen, slide, notice, offline, now, board, nativeLanguage));
            if (slide)
            {
                PresentBoard(view => view.PrepareSaverSlide());
                long start = BoardView.AnimationTime;
                PresentBoard(view => view.StartSaverSlide(start));
            }
#else
            board.ShowPages(panels, pageLabels, renderTraffic, english, fullScreen, slide, notice, offline, nativeLanguage);
#endif
            UpdateFooter();
        }

        private string UnavailableMessage()
        {
#if PKX_SAVER
            if (screenSaver)
                return english ? "Flight data unavailable. Retrying automatically." : "未能读取航班，稍后自动重试。";
#endif
            return english ? "Data unavailable. Press F5." : "未能读取航班。按 F5 重试。";
        }

        private void UpdateFooter()
        {
            if (stop) return;
            if (SaverMode) return;
            foreach (ToolStripMenuItem option in styleItem.DropDownItems)
                option.Checked = (DisplayStyle)option.Tag == settings.Style;
            foreach (ToolStripMenuItem option in sourceItem.DropDownItems)
                option.Checked = option.Tag == settings.Source;
            foreach (ToolStripMenuItem option in windowItem.DropDownItems)
                option.Checked = (int)option.Tag == settings.Hours;
            foreach (ToolStripMenuItem option in layoutItem.DropDownItems)
            {
                option.Checked = (DisplayLayout)option.Tag == settings.EffectiveLayout;
                option.Enabled = DisplaySettings.Supports(settings.Style, (DisplayLayout)option.Tag);
            }
            languageItem.Visible = !showFra && (!showItami || ShowHaneda);
            if (ShowHaneda) languageItem.Text = "切换语言";
            previousItem.Visible = nextItem.Visible = !showFra || !TopLevel || fra.CanTurn;
            pauseItem.Visible = true;
            xmnFilterItem.Visible = showXmn && settings.Source.Code == "XMN";
            domesticItem.Visible = internationalItem.Visible = bothItem.Visible = !showXmn && !showFra && !showItami && NativeCan;
            if (showItami)
            {
                var source = itami.Source;
                if (source == null) return;
                Text = (ShowHaneda ? "东京羽田出发 · " : "伊丹式机械翻页 · ") + source.Code;
                connection.Text = source.Label;
                if (itami.Error.Length > 0)
                    connection.Text += itami.Updated.HasValue ? " · 离线，显示上次数据" : " · 读取失败";
                else if (source.Live && itami.Updated.HasValue)
                    connection.Text += " · 更新 " + ItamiSources.Clock(source.LocalTime(itami.Updated.Value));
                connection.ForeColor = itami.Error.Length > 0 ? Color.FromArgb(255, 200, 133) : footer.ForeColor;
                clock.Text = ItamiSources.Clock(source.LocalTime(DateTimeOffset.UtcNow)) + " " + source.Code;
                refreshItem.Enabled = itami.CanRefresh;
                previousItem.Enabled = nextItem.Enabled = itami.CanTurn;
                pauseItem.Checked = itami.Paused;
                pinItem.Checked = TopMost;
                fullScreenItem.Checked = fullScreen;
                return;
            }
            if (showFra)
            {
                Text = "法兰克福机械翻页 · " + settings.Source.Code;
                connection.Text = settings.Source.Label;
                connection.ForeColor = footer.ForeColor;
                clock.Text = SourceNow.ToString("HH:mm") + " " + settings.Source.Code;
                refreshItem.Enabled = true;
                previousItem.Enabled = nextItem.Enabled = fra.CanTurn;
                pauseItem.Checked = fra.Paused;
                pinItem.Checked = TopMost;
                fullScreenItem.Checked = fullScreen;
                return;
            }
            if (showXmn)
            {
                connection.Text = settings.Source.Label;
                connection.ForeColor = footer.ForeColor;
                clock.Text = SourceNow.ToString("HH:mm", CultureInfo.InvariantCulture) + " " + settings.Source.Code;
                for (int i = 0; i < xmnFilterOptions.Length; i++)
                    xmnFilterOptions[i].Checked = (XmnFilter)i == xmn.Filter;
                refreshItem.Enabled = !xmn.Demo;
                previousItem.Enabled = nextItem.Enabled = xmn.CanTurn;
                pauseItem.Checked = xmn.Paused;
                pinItem.Checked = TopMost;
                fullScreenItem.Checked = fullScreen;
                return;
            }
            string status;
            if (refreshFailed)
                status = lastSuccess.HasValue ? (english ? "Offline · Last data" : "离线 · 上次数据") :
                    (english ? "Offline" : "离线");
            else if (lastSuccess.HasValue)
                status = english ? "Updated" : "更新";
            else
                status = english ? "Connecting…" : "连接中…";

            if (lastSuccess.HasValue)
                status += " " + settings.Source.LocalTime(lastSuccess.Value).ToString("HH:mm:ss", CultureInfo.InvariantCulture);

            bool canTurn = PageGroups(domesticPages, DomesticPanels) > 1 || PageGroups(internationalPages, InternationalPanels) > 1;
            if (paused)
                status += english ? "  ·  Paused" : "  ·  暂停";

            Text = "广州 T2 样式 · " + settings.Source.Code;
            connection.Text = settings.Source.Label + " · " + status;
            connection.ForeColor = refreshFailed ? Color.FromArgb(255, 200, 133) : footer.ForeColor;
            clock.Text = SourceNow.ToString("HH:mm", CultureInfo.InvariantCulture) + " " + settings.Source.Code;
            refreshItem.Enabled = !refreshing;
            previousItem.Enabled = nextItem.Enabled = canTurn;
            pauseItem.Checked = paused;
            pinItem.Checked = TopMost;
            fullScreenItem.Checked = fullScreen;
            domesticItem.Checked = traffic == Traffic.Domestic;
            internationalItem.Checked = traffic == Traffic.International;
            bothItem.Checked = traffic == Traffic.Both;
            bothItem.Enabled = panelCount >= 2;
        }

        private void MovePage(int direction)
        {
            if (!refreshFailed && lastSuccess.HasValue)
                UpdatePages();
            int domesticGroups = PageGroups(domesticPages, DomesticPanels);
            int internationalGroups = PageGroups(internationalPages, InternationalPanels);
            domesticPage = (domesticPage + direction + domesticGroups) % domesticGroups;
            internationalPage = (internationalPage + direction + internationalGroups) % internationalGroups;
            ShowLanguage(false);
        }

        private void SetTraffic(Traffic mode)
        {
            if (traffic == mode || (mode == Traffic.Both && panelCount == 1))
                return;
            traffic = mode;
            domesticPage = internationalPage = 0;
            UpdatePages();
            if (!fullScreen && WindowState == FormWindowState.Normal)
                FitWindowToPanels();
            ShowLanguage(false, false);
        }

        private void SetPanelCount(int count)
        {
            SelectLayout(count == 1 ? DisplayLayout.Single : count == 2 ? DisplayLayout.Across :
                count == 3 ? DisplayLayout.ThreeAcross : DisplayLayout.FourAcross);
        }

        private void FitWindowToPanels()
        {
            Rectangle area = Screen.FromControl(this).WorkingArea;
            int nonClientWidth = Width - ClientSize.Width;
            float aspect = board.Stacked ? BoardView.AspectForPanels(1) / panelCount : BoardView.AspectForPanels(panelCount);
            int desiredWidth = (int)(Math.Max(board.Height, 1) * aspect) + 8;
            int width = Math.Max(MinimumSize.Width, Math.Min(area.Width, desiredWidth + nonClientWidth));
            int x = Math.Max(area.Left, Math.Min(Left, area.Right - width));
            SetBounds(x, Top, width, Height);
        }

        private void TogglePause()
        {
            paused = !paused;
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
                FitXmnLayout();
                if (!showXmn && !showFra && !showItami && WindowState == FormWindowState.Normal)
                    FitWindowToPanels();
            }
            ShowLanguage(english, false);
        }

        protected override bool ProcessCmdKey(ref Message message, Keys keyData)
        {
#if PKX_SAVER
            if (screenSaver)
                return base.ProcessCmdKey(ref message, keyData);
#endif
            switch (keyData)
            {
                case Keys.E: ChangeVisibleLanguage(); return true;
                case Keys.F5: RefreshItemFromKeyboard(true); return true;
                case Keys.F9:
                    CycleStyleFromKeyboard();
                    return true;
                case Keys.F6:
                case Keys.F7:
                case Keys.F8:
                    if (showXmn || showFra || showItami || !NativeCan) return true;
                    return HandleCanKey(keyData);
                case Keys.Control | Keys.D1:
                case Keys.Control | Keys.D2:
                case Keys.Control | Keys.D3:
                case Keys.Control | Keys.D4:
                    return HandleCanKey(keyData);
                case Keys.F11: ToggleFullScreen(); return true;
                case Keys.Escape:
                    if (fullScreen) { ToggleFullScreen(); return true; }
                    break;
                case Keys.Space: PauseVisible(); return true;
                case Keys.Right:
                case Keys.PageDown: TurnVisible(1); return true;
                case Keys.Left:
                case Keys.PageUp: TurnVisible(-1); return true;
            }
            return base.ProcessCmdKey(ref message, keyData);
        }

        private bool HandleCanKey(Keys keys)
        {
            switch (keys)
            {
                case Keys.F6: SetTraffic(Traffic.Domestic); break;
                case Keys.F7: SetTraffic(Traffic.International); break;
                case Keys.F8: SetTraffic(Traffic.Both); break;
                case Keys.Control | Keys.D1: SetPanelCount(1); break;
                case Keys.Control | Keys.D2: SetPanelCount(2); break;
                case Keys.Control | Keys.D3: SetPanelCount(3); break;
                case Keys.Control | Keys.D4: SetPanelCount(4); break;
            }
            return true;
        }

        private async void CycleStyleFromKeyboard()
        {
            await SelectStyleAsync((DisplayStyle)(((int)settings.Style + 1) % DisplaySettings.StyleLabels.Length));
        }

        private async void RefreshItemFromKeyboard(bool manual = false)
        {
            await RefreshVisibleAsync(manual);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !released)
            {
                released = stop = true;
                xmn.Activate(false);
                fra.Activate(false);
                itamiBoard.Activate(false);
                haneda.Activate(false);
                timer.Dispose();
                closing.Cancel();
                feed.Dispose();
                closing.Dispose();
                menu.Dispose();
                if (ownsSources) itamiSources.Dispose();
#if PKX_SAVER
                saverAnimation.Dispose();
#endif
            }
            base.Dispose(disposing);
        }

    }
}
