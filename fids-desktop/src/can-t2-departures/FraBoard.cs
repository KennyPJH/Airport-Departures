using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PkxDepartures
{
    internal sealed partial class FraBoard : Control
    {
        private const int MaxPanels = 4;
        private const int MinPanelRows = 10;
        private const int MaxPanelRows = 40;
        private const int PanelWidth = 458;
        private const int RailWidth = 13;
        private const int StandardRowTop = 46;
        private const int SinglePanelHeaderReduction = 16;
        // The photographed 25-row panel is about 0.92 as high as it is wide.
        private const float RowHeight = 13.35f;
        private const int ChassisBelowRows = 44;
        private const int FlipMilliseconds = 42;
        private const int RowDelayMilliseconds = 18;
        private const int PanelDelayMilliseconds = 44;
        private const int RefreshSeconds = 60;
        private const string Alphabet = " ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789*-.:'/,()+&";
        private const int FlightWidth = 9;
        private const int DestinationWidth = 20;
        private const int CounterColumn = 6;
        private const int CounterBankWidth = 3;
        private const float CellPitch = 7.05f;
        private const float CellFaceWidth = 5.8f;
        private const float ColumnFaceGap = 2 * CellPitch - CellFaceWidth;
        private const int LampWidth = 18;
        private const float ViaHeaderOffset = 9 * CellPitch + 1;
        private static readonly int[] RetrySeconds = { 60, 120, 240, 300 };
        private static readonly string[] German = { "Flug", "nach", "planmäßig", "erwartet", "Terminal", "Halle", "Schalter", "Flugsteig" };
        private static readonly string[] English = { "Flight", "to", "scheduled", "estimated", "Terminal", "Hall", "Counter", "Gate" };
        private static readonly int[] HeaderOffsets = { 0, 0, 0, -3, -10, -1, 0, -1 };
        private static readonly int[] Widths = { FlightWidth, DestinationWidth, 4, 4, 1, 1, CounterBankWidth * 2, 3 };
        private static readonly float[] Columns = BuildColumns();
        private static readonly Regex FlightParts = new Regex(@"^([A-Z]{3}|[A-Z0-9]{2})([0-9]{1,4})([A-Z]?)$");
        private static readonly Regex CounterRange = new Regex(@"^([0-9]{1,3})(?: *- *([0-9]{1,3}))?$");
        private static readonly int CellsPerRow = Widths.Sum();

        private static float[] BuildColumns()
        {
            var columns = new float[Widths.Length];
            columns[0] = LampWidth + ColumnFaceGap;
            for (int column = 1; column <= 4; column++)
                columns[column] = columns[column - 1] + (Widths[column - 1] + 1) * CellPitch;
            columns[5] = columns[4] + 23;
            columns[CounterColumn] = columns[5] + 21;
            columns[7] = columns[CounterColumn] + 2 * CounterBankWidth * CellPitch + CellFaceWidth + 17.15f;
            float rightEdge = columns[7] + (Widths[7] - 1) * CellPitch + CellFaceWidth;
            float margin = (PanelWidth - rightEdge) / 2;
            for (int column = 0; column < columns.Length; column++) columns[column] += margin;
            return columns;
        }

        private readonly ToolTip flightTip = new ToolTip();
        private readonly HttpClient client = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        private readonly System.Windows.Forms.Timer animation = new System.Windows.Forms.Timer { Interval = 20 };
        private readonly System.Windows.Forms.Timer attentionTimer = new System.Windows.Forms.Timer();
        private static readonly Stopwatch AttentionClock = Stopwatch.StartNew();
        private readonly Stopwatch motion = Stopwatch.StartNew();
        private readonly char[] current = new string(' ', MaxPanels * MaxPanelRows * CellsPerRow).ToCharArray();
        private readonly char[] target = new string(' ', MaxPanels * MaxPanelRows * CellsPerRow).ToCharArray();
        private readonly List<int> movingCells = new List<int>();
        private readonly long[] due = new long[MaxPanels * MaxPanelRows * CellsPerRow];
        private readonly Func<DateTimeOffset, CancellationToken, Task<List<FraFeed.Flight>>> read;
        private List<FraFeed.Flight> flights = new List<FraFeed.Flight>();
        private CancellationTokenSource request;
        private bool abandoned;
        private DateTimeOffset next;
        private DateTimeOffset? updated;
        private int failures;
        private bool active;
        private bool demo;
        private bool stacked;
        private Func<int, CancellationToken, Task<List<FraFeed.Flight>>> selectedRead;
        private string sourceCode = "FRA";
        private TimeZoneInfo sourceZone = FraFeed.Zone;
        private bool sourceLive = true;
        private double sourceRefreshSeconds = RefreshSeconds;
        private int demoFrame;
        private int hoveredRow = -1;
        private DateTimeOffset demoStart;
        private int page;

        internal bool TerminalOnly { get; set; }
        internal int Panels { get; private set; }
        internal int PanelRows { get; private set; }
        internal int WindowHours { get; private set; }
        internal bool CanTurn { get { return PageCount > 1; } }
        internal bool Updating { get { return request != null; } }
        internal bool Failed { get { return failures > 0; } }
        internal DateTimeOffset? Updated { get { return updated; } }
        private int VisibleRows { get { return Panels * PanelRows; } }
        private int HeaderReduction { get { return Panels == 1 ? SinglePanelHeaderReduction : 0; } }
        private int RowTop { get { return StandardRowTop - HeaderReduction; } }
        private int StatusBarHeight { get { return Panels == 1 ? 12 : 18; } }
        private float LampLeft { get { return Columns[0] - LampWidth - ColumnFaceGap; } }
        private int BoardWidth { get { return PanelColumns * PanelWidth + (PanelColumns + 1) * RailWidth; } }
        private int PanelColumns { get { return stacked ? 1 : Panels; } }
        private float PanelHeight { get { return RowTop + PanelRows * RowHeight + ChassisBelowRows; } }
        private float BoardHeight { get { return (stacked ? Panels : 1) * PanelHeight + StatusBarHeight; } }
        private int PageCount { get { return Math.Max(1, (flights.Count + VisibleRows - 1) / VisibleRows); } }
        internal static DateTimeOffset LocalNow { get { return TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, FraFeed.Zone); } }

        public FraBoard() : this(null) { }

        internal FraBoard(Func<DateTimeOffset, CancellationToken, Task<List<FraFeed.Flight>>> read)
        {
            this.read = read ?? ((now, token) => FraFeed.ReadAsync(client, now, token, TerminalOnly ? 1 : (int?)null, WindowHours));
            Panels = 2;
            PanelRows = MinPanelRows;
            WindowHours = 2;
            DoubleBuffered = true;
            ResizeRedraw = true;
            BackColor = Color.FromArgb(17, 18, 20);
            animation.Tick += (sender, args) => Animate();
            attentionTimer.Tick += (sender, args) => TickAttention();
        }

        public void LoadDemo()
        {
            demo = true;
            demoStart = LocalNow;
            PresentDemo();
        }

        private void PresentDemo()
        {
            flights = DemoFlights(demoStart, TerminalOnly, WindowHours, demoFrame);
            page = Math.Min(page, PageCount - 1);
            Present();
        }

        internal static List<FraFeed.Flight> DemoFlights(DateTimeOffset start, bool terminalOnly, int hours, int frame)
        {
            var names = new[] { "Zürich", "Straßburg", "Antalya", "Bukarest", "Manchester", "Krakau",
                "München", "Wien", "Rom-Fiumicino", "Berlin", "Lissabon", "Kopenhagen-Kastrup", "Oslo",
                "Genf", "Paris Ch. de Gaulle", "Brüssel", "Madrid", "Prag", "Stockholm-Arlanda",
                "Hamburg", "Tallinn", "Dublin", "Helsinki", "Köln Hbf", "Stuttgart Hbf", "London-Heathrow",
                "Warschau", "München", "Bologna", "New York-JFK", "Istanbul", "Doha", "Dubai-International",
                "Montréal", "Peking", "Graz", "Neapel", "Rio de Janeiro", "Bergen", "Düsseldorf Hbf" };
            int limit = terminalOnly ? 75 : hours == 2 ? 91 : 100;
            int available = Math.Min(limit, hours * 46);
            return Enumerable.Range(0, available).Select(index => {
                var time = start.AddMinutes(index * 4 / 3);
                bool otherTerminal = !terminalOnly && index % 8 == 5;
                return new FraFeed.Flight {
                    Time = time,
                    Estimated = index % 9 == 4 || (frame == 3 && index % 9 == 3) ? time.AddMinutes(25) : (DateTimeOffset?)null,
                    Number = (otherTerminal ? "DE" : index % 10 == 4 ? "OS" : "LH") + (230 + index),
                    Destination = names[index % names.Length],
                    Via = index % names.Length == 24 ? "Mannheim Hbf" : "",
                    Terminal = otherTerminal ? "3" : "1",
                    Hall = otherTerminal ? "J" : index % 3 == 1 ? "B" : "A",
                    Counter = otherTerminal ? "804-818" : index % 3 == 1 ? "313-335" : "259-335",
                    Gate = index == 0 && frame != 0 ? "A18" : (otherTerminal ? "J" : index % 3 == 1 ? "B" : "A") + (12 + index % 46),
                    Airport = index == 30 ? "JFK" : index % 8 == 5 ? "LHR" : "MUC",
                    DurationMinutes = index == 30 ? 480 : 100,
                    IsRail = index % names.Length == 23 || index % names.Length == 24 || index % names.Length == 39,
                    Status = frame != 0 && index == 4 ? "Delayed" :
                        frame == 3 && index == 6 ? "Cancelled" : index < 9 ? "Boarding" : "",
                    Shares = index == 0 ? new[] { "LX3601", "UA9042" } : new string[0]
                };
            }).ToList();
        }

        internal void SelectFeed(string code, TimeZoneInfo zone, bool live, TimeSpan refreshInterval, bool terminalOnly,
            Func<int, CancellationToken, Task<List<FraFeed.Flight>>> fetch)
        {
            selectedRead = fetch;
            sourceCode = code;
            sourceZone = zone;
            sourceLive = live;
            sourceRefreshSeconds = refreshInterval.TotalSeconds;
            demo = false;
            TerminalOnly = terminalOnly;
            if (request != null) { abandoned = true; request.Cancel(); }
            next = DateTimeOffset.MinValue;
            updated = null;
            failures = page = 0;
            flights.Clear();
            Present(false);
        }

        public void Activate(bool value)
        {
            active = value;
            if (!active)
            {
                if (request != null) { abandoned = true; request.Cancel(); }
                animation.Stop();
                attentionTimer.Stop();
            }
            else
            {
                if (movingCells.Count != 0) animation.Start();
                TickAttention();
            }
        }

        public async Task RefreshAsync(bool manual = false)
        {
            if (!active || request != null) return;
            if (demo)
            {
                if (manual)
                {
                    demoFrame = (demoFrame + 1) % 4;
                    PresentDemo();
                }
                return;
            }

            using (var pending = new CancellationTokenSource())
            {
                request = pending;
                abandoned = false;
                try
                {
                    pending.CancelAfter(TimeSpan.FromSeconds(40));
                    var selected = selectedRead;
                    var rows = selected == null ? await read(DateTimeOffset.UtcNow, pending.Token) :
                        await selected(WindowHours, pending.Token);
                    pending.Token.ThrowIfCancellationRequested();
                    if (!active || selected != selectedRead) return;
                    flights = rows;
                    updated = DateTimeOffset.UtcNow;
                    failures = 0;
                    page = Math.Min(page, PageCount - 1);
                    Present();
                }
                catch (Exception error)
                {
                    if (!(error is HttpRequestException || error is OperationCanceledException || error is FormatException ||
                        error is System.IO.IOException || error is ArgumentException || error is InvalidOperationException)) throw;
                    if (active && !abandoned) failures = Math.Min(failures + 1, RetrySeconds.Length);
                }
                finally
                {
                    request = null;
                    next = abandoned ? DateTimeOffset.MinValue : DateTimeOffset.UtcNow.AddSeconds(
                        failures == 0 ? sourceRefreshSeconds : RetrySeconds[failures - 1]);
                    if (!abandoned && !sourceLive && failures == 0) next = DateTimeOffset.MaxValue;
                    if (active) { decorationsDirty = true; Invalidate(); }
                }
            }
        }

        public Task TickAsync()
        {
            return !demo && DateTimeOffset.UtcNow >= next ? RefreshAsync() : Task.FromResult(0);
        }

        internal void SelectPanels(int count) { SelectLayout(count, false); }

        internal void SelectLayout(int count, bool stack)
        {
            if (count < 1 || count > MaxPanels) throw new ArgumentOutOfRangeException("count");
            if (count == Panels && stack == stacked) return;
            int firstRow = page * VisibleRows;
            Panels = count;
            stacked = stack;
            Reflow(firstRow);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (Panels == 0) return;
            if (FitRows() != PanelRows) Reflow(page * VisibleRows);
        }

        private int FitRows()
        {
            if (ClientSize.Width <= 0 || ClientSize.Height <= 0) return PanelRows;
            float logicalHeight = ClientSize.Height * (float)BoardWidth / ClientSize.Width;
            float panelHeight = (logicalHeight - StatusBarHeight) / (stacked ? Panels : 1);
            int rows = (int)((panelHeight - RowTop - ChassisBelowRows) / RowHeight);
            return Math.Min(MaxPanelRows, Math.Max(MinPanelRows, rows));
        }

        private void Reflow(int firstRow)
        {
            PanelRows = FitRows();
            page = Math.Min(PageCount - 1, firstRow / VisibleRows);
            ReleaseRendering();
            Present(false);
        }

        internal async Task SelectWindowAsync(int hours)
        {
            if (hours < 1 || hours > 24) throw new ArgumentOutOfRangeException("hours");
            if (WindowHours == hours) return;
            WindowHours = hours;
            if (demo)
            {
                PresentDemo();
                return;
            }
            next = DateTimeOffset.MinValue;
            if (request != null)
            {
                abandoned = true;
                request.Cancel();
                return;
            }
            await RefreshAsync();
        }

        internal void Turn(int direction)
        {
            if (!CanTurn) return;
            page = (page + direction + PageCount) % PageCount;
            Present(false);
        }

        private void Present(bool animate = true)
        {
            movingCells.Clear();
            decorationsDirty = true;
            if (!animate) repaintCells = true;
            ResetFlightTip();
            int index = 0;
            long now = motion.ElapsedMilliseconds;
            for (int row = 0; row < MaxPanels * MaxPanelRows; row++)
            {
                int flight = page * VisibleRows + row;
                var fields = row < VisibleRows && flight < flights.Count ? FormatFields(flights[flight]) : null;
                for (int column = 0; column < Widths.Length; column++)
                {
                    string value = fields == null ? "" : fields[column];
                    for (int cell = 0; cell < Widths[column]; cell++, index++)
                    {
                        char nextLetter = cell < value.Length ? value[cell] : ' ';
                        if (target[index] != nextLetter)
                        {
                            if (current[index] == target[index])
                                due[index] = now + row % PanelRows * RowDelayMilliseconds + row / PanelRows * PanelDelayMilliseconds + index % 5 * 7;
                            else if (current[index] == nextLetter) repaintCells = true;
                        }
                        target[index] = nextLetter;
                        if (!animate || row >= VisibleRows) current[index] = nextLetter;
                        else if (current[index] != nextLetter) movingCells.Add(index);
                    }
                }
            }
            if (active && movingCells.Count != 0) animation.Start();
            else animation.Stop();
            if (active) ScheduleAttentionTick();
            Invalidate();
        }

        internal static string[] FormatFields(FraFeed.Flight flight)
        {
            string code = DisplayText(flight.Number).Replace(" ", "");
            var parts = FlightParts.Match(code);
            string flightNumber = parts.Success
                ? parts.Groups[1].Value + parts.Groups[2].Value.PadLeft(FlightWidth - 1 - parts.Groups[1].Length) +
                    parts.Groups[3].Value.PadRight(1)
                : FitPlace(code, FlightWidth - 1).PadRight(FlightWidth);
            string via = Regex.Replace(DisplayText(flight.Via), " +", " ").Trim();
            string destination = Regex.Replace(DisplayText(flight.Destination), " +", " ").Trim();
            string suffix = FraRules.DestinationSuffix(flight.StatusKey ?? FraRules.StatusKey(flight.Status));
            while (destination.EndsWith("-DELAYED", StringComparison.Ordinal) ||
                   destination.EndsWith("-CANCELLED", StringComparison.Ordinal))
                destination = destination.Substring(0, destination.LastIndexOf('-')).TrimEnd();
            if (suffix.Length > 0)
            {
                destination = FitPlace(destination, DestinationWidth - suffix.Length).TrimEnd() + suffix;
            }
            else if (via.Length > 0)
            {
                int viaWidth = Math.Min(via.Length, Math.Max(9, DestinationWidth - 1 - destination.Length));
                destination = FitPlace(destination, DestinationWidth - 1 - viaWidth).TrimEnd() + "-" + FitPlace(via, viaWidth);
            }
            else destination = FitPlace(destination, DestinationWidth);
            string counter = "";
            if (!flight.IsRail)
            {
                string primary = DisplayText(flight.Counter).Split(',', '/', ';')[0].Trim();
                var range = CounterRange.Match(primary);
                if (range.Success)
                    counter = range.Groups[1].Value.PadLeft(CounterBankWidth) + range.Groups[2].Value;
            }
            return new[] {
                flightNumber,
                destination, flight.Time.ToString("HHmm", CultureInfo.InvariantCulture),
                flight.Estimated.HasValue ? flight.Estimated.Value.ToString("HHmm", CultureInfo.InvariantCulture) : "",
                DisplayText(flight.Terminal), new string(DisplayText(flight.Hall).Where(c => c >= 'A' && c <= 'Z').Take(1).ToArray()),
                counter, DisplayText(flight.Gate)
            };
        }

        private static string FitPlace(string value, int width)
        {
            if (value.Length <= width) return value;
            int space = value.LastIndexOf(' ', width);
            return value.Substring(0, space >= width / 2 ? space : width);
        }

        private void Animate()
        {
            long now = motion.ElapsedMilliseconds;
            UpdateMovingTiles(now);
            int remaining = 0;
            for (int i = 0; i < movingCells.Count; i++)
            {
                int index = movingCells[i];
                if (current[index] != target[index]) movingCells[remaining++] = index;
            }
            movingCells.RemoveRange(remaining, movingCells.Count - remaining);
            if (remaining == 0) animation.Stop();
        }

        private void AdvanceTile(int index, long now)
        {
            long elapsed = now - due[index];
            if (elapsed < FlipMilliseconds) return;
            int position = Alphabet.IndexOf(current[index]);
            int distance = (Alphabet.IndexOf(target[index]) - position + Alphabet.Length) % Alphabet.Length;
            int steps = (int)Math.Min(distance, elapsed / FlipMilliseconds);
            current[index] = Alphabet[(position + steps) % Alphabet.Length];
            due[index] += steps * FlipMilliseconds;
        }

        private static string DisplayText(string value)
        {
            value = (value ?? "").ToUpperInvariant().Replace("Ä", "AE").Replace("Ö", "OE").Replace("Ü", "UE")
                .Replace("ß", "SS").Replace("ẞ", "SS").Replace("’", "'").Replace("–", "-").Replace("—", "-");
            var text = new StringBuilder();
            foreach (char letter in value)
            {
                if (char.IsSurrogate(letter)) { text.Append(' '); continue; }
                if (Alphabet.IndexOf(letter) >= 0) text.Append(letter);
                else foreach (char part in letter.ToString().Normalize(NormalizationForm.FormD))
                    if (CharUnicodeInfo.GetUnicodeCategory(part) != UnicodeCategory.NonSpacingMark)
                        text.Append(Alphabet.IndexOf(part) >= 0 ? part : ' ');
            }
            return text.ToString();
        }

        private float LayoutScale
        {
            get { return Math.Min(ClientSize.Width / (float)BoardWidth, ClientSize.Height / (float)BoardHeight); }
        }

        private int PanelLeft(int panel) { return RailWidth + panel % PanelColumns * (PanelWidth + RailWidth); }
        private float PanelTop(int panel) { return panel / PanelColumns * PanelHeight; }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            float scale = LayoutScale;
            if (scale <= 0) return;
            float x = (e.X - (ClientSize.Width - BoardWidth * scale) / 2) / scale - RailWidth;
            float y = (e.Y - (ClientSize.Height - BoardHeight * scale) / 2) / scale;
            int panel = stacked ? (int)Math.Floor(y / PanelHeight) : (int)Math.Floor(x / (PanelWidth + RailWidth));
            int row = (int)Math.Floor((y - PanelTop(panel) - RowTop) / RowHeight);
            int index = page * VisibleRows + panel * PanelRows + row;
            if (panel < 0 || panel >= Panels || x < 0 || (stacked && x >= PanelWidth) || x % (PanelWidth + RailWidth) >= PanelWidth ||
                row < 0 || row >= PanelRows || index >= flights.Count)
            {
                ResetFlightTip();
                return;
            }
            if (hoveredRow == index) return;
            hoveredRow = index;
            var flight = flights[index];
            var details = new List<string> { flight.Number + "  " + flight.Destination };
            if (!string.IsNullOrEmpty(flight.Via)) details.Add("Über / via  " + flight.Via);
            if (!flight.IsRail && !string.IsNullOrEmpty(flight.Counter)) details.Add("Schalter / counter  " + flight.Counter);
            if (!string.IsNullOrEmpty(flight.Gate)) details.Add("Flugsteig / gate  " + flight.Gate);
            if (!string.IsNullOrEmpty(flight.Status)) details.Add(flight.Status);
            if (flight.Shares.Length != 0) details.Add("Codeshare  " + string.Join(", ", flight.Shares));
            flightTip.SetToolTip(this, string.Join(Environment.NewLine, details));
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            ResetFlightTip();
            base.OnMouseLeave(e);
        }

        private void ResetFlightTip()
        {
            if (hoveredRow < 0) return;
            hoveredRow = -1;
            flightTip.SetToolTip(this, null);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                Activate(false);
                animation.Dispose();
                attentionTimer.Dispose();
                flightTip.Dispose();
                client.Dispose();
                ReleaseRendering();
                if (tileFont != null) tileFont.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
