using System;
using System.Collections;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Threading;
using System.Windows.Forms;

namespace ChnDepartures
{
    internal static class ChnChecks
    {
        private static string output;
        private static void Check(bool value, string message) { if (!value) throw new Exception(message); }
        private static void Pump(int ms = 150)
        {
            DateTime end = DateTime.UtcNow.AddMilliseconds(ms);
            while (DateTime.UtcNow < end) { Application.DoEvents(); Thread.Sleep(2); }
        }
        private static void Save(MainWindow window, string name)
        {
            using (var image = new Bitmap(window.Width, window.Height))
            {
                window.DrawToBitmap(image, new Rectangle(0, 0, image.Width, image.Height));
                image.Save(Path.Combine(output, name + ".png"));
            }
        }
        private static void Layout(MainWindow window, string label)
        {
            window.UpdateFooter(); window.PerformLayout(); Pump(25);
            var footer = window.Footer;
            foreach (ToolStripItem item in footer.Items)
            {
                Check(item.Placement == ToolStripItemPlacement.Main && item.Bounds.Left >= 0 && item.Bounds.Right <= footer.Width &&
                    item.Bounds.Top >= 0 && item.Bounds.Bottom <= footer.Height, label + ": footer item overflow " + item.Text + " " + item.Bounds + " footer=" + footer.Size);
            }
            Check(footer.Identity.Height >= footer.Font.Height, label + ": identity collapsed");
            Check(footer.Options.Visible && footer.Options.Text == "选项", label + ": missing options");
            Check(footer.Airports.Text == "选择机场" && footer.Flights.Text == "选择航站楼/航班", label + ": selector captions changed");
            Check(footer.Clock.Text.EndsWith(" UTC+8") && footer.Clock.Text.Length == 11, label + ": unified clock");
            Check(footer.Identity.Text == window.Airport.Identity(window.Selection), label + ": identity does not match selection");
            Check(!window.Airport.Name.Contains("国际"), "Airport name still includes 国际");
            Check(footer.Options.Bounds.Right == footer.ClientSize.Width - footer.Padding.Right, label + ": options group is not right-aligned");
            Check(!((Control)AirportModule.Get(window.Module.Window, "footer")).Visible, label + ": old footer visible");
            Check(window.Module.Window.Bounds == window.Display.ClientRectangle, label + ": embedded board bounds changed " + window.Module.Window.Bounds + " vs " + window.Display.ClientRectangle);
            object traffic = AirportModule.Get(window.Module.Window, "traffic");
            Check(traffic == null || traffic.ToString() != "Both", label + ": mixed mode enabled");
            object both = AirportModule.Get(window.Module.Window, "bothItem");
            Check(both == null || ((ToolStripItem)both).Owner == null, label + ": mixed mode remains in menu");
            Check(ReferenceEquals(footer.Options.DropDown, window.Module.Menu), label + ": original settings menu disconnected");
        }
        private static void CheckTextMargins(MainWindow window)
        {
            var footer = window.Footer;
            using (var image = new Bitmap(footer.Width, footer.Height))
            {
                footer.DrawToBitmap(image, footer.ClientRectangle);
                Func<Rectangle, bool, int> edge = (bounds, first) =>
                {
                    int result = first ? int.MaxValue : -1;
                    for (int y = bounds.Top; y < Math.Min(image.Height, bounds.Bottom); y++)
                        for (int x = bounds.Left; x < Math.Min(image.Width, bounds.Right); x++)
                        {
                            Color pixel = image.GetPixel(x, y);
                            if (Math.Abs(pixel.R - footer.ForeColor.R) < 20 && Math.Abs(pixel.G - footer.ForeColor.G) < 20 && Math.Abs(pixel.B - footer.ForeColor.B) < 20)
                                result = first ? Math.Min(result, x) : Math.Max(result, x);
                        }
                    return result;
                };
                int left = edge(footer.Identity.Bounds, true);
                int right = footer.Width - 1 - edge(footer.Options.Bounds, false);
                Check(Math.Abs(left - right) <= 4, "Unbalanced visible text margins: city=" + left + ", options=" + right);
                File.AppendAllText(Path.Combine(output, "margins.txt"), window.Selection.Id + " left=" + left + " right=" + right + "\r\n");
            }
        }
        private static void ModuleHashes(string manifest)
        {
            foreach (string line in File.ReadLines(manifest).Skip(1))
            {
                string[] parts = line.Split('\t');
                using (var stream = File.OpenRead(AirportModule.PathFor(parts[0])))
                using (var sha = SHA256.Create())
                    Check(BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "") == parts[2], "Runtime module hash mismatch: " + parts[0]);
                Check(AirportModule.AssemblyFor(parts[0]).GetName().Version.ToString() == parts[1], "Module version changed: " + parts[0]);
            }
        }
        private static void CheckPekDestinationLanguages()
        {
            var t2 = AirportModule.AssemblyFor("PEK_T2").GetType("PekT2Departures.DestinationNames", true);
            var nameLookup = t2.GetMethod("For", BindingFlags.Public | BindingFlags.Static);
            var singapore = nameLookup.Invoke(null, new object[] { "SIN", "", "" });
            Check(IntegratedFeeds.Value(singapore, "English") == "Singapore", "PEK T2 name lookup can initialize");
            var karachi = nameLookup.Invoke(null, new object[] { "KHI", "", "Karachi" });
            Check(IntegratedFeeds.Value(karachi, "Native") == "Karachi", "PEK T2 tolerates a missing optional destination");

            using (var module = new AirportModule("PEK_T3", true))
            using (var image = new Bitmap(1000, 246))
            using (var graphics = Graphics.FromImage(image))
            {
                var assembly = AirportModule.AssemblyFor("PEK_T3");
                var feedType = assembly.GetType("PekDepartures.AirportFeed", true);
                var rawType = assembly.GetType("PekFlightNetwork.PekFlight", true);
                var rowType = assembly.GetType("PekDepartures.BoardRow", true);
                var convert = typeof(LegacyFlightAdapter).GetMethod("ConvertRow", BindingFlags.Static | BindingFlags.NonPublic);
                var source = new PkxDepartures.FlapSource("Test data", "PEK", "China Standard Time", null, false);
                var examples = new[]
                {
                    new { Code = "SIN", Number = "CA975", Chinese = "新加坡", English = "Singapore", Native = "Singapore", Locale = "en" },
                    new { Code = "KHI", Number = "CA945", Chinese = "卡拉奇", English = "Karachi", Native = "کراچی", Locale = "ur" },
                    new { Code = "ISB", Number = "CA946", Chinese = "伊斯兰堡", English = "Islamabad", Native = "اسلام آباد", Locale = "ur" }
                };
                AirportModule.Set(module.Board, "nativeLanguage", true);
                AirportModule.Set(module.Board, "drawingInternational", true);
                using (var feed = (IDisposable)Activator.CreateInstance(feedType, true))
                {
                    for (int i = 0; i < examples.Length; i++)
                    {
                        var example = examples[i];
                        var raw = Activator.CreateInstance(rawType, true);
                        foreach (var value in new[] { "dep_airport=PEK", "dep_terminal=T3", "flight_mvin=D", "flight_line=I",
                            "flight_no=" + example.Number, "arr_airport=" + example.Code, "plan_dep_time=2026-11-30 11:00",
                            "flight_status_desc=正在登机" })
                        {
                            string[] parts = value.Split('=');
                            rawType.GetProperty(parts[0]).SetValue(raw, parts[1], null);
                        }
                        var rawFlights = Array.CreateInstance(rawType, 1);
                        rawFlights.SetValue(raw, 0);
                        var parsed = ((IList)AirportModule.Call(feed, "Parse", rawFlights))[0];
                        var row = PkxDepartures.ItamiSources.Make(example.Number, "CA",
                            DateTimeOffset.Now, example.Chinese, example.English, null, "正在登机", "Boarding", "E15");
                        row.Original = parsed;
                        var flight = convert.Invoke(null, new object[] { row, parsed.GetType(), source, true });
                        Check(IntegratedFeeds.Value(flight, "NativeDestination") == example.Native &&
                            IntegratedFeeds.Value(flight, "Locale") == example.Locale, example.Code + " PEK third language survives the adapter");
                        Check(IntegratedFeeds.Value(parsed, "Destination") == example.Chinese &&
                            IntegratedFeeds.Value(parsed, "EnglishDestination") == example.English, example.Code + " bilingual names");

                        // Exercise the renderer with a differently labelled external feed.
                        if (example.Code != "ISB")
                        {
                            row.Original = null;
                            row.Destination = example.Code == "SIN" ? "シンガポール" : "Karachi";
                            row.English = example.English.ToUpperInvariant() + "(" + example.Code + ")";
                            flight = convert.Invoke(null, new object[] { row, parsed.GetType(), source, true });
                        }
                        var boardRow = Activator.CreateInstance(rowType, true);
                        AirportModule.Set(boardRow, "Flight", flight);
                        AirportModule.Call(module.Board, "DrawRow", graphics, boardRow, 78f * i, true, 0L);
                        var cache = (IDictionary)AirportModule.Get(module.Board, "textLayouts");
                        var layout = cache[Tuple.Create(example.Native, (Font)AirportModule.Get(module.Board, "yahei"))];
                        Check(layout != null, example.Code + " drew the expected destination");
                        var run = ((Array)AirportModule.Get(layout, "Runs")).GetValue(0);
                        Check((bool)AirportModule.Get(run, "RightToLeft") == (example.Locale == "ur") &&
                            ((RectangleF)AirportModule.Get(run, "Ink")).Width > 0, example.Code + " script layout");
                    }
                }
                image.Save(Path.Combine(output, "pek-t3-destination-languages.png"));
            }
        }

        private static void CheckXmnSource()
        {
            string html = "<select name=\"ddlDomesticCity\"><option value=\"SHE\">S- 沈阳</option><option value=\"WNZ\">W- 温州</option></select>" +
                "<div class=\"lkzn_conent_righta3\"><ul><li><a>MF8039<br>NS8039</a><a>厦门航空</a><a>T3</a><a>温州</a><a>沈阳</a><a>6:05</a><a></a><a>9:00</a><a></a><a>允许登机</a><a>05</a></li></ul></div>" +
                "<h3>数据刷新时间:2026/11/27 05:55:00</h3>";
            var data = PkxDepartures.XmnFeed.Parse(html);
            var row = data.Flights.Single();
            Check(row.Number == "MF8039" && row.SharedNumbers.Single() == "NS8039" && row.Terminal == "T3" && row.Gate == "05" &&
                row.Via == "温州" && row.Destination == "沈阳" && row.Planned == TimeSpan.FromMinutes(365) && row.Status == "正在登机" &&
                row.Boarding == TimeSpan.FromMinutes(325), "Existing official source mapping preserved");

            var duplicate = PkxDepartures.XmnFeed.Parse(html.Replace("NS8039", "CZ8039").Replace("<a>05</a>", "<a></a>"))
                .Flights.Single();
            var evening = new PkxDepartures.XmnFlight { Number = "MF8123", Planned = TimeSpan.FromHours(23) };
            var nextMorning = PkxDepartures.XmnFeed.Parse(html).Flights.Single();
            data.Flights.AddRange(new[] { duplicate, evening, nextMorning });
            data.Total = 4;
            PkxDepartures.XmnFeed.CompleteSnapshot(data);
            Check(data.Flights.SequenceEqual(new[] { row, evening, nextMorning }) &&
                row.SharedNumbers.SequenceEqual(new[] { "NS8039", "CZ8039" }) && row.Gate == "05" &&
                row.PlannedAt == data.Published.Date.AddMinutes(365) && nextMorning.PlannedAt == row.PlannedAt.Value.AddDays(1),
                "XMN merges duplicate rows on the same date and keeps the next day's flight");
        }

        [STAThread] private static int Main(string[] args)
        {
            FidsModuleLoader.Register();
            return Run(args);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int Run(string[] args)
        {
            output = args[0]; Directory.CreateDirectory(output);
            AppDomain.CurrentDomain.UnhandledException+=(s,e)=>File.WriteAllText(Path.Combine(output,"unhandled.txt"),e.ExceptionObject.ToString());
            try
            {
                Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
                if (args.Contains("--live")) return Live();
                if (args.Contains("--integrated"))
                {
                    MainWindow.CheckIntegrated(output);
                    return 0;
                }
                ModuleHashes(args[1]);
                CheckPekDestinationLanguages();
                CheckXmnSource();
                AirlineLogoChecks.Run(output);
                ChnSaverChecks.Run(output);
                using (var window = new MainWindow(true))
                {
                    window.Opacity = 0;
                    window.Show(); Pump(250);
                    Layout(window, "Startup");
                    foreach(string airport in new[]{"PEK","PKX","CAN","HKG"})
                    {
                        window.SelectAirport(airport);Pump(100);
                        string expected=airport=="PEK"?"PEK-T3-D":airport=="PKX"?"PKX-D":airport=="CAN"?"CAN-T2-D":"HKG-T1-I";
                        Check(window.Selection.Id==expected,"Default terminal/traffic for "+airport+": "+window.Selection.Id);
                        Check((int)AirportModule.Get(window.Module.Window,"panelCount")==3,"Three default panels for "+airport);
                    }

                    foreach (var airport in AirportCatalog.All.Where(item => item.Id != "XMN"))
                    {
                        foreach (var selection in airport.Selections)
                        {
                            window.SelectFlight(selection.Id); Pump(200);
                            Check(window.Module.Started, "Original module startup did not run: " + selection.Module);
                            Layout(window, selection.Id);
                            CheckTextMargins(window);
                            Check(window.Footer.Flights.DropDownItems.Count == airport.Selections.Length, "Terminal menu count");
                            if (airport.Id == "PKX") Check(!window.Footer.Identity.Text.Contains("T1"), "Single-terminal PKX has T1");
                            if(selection.Module=="CAN_T3") Check((int)AirportModule.Get(window.Module.Window,"panelCount")==3,"CAN T3 default three panels");
                            if(selection.Module=="HKG")Check(window.Footer.Identity.Text == "香港 · 赤鱲角機場 · 離港","HKG departure identity");
                            window.RouteKey(Keys.F8); Layout(window, selection.Id + " F8");
                            string identity = window.Footer.Identity.Text;
                            window.RouteKey(Keys.E); Pump(50); Layout(window, selection.Id + " English");
                            Check(window.Footer.Identity.Text == identity, "Body language changed footer identity language");
                            Save(window, selection.Id);
                            Console.WriteLine("PASS " + selection.Id + " " + window.Footer.Identity.Text);
                        }
                    }
                    window.SelectFlight("PKX-D");
                    AirportModule.Set(window.Module.Window, "lastSuccess", (DateTimeOffset?)new DateTimeOffset(2026, 11, 27, 12, 34, 56, TimeSpan.FromHours(8)));
                    AirportModule.Set(window.Module.Window, "refreshing", false);
                    window.UpdateFooter();
                    Check(window.Footer.UpdateStatus.Text == "更新 12:34:56", "Last update timestamp");
                    AirportModule.Set(window.Module.Window, "refreshing", true);
                    window.UpdateFooter();
                    Check(window.Footer.UpdateStatus.Text == "正在更新 12:34:56", "Updating timestamp");
                    foreach (int width in new[] { 1680, 1280, 1000, 720, 1920, 1000 })
                    {
                        window.Size = new Size(width, 840); Pump(100);
                        Layout(window, "Width " + width);
                    }
                    Save(window, "footer-narrow");
                    window.ToggleFullScreen(); Pump(100);
                    Check(window.FullScreen && !window.Footer.Visible, "Host fullscreen");
                    window.ToggleFullScreen(); Pump(100); Layout(window, "Fullscreen restoration");
                    window.SelectFlight("PEK-T2-D"); Pump(100);
                    window.RouteKey(Keys.Control | Keys.D1);
                    Check((int)AirportModule.Get(window.Module.Window, "panelCount") == 4, "PEK T2 must remain 2x2");
                    window.RouteKey(Keys.F7); Pump(100);
                    Check(window.Selection.Id == "PEK-T2-I", "F7 selection/identity mismatch");
                    window.RouteKey(Keys.F6); Pump(100);
                    Check(window.Selection.Id == "PEK-T2-D", "F6 selection/identity mismatch");
                    window.Activate(); window.Module.Window.Focus(); Pump(50);
                    var key = Message.Create(window.Module.Board.Handle, 0x100, (IntPtr)Keys.F8, IntPtr.Zero);
                    Check(window.PreFilterMessage(ref key), "Embedded window intercepted F8 before host");
                    Layout(window, "Native mixed-mode shortcut interception");
                    var doubleClick = Message.Create(window.Module.Board.Handle, 0x203, IntPtr.Zero, IntPtr.Zero);
                    Check(window.PreFilterMessage(ref doubleClick) && window.FullScreen, "Native board double-click did not expand host");
                    window.RouteKey(Keys.Escape); Layout(window, "Double-click fullscreen restoration");
                    window.Close(); Pump(100);
                }
                using (var icon = new Bitmap(Path.Combine(Path.GetDirectoryName(args[1]), "Airport-Departures-icon.png")))
                {
                    Color[] expected = { Color.FromArgb(212,111,58), Color.FromArgb(255,212,53), Color.FromArgb(0,153,235), Color.FromArgb(0,230,0) };
                    for (int row = 0; row < 4; row++) Check(icon.GetPixel(47 * 4, (9 + row * 14) * 4).ToArgb() == expected[row].ToArgb(), "Four-colour icon row " + row);
                }
                MainWindow.CheckIntegrated(output);
                File.WriteAllText(Path.Combine(output, "result.txt"), "PASS: runtime module hashes and versions, 14-entry saver rotation, airport-first desktop menus, terminal-specific styles, manual style overrides, top-level menu commands, cross-source rendering and fullscreen.\r\n");
                return 0;
            }
            catch (Exception error)
            {
                while (error is System.Reflection.TargetInvocationException) error = error.InnerException;
                File.WriteAllText(Path.Combine(output, "error.txt"), error.ToString());
                Console.WriteLine(error); return 1;
            }
        }

        private static int Live()
        {
            using (var board = new PkxDepartures.XmnBoard { Size = new Size(1600, 900) })
            {
                board.Activate(true);
                var read = board.TickAsync();
                DateTime deadline = DateTime.UtcNow.AddSeconds(100);
                while (!read.IsCompleted && DateTime.UtcNow < deadline) Pump(100);
                Check(read.IsCompleted, "Live Xiamen feed timed out");
                read.GetAwaiter().GetResult();
                var snapshot = (PkxDepartures.XmnSnapshot)AirportModule.Get(board, "snapshot");
                Check(!board.Failed && snapshot != null && snapshot.Flights.Count > 0, "Live Xiamen feed returned no rows");
                using (var image = new Bitmap(board.Width, board.Height))
                {
                    using (var graphics = Graphics.FromImage(image)) board.PaintFrame(graphics);
                    image.Save(Path.Combine(output, "live-XMN.png"));
                }
                File.WriteAllText(Path.Combine(output, "live-result.txt"), "PASS Xiamen official feed: " + snapshot.Flights.Count + " rows.");
                return 0;
            }
        }
    }
}
