using System;
using System.Drawing;
using System.Globalization;
using System.Linq;

namespace PkxDepartures
{
    internal sealed partial class XmnBoard
    {
        private const int PortraitRowsPerPage = 8;
        private const int PortraitTableTop = 166;
        private const int PortraitRowHeight = 91;
        private const int PortraitFooterTop = PortraitTableTop + PortraitRowsPerPage * PortraitRowHeight;
        private static readonly Color PortraitHeader = Color.FromArgb(24, 37, 62);
        private static readonly Color PortraitRowLight = Color.FromArgb(36, 69, 105);
        private static readonly Color PortraitRowDark = Color.FromArgb(27, 50, 78);

        private void DrawPortrait(Graphics g, DateTime now)
        {
            Fill(g, PortraitHeader, 0, 0, 540, PortraitTableTop);
            DrawPictogram(g, 14, 20, 46);
            WriteOutline(g, "航班信息", body, Ink, new RectangleF(70, 11, 207, 40), embolden: 0.9f);
            WriteOutline(g, "FLIGHT INFORMATION", codeshareFont, Secondary, new RectangleF(70, 50, 214, 23));
            if (NativeSource) g.DrawImage(airport, new Rectangle(282, 34, 96, 20));
            else WriteOutline(g, source.Code, small, Ink, new RectangleF(282, 34, 96, 20), StringAlignment.Far);
            WriteOutline(g, now.ToString("HH:mm", CultureInfo.InvariantCulture), flightTimeFont, Ink,
                new RectangleF(388, 10, 140, 39), StringAlignment.Center);
            WriteOutline(g, now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), portraitDateFont, Secondary,
                new RectangleF(388, 53, 140, 24), StringAlignment.Center);

            Fill(g, Color.FromArgb(60, 91, 132), 0, 86, 540, 1);
            for (int i = 0; i < PortraitRowsPerPage; i++)
                Fill(g, i % 2 == 0 ? PortraitRowLight : PortraitRowDark, 0,
                    PortraitTableTop + i * PortraitRowHeight, 540, PortraitRowHeight);
            DrawWatermark(g, new RectangleF(0, 87, 540, PortraitFooterTop - 87));

            DrawPortraitLabel(g, ChineseHeaders[0], EnglishHeaders[0], 14, 90, 184, StringAlignment.Near);
            DrawPortraitLabel(g, ChineseHeaders[1], EnglishHeaders[1], 14, 128, 184, StringAlignment.Near);
            DrawPortraitLabel(g, ChineseHeaders[2], EnglishHeaders[2], 205, 90, 116, StringAlignment.Center);
            DrawPortraitLabel(g, ChineseHeaders[3], EnglishHeaders[3], 205, 128, 116, StringAlignment.Center);
            DrawPortraitLabel(g, ChineseHeaders[4], EnglishHeaders[4], 331, 109, 101, StringAlignment.Center);
            DrawPortraitLabel(g, ChineseHeaders[5], EnglishHeaders[5], 440, 109, 95, StringAlignment.Center);

            int index = 0;
            foreach (var flight in visibleFlights.Skip(paintPage * PortraitRowsPerPage).Take(PortraitRowsPerPage))
                DrawPortraitRow(g, flight, PortraitTableTop + index++ * PortraitRowHeight);
            if (visibleFlights.Length == 0)
            {
                string message = failed ? "暂时无法读取航班 · F5 重试" :
                    snapshot == null ? "正在读取出发航班…" : "当前时段暂无可显示的航班";
                WriteOutline(g, message, heading, Ink, new RectangleF(16, 469, 508, 46), StringAlignment.Center);
            }

            Fill(g, PortraitHeader, 0, PortraitFooterTop, 540, 960 - PortraitFooterTop);
            WriteOutline(g, SourceLabel(now), small, IsStale(now) ? Color.FromArgb(255, 211, 150) : Ink,
                new RectangleF(14, 906, 407, 22), minWidthScale: 0.74f);
            if (NativeSource) WriteOutline(g, english ? "Boarding time is estimated" : "登机时间为推算值", english ? portraitEnglishFont : small, Muted,
                new RectangleF(14, 930, 397, 22));
            WriteOutline(g, paintPage < PageCount ? (paintPage + 1) + " / " + PageCount : "", operatorFont, Secondary,
                new RectangleF(433, 911, 92, 35), StringAlignment.Far);
        }

        private void DrawPortraitLabel(Graphics g, string chinese, string englishLabel, int x, int y, int width,
            StringAlignment alignment)
        {
            WriteOutline(g, chinese, small, Ink, new RectangleF(x, y, width, 21), alignment);
            WriteOutline(g, englishLabel, codeshareFont, Secondary, new RectangleF(x, y + 20, width, 15),
                alignment, minWidthScale: 0.75f);
        }

        private void DrawPortraitRow(Graphics g, XmnFlight flight, int y)
        {
            bool shared = flight.SharedNumbers.Length > 0;
            DrawAirline(g, flight.Number.Substring(0, 2), 13, y + 11, 24);
            WriteOutline(g, flight.Number, shared ? portraitOperatorWithSharesFont : operatorFont, Ink,
                new RectangleF(44, y + 7, 153, 29));
            if (shared)
                WriteOutline(g, string.Join(" / ", flight.SharedNumbers), codeshareFont, Secondary,
                    new RectangleF(44, y + 33, 153, 19), minWidthScale: 0.76f);
            string route = FlightRoute(flight);
            WriteOutline(g, route, PortraitTextFont(route), Ink,
                new RectangleF(43, shared ? y + 54 : y + 47, 152, 31), embolden: english ? 0f : 0.65f, minWidthScale: 0.66f);

            WriteOutline(g, XmnFlight.FormatTime(flight.Planned), operatorFont, Ink,
                new RectangleF(205, y + 9, 116, 32), StringAlignment.Center);
            WriteOutline(g, XmnFlight.FormatTime(flight.Boarding), operatorFont, Ink,
                new RectangleF(205, y + 50, 116, 32), StringAlignment.Center);

            if (!string.IsNullOrEmpty(flight.Gate))
            {
                FillPortraitTile(g, Color.FromArgb(224, 234, 250), 334, y, 94);
                WriteOutline(g, flight.Gate, flightTimeFont, Navy, new RectangleF(337, y, 88, PortraitRowHeight),
                    StringAlignment.Center);
            }

            string status = flight.Status ?? "";
            Color fill = StatusFill(status);
            if (!fill.IsEmpty)
                FillPortraitTile(g, fill, 439, y, 98);
            Color foreground = fill.IsEmpty && status.Contains("取消") ? Color.FromArgb(255, 210, 138) : Ink;
            string label = english ? flight.StatusEnglish ?? EnglishStatus(status) : status;
            WriteOutline(g, label, PortraitTextFont(label), foreground,
                new RectangleF(442, y, 91, PortraitRowHeight), StringAlignment.Center, english ? 0f : 0.65f, 0.65f);
        }

        private Font PortraitTextFont(string value)
        {
            if (!english) return heading;
            // Missing translations can still contain the Chinese source text.
            return value.Any(character => character >= '\u2E80') ? small : portraitEnglishFont;
        }

        private static void FillPortraitTile(Graphics g, Color color, int x, int y, int width)
        {
            using (var path = BoardView.Rounded(new RectangleF(x, y, width, PortraitRowHeight), 14f))
            using (var brush = new SolidBrush(color))
                g.FillPath(brush, path);
        }
    }
}
