using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;

namespace PekDepartures
{
    internal sealed partial class BoardView
    {
        internal const int HdRowsPerPanel = 20;
        internal const int HdClockRows = 20;
        private const int VisibleRows = HdRowsPerPanel;
        private const float PanelWidth = StandardPanelWidth;
        private const float HeaderHeight = StandardHeaderHeight;
        private const float FooterHeight = StandardFooterHeight;
        private const float PanelHeight = StandardPanelHeight;
        private const float PanelGap = StandardPanelGap;
        private const float CodeWidth = 203f;
        private const float TimeX = 28f;
        private const float TimeYOffset = 0f;
        private const float DestinationX = 350f;
        private const float GateX = 660f;
        private const float StatusX = 780f;
        private const float RightTextInset = 5f;
        private const float FontSize = 31f;
        private static readonly Color FrameColor = Color.FromArgb(9, 10, 12);
        private static readonly Brush Surface = new SolidBrush(Color.FromArgb(30, 32, 31));
        private static readonly Brush HdBar = new SolidBrush(Color.FromArgb(41, 55, 135));
        private static readonly Brush FooterBar = new SolidBrush(Color.FromArgb(58, 61, 65));
        private static readonly Brush Pill = new SolidBrush(Color.FromArgb(43, 46, 50));
        private static readonly Brush LogoPlaceholder = new SolidBrush(Color.FromArgb(53, 58, 66));
        private static readonly Brush HdWarm = Brushes.Yellow;
        private static readonly Pen Separator = new Pen(Color.FromArgb(220, 222, 219), 1.3f);
        private readonly Font heading = DisplayFont(30f);
        private readonly Font footerText = DisplayFont(26f);
        private readonly Font statusSmall = DisplayFont(24f);

        private void DrawHdHeader(Graphics g)
        {
            bool headerEnglish = english && (!nativeLanguage || drawingInternational);
            g.FillRectangle(HdBar, 0, 0, PanelWidth, HeaderHeight);
            DrawText(g, headerEnglish ? "STD" : "计划", heading, TextColor, new RectangleF(TimeX, 0, 104, HeaderHeight));
            DrawText(g, headerEnglish ? "Flight" : "航班", heading, TextColor, new RectangleF(CodeX + CodeTextInset, 0, CodeWidth - CodeTextInset, HeaderHeight));
            DrawText(g, headerEnglish ? "To/Via" : "目的地/经停", heading, TextColor, new RectangleF(DestinationX, 0, GateX - DestinationX - 16, HeaderHeight));
            DrawCentered(g, headerEnglish ? "Gate" : "登机口", heading, TextColor, new RectangleF(GateX, 0, StatusX - GateX - 12, HeaderHeight));
            DrawRight(g, headerEnglish ? "Status" : "状态", heading, new RectangleF(StatusX, 0, PanelWidth - StatusX - 28, HeaderHeight));
        }

        private void DrawRow(Graphics g, BoardRow row, float y, bool inEnglish, long scrollStart)
        {
            inEnglish = inEnglish && (!nativeLanguage || drawingInternational);
            g.FillRectangle(Surface, 0, y, PanelWidth, RowHeight);
#if !PEK_RENDER
            if (row == null || row.DateHeading.HasValue || row.DelayDetail || row.Flight.DelayReason.Length == 0)
                g.DrawLine(Separator, 15, y + RowHeight - 1, PanelWidth - 15, y + RowHeight - 1);
#endif
            if (row == null)
                return;
            if (row.DateHeading.HasValue)
            {
                DrawText(g, (inEnglish ? "Following flights are on " : "以下航班是 ") +
                    row.DateHeading.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), yahei, PaleYellow,
                    new RectangleF(10, y, PanelWidth - 20, RowHeight), true);
                return;
            }
            Departure flight = row.Flight;
            DrawCodes(g, flight.Codes, new RectangleF(CodeX, y, CodeWidth, RowHeight));
            if (row.DelayDetail)
            {
                DrawText(g, inEnglish ? AirportFeed.EnglishDelayReason(flight.DelayReason) : flight.DelayReason,
                    yahei, PaleYellow, new RectangleF(DestinationX, y, PanelWidth - DestinationX - 16, RowHeight), scroll: scrollStart);
                return;
            }
            DrawText(g, flight.Scheduled.ToString("HH:mm", CultureInfo.InvariantCulture), timeFont, TextColor,
                new RectangleF(TimeX, y, 105, RowHeight));
            bool native = nativeLanguage && flight.International;
            string locale = inEnglish ? "en" : "zh";
            string destination = native ? DestinationNames.NativeDisplay(flight, out locale) :
                inEnglish ? flight.EnglishDestination : flight.Destination;
            DrawText(g, destination, yahei, TextColor,
                new RectangleF(DestinationX, y, GateX - DestinationX - 16, RowHeight), scroll: scrollStart);
            DrawCentered(g, flight.Gate, yahei, PaleYellow, new RectangleF(GateX, y, StatusX - GateX - 12, RowHeight));
            string status = inEnglish ? flight.EnglishStatus : flight.Status;
            if (native && !string.IsNullOrEmpty(flight.StatusKey))
                status = DestinationNames.Status(locale, flight.StatusKey);
            var area = new RectangleF(StatusX, y, PanelWidth - StatusX - 28, RowHeight);
            if (flight.StatusKey == "estimated" && !string.IsNullOrEmpty(flight.EstimatedTime))
            {
                const float gap = 8f;
                float timeWidth = GetTextLayout(g, flight.EstimatedTime, yahei).Ink.Width;
                DrawStatus(g, DestinationNames.Status(locale, "estimated"), statusSmall, TextColor,
                    new RectangleF(area.X, area.Y, area.Width - timeWidth - gap - RightTextInset, area.Height), scrollStart);
                DrawRight(g, flight.EstimatedTime, yahei, area);
            }
            else if (flight.StatusKey == "cancelled")
                DrawCancellation(g, status, area, scrollStart);
            else
                DrawStatus(g, status, yahei, flight.StatusKey == "gatechanged" ? PaleYellow : TextColor, area, scrollStart);
        }

        private void DrawCancellation(Graphics g, string text, RectangleF area, long scroll)
        {
            const float height = 56, icon = 26, gap = 7, padding = 11;
            var layout = GetTextLayout(g, text, yahei);
            float width = Math.Max(area.Width, Math.Min(area.Width + 28, layout.Width + icon + gap + padding * 2));
            var badge = new RectangleF(area.Right - 5 - width, area.Y + (area.Height - height) / 2, width, height);
            var state = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = new GraphicsPath())
            {
                path.AddArc(badge.Left, badge.Top, height, height, 90, 180);
                path.AddArc(badge.Right - height, badge.Top, height, height, 270, 180);
                path.CloseFigure();
                using (var fill = new LinearGradientBrush(badge, Color.FromArgb(255, 53, 57), Color.FromArgb(229, 5, 16), 90))
                    g.FillPath(fill, path);
                using (var rim = new Pen(Color.FromArgb(255, 106, 109), 1.2f)) g.DrawPath(rim, path);
            }
            float contentWidth = Math.Min(layout.Width, badge.Width - icon - gap - padding * 2);
            float left = badge.X + (badge.Width - contentWidth - icon - gap) / 2;
            var circle = new RectangleF(left, badge.Y + (height - icon) / 2, icon, icon);
            using (var pen = new Pen(Color.White, 2.5f))
            {
                g.DrawEllipse(pen, circle);
                float center = circle.X + icon / 2;
                pen.StartCap = pen.EndCap = LineCap.Round;
                g.DrawLine(pen, center, circle.Y + 6, center, circle.Y + 14);
                g.FillEllipse(Brushes.White, center - 1.5f, circle.Y + 18, 3, 3);
            }
            DrawText(g, text, yahei, TextColor, new RectangleF(left + icon + gap, badge.Y, contentWidth + 2, height), scroll: scroll);
            g.Restore(state);
        }

        private void DrawStatus(Graphics g, string text, Font font, Brush color, RectangleF area, long scroll)
        {
            if (string.IsNullOrEmpty(text)) return;
            if (GetTextLayout(g, text, font).Width > area.Width)
                DrawText(g, text, font, color, area, scroll: scroll);
            else
                DrawRight(g, text, font, area, color);
        }

        private void DrawRight(Graphics g, string text, Font font, RectangleF area, Brush color = null)
        {
            if (string.IsNullOrEmpty(text)) return;
            var layout = GetTextLayout(g, text, font);
            var state = g.Save();
            g.SetClip(area, System.Drawing.Drawing2D.CombineMode.Intersect);
            DrawRun(g, text, font, color ?? TextColor, area, area.Right - layout.Ink.Right - RightTextInset, layout.Width);
            g.Restore(state);
        }

        private void DrawCentered(Graphics g, string text, Font font, Brush color, RectangleF area)
        {
            if (string.IsNullOrEmpty(text)) return;
            var layout = GetTextLayout(g, text, font);
            var state = g.Save();
            g.SetClip(area, System.Drawing.Drawing2D.CombineMode.Intersect);
            DrawRun(g, text, font, color, area, area.X + (area.Width - layout.Ink.Width) / 2 - layout.Ink.X, layout.Width);
            g.Restore(state);
        }

        private void DrawHdClock(Graphics g) { }

        private void DrawHdFooter(Graphics g, List<BoardRow> rows, int index, bool international, bool showClock)
        {
            float y = PanelHeight - FooterHeight;
            g.FillRectangle(FooterBar, 0, y, PanelWidth, FooterHeight);
            string range = HdTimeRange(rows, international);
            DrawPill(g, new RectangleF(16, y + 9, 255, FooterHeight - 18));
            DrawText(g, range, footerText, TextColor, new RectangleF(24, y, 240, FooterHeight), true);
            string page = index < pageLabels.Count ? pageLabels[index] : "";
            DrawPill(g, new RectangleF(PanelWidth - 112, y + 9, 96, FooterHeight - 18));
            DrawText(g, page, footerText, TextColor, new RectangleF(PanelWidth - 112, y, 96, FooterHeight), true);
            if (index == 0 && offline.Length > 0)
                DrawText(g, offline, footerText, PaleYellow, new RectangleF(280, y, PanelWidth - 410, FooterHeight), true);
        }

        private static void DrawPill(Graphics g, RectangleF area)
        {
            float end = area.Height;
            g.FillRectangle(Pill, area.X + end / 2, area.Y, area.Width - end, area.Height);
            g.FillEllipse(Pill, area.X, area.Y, end, end);
            g.FillEllipse(Pill, area.Right - end, area.Y, end, end);
        }

        private static string HdTimeRange(List<BoardRow> rows, bool international)
        {
            if (rows == null)
                return "";
            var flights = rows.Where(r => r.Flight != null && !r.DelayDetail).ToArray();
            return flights.Length == 0 ? "" : flights[0].Flight.Scheduled.ToString("HH:mm", CultureInfo.InvariantCulture) +
                "–" + flights[flights.Length - 1].Flight.Scheduled.ToString("HH:mm", CultureInfo.InvariantCulture);
        }

        private void DisposeHdFonts()
        {
            heading.Dispose();
            footerText.Dispose();
            statusSmall.Dispose();
        }
    }
}

