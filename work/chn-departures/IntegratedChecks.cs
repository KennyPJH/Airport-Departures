using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using PkxDepartures;

namespace ChnDepartures
{
    internal sealed partial class MainWindow
    {
        internal static void CheckIntegrated(string output)
        {
            Exception failed = null;
            using (var window = new MainWindow(testing: true, integrated: true))
            {
                window.StartPosition = FormStartPosition.Manual;
                window.Location = new Point(-18000, -18000);
                window.Shown += async (sender, args) =>
                {
                    try { await CheckIntegratedWindow(window, output); }
                    catch (Exception error) { failed = error; }
                    finally { window.Close(); }
                };
                Application.Run(window);
            }
            if (failed != null) throw new InvalidOperationException("Integrated window regression", failed);
        }

        private static async Task CheckIntegratedWindow(MainWindow window, string output)
        {
            CheckFullDayWindow();
            await CheckAllTerminals(window.integratedFeeds);
            await WaitFor(() => !window.switching && window.Module != null, "initial integrated window");
            Require(window.Footer.Airports.Text == "机场 / 数据源" && window.Footer.Flights.Text == "航站楼", "separate selectors");
            var airports = ((ToolStripMenuItem)window.integratedMenu.Items[1]).DropDownItems;
            Require(airports.Count == 8 && airports.Cast<ToolStripItem>().All(item => !item.Text.Contains("演示")) &&
                window.Footer.Airports.DropDownItems.Count == airports.Count, "both desktop menus list only real airports");
            var styleMenu = (ToolStripMenuItem)window.integratedMenu.Items[0];
            Require(styleMenu.DropDownItems.Count == 9 &&
                styleMenu.DropDownItems.Cast<ToolStripItem>().Count(item => item.Text.StartsWith("厦门高崎", StringComparison.Ordinal)) == 1 &&
                styleMenu.DropDownItems.Cast<ToolStripItem>().Count(item => item.Text.StartsWith("广州白云", StringComparison.Ordinal)) == 2,
                "one Xiamen style and the two original Guangzhou terminals");
            CheckMenu(window);
            var pause = (ToolStripMenuItem)AirportModule.Get(window.Module.Window, "pauseItem");
            bool paused = (bool)AirportModule.Get(window.Module.Window, "paused");
            pause.PerformClick();
            Require((bool)AirportModule.Get(window.Module.Window, "paused") != paused, "top-level pause still calls the original handler");
            pause.PerformClick();
            ClickFooter(window.Footer.Categories, "全部");
            await WaitFor(() =>
            {
                bool? category = window.international;
                return !window.switching && !category.HasValue;
            }, "footer category selector");
            await TrySelection(() => window.SelectDataTerminal("T3"), "terminal");
            ClickFooter(window.Footer.TimeWindow, "24 小时");
            await WaitFor(() => !window.switching && window.windowHours == 24, "footer time-window selector");
            Require(((ToolStripMenuItem)window.integratedMenu.Items[4]).DropDownItems.Cast<ToolStripMenuItem>()
                .Single(item => item.Text == "24 小时").Checked, "the right-click menu reflects the 24-hour selection");
            ClickFooter(window.Footer.Layouts, LayoutName(DisplayLayout.Single));
            Require(window.screenLayout == DisplayLayout.Single, "footer layout selector");
            CheckFooterSelectors(window);
            var originalSource = window.dataSource;
            var rows = await originalSource.Read(8, CancellationToken.None);
            Require(rows.Count > 0 && rows.All(row => row.Terminal == "T3"), "terminal limits incoming data");
            bool tomorrow;
            Require(ItamiSources.SelectWindow(originalSource, rows, 1, out tomorrow).Count <
                ItamiSources.SelectWindow(originalSource, rows, 8, out tomorrow).Count, "time window filters the sample");
            ClickFooter(window.Footer.Styles, "北京首都 T2");
            await WaitFor(() => !window.switching && window.styleId == "PEK_T2", "footer UI selector");
            foreach (var style in Styles)
            {
                await TrySelection(() => window.SelectIntegratedStyle(style.Key), style.Key);
                Require(window.Display.Controls.Count == 1, "one embedded window");
                var defaults = DefaultFeed(style.Key);
                bool? category = window.international;
                Require(window.dataAirport.Id == defaults.Key && window.dataTerminal == defaults.Value &&
                    window.windowHours == 24 && window.screenLayout == DisplayLayout.Single && !category.HasValue,
                    style.Key + " selects its default airport and terminal while retaining the display choices");
                CheckMenu(window);
                foreach (var items in new[] { window.Footer.Flights.DropDownItems,
                    ((ToolStripMenuItem)window.integratedMenu.Items[2]).DropDownItems,
                    window.Footer.Categories.DropDownItems, ((ToolStripMenuItem)window.integratedMenu.Items[3]).DropDownItems })
                    Require(items.Cast<ToolStripItem>().Any(item => item.Text == "全部"), "Both desktop menus offer the full scope");
                if (style.Key == "FIDS-2")
                {
                    Require(window.Footer.Styles.DropDownItems.Cast<ToolStripItem>().Any(item => item.Text == "法兰克福·FRA T1"),
                        "FRA mechanical style identifies Terminal 1");
                    Require(window.Footer.Flights.DropDownItems.Cast<ToolStripItem>().Select(item => item.Text)
                        .SequenceEqual(new[] { "全部", "T1", "T3" }), "FRA lists the operating terminals and the airport-wide scope");
                    foreach (string terminal in new[] { "全部", "T3", "T1" })
                    {
                        await window.SelectDataTerminal(terminal);
                        Require(window.styleId == "FIDS-2" && window.dataSource.Code == (terminal == "全部" ? "FRA" : "FRA " + terminal),
                            "FRA terminal selection changes the feed independently of the style");
                    }
                }
                await window.SelectDataAirport(window.integratedFeeds.Airports.Single(item => item.Id == "XMN"));
                await window.SelectDataTerminal("T3");
                Require(window.styleId == style.Key && window.dataTerminal == "T3", "explicit airport override still works");
                if (window.IsFidsStyle)
                {
                    await WaitFor(() => FidsRowCount(window) > 0, style.Key + " renders XMN sample data");
                    CheckFidsPageMenu(window);
                }
                else
                {
                    await WaitFor(() => NativeRowCount(window) > 0, style.Key + " renders XMN sample data");
                    if (style.Key != "HKG")
                    {
                        var pages = (IEnumerable)AirportModule.Get(window.Module.Window, "domesticPages");
                        var flights = pages.Cast<IEnumerable>().SelectMany(page => page.Cast<object>())
                            .Select(row => AirportModule.Get(row, "Flight")).Where(row => row != null);
                        Require(flights.Select(row => (bool)AirportModule.Get(row, "International")).Distinct().Count() == 2,
                            style.Key + " renders both categories in its selected layout");
                    }
                }
                window.UpdateIntegratedFooter();
                Require(window.Footer.Identity.Text == "厦门 · 高崎机场 · T3" &&
                    window.Footer.UpdateStatus.Text.StartsWith("更新 ", StringComparison.Ordinal) &&
                    window.Footer.UpdateStatus.Text.Length == 11 &&
                    window.Footer.Clock.Text.EndsWith(" UTC+8", StringComparison.Ordinal),
                    style.Key + " uses the original footer status and a single airport name");
                if (style.Key == "FIDS-0")
                {
                    CaptureFooter(window, output);
                    await CaptureXiamenEnglish(window, output);
                }
                if (style.Key == "FIDS-2" || style.Key == "PEK_T2")
                {
                    if (style.Key == "FIDS-2")
                    {
                        var board = window.integratedFids.IntegratedBoard;
                        await WaitFor(() => ((char[])AirportModule.Get(board, "current")).SequenceEqual((char[])AirportModule.Get(board, "target")),
                            "FRA mechanical animation settles", 12000);
                    }
                    window.UpdateIntegratedFooter();
                    using (var bitmap = new Bitmap(window.Width, window.Height))
                    {
                        window.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
                        bitmap.Save(Path.Combine(output, "integrated-" + style.Key + "-XMN.png"));
                    }
                }
            }
            await window.SelectIntegratedLayout(DisplayLayout.Stacked);
            await window.SelectDataAirport(window.integratedFeeds.Airports.Single(item => item.Id == "ITM"));
            Require(window.styleId == "FIDS-3" && window.windowHours == 24 &&
                window.screenLayout == DisplayLayout.Stacked && window.dataTerminal == "全部", "airport retains style, time and layout");
            await WaitFor(() => FidsRowCount(window) > 0, "same style shows a second airport");
            await window.SelectDataAirport(window.integratedFeeds.Airports.Single(item => item.Id == "XMN"));
            Require(window.dataTerminal == "T3", "remember terminal per airport");
            await window.SelectIntegratedStyle("FIDS-0");
            await window.SelectIntegratedLayout(PortraitFour);
            var xmn = window.integratedFids.IntegratedBoard;
            Require(xmn is XmnBoard && (bool)AirportModule.Get(xmn, "Portrait") &&
                (int)AirportModule.Get(xmn, "PanelCount") == 4, "FIDS Xiamen four portrait panels");
            await window.SelectIntegratedStyle("FIDS-2");
            Require(window.screenLayout == PortraitFour, "incompatible style retains requested layout");
            await window.SelectIntegratedStyle("FIDS-0");
            xmn = window.integratedFids.IntegratedBoard;
            Require((bool)AirportModule.Get(xmn, "Portrait") && (int)AirportModule.Get(xmn, "PanelCount") == 4,
                "restore previous layout");
            window.ToggleFullScreen();
            Require(window.FullScreen && !window.Footer.Visible, "integrated fullscreen");
            window.ToggleFullScreen();
        }

        private static async Task CheckAllTerminals(IntegratedFeeds feeds)
        {
            var now = new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.FromHours(8));
            Func<string, bool, FlapDeparture> flight = (number, international) =>
            {
                var row = ItamiSources.Make(number, "CA", now, "北京", "Beijing", null, "", "", "");
                row.Terminal = international ? "T3" : "T2";
                row.International = international;
                return row;
            };
            var terminal2 = flight("CA111", false);
            var terminal3 = flight("CA222", true);
            var airport = IntegratedFeeds.WithAllTerminals("PEK", "Test",
                new KeyValuePair<string, FlapSource>("T2", new FlapSource("T2", "PEK", "China Standard Time",
                    (hours, token) => Task.FromResult(new List<FlapDeparture> { terminal2 }))),
                new KeyValuePair<string, FlapSource>("T3", new FlapSource("T3", "PEK", "China Standard Time",
                    (hours, token) => Task.FromResult(new List<FlapDeparture> { terminal3, terminal2 }))));
            var all = await feeds.Select(airport, "全部", null).Read(4, CancellationToken.None);
            var internationalOnly = await feeds.Select(airport, "全部", true).Read(4, CancellationToken.None);
            Require(all.Select(row => row.Terminal).OrderBy(id => id).SequenceEqual(new[] { "T2", "T3" }) &&
                internationalOnly.SequenceEqual(new[] { terminal3 }), "All terminals are merged, deduplicated, and independently filtered by category");
        }

        private static void CheckFullDayWindow()
        {
            var now = new DateTimeOffset(2026, 11, 30, 22, 0, 0, TimeSpan.FromHours(8));
            var rows = new[] { 23 * 60, 24 * 60, 25 * 60 }.Select((minutes, index) =>
                ItamiSources.Make("MF" + index, "MF", now.AddMinutes(minutes), "厦门", "Xiamen", null, "", "", "")).ToList();
            bool tomorrow;
            var selected = ItamiSources.InWindow(rows, now, 24, out tomorrow);
            Require(tomorrow && selected.Select(row => row.Number).SequenceEqual(new[] { "MF0" }),
                "the full-day window reaches across midnight and ends 24 hours from now even when today's flights are over");
        }

        private static void ClickFooter(ToolStripDropDownButton selector, string label)
        {
            selector.DropDownItems.Cast<ToolStripItem>().Single(item => item.Text == label).PerformClick();
        }

        private static void CheckFooterSelectors(MainWindow window)
        {
            var footer = window.Footer;
            var selectors = new[] { footer.Styles, footer.Airports, footer.Flights, footer.Categories, footer.TimeWindow, footer.Layouts };
            for (int index = 0; index < selectors.Length; index++)
            {
                var button = selectors[index];
                var menu = (ToolStripMenuItem)window.integratedMenu.Items[index];
                Func<ToolStripItemCollection, string[]> options = items => items.Cast<ToolStripMenuItem>()
                    .Select(item => item.Text + "|" + item.Checked).ToArray();
                Require(footer.Items.Contains(button) && button.Text == menu.Text && button.Enabled == menu.Enabled &&
                    options(button.DropDownItems).SequenceEqual(options(menu.DropDownItems)),
                    button.Text + " has the same choices and selection in both menus");
            }
        }

        private static void CaptureFooter(MainWindow window, string output)
        {
            var original = window.Size;
            try
            {
                foreach (int width in new[] { original.Width, window.MinimumSize.Width })
                {
                    window.Width = width;
                    window.PerformLayout();
                    var footer = window.Footer;
                    footer.PerformLayout();
                    Require(footer.Items.Cast<ToolStripItem>().All(item =>
                        item.Placement == ToolStripItemPlacement.Main && footer.ClientRectangle.Contains(item.Bounds)),
                        "all footer entries fit at width " + width);
                    using (var bitmap = new Bitmap(footer.Width, footer.Height))
                    {
                        footer.DrawToBitmap(bitmap, footer.ClientRectangle);
                        bitmap.Save(Path.Combine(output, "integrated-footer-" + width + ".png"));
                    }
                }
            }
            finally { window.Size = original; }
        }

        private static async Task CaptureXiamenEnglish(MainWindow window, string output)
        {
            var board = (XmnBoard)window.integratedFids.IntegratedBoard;
            if (!board.English) FidsCommand(window, "language").PerformClick();
            Require(board.English && ((Font)AirportModule.Get(board, "englishDataFont")).Name.Contains("Roboto") &&
                ((Font)AirportModule.Get(board, "gateFont")).Style == FontStyle.Bold, "Xiamen keeps Roboto for English data and bold Segoe UI for the gate");
            foreach (var layout in new[] { DisplayLayout.Single, DisplayLayout.Portrait })
            {
                await window.SelectIntegratedLayout(layout);
                Require(board.Portrait == (layout == DisplayLayout.Portrait), "Xiamen capture uses the requested layout");
                using (var image = new Bitmap(board.Width, board.Height))
                {
                    board.DrawToBitmap(image, board.ClientRectangle);
                    image.Save(Path.Combine(output, "integrated-xmn-english-" + layout + ".png"));
                }
            }
            await window.SelectIntegratedLayout(DisplayLayout.Single);
        }

        private static void CheckMenu(MainWindow window)
        {
            var items = window.integratedMenu.Items;
            CheckFooterSelectors(window);
            using (var fidsMenu = new ContextMenuStrip())
            {
                Require(window.integratedMenu.Font.Equals(fidsMenu.Font) && !window.integratedMenu.Font.Bold &&
                    items.Cast<ToolStripItem>().All(item => item.Font.Equals(fidsMenu.Font)),
                    "right-click menu and top-level commands use the FIDS default menu font");
                var airportMenu = (ToolStripMenuItem)items[1];
                Require(airportMenu.DropDownItems.Cast<ToolStripItem>().All(item => item.Font.Equals(fidsMenu.Font)),
                    "nested airport items use the FIDS menu font");
            }
            Require(items.Cast<ToolStripItem>().All(item => item.Text != "原版显示选项"), "original options are no longer grouped");
            if (window.integratedFids != null)
            {
                foreach (string name in new[] { "refresh", "previous", "next", "pause", "language" })
                    Require(items.Contains(FidsCommand(window, name)), name + " is mounted in the shared FIDS menu");
                return;
            }
            var refresh = (ToolStripItem)AirportModule.Get(window.Module.Window, "refreshItem");
            Require(items.Contains(refresh) && window.Module.Menu.Items.Count == 0,
                "original refresh is mounted at the top level");
        }

        private static ToolStripMenuItem FidsCommand(MainWindow window, string name)
        {
            return (ToolStripMenuItem)AirportModule.Get(window.integratedFids, name + "Item");
        }

        private static void CheckFidsPageMenu(MainWindow window)
        {
            window.integratedFids.RefreshIntegratedMenuCommands();
            var board = window.integratedFids.IntegratedBoard;
            var previous = FidsCommand(window, "previous");
            var next = FidsCommand(window, "next");
            var pause = FidsCommand(window, "pause");
            var language = FidsCommand(window, "language");
            bool canTurn = (bool)AirportModule.Get(board, "CanTurn");
            Require(previous.Available && next.Available && previous.Enabled == canTurn && next.Enabled == canTurn,
                window.FidsStyle + " paging commands track available pages (can turn: " + canTurn +
                ", previous: " + previous.Available + "/" + previous.Enabled + ", next: " + next.Available + "/" + next.Enabled + ")");
            Require(pause.Available == (window.FidsStyle != DisplayStyle.Frankfurt) &&
                language.Available == (window.FidsStyle == DisplayStyle.Xiamen),
                "FIDS exposes pause and language where the renderer supports them");
            if (pause.Available)
            {
                bool paused = (bool)AirportModule.Get(board, "Paused");
                pause.PerformClick();
                Require((bool)AirportModule.Get(board, "Paused") != paused && pause.Checked != paused,
                    "the FIDS menu pauses the active renderer");
                pause.PerformClick();
            }
            if (board is XmnBoard)
            {
                var rows = (XmnFlight[])AirportModule.Get(board, "visibleFlights");
                AirportModule.Set(board, "visibleFlights", rows.Concat(rows).Concat(rows).ToArray());
                try
                {
                    window.integratedFids.RefreshIntegratedMenuCommands();
                    int page = (int)AirportModule.Get(board, "page");
                    next.PerformClick();
                    Require((int)AirportModule.Get(board, "page") != page, "next advances the FIDS board");
                    previous.PerformClick();
                    Require((int)AirportModule.Get(board, "page") == page, "previous returns to the original FIDS page");
                }
                finally
                {
                    AirportModule.Set(board, "visibleFlights", rows);
                    window.integratedFids.RefreshIntegratedMenuCommands();
                }
            }
        }

        private static int NativeRowCount(MainWindow window)
        {
            var rows = AirportModule.Get(window.Module.Window, "departures") as ICollection;
            return rows == null ? 0 : rows.Count;
        }

        private static int FidsRowCount(MainWindow window)
        {
            var owner = window.integratedFids.IntegratedBoard;
            var rows = AirportModule.Get(owner, window.FidsStyle == DisplayStyle.Xiamen ? "visibleFlights" : "flights") as ICollection;
            return rows == null ? 0 : rows.Count;
        }

        private static async Task TrySelection(Func<Task> work, string selection)
        {
            try { await work(); }
            catch (Exception error) { throw new InvalidOperationException("Changing " + selection, error); }
        }

        private static async Task WaitFor(Func<bool> done, string description, int timeout = 5000)
        {
            var timer = Stopwatch.StartNew();
            while (!done() && timer.ElapsedMilliseconds < timeout)
                await Task.Delay(15);
            Require(done(), description);
        }

        private static void Require(bool condition, string description)
        {
            if (!condition) throw new InvalidOperationException("Integrated check: " + description);
        }
    }
}
