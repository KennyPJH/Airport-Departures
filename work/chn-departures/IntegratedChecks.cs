using System;
using System.Collections;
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
            await WaitFor(() => !window.switching && window.Module != null, "initial integrated window");
            Require(window.Footer.Airports.Text == "机场 / 数据源" && window.Footer.Flights.Text == "航站楼", "separate selectors");
            Require(((ToolStripMenuItem)window.integratedMenu.Items[0]).DropDownItems.Count == 11, "all renderer options");
            await TrySelection(() => window.SelectIntegratedCategory(null), "category");
            await TrySelection(() => window.SelectDataTerminal("T3"), "terminal");
            await TrySelection(() => window.SelectIntegratedHours(8), "hours");
            await TrySelection(() => window.SelectIntegratedLayout(DisplayLayout.Single), "layout");
            var originalSource = window.dataSource;
            var rows = await originalSource.Read(8, CancellationToken.None);
            Require(rows.Count > 0 && rows.All(row => row.Terminal == "T3"), "terminal limits incoming data");
            bool tomorrow;
            Require(ItamiSources.SelectWindow(originalSource, rows, 1, out tomorrow).Count <
                ItamiSources.SelectWindow(originalSource, rows, 8, out tomorrow).Count, "time window filters the sample");
            foreach (var style in Styles)
            {
                await TrySelection(() => window.SelectIntegratedStyle(style.Key), style.Key);
                Require(window.Display.Controls.Count == 1, "one embedded window");
                Require(window.dataSource == originalSource && window.dataTerminal == "T3" &&
                    window.windowHours == 8 && window.screenLayout == DisplayLayout.Single, "style retains all data and layout choices");
                if (window.IsFidsStyle)
                    await WaitFor(() => FidsRowCount(window) > 0, style.Key + " renders XMN sample data");
                else
                    await WaitFor(() => NativeRowCount(window) > 0, style.Key + " renders XMN sample data");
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
            await window.SelectDataAirport(window.integratedFeeds.Airports.Single(item => item.Id == "ITM-demo"));
            Require(window.styleId == "FIDS-3" && window.windowHours == 8 &&
                window.screenLayout == DisplayLayout.Stacked && window.dataTerminal == "全部", "airport retains style, time and layout");
            await WaitFor(() => FidsRowCount(window) > 0, "same style shows a second airport");
            await window.SelectDataAirport(window.integratedFeeds.Airports.Single(item => item.Id == "XMN-demo"));
            Require(window.dataTerminal == "T3", "remember terminal per airport");
            await window.SelectIntegratedStyle("XMN");
            await window.SelectIntegratedLayout(PortraitFour);
            Require(window.Module.Preferences().Portrait && window.Module.Preferences().Panels == 4, "original XMN four portrait panels");
            await window.SelectIntegratedStyle("FIDS-2");
            Require(window.screenLayout == PortraitFour, "incompatible style retains requested layout");
            await window.SelectIntegratedStyle("XMN");
            Require(window.Module.Preferences().Portrait && window.Module.Preferences().Panels == 4, "restore previous layout");
            window.ToggleFullScreen();
            Require(window.FullScreen && !window.Footer.Visible, "integrated fullscreen");
            window.ToggleFullScreen();
        }

        private static int NativeRowCount(MainWindow window)
        {
            object owner = window.Module.Id == "XMN" ? (object)window.Module.Board : window.Module.Window;
            var rows = AirportModule.Get(owner, window.Module.Id == "XMN" ? "visibleFlights" : "departures") as ICollection;
            return rows == null ? 0 : rows.Count;
        }

        private static int FidsRowCount(MainWindow window)
        {
            var owner = window.integratedFids.IntegratedBoard;
            var rows = (window.FidsStyle == DisplayStyle.Guangzhou ? AirportModule.Get(window.integratedFids, "departures") :
                AirportModule.Get(owner, window.FidsStyle == DisplayStyle.Xiamen ? "visibleFlights" : "flights")) as ICollection;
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
