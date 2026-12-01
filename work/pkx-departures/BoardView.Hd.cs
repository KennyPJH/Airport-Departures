#if PKX_HD
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;

namespace PkxDepartures
{
    internal sealed partial class BoardView
    {
        internal const int HdRowsPerPanel = DepartureBoard.RowsPerPage;
        internal const int HdClockRows = 11;
        private const int VisibleRows = HdRowsPerPanel;
        private const float PanelWidth = StandardPanelWidth;
        private const float HeaderHeight = 85f;
        private const float FooterHeight = 51f;
        private const float PanelHeight = HeaderHeight + VisibleRows * RowHeight + FooterHeight;
        private const float PanelGap = (PanelHeight * 16f / 9f - 3 * PanelWidth) / 2;
        private const float CodeWidth = 160f;
        private const float TimeX = 175f;
        private const float TimeYOffset = 0f;
        private const float DestinationX = 258f;
        private const float GateX = 435f;
        private const float StatusX = 508f;
        private const float FontSize = 22f;
        private const float HdScaleY = PanelHeight / 706f;
        private static readonly Color FrameColor = Color.FromArgb(15, 18, 20);
        private static readonly Brush Surface = new SolidBrush(Color.FromArgb(6, 12, 14));
        private static readonly Brush HdBar = new SolidBrush(Color.FromArgb(45, 57, 83));
        private static readonly Brush LogoPlaceholder = new SolidBrush(Color.FromArgb(46, 66, 112));
        private static readonly Brush HdPaper = new SolidBrush(Color.FromArgb(202, 211, 247));
        private static readonly Brush HdWarm = new SolidBrush(Color.FromArgb(220, 210, 185));
        private static readonly Pen Separator = new Pen(Color.FromArgb(104, 109, 144), 1.25f);
        private readonly Font hdLabel = HdFont(18f);
        private readonly Font hdHeaderEnglish = HdFont(15f);
        private readonly Font hdBeijing = HdFont(46f);
        private readonly Font hdBeijingEnglish = HdFont(26f);
        private readonly Font hdClock = EmbeddedFont("Arial", 132f);
        private readonly Font hdDate = EmbeddedFont("Arial", 43f);

        private static Font HdFont(float size)
        {
            return DisplayFont(size);
        }

        private void DrawHdHeader(Graphics g)
        {
            g.FillRectangle(HdBar, 0, 0, PanelWidth, HeaderHeight);
            DrawHdHeading(g, "航班号", "FLIGHT", 13, TimeX);
            DrawHdHeading(g, "计划时间", "SCHED", TimeX, DestinationX);
            DrawHdHeading(g, "目的 / 经停地", "TO / VIA", DestinationX, GateX);
            DrawHdHeading(g, "登机口", "GATE", GateX, StatusX);
            DrawHdHeading(g, "航班状态", "STATUS", StatusX, PanelWidth);
        }

        private void DrawHdHeading(Graphics g, string chinese, string englishLabel, float x, float next)
        {
            if(nativeLanguage&&drawingInternational) {
                DrawText(g,englishLabel,hdHeaderEnglish,HdPaper,new RectangleF(x,0,next-x,HeaderHeight));
                return;
            }
            DrawText(g, chinese, hdLabel, HdPaper, new RectangleF(x, 8, next - x, 35));
            DrawText(g, englishLabel, hdHeaderEnglish, HdPaper, new RectangleF(x, 44, next - x, 28));
        }

        private void DrawHdClock(Graphics g)
        {
            float top = HeaderHeight + HdClockRows * RowHeight;
            g.FillRectangle(Surface, 0, top, PanelWidth, PanelHeight - FooterHeight - top);
            DateTime now = AirportFeed.BeijingTime();
            DrawHdClockLine(g, "中国 北京", hdBeijing, HdPaper, 403, 43);
            DrawHdClockLine(g, "China Beijing", hdBeijingEnglish, HdPaper, 444, 24);
            string date = now.ToString("yyyy/MM/dd", CultureInfo.InvariantCulture);
            float cityBottom = (444 + 12) * HdScaleY + MeasureInk("China Beijing", hdBeijingEnglish).Height / 2;
            float dateTop = (599 + 22.5f) * HdScaleY - MeasureInk(date, hdDate).Height / 2;
            float clockY = (cityBottom + dateTop) / (2 * HdScaleY) - 65.5f;
            DrawHdClockLine(g, now.ToString("HH:mm", CultureInfo.InvariantCulture), hdClock, HdWarm, clockY, 131);
            DrawHdClockLine(g, date, hdDate, HdPaper, 599, 45);
            if (offline.Length > 0)
                DrawHdClockLine(g, offline, hdLabel, HdWarm, 648, 22);
        }

        private void DrawHdClockLine(Graphics g, string text, Font font, Brush color, float y, float height)
        {
            DrawText(g, text, font, color, new RectangleF(0, y * HdScaleY, PanelWidth, height * HdScaleY), true);
        }

        private bool integratedAllFlights = false;

        private void DrawHdFooter(Graphics g, List<BoardRow> rows, int index, bool international, bool showClock)
        {
            float y = PanelHeight - FooterHeight;
            g.FillRectangle(HdBar, 0, y, PanelWidth, FooterHeight);
            string text = showClock ? "欢迎光临北京大兴国际机场 Welcome to Beijing Daxing Int. Airport" :
                HdTimeRange(rows, international);
            DrawText(g, text, hdLabel, HdPaper, new RectangleF(10, y, PanelWidth - 62, FooterHeight), true);
            DrawText(g, (index + 1).ToString(CultureInfo.InvariantCulture), hdLabel, HdPaper,
                new RectangleF(PanelWidth - 44, y, 34, FooterHeight), true);
        }

        private string HdTimeRange(List<BoardRow> rows, bool international)
        {
            if (rows == null || rows.Count == 0)
                return "";
            string label = integratedAllFlights ? "本屏出发航班时间: " :
                international ? "本屏国际及港澳台出发航班时间: " : "本屏国内出发航班时间: ";
            var flights = rows.FindAll(row => row.Flight != null && !row.DelayDetail);
            if (flights.Count == 0)
                return "";
            return label + flights[0].Flight.Scheduled.ToString("HH:mm", CultureInfo.InvariantCulture) + " ~ " +
                flights[flights.Count - 1].Flight.Scheduled.ToString("HH:mm", CultureInfo.InvariantCulture);
        }

        private void DisposeHdFonts()
        {
            foreach (Font font in new[] { hdLabel, hdHeaderEnglish, hdBeijing, hdBeijingEnglish, hdClock, hdDate })
                font.Dispose();
        }
    }
}
#endif
