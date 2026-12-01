using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.Linq;

namespace PkxDepartures
{
    internal sealed class HanedaBoard : ItamiBoard
    {
        private const int HndWidth = 1280, HndBodyTop = 110, HndRowHeight = 34, HndFooterHeight = 31, HndGap = 4;
        private readonly Dictionary<string, Bitmap> hanedaLogos = new Dictionary<string, Bitmap>();
        private bool hanedaJapanese;
        private const int HanedaSlots = 2;
        private List<FlapDeparture> hanedaSourceRows;
        private int hanedaPackedRows;
        private readonly List<HanedaLine> hanedaLines = new List<HanedaLine>();
        private const int DefaultLanguageSeconds = 12;
        private int languageSeconds = DefaultLanguageSeconds;
        private DateTimeOffset nextLanguage = DateTimeOffset.UtcNow.AddSeconds(DefaultLanguageSeconds);
        private int lastClockMinute = -1;

        private sealed class HanedaLine
        {
            internal FlapDeparture Flight;
            internal string[] Numbers;
            internal int Offset, Band;
            internal bool ShowDetails;
        }

        private int HanedaPanelCount
        {
            get { PrepareHanedaPanels(); return Math.Max(1, (hanedaLines.Count + rowsPerPanel - 1) / rowsPerPanel); }
        }

        private void PrepareHanedaPanels()
        {
            if (ReferenceEquals(hanedaSourceRows, flights) && hanedaPackedRows == rowsPerPanel) return;
            hanedaLines.Clear();
            int band = 0;
            foreach (var flight in flights)
            {
                var numbers = new[] { flight.Number }.Concat((ItamiSources.Codeshares(flight) ?? new string[0])
                    .Where(number => !string.IsNullOrWhiteSpace(number) && number != flight.Number).Distinct()).ToArray();
                int needed = (numbers.Length + HanedaSlots - 1) / HanedaSlots;
                int used = hanedaLines.Count % rowsPerPanel;
                // Keep normal-sized flight groups together across physical screen boundaries.
                if (used != 0 && needed <= rowsPerPanel && needed > rowsPerPanel - used)
                    for (int i = used; i < rowsPerPanel; i++) hanedaLines.Add(null);
                for (int offset = 0; offset < numbers.Length; offset += HanedaSlots)
                    hanedaLines.Add(new HanedaLine { Flight = flight, Numbers = numbers, Offset = offset,
                        Band = band, ShowDetails = offset == 0 || hanedaLines.Count % rowsPerPanel == 0 });
                band++;
            }
            hanedaSourceRows = flights;
            hanedaPackedRows = rowsPerPanel;
        }

        private Size HanedaCell(Size size)
        {
            return new Size((size.Width - (ColumnsOnScreen - 1) * HndGap) / ColumnsOnScreen,
                (size.Height - (PanelsDown - 1) * HndGap) / PanelsDown);
        }

        private static float HanedaScale(Size cell)
        {
            // Once the width is fitted, use the remaining height for rows. A short cell must still fit one row.
            return Math.Min(cell.Width / (float)HndWidth, cell.Height / (float)(HndBodyTop + HndRowHeight + HndFooterHeight));
        }

        private void ReflowHaneda(Size cell, float zoom, int firstLine)
        {
            if (zoom <= 0) return;
            int availableRows = Math.Max(1, (int)Math.Floor((cell.Height / zoom - HndBodyTop - HndFooterHeight + .001f) / HndRowHeight));
            if (availableRows != rowsPerPanel)
            {
                PrepareHanedaPanels();
                var anchor = firstLine < hanedaLines.Count ? hanedaLines[firstLine] : null;
                rowsPerPanel = availableRows;
                PrepareHanedaPanels();
                if (anchor != null)
                {
                    int index = hanedaLines.FindIndex(line => line != null &&
                        ReferenceEquals(line.Flight, anchor.Flight) && line.Offset == anchor.Offset);
                    if (index >= 0) firstLine = index;
                }
            }
            page = Math.Min(firstLine / PageSize, PageCount - 1);
        }
        protected override int DefaultPageSeconds { get { return 15; } }

        internal override void ConfigurePlayback(int page, int language)
        {
            base.ConfigurePlayback(page, language);
            languageSeconds = language == 0 ? DefaultLanguageSeconds : language;
            nextLanguage = DateTimeOffset.UtcNow.AddSeconds(languageSeconds);
        }

        protected override int PageCount { get { return (HanedaPanelCount + PanelCount - 1) / PanelCount; } }

        protected override void Reflow(Size size, int firstFlight)
        {
            // WinForms can raise size events before the derived control is initialized.
            if (hanedaLines == null) return;
            Size cell = HanedaCell(size);
            ReflowHaneda(cell, HanedaScale(cell), firstFlight);
            Invalidate();
        }

        protected override void ShowPage(bool animate)
        {
            PrepareHanedaPanels();
            Invalidate();
        }

        protected override void ResetRenderer()
        {
            hanedaSourceRows = null;
            hanedaJapanese = false;
            nextLanguage = DateTimeOffset.UtcNow.AddSeconds(languageSeconds);
        }

        protected override void Render(Graphics g, Rectangle bounds)
        {
            RenderHaneda(g, bounds);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                foreach (var logo in hanedaLogos.Values)
                    if (logo != null) logo.Dispose();
            base.Dispose(disposing);
        }

        internal void ToggleHanedaLanguage()
        {
            hanedaJapanese = !hanedaJapanese;
            nextLanguage = DateTimeOffset.UtcNow.AddSeconds(languageSeconds);
            Invalidate();
        }

        protected override void TickClock(DateTimeOffset now)
        {
            if (!Paused && now >= nextLanguage) ToggleHanedaLanguage();
            if (lastClockMinute != now.Minute)
            {
                lastClockMinute = now.Minute;
                Invalidate();
            }
        }

        private static readonly Color HndInk = Color.FromArgb(245, 246, 251);
        private static readonly Color HndGreen = Color.FromArgb(131, 215, 79);
        private static readonly Color HndYellow = Color.FromArgb(255, 219, 82);

        private void RenderHaneda(Graphics g, Rectangle bounds)
        {
            var cell = HanedaCell(bounds.Size);
            float zoom = HanedaScale(cell);
            if (zoom <= 0) return;
            g.Clear(Color.FromArgb(17, 21, 29));
            ReflowHaneda(cell, zoom, page * PageSize);
            int footerY = (int)Math.Floor(cell.Height / zoom + .001f) - HndFooterHeight;
            DateTimeOffset now = Source == null ? DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(9)) :
                Source.LocalTime(DateTimeOffset.UtcNow);
            for (int i = 0; i < PanelCount; i++)
            {
                var state = g.Save();
                g.TranslateTransform(bounds.Left + i % ColumnsOnScreen * (cell.Width + HndGap) + (cell.Width - HndWidth * zoom) / 2,
                    bounds.Top + i / ColumnsOnScreen * (cell.Height + HndGap));
                g.ScaleTransform(zoom, zoom);
                DrawHanedaPanel(g, i, now, footerY);
                g.Restore(state);
            }
        }

        private void DrawHanedaPanel(Graphics g, int panel, DateTimeOffset now, int footerY)
        {
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var title = new Font("Segoe UI Semibold", 39, GraphicsUnit.Pixel))
            using (var label = new Font("Segoe UI Semibold", 14, GraphicsUnit.Pixel))
            using (var body = new Font("Segoe UI Semibold", 26, GraphicsUnit.Pixel))
            using (var destination = new Font("Segoe UI Semibold", 24, GraphicsUnit.Pixel))
            using (var remarks = new Font("Segoe UI", 24, GraphicsUnit.Pixel))
            using (var remarksLabel = new Font("Segoe UI", 14, GraphicsUnit.Pixel))
            using (var titleBar = new LinearGradientBrush(new Rectangle(0, 0, HndWidth, 107),
                Color.FromArgb(31, 35, 44), Color.FromArgb(18, 23, 31), 90f))
            {
                g.FillRectangle(titleBar, 0, 0, HndWidth, 107);
                DrawDepartureIcon(g);
                HndText(g, hanedaJapanese ? "出 発   출발편" : "Departures  出 发", title, 69, 6, 760, 56, HndInk);
                HndText(g, now.ToString("H:mm", CultureInfo.InvariantCulture), title, 1090, 6, 170, 56, HndInk, StringAlignment.Far);
                string[] top = hanedaJapanese ? JapaneseHead : EnglishHead;
                string[] lower = hanedaJapanese ? KoreanHead : ChineseHead;
                for (int i = 0; i < HndColumns.Length; i++)
                {
                    int x = HndColumns[i], width = (i + 1 < HndColumns.Length ? HndColumns[i + 1] : HndWidth) - x;
                    var heading = i == HndColumns.Length - 1 ? remarksLabel : label;
                    HndText(g, top[i], heading, x, 69, width, 17, HndInk);
                    HndText(g, lower[i], heading, x, 85, width, 15, HndInk);
                }
                FillHnd(g, HndGreen, 0, 103, HndWidth, 6);
                int first = (page * PanelCount + panel) * rowsPerPanel;
                PrepareHanedaPanels();
                for (int i = 0; i < rowsPerPanel; i++)
                {
                    int y = HndBodyTop + i * HndRowHeight;
                    var area = new Rectangle(0, y, HndWidth, HndRowHeight);
                    var line = first + i < hanedaLines.Count ? hanedaLines[first + i] : null;
                    bool even = (line == null ? i : line.Band) % 2 == 0;
                    using (var band = new LinearGradientBrush(area, even ? Color.FromArgb(48, 54, 66) : Color.FromArgb(68, 76, 92),
                        even ? Color.FromArgb(34, 39, 49) : Color.FromArgb(48, 56, 69), 90f))
                        g.FillRectangle(band, area);
                    if (line != null) DrawHanedaFlight(g, line, y, body, destination, remarks);
                }
                string notice = Error;
                if (string.IsNullOrEmpty(notice) && flights.Count == 0)
                    notice = Updated.HasValue ? "暂无可显示的出发航班" : "正在读取航班…";
                if (showingTomorrow && string.IsNullOrEmpty(notice)) notice = "次日航班";
                HndText(g, notice, label, 13, footerY, 1000, 29, HndInk);
                int total = HanedaPanelCount;
                if (total > 1 && page * PanelCount + panel < total)
                    HndText(g, (page * PanelCount + panel + 1) + "/" + total, label,
                        1135, footerY, 125, 29, HndInk, StringAlignment.Far);
            }
        }

        private static readonly int[] HndColumns = { 18, 97, 176, 510, 826, 899, 1009 };
        private static readonly string[] EnglishHead = { "Scheduled", "Estimated", "Destination", "Flight", "Terminal", "Gate", "Remarks" };
        private static readonly string[] ChineseHead = { "准点", "时间变更", "飞往", "航班号", "航站楼", "登机口", "备注" };
        private static readonly string[] JapaneseHead = { "定刻", "変更時刻", "行先", "便名", "ターミナル", "搭乗口", "備考" };
        private static readonly string[] KoreanHead = { "정각", "변경", "행선지", "편명", "터미널", "탑승구", "비고" };

        private static void DrawDepartureIcon(Graphics g)
        {
            FillHnd(g, HndGreen, 12, 15, 41, 41);
            using (var ink = new SolidBrush(Color.FromArgb(24, 43, 24)))
            {
                g.FillPolygon(ink, new Point[] { new Point(16,22), new Point(19,21), new Point(28,25),
                    new Point(42,20), new Point(47,21), new Point(36,28), new Point(44,31),
                    new Point(50,29), new Point(47,35), new Point(43,35), new Point(24,28) });
                g.FillRectangle(ink, 30, 50, 21, 2);
            }
        }

        private static string HndClock(DateTimeOffset time)
        {
            return time.ToString("H:mm", CultureInfo.InvariantCulture);
        }

        private void DrawHanedaFlight(Graphics g, HanedaLine line, int y, Font font, Font destinationFont, Font remarksFont)
        {
            var f = line.Flight;
            HndFlightNumber(g, line.Numbers[line.Offset], line.Offset == 0 ? f.Airline : null, 510, y, font);
            if (line.Offset + 1 < line.Numbers.Length)
                HndFlightNumber(g, line.Numbers[line.Offset + 1], null, 670, y, font);
            if (!line.ShowDetails) return;
            string statusKey = (f.RemarksEnglish ?? "").Trim().ToUpperInvariant();
            if (f.Revised == "欠航") statusKey = "CANCELLED";
            if (statusKey == "" && line.Numbers.Length > 1) statusKey = "CODE SHARE";
            HanedaStatus status;
            Statuses.TryGetValue(statusKey, out status);
            bool attention = status != null && status.Highlight;
            if (attention) FillHnd(g, HndYellow, 4, y + 6, 5, 23);
            HndText(g, HndClock(f.Time), font, 12, y, 79, 34, HndInk, StringAlignment.Center);
            if (!string.IsNullOrEmpty(f.Revised) && f.Revised != "欠航")
                HndText(g, HndClock(f.WindowTime.ToOffset(f.Time.Offset)), font, 91, y, 79, 34, HndYellow, StringAlignment.Center);
            string local = hanedaJapanese ? f.Destination : f.DestinationZh;
            if (!hanedaJapanese && string.IsNullOrEmpty(local) && !JapaneseRows) local = f.Destination;
            string place = hanedaJapanese ? PairHnd(local, f.DestinationKo) : PairHnd((f.English ?? "").ToUpperInvariant(), local);
            HndText(g, place, destinationFont, 176, y, 329, 34, HndInk);
            if (!string.IsNullOrWhiteSpace(f.Terminal))
            {
                string term = f.Terminal.Trim().ToUpperInvariant();
                if (term.Length == 1 && char.IsDigit(term[0])) term = "T" + term;
                var background = term == "T3" ? Color.FromArgb(61, 148, 155) : term == "T2" ? Color.FromArgb(53, 88, 139) :
                    Color.FromArgb(99, 99, 113);
                DrawHanedaBadge(g, term, font, new Rectangle(826, y + 4, 46, 26), background, HndInk);
            }
            if (!string.IsNullOrWhiteSpace(f.Gate))
            {
                var background = status == NewGate ? HndYellow : Color.FromArgb(223, 227, 239);
                DrawHanedaBadge(g, f.Gate, font, new Rectangle(899, y + 4, 67, 26), background, Color.FromArgb(20, 26, 41));
            }
            if (attention) FillHnd(g, HndYellow, 998, y + 6, 5, 23);
            string remarks = status == null ? (hanedaJapanese ? f.Remarks : f.RemarksEnglish) :
                (hanedaJapanese ? status.Asian : status.English);
            HndText(g, remarks, remarksFont, 1009, y, 268, 34, attention ? HndYellow : HndInk);
        }

        private static void DrawHanedaBadge(Graphics g, string value, Font font, Rectangle bounds, Color background, Color ink)
        {
            FillHnd(g, background, bounds.X, bounds.Y, bounds.Width, bounds.Height);
            // Align the visible glyphs before the panel's zoom is applied.
            using (var glyphs = new GraphicsPath())
            using (var format = StringFormat.GenericTypographic)
            using (var brush = new SolidBrush(ink))
            {
                glyphs.AddString(value, font.FontFamily, (int)font.Style, font.Size, PointF.Empty, format);
                if (glyphs.PointCount == 0) return;
                var box = glyphs.GetBounds();
                float sx = Math.Min(1f, (bounds.Width - 2) / box.Width);
                float sy = Math.Min(1f, (bounds.Height - 2) / box.Height);
                float x = bounds.X + (bounds.Width - box.Width * sx) / 2 - box.X * sx;
                float y = bounds.Y + (bounds.Height - box.Height * sy) / 2 - box.Y * sy;
                using (var position = new Matrix(sx, 0, 0, sy, x, y))
                    glyphs.Transform(position);
                g.FillPath(brush, glyphs);
            }
        }

        private static string PairHnd(string a, string b)
        {
            if (string.IsNullOrWhiteSpace(a)) return b;
            return string.IsNullOrWhiteSpace(b) || string.Equals(a, b, StringComparison.OrdinalIgnoreCase) ? a : a + "  " + b;
        }

        private sealed class HanedaStatus
        {
            internal readonly string English, Asian;
            internal readonly bool Highlight;
            internal HanedaStatus(string en, string asian, bool highlight = true)
            { English = en; Asian = asian; Highlight = highlight; }
        }
        private static readonly HanedaStatus NewGate = new HanedaStatus("New Gate  登机口变更", "搭乗口変更  탑승구 변경");
        private static readonly HanedaStatus BoardingNow = new HanedaStatus("Now Boarding  正在登机", "搭乗中  탑승중");
        private static readonly HanedaStatus FinalCall = new HanedaStatus("Final Call  最后通知", "最終搭乗案内  마지막 탑승 안내");
        private static readonly HanedaStatus CheckIn = new HanedaStatus("Check In  办理登机手续", "搭乗手続中  탑승 수속중", false);
        private static readonly Dictionary<string, HanedaStatus> Statuses = new Dictionary<string, HanedaStatus>
        {
            { "BOARDING", BoardingNow }, { "NOW BOARDING", BoardingNow },
            { "FINAL CALL", FinalCall }, { "FINAL BOARDING CALL", FinalCall }, { "LAST CALL", FinalCall },
            { "BOARDING SOON", new HanedaStatus("Boarding Soon  马上开始登机", "まもなく搭乗  곧 탑승") },
            { "NEW GATE", NewGate }, { "GATE CHANGED", NewGate }, { "GATE CHANGE", NewGate },
            { "CANCELLED", new HanedaStatus("Cancelled  航班取消", "欠航  결항") },
            { "DELAYED", new HanedaStatus("Delayed  晚点（延误）", "遅延  지연") },
            { "NEW TIME", new HanedaStatus("New Time  航班时间变更", "時刻変更  시간 변경") },
            { "GATE CLOSED", new HanedaStatus("Gate Closed  登机结束", "搭乗終了  탑승 종료", false) },
            { "CHECK-IN", CheckIn }, { "CHECK IN", CheckIn },
            { "CODE SHARE", new HanedaStatus("Code Share  代码共享航班", "共同運航便  공동 운항편", false) }
        };

        private void HndFlightNumber(Graphics g, string number, string airline, int x, int y, Font font)
        {
            if (string.IsNullOrWhiteSpace(number)) return;
            number = number.Replace(" ", "").ToUpperInvariant();
            string code = !string.IsNullOrWhiteSpace(airline) ? airline : number.Substring(0, Math.Min(2, number.Length));
            if (string.Equals(code, "EH", StringComparison.OrdinalIgnoreCase)) code = "NH";
            Bitmap logo;
            if (!hanedaLogos.TryGetValue(code, out logo))
            {
                var asm = typeof(HanedaBoard).Assembly;
                using (var stream = AirportBoards.RuntimeAssets.Open(asm, "Haneda.Plate." + code + ".png") ??
                    AirportBoards.RuntimeAssets.Open(asm, "Itami.Plate." + code + ".png"))
                    if (stream != null)
                        using (var original = new Bitmap(stream)) logo = new Bitmap(original);
                hanedaLogos.Add(code, logo);
            }
            if (logo != null)
            {
                var matte = logo.GetPixel(logo.Width / 2, 0);
                FillHnd(g, matte.A < 128 ? Color.White : matte, x, y + 4, 52, 26);
                float scale = Math.Min(52f / logo.Width, 26f / logo.Height);
                float w = logo.Width * scale, h = logo.Height * scale;
                g.DrawImage(logo, new RectangleF(x + (52 - w) / 2, y + (34 - h) / 2, w, h));
            }
            HndText(g, number, font, x + 55, y, 99, 34, HndInk);
        }

        private static void FillHnd(Graphics g, Color color, float x, float y, float width, float height)
        {
            using (var brush = new SolidBrush(color)) g.FillRectangle(brush, x, y, width, height);
        }

        private static void HndText(Graphics g, string text, Font font, int x, int y, int width, int height, Color ink,
            StringAlignment alignment = StringAlignment.Near)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            using (var format = StringFormat.GenericTypographic)
            using (var brush = new SolidBrush(ink))
            {
                format.FormatFlags |= StringFormatFlags.NoWrap;
                float measured = g.MeasureString(text, font, PointF.Empty, format).Width;
                float fit = Math.Min(1, (width - 2) / Math.Max(1, measured));
                float used = measured * fit;
                float left = alignment == StringAlignment.Center ? (width - used) / 2 :
                    alignment == StringAlignment.Far ? width - used : 0;
                var state = g.Save();
                g.SetClip(new Rectangle(x, y, width, height), CombineMode.Intersect);
                g.TranslateTransform(x + left, y);
                g.ScaleTransform(fit, 1);
                format.LineAlignment = StringAlignment.Center;
                // Segoe UI falls back to the same regular CJK glyphs even for Semibold.
                // Give those labels a light subpixel stroke while retaining their measured width.
                if (font.Name == "Segoe UI Semibold" && text.Any(c => c >= '\u2e80' && c <= '\ud7af'))
                    using (var edge = new SolidBrush(Color.FromArgb(78, ink)))
                        g.DrawString(text, font, edge, new PointF(0.6f, height / 2f), format);
                g.DrawString(text, font, brush, new PointF(0, height / 2f), format);
                g.Restore(state);
            }
        }
    }
}
