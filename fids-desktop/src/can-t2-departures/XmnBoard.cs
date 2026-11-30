using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PkxDepartures
{
    internal enum XmnFilter { All, T3Domestic, T3International, T4 }

    internal sealed partial class XmnBoard : Control
    {
        private const int RowsPerPage = 11;
        private const int HeaderTop = 101;
        private const int TableTop = 174;
        private const int RowHeight = 60;
        private const int TableBottom = TableTop + RowsPerPage * RowHeight;
        private static readonly int[] Columns = { 30, 285, 736, 947, 1154, 1331, 1570 };
        private static readonly string[] ChineseHeaders = { "航班号", "经停站/目的站", "计划起飞", "登机时间", "登机口", "航班状态" };
        private static readonly string[] EnglishHeaders = { "FLIGHT", "VIA / TO", "SCHEDULED", "BOARDING TIME", "GATE", "STATUS" };
        private static readonly DateTime DemoTime = new DateTime(2026, 11, 23, 21, 10, 0);
        private static readonly Color Ink = Color.FromArgb(242, 245, 255);
        private static readonly Color Secondary = Color.FromArgb(161, 210, 255);
        private static readonly Color Muted = Color.FromArgb(188, 202, 226);
        private static readonly Color Navy = Color.FromArgb(27, 37, 72);
        private readonly Font title = BoardView.DisplayFont(52);
        private readonly Font body = BoardView.DisplayFont(31);
        private readonly Font small = BoardView.DisplayFont(18);
        private readonly Font heading = BoardView.DisplayFont(23);
        private readonly Font time = new Font("Segoe UI", 33, FontStyle.Bold, GraphicsUnit.Pixel);
        private readonly Font flightTimeFont = BoardView.RobotoBlackFont(33);
        private readonly Font dateTimeFont = BoardView.RobotoBlackFont(38);
        private readonly Font portraitDateFont = BoardView.RobotoBlackFont(21);
        private readonly Font latinHeading = new Font("Segoe UI", 21, FontStyle.Bold, GraphicsUnit.Pixel);
        private readonly Font operatorFont = BoardView.RobotoBlackFont(26);
        private readonly Font portraitOperatorWithSharesFont = BoardView.RobotoBlackFont(23);
        private readonly Font codeshareFont = BoardView.RobotoBlackFont(16);
        private readonly Font portraitEnglishFont = BoardView.RobotoBlackFont(18);
        private readonly Bitmap airport;
        private readonly GraphicsPath watermark = CreateWatermark();
        private static readonly Color AirlineBadge = Color.FromArgb(224, 235, 255);
        private readonly Dictionary<string, AirlineArtwork> airlineImages = new Dictionary<string, AirlineArtwork>();
        private static readonly Dictionary<string, string> englishNames = ReadEnglishNames();
        private static readonly Dictionary<string, string> englishCodes = ReadEnglishCodes();
        private readonly XmnFeed feed = new XmnFeed();
        private XmnSnapshot snapshot, savedLiveSnapshot;
        private XmnFlight[] visibleFlights = new XmnFlight[0];
        private CancellationTokenSource request;
        private DateTime nextRefresh = DateTime.MinValue, nextPage = DateTime.MinValue;
        private bool active, failed, demo, paused, english;
        private int page, paintPage;
        private DisplayLayout layout;
        private FlapSource source;
        private int windowHours = 4;
        private bool NativeSource { get { return source == null || source.Code == "XMN"; } }
        private DateTime DisplayNow { get { return source != null ? source.LocalTime(DateTimeOffset.UtcNow).DateTime :
            demo ? DemoTime : AirportFeed.BeijingTime(); } }
        private int PanelCount { get { return layout == DisplayLayout.Across || layout == DisplayLayout.Stacked ? 2 : 1; } }
        internal XmnFilter Filter { get; private set; }

        internal XmnBoard()
        {
            DoubleBuffered = true;
            BackColor = Navy;
            AccessibleName = "厦门机场出发航班信息";
            airport = Mask("Xmn.Airport.png", new Rectangle(120, 270, 1458, 298),
                Color.FromArgb(130, 197, 255), 255, pixel => pixel.B > 114 && pixel.G > 83);
        }

        internal bool Demo { get { return demo || (source != null && !source.Live); } }
        internal bool Paused { get { return paused; } }
        internal bool English { get { return english; } }
        internal bool Portrait { get; private set; }
        internal bool CanTurn { get { return PageGroups > 1; } }
        private int PageSize { get { return Portrait ? PortraitRowsPerPage : RowsPerPage; } }
        private int PageCount { get { return Math.Max(1, (visibleFlights.Length + PageSize - 1) / PageSize); } }
        private int PageGroups { get { return (PageCount + PanelCount - 1) / PanelCount; } }

        internal void ConfigureLayout(DisplayLayout selected, bool portrait)
        {
            if (layout != selected)
            {
                layout = selected;
                page = 0;
                Invalidate();
            }
            SelectLayout(portrait);
        }

        internal void SelectSource(FlapSource selected)
        {
            if (source == selected) return;
            bool wasActive = active;
            Activate(false);
            source = selected;
            demo = false;
            failed = false;
            snapshot = null;
            page = 0;
            UpdateVisibleFlights();
            Activate(wasActive);
            Invalidate();
        }

        internal void SelectWindow(int hours)
        {
            if (windowHours == hours) return;
            windowHours = hours;
            bool wasActive = active;
            Activate(false);
            page = 0;
            Activate(wasActive);
            Invalidate();
        }

        private async Task<XmnSnapshot> ReadSelectedAsync(FlapSource selected, CancellationToken token)
        {
            var rows = await selected.Read(windowHours, token);
            bool tomorrow;
            var visible = ItamiSources.SelectWindow(selected, rows, windowHours, out tomorrow, true);
            var result = new XmnSnapshot { Published = rows.Select(row => row.Published).Min() ??
                selected.LocalTime(DateTimeOffset.UtcNow).DateTime };
            foreach (var row in visible)
            {
                var local = selected.LocalTime(row.Time);
                result.Flights.Add(row.XmnFlight ?? new XmnFlight
                {
                    Number = row.Number, Destination = row.Destination,
                    DisplayEnglish = string.IsNullOrEmpty(row.English) ? row.Destination : row.English,
                    Gate = row.Gate, Terminal = row.Terminal, International = row.International,
                    SharedNumbers = ItamiSources.Codeshares(row),
                    Status = row.Revised == "欠航" ? "取消" : row.Remarks,
                    StatusEnglish = row.Revised == "欠航" ? "Cancelled" : row.RemarksEnglish,
                    Planned = local.TimeOfDay, PlannedAt = local.DateTime
                });
            }
            return result;
        }

        internal void SelectLayout(bool portrait)
        {
            if (Portrait == portrait) return;
            int firstVisible = page * PanelCount * PageSize;
            Portrait = portrait;
            page = Math.Min(firstVisible / (PanelCount * PageSize), PageGroups - 1);
            nextPage = DateTime.UtcNow.AddSeconds(12);
            Invalidate();
        }

        internal void Activate(bool value)
        {
            active = value;
            if (!active && request != null)
            {
                var previous = request;
                request = null;
                previous.Cancel();
            }
            if (active) nextRefresh = DateTime.MinValue;
            Invalidate();
        }

        internal async Task TickAsync()
        {
            if (!active) return;
            DateTime now = DateTime.UtcNow;
            UpdateVisibleFlights();
            if (!paused && visibleFlights.Length > 0 && now >= nextPage)
            {
                if (english) Turn(1);
                ToggleLanguage();
            }
            Invalidate();
            if (!demo && request == null && now >= nextRefresh)
                await RefreshAsync();
        }

        internal async Task RefreshAsync()
        {
            if (!active || demo || request != null) return;
            var current = new CancellationTokenSource();
            request = current;
            try
            {
                DateTime now = AirportFeed.BeijingTime();
                var selected = source;
                XmnSnapshot updated = selected == null ? await feed.ReadAsync(now, current.Token) :
                    await ReadSelectedAsync(selected, current.Token);
                if (request != current) return;
                snapshot = updated;
                UpdateVisibleFlights();
                failed = false;
                nextRefresh = selected == null ? DateTime.UtcNow.AddMinutes(5) :
                    selected.Live ? DateTime.UtcNow.Add(selected.RefreshInterval) : DateTime.MaxValue;
                if (nextPage == DateTime.MinValue) nextPage = DateTime.UtcNow.AddSeconds(12);
            }
            catch (Exception error)
            {
                if (!(error is HttpRequestException || error is OperationCanceledException || error is IOException ||
                    error is FormatException || error is OverflowException || error is ArgumentException))
                    throw;
                if (request == current)
                {
                    failed = true;
                    nextRefresh = DateTime.UtcNow.AddMinutes(1);
                }
            }
            finally
            {
                if (request == current)
                {
                    request = null;
                    Invalidate();
                }
                current.Dispose();
            }
        }

        internal void SelectFilter(XmnFilter filter)
        {
            Filter = filter;
            page = 0;
            nextPage = DateTime.UtcNow.AddSeconds(12);
            UpdateVisibleFlights();
            Invalidate();
        }

        private void UpdateVisibleFlights()
        {
            DateTime now = source != null && !source.Live && snapshot != null && snapshot.Flights.Count > 0
                ? snapshot.Flights.Min(f => f.PlannedAt ?? snapshot.Published) : DisplayNow;
            visibleFlights = snapshot == null ? new XmnFlight[0] : snapshot.Flights
                .Where(flight => !NativeSource || (source != null && !source.Live && Filter == XmnFilter.All) || IsVisible(flight, now, Filter))
                .OrderBy(flight => flight.ActualDepartureAt ?? flight.PlannedAt ?? DateTime.MaxValue)
                .ToArray();
            page = Math.Min(page, PageGroups - 1);
        }

        internal static bool IsVisible(XmnFlight flight, DateTime now, XmnFilter filter)
        {
            DateTime lastDeparture = now.Date.AddDays(1).AddHours(4);
            if (flight.PlannedAt > lastDeparture || flight.ActualDepartureAt > lastDeparture) return false;
            if (flight.ActualDepartureAt < now.AddMinutes(-15)) return false;
            if (!flight.ActualDepartureAt.HasValue)
            {
                switch ((flight.Status ?? "").Trim())
                {
                    case "": case "计划":
                    case "未值机": case "待值机": case "尚未值机":
                    case "未开始值机": case "尚未开始值机": case "值机未开始":
                        return false;
                }
            }
            switch (filter)
            {
                case XmnFilter.T3Domestic: return flight.Terminal == "T3" && flight.International == false;
                case XmnFilter.T3International: return flight.Terminal == "T3" && flight.International == true;
                case XmnFilter.T4: return flight.Terminal == "T4";
                default: return true;
            }
        }

        internal void ToggleDemo()
        {
            Activate(false);
            if (!demo) savedLiveSnapshot = snapshot;
            demo = !demo;
            snapshot = demo ? Example() : savedLiveSnapshot;
            page = 0;
            english = false;
            failed = false;
            nextPage = DateTime.UtcNow.AddSeconds(12);
            UpdateVisibleFlights();
            Activate(true);
        }

        internal void TogglePause()
        {
            paused = !paused;
            nextPage = DateTime.UtcNow.AddSeconds(12);
            Invalidate();
        }

        internal void ToggleLanguage()
        {
            english = !english;
            nextPage = DateTime.UtcNow.AddSeconds(12);
            Invalidate();
        }

        internal void Turn(int direction)
        {
            page = (page + direction + PageGroups) % PageGroups;
            nextPage = DateTime.UtcNow.AddSeconds(12);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Navy);
            Size canvas = CanvasSize;
            int columns = layout == DisplayLayout.Across ? 2 : 1;
            int rows = layout == DisplayLayout.Stacked ? 2 : 1;
            float scale = Math.Min((float)ClientSize.Width / (canvas.Width * columns),
                (float)ClientSize.Height / (canvas.Height * rows));
            if (scale <= 0f) return;
            for (int panel = 0; panel < PanelCount; panel++)
            {
                var state = e.Graphics.Save();
                e.Graphics.TranslateTransform((ClientSize.Width - canvas.Width * columns * scale) / 2 + panel % columns * canvas.Width * scale,
                    (ClientSize.Height - canvas.Height * rows * scale) / 2 + panel / columns * canvas.Height * scale);
                e.Graphics.ScaleTransform(scale, scale);
                paintPage = page * PanelCount + panel;
                Draw(e.Graphics);
                e.Graphics.Restore(state);
            }
        }

        private Size CanvasSize { get { return Portrait ? new Size(540, 960) : new Size(1600, 900); } }

        private void Draw(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            var now = DisplayNow;
            if (Portrait)
            {
                DrawPortrait(g, now);
                return;
            }
            Fill(g, Navy, 0, 0, 1600, 900);
            Fill(g, Color.FromArgb(43, 56, 102), 0, 0, 1600, 101);
            Fill(g, Color.FromArgb(65, 88, 143), 0, 99, 1600, 2);
            DrawPictogram(g, 30, 17, 66);
            WriteOutline(g, "航班信息", title, Ink, new RectangleF(111, 11, 222, 78), embolden: 1.1f);
            WriteOutline(g, "FLIGHT INFORMATION", time, Secondary, new RectangleF(334, 34, 520, 57));
            if (NativeSource) g.DrawImage(airport, new Rectangle(1218, 33, 147, 31));
            else WriteOutline(g, source.Code, heading, Ink, new RectangleF(1118, 33, 247, 31), StringAlignment.Far);
            WriteOutline(g, now.ToString("HH:mm", CultureInfo.InvariantCulture), dateTimeFont, Ink,
                new RectangleF(1373, 5, 214, 43), StringAlignment.Center);
            WriteOutline(g, now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), dateTimeFont, Secondary,
                new RectangleF(1373, 50, 214, 43), StringAlignment.Center);

            Fill(g, Color.FromArgb(50, 63, 112), 0, HeaderTop, 1600, TableTop - HeaderTop);
            for (int i = 0; i < RowsPerPage; i++)
                Fill(g, i % 2 == 0 ? Color.FromArgb(52, 66, 119) : Color.FromArgb(43, 56, 105), 0, TableTop + i * RowHeight, 1600, RowHeight);
            DrawWatermark(g, new RectangleF(0, HeaderTop, 1600, TableBottom - HeaderTop));
            for (int i = 0; i <= RowsPerPage; i++)
                Fill(g, Color.FromArgb(115, 23, 31, 68), 0, TableTop - 1 + i * RowHeight, 1600, 1);
            for (int i = 0; i < ChineseHeaders.Length; i++)
            {
                StringAlignment align = i < 2 ? StringAlignment.Near : StringAlignment.Center;
                int width = Columns[i + 1] - Columns[i];
                WriteOutline(g, ChineseHeaders[i], heading, Ink, new RectangleF(Columns[i], 109, width, 27), align);
                WriteOutline(g, EnglishHeaders[i], latinHeading, Secondary, new RectangleF(Columns[i], 138, width, 27), align);
            }

            int index = 0;
            foreach (var flight in visibleFlights.Skip(paintPage * RowsPerPage).Take(RowsPerPage))
                DrawRow(g, flight, TableTop + index++ * RowHeight);
            if (visibleFlights.Length == 0)
            {
                string message = failed ? "暂时无法读取航班 · F5 重试" :
                    snapshot == null ? "正在读取出发航班…" : "当前时段暂无可显示的航班";
                Write(g, message, body, Ink, 30, 422, 1540, 54, StringAlignment.Center);
            }

            Fill(g, Color.FromArgb(47, 61, 110), 0, TableBottom, 1600, 900 - TableBottom);
            Write(g, SourceLabel(now), heading, IsStale(now) ? Color.FromArgb(255, 211, 150) : Ink, 30, 842, 528, 47);
            if (NativeSource) Write(g, english ? "Boarding time is estimated" : "登机时间为推算值", small, Muted, 560, 842, 820, 47);
            Write(g, paintPage < PageCount ? (paintPage + 1) + " / " + PageCount : "", time, Secondary, 1387, 839, 182, 53, StringAlignment.Far);
        }

        private void DrawRow(Graphics g, XmnFlight flight, int y)
        {
            DrawAirline(g, flight.Number.Substring(0, 2), 30, y + 11, 38);
            if (flight.SharedNumbers.Length == 0)
                WriteOutline(g, flight.Number, flightTimeFont, Ink, new RectangleF(82, y, 194, RowHeight));
            else
            {
                WriteOutline(g, flight.Number, operatorFont, Ink, new RectangleF(82, y + 4, 194, 30));
                WriteOutline(g, string.Join(" / ", flight.SharedNumbers), codeshareFont, Secondary, new RectangleF(82, y + 34, 194, 22));
            }
            WriteOutline(g, FlightRoute(flight), body, Ink, new RectangleF(Columns[1] + 5, y, Columns[2] - Columns[1] - 21, RowHeight),
                embolden: english ? 1.45f : 0.85f);
            Center(g, XmnFlight.FormatTime(flight.Planned), flightTimeFont, Ink, 2, y);
            Center(g, XmnFlight.FormatTime(flight.Boarding), flightTimeFont, Ink, 3, y);
            if (!string.IsNullOrEmpty(flight.Gate))
            {
                FillTile(g, Color.FromArgb(224, 234, 250), Columns[4] + 28, y, Columns[5] - Columns[4] - 56);
                Center(g, flight.Gate, time, Navy, 4, y);
            }

            var status = flight.Status ?? "";
            Color statusFill = StatusFill(status);
            if (!statusFill.IsEmpty)
                FillTile(g, statusFill, Columns[5] + 5, y, Columns[6] - Columns[5] - 10);
            Color statusInk = statusFill.IsEmpty && status.Contains("取消") ? Color.FromArgb(255, 210, 138) : Ink;
            WriteOutline(g, english ? flight.StatusEnglish ?? EnglishStatus(status) : status, body, statusInk,
                new RectangleF(Columns[5] + 12, y, Columns[6] - Columns[5] - 24, RowHeight), StringAlignment.Center,
                english ? 1.45f : 0.85f);
        }

        private string FlightRoute(XmnFlight flight)
        {
            if (english && flight.DisplayEnglish != null) return flight.DisplayEnglish;
            string destination = Place(flight.Destination, flight.DestinationCode);
            return string.IsNullOrEmpty(flight.Via) ? destination : Place(flight.Via, flight.ViaCode) + " / " + destination;
        }

        private bool IsStale(DateTime now)
        {
            return !demo && (source == null || source.Live) && snapshot != null && (failed || now - snapshot.Published > TimeSpan.FromMinutes(20));
        }

        private string SourceLabel(DateTime now)
        {
            string label = source != null ? source.Label : demo ? "厦门高崎 · 样例数据" : snapshot == null ? "厦门高崎 · 官网出发" : "厦门高崎 · 官网 " +
                snapshot.Published.ToString("MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            string[] labels = { "", "T3 国内", "T3 国际／港澳台", "T4" };
            if (source != null && NativeSource && source.Live && snapshot != null)
                label += " · " + snapshot.Published.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
            if (NativeSource && Filter != XmnFilter.All) label += " · " + labels[(int)Filter];
            return IsStale(now) ? label + " · 上次数据" : label;
        }

        private void DrawAirline(Graphics g, string airline, int x, int y, int diameter)
        {
            var icon = AirlineImage(airline);
            if (icon == null || !HasFullBadge(airline))
            {
                // Keep the pale backing inside HO's gold rim.
                float inset = icon != null && airline == "HO" ? diameter * 0.035f : 0f;
                float backingDiameter = diameter - 2 * inset;
                using (var disk = new SolidBrush(icon == null ? AirlineBadge : BadgeColor(airline)))
                    g.FillEllipse(disk, x + inset, y + inset, backingDiameter, backingDiameter);
            }
            if (icon == null)
            {
                WriteOutline(g, airline, small, Navy, new RectangleF(x, y, diameter, diameter), StringAlignment.Center, minWidthScale: 0.72f);
                return;
            }
            g.DrawImage(icon.Image, icon.Placement(x, y, diameter, BadgeFill(airline)));
        }

        private static bool HasFullBadge(string airline)
        {
            switch (airline)
            {
                case "SC": case "GS": case "3U": case "NS":
                case "NX": case "RY": case "IT": case "SQ": case "MH":
                    return true;
                default:
                    return false;
            }
        }

        private static Color BadgeColor(string airline)
        {
            switch (airline)
            {
                case "CZ": return Color.FromArgb(0, 29, 85);
                case "CI": return Color.FromArgb(14, 26, 95);
                case "KN": return Color.FromArgb(14, 33, 109);
                case "LH": return Color.FromArgb(2, 31, 71);
                default: return AirlineBadge;
            }
        }

        private static float BadgeFill(string airline)
        {
            switch (airline)
            {
                case "SC": case "GS": case "HO": case "3U": case "NS":
                case "NX": case "RY": case "IT": case "SQ": case "MH": return 1f;
                case "EU": return 0.98f;
                case "FU": case "S7": return 0.99f;
                case "9H": return 0.94f;
                case "KE": case "OQ": return 0.92f;
                case "LH": return 0.89f;
                case "UO": return 0.86f;
                case "MF": case "MU": return 0.84f;
                case "AQ": return 0.83f;
                case "8L": return 0.82f;
                case "8G": case "B7": case "BR": case "CZ":
                case "FM": case "HB": case "PR": case "QF": return 0.80f;
                case "KN": return 0.78f;
                case "CX": return 0.75f;
                default: return 0f;
            }
        }

        private static Color StatusFill(string status)
        {
            if (status.Contains("催促登机"))
                return Color.FromArgb(185, 39, 55);
            if (status.Contains("延误"))
                return Color.FromArgb(182, 77, 9);
            if (status.Contains("登机") && !status.Contains("结束") && !status.Contains("截止"))
                return Color.FromArgb(1, 129, 160);
            return Color.Empty;
        }

        private void Center(Graphics g, string value, Font font, Color color, int col, int y)
        {
            WriteOutline(g, value, font, color, new RectangleF(Columns[col], y, Columns[col + 1] - Columns[col], RowHeight),
                StringAlignment.Center);
        }

        private static void FillTile(Graphics g, Color color, int x, int y, int width)
        {
            using (var tile = BoardView.Rounded(new RectangleF(x, y, width, RowHeight), 14f))
            using (var brush = new SolidBrush(color))
                g.FillPath(brush, tile);
        }

        private static void Fill(Graphics g, Color color, int x, int y, int width, int height)
        {
            using (var brush = new SolidBrush(color)) g.FillRectangle(brush, x, y, width, height);
        }

        private static void Write(Graphics g, string value, Font font, Color color, int x, int y, int width, int height,
            StringAlignment align = StringAlignment.Near)
        {
            using (var brush = new SolidBrush(color))
            using (var format = new StringFormat { Alignment = align, LineAlignment = StringAlignment.Center,
                Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                g.DrawString(value, font, brush, new RectangleF(x, y, width, height), format);
        }

        private static void WriteOutline(Graphics g, string value, Font font, Color color, RectangleF cell,
            StringAlignment alignment = StringAlignment.Near, float embolden = 0, float minWidthScale = 1)
        {
            if (string.IsNullOrEmpty(value)) return;
            using (var path = new GraphicsPath(FillMode.Winding))
            using (var brush = new SolidBrush(color))
            {
                path.AddString(value, font.FontFamily, (int)font.Style, font.Size, PointF.Empty, StringFormat.GenericTypographic);
                RectangleF ink = path.GetBounds();
                if ((ink.Width + embolden) * minWidthScale > cell.Width)
                {
                    int[] starts = StringInfo.ParseCombiningCharacters(value);
                    for (int i = starts.Length - 1; i >= 0 && (ink.Width + embolden) * minWidthScale > cell.Width; i--)
                    {
                        path.Reset();
                        path.FillMode = FillMode.Winding;
                        path.AddString(value.Substring(0, starts[i]).TrimEnd() + "…", font.FontFamily,
                            (int)font.Style, font.Size, PointF.Empty, StringFormat.GenericTypographic);
                        ink = path.GetBounds();
                    }
                }
                float scale = ink.Width == 0 ? 1 : Math.Min(1, cell.Width / (ink.Width + embolden));
                float scaledWidth = ink.Width * scale;
                float x = cell.Left + embolden * scale / 2f;
                if (alignment == StringAlignment.Center) x = cell.Left + (cell.Width - scaledWidth) / 2f;
                if (alignment == StringAlignment.Far) x = cell.Right - scaledWidth - embolden * scale / 2f;
                float y = cell.Top + (cell.Height - ink.Height) / 2f;
                GraphicsState state = g.Save();
                g.TranslateTransform(x - ink.Left * scale, y - ink.Top);
                g.ScaleTransform(scale, 1);
                g.FillPath(brush, path);
                if (embolden > 0)
                    using (var stroke = new Pen(color, embolden) { LineJoin = LineJoin.Round })
                        g.DrawPath(stroke, path);
                g.Restore(state);
            }
        }

        private static void DrawPictogram(Graphics g, int x, int y, int size)
        {
            GraphicsState state = g.Save();
            g.TranslateTransform(x + size, y);
            g.ScaleTransform(-size / 66f, size / 66f);
            g.TranslateTransform(-30, -17);
            Fill(g, Color.FromArgb(224, 237, 255), 30, 17, 66, 66);
            Color symbol = Color.FromArgb(42, 65, 116);
            using (var brush = new SolidBrush(symbol))
            {
                g.FillPolygon(brush, new[] {
                    new PointF(35, 38), new PointF(37, 36), new PointF(40, 36),
                    new PointF(51, 40), new PointF(69, 36), new PointF(74, 38),
                    new PointF(62, 45), new PointF(69, 49), new PointF(81, 46),
                    new PointF(85, 48.5f), new PointF(74, 55), new PointF(69, 55),
                    new PointF(59, 52), new PointF(45, 46), new PointF(37, 42)
                });
                g.FillRectangle(brush, 48, 70, 42, 3.5f);
            }
            g.Restore(state);
        }

        private static GraphicsPath CreateWatermark()
        {
            // Use the coordinates of the supplied 650 × 650 IPORT Group artwork.
            var path = new GraphicsPath();
            var circle = new RectangleF(39.5f, 54.5f, 540.5f, 541.5f);
            path.AddArc(circle, 182.45f, 131.3f);
            path.AddBezier(497, 130, 498, 132, 497, 133.5f, 495, 133.5f);
            path.AddLine(495, 133.5f, 253, 133.5f);
            path.AddBezier(253, 133.5f, 236, 133.5f, 219, 144, 211, 158);
            path.AddLine(211, 158, 142, 287);
            path.AddBezier(142, 287, 133, 304, 117, 314, 97, 314);
            path.AddLine(97, 314, 40, 314);
            path.CloseFigure();

            path.StartFigure();
            path.AddLine(39.5f, 334, 108, 334);
            path.AddBezier(108, 334, 131, 334, 147, 321, 159, 301);
            path.AddLine(159, 301, 230, 170);
            path.AddBezier(230, 170, 234, 162, 240, 157.5f, 249, 157.5f);
            path.AddLines(new[] { new PointF(249, 157.5f), new PointF(309, 157.5f), new PointF(220, 327) });
            path.AddBezier(220, 327, 211, 343, 192, 354, 169, 354);
            path.AddLine(169, 354, 41, 354);
            path.CloseFigure();

            path.StartFigure();
            path.AddLine(43.5f, 375, 181, 375);
            path.AddBezier(181, 375, 209, 375, 230, 365, 243, 343);
            path.AddLine(243, 343, 331, 173);
            path.AddBezier(331, 173, 337, 163, 346, 157.5f, 357, 157.5f);
            path.AddLines(new[] { new PointF(357, 157.5f), new PointF(446, 157.5f), new PointF(331, 373) });
            path.AddBezier(331, 373, 321, 392, 300, 403, 274, 403);
            path.AddLine(274, 403, 50, 403);
            path.CloseFigure();

            path.StartFigure();
            path.AddLine(59, 429.5f, 286, 429.5f);
            path.AddBezier(286, 429.5f, 316, 429.5f, 342, 419, 354, 397);
            path.AddLine(354, 397, 472, 174);
            path.AddBezier(472, 174, 478, 164, 488, 157.5f, 505, 157.5f);
            path.AddLines(new[] { new PointF(505, 157.5f), new PointF(616, 157.5f), new PointF(482, 420) });
            path.AddBezier(482, 420, 467, 449, 435, 465.5f, 395, 465.5f);
            path.AddLine(395, 465.5f, 77.5f, 465.5f);
            path.CloseFigure();

            path.StartFigure();
            path.AddArc(circle, -4.1f, 147.6f);
            path.AddLine(92.5f, 486.5f, 417, 486.5f);
            path.AddBezier(417, 486.5f, 453, 486.5f, 487, 472, 503, 443);
            path.AddLine(503, 443, 574, 309);
            path.AddBezier(574, 309, 576, 302, 579, 304, 580, 306);
            path.CloseFigure();
            return path;
        }

        private void DrawWatermark(Graphics g, RectangleF table)
        {
            RectangleF bounds = watermark.GetBounds();
            float scale = Math.Min(table.Width / bounds.Width, (table.Height - 6) / bounds.Height);
            float x = table.Left + (table.Width - bounds.Width * scale) / 2f;
            float y = table.Top + (table.Height - bounds.Height * scale) / 2f;
            GraphicsState state = g.Save();
            g.TranslateTransform(x, y);
            g.ScaleTransform(scale, scale);
            g.TranslateTransform(-bounds.Left, -bounds.Top);
            using (var brush = new SolidBrush(Color.FromArgb(34, 150, 177, 243)))
                g.FillPath(brush, watermark);
            g.Restore(state);
        }

        private string Place(string value, string code)
        {
            return english ? EnglishPlace(value, code) : value;
        }

        internal static string EnglishPlace(string value, string code)
        {
            if (string.IsNullOrEmpty(value)) return "";
            string name;
            if (englishNames.TryGetValue(value, out name)) return name;
            return code != null && englishCodes.TryGetValue(code, out name) ? name : value;
        }

        private static Dictionary<string, string> ReadEnglishCodes()
        {
            var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var assembly = typeof(XmnBoard).Assembly;
            foreach (var resource in new[] { "Pkx.Airports", "Can.Destinations" })
            {
                int column = resource == "Pkx.Airports" ? 1 : 2;
                using (var reader = new StreamReader(assembly.GetManifestResourceStream(resource)))
                {
                    string line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        var fields = line.Split('\t');
                        if (fields.Length > column && fields[column].Length > 0)
                            names[fields[0]] = fields[column];
                    }
                }
            }
            names["PKX"] = "Beijing Daxing";
            names["PEK"] = "Beijing Capital";
            names["CDG"] = "Paris Charles de Gaulle";
            return names;
        }

        private static Dictionary<string, string> ReadEnglishNames()
        {
            var names = new Dictionary<string, string>();
            using (var stream = typeof(XmnBoard).Assembly.GetManifestResourceStream("Can.Destinations"))
            using (var reader = new StreamReader(stream))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    var cells = line.Split('\t');
                    if (cells.Length >= 3) names[cells[1]] = cells[2];
                }
            }
            names["悉尼"] = "Sydney";
            names["墨尔本"] = "Melbourne";
            names["曼谷"] = "Bangkok";
            names["温哥华"] = "Vancouver";
            names["吉隆坡"] = "Kuala Lumpur";
            names["巴黎戴高乐"] = "Paris Charles de Gaulle";
            names["北京大兴"] = "Beijing Daxing";
            names["北京首都"] = "Beijing Capital";
            names["胡志明市"] = "Ho Chi Minh City";
            names["纽约肯尼迪"] = "New York JFK";
            names["帝力"] = "Dili";
            return names;
        }

        internal static string EnglishStatus(string status)
        {
            switch (status)
            {
                case "登机": case "正在登机": return "Boarding";
                case "候机": return "Wait at Gate";
                case "正在值机": return "Check-in";
                case "催促登机": return "Final Call";
                case "登机结束": case "登机截止": return "Gate Closed";
                case "值机截止": case "停止值机": case "值机关闭": return "Check-in Closed";
                case "延误": return "Delayed";
                case "取消": return "Cancelled";
                case "起飞": return "Departed";
                case "计划": return "Scheduled";
                case "返航": return "Returned";
                case "备降": return "Diverted";
                default: return status;
            }
        }

        private AirlineArtwork AirlineImage(string code)
        {
            AirlineArtwork artwork;
            if (airlineImages.TryGetValue(code, out artwork)) return artwork;
            if (code == "8G")
            {
                artwork = new AirlineArtwork(AeroDiliSymbol());
                airlineImages.Add(code, artwork);
                return artwork;
            }
            var assembly = typeof(XmnBoard).Assembly;
            using (var stream = assembly.GetManifestResourceStream("Xmn.Airline." + code + ".png") ??
                assembly.GetManifestResourceStream("Can.Symbol." + code + ".png") ??
                assembly.GetManifestResourceStream("Pkx.Logo." + code + ".png"))
            {
                if (stream != null)
                {
                    // The asymmetrical 9H mark is balanced by its internal design.
                    Color? markBackground = code == "9H" ? AirlineBadge : (Color?)null;
                    using (var source = new Bitmap(stream))
                        artwork = new AirlineArtwork(AirlineArtwork.WithoutWhiteMatte(source), markBackground, code == "9H");
                }
            }
            airlineImages.Add(code, artwork);
            return artwork;
        }

        private static Bitmap AeroDiliSymbol()
        {
            using (var stream = typeof(XmnBoard).Assembly.GetManifestResourceStream("Xmn.AeroDili.png"))
            using (var source = new Bitmap(stream))
            using (var tail = new GraphicsPath())
            using (var texture = new TextureBrush(source, WrapMode.Clamp))
            {
                // Clip the supplied tail art to its outline so the white star remains opaque.
                tail.AddLine(48, 349, 336, 349);
                tail.AddLine(336, 349, 400, 77.5f);
                tail.AddLine(400, 77.5f, 331, 77.5f);
                tail.AddBezier(331, 77.5f, 319, 77.5f, 311, 79, 304, 87);
                tail.AddLine(304, 87, 117, 311);
                tail.AddBezier(117, 311, 99, 331, 78, 341, 48, 349);
                tail.CloseFigure();
                var badge = new Bitmap(353, 273);
                using (var g = Graphics.FromImage(badge))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TranslateTransform(-48, -77);
                    g.FillPath(texture, tail);
                }
                return badge;
            }
        }

        private static Bitmap Mask(string resource, Rectangle crop, Color tint, int opacity, Func<Color, bool> include)
        {
            using (var stream = typeof(XmnBoard).Assembly.GetManifestResourceStream(resource))
            using (var source = new Bitmap(stream))
            {
                var result = new Bitmap(crop.Width, crop.Height);
                for (int y = 0; y < crop.Height; y++)
                    for (int x = 0; x < crop.Width; x++)
                    {
                        Color pixel = source.GetPixel(crop.X + x, crop.Y + y);
                        if (include(pixel))
                            result.SetPixel(x, y, Color.FromArgb(opacity * pixel.A / 255, tint));
                    }
                return result;
            }
        }

        internal static void SavePreview(string path, bool inEnglish, bool portrait)
        {
            using (var board = new XmnBoard())
            {
                board.ToggleDemo();
                board.SelectLayout(portrait);
                if (inEnglish) board.ToggleLanguage();
                Size canvas = board.CanvasSize;
                int scale = portrait ? 2 : 1;
                using (var bitmap = new Bitmap(canvas.Width * scale, canvas.Height * scale))
                using (var graphics = Graphics.FromImage(bitmap))
                {
                    graphics.ScaleTransform(scale, scale);
                    board.Draw(graphics);
                    bitmap.Save(path, System.Drawing.Imaging.ImageFormat.Png);
                }
            }
        }

        internal static XmnSnapshot Example()
        {
            var result = new XmnSnapshot { Published = DemoTime };
            string[] rows = {
                "MF801||悉尼|22:00|I|09|正在登机|QF5086 / NS5801",
                "MF803||墨尔本|22:15|I|15|候机",
                "MF805||温哥华|22:40|I|17|候机",
                "OD679||吉隆坡|23:30|I|16|",
                "MF825||巴黎戴高乐|00:10|I|11|候机",
                "MF8039|温州|沈阳|00:15|D||延误|NS8039",
                "8G882||帝力|00:15|I|12|正在值机",
                "CZ8696||武汉|00:20|D|8L|催促登机",
                "CA1872||北京大兴|00:25|D|05|正在值机",
                "SC2153||雅加达|00:30|I|19|正在值机",
                "MU5640||上海虹桥|01:05|D||"
            };
            foreach (string row in rows)
            {
                string[] cells = row.Split('|');
                result.Flights.Add(new XmnFlight { Number = cells[0], Via = cells[1], Destination = cells[2],
                    Planned = XmnFeed.Clock(cells[3]), International = cells[4] == "I", Gate = cells[5], Status = cells[6],
                    Terminal = cells[0].StartsWith("CA") || cells[0].StartsWith("MU") ? "T4" : "T3",
                    SharedNumbers = cells.Length == 8 ? cells[7].Split(new[] { " / " }, StringSplitOptions.None) : new string[0] });
            }
            XmnFeed.AssignDepartureDates(result);
            return result;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                Activate(false);
                feed.Dispose();
                airport.Dispose();
                watermark.Dispose();
                title.Dispose();
                body.Dispose();
                small.Dispose();
                heading.Dispose();
                time.Dispose();
                flightTimeFont.Dispose();
                dateTimeFont.Dispose();
                portraitDateFont.Dispose();
                latinHeading.Dispose();
                operatorFont.Dispose();
                portraitOperatorWithSharesFont.Dispose();
                codeshareFont.Dispose();
                portraitEnglishFont.Dispose();
                foreach (var image in airlineImages.Values)
                    if (image != null) image.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
