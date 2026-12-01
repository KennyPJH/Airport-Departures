using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]

namespace PkxDepartures
{
    internal static class FraSmoke
    {
        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            try
            {
                if (args.Length > 1 && args[1] == "--live") CheckLive(args[0]);
                else
                {
                    CheckFeed();
                    CheckMorningWindow();
                    CheckFullDayWindow();
                    CheckAttention();
                    CheckTypeface(args.Contains("--require-univers"));
                    CheckReplay(args[0], args.Contains("--require-univers"));
                }
            }
            catch (Exception error)
            {
                LogError(error);
                Environment.ExitCode = 1;
            }
        }

        private static string Row(string scheduled, string number, string terminal, string aircraft)
        {
            return "{\"sched\":\"" + scheduled + "\",\"fnr\":\"" + number + "\",\"terminal\":\"" + terminal +
                "\",\"ac\":\"" + aircraft + "\",\"apname\":\"Zürich\",\"rouname\":\"Köln Hbf\"," +
                "\"iata\":\"ZRH\",\"duration\":85,\"attention\":false," +
                "\"halle\":\"AB\",\"schalter\":\"259-335\",\"esti\":\"2026-11-27T00:20:00+0100\"," +
                "\"gate\":\"A12\",\"status\":\"Boarding\"," +
                "\"cs\":[\"UA 9042\",\"UA9042\",\"" + number + "\"]}";
        }

        private static string Page(int index, params string[] rows)
        {
            return Page(index, 4, rows);
        }

        private static string Page(int index, int maxPages, params string[] rows)
        {
            return "{\"type\":\"departure\",\"page\":" + index + ",\"maxpage\":" + maxPages + ",\"hasnext\":false,\"data\":[" +
                string.Join(",", rows) + "]}";
        }

        private static void CheckFeed()
        {
            var now = DateTimeOffset.Parse("2026-11-26T23:55:00+01:00");
            string first = Page(1, Row("2026-11-27T06:56:00+0800", "LH 230", "1", "A321"),
                Row("2026-11-27T06:57:00+08:00", "XX 99", "3", "A321"),
                Row("2026-11-27T07:02:00+08:00", "LH 55", "1", "TRS"));
            string second = Page(2, Row("2026-11-27T07:15:00+08:00", "LH 234", "1", "A321"),
                Row("2026-11-27T09:00:00+08:00", "LH 236", "1", "A321"));
            string dayStart = Page(1, Row("2026-11-26T06:00:00+01:00", "LH 101", "1", "A321"));
            int calls = 0;
            var flights = FraFeed.ReadAsync(now, (url, token) => {
                if (Uri.UnescapeDataString(url).EndsWith("2026-11-25T23:00:00.000Z")) return Task.FromResult(dayStart);
                calls++;
                Require(url.Contains("&page=" + calls + "&"), "Wrong FRA page.");
                return Task.FromResult(calls == 1 ? first : second);
            }, CancellationToken.None, 1).GetAwaiter().GetResult();
            Require(calls == 2 && flights.Count == 2, "FRA window, pagination, train or T3 exclusion failed.");
            Require(flights[1].Time.Day == 27 && flights[1].Time.Hour == 0 && flights[1].Number == "LH234",
                "Midnight or offset conversion failed.");
            Require(flights[0].Shares.SequenceEqual(new[] { "UA9042" }), "Operating flight codeshares failed.");
            Require(flights[0].Airport == "ZRH" && flights[0].DurationMinutes == 85 && flights[0].Attention == false,
                "Attention and route metadata failed to load.");
            string[] fields = FraBoard.FormatFields(flights[0]);
            Require(fields.SequenceEqual(new[] { "LH   230 ", "ZUERICH-KOELN HBF", "2356", "0020", "1", "A", "259335", "A12" }),
                "Mechanical board field order or format failed.");
            calls = 0;
            var airport = FraFeed.ReadAsync(now, (url, token) => Task.FromResult(
                Uri.UnescapeDataString(url).EndsWith("2026-11-25T23:00:00.000Z") ? dayStart : ++calls == 1 ? first : second),
                CancellationToken.None).GetAwaiter().GetResult();
            Require(airport.Count == 4 && airport.Any(f => f.Terminal == "3") && airport.Any(f => f.Number == "LH55"),
                "The physical-board scope must include other terminals and railway departures.");
            var rail = airport.Single(f => f.IsRail);
            Require(rail.Counter == "259-335" && FraBoard.FormatFields(rail)[6] == "",
                "Railway check-in numbers were not suppressed.");
            var suffixed = FraBoard.FormatFields(new FraFeed.Flight {
                Number = "LH 3460A", Destination = "  NUERNBERG  ", Via = "  WUERZBURG  ", Hall = "B/C",
                Counter = " 9 – 13 / 120-123 "
            });
            Require(suffixed[0] == "LH  3460A" && suffixed[1] == "NUERNBERG-WUERZBURG" &&
                suffixed[5] == "B" && suffixed[6] == "  913", "Reserve tile, compact place or counter banks failed.");
            Require(FraBoard.FormatFields(new FraFeed.Flight { Number = "MLD 864" })[0] == "MLD  864 " &&
                FraBoard.FormatFields(new FraFeed.Flight { Number = "4Y514" })[0] == "4Y   514 ",
                "Three-letter and alphanumeric airline prefixes must keep the same digit alignment.");
            calls = 0;
            string third = Page(3, Row("2026-11-27T11:00:00+08:00", "LH 270", "1", "A321"));
            var extended = FraFeed.ReadAsync(now, (url, token) => Task.FromResult(
                Uri.UnescapeDataString(url).EndsWith("2026-11-25T23:00:00.000Z") ? dayStart : new[] { first, second, third }[calls++]),
                CancellationToken.None, null, 3).GetAwaiter().GetResult();
            Require(calls == 3 && extended.Count == 5 && extended.Any(f => f.Number == "LH236"),
                "Extending the time window did not load later departures.");

            var autumn = DateTimeOffset.Parse("2026-10-25T02:00:00+02:00");
            var fallback = Page(1, Row("2026-10-25T02:10:00+02:00", "LH 250", "1", "A321"),
                Row("2026-10-25T02:10:00+01:00", "LH 250", "1", "A321"),
                Row("2026-10-25T04:00:00+01:00", "LH 260", "1", "A321"));
            flights = FraFeed.ReadAsync(autumn, (url, token) => Task.FromResult(fallback),
                CancellationToken.None).GetAwaiter().GetResult();
            Require(flights.Count == 2 && flights[1].Time - flights[0].Time == TimeSpan.FromHours(1) &&
                flights[0].Time.Hour == flights[1].Time.Hour, "Repeated autumn hour was collapsed.");
        }

        private static void CheckMorningWindow()
        {
            var morning = DateTimeOffset.Parse("2026-11-28T04:20:00+01:00");
            var schedule = Page(1, 1,
                Row("2026-11-28T04:30:00+01:00", "LH 3450", "1", "TRS"),
                Row("2026-11-28T05:05:00+01:00", "DE 101", "3", "A321"),
                Row("2026-11-28T05:40:00+01:00", "LH 201", "1", "A321"),
                Row("2026-11-28T06:40:00+01:00", "LH 202", "1", "A321"),
                Row("2026-11-28T06:42:00+01:00", "LH 206", "1", "A321"),
                Row("2026-11-28T07:40:00+01:00", "LH 203", "1", "A321"),
                Row("2026-11-28T08:40:00+01:00", "LH 204", "1", "A321"),
                Row("2026-11-28T09:40:00+01:00", "LH 205", "1", "A321"),
                Row("2026-11-28T09:41:00+01:00", "LH 207", "1", "A321"));
            string[] last = { "LH202", "LH203", "LH204", "LH205" };
            for (int hours = 1; hours <= 4; hours++)
            {
                var queries = new List<string>();
                var flights = FraFeed.ReadAsync(morning, (url, token) => {
                    queries.Add(Uri.UnescapeDataString(url));
                    return Task.FromResult(schedule);
                }, CancellationToken.None, 1, hours).GetAwaiter().GetResult();
                Require(queries.Count == 2 && queries[1].EndsWith("2026-11-27T23:00:00.000Z") &&
                    flights.First().Number == "LH201" && flights.Last().Number == last[hours - 1],
                    "The T1 morning window did not start at the first local flight and respect its selected duration.");
            }

            var airport = FraFeed.ReadAsync(morning, (url, token) => Task.FromResult(schedule),
                CancellationToken.None, null, 1).GetAwaiter().GetResult();
            Require(airport.Select(flight => flight.Number).SequenceEqual(new[] { "DE101", "LH201" }),
                "The airport-wide morning window was anchored to the wrong scope or a train.");
            var terminal3 = FraFeed.ReadAsync(morning, (url, token) => Task.FromResult(schedule),
                CancellationToken.None, 3, 1).GetAwaiter().GetResult();
            Require(terminal3.Select(flight => flight.Number).SequenceEqual(new[] { "DE101" }),
                "The T3 morning window included other terminals.");
            var closedTerminal = FraFeed.ReadAsync(morning, (url, token) => Task.FromResult(schedule),
                CancellationToken.None, 2, 1).GetAwaiter().GetResult();
            Require(closedTerminal.Count == 0, "A terminal without departures must return an empty list.");
            var afterFirst = FraFeed.ReadAsync(DateTimeOffset.Parse("2026-11-28T05:43:00+01:00"),
                (url, token) => Task.FromResult(schedule), CancellationToken.None, 1, 1).GetAwaiter().GetResult();
            Require(afterFirst.First().Number == "LH201" && afterFirst.Last().Number == "LH206",
                "Normal rolling selection and the 15-minute lookback did not resume after the first flight.");

            var midday = FraFeed.ReadAsync(DateTimeOffset.Parse("2026-11-28T10:30:00+01:00"), (url, token) => Task.FromResult(
                Uri.UnescapeDataString(url).EndsWith("2026-11-27T23:00:00.000Z") ? schedule :
                Page(1, 1, Row("2026-11-28T12:00:00+01:00", "LH 209", "1", "A321"))),
                CancellationToken.None, 1, 1).GetAwaiter().GetResult();
            Require(midday.Count == 0, "A daytime gap was incorrectly treated as the overnight window.");

            int calls = 0;
            var justAfterMidnight = FraFeed.ReadAsync(DateTimeOffset.Parse("2026-11-28T00:05:00+01:00"), (url, token) => {
                calls++;
                return Task.FromResult(schedule);
            }, CancellationToken.None, 1, 1).GetAwaiter().GetResult();
            Require(calls == 1 && justAfterMidnight.First().Number == "LH201",
                "The local midnight lookup should reuse the first page when it already covers midnight.");
            Console.WriteLine("PASS: FRA morning windows of 1–4 hours, airport scope, Berlin midnight and daytime gaps.");
        }

        private static void CheckFullDayWindow()
        {
            var now = DateTimeOffset.Parse("2026-11-30T05:00:00+01:00");
            int requests = 0;
            var flights = FraFeed.ReadAsync(now, (url, token) =>
            {
                int page = ++requests;
                Require(url.Contains("&page=" + page + "&"), "Unexpected page in the 24-hour FRA window.");
                return Task.FromResult(page < 22 ? Page(page, 23,
                    Row(now.AddHours(page).ToString("o"), "LH " + page, "1", "A321")) :
                    Page(page, 23, Row(now.AddHours(24).AddMinutes(-1).ToString("o"), "LH 999", "1", "A321"),
                    Row(now.AddHours(24).ToString("o"), "LH 1000", "1", "A321")));
            }, CancellationToken.None, 1, 24).GetAwaiter().GetResult();
            Require(requests == 22 && flights.Count == 22 && flights.Last().Number == "LH999",
                "The FRA day window must include the next day, paginate past 20 pages and exclude the far endpoint.");
        }

        private static void CheckAttention()
        {
            var now = DateTimeOffset.Parse("2026-11-27T16:00:00+01:00");
            var rows = new[] {
                new FraFeed.Flight { Airport = "MUC", Time = now.AddMinutes(29) },
                new FraFeed.Flight { Airport = "FCO", Time = now.AddMinutes(34) },
                new FraFeed.Flight { Airport = "LHR", Time = now.AddMinutes(42) },
                new FraFeed.Flight { Airport = "FCO", Time = now.AddMinutes(47), Gate = "A53" },
                new FraFeed.Flight { Airport = "JFK", Time = now.AddMinutes(55), DurationMinutes = 470 }
            };
            Require(rows.Select(FraRules.NoticeMinutes).SequenceEqual(new[] { 30, 30, 45, 45, 60 }),
                "Incorrect notice categories.");
            Require(rows.Select(f => FraRules.LampSide(f, now, 0)).SequenceEqual(new[] { 0, -1, 0, -1, 0 }),
                "Thresholds did not produce independently timed alerts.");
            Require(new long[] { 0, 999, 1000, 1999, 2000 }.Select(FraRules.LampPhase)
                .SequenceEqual(new[] { 0, 0, 1, 1, 0 }), "Global phase boundaries are wrong.");
            rows[1].Estimated = now.AddMinutes(30);
            Require(rows.Select(f => FraRules.LampSide(f, now, 1)).SequenceEqual(new[] { 1, 1, 1, -1, 1 }),
                "New alert or existing rows failed to follow the current phase.");
            rows[1].Estimated = now.AddMinutes(40);
            Require(FraRules.LampSide(rows[1], now, 1) == -1, "Moving ETD later must recalculate the alert.");
            rows[1].Estimated = now.AddMinutes(-1);
            foreach (string status in new[] { "Geschlossen", "Boarding", "Verspätet" })
            {
                rows[1].Status = status;
                Require(FraRules.LampSide(rows[1], now, 1) == 1, "Closed gate, delay or elapsed ETD stopped the lamp.");
            }
            foreach (string status in new[] { "Delayed / Annulliert", "Position verlassen" })
            {
                rows[1].Status = status;
                rows[1].Attention = true;
                Require(FraRules.LampSide(rows[1], now, 1) == -1, "Terminal status did not extinguish the lamp.");
            }
            rows[1].Status = "";
            rows[1].Attention = false;
            Require(FraRules.LampSide(rows[1], now, 1) == -1, "Official false was overridden by an inferred alert.");
            rows[1].Attention = true;
            rows[1].Estimated = now.AddHours(3);
            Require(FraRules.LampSide(rows[1], now, 1) == 1, "Official true was overridden by the ETD window.");
            rows[1].Attention = null;
            rows[1].IsRail = true;
            rows[1].Estimated = now.AddMinutes(1);
            Require(FraRules.LampSide(rows[1], now, 1) == -1, "Rail service received an inferred alert.");

            var flight = new FraFeed.Flight { Destination = "New York-John F. Kennedy", Via = "Boston",
                Status = "Verspätet / Annulliert", Gate = "Z22", Time = now, Estimated = now.AddMinutes(30) };
            var fields = FraBoard.FormatFields(flight);
            Require(fields[1].EndsWith("-CANCELLED") && fields[1].Length <= 20 && fields[3] == "1630" &&
                fields[7] == "Z22" && flight.Destination == "New York-John F. Kennedy", "Cancelled suffix broke fixed fields or raw destination.");
            flight.Destination = "Zürich-CANCELLED";
            Require(FraBoard.FormatFields(flight)[1] == "ZUERICH-CANCELLED", "A suffix was appended twice.");
            flight.Status = "";
            Require(FraBoard.FormatFields(flight)[1].StartsWith("ZUERICH-") &&
                !FraBoard.FormatFields(flight)[1].Contains("CANCELLED"), "A stale suffix survived recovery.");
        }

        private static void CheckTypeface(bool required)
        {
            Require(FraTileFont.IsTargetName("Univers LT Std 57 Cn") &&
                FraTileFont.IsTargetName("Univers LT Std 57 Condensed"), "Univers 57 names were rejected.");
            Require(!FraTileFont.IsTargetName("Univers 59 Ultra Condensed") &&
                !FraTileFont.IsTargetName("Univers LT Std 67 Bold Condensed"), "Adjacent Univers faces were accepted.");
            using (var font = new FraTileFont(" 069HIMW"))
            {
                Require(!required || font.IsUnivers, "The requested Univers 57 face did not load.");
                Require("AGNS".All(letter => font.HorizontalStrokeWidth(letter, 7) == 0 &&
                    font.HorizontalStrokeWidth(letter, 27) == 0),
                    "A/G/N/S must use their calibrated outlines without a second stroke.");
                Require("MWTVX".All(letter => font.HorizontalStrokeWidth(letter, 7) == 0),
                    "The smallest tiles should use the plain outlines.");
                foreach (char character in "069MW")
                using (var path = font.CreatePath(character, 20))
                    Require(path.GetBounds().Width > 0 && path.GetBounds().Height > 0, "Missing glyph " + character);
                if (font.IsUnivers)
                using (var m = font.CreatePath('M', 100))
                using (var w = font.CreatePath('W', 100))
                using (var zero = font.CreatePath('0', 100))
                {
                    Require(font.LargeGlyphInkOffset('M', 24) == 0 && font.LargeGlyphInkOffset('W', 24) == 0 &&
                        font.LargeGlyphInkOffset('M', 64) > 1.2f && font.LargeGlyphInkOffset('W', 64) > 1.5f,
                        "M/W stroke compensation must increase only at larger face sizes.");
                    var mb = m.GetBounds();
                    var wb = w.GetBounds();
                    var zb = zero.GetBounds();
                    Require(Math.Abs(mb.Width / mb.Height - 0.58) < 0.01 &&
                        Math.Abs(wb.Width / wb.Height - 0.66) < 0.01 &&
                        Math.Abs(zb.Width / zb.Height - 0.52) < 0.01,
                        "The photo limits for M/W or the native digit width changed.");
                }
                Console.WriteLine(font.IsUnivers ? "PASS: Univers 57 outlines, calibrated M/W and native digits." :
                    "Univers 57 Condensed unavailable; exercising the explicitly marked fallback.");
            }
        }

        private static void CheckReplay(string directory, bool requireUnivers)
        {
            int frame = 0;
            var time = FraBoard.LocalNow;
            const int gateDigit = 47;
            const int destinationStart = 9;
            const int destinationWidth = 20;
            using (var window = new Form { ClientSize = new Size(1920, 450) })
            using (var board = new FraBoard((now, token) => {
                if (frame == 3) throw new HttpRequestException("Simulated outage");
                return Task.FromResult(new List<FraFeed.Flight> {
                    new FraFeed.Flight { Time = time, Number = "LH230", Destination = "Zurich",
                        Gate = frame == 0 ? "A12" : frame == 4 ? "A19" : "A18",
                        Counter = frame >= 4 ? "260-461" : "259-335",
                        Estimated = frame >= 4 ? time.AddMinutes(23) : (DateTimeOffset?)null,
                        Status = frame == 4 || frame == 7 ? "Verspätet" : frame == 5 ? "Delayed / Cancelled" :
                            frame > 5 ? "Final call" : "Boarding", Shares = new[] { "UA9042" } },
                    new FraFeed.Flight { Time = time.AddMinutes(40), Airport = "LHR", Number = "LH902",
                        Destination = "Wolverhampton", Gate = "B36", Shares = new string[0] },
                    new FraFeed.Flight { Time = time.AddMinutes(frame >= 4 ? 28 : 40), Airport = "MUC",
                        Number = "LH609", Destination = "München", Shares = new string[0] }
                });
            }) { Dock = DockStyle.Fill })
            {
                window.Controls.Add(board);
                window.Show();
                board.Activate(true);
                Complete(board.RefreshAsync());
                Settle(board);
                var original = (char[])Read<char[]>(board, "target").Clone();
                var due = Read<long[]>(board, "due");
                var firstTiming = (long[])due.Clone();
                CheckLampsOnFrame(board, time, new[] { 1, 1, -1 });

                frame = 1;
                Complete(board.RefreshAsync());
                var changed = Read<char[]>(board, "target");
                int[] differences = Enumerable.Range(0, changed.Length).Where(i => changed[i] != original[i]).ToArray();
                Require(differences.Length == 1 && differences[0] == gateDigit && changed[gateDigit] == '8',
                    "A gate update changed cells outside its module.");
                Require(Enumerable.Range(0, due.Length).Where(i => due[i] != firstTiming[i]).SequenceEqual(differences),
                    "Unchanged modules received new timing.");
                var gateTiming = (long[])due.Clone();
                frame = 2;
                Complete(board.RefreshAsync());
                Require(due.SequenceEqual(gateTiming), "Repeated snapshot restarted flips.");

                frame = 3;
                var successful = Read<DateTimeOffset?>(board, "updated");
                Complete(board.RefreshAsync());
                Require(Read<int>(board, "failures") == 1 && Read<DateTimeOffset?>(board, "updated") == successful &&
                    Read<char[]>(board, "target")[gateDigit] == '8', "Failed fetch replaced the last good snapshot.");

                frame = 4;
                Complete(board.RefreshAsync());
                Require(due.Where((value, i) => value != gateTiming[i]).Distinct().Count() > 1,
                    "Batch updates are not staggered.");
                Require(!Read<char[]>(board, "current").SequenceEqual(changed), "Replay did not exercise a moving frame.");
                CheckLampsOnFrame(board, time, new[] { 1, 1, 1 });
                Settle(board);
                Require(Read<int>(board, "failures") == 0 && Read<char[]>(board, "current")[gateDigit] == '9',
                    "Recovery did not reach the newest gate.");
                Require(new string(Read<char[]>(board, "current"), 39, 6) == "260461",
                    "Counter digits did not settle independently of the fixed separator.");
                Require(new string(Read<char[]>(board, "current"), destinationStart, destinationWidth).TrimEnd() == "ZURICH-DELAYED",
                    "Delay suffix did not settle.");
                var face = Read<FraTileFont>(board, "tileFont");
                Require(!requireUnivers || face.IsUnivers, "The board did not load Univers with its complete alphabet.");
                foreach (var sprite in Read<Array>(board, "sprites"))
                    Require(ReferenceEquals(face, sprite.GetType().GetField("font",
                        BindingFlags.Instance | BindingFlags.NonPublic).GetValue(sprite)), "Sprite styles used different faces.");

                frame = 5;
                Complete(board.RefreshAsync());
                Settle(board);
                Require(new string(Read<char[]>(board, "current"), destinationStart, destinationWidth).TrimEnd() == "ZURICH-CANCELLED" &&
                    Read<int[]>(board, "lampSides")[0] == -1, "Cancel did not retain the row with its lamp off.");
                frame = 6;
                Complete(board.RefreshAsync());
                Settle(board);
                Require(new string(Read<char[]>(board, "current"), destinationStart, destinationWidth).TrimEnd() == "ZURICH",
                    "Suffix did not flip back to blank.");
                frame = 7;
                Complete(board.RefreshAsync());
                Settle(board);
                frame = 8;
                Complete(board.RefreshAsync());
                Settle(board);
                Require(new string(Read<char[]>(board, "current"), destinationStart, destinationWidth).TrimEnd() == "ZURICH",
                    "A recovered delay did not flip its suffix back to blank.");

                window.ClientSize = new Size(1920, 450);
                board.LoadDemo();
                for (int i = 0; i < 3; i++) Complete(board.RefreshAsync(true));
                Require(board.Panels == 2 && board.CanTurn, "Default two-panel pagination is unavailable.");
                board.SelectPanels(1);
                board.Turn(1);
                Require(Read<int>(board, "page") == 1, "Single-panel pagination failed.");
                Require(Read<List<int>>(board, "movingCells").Count > 0, "Manual paging did not animate.");
                double dwell = (Read<DateTimeOffset>(board, "nextPage") - DateTimeOffset.UtcNow).TotalSeconds;
                Require(dwell > 29 && dwell <= 30, "FRA pages should hold for thirty seconds.");
                Settle(board);
                var nextPage = typeof(FraBoard).GetField("nextPage", BindingFlags.Instance | BindingFlags.NonPublic);
                board.TogglePause();
                nextPage.SetValue(board, DateTimeOffset.MinValue);
                Complete(board.TickAsync());
                Require(Read<int>(board, "page") == 1, "Paused FRA board turned automatically.");
                board.TogglePause();
                Complete(board.TickAsync());
                Require(Read<int>(board, "page") == 1, "Resuming must hold the current page before turning.");
                nextPage.SetValue(board, DateTimeOffset.MinValue);
                Complete(board.TickAsync());
                Require(Read<int>(board, "page") == 2 && Read<List<int>>(board, "movingCells").Count > 0,
                    "Automatic FRA paging did not animate.");
                Settle(board);
                board.Turn(-1);
                Require(Read<int>(board, "page") == 1 && Read<List<int>>(board, "movingCells").Count > 0,
                    "Turning backward must also animate.");
                Settle(board);
                board.SelectPanels(3);
                Require(Read<int>(board, "page") == 0 && board.CanTurn, "Three panels lost the last departures.");
                board.SelectPanels(4);
                window.ClientSize = new Size(1920, 450);
                Require(!board.CanTurn, "Four panels should fit the full board.");
                Require(board.PanelRows == 25, "The physical aspect ratio should fit 25 rows.");
                window.ClientSize = new Size(1920, 650);
                Require(board.PanelRows > 25, "Taller windows should display more rows.");
                window.ClientSize = new Size(1920, 360);
                Require(board.PanelRows < 25, "Shorter windows should display fewer rows.");
                window.ClientSize = new Size(1920, 450);
                Settle(board);
                SavePreview(board, directory, "FRA-T1.png");
                board.SelectPanels(2);
                window.ClientSize = new Size(960, 450);
                Settle(board);
                SavePreview(board, directory, "FRA-T1-2-Panels.png");
                window.ClientSize = new Size(1920, 890);
                Settle(board);
                SavePreview(board, directory, "FRA-T1-25-Rows.png");
                CheckPhysicalAspect(board);
                window.ClientSize = new Size(3840, 2160);
                Settle(board);
                SavePreview(board, directory, "FRA-T1-4K.png");
                CheckUniformGlyphs(board);
                board.SelectPanels(1);
                window.ClientSize = new Size(3840, 1992);
                Settle(board);
                SavePreview(board, directory, "FRA-T1-1-Panel.png");
                CheckSinglePanelHeader(board);
                Complete(board.SelectWindowAsync(1));
                Require(board.WindowHours == 1 && Read<List<FraFeed.Flight>>(board, "flights").Count == 46,
                    "Shortening the time window did not update the displayed departures.");
            }
            Console.WriteLine("PASS: FRA pagination, airport and T1 scopes, physical columns, codeshares, midnight/DST, isolated gate flip, unchanged snapshot, stagger, outage and recovery.");
            Console.WriteLine("PASS: Attention thresholds and phases; in-flight data updates, delay/cancel/recovery suffixes, and shared tile face.");
        }

        private static void CheckLampsOnFrame(FraBoard board, DateTimeOffset now, int[] expected)
        {
            var drawAttention = typeof(FraBoard).GetMethod("DrawAttention", BindingFlags.Instance | BindingFlags.NonPublic);
            using (var graphics = Graphics.FromImage(Read<Bitmap>(board, "frame")))
                drawAttention.Invoke(board, new object[] { graphics, 1, now, null });
            Require(Read<int[]>(board, "lampSides").Take(expected.Length).SequenceEqual(expected),
                "Live snapshot lamp updates were out of phase.");
        }

        private static void SavePreview(FraBoard board, string directory, string name)
        {
            using (var bitmap = new Bitmap(board.Width, board.Height))
            {
                board.DrawToBitmap(bitmap, board.ClientRectangle);
                bitmap.Save(Path.Combine(directory, name));
            }
        }

        private static void CheckSinglePanelHeader(FraBoard board)
        {
            var frame = Read<Bitmap>(board, "frame");
            var first = Read<Point[]>(board, "positions")[0];
            float scale = frame.Width / 484f;
            int headingTop = 0;
            for (int y = 1; y < first.Y && headingTop == 0; y++)
            for (int x = first.X; x < first.X + 18 * scale; x++)
            {
                if (frame.GetPixel(x, y).R < 160) continue;
                headingTop = y;
                break;
            }
            Require(headingTop > 0 && headingTop <= 16 * scale && board.PanelRows == 12,
                "Single-panel top spacing or row capacity regressed.");
            int bezelTop = (int)Math.Round(3 * scale);
            Console.WriteLine("PASS: Single-panel header margin {0}px and {1} rows at 3840x1992.",
                headingTop - bezelTop, board.PanelRows);
            int lastMetal = Enumerable.Range(0, frame.Height).Last(y => frame.GetPixel(2, y).R == 92);
            int statusHeight = frame.Height - lastMetal - 1;
            Require(Math.Abs(statusHeight - 12 * scale) <= 2, "Single-panel status bar is too tall.");
            Console.WriteLine("PASS: Single-panel status bar {0}px at 3840x1992.", statusHeight);
        }

        private static void CheckPhysicalAspect(FraBoard board)
        {
            var frame = Read<Bitmap>(board, "frame");
            float scale = frame.Width / 955f;
            double panelAspect = (frame.Height / scale - 18) / 458;
            Require(board.PanelRows == 25 && panelAspect >= 0.91 && panelAspect <= 0.94,
                "The 25-row panel no longer matches the photographed aspect ratio.");
            int stripX = (int)Math.Round(380 * scale);
            int bluePixels = Enumerable.Range(0, frame.Height).Count(y => frame.GetPixel(stripX, y).B == 150);
            Require(Math.Abs(bluePixels / scale - 28) <= 2, "Departure strip height changed.");
            Console.WriteLine("PASS: 25-row panel height/width {0:F3}, with the widened blue strip.", panelAspect);
        }

        private static void CheckUniformGlyphs(FraBoard board)
        {
            const BindingFlags constants = BindingFlags.Static | BindingFlags.NonPublic;
            var alphabet = (string)typeof(FraBoard).GetField("Alphabet", constants).GetRawConstantValue();
            int frames = (int)typeof(FraBoard).GetField("FramesPerLetter", constants).GetRawConstantValue();
            var dial = Read<Array>(board, "sprites");
            bool hasUnivers = Read<FraTileFont>(board, "tileFont").IsUnivers;
            Func<int, char, Rectangle> ink = (style, letter) =>
            {
                var sprites = dial.GetValue(style);
                var bitmap = (Bitmap)sprites.GetType().GetMethod("Get", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(sprites, new object[] { alphabet.IndexOf(letter) * frames });
                var bounds = Rectangle.Empty;
                int inkPixels = 0;
                // Match fractional ink coverage despite the different white and amber RGB values.
                int threshold = style == 1 || style == 3 ? 159 : 150;
                for (int y = 0; y < bitmap.Height; y++)
                for (int x = 0; x < bitmap.Width; x++)
                {
                    if (bitmap.GetPixel(x, y).R < threshold) continue;
                    inkPixels++;
                    var pixel = new Rectangle(x, y, 1, 1);
                    bounds = bounds.IsEmpty ? pixel : Rectangle.Union(bounds, pixel);
                }
                Require(!bounds.IsEmpty, "No visible ink in tile " + letter);
                if (style == 0 && hasUnivers && (letter == 'M' || letter == 'W'))
                {
                    double density = (double)inkPixels / (bounds.Width * bounds.Height);
                    Require(density >= (letter == 'M' ? 0.55 : 0.44) && density <= 0.82,
                        "The compensated " + letter + " is too thin or its gaps have filled.");
                }
                return bounds;
            };

            var reference = ink(0, 'H');
            var tiles = dial.GetValue(0);
            var getTile = tiles.GetType().GetMethod("Get", BindingFlags.Instance | BindingFlags.NonPublic);
            var blank = (Bitmap)getTile.Invoke(tiles, new object[] { 0 });
            var expectedFace = blank.GetPixel(0, 0);
            for (int y = 0; y < blank.Height; y++)
            for (int x = 0; x < blank.Width; x++)
                Require(blank.GetPixel(x, y) == expectedFace, "A settled tile is split into separate faces.");
            double coverage = (double)reference.Height / blank.Height;
            Require(coverage >= 0.80 && coverage <= 0.96, "The 4K cap should nearly fill the face. Coverage: " + coverage);
            Console.WriteLine("PASS: Continuous settled face, with {0}px cap / {1}px face at 4K.", reference.Height, blank.Height);
            foreach (char letter in "IMTW069")
            {
                var glyph = ink(0, letter);
                Require(Math.Abs(reference.Top - glyph.Top) <= 1 && Math.Abs(reference.Height - glyph.Height) <= 2,
                    "Tile " + letter + " departed from the common cap height.");
                var amberTile = ink(1, letter);
                Require(amberTile.Top == glyph.Top && Math.Abs(amberTile.Height - glyph.Height) <= 1,
                    "The same glyph changed size between white and amber columns.");
            }
            Require(ink(0, 'W').Width > ink(0, 'I').Width, "Distinct glyph widths were lost.");
            var positions = Read<Point[]>(board, "positions");
            var frame = Read<Bitmap>(board, "frame");
            double pitchX = (positions[8].X - positions[0].X) / 8.0;
            Require(pitchX - blank.Width >= 5 && pitchX - blank.Width <= 6,
                "The horizontal space between adjacent flip faces regressed.");
            int gap = (int)Math.Round(2 * pitchX - blank.Width);
            var starts = new[] { 9, 29, 33, 37 };
            Require(starts.All(start => Math.Abs(positions[start].X - positions[start - 1].X - blank.Width - gap) <= 1),
                "Columns from Flight through Terminal should have the same one-slot gap.");
            int lampEdge = Enumerable.Range(0, positions[0].X)
                .Last(x => frame.GetPixel(x, positions[0].Y).R == 21) + 1;
            Require(Math.Abs(positions[0].X - lampEdge - gap) <= 1, "The lamp-to-flight gap should match the data columns.");
            double faceAspect = (double)blank.Height / blank.Width;
            Require(faceAspect >= 1.38 && faceAspect <= 1.58, "The 4K face should match the portrait proportions of the reference.");
            Console.WriteLine("PASS: {0}x{1}px flip faces and {2}px column gaps at 4K.", blank.Width, blank.Height, gap);
            Console.WriteLine("PASS: Horizontal character step {0:F1}px at 4K.", pitchX);
            Require(positions[42].X - positions[41].X > 1.8 * (positions[41].X - positions[40].X),
                "The counter's fixed separator needs its own gap between the two banks.");
            int separatorX = (positions[41].X + blank.Width + positions[42].X) / 2;
            int separatorY = positions[41].Y + blank.Height / 2;
            Require(frame.GetPixel(separatorX, separatorY).R > 150 && frame.GetPixel(separatorX, separatorY - 8).R < 150,
                "The fixed counter dash was missing or drawn as a flip tile.");
            float counterCenter = (positions[39].X + positions[44].X + blank.Width) / 2f;
            int counterSampleX = (int)Math.Round(counterCenter);
            float scale = frame.Width / 955f;
            var headingBands = new[] { 26, 35, 44 };
            for (int language = 0; language < 2; language++)
            {
                var bounds = Rectangle.Empty;
                for (int y = (int)(headingBands[language] * scale); y < (int)(headingBands[language + 1] * scale); y++)
                for (int x = counterSampleX - 75; x <= counterSampleX + 75; x++)
                {
                    if (frame.GetPixel(x, y).G < 160) continue;
                    var pixel = new Rectangle(x, y, 1, 1);
                    bounds = bounds.IsEmpty ? pixel : Rectangle.Union(bounds, pixel);
                }
                Require(!bounds.IsEmpty && Math.Abs((bounds.Left + bounds.Right) / 2f - counterCenter) <= 2f &&
                    bounds.Height >= reference.Height * 0.60 && bounds.Height <= reference.Height * 0.78,
                    "Counter heading must be centered on the digits and use the measured height.");
                Console.WriteLine("PASS: Counter heading height {0}px / data height {1}px.", bounds.Height, reference.Height);
            }
            int cellsPerRow = (int)typeof(FraBoard).GetField("CellsPerRow", constants).GetValue(null);
            double pitch = (double)(positions[cellsPerRow * 5].Y - positions[0].Y) / 5;
            Require(pitch >= 53 && pitch <= 54, "The 4K row spacing no longer matches the photo.");
            Console.WriteLine("PASS: 4K row pitch {0:F1}px.", pitch);
            for (int color = 0; color < 2; color++)
            {
                var hour = ink(color, '6');
                var minute = ink(color + 2, '6');
                double ratio = (double)minute.Height / hour.Height;
                Require(ratio >= 0.56 && ratio <= 0.66 &&
                    Math.Abs(minute.Top - hour.Top) <= 1, "Minute size or top alignment changed.");
                Console.WriteLine("PASS: {0} minute height {1}px / hour height {2}px.",
                    color == 0 ? "Scheduled" : "Estimated", minute.Height, hour.Height);
            }
            Console.WriteLine("PASS: Shared cap height for H/I/M/T/W/0/6/9 at 4K, distinct widths and top-aligned minutes.");
        }

        private static void CheckLive(string directory)
        {
            using (var client = new HttpClient { Timeout = TimeSpan.FromSeconds(20) })
            using (var board = new FraBoard(async (now, token) => {
                try { return await FraFeed.ReadAsync(client, now, token); }
                catch (Exception error) { LogError(error); throw; }
            }))
            using (var window = new Form { ClientSize = new Size(1920, 450), ShowInTaskbar = false, Opacity = 0 })
            {
                window.Controls.Add(board);
                board.Dock = DockStyle.Fill;
                board.SelectPanels(4);
                window.Show();
                board.Activate(true);
                DateTimeOffset? previous = null;
                for (int i = 1; i <= 2; i++)
                {
                    var deadline = Stopwatch.StartNew();
                    do
                    {
                        // Poll the same entry point as the desktop's once-per-second timer.
                        Complete(board.TickAsync());
                        if (Read<DateTimeOffset?>(board, "updated") != previous || Read<int>(board, "failures") != 0) break;
                        var wait = Stopwatch.StartNew();
                        PumpUntil(() => wait.ElapsedMilliseconds >= 1000, 3000, "FRA UI message pump stopped.");
                    } while (deadline.ElapsedMilliseconds < 76000);
                    var fetched = Read<DateTimeOffset?>(board, "updated");
                    Require(fetched.HasValue && fetched != previous && Read<int>(board, "failures") == 0,
                        "FRA official refresh failed. Failures " + Read<int>(board, "failures") +
                        ", scheduled " + Read<DateTimeOffset>(board, "next").ToString("o") +
                        ", checked " + DateTimeOffset.UtcNow.ToString("o") + ", active=" + Read<bool>(board, "active") +
                        ", demo=" + Read<bool>(board, "demo") + ", pending=" +
                        (Read<CancellationTokenSource>(board, "request") != null) + ", disposed=" + board.IsDisposed + ".");
                    previous = fetched;
                    var flights = Read<List<FraFeed.Flight>>(board, "flights");
                    Console.WriteLine("Accepted official snapshot " + i + " at " + fetched.Value.ToString("o") + ".");
                    Settle(board);
                    var line = string.Format("Snapshot {0}: fetched {1:o}, settled {2:o}, {3} departures (terminal counts: {4})",
                        i, fetched.Value, DateTimeOffset.UtcNow, flights.Count,
                        string.Join(", ", flights.GroupBy(f => f.Terminal).Select(group => group.Key + "=" + group.Count())));
                    Console.WriteLine(line);
                    File.WriteAllLines(Path.Combine(directory, "fra-live-" + i + ".tsv"), new[] {
                        line, "Scheduled\tFlight\tDestination\tVia\tEstimated\tTerminal\tHall\tCounter\tGate\tStatus\tCodeshares"
                    }.Concat(flights.Select(f => string.Join("\t", f.Time.ToString("o"), f.Number, f.Destination, f.Via,
                        f.Estimated.HasValue ? f.Estimated.Value.ToString("o") : "", f.Terminal, f.Hall, f.Counter,
                        f.Gate, f.Status, string.Join(", ", f.Shares)))));
                }
            }
        }

        private static void LogError(Exception error)
        {
            for (; error != null; error = error.InnerException)
                Console.Error.WriteLine(error.GetType().FullName + ": " + error.Message);
        }

        private static T Read<T>(FraBoard board, string field)
        {
            return (T)typeof(FraBoard).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(board);
        }

        private static void Settle(FraBoard board)
        {
            try
            {
                PumpUntil(() => Read<char[]>(board, "current").SequenceEqual(Read<char[]>(board, "target")), 12000,
                    "FRA flap animation did not settle.");
            }
            catch (InvalidOperationException)
            {
                var current = Read<char[]>(board, "current");
                var target = Read<char[]>(board, "target");
                var differences = Enumerable.Range(0, current.Length).Where(i => current[i] != target[i]).ToList();
                Console.Error.WriteLine(differences.Count + " pending modules, timer enabled=" +
                    Read<System.Windows.Forms.Timer>(board, "animation").Enabled + ": " +
                    string.Join(", ", differences.Take(8).Select(i => i + "=" + current[i] + ">" + target[i])));
                throw;
            }
        }

        private static void Complete(Task task)
        {
            PumpUntil(() => task.IsCompleted, 45000, "FRA fetch did not complete.");
            task.GetAwaiter().GetResult();
        }

        private static void PumpUntil(Func<bool> done, int milliseconds, string message)
        {
            var clock = Stopwatch.StartNew();
            while (!done() && clock.ElapsedMilliseconds < milliseconds)
            {
                Application.DoEvents();
                Thread.Sleep(10);
            }
            Require(done(), message);
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
