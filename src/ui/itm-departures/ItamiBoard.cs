using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PkxDepartures
{
    internal enum ItamiLayout { Single, SideBySide, Stacked }

    internal class ItamiBoard : Control
    {
        private const int WidthUnits = 1480, PreviewHeight = 738, PanelGap = 8;
        private const int FooterHeight = 25;
        private const int FlipMilliseconds = 520;
        private const int PageFlapMilliseconds = 110;
        private const int PageFlapColumnDelay = 32, PageFlapPanelDelay = 90;
        private const int MinPageFlaps = 5, MaxPageFlaps = 11;
        private const int FirstRow = 94, RowHeight = 68;
        private const int FrameLeft = 26, FrameWidth = WidthUnits - 2 * FrameLeft;
        private static readonly int[] Columns = { 105, 303, 462, 765, 939, 1111, 1301, 1441 };
        private static readonly string[] Labels = { "航空会社", "便 名", "行 先", "定 刻", "変 更", "備 考", "搭乗口" };
        private static readonly string[] EnglishLabels = { "Airline", "Flight No.", "Destination", "Scheduled", "Will Depart", "Remarks", "Gate" };
        private const int FlightTileWidth = 37, TimeColonWidth = 18;
        private readonly Font numberFont = new Font("Arial", 44, FontStyle.Regular, GraphicsUnit.Pixel);
        private readonly Font placeFont = new Font("Yu Gothic", 37, FontStyle.Bold, GraphicsUnit.Pixel);
        private readonly Font chinesePlaceFont = new Font("Microsoft YaHei UI", 35, FontStyle.Bold, GraphicsUnit.Pixel);
        private readonly Font remarksFont = new Font("Yu Gothic", 23, FontStyle.Bold, GraphicsUnit.Pixel);
        private readonly Font chineseRemarksFont = new Font("Microsoft YaHei UI", 23, FontStyle.Bold, GraphicsUnit.Pixel);
        private readonly Font destinationEnglishFont = new Font("Arial", 18, FontStyle.Regular, GraphicsUnit.Pixel);
        private readonly Font chineseSmallFont = new Font("Microsoft YaHei UI", 17, FontStyle.Regular, GraphicsUnit.Pixel);
        private readonly Font japaneseFont = new Font("Yu Gothic UI", 24, FontStyle.Bold, GraphicsUnit.Pixel);
        private readonly Font latinFont = new Font("Arial", 20, FontStyle.Regular, GraphicsUnit.Pixel);
        private readonly Font smallFont = new Font("Yu Gothic UI", 17, FontStyle.Regular, GraphicsUnit.Pixel);
        private readonly Dictionary<string, Bitmap> logos = new Dictionary<string, Bitmap>();
        private readonly ImageAttributes airlineImageAttributes = new ImageAttributes();
        private readonly System.Windows.Forms.Timer animation = new System.Windows.Forms.Timer { Interval = 15 };
        protected List<FlapDeparture> flights = new List<FlapDeparture>();
        private List<FlapDeparture> snapshot = new List<FlapDeparture>();
        private readonly Dictionary<Tuple<DateTime, string>, DateTimeOffset?> capitalSchedules =
            new Dictionary<Tuple<DateTime, string>, DateTimeOffset?>();
        private FlapDeparture[] shown = new FlapDeparture[1], previous, pageFlaps;
        private readonly Stopwatch flip = new Stopwatch();
        private readonly Dictionary<FlapDeparture, Bitmap> faces = new Dictionary<FlapDeparture, Bitmap>();
        protected int rowsPerPanel = 1;
        private int panelWidth, panelHeight;
        private float scale;
        private Bitmap frame, blankFace;
        private DateTimeOffset nextRefresh, nextPage;
        private CancellationTokenSource request;
        protected int page;
        private bool active;
        protected bool showingTomorrow;
        private string error = "";

        internal FlapSource Source { get; private set; }
        internal bool Paused { get; private set; }
        internal bool CanTurn { get { return PageCount > 1; } }
        internal bool CanRefresh { get { return request == null; } }
        internal string Error { get { return error; } }
        internal DateTimeOffset? Updated { get; private set; }
        internal ItamiLayout LayoutMode { get; private set; }
        internal int WindowHours { get; private set; }
        private int pageSeconds;
        protected virtual int DefaultPageSeconds { get { return 30; } }
        private int PageSeconds { get { return pageSeconds == 0 ? DefaultPageSeconds : pageSeconds; } }

        internal virtual void ConfigurePlayback(int page, int language)
        {
            pageSeconds = page;
            nextPage = DateTimeOffset.UtcNow.AddSeconds(PageSeconds);
        }
        protected int PanelCount { get { return LayoutMode == ItamiLayout.Single ? 1 : 2; } }
        protected int PageSize { get { return rowsPerPanel * PanelCount; } }
        protected virtual int PageCount { get { return Math.Max(1, (flights.Count + PageSize - 1) / PageSize); } }
        protected bool JapaneseRows { get { return Source == null || Source.Zone.Id == "Tokyo Standard Time"; } }

        internal ItamiBoard()
        {
            BackColor = Color.FromArgb(17, 18, 18);
            airlineImageAttributes.SetWrapMode(WrapMode.TileFlipXY);
            WindowHours = 4;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            animation.Tick += (sender, args) =>
            {
                if (flip.ElapsedMilliseconds >= AnimationLength) StopFlip();
                Invalidate();
            };
        }

        internal void SelectLayout(ItamiLayout layout)
        {
            if (LayoutMode == layout) return;
            int firstFlight = page * PageSize;
            LayoutMode = layout;
            Reflow(ClientSize, firstFlight);
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            if (shown != null && animation != null) Reflow(ClientSize, page * PageSize);
            base.OnSizeChanged(e);
        }

        internal void Activate(bool value)
        {
            if (active == value) return;
            active = value;
            if (active) nextRefresh = DateTimeOffset.MinValue;
            else
            {
                CancelRequest();
                StopFlip();
            }
        }

        internal void SelectSource(FlapSource source)
        {
            if (Source == source) return;
            CancelRequest();
            Source = source;
            Updated = null;
            error = "";
            page = 0;
            nextRefresh = DateTimeOffset.MinValue;
            flights.Clear();
            ResetRenderer();
            snapshot.Clear();
            capitalSchedules.Clear();
            showingTomorrow = false;
            shown = new FlapDeparture[PageSize];
            StopFlip();
            Invalidate();
        }

        private void CancelRequest()
        {
            var pending = request;
            request = null;
            if (pending != null) pending.Cancel();
        }

        internal async Task TickAsync()
        {
            var now = DateTimeOffset.UtcNow;
            TickClock(now);
            if (!Paused && CanTurn && now >= nextPage) Turn(1);
            if (now >= nextRefresh) await RefreshAsync();
        }

        internal async Task RefreshAsync(bool manual = false)
        {
            if (!active || Source == null || request != null || (!manual && DateTimeOffset.UtcNow < nextRefresh)) return;
            var current = new CancellationTokenSource();
            request = current;
            var source = Source;
            try
            {
                var updated = await source.Read(WindowHours, current.Token);
                if (request != current) return;
                ApplyCapitalScheduleChanges(updated, source.LocalTime(DateTimeOffset.UtcNow).Date);
                snapshot = updated;
                ApplyWindow();
                page = Math.Min(page, PageCount - 1);
                error = "";
                bool fillingBoard = flights.Count > 0 && shown.All(row => row == null);
                Updated = DateTimeOffset.UtcNow;
                nextRefresh = source.Live ? Updated.Value.Add(source.RefreshInterval) : DateTimeOffset.MaxValue;
                if (fillingBoard)
                {
                    nextPage = Updated.Value.AddSeconds(PageSeconds);
                    ShowPageWithFlaps();
                }
                else ShowPage(true);
            }
            catch (Exception failure)
            {
                if (!(failure is OperationCanceledException || failure is HttpRequestException ||
                    failure is IOException || failure is FormatException || failure is ArgumentException ||
                    failure is InvalidOperationException)) throw;
                if (request != current) return;
                error = failure is InvalidDataException ? failure.Message : "读取失败 · F5 重试";
                nextRefresh = source.Live ? DateTimeOffset.UtcNow.AddSeconds(30) : DateTimeOffset.MaxValue;
                Invalidate();
            }
            finally
            {
                if (request == current) request = null;
                current.Dispose();
            }
        }

        internal async Task SelectWindowAsync(int hours)
        {
            if (WindowHours == hours) return;
            WindowHours = hours;
            if (Source == null) return;
            CancelRequest();
            page = 0;
            ApplyWindow();
            nextPage = DateTimeOffset.UtcNow.AddSeconds(PageSeconds);
            ShowPage(false);
            if (Source.Live || !Updated.HasValue) await RefreshAsync(true);
        }

        private void ApplyWindow()
        {
            showingTomorrow = false;
            flights = ItamiSources.SelectWindow(Source, snapshot, WindowHours, out showingTomorrow);
        }

        private void ApplyCapitalScheduleChanges(List<FlapDeparture> updated, DateTime today)
        {
            var cutoff = today.AddDays(-1);
            foreach (var key in capitalSchedules.Keys.Where(key => key.Item1 < cutoff).ToArray())
                capitalSchedules.Remove(key);
            foreach (var service in updated.Where(row => row.CapitalServiceKey != null)
                .GroupBy(row => Tuple.Create(row.Time.Date, row.CapitalServiceKey)))
            {
                // Multiple services with the same number and route cannot be linked by this key.
                if (service.Count() != 1)
                {
                    capitalSchedules[service.Key] = null;
                    continue;
                }
                var row = service.First();
                DateTimeOffset? original;
                if (!capitalSchedules.TryGetValue(service.Key, out original))
                    capitalSchedules.Add(service.Key, row.Time);
                else if (original.HasValue && row.Time != original.Value)
                {
                    var published = row.Time;
                    row.CapitalPublishedTime = published;
                    row.Time = original.Value;
                    if (row.Estimate < published) row.Estimate = null;
                    if (row.Revised != "欠航") row.Revised = ItamiSources.Clock(row.WindowTime);
                }
            }
        }

        internal void Turn(int direction)
        {
            if (!CanTurn) return;
            page = (page + PageCount + direction) % PageCount;
            nextPage = DateTimeOffset.UtcNow.AddSeconds(PageSeconds);
            ShowPageWithFlaps();
        }

        private void ShowPageWithFlaps()
        {
            ShowPage(true);
            if (previous != null)
                pageFlaps = previous.Concat(shown).Distinct().ToArray();
        }

        internal void TogglePause()
        {
            Paused = !Paused;
            nextPage = DateTimeOffset.UtcNow.AddSeconds(PageSeconds);
        }

        protected virtual void TickClock(DateTimeOffset now) { }
        protected virtual void ResetRenderer() { }

        protected virtual void ShowPage(bool animate)
        {
            var next = new FlapDeparture[PageSize];
            int first = page * PageSize;
            flights.CopyTo(first, next, 0, Math.Min(PageSize, flights.Count - first));
            for (int i = 0; i < next.Length && i < shown.Length; i++)
                if (SameFace(shown[i], next[i])) next[i] = shown[i];
            if (animate && !shown.Zip(next, SameFace).All(equal => equal))
            {
                previous = shown;
                pageFlaps = null;
                if (scale > 0)
                    foreach (var flight in previous.Concat(next)) Face(flight);
                flip.Restart();
                animation.Start();
            }
            shown = next;
            if (!animate) StopFlip();
            else ReleaseUnusedFaces();
            Invalidate();
        }

        private void StopFlip()
        {
            animation.Stop();
            flip.Reset();
            previous = pageFlaps = null;
            ReleaseUnusedFaces();
        }

        private void ReleaseUnusedFaces()
        {
            foreach (var flight in faces.Keys.Where(flight => !shown.Contains(flight) &&
                (previous == null || !previous.Contains(flight))).ToArray())
            {
                faces[flight].Dispose();
                faces.Remove(flight);
            }
        }

        private static bool SameFace(FlapDeparture a, FlapDeparture b)
        {
            if (a == null || b == null) return a == b;
            return a.Time == b.Time && a.Airline == b.Airline && a.Flight == b.Flight &&
                a.Destination == b.Destination && a.English == b.English && a.Revised == b.Revised &&
                a.Remarks == b.Remarks && a.RemarksEnglish == b.RemarksEnglish && a.Gate == b.Gate && a.Boarding == b.Boarding;
        }

        protected override void OnPaint(PaintEventArgs e) { Render(e.Graphics, ClientRectangle); }

        protected int ColumnsOnScreen { get { return LayoutMode == ItamiLayout.SideBySide ? 2 : 1; } }
        protected int PanelsDown { get { return LayoutMode == ItamiLayout.Stacked ? 2 : 1; } }
        private int Pixels(float units) { return (int)Math.Round(units * scale); }
        private int BottomRail { get { return panelHeight - Math.Max(3, Pixels(12)); } }
        private int RowTop(int row) { return Pixels(FirstRow) + (BottomRail - Pixels(FirstRow)) * row / rowsPerPanel; }
        private int RowDelay { get { return Math.Min(37, 260 / Math.Max(1, rowsPerPanel - 1)); } }
        private static int PageFlapLength { get { return (Columns.Length - 2) * PageFlapColumnDelay + MaxPageFlaps * PageFlapMilliseconds; } }
        private int AnimationLength
        {
            get
            {
                return RowDelay * (rowsPerPanel - 1) +
                    (pageFlaps == null ? FlipMilliseconds : PageFlapLength + (PanelCount - 1) * PageFlapPanelDelay);
            }
        }

        protected virtual void Reflow(Size size, int firstFlight)
        {
            if (size.Width <= PanelGap || size.Height <= FooterHeight + PanelGap)
            {
                page = firstFlight / PageSize;
                ShowPage(false);
                return;
            }
            int height = (size.Height - FooterHeight - (PanelsDown - 1) * PanelGap) / PanelsDown;
            int availableWidth = (size.Width - (ColumnsOnScreen - 1) * PanelGap) / ColumnsOnScreen;
            // Keep a full header and one row even in very short windows.
            int width = Math.Min(availableWidth, height * WidthUnits / (FirstRow + RowHeight + 16));
            bool resized = width != panelWidth || height != panelHeight;
            if (resized)
            {
                StopFlip();
                DropSurfaces();
                panelWidth = width;
                panelHeight = height;
                scale = panelWidth / (float)WidthUnits;
                rowsPerPanel = Math.Max(1, (BottomRail - Pixels(FirstRow)) / Math.Max(1, Pixels(RowHeight)));
            }
            if (resized || shown.Length != PageSize)
            {
                page = Math.Min(firstFlight / PageSize, PageCount - 1);
                ShowPage(false);
            }
        }

        protected virtual void Render(Graphics g, Rectangle bounds)
        {
            if (bounds.Width <= PanelGap || bounds.Height <= FooterHeight + PanelGap) return;
            Reflow(bounds.Size, page * PageSize);
            var state = g.Save();
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.CompositingMode = CompositingMode.SourceCopy;
            int usedWidth = ColumnsOnScreen * panelWidth + (ColumnsOnScreen - 1) * PanelGap;
            int left = bounds.X + (bounds.Width - usedWidth) / 2;
            if (frame == null) frame = CreateFrame();
            float elapsed = (float)flip.Elapsed.TotalMilliseconds;
            for (int panel = 0; panel < PanelCount; panel++)
            {
                var origin = new Point(left + panel % ColumnsOnScreen * (panelWidth + PanelGap),
                    bounds.Y + panel / ColumnsOnScreen * (panelHeight + PanelGap));
                g.DrawImageUnscaled(frame, origin);
                for (int row = 0; row < rowsPerPanel; row++)
                {
                    int index = panel * rowsPerPanel + row;
                    Bitmap next = Face(shown[index]);
                    int rowTop = RowTop(row), rowBottom = RowTop(row + 1);
                    var target = new Rectangle(origin.X + Pixels(FrameLeft + 3),
                        origin.Y + (rowTop + rowBottom - next.Height) / 2, next.Width, next.Height);
                    if (previous == null || previous[index] == shown[index])
                        g.DrawImageUnscaled(next, target.Location);
                    else if (pageFlaps != null)
                        DrawPageFlaps(g, index, target, elapsed - RowDelay * row - PageFlapPanelDelay * panel);
                    else
                        DrawFlip(g, Face(previous[index]), next, target, new Rectangle(Point.Empty, next.Size),
                            (elapsed - RowDelay * row) / FlipMilliseconds);
                }
            }
            g.Restore(state);
            var footer = new RectangleF(bounds.X, bounds.Bottom - FooterHeight, bounds.Width, FooterHeight);
            using (var backdrop = new SolidBrush(BackColor)) g.FillRectangle(backdrop, footer);
            string pageLabel = flights.Count == 0 ? "第 0 / 0 页" :
                string.Format(CultureInfo.InvariantCulture, "第 {0} / {1} 页", page + 1, PageCount);
            if (showingTomorrow && flights.Count > 0) pageLabel = "次日航班  ·  " + pageLabel;
            DrawText(g, pageLabel, chineseSmallFont, footer, StringAlignment.Center, Color.Silver);
            string notice = error;
            if (notice.Length == 0 && Source != null && flights.Count == 0)
                notice = Updated.HasValue ? "暂无可显示的出发航班" : "正在读取航班…";
            if (notice.Length != 0)
            {
                var area = new RectangleF(left, bounds.Y + panelHeight - 27, panelWidth, 24);
                using (var backdrop = new SolidBrush(BackColor)) g.FillRectangle(backdrop, area);
                DrawText(g, notice, smallFont, area, StringAlignment.Center, Color.Silver);
            }
        }

        private void DropSurfaces()
        {
            if (frame != null) frame.Dispose();
            if (blankFace != null) blankFace.Dispose();
            frame = blankFace = null;
            foreach (var face in faces.Values) face.Dispose();
            faces.Clear();
        }

        private Bitmap CreateFrame()
        {
            var bitmap = new Bitmap(panelWidth, panelHeight, PixelFormat.Format32bppPArgb);
            int left = Pixels(FrameLeft), width = Pixels(FrameWidth), top = Pixels(22);
            using (var g = Graphics.FromImage(bitmap))
            using (var body = new LinearGradientBrush(new Rectangle(Point.Empty, bitmap.Size),
                Color.FromArgb(37, 38, 38), Color.FromArgb(18, 19, 19), 90f))
            using (var panel = new SolidBrush(Color.FromArgb(31, 32, 31)))
            using (var rail = new Pen(Color.FromArgb(164, 165, 156), Math.Max(1, Pixels(4))))
            {
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.FillRectangle(body, 0, 0, panelWidth, panelHeight);
                g.FillRectangle(panel, left, top, width, BottomRail - top);
                g.ScaleTransform(scale, scale);
                for (int i = 0; i < Labels.Length; i++)
                {
                    int start = Columns[i], columnWidth = Columns[i + 1] - start;
                    DrawText(g, Labels[i], japaneseFont, new RectangleF(start + 8, 34, columnWidth - 12, 28), StringAlignment.Near, Color.Silver);
                    DrawText(g, EnglishLabels[i], latinFont, new RectangleF(start + 8, 62, columnWidth - 12, 22), StringAlignment.Near, Color.Silver);
                }
                g.ResetTransform();
                g.DrawRectangle(rail, left, top, width, BottomRail - top);
                for (int i = 0; i < rowsPerPanel; i++)
                    g.DrawLine(rail, left, RowTop(i), left + width, RowTop(i));
            }
            return bitmap;
        }

        private Bitmap Face(FlapDeparture flight)
        {
            Bitmap bitmap;
            if (flight == null && blankFace != null) return blankFace;
            if (flight != null && faces.TryGetValue(flight, out bitmap)) return bitmap;
            bitmap = new Bitmap(Math.Max(1, Pixels(FrameWidth - 6)), Math.Max(2, Pixels(RowHeight - 4)), PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(bitmap))
            {
                g.Clear(Color.FromArgb(31, 32, 31));
                g.TranslateTransform(-Pixels(FrameLeft + 3), -Pixels(2));
                g.ScaleTransform(scale, scale);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                DrawFace(g, flight, 0);
            }
            if (flight == null) blankFace = bitmap;
            else faces.Add(flight, bitmap);
            return bitmap;
        }

        private void DrawPageFlaps(Graphics g, int index, Rectangle row, float elapsed)
        {
            var oldFlight = previous[index];
            var newFlight = shown[index];
            if (elapsed <= 0 || elapsed >= PageFlapLength)
            {
                g.DrawImageUnscaled(Face(elapsed <= 0 ? oldFlight : newFlight), row.Location);
                return;
            }

            // Split the cached row at the physical columns. Each stack has its own start and stop.
            int faceLeft = Pixels(FrameLeft + 3);
            int left = 0;
            for (int column = 0; column < Columns.Length - 1; column++)
            {
                int right = column == Columns.Length - 2 ? row.Width :
                    Math.Min(row.Width, Pixels(Columns[column + 1]) - faceLeft);
                if (right <= left) continue;
                int flapCount = MinPageFlaps + (index * 13 + column * 5) % (MaxPageFlaps - MinPageFlaps + 1);
                float time = elapsed - column * PageFlapColumnDelay;
                var slice = new Rectangle(left, 0, right - left, row.Height);
                var target = new Rectangle(row.X + left, row.Y, slice.Width, slice.Height);
                left = right;
                if (time <= 0 || time >= flapCount * PageFlapMilliseconds)
                {
                    Blit(g, Face(time <= 0 ? oldFlight : newFlight), target, slice);
                    continue;
                }

                int flap = (int)(time / PageFlapMilliseconds);
                int first = index * 7 + column * 3 + flap;
                var from = flap == 0 ? oldFlight : pageFlaps[(first - 1) % pageFlaps.Length];
                var to = flap + 1 == flapCount ? newFlight : pageFlaps[first % pageFlaps.Length];
                DrawFlip(g, Face(from), Face(to), target, slice, (time % PageFlapMilliseconds) / PageFlapMilliseconds);
            }
        }

        private static void Blit(Graphics g, Bitmap face, Rectangle target, Rectangle source)
        {
            if (target.Height > 0)
                g.DrawImage(face, target, source, GraphicsUnit.Pixel);
        }

        private static void DrawFlip(Graphics g, Bitmap previous, Bitmap next, Rectangle row, Rectangle slice, float progress)
        {
            if (progress <= 0 || progress >= 1 || previous == next)
            {
                Blit(g, progress <= 0 ? previous : next, row, slice);
                return;
            }
            int half = row.Height / 2, pivot = row.Y + half;
            int lower = row.Height - half;
            var topSlice = new Rectangle(slice.X, 0, slice.Width, half);
            var bottomSlice = new Rectangle(slice.X, half, slice.Width, lower);
            Blit(g, next, new Rectangle(row.X, row.Y, row.Width, half), topSlice);
            Blit(g, previous, new Rectangle(row.X, pivot, row.Width, lower), bottomSlice);
            int height = (int)(half * Math.Abs(1 - 2 * progress));
            if (progress < 0.5f)
                Blit(g, previous, new Rectangle(row.X, pivot - height, row.Width, height), topSlice);
            else
                Blit(g, next, new Rectangle(row.X, pivot, row.Width, height), bottomSlice);
        }

        private void DrawFace(Graphics g, FlapDeparture flight, int y)
        {
            using (var backing = new SolidBrush(Color.FromArgb(31, 32, 31)))
                g.FillRectangle(backing, FrameLeft + 3, y + 2, FrameWidth - 6, RowHeight - 4);
            using (var face = new LinearGradientBrush(new Rectangle(0, y + 5, 1, 58),
                Color.FromArgb(37, 38, 36), Color.FromArgb(25, 26, 25), 90f))
            {
                for (int i = 0; i < Columns.Length - 1; i++)
                {
                    if (i == 1 && (flight == null || flight.Flight.Length <= 4))
                    {
                        for (int tile = 0; tile < 4; tile++)
                            g.FillRectangle(face, FlightTileLeft(tile), y + 5, FlightTileWidth - 3, 58);
                    }
                    else if (i == 3 || (i == 4 && (flight == null || flight.Revised.Length == 0 || IsClock(flight.Revised))))
                    {
                        g.FillRectangle(face, ClockTileLeft(i, false), y + 5, ClockTileWidth(i), 58);
                        g.FillRectangle(face, ClockTileLeft(i, true), y + 5, ClockTileWidth(i), 58);
                    }
                    else
                        g.FillRectangle(face, Columns[i] + 3, y + 5, Columns[i + 1] - Columns[i] - 7, 58);
                }
            }
            using (var lamp = new SolidBrush(Color.FromArgb(25, 44, 44))) g.FillEllipse(lamp, 56, y + 21, 25, 25);
            if (flight != null)
            {
                if (flight.Boarding)
                {
                    using (var glow = new SolidBrush(Color.FromArgb(25, 107, 111))) g.FillEllipse(glow, 52, y + 17, 33, 33);
                    using (var lamp = new SolidBrush(Color.FromArgb(82, 244, 242))) g.FillEllipse(lamp, 57, y + 22, 23, 23);
                    using (var core = new SolidBrush(Color.FromArgb(208, 255, 252))) g.FillEllipse(core, 61, y + 26, 15, 15);
                }
                PaintAirline(g, flight.Airline, y);
                if (flight.Flight.Length <= 4)
                {
                    string digits = flight.Flight.PadLeft(4);
                    for (int tile = 0; tile < digits.Length; tile++)
                        DrawNumber(g, digits[tile].ToString(), FlightTileLeft(tile), FlightTileWidth - 3, y);
                }
                else DrawNumber(g, flight.Flight, Columns[1] + 6, Columns[2] - Columns[1] - 12, y);
                PaintDestination(g, flight, y);
                DrawClock(g, ItamiSources.Clock(Source == null ? flight.Time : Source.LocalTime(flight.Time)), 3, y);
                if (flight.Revised == "欠航") Pair(g, "欠航", "Cancelled", 4, y);
                else if (IsClock(flight.Revised)) DrawClock(g, flight.Revised, 4, y);
                else DrawNumber(g, flight.Revised, Columns[4] + 6, Columns[5] - Columns[4] - 12, y);
                Pair(g, flight.Remarks, flight.RemarksEnglish, 5, y);
                DrawNumber(g, flight.Gate, Columns[6] + 6, Columns[7] - Columns[6] - 12, y);
            }
            using (var hinge = new Pen(Color.FromArgb(95, 5, 5, 5), 2))
                for (int i = 0; i < Columns.Length - 1; i++)
                    g.DrawLine(hinge, Columns[i] + 4, y + 34, Columns[i + 1] - 5, y + 34);
        }

        private static int FlightTileLeft(int tile) { return Columns[1] + 7 + tile * FlightTileWidth; }
        private static int ClockTileWidth(int column) { return (Columns[column + 1] - Columns[column] - 8 - TimeColonWidth) / 2; }
        private static int ClockTileLeft(int column, bool minutes)
        {
            return Columns[column] + 4 + (minutes ? ClockTileWidth(column) + TimeColonWidth : 0);
        }
        private static bool IsClock(string value) { return value.Length == 5 && value[2] == ':'; }

        private void DrawClock(Graphics g, string value, int column, int y)
        {
            int left = ClockTileLeft(column, false), width = ClockTileWidth(column);
            DrawNumber(g, value.Substring(0, 2), left, width, y);
            DrawNumber(g, ":", left + width, TimeColonWidth, y);
            DrawNumber(g, value.Substring(3), ClockTileLeft(column, true), width, y);
        }

        private void DrawNumber(Graphics g, string value, int left, int width, int y)
        {
            if (string.IsNullOrWhiteSpace(value)) return;
            using (var glyphs = new GraphicsPath())
            using (var ink = new SolidBrush(Color.Gainsboro))
            using (var placement = new Matrix())
            using (var format = StringFormat.GenericTypographic)
            {
                glyphs.AddString(value, numberFont.FontFamily, (int)numberFont.Style, numberFont.Size,
                    PointF.Empty, format);
                var bounds = glyphs.GetBounds();
                if (bounds.Width <= 0 || bounds.Height <= 0) return;
                float fit = Math.Min(1, (width - 4) / bounds.Width);
                placement.Translate(left + (width - bounds.Width * fit) / 2, y + (RowHeight - bounds.Height * fit) / 2);
                placement.Scale(fit, fit);
                placement.Translate(-bounds.X, -bounds.Y);
                glyphs.Transform(placement);
                g.FillPath(ink, glyphs);
            }
        }

        private void PaintDestination(Graphics g, FlapDeparture flight, int y)
        {
            bool japanese = JapaneseRows;
            int left = Columns[2] + 13, width = Columns[3] - left - 10;
            string english = string.Equals(flight.Destination, flight.English, StringComparison.OrdinalIgnoreCase) ? "" : flight.English;
            using (var localFace = new Bitmap(Math.Max(1, Pixels(width)), Math.Max(1, Pixels(43)), PixelFormat.Format32bppPArgb))
            using (var englishFace = english.Length == 0 ? null :
                new Bitmap(localFace.Width, Math.Max(1, Pixels(26)), PixelFormat.Format32bppPArgb))
            {
                using (var line = Graphics.FromImage(localFace))
                {
                    line.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    line.ScaleTransform(scale, scale);
                    var area = new RectangleF(0, 0, width, 43);
                    if (japanese)
                    {
                        line.SmoothingMode = SmoothingMode.AntiAlias;
                        DrawJapaneseLine(line, flight.Destination, placeFont, area);
                    }
                    else FitText(line, flight.Destination, chinesePlaceFont, area, 0f);
                }
                if (englishFace != null)
                    using (var line = Graphics.FromImage(englishFace))
                    {
                        line.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                        line.ScaleTransform(scale, scale);
                        PaintDestinationEnglish(line, english, new RectangleF(0, 0, width, 26));
                    }
                Rectangle localInk = InkBounds(localFace);
                Rectangle englishInk = englishFace == null ? Rectangle.Empty : InkBounds(englishFace);
                int gap = localInk.IsEmpty || englishInk.IsEmpty ? 0 : Pixels(6);
                var origin = new[] { new PointF(left, y) };
                using (var transform = g.Transform) transform.TransformPoints(origin);
                int x = (int)Math.Round(origin[0].X);
                int top = (int)Math.Round(origin[0].Y) + (Pixels(RowHeight) - localInk.Height - gap - englishInk.Height) / 2 + Pixels(1);
                var state = g.Save();
                g.ResetTransform();
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                if (!localInk.IsEmpty)
                    g.DrawImage(localFace, new Rectangle(x, top, localInk.Width, localInk.Height), localInk, GraphicsUnit.Pixel);
                if (!englishInk.IsEmpty)
                    g.DrawImage(englishFace, new Rectangle(x, top + localInk.Height + gap, englishInk.Width, englishInk.Height),
                        englishInk, GraphicsUnit.Pixel);
                g.Restore(state);
            }
        }

        private static Rectangle InkBounds(Bitmap image)
        {
            var bounds = new Rectangle(Point.Empty, image.Size);
            var data = image.LockBits(bounds, ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
            try
            {
                var pixels = new byte[data.Stride * data.Height];
                Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
                int left = image.Width, top = image.Height, right = -1, bottom = -1;
                for (int y = 0; y < image.Height; y++)
                    for (int x = 0; x < image.Width; x++)
                        if (pixels[y * data.Stride + 4 * x + 3] > 5)
                        {
                            left = Math.Min(left, x);
                            right = Math.Max(right, x);
                            top = Math.Min(top, y);
                            bottom = y;
                        }
                return right < 0 ? Rectangle.Empty : Rectangle.FromLTRB(left, top, right + 1, bottom + 1);
            }
            finally { image.UnlockBits(data); }
        }

        private void PaintDestinationEnglish(Graphics g, string value, RectangleF area)
        {
            float width = g.MeasureString(value, destinationEnglishFont).Width;
            if (width <= area.Width || destinationEnglishFont.Size * area.Width / width >= 14)
            {
                FitText(g, value, destinationEnglishFont, area, 0f);
                return;
            }
            string firstLine = "", secondLine = "";
            float bestWidth = width;
            foreach (Match space in Regex.Matches(value, @"\s+"))
            {
                string first = value.Substring(0, space.Index);
                string second = value.Substring(space.Index + space.Length);
                float lineWidth = Math.Max(g.MeasureString(first, destinationEnglishFont).Width,
                    g.MeasureString(second, destinationEnglishFont).Width);
                if (lineWidth >= bestWidth) continue;
                bestWidth = lineWidth;
                firstLine = first;
                secondLine = second;
            }
            if (firstLine.Length > 0 && secondLine.Length > 0)
            {
                float size = Math.Min(13, destinationEnglishFont.Size * (area.Width - 2) / bestWidth);
                float halfHeight = area.Height / 2;
                using (var compact = new Font(destinationEnglishFont.FontFamily, size, FontStyle.Regular, GraphicsUnit.Pixel))
                {
                    DrawText(g, firstLine, compact, new RectangleF(area.X, area.Y, area.Width, halfHeight),
                        StringAlignment.Near, Color.Gainsboro);
                    DrawText(g, secondLine, compact, new RectangleF(area.X, area.Y + halfHeight, area.Width, halfHeight),
                        StringAlignment.Near, Color.Gainsboro);
                }
                return;
            }
            FitText(g, value, destinationEnglishFont, area, 0f);
        }

        internal void PaintAirline(Graphics g, string code, int y)
        {
            if (code.Length == 0) return;
            var card = new Rectangle(Columns[0] + 8, y + 15, 176, 38);
            Bitmap logo;
            if (!logos.TryGetValue(code, out logo))
            {
                var assembly = typeof(ItamiBoard).Assembly;
                using (Stream stream = AirportBoards.RuntimeAssets.Open(assembly, "Itami.Plate." + code + ".png"))
                {
                    if (stream != null)
                        using (var image = new Bitmap(stream))
                        {
                            // Compose transparent artwork at its source size so resampling uses one plate.
                            logo = new Bitmap(image.Width, image.Height, PixelFormat.Format32bppPArgb);
                            using (var plate = Graphics.FromImage(logo))
                            {
                                plate.Clear(AirportBoards.AirlineLogos.NeutralPlate);
                                plate.DrawImageUnscaled(image, 0, 0);
                            }
                        }
                }
                logos.Add(code, logo);
            }
            if (logo == null) logo = AirportBoards.AirlineLogos.FallbackPlate(code);
            if (logo != null)
                g.DrawImage(logo, card, 0, 0, logo.Width, logo.Height, GraphicsUnit.Pixel, airlineImageAttributes);
            else
            {
                using (var plate = new SolidBrush(AirportBoards.AirlineLogos.NeutralPlate)) g.FillRectangle(plate, card);
                DrawText(g, code, japaneseFont, card, StringAlignment.Center, Color.FromArgb(30, 48, 65));
            }
        }

        private void Cell(Graphics g, string value, Font font, int index, int y)
        {
            DrawText(g, value, font, new RectangleF(Columns[index] + 8, y + 5, Columns[index + 1] - Columns[index] - 16, 58),
                StringAlignment.Center, Color.Gainsboro);
        }

        private void Pair(Graphics g, string main, string english, int index, int y)
        {
            Font englishFont = destinationEnglishFont;
            if (string.IsNullOrEmpty(main) || string.Equals(main, english, StringComparison.OrdinalIgnoreCase))
            {
                Cell(g, string.IsNullOrEmpty(main) ? english : main, englishFont, index, y);
                return;
            }
            int left = Columns[index] + 9, width = Columns[index + 1] - left - 9;
            var area = new RectangleF(left, y + 8, width, 26);
            if (JapaneseRows) DrawJapaneseLine(g, main, remarksFont, area);
            else FitText(g, main, chineseRemarksFont, area);
            FitText(g, english, englishFont, new RectangleF(left, y + 34, width, 24));
        }

        private static void DrawJapaneseLine(Graphics g, string value, Font font, RectangleF area)
        {
            if (string.IsNullOrWhiteSpace(value)) return;
            using (var glyphs = new GraphicsPath())
            using (var ink = new SolidBrush(Color.Gainsboro))
            using (var placement = new Matrix())
            using (var format = StringFormat.GenericTypographic)
            {
                glyphs.AddString(value, font.FontFamily, (int)font.Style, font.Size, PointF.Empty, format);
                var bounds = glyphs.GetBounds();
                if (bounds.Width <= 0 || bounds.Height <= 0) return;
                float fit = Math.Min(1, Math.Min((area.Width - 2) / bounds.Width, (area.Height - 2) / bounds.Height));
                placement.Translate(area.Left + 1, area.Top + (area.Height - bounds.Height * fit) / 2);
                placement.Scale(fit, fit);
                placement.Translate(-bounds.X, -bounds.Y);
                glyphs.Transform(placement);
                g.FillPath(ink, glyphs);
            }
        }

        private static void FitText(Graphics g, string value, Font font, RectangleF area, float minimumScale = 0.65f)
        {
            if (string.IsNullOrEmpty(value)) return;
            float measured = g.MeasureString(value, font).Width;
            if (measured <= area.Width)
                DrawText(g, value, font, area, StringAlignment.Near, Color.Gainsboro);
            else
                using (var smaller = new Font(font.FontFamily, Math.Max(minimumScale, (area.Width - 2) / measured) * font.Size,
                    font.Style, GraphicsUnit.Pixel))
                    DrawText(g, value, smaller, area, StringAlignment.Near, Color.Gainsboro);
        }

        private static void DrawText(Graphics g, string value, Font font, RectangleF area, StringAlignment alignment, Color color)
        {
            if (string.IsNullOrEmpty(value)) return;
            using (var brush = new SolidBrush(color))
            using (var format = new StringFormat { Alignment = alignment, LineAlignment = StringAlignment.Center,
                FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
                g.DrawString(value, font, brush, area, format);
        }

        internal static void SavePreview(string path)
        {
            using (var board = new ItamiBoard())
            using (var bitmap = new Bitmap(WidthUnits, PreviewHeight))
            using (var graphics = Graphics.FromImage(bitmap))
            {
                board.flights = ItamiSources.Demo();
                board.ShowPage(false);
                board.Render(graphics, new Rectangle(0, 0, WidthUnits, PreviewHeight));
                bitmap.Save(path, ImageFormat.Png);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                CancelRequest();
                animation.Dispose();
                numberFont.Dispose();
                placeFont.Dispose();
                chinesePlaceFont.Dispose();
                remarksFont.Dispose();
                chineseRemarksFont.Dispose();
                destinationEnglishFont.Dispose();
                chineseSmallFont.Dispose();
                japaneseFont.Dispose();
                latinFont.Dispose();
                smallFont.Dispose();
                airlineImageAttributes.Dispose();
                DropSurfaces();
                foreach (var logo in logos.Values) if (logo != null) logo.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
