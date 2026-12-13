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

        private static void CheckHongKongFlightNumbers()
        {
            using (var module = new AirportModule("HKG", true))
            {
                var format = module.Board.GetType().GetMethod("FormatFlightNumber",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
                string[,] examples = { { "CX844", "CX 844" }, { "OM 5844", "OM 5844" },
                    { "GK028", "GK 028" }, { "7C6014", "7C 6014" }, { "H19933", "H1 9933" },
                    { "JL   7028", "JL 7028" }, { "BA001A", "BA 001A" } };
                for (int i = 0; i < examples.GetLength(0); i++)
                    Require((string)format.Invoke(null, new object[] { examples[i, 0] }) == examples[i, 1],
                        "HKG flight designator " + examples[i, 0]);
            }
        }

        private static void CheckHanedaPanel(string output)
        {
            // Static transcription of the supplied photograph for comparison against the renderer.
            string[] reference = {
                "9:40|FRANKFURT|法兰克福|NH223|LH4919|T2|67A|Now Boarding",
                "9:45|MANILA|马尼拉|NH869|PR3105|T3|143|Now Boarding",
                "9:45|QINGDAO|青岛|NH949|CA6749|T3|133|Final Call",
                "9:55|HONG KONG|香港|JL29|CX6321|T3|147|Now Boarding",
                "9:55|LONDON(LHR)|伦敦(LHR)|NH211||T2|73|Now Boarding",
                "10:05|HONG KONG|香港|CX543|FJ5477|T3|146|Boarding Soon",
                "10:05|SHANGHAI HONGQIAO|上海虹桥|NH969|CA6706|T2|69|Now Boarding",
                "10:15|JAKARTA|雅加达|NH855||T2|68|",
                "10:20|PARIS(CDG)|巴黎(CDG)|JL45||T3|111|",
                "10:20|WASHINGTON DULLES|华盛顿杜勒斯|NH102|SQ5922|T3|108B|",
                "10:25|HOUSTON|休斯顿|NH114|UA7936|T3|144|",
                "10:35|BANGKOK|曼谷|TG683|NH5599|T3|145|",
                "10:40|BANGKOK|曼谷|JL31|AA8433|T3|114|",
                "10:40|CHICAGO O'HARE|芝加哥奥黑尔|NH112|SQ5912|T3|110|",
                "10:45|GUANGZHOU|广州|CZ3086|JL5061|T3|142|New Gate",
                "10:50|TAIPEI(TSA)|台北(TSA)|BR189|NH5823|T3|106B|",
                "10:50|NEW YORK(JFK)|纽约(JFK)|NH110|SQ5916|T2|72|"
            };
            var morning = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.FromHours(9));
            var rows = reference.Select(line =>
            {
                var f = line.Split('|');
                var row = ItamiSources.Make(f[3], null, morning.Add(TimeSpan.Parse(f[0])), f[1], f[1], null, "", f[7], f[6]);
                row.DestinationZh = f[2];
                row.Terminal = f[5];
                row.SharedNumbers = f[4].Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                return row;
            }).ToList();
            using (var board = new HanedaBoard { Size = new Size(1280, 720) })
            {
                AirportModule.Set(board, "flights", rows);
                AirportModule.Call(board, "ShowPage", true);
                Require(!board.CanTurn && (int)AirportModule.Get(board, "HanedaPanelCount") == 1,
                    "Haneda fits the full reference list on a single LCD");
                using (var image = new Bitmap(1280, 720))
                using (var graphics = Graphics.FromImage(image))
                {
                    graphics.Clear(Color.FromArgb(17, 21, 29));
                    AirportModule.Call(board, "DrawHanedaPanel", graphics, 0, morning.AddHours(9).AddMinutes(36), 689);
                    Require(image.GetPixel(500, 105).G > 190 && image.GetPixel(900, 593).R > 230,
                        "Haneda header separator and changed-gate highlight");
                    foreach (var region in new[] { new Rectangle(177, 111, 325, 32), new Rectangle(1010, 111, 258, 32),
                        new Rectangle(176, 83, 75, 20) })
                    {
                        bool hasInk = Enumerable.Range(region.Left, region.Width).Any(x =>
                            Enumerable.Range(region.Top, region.Height).Any(y => image.GetPixel(x, y).R > 200));
                        Require(hasInk, "Haneda bilingual text is visible in " + region);
                    }
                    image.Save(Path.Combine(output, "haneda-reference.png"));
                }
                board.Size = new Size(1280, 560);
                Require((int)AirportModule.Get(board, "rowsPerPanel") == 12 && board.CanTurn, "A shorter Haneda panel fits fewer rows");
                board.Turn(1);
                board.Size = new Size(1280, 520);
                Require((int)AirportModule.Get(board, "rowsPerPanel") == 11 && (int)AirportModule.Get(board, "page") == 1,
                    "Haneda resize keeps the previously visible flight on screen");
                board.Size = new Size(1280, 920);
                Require((int)AirportModule.Get(board, "rowsPerPanel") == 22 && !board.CanTurn, "A taller Haneda panel fits more rows");
                board.Size = new Size(1280, 160);
                Require((int)AirportModule.Get(board, "rowsPerPanel") == 1 && board.CanTurn, "A very short Haneda panel still fits one row");
                board.Size = new Size(1280, 720);
                board.SelectLayout(ItamiLayout.SideBySide);
                Require((int)AirportModule.Get(board, "rowsPerPanel") == 38, "Side-by-side Haneda capacity follows each panel's size");
                board.Size = new Size(2564, 720);
                AirportModule.Set(board, "flights", rows.Concat(rows).ToList());
                AirportModule.Call(board, "ShowPage", false);
                var lines = (IList)AirportModule.Get(board, "hanedaLines");
                Require(lines.Count == 34 && AirportModule.Get(lines[17], "Flight") == rows[0], "Haneda panel continuation");
                rows[16].SharedNumbers = new[] { "SQ5916", "UA1431", "AC7298", "LH7073" };
                AirportModule.Set(board, "flights", rows.ToList());
                AirportModule.Call(board, "ShowPage", false);
                Require(lines.Count == 20 && lines[16] == null && (bool)AirportModule.Get(lines[17], "ShowDetails") &&
                    !(bool)AirportModule.Get(lines[18], "ShowDetails") && (int)AirportModule.Get(lines[18], "Offset") == 2 &&
                    (int)AirportModule.Get(lines[19], "Offset") == 4 &&
                    ((string[])AirportModule.Get(lines[19], "Numbers")).SequenceEqual(new[] { "NH110", "SQ5916", "UA1431", "AC7298", "LH7073" }),
                    "A flight with four codeshares stays together and occupies three lines on the next screen");
                board.ToggleHanedaLanguage();
                board.SelectLayout(ItamiLayout.Stacked);
                using (var image = new Bitmap(720, 810))
                {
                    board.Size = image.Size;
                    board.DrawToBitmap(image, board.ClientRectangle);
                    image.Save(Path.Combine(output, "haneda-stacked.png"));
                }
            }
        }

        private static void CheckHanedaTimeColumns(string output)
        {
            var scheduled = new DateTimeOffset(2026, 12, 1, 6, 55, 0, TimeSpan.FromHours(9));
            var revised = scheduled.AddMinutes(40);
            var rows = new List<FlapDeparture> {
                ItamiSources.Make("QF26", null, scheduled, "Sydney", "Sydney", revised, "", "Delayed", "141"),
                ItamiSources.Make("NH1", null, revised, "Osaka", "Osaka", null, "", "", "")
            };
            using (var board = new HanedaBoard())
            using (var image = new Bitmap(1280, 720))
            using (var surface = Graphics.FromImage(image))
            {
                AirportModule.Set(board, "flights", rows);
                AirportModule.Call(board, "ShowPage", true);
                AirportModule.Call(board, "RenderHaneda", surface, new Rectangle(Point.Empty, image.Size));
                // The same 7:35 in adjacent rows must occupy the same pixels relative to each column.
                int ink = 0, differences = 0;
                for (int y = 0; y < 34; y++)
                for (int x = 0; x < 79; x++)
                {
                    bool yellow = image.GetPixel(91 + x, 110 + y).R > 180;
                    bool white = image.GetPixel(12 + x, 144 + y).R > 180;
                    if (yellow) ink++;
                    if (yellow != white) differences++;
                    Require(image.GetPixel(91 + x, 144 + y).R < 180, "Unchanged Haneda estimate should stay blank");
                }
                Require(ink > 100 && differences < ink / 6, "Haneda revised and scheduled clocks must match");
                using (var detail = image.Clone(new Rectangle(0, 68, 380, 111), image.PixelFormat))
                    detail.Save(Path.Combine(output, "haneda-time-columns.png"));
            }
        }

        private static void CheckHanedaBadgeAlignment(string output)
        {
            using (var board = new HanedaBoard())
            {
                var rows = new[] { "149", "108A" }.Select(gate =>
                {
                    var row = ItamiSources.Make("NH123", null, DateTimeOffset.Now, "Taipei", "Taipei", null, "", "", gate);
                    row.Terminal = "T3";
                    return row;
                }).ToList();
                AirportModule.Set(board, "flights", rows);
                AirportModule.Call(board, "ShowPage", true);
                foreach (var size in new[] { new Size(1280, 720), new Size(1920, 1080), new Size(3840, 1958) })
                using (var image = new Bitmap(size.Width, size.Height))
                using (var graphics = Graphics.FromImage(image))
                {
                    AirportModule.Call(board, "RenderHaneda", graphics, new Rectangle(Point.Empty, size));
                    double zoom = size.Width / 1280.0;
                    double left = 0, top = 0;
                    for (int i = 0; i < rows.Count; i++)
                    foreach (bool terminal in new[] { true, false })
                    {
                        int x = (int)Math.Round(left + (terminal ? 826 : 899) * zoom);
                        int width = (int)Math.Round((terminal ? 46 : 67) * zoom);
                        int middle = (int)Math.Round(top + (127 + 34 * i) * zoom);
                        int background = image.GetPixel(x + 2, middle).ToArgb();
                        int first = middle, last = middle;
                        while (first > 0 && image.GetPixel(x + 2, first - 1).ToArgb() == background) first--;
                        while (last + 1 < image.Height && image.GetPixel(x + 2, last + 1).ToArgb() == background) last++;
                        Require(Math.Abs((last - first + 1) - 26 * zoom) <= 2, "Haneda badge height at " + size);
                        var inkRows = Enumerable.Range(first, last - first + 1).Where(y =>
                            Enumerable.Range(x + 2, width - 4).Any(px => terminal ?
                                image.GetPixel(px, y).R > 180 : image.GetPixel(px, y).R < 100)).ToArray();
                        Require(inkRows.Length != 0, "Haneda badge has visible glyphs");
                        int above = inkRows.First() - first, below = last - inkRows.Last();
                        Require(Math.Abs(above - below) <= 2, string.Format(
                            "Haneda {0} at {1}: {2}px above, {3}px below", terminal ? "T3" : rows[i].Gate, size, above, below));
                    }
                    if (size.Width == 3840)
                    {
                        var area = Rectangle.Round(new RectangleF((float)(left + 814 * zoom), (float)(top + 110 * zoom),
                            (float)(164 * zoom), (float)(68 * zoom)));
                        using (var crop = image.Clone(area, image.PixelFormat))
                            crop.Save(Path.Combine(output, "haneda-badge-detail.png"));
                    }
                }
            }
        }

        private static void CheckFraGateCells(string output)
        {
            using (var board = new FraBoard { Size = new Size(950, 530) })
            {
                board.SelectPanels(1);
                var flights = new List<FraFeed.Flight>
                {
                    new FraFeed.Flight { Number = "LH123", Destination = "Berlin", Time = FraBoard.LocalNow, Gate = "0123" },
                    new FraFeed.Flight { Number = "LH456", Destination = "Paris", Time = FraBoard.LocalNow, Gate = "A123" },
                    new FraFeed.Flight { Number = "LH789", Destination = "Oslo", Time = FraBoard.LocalNow, Gate = "A12" }
                };
                AirportModule.Set(board, "flights", flights);
                AirportModule.Call(board, "Present", false);
                var cells = (char[])AirportModule.Get(board, "current");
                var widths = (int[])AirportModule.Get(board, "Widths");
                var columns = (float[])AirportModule.Get(board, "Columns");
                int stride = widths.Sum();
                int width = widths.Last();
                int gateOffset = stride - width;
                Require(width == 4 && new string(cells, gateOffset, width) == "0123" &&
                    new string(cells, stride + gateOffset, width) == "A123" &&
                    new string(cells, 2 * stride + gateOffset, width) == "A12 ",
                    "FRA mechanical Gate displays all four cells and pads shorter gates");
                Require(columns.Last() + (width - 1) * (float)AirportModule.Get(board, "CellPitch") +
                    (float)AirportModule.Get(board, "CellFaceWidth") <= (int)AirportModule.Get(board, "PanelWidth"),
                    "the four Gate cells fit inside the mechanical panel");
                using (var image = new Bitmap(board.Width, board.Height))
                {
                    board.DrawToBitmap(image, new Rectangle(Point.Empty, image.Size));
                    image.Save(Path.Combine(output, "fra-four-character-gates.png"));
                }
            }
        }

        private static void CheckCapitalEstimate(string output)
        {
            var assembly = AirportModule.AssemblyFor("PEK_T3");
            var rawType = assembly.GetType("PekFlightNetwork.PekFlight", true);
            var raw = Activator.CreateInstance(rawType, true);
            var fields = new Dictionary<string, string>
            {
                { "flight_no", "ZH9106" }, { "dep_airport", "PEK" }, { "dep_terminal", "T3" }, { "flight_mvin", "D" },
                { "flight_line", "D" }, { "arr_airport", "SZX" }, { "plan_dep_time", "2026-12-01 16:40" },
                { "estimate_dep_time", "2026-12-01 17:00" }, { "flight_status_desc", "预计" }
            };
            foreach (var field in fields) rawType.GetProperty(field.Key).SetValue(raw, field.Value, null);
            var entries = Array.CreateInstance(rawType, 1);
            entries.SetValue(raw, 0);
            var convertNative = typeof(IntegratedFeeds).GetMethod("ConvertNative",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            using (var feed = (IDisposable)Activator.CreateInstance(assembly.GetType("PekDepartures.AirportFeed", true), true))
            {
                var native = ((IList)AirportModule.Call(feed, "Parse", entries))[0];
                var flight = (FlapDeparture)convertNative.Invoke(null, new[] { native, "T3" });
                Require(flight.Number == "ZH9106" && flight.Revised == "17:00" && flight.Remarks == "" &&
                    flight.RemarksEnglish == "", "PEK estimated departure goes in Itami's revised-time column");
                var source = new FlapSource("PEK T3", "PEK", "China Standard Time", null, false);
                var legacy = typeof(LegacyFlightAdapter).GetMethod("ConvertRow",
                    System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
                var converted = legacy.Invoke(null, new object[] { flight, native.GetType(), source, false });
                Require(IntegratedFeeds.Value(converted, "StatusKey") == "estimated" &&
                    IntegratedFeeds.Value(converted, "EstimatedTime") == "17:00",
                    "PEK's combined estimate and status cell is preserved");
                CheckCapitalEstimateLayout(assembly, converted, output);

                rawType.GetProperty("plan_dep_time").SetValue(raw, "2026-12-01 17:00", null);
                native = ((IList)AirportModule.Call(feed, "Parse", entries))[0];
                flight = (FlapDeparture)convertNative.Invoke(null, new[] { native, "T3" });
                Require(flight.Time.Hour == 17 && flight.Time.Minute == 0 && flight.Revised == "" &&
                    flight.Remarks == "" && flight.RemarksEnglish == "",
                    "An ETD equal to the scheduled time adds neither a revision nor remarks");

                rawType.GetProperty("flight_status_desc").SetValue(raw, "正在登机", null);
                native = ((IList)AirportModule.Call(feed, "Parse", entries))[0];
                flight = (FlapDeparture)convertNative.Invoke(null, new[] { native, "T3" });
                Require(flight.RemarksEnglish == "Boarding", "PEK operational status remains in remarks");
            }
        }

        private static void CheckCapitalEstimateLayout(System.Reflection.Assembly assembly, object flight, string output)
        {
            var row = Activator.CreateInstance(assembly.GetType("PekDepartures.BoardRow", true), true);
            AirportModule.Set(row, "Flight", flight);
            using (var module = new AirportModule("PEK_T3", true))
            {
                var board = module.Board;
                int left = (int)(float)AirportModule.Get(board, "StatusX");
                int right = (int)(float)AirportModule.Get(board, "PanelWidth") - 28;
                float height = (float)AirportModule.Get(board, "RowHeight");
                foreach (bool english in new[] { false, true })
                using (var image = new Bitmap(right, (int)Math.Ceiling(height)))
                {
                    using (var graphics = Graphics.FromImage(image))
                        AirportModule.Call(board, "DrawRow", graphics, row, 0f, english, 0L);
                    var ink = (from x in Enumerable.Range(left, right - left)
                               from y in Enumerable.Range(0, image.Height)
                               where image.GetPixel(x, y).R > 128
                               select new Point(x, y)).ToArray();
                    Require(ink.Length > 0 && ink.Max(p => p.X) - ink.Min(p => p.X) > 100 &&
                        ink.All(p => Math.Abs(p.Y - height / 2f) < 22f),
                        "PEK T3 estimate label and time share one centered line (English=" + english + ")");
                    image.Save(Path.Combine(output, english ? "pek-t3-estimate-en.png" : "pek-t3-estimate-zh.png"));
                }
            }
        }

        private static async Task CheckItamiPageTurns(string output)
        {
            using (var board = new ItamiBoard { Size = new Size(950, 380) })
            {
                var rows = ItamiSources.Demo();
                AirportModule.Set(board, "flights", rows);
                AirportModule.Call(board, "ShowPage", false);
                board.Activate(true);
                Require(board.CanTurn, "Itami test fixture has more than one page");

                board.Turn(1);
                Require((int)AirportModule.Get(board, "page") == 1 &&
                    AirportModule.Get(board, "previous") != null &&
                    ((FlapDeparture[])AirportModule.Get(board, "pageFlaps")).Length > 2 &&
                    ((Stopwatch)AirportModule.Get(board, "flip")).IsRunning, "Itami animates manual page turns through intermediate flaps");
                int length = (int)AirportModule.Get(board, "AnimationLength");
                Require(length >= 1400 && length < 2000, "Itami page turn should cycle through several flaps before settling");
                var from = ((FlapDeparture[])AirportModule.Get(board, "previous"))[0];
                var face = (Bitmap)AirportModule.Call(board, "Face", from);
                using (var capture = new Bitmap(face.Width, face.Height * 4))
                {
                    using (var graphics = Graphics.FromImage(capture))
                    {
                        var moments = new[] { 0f, 450f, 850f, (float)length };
                        for (int frame = 0; frame < moments.Length; frame++)
                            AirportModule.Call(board, "DrawPageFlaps", graphics, 0,
                                new Rectangle(0, frame * face.Height, face.Width, face.Height), moments[frame]);
                    }
                    for (int frame = 0; frame < 3; frame++)
                    {
                        bool different = Enumerable.Range(0, face.Height).Any(y =>
                            Enumerable.Range(0, face.Width).Any(x =>
                                capture.GetPixel(x, frame * face.Height + y) != capture.GetPixel(x, (frame + 1) * face.Height + y)));
                        Require(different, "Consecutive Itami flip stages must show different plates");
                    }
                    capture.Save(Path.Combine(output, "itami-page-flip-stages.png"));
                }
                double dwell = ((DateTimeOffset)AirportModule.Get(board, "nextPage") - DateTimeOffset.UtcNow).TotalSeconds;
                Require(dwell > 29 && dwell <= 30, "Itami pages should hold for thirty seconds");
                await WaitFor(() => AirportModule.Get(board, "previous") == null, "Itami manual flip settles");

                board.TogglePause();
                AirportModule.Set(board, "nextPage", DateTimeOffset.MinValue);
                await board.TickAsync();
                Require((int)AirportModule.Get(board, "page") == 1, "Paused Itami board stays on the current page");
                board.TogglePause();
                AirportModule.Set(board, "nextPage", DateTimeOffset.MinValue);
                await board.TickAsync();
                Require((int)AirportModule.Get(board, "page") != 1 && AirportModule.Get(board, "previous") != null,
                    "Itami animates automatic page turns");
                await WaitFor(() => AirportModule.Get(board, "previous") == null, "Itami automatic flip settles");
            }
        }

        private static async Task CheckItamiSourceChanges()
        {
            var now = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(9));
            Func<string, FlapDeparture> flight = number =>
                ItamiSources.Make(number, null, now.AddMinutes(10), "東京", "Tokyo", null, "", "", "11");
            var firstRows = new List<FlapDeparture> { flight("NH101") };
            var nextRows = new List<FlapDeparture>();
            var first = new FlapSource("First", "ITM", "Tokyo Standard Time",
                (hours, token) => Task.FromResult(firstRows), false);
            var next = new FlapSource("Next", "ITM", "Tokyo Standard Time",
                (hours, token) => Task.FromResult(nextRows), false);

            using (var board = new ItamiBoard { Size = new Size(950, 380) })
            {
                board.Activate(true);
                board.SelectSource(first);
                await board.RefreshAsync();
                Require(AirportModule.Get(board, "pageFlaps") != null, "Itami initial load cycles multiple flaps");

                board.SelectSource(next);
                Require(((FlapDeparture[])AirportModule.Get(board, "shown")).All(row => row == null) &&
                    AirportModule.Get(board, "pageFlaps") == null, "Itami clears the old source before loading");
                await board.RefreshAsync();
                Require(AirportModule.Get(board, "pageFlaps") == null, "An empty source starts no flap animation");

                nextRows = new List<FlapDeparture> { flight("JL102") };
                await board.RefreshAsync(true);
                var stack = (FlapDeparture[])AirportModule.Get(board, "pageFlaps");
                Require(stack != null && stack.Contains(null) && stack.Where(row => row != null).SequenceEqual(nextRows) &&
                    (int)AirportModule.Get(board, "AnimationLength") >= 1400,
                    "Itami fills a new source through multiple flips even when it has just one flight");
                await WaitFor(() => AirportModule.Get(board, "previous") == null, "Itami source change settles");

                nextRows = new List<FlapDeparture> { flight("JL102"), flight("JL103") };
                await board.RefreshAsync(true);
                Require(AirportModule.Get(board, "previous") != null && AirportModule.Get(board, "pageFlaps") == null,
                    "A routine refresh flips changed rows without cycling the full plate stack");
            }
        }

        private static async Task CheckXmnRefresh()
        {
            var now = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(8));
            var flight = ItamiSources.Make("MF8039", null, now.AddMinutes(10), "温州", "Wenzhou",
                null, "正在登机", "Boarding", "05");
            bool incomplete = false;
            var source = new FlapSource("XMN test", "XMN", "China Standard Time", (hours, token) =>
            {
                if (incomplete)
                    XmnFeed.CompleteSnapshot(new XmnSnapshot { Total = 1 });
                return Task.FromResult(new List<FlapDeparture> { flight });
            });
            using (var board = new XmnBoard())
            {
                board.SelectSource(source);
                board.Activate(true);
                await board.RefreshAsync();
                var previous = AirportModule.Get(board, "snapshot");
                Require(previous != null && !board.Failed, "XMN loads an initial snapshot");

                incomplete = true;
                await board.RefreshAsync();
                var retry = (DateTime)AirportModule.Get(board, "nextRefresh") - DateTime.UtcNow;
                Require(board.Failed && !board.Updating && ReferenceEquals(AirportModule.Get(board, "snapshot"), previous) &&
                    retry > TimeSpan.FromSeconds(55) && retry <= TimeSpan.FromMinutes(1),
                    "XMN keeps the previous snapshot and schedules a one-minute retry after an incomplete response");

                incomplete = false;
                await board.RefreshAsync();
                Require(!board.Failed && !ReferenceEquals(AirportModule.Get(board, "snapshot"), previous),
                    "XMN replaces the previous snapshot after a successful refresh");
            }
        }

        private static async Task CheckIntegratedWindow(MainWindow window, string output)
        {
            await CheckXmnRefresh();
            CheckHanedaPanel(output);
            CheckHanedaTimeColumns(output);
            CheckHanedaBadgeAlignment(output);
            CheckFraGateCells(output);
            CheckCapitalEstimate(output);
            await CheckItamiPageTurns(output);
            await CheckItamiSourceChanges();
            CheckHongKongFlightNumbers();
            CheckFullDayWindow();
            await CheckAllTerminals(window.integratedFeeds);
            await WaitFor(() => !window.switching && window.Module != null, "initial integrated window");
            Require(window.Text == "Airport-Departures", "desktop window uses the product name");
            Require(window.Footer.Airports.Text == "机场 / 数据源" && window.Footer.Flights.Text == "航站楼", "separate selectors");
            var airports = ((ToolStripMenuItem)window.integratedMenu.Items[0]).DropDownItems;
            Require(airports.Count == 8 && airports.Cast<ToolStripItem>().All(item => !item.Text.Contains("演示")) &&
                window.Footer.Airports.DropDownItems.Count == airports.Count, "both desktop menus list only real airports");
            var styleMenu = (ToolStripMenuItem)window.integratedMenu.Items[2];
            Require(styleMenu.DropDownItems.Count == Styles.Length &&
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
            await CheckAirportFirstSelection(window);
            await window.SelectDataAirport(window.integratedFeeds.Airports.Single(item => item.Id == "XMN"));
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
            Require(window.dataAirport.Id == "XMN" && window.dataTerminal == "T3" && window.dataSource == originalSource,
                "manual style override keeps the same feed");
            await window.SelectDataAirport(window.integratedFeeds.Airports.Single(item => item.Id == "PEK"));
            await window.SelectDataTerminal("T2");
            await CheckPekTerminalSwitch(window, output);
            foreach (var style in Styles)
            {
                var defaults = DefaultFeed(style.Key);
                var airport = window.integratedFeeds.Airports.Single(item => item.Id == defaults.Key);
                if (window.dataAirport == airport)
                    await window.SelectDataAirport(window.integratedFeeds.Airports.First(item => item != airport));
                await TrySelection(() => window.SelectDataAirport(airport), defaults.Key);
                await TrySelection(() => window.SelectDataTerminal(defaults.Value), defaults.Value);
                Require(window.Display.Controls.Count == 1 && window.styleId == style.Key &&
                    window.windowHours == 24 && window.screenLayout == DisplayLayout.Single,
                    style.Key + " follows the airport and terminal while retaining the display choices");
                CheckMenu(window);
                CheckPlaybackMenu(window);
                foreach (var items in new[] { window.Footer.Flights.DropDownItems,
                    ((ToolStripMenuItem)window.integratedMenu.Items[1]).DropDownItems,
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
                if (style.Key == "FIDS-4") await window.SelectIntegratedCategory(null);
                await window.SelectDataAirport(window.integratedFeeds.Airports.Single(item => item.Id == "XMN"));
                await window.SelectDataTerminal("T3");
                var xmnSource = window.dataSource;
                await window.SelectIntegratedStyle(style.Key);
                Require(window.styleId == style.Key && window.dataTerminal == "T3" && window.dataSource == xmnSource,
                    "explicit UI override still displays the selected airport and terminal");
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
            await window.SelectIntegratedStyle("FIDS-3");
            await window.SelectIntegratedLayout(DisplayLayout.Stacked);
            await window.SelectDataAirport(window.integratedFeeds.Airports.Single(item => item.Id == "ITM"));
            Require(window.styleId == "FIDS-3" && window.windowHours == 24 &&
                window.screenLayout == DisplayLayout.Stacked && window.dataTerminal == "全部", "airport selects its style and retains time and layout");
            await WaitFor(() => FidsRowCount(window) > 0, "same style shows a second airport");
            await window.SelectDataAirport(window.integratedFeeds.Airports.Single(item => item.Id == "XMN"));
            Require(window.dataTerminal == "T3" && window.styleId == "FIDS-0", "Xiamen restores its remembered terminal and selects its style");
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

        private static async Task CheckAirportFirstSelection(MainWindow window)
        {
            var selections = new[] {
                new[] { "PEK", "T3", "T2", "PEK_T3", "PEK_T2" },
                new[] { "CAN", "T2", "T3", "CAN_T2", "CAN_T3" }
            };
            foreach (var selection in selections)
            {
                var airport = window.integratedFeeds.Airports.Single(item => item.Id == selection[0]);
                ((ToolStripMenuItem)window.integratedMenu.Items[0]).DropDownItems.Cast<ToolStripMenuItem>()
                    .Single(item => item.Text == airport.Label).PerformClick();
                await WaitFor(() => !window.switching && window.dataAirport == airport, airport.Id + " airport selection");
                Require(window.dataTerminal == selection[1] && window.styleId == selection[3], airport.Id + " default terminal and style");
                ClickFooter(window.Footer.Flights, selection[2]);
                await WaitFor(() => !window.switching && window.dataTerminal == selection[2], airport.Id + " terminal selection");
                Require(window.styleId == selection[4], airport.Id + " terminal selects its style");
                ClickFooter(window.Footer.Flights, "全部");
                await WaitFor(() => !window.switching && window.dataTerminal == "全部", airport.Id + " all terminals");
                Require(window.styleId == selection[4], airport.Id + " all terminals retains the current style");
            }
            var pek = window.integratedFeeds.Airports.Single(item => item.Id == "PEK");
            await window.SelectDataAirport(pek);
            Require(window.dataTerminal == "T3" && window.styleId == "PEK_T3", "returning to PEK selects its default terminal");
        }

        private static async Task CheckPekTerminalSwitch(MainWindow window, string output)
        {
            var now = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(8));
            var t2 = ItamiSources.Make("CA2222", "CA", now, "T2", "T2", null, "", "", "");
            var t3 = ItamiSources.Make("CA3333", "CA", now, "T3", "T3", null, "", "", "");
            t2.Terminal = "T2";
            t3.Terminal = "T3";
            var pending = new TaskCompletionSource<List<FlapDeparture>>();
            var airport = window.dataAirport;
            string cache = Path.Combine(output, "pek-terminal-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(cache);
            string cacheFile = Path.Combine(cache, now.ToString("yyyyMMdd") + ".json");
            File.WriteAllText(cacheFile, "{\"error_no\":\"0\",\"data\":[{\"dep_airport\":\"PEK\"," +
                "\"dep_terminal\":\"T2\",\"flight_mvin\":\"D\",\"flight_line\":\"D\"," +
                "\"flight_no\":\"CA9999\",\"arr_airport\":\"SHA\",\"plan_dep_time\":\"" +
                now.ToString("yyyy-MM-dd HH:mm") + "\"}]}");
            ControlEventHandler configureCache = (sender, args) =>
            {
                if (window.styleId != "PEK_T2") return;
                var feed = AirportModule.Get(args.Control, "feed");
                AirportModule.Set(AirportModule.Get(feed, "transport"), "directory", cache);
            };
            try
            {
                window.Display.ControlAdded += configureCache;
                window.dataAirport = IntegratedFeeds.WithAllTerminals("PEK", airport.Label,
                    new KeyValuePair<string, FlapSource>("T2", new FlapSource("T2", "PEK", "China Standard Time",
                        (hours, token) => Task.FromResult(new List<FlapDeparture> { t2 }), false)),
                    new KeyValuePair<string, FlapSource>("T3", new FlapSource("T3", "PEK", "China Standard Time",
                        (hours, token) => pending.Task, false)));
                await window.ChangeData();
                await WaitFor(() => NativeFlightNumbers(window).SequenceEqual(new[] { "CA2222" }), "PEK T2 layout starts with the T2 feed");
                ClickFooter(window.Footer.Flights, "T3");
                await WaitFor(() => !window.switching && window.dataTerminal == "T3", "PEK T3 terminal selection");
                Require(window.Module.Id == "PEK_T3", "PEK T3 terminal loads the T3 renderer");
                await window.SelectIntegratedStyle("PEK_T2");
                await WaitFor(() => (bool)AirportModule.Get(window.Module.Window, "refreshing"),
                    "manual PEK T2 layout waits for selected T3 data");
                Require(window.dataTerminal == "T3" && window.Module.Id == "PEK_T2" && NativeRowCount(window) == 0,
                    "T2 cache is absent while T3 loads");

                var nativeFeed = AirportModule.Get(window.Module.Window, "feed");
                var day = AirportModule.Call(AirportModule.Get(nativeFeed, "transport"), "Cached", now.Date);
                Require(day != null, "native T2 cache fixture is available");
                pending.SetResult(new List<FlapDeparture> { t3, t2 });
                await WaitFor(() => NativeFlightNumbers(window).SequenceEqual(new[] { "CA3333" }), "T2 layout displays only T3 numbers");
                AirportModule.Call(nativeFeed, "StoreDay", day);
                await (Task)AirportModule.Call(window.Module.Window, "TickAsync");
                var supplement = AirportModule.Get(nativeFeed, "supplementWork") as Task;
                if (supplement != null) await supplement;
                await (Task)AirportModule.Call(window.Module.Window, "TickAsync");
                Require(NativeFlightNumbers(window).SequenceEqual(new[] { "CA3333" }), "native T2 supplements cannot replace selected T3 flights");
            }
            finally
            {
                pending.TrySetCanceled();
                window.Display.ControlAdded -= configureCache;
                window.dataAirport = airport;
                window.dataTerminal = "T2";
                window.terminals.Remove(airport.Id);
                File.Delete(cacheFile);
                Directory.Delete(cache);
            }
            await window.ChangeData();
        }

        private static IEnumerable<string> NativeFlightNumbers(MainWindow window)
        {
            var rows = (IEnumerable)AirportModule.Get(window.Module.Window, "departures");
            return rows.Cast<object>().Select(row => (Array)AirportModule.Get(row, "Codes"))
                .Select(codes => IntegratedFeeds.Value(codes.GetValue(0), "Number"));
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
            var selectors = new[] { footer.Airports, footer.Flights, footer.Styles, footer.Categories, footer.TimeWindow, footer.Layouts };
            for (int index = 0; index < selectors.Length; index++)
            {
                var button = selectors[index];
                var menu = (ToolStripMenuItem)window.integratedMenu.Items[index];
                Func<ToolStripItemCollection, string[]> options = items => items.Cast<ToolStripMenuItem>()
                    .Select(item => item.Text + "|" + item.Checked).ToArray();
                Require(footer.Items.IndexOf(button) == footer.Items.IndexOf(footer.Airports) + index &&
                    button.Text == menu.Text && button.Enabled == menu.Enabled &&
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

        private static void CheckPlaybackMenu(MainWindow window)
        {
            var playback = window.integratedMenu.Items.OfType<ToolStripMenuItem>().Single(item => item.Text == "自动播放");
            var page = (ToolStripMenuItem)playback.DropDownItems[0];
            var language = (ToolStripMenuItem)playback.DropDownItems[1];
            var defaultPage = (ToolStripMenuItem)page.DropDownItems[0];
            var defaultLanguage = (ToolStripMenuItem)language.DropDownItems[0];
            Require(defaultPage.Checked && defaultLanguage.Checked, "Playback starts with each style's defaults");
            page.DropDownItems.OfType<ToolStripMenuItem>().Single(item => item.Text == "20 秒").PerformClick();
            Require(window.ActivePlayback().Page == 20 && !defaultPage.Checked, "Page interval changes from the menu");
            if (language.Enabled)
            {
                language.DropDownItems.OfType<ToolStripMenuItem>().Single(item => item.Text == "5 秒").PerformClick();
                Require(window.ActivePlayback().Page == 20 && window.ActivePlayback().Language == 5 && !defaultLanguage.Checked,
                    "Language interval is independent of the page choice");
                if (window.styleId == "FIDS-4")
                {
                    var board = (HanedaBoard)window.integratedFids.IntegratedBoard;
                    var due = (DateTimeOffset)AirportModule.Get(board, "nextLanguage");
                    Require((due - DateTimeOffset.UtcNow).TotalSeconds > 4 &&
                        (due - DateTimeOffset.UtcNow).TotalSeconds <= 5, "Haneda schedules the selected five-second language interval");
                    var japanese = (bool)AirportModule.Get(board, "hanedaJapanese");
                    AirportModule.Call(board, "TickClock", due.AddMilliseconds(-1));
                    Require((bool)AirportModule.Get(board, "hanedaJapanese") == japanese, "Haneda keeps the language before its deadline");
                    AirportModule.Call(board, "TickClock", due);
                    Require((bool)AirportModule.Get(board, "hanedaJapanese") != japanese, "Haneda cycles at the language deadline");
                }
                defaultLanguage.PerformClick();
            }
            else Require(window.styleId == "FIDS-2" || window.styleId == "FIDS-3", "Only the bilingual split-flap styles omit automatic language cycling");
            defaultPage.PerformClick();
            Require(window.ActivePlayback().IsDefault, "Both playback intervals can be restored to defaults");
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
            Require(pause.Available &&
                language.Available == (window.FidsStyle == DisplayStyle.Xiamen || window.FidsStyle == DisplayStyle.Haneda),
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
