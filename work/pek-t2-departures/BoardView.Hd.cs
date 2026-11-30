using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;

namespace PekT2Departures
{
    internal sealed partial class BoardView
    {
        internal const int HdRowsPerPanel = 6;
        internal const int HdClockRows = 6;
        private const int VisibleRows = 6;
        private const float PanelWidth = StandardPanelWidth;
        private const float HeaderHeight = StandardHeaderHeight;
        private const float FooterHeight = StandardFooterHeight;
        private const float PanelHeight = StandardPanelHeight;
        private const float PanelGap = StandardPanelGap;
        private const float CodeWidth = 208;
        private const float TimeX = 24;
        private const float DestinationX = 420;
        private const float GateX = 978;
        private const float StatusX = 1110;
        private const float FontSize = 46;
        private static readonly Color FrameColor = Color.FromArgb(4, 10, 11);
        private static readonly Brush Surface = new SolidBrush(Color.FromArgb(25, 36, 35));
        private static readonly Brush AlternateSurface = new SolidBrush(Color.FromArgb(105, 125, 151));
        private static readonly Brush HdWarm = new SolidBrush(Color.FromArgb(235, 230, 176));
        private readonly Font heading = DisplayFont(31);
        private readonly Font footerText = DisplayFont(30);
        private readonly Font statusFont = DisplayFont(FontSize);
        private int drawingRow;

        private bool PanelEnglish { get { return english && (!nativeLanguage || drawingInternational); } }

        private void DrawHdHeader(Graphics g)
        {
            drawingRow = 0;
            var area = new RectangleF(0, 0, PanelWidth, HeaderHeight);
            using (var background = new LinearGradientBrush(area, Color.FromArgb(72, 83, 78), Color.FromArgb(45, 56, 54), 90))
                g.FillRectangle(background, area);
            using (var border = new Pen(Color.FromArgb(155, 166, 157), 2))
                g.DrawRectangle(border, 3, 3, PanelWidth - 6, HeaderHeight - 7);
            HeaderCellT2(g, "计划", "STD", TimeX, 146);
            HeaderCellT2(g, "航班号", "Flight", 185, 220);
            HeaderCellT2(g, "目的地/经停站", "To/Via", DestinationX, 314);
            HeaderCellT2(g, "共享号", "CodeShare", 750, CodeWidth);
            HeaderCellT2(g, "登机口", "Gate", GateX, 118, true);
            HeaderCellT2(g, "预计/状态", "ETD/Remarks", StatusX, 276, true);
            using (var line = new Pen(Color.FromArgb(173, 87, 66), 3))
                g.DrawLine(line, 0, HeaderHeight - 2, PanelWidth, HeaderHeight - 2);
        }

        private void HeaderCellT2(Graphics g, string chinese, string englishText, float x, float width, bool center = false)
        {
            DrawText(g, PanelEnglish ? englishText : chinese, heading, HdWarm, new RectangleF(x, 0, width, HeaderHeight), center);
        }

        private void DrawRow(Graphics g, BoardRow row, float y, bool inEnglish, long scrollStart)
        {
            // Animated strips use this same alternating row background.
            g.FillRectangle(drawingRow % 2 == 0 ? Surface : AlternateSurface, 0, y, PanelWidth, RowHeight);
            if (row == null) { drawingRow++; return; }
            inEnglish = inEnglish && (!nativeLanguage || drawingInternational);
            if (row.DateHeading.HasValue)
            {
                DrawText(g, (inEnglish ? "Following flights are on " : "以下航班是 ") + row.DateHeading.Value.ToString("yyyy-MM-dd"),
                    yahei, HdWarm, new RectangleF(20,y,PanelWidth-40,RowHeight), true);
                drawingRow++; return;
            }
            var flight = row.Flight;
            DrawText(g, flight.Scheduled.ToString("HH:mm", CultureInfo.InvariantCulture), timeFont, TextColor,
                new RectangleF(TimeX, y, 146, RowHeight));
            DrawText(g, flight.Codes[0].Number, yahei, TextColor, new RectangleF(185, y, 220, RowHeight));
            bool native = nativeLanguage && flight.International;
            string destination = native ? flight.NativeDestination : inEnglish ? flight.EnglishDestination : flight.Destination;
            DrawText(g, destination, yahei, TextColor, new RectangleF(DestinationX,y,314,RowHeight), scroll:scrollStart);
            if (flight.Codes.Length > 1)
                DrawCodes(g, flight.Codes.Skip(1).ToArray(), new RectangleF(750,y,CodeWidth,RowHeight));
            DrawText(g, flight.Gate, yahei, TextColor, new RectangleF(GateX,y,118,RowHeight), true, scrollStart);
            string locale = native ? flight.Locale : inEnglish ? "en" : "zh";
            string status = native && !string.IsNullOrEmpty(flight.StatusKey) ? DestinationNames.Status(locale,flight.StatusKey) : inEnglish ? flight.EnglishStatus : flight.Status;
            var cell = new RectangleF(StatusX, y+10, 276, RowHeight-20);
            string key = flight.StatusKey;
            if (key == "boarding" || key == "boardnow" || key == "lastcall" || key == "cancelled")
                DrawStatusBox(g, status, cell, key, scrollStart);
            else
            {
                if (key == "estimated") status = flight.EstimatedTime;
                DrawText(g, status, statusFont, TextColor, cell, true, scrollStart);
            }
            drawingRow++;
        }

        private void DrawStatusBox(Graphics g, string text, RectangleF cell, string key, long scrollStart)
        {
            Color vivid = key == "cancelled" ? Color.FromArgb(246,25,28) : key == "boarding" ? Color.FromArgb(0,239,0) : Color.FromArgb(255,132,0);
            Color dark = key == "cancelled" ? Color.FromArgb(163,0,5) : key == "boarding" ? Color.FromArgb(0,139,0) : Color.FromArgb(180,70,0);
            using (var brush = new LinearGradientBrush(cell, dark, vivid, 90))
            {
                brush.InterpolationColors = new ColorBlend { Positions=new[]{0f,.08f,.46f,.50f,.90f,1f},
                    Colors=new[]{Color.FromArgb(196,210,203),vivid,vivid,dark,vivid,dark}};
                g.FillRectangle(brush,cell);
            }
            using (var border = new Pen(Color.FromArgb(153,219,196),2))
                g.DrawRectangle(border,cell.X+1,cell.Y+1,cell.Width-2,cell.Height-2);
            // Text belongs to the badge: its full gradient is retained in any scrolling strip.
            var inner=new RectangleF(cell.X+8,cell.Y+3,cell.Width-16,cell.Height-6);
            if (GetTextLayout(g,text,statusFont).Width > inner.Width)
                DrawText(g,text,statusFont,TextColor,inner,scroll:scrollStart);
            else DrawText(g,text,statusFont,TextColor,inner,true);
        }

        private void DrawHdClock(Graphics g) { }

        private void DrawHdFooter(Graphics g, List<BoardRow> rows, int index, bool international, bool showClock)
        {
            float y=PanelHeight-FooterHeight;
            g.FillRectangle(Brushes.Black,0,y,PanelWidth,FooterHeight);
            using (var line=new Pen(Color.FromArgb(181,87,69),3)) g.DrawLine(line,0,y+1,PanelWidth,y+1);
            var flights=rows==null?new BoardRow[0]:rows.Where(r=>r.Flight!=null&&!r.DelayDetail).ToArray();
            string from=flights.Length==0?"--:--":flights[0].Flight.Scheduled.ToString("HH:mm");
            string to=flights.Length==0?"--:--":flights[flights.Length-1].Flight.Scheduled.ToString("HH:mm");
            string range=PanelEnglish?"Schedule period of validity: "+from+" to "+to:"本屏航班计划时间："+from+" 至 "+to;
            DrawText(g,range,footerText,HdWarm,new RectangleF(12,y+3,PanelWidth-170,FooterHeight-3),true);
            string page=index<pageLabels.Count?pageLabels[index]:"";
            if (page.Length > 0)
                DrawText(g,(PanelEnglish?"Page ":"页")+page,heading,HdWarm,new RectangleF(PanelWidth-154,y+3,142,FooterHeight-3),true);
            if (index==0 && offline.Length>0)
                DrawText(g,offline,heading,HdWarm,new RectangleF(15,HeaderHeight,PanelWidth-30,RowHeight),true);
        }

        private void DisposeHdFonts() { heading.Dispose();footerText.Dispose();statusFont.Dispose(); }
    }
}
