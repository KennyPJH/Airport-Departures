using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace HkgDepartures
{
    internal sealed class BoardView : Control
    {
        private const float PanelWidth = 575f;
        private const float HeaderHeight = 30f;
        private const float FooterHeight = 28f;
        private const float PanelGap = 10f;
        private const float PanelHeight = (3 * PanelWidth + 2 * PanelGap) * 9f / 16f;
        private const float RowHeight = (PanelHeight - HeaderHeight - FooterHeight) / DepartureBoard.RowsPerPage;
        private const float TimeX = 7f;
        private const float FlightDivider = 86f;
        private const float FlightX = 96f;
        private const float DestinationX = 224f;
        private const float GateX = 389f;
        private const float GateWidth = 50f;
        private const float StatusX = 449f;
        private const float StatusWidth = PanelWidth - StatusX - 4f;
        public static float AspectForPanels(int count)
        {
            return (count * PanelWidth + (count - 1) * PanelGap) / PanelHeight;
        }
        private const float FontSize = 23f;
        private const int CodeshareInterval = 3000;
        private const int CodeshareSlide = 360;
        private const int PageSlide = 600;
        private const int StatusPause = 800;
        private const float StatusSpeed = 50f;
        private const float StatusGap = 32f;
        private static readonly Brush Frame = new SolidBrush(Color.FromArgb(9, 12, 23));
        private static readonly Brush Header = new SolidBrush(Color.FromArgb(23, 27, 47));
        private static readonly Brush Blue = new SolidBrush(Color.FromArgb(31, 45, 137));
        private static readonly Brush Dark = new SolidBrush(Color.FromArgb(13, 19, 43));
        private static readonly Brush FlightText = new SolidBrush(Color.FromArgb(234, 243, 255));
        private static readonly Brush Time = new SolidBrush(Color.FromArgb(255, 241, 153));
        private static readonly Brush Gate = new SolidBrush(Color.FromArgb(255, 212, 53));
        private static readonly Brush GateText = new SolidBrush(Color.FromArgb(50, 42, 15));
        private static readonly Brush Urgent = new SolidBrush(Color.FromArgb(255, 78, 93));
        private static readonly Pen CodeshareLine = new Pen(Color.FromArgb(168, 183, 229), 1f);
        private static readonly Regex MixedText = new Regex(@"([\u0020-\u007E]+)");
        private readonly Font chinese = new Font("Microsoft JhengHei", FontSize, FontStyle.Bold, GraphicsUnit.Pixel);
        private readonly Font latin = new Font("Arial", FontSize, FontStyle.Regular, GraphicsUnit.Pixel);
        private static readonly Stopwatch AnimationClock = Stopwatch.StartNew();
        private readonly Timer animationTimer = new Timer { Interval = 33 };
        private readonly Dictionary<string, TextRun[]> chineseText = new Dictionary<string, TextRun[]>();
        private readonly Dictionary<string, TextRun[]> latinText = new Dictionary<string, TextRun[]>();
        private List<List<BoardRow>> pages = new List<List<BoardRow>>();
        private int pageIndex;
        private long frameTime;
        private long statusStart;
        private long pageSlideStart;
        private List<List<BoardRow>> previousPages;
        private int previousPageIndex;
        private bool previousEnglish;
        private long previousStatusStart;
        private bool animated;
        private bool english;
        private bool fullScreen;
        private int panelCount = 1;
        private string notice = "正在載入離港航班…";
        private string offlineNotice = "";

        public BoardView()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Color.FromArgb(9, 12, 23);
            AccessibleName = "香港國際機場離港航班顯示屏";
            TabStop = false;
            animationTimer.Tick += (sender, args) => Invalidate();
        }

        internal static long AnimationTime { get { return AnimationClock.ElapsedMilliseconds; } }

        public void ShowPages(List<List<BoardRow>> newPages, int firstPage, int screenCount, bool inEnglish, bool expanded,
            string message, string offlineMessage, long now)
        {
            if (pages != newPages)
            {
                chineseText.Clear();
                latinText.Clear();
            }
            bool changingPage = pageIndex != firstPage || english != inEnglish;
            if (fullScreen != expanded || panelCount != screenCount || newPages.Count == 0)
                previousPages = null;
            else if (changingPage && pages.Count > 0)
            {
                previousPages = pages;
                previousPageIndex = pageIndex;
                previousEnglish = english;
                previousStatusStart = statusStart;
                pageSlideStart = now;
            }
            if (changingPage || (pages.Count == 0 && newPages.Count > 0))
                statusStart = now;
            pages = newPages;
            pageIndex = firstPage;
            panelCount = screenCount;
            english = inEnglish;
            fullScreen = expanded;
            notice = message;
            offlineNotice = offlineMessage;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (Width < 20 || Height < 20)
                return;

            frameTime = AnimationTime;
            animated = false;
            float progress = (frameTime - pageSlideStart) / (float)PageSlide;
            if (progress >= 1f)
                previousPages = null;
            bool sliding = previousPages != null;
            float slide = sliding ? progress * progress * (3f - 2f * progress) : 0f;
            animated = sliding;

            Graphics graphics = e.Graphics;
            graphics.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            using (var format = new StringFormat(StringFormat.GenericTypographic))
            {
                format.LineAlignment = StringAlignment.Center;
                format.FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip | StringFormatFlags.MeasureTrailingSpaces;

                DrawWall(graphics, sliding, slide, format);
            }
            animationTimer.Enabled = animated && Visible;
        }

        private void DrawWall(Graphics graphics, bool sliding, float slide, StringFormat format)
        {
            float width = panelCount * PanelWidth + (panelCount - 1) * PanelGap;
            float inset = fullScreen ? 0f : 8f;
            float scale = Math.Min((Width - inset) / width, (Height - inset) / PanelHeight);
            GraphicsState wall = graphics.Save();
            graphics.TranslateTransform((Width - width * scale) / 2f, (Height - PanelHeight * scale) / 2f);
            graphics.ScaleTransform(scale, scale);

            for (int panel = 0; panel < panelCount; panel++)
            {
                GraphicsState state = graphics.Save();
                graphics.TranslateTransform(panel * (PanelWidth + PanelGap), 0);
                DrawPanel(graphics, PanelRows(pages, pageIndex + panel), sliding, slide, panel, format);
                graphics.Restore(state);
            }
            graphics.Restore(wall);
        }

        private static List<BoardRow> PanelRows(List<List<BoardRow>> boardPages, int index)
        {
            return index < boardPages.Count ? boardPages[index] : null;
        }

        private void DrawPanel(Graphics graphics, List<BoardRow> rows, bool sliding, float slide, int panel, StringFormat format)
        {
            graphics.FillRectangle(Frame, 0, 0, PanelWidth, PanelHeight);
            Font body = english ? latin : chinese;
            List<BoardRow> outgoing = sliding ? PanelRows(previousPages, previousPageIndex + panel) : null;
            if (sliding)
            {
                GraphicsState state = graphics.Save();
                graphics.SetClip(new RectangleF(0, 0, PanelWidth, HeaderHeight), CombineMode.Intersect);
                DrawHeader(graphics, previousEnglish, -slide * HeaderHeight, format);
                DrawHeader(graphics, english, (1f - slide) * HeaderHeight, format);
                graphics.Restore(state);
            }
            else
                DrawHeader(graphics, english, 0, format);

            for (int index = 0; index < DepartureBoard.RowsPerPage; index++)
            {
                float y = HeaderHeight + index * RowHeight;
                BoardRow row = rows != null && index < rows.Count ? rows[index] : null;
                if (!sliding)
                {
                    DrawRow(graphics, row, y, english, statusStart, format);
                    continue;
                }

                BoardRow oldRow = outgoing != null && index < outgoing.Count ? outgoing[index] : null;
                GraphicsState state = graphics.Save();
                graphics.SetClip(new RectangleF(0, y, PanelWidth, RowHeight), CombineMode.Intersect);
                DrawRow(graphics, oldRow, y - slide * RowHeight, previousEnglish, previousStatusStart, format);
                DrawRow(graphics, row, y + (1f - slide) * RowHeight, english, statusStart, format);
                graphics.Restore(state);
            }

            if (pages.Count == 0 && panel == 0)
                Label(graphics, notice, body, FlightText, new RectangleF(18, PanelHeight / 2f - 30f, PanelWidth - 36f, 60),
                    format, StringAlignment.Center);

            float footerY = PanelHeight - FooterHeight;
            graphics.FillRectangle(Header, 0, footerY, PanelWidth, FooterHeight);
            if (rows != null)
            {
                string page = (english ? "Page " : "頁") + (pageIndex + panel + 1) + "/" + pages.Count;
                Label(graphics, page, body, Time, new RectangleF(PanelWidth - 156, footerY, 146, FooterHeight),
                    format, StringAlignment.Far);
            }
            if (panel == 0)
                Label(graphics, offlineNotice, body, Time, new RectangleF(10, footerY, PanelWidth - 176, FooterHeight), format);
        }

        private void DrawHeader(Graphics graphics, bool inEnglish, float y, StringFormat format)
        {
            Font body = inEnglish ? latin : chinese;
            graphics.FillRectangle(Header, 0, y, PanelWidth, HeaderHeight);
            Label(graphics, inEnglish ? "Time" : "時間", body, Time, new RectangleF(TimeX, y, 73, HeaderHeight), format);
            Label(graphics, inEnglish ? "Flight" : "航班", body, Time, new RectangleF(FlightX, y, DestinationX - FlightX - 6, HeaderHeight), format);
            Label(graphics, inEnglish ? "Destination" : "目的地", body, Time, new RectangleF(DestinationX, y, GateX - DestinationX - 4, HeaderHeight), format);
            Label(graphics, inEnglish ? "Gate" : "閘口", body, Time, new RectangleF(GateX, y, GateWidth, HeaderHeight), format,
                StringAlignment.Center);
            Label(graphics, inEnglish ? "Status" : "現況", body, Time, new RectangleF(StatusX, y, StatusWidth, HeaderHeight), format,
                StringAlignment.Center);
        }

        private void DrawRow(Graphics graphics, BoardRow row, float y, bool inEnglish, long scrollStart, StringFormat format)
        {
            graphics.FillRectangle(row != null && row.Blue ? Blue : Dark, 0, y, PanelWidth, RowHeight);
            if (row == null)
                return;

            Departure flight = row.Flight;
            graphics.DrawLine(CodeshareLine, FlightDivider, y + 2, FlightDivider, y + RowHeight - 2);
            var flightCell = new RectangleF(FlightX, y, DestinationX - FlightX - 6, RowHeight);
            graphics.FillRectangle(Gate, GateX, y, GateWidth, RowHeight - 1);

            if (row.Codeshare)
            {
                DrawCodeshare(graphics, flight.Numbers, flightCell, format);
                return;
            }

            Font body = inEnglish ? latin : chinese;
            Label(graphics, FormatFlightNumber(flight.Numbers[0]), latin, FlightText, flightCell, format);
            Label(graphics, flight.Scheduled.ToString("HH:mm", CultureInfo.InvariantCulture), latin, Time,
                new RectangleF(TimeX, y, FlightDivider - TimeX - 6, RowHeight), format);
            Label(graphics, inEnglish ? flight.EnglishDestination : flight.Destination, body, FlightText,
                new RectangleF(DestinationX, y, GateX - DestinationX - 4, RowHeight), format, scrollStart: scrollStart);
            Label(graphics, flight.Gate, latin, GateText, new RectangleF(GateX, y, GateWidth, RowHeight), format, StringAlignment.Center);
            DrawStatus(graphics, inEnglish ? flight.EnglishStatus : flight.Status, inEnglish, body, y, scrollStart, format);
        }

        private static readonly Regex FlightDesignator = new Regex(
            @"^([A-Z0-9]{2})\s*([0-9]+[A-Z]?)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        internal static string FormatFlightNumber(string number)
        {
            return FlightDesignator.Replace(number.Trim(), "$1 $2");
        }

        private void DrawCodeshare(Graphics graphics, string[] numbers, RectangleF bounds, StringFormat format)
        {
            int count = numbers.Length - 1;
            if (count == 1)
            {
                Label(graphics, FormatFlightNumber(numbers[1]), latin, FlightText, bounds, format);
                return;
            }

            animated = true;
            int current = (int)(frameTime / CodeshareInterval % count);
            float progress = Math.Max(0f, (frameTime % CodeshareInterval - (CodeshareInterval - CodeshareSlide)) / (float)CodeshareSlide);
            float offset = bounds.Height * progress * progress * (3f - 2f * progress);
            GraphicsState state = graphics.Save();
            graphics.SetClip(bounds, CombineMode.Intersect);
            RectangleF outgoing = bounds;
            outgoing.Y -= offset;
            Label(graphics, FormatFlightNumber(numbers[current + 1]), latin, FlightText, outgoing, format);
            if (progress > 0f)
            {
                outgoing.Y += bounds.Height;
                Label(graphics, FormatFlightNumber(numbers[(current + 1) % count + 1]), latin, FlightText, outgoing, format);
            }
            graphics.Restore(state);
        }

        private void DrawStatus(Graphics graphics, string status, bool inEnglish, Font font, float y, long scrollStart, StringFormat format)
        {
            string caption;
            string time;
            if (DepartureBoard.TryStatusTime(status, inEnglish, out caption, out time))
            {
                const float timeWidth = 63f;
                Label(graphics, caption, font, FlightText,
                    new RectangleF(StatusX, y, StatusWidth - timeWidth, RowHeight), format);
                Label(graphics, time, latin, FlightText,
                    new RectangleF(StatusX + StatusWidth - timeWidth, y, timeWidth, RowHeight), format, StringAlignment.Far);
                return;
            }

            Label(graphics, status, font, DepartureBoard.IsUrgent(status) ? Urgent : FlightText,
                new RectangleF(StatusX, y, StatusWidth, RowHeight), format, scrollStart: scrollStart);
        }

        private void Label(Graphics graphics, string value, Font font, Brush brush, RectangleF bounds, StringFormat format,
            StringAlignment alignment = StringAlignment.Near, long? scrollStart = null)
        {
            if (string.IsNullOrEmpty(value))
                return;

            Dictionary<string, TextRun[]> cache = font == chinese ? chineseText : latinText;
            TextRun[] runs;
            if (!cache.TryGetValue(value, out runs))
            {
                string[] parts = font == chinese ? MixedText.Split(value) : new[] { value };
                var measured = new List<TextRun>(parts.Length);
                float width = 0f;
                for (int index = 0; index < parts.Length; index++)
                {
                    if (parts[index].Length == 0)
                        continue;
                    Font runFont = index % 2 == 0 ? font : latin;
                    float runWidth = graphics.MeasureString(parts[index], runFont, int.MaxValue, format).Width;
                    measured.Add(new TextRun(parts[index], runFont, width, runWidth));
                    width += runWidth;
                }
                cache[value] = runs = measured.ToArray();
            }

            TextRun last = runs[runs.Length - 1];
            float total = last.Offset + last.Width;
            float x = bounds.X;
            GraphicsState state = graphics.Save();
            graphics.SetClip(bounds, CombineMode.Intersect);
            if (total > bounds.Width + 0.25f && scrollStart.HasValue)
            {
                animated = true;
                float stride = total + StatusGap;
                double cycle = StatusPause + stride * 1000 / StatusSpeed;
                double elapsed = (frameTime - scrollStart.Value) % cycle;
                float distance = (float)Math.Max(0, elapsed - StatusPause) * StatusSpeed / 1000;
                DrawRuns(graphics, runs, brush, x - distance, bounds, format);
                if (stride - distance < bounds.Width)
                    DrawRuns(graphics, runs, brush, x - distance + stride, bounds, format);
            }
            else if (total > bounds.Width + 0.25f)
            {
                format.FormatFlags &= ~StringFormatFlags.NoClip;
                format.Trimming = StringTrimming.EllipsisCharacter;
                if (runs.Length == 1)
                    graphics.DrawString(value, runs[0].Font, brush, bounds, format);
                else
                    DrawRuns(graphics, runs, brush, x, bounds, format);
                format.Trimming = StringTrimming.None;
                format.FormatFlags |= StringFormatFlags.NoClip;
            }
            else
            {
                float spare = bounds.Width - total;
                x += alignment == StringAlignment.Center ? spare / 2f : alignment == StringAlignment.Far ? spare : 0f;
                DrawRuns(graphics, runs, brush, x, bounds, format);
            }
            graphics.Restore(state);
        }

        private static void DrawRuns(Graphics graphics, TextRun[] runs, Brush brush, float x, RectangleF bounds, StringFormat format)
        {
            foreach (TextRun run in runs)
                graphics.DrawString(run.Value, run.Font, brush,
                    new RectangleF(x + run.Offset, bounds.Y, run.Width + 2, bounds.Height), format);
        }

        private sealed class TextRun
        {
            public readonly string Value;
            public readonly Font Font;
            public readonly float Offset;
            public readonly float Width;

            public TextRun(string value, Font font, float offset, float width)
            {
                Value = value;
                Font = font;
                Offset = offset;
                Width = width;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                animationTimer.Dispose();
                chinese.Dispose();
                latin.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
