using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
#if PKX_HD
using System.Linq;
#endif
using System.Windows.Forms;

namespace PkxDepartures
{
    internal sealed partial class BoardView : Control
    {
#if !PKX_HD
        private const float PanelWidth = StandardPanelWidth;
        private const float HeaderHeight = StandardHeaderHeight;
        private const float FooterHeight = StandardFooterHeight;
        private const float PanelGap = StandardPanelGap;
        private const float PanelHeight = StandardPanelHeight;
        private const float CodeWidth = 136f;
        private const float TimeX = 151f;
        private const float TimeYOffset = 0f;
        private const float DestinationX = 248f;
        private const float TimeWidth = DestinationX - TimeX - 4f;
        private const float GateX = 431f;
        private const float StatusX = 502f;
        private const int VisibleRows = DepartureBoard.RowsPerPage;
        private const float FontSize = 21f;
        private static readonly Color FrameColor = Color.FromArgb(7, 9, 16);
        private static readonly Brush Header = new SolidBrush(Color.FromArgb(46, 66, 112));
        private static readonly Brush LogoPlaceholder = Header;
        private static readonly Brush Surface = new SolidBrush(Color.FromArgb(7, 11, 22));
        private static readonly Brush HeaderColor = new SolidBrush(Color.FromArgb(225, 235, 248));
        private static readonly Brush DomesticBar = new SolidBrush(Color.FromArgb(7, 95, 188));
        private static readonly Brush InternationalBar = new SolidBrush(Color.FromArgb(176, 75, 20));
        private static readonly Brush Amber = new SolidBrush(Color.FromArgb(255, 180, 119));
        private static readonly Pen Separator = new Pen(Color.FromArgb(79, 99, 131));
#endif
        private const float StandardPanelWidth = (StandardPanelHeight * 16f / 9f - 2 * StandardPanelGap) / 3f;
        private const float StandardHeaderHeight = 90f;
        private const float StandardFooterHeight = 56f;
        private const float StandardPanelGap = 9f;
        private const float StandardPanelHeight = 920f * 16f / 9f;
        private const float RowHeight = (StandardPanelHeight - StandardHeaderHeight - StandardFooterHeight) / DepartureBoard.RowsPerPage;
        private const float CodeX = 10f;
        private const float CodeTextInset = 58f;
        private const float DestinationRightGap = 22f;
        private const int OperatingTime = 5000;
        private const int CodeshareTime = 4000;
        private const int CodeSlideTime = 360;
        private const int AllianceBlinkTime = 2000;
#if PKX_HD
        private const int OperatingSlot = OperatingTime + CodeSlideTime;
        private const int CodeshareSlot = CodeshareTime + CodeSlideTime;
#else
        private const int OperatingSlot = OperatingTime;
        private const int CodeshareSlot = CodeshareTime;
#endif
        private static readonly Brush Frame = new SolidBrush(FrameColor);
        private static readonly Brush TextColor = new SolidBrush(Color.FromArgb(241, 245, 252));
        private static readonly Brush PaleYellow = new SolidBrush(Color.FromArgb(255, 229, 155));
        private const float AirlineMarkSize = 44f;
        private const float LatinFontSize = 44f;
        private readonly Font yahei = EmbeddedFont("SourceHanCNMedium", FontSize);
        private readonly Font arial = EmbeddedFont("HelveticaNeue", LatinFontSize);
#if !PKX_HD
        private readonly Font headerChinese = EmbeddedFont("SourceHanCNMedium", FontSize - 2);
        private readonly Font headerEnglish = EmbeddedFont("HelveticaNeue", FontSize - 2);
#endif
        private readonly Font timeFont = EmbeddedFont("HelveticaNeue", LatinFontSize);
        private readonly StringFormat format = new StringFormat(StringFormat.GenericTypographic)
        {
            LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip
        };
        private readonly Dictionary<Tuple<string, Font>, float> widths = new Dictionary<Tuple<string, Font>, float>();
        private readonly Dictionary<Tuple<string, Font>, RectangleF> inkBounds = new Dictionary<Tuple<string, Font>, RectangleF>();
        private readonly Dictionary<Tuple<string, Font>, GraphicsPath> outlines = new Dictionary<Tuple<string, Font>, GraphicsPath>();
        private readonly Dictionary<string, Image> logos = new Dictionary<string, Image>();
        private readonly Dictionary<Tuple<string,int,int>,Bitmap> scaledLogos = new Dictionary<Tuple<string,int,int>,Bitmap>();
#if PKX_SAVER
        private static readonly Stopwatch AnimationClock = Stopwatch.StartNew();
        internal static long AnimationTime { get { return AnimationClock.ElapsedMilliseconds; } }
#else
        private readonly Stopwatch animationClock = Stopwatch.StartNew();
        private long AnimationTime { get { return animationClock.ElapsedMilliseconds; } }
#endif
#if !PKX_SAVER
        private readonly Timer animation = new Timer { Interval = 15 };
#endif
        private List<List<BoardRow>> panels = new List<List<BoardRow>>();
        private List<string> pageLabels = new List<string>();
        private bool english;
        private bool nativeLanguage;
        private bool drawingInternational;
        private bool fullScreen;
#if !PKX_SAVER
        private List<List<BoardRow>> previous;
        private bool previousEnglish;
        private long previousTextStart;
        private long frame;
        private bool animated;
#endif
        private Traffic traffic;
        private long transitionStart;
        private long textStart;
        private long? codesStart;
        private string notice = "正在读取白云机场 T3航班…";
        private string offline = "";

        public BoardView()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = FrameColor;
            AccessibleName = "广州白云国际机场 T3出港航班显示屏";
            TabStop = false;
#if !PKX_SAVER
            animation.Tick += (sender, args) => Invalidate();
#endif
        }

        public static float AspectForPanels(int count)
        {
            return (count * PanelWidth + (count - 1) * PanelGap) / PanelHeight;
        }

        public void ShowPages(List<List<BoardRow>> next, List<string> labels, Traffic mode, bool inEnglish,
            bool expanded, bool slide, string message, string offlineMessage
#if PKX_SAVER
            , long now, BoardView primary
#endif
            , bool inNative = false
            )
        {
#if !PKX_SAVER
            long now = AnimationTime;
#else
            if (!slide && traffic == mode && english == inEnglish && nativeLanguage == inNative && fullScreen == expanded &&
                notice == message && offline == offlineMessage && panels.SequenceEqual(next) && pageLabels.SequenceEqual(labels))
            {
                panels = next;
                pageLabels = labels;
                return;
            }
            bool compatible = next.Count == panels.Count && panels.Count > 0 && fullScreen == expanded;
            if(slide && compatible && saverPage == null && Width >= 20 && Height >= 20)
                saverPage = BuildSaverPage();
            bool keepSlide = !slide && compatible && traffic == mode && english == inEnglish && nativeLanguage == inNative &&
                outgoingPage != null && now-transitionStart < PageSlideTime;
            if(keepSlide) { if(saverPage!=null)saverPage.Dispose(); saverPage=null; }
            else RetireSaverPage(slide && compatible, now);
#endif
            if (slide && next.Count == panels.Count && panels.Count > 0)
            {
#if !PKX_SAVER
                previous = panels;
                previousEnglish = english;
                previousTextStart = textStart;
#endif
                transitionStart = now;
            }
#if !PKX_SAVER
            else
                previous = null;
#endif

            if (widths.Count > 4096)
            {
                widths.Clear();
                inkBounds.Clear();
                ClearScripts();
                ClearGlyphs();
                foreach(var path in outlines.Values) path.Dispose(); outlines.Clear();
            }
#if PKX_HD
            if (message.Length == 0 && (slide || !codesStart.HasValue || english != inEnglish || nativeLanguage != inNative || panels.Count != next.Count || traffic != mode ||
                !pageLabels.SequenceEqual(labels)))
                codesStart = now;
#else
            if (!codesStart.HasValue && message.Length == 0)
                codesStart = now;
#endif
#if PKX_SAVER
            if (primary != this)
            {
                codesStart = primary.codesStart;
                now = primary.textStart;
            }
#endif
            panels = next;
            pageLabels = labels;
            english = inEnglish;
            nativeLanguage = inNative;
            fullScreen = expanded;
            traffic = mode;
            notice = message;
            offline = offlineMessage;
            textStart = now;
#if PKX_SAVER
            Invalidate();
#else
            Invalidate();
#endif
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (Width < 20 || Height < 20)
                return;
#if PKX_SAVER
            PaintSaver(e.Graphics, e.ClipRectangle, AnimationTime);
            DrawCanLineOverlay(e.Graphics);
#else
            frame = AnimationTime;
            float progress = (frame - transitionStart) / 600f;
            if (progress >= 1f)
                previous = null;
            animated = previous != null;
            float slide = animated ? Ease(progress) : 0;
            int count = Math.Max(1, panels.Count);
            float width = PanelWidth * count + PanelGap * (count - 1);
            float inset = fullScreen ? 0f : 8f;
            float scale = Math.Min((Width - inset) / width, (Height - inset) / PanelHeight);
            Graphics g = e.Graphics;
            g.TranslateTransform((Width - width * scale) / 2f, (Height - PanelHeight * scale) / 2f);
            g.ScaleTransform(scale, scale);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            for (int index = 0; index < count; index++)
            {
                GraphicsState state = g.Save();
                g.TranslateTransform(index * (PanelWidth + PanelGap), 0);
                bool international = traffic == Traffic.International || (traffic == Traffic.Both && index == 0);
                DrawPanel(g, index, international, slide);
                g.Restore(state);
            }
            animation.Enabled = animated && Visible;
#endif
        }

        private void DrawPanel(Graphics g, int index, bool international, float slide)
        {
            drawingInternational = international;
            List<BoardRow> rows = index < panels.Count ? panels[index] : null;
#if !PKX_SAVER
            List<BoardRow> oldRows = previous != null ? previous[index] : null;
#endif
            g.FillRectangle(Frame, 0, 0, PanelWidth, PanelHeight);
#if PKX_HD
            bool showClock = false;
            DrawHdHeader(g);
            int visibleRows = showClock ? HdClockRows : VisibleRows;
#else
            g.FillRectangle(Header, 0, 0, PanelWidth, HeaderHeight);
            HeaderCell(g, "航班号", "FLIGHT", 29, 126);
            HeaderCell(g, "计划时间", "SCHED", TimeX, DestinationX - TimeX);
            HeaderCell(g, "目的 / 经停地", "TO / VIA", DestinationX, GateX - DestinationX);
            HeaderCell(g, "登机口", "GATE", GateX, StatusX - GateX);
            HeaderCell(g, "航班状态", "STATUS", StatusX, PanelWidth - StatusX - 6);
            int visibleRows = VisibleRows;
#endif

            for (int row = 0; row < visibleRows; row++)
            {
                float y = HeaderHeight + row * RowHeight;
                BoardRow current = RowAt(rows, row);
#if PKX_SAVER
                DrawRow(g, current, y, english, textStart);
#else
                if (previous == null)
                    DrawRow(g, current, y, english, textStart);
                else
                {
                    GraphicsState state = g.Save();
                    g.SetClip(new RectangleF(0, y, PanelWidth, RowHeight), CombineMode.Intersect);
                    DrawRow(g, RowAt(oldRows, row), y - slide * RowHeight, previousEnglish, previousTextStart);
                    DrawRow(g, current, y + (1 - slide) * RowHeight, english, textStart);
                    g.Restore(state);
                }
#endif
            }
#if PKX_HD

            if (showClock)
                DrawHdClock(g);
            DrawHdFooter(g, rows, index, international, showClock);
            if (index == 0 && notice.Length > 0)
                DrawText(g, notice, yahei, HdWarm, new RectangleF(8, HeaderHeight + 2 * RowHeight,
                    PanelWidth - 16, RowHeight), true);
#else
            float footerY = PanelHeight - FooterHeight;
            g.FillRectangle(international ? InternationalBar : DomesticBar, 0, footerY, PanelWidth, FooterHeight);
            float pageWidth = english ? 130f : 86f;
            float titleWidth = PanelWidth - pageWidth - 16;
            if (index == 0 && offline.Length > 0)
                DrawText(g, offline, yahei, Amber, new RectangleF(8, footerY, titleWidth, FooterHeight), true);
            else if (english && !international)
            {
                DrawText(g, "Beijing Daxing International Airport", yahei, TextColor,
                    new RectangleF(8, footerY + 3, titleWidth, 26), true);
                DrawText(g, "(Domestic Departures)", yahei, TextColor,
                    new RectangleF(8, footerY + 29, titleWidth, 26), true);
            }
            else
            {
                string category = international ? (english ? "International / HK / Macao / Taiwan" : "国际／港澳台出发") :
                    "广州白云国际机场 T3（国内出发）";
                DrawText(g, category, yahei, TextColor, new RectangleF(8, footerY, titleWidth, FooterHeight), true);
            }
            if (index < pageLabels.Count && pageLabels[index].Length > 0)
                DrawText(g, (english ? "Page " : "页") + pageLabels[index], yahei, TextColor,
                    new RectangleF(PanelWidth - pageWidth - 6, footerY, pageWidth, FooterHeight), true);

            if (index == 0 && notice.Length > 0)
                DrawText(g, notice, yahei, TextColor,
                    new RectangleF(14, PanelHeight / 2 - 22, PanelWidth - 28, 44), true);
#endif
        }

        private static BoardRow RowAt(List<BoardRow> rows, int index)
        {
            return rows != null && index < rows.Count ? rows[index] : null;
        }

#if !PKX_HD
        private void HeaderCell(Graphics g, string chinese, string englishLabel, float x, float width)
        {
            DrawText(g, chinese, headerChinese, HeaderColor, new RectangleF(x, 5, width, 27));
            DrawText(g, englishLabel, headerEnglish, HeaderColor, new RectangleF(x, 32, width, 27));
        }
#endif

        private void DrawRow(Graphics g, BoardRow row, float y, bool inEnglish, long scrollStart)
        {
            inEnglish = inEnglish && (!nativeLanguage || drawingInternational);
            g.FillRectangle(Surface, 0, y, PanelWidth, RowHeight);
#if PKX_HD

            if (row == null)
                return;
#else
            if (row == null)
                return;
            g.DrawLine(Separator, 8, y + RowHeight - 1, PanelWidth - 8, y + RowHeight - 1);
#endif
            if (row.DateHeading.HasValue)
            {
                string date = row.DateHeading.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                DrawText(g, (inEnglish ? "Following flights are on " : "以下航班是 ") + date, inEnglish ? arial : yahei, PaleYellow,
                    new RectangleF(8, y, PanelWidth - 16, RowHeight), true);
                return;
            }
            Departure flight = row.Flight;
            var codeCell = new RectangleF(CodeX, y, CodeWidth, RowHeight);
            Brush rowColor = RowTextColor(flight);
            DrawCodes(g, flight.Codes, codeCell, rowColor);
            DrawText(g, flight.Scheduled.ToString("HH:mm", CultureInfo.InvariantCulture), timeFont, rowColor,
                new RectangleF(TimeX, y + TimeYOffset, TimeWidth, RowHeight), true);
            string destination = nativeLanguage && flight.International ? flight.NativeDestination : inEnglish ? flight.EnglishDestination : flight.Destination;
            DrawText(g, destination,
                TextFont(destination), rowColor,
                new RectangleF(DestinationX, y, GateX - DestinationX - DestinationRightGap, RowHeight), centered: true, scroll: scrollStart);
            DrawCanGateAndStatus(g, flight, y, inEnglish, scrollStart);
        }
        private void DrawCodes(Graphics g, FlightCode[] codes, RectangleF cell, Brush color)
        {
            if (codes == null || codes.Length == 0) return;
            if (codes.Length == 1)
            {
                DrawBlinkingAirlineMark(g, codes[0], cell);
                DrawFlightNumber(g, codes[0].Number, color,
                    new RectangleF(cell.X + CodeTextInset, cell.Y, cell.Width - CodeTextInset, cell.Height));
                return;
            }
#if PKX_SAVER
            CaptureCodes(codes, cell, color);
#else
            animated = true;
            float progress;
            int current = CodeAt(Math.Max(0, frame - (codesStart ?? frame)), codes.Length, out progress);
            var saved = g.Save(); g.SetClip(cell, CombineMode.Intersect);
            cell.Y -= cell.Height * Ease(progress);
            DrawSharedFrame(g, codes, current, cell, color);
            if (progress > 0)
            {
                cell.Y += cell.Height;
                DrawSharedFrame(g, codes, (current + 1) % codes.Length, cell, color);
            }
            g.Restore(saved);
#endif
        }

        private void DrawSharedFrame(Graphics g, FlightCode[] codes, int index, RectangleF cell, Brush color)
        {
            FlightCode code = codes[index];
            long elapsed=Math.Max(0,AnimationTime-(codesStart??AnimationTime));
            float progress;int current=CodeAt(elapsed,codes.Length,out progress);
            string alliance=AirlineAlliances.For(code.Airline);
            FlightCode mark=index==current && alliance!=null && ShowCodeAlliance(elapsed,codes.Length)
                ?new FlightCode{Airline="@"+alliance,Number=""}:code;
            DrawAirlineMark(g,mark,cell);
            DrawFlightNumber(g, code.Number, color,
                new RectangleF(cell.X + CodeTextInset, cell.Y, cell.Width - CodeTextInset, cell.Height));
        }
        internal static int CodeAt(long elapsed, int count, out float progress)
        {
            long cycle = OperatingSlot + (count - 1L) * CodeshareSlot;
            long position = elapsed % cycle;
            int current = position < OperatingSlot ? 0 : 1 + (int)((position - OperatingSlot) / CodeshareSlot);
            long remaining = current == 0 ? OperatingSlot - position : CodeshareSlot - (position - OperatingSlot) % CodeshareSlot;
            progress = Math.Max(0f, (CodeSlideTime - remaining) / (float)CodeSlideTime);
            return current;
        }

        internal static bool ShowCodeAlliance(long elapsed,int count)
        {
            elapsed=Math.Max(0,elapsed);
            if(count<=1)return elapsed/AllianceBlinkTime%2==1;
            long position=elapsed%CodeCycleMilliseconds(count);
            if(position<OperatingSlot)return position/AllianceBlinkTime%2==1;
            long local=(position-OperatingSlot)%CodeshareSlot;
            return local>=AllianceBlinkTime;
        }
        internal static long CodeCycleMilliseconds(int count)
        {
            return count<=1?OperatingTime:OperatingSlot+(count-1L)*CodeshareSlot;
        }
        internal static double PageHoldMilliseconds(int count)
        {
            return Math.Max(12000,CodeCycleMilliseconds(count)+PageSlideTime);
        }

        private void DrawBlinkingAirlineMark(Graphics g, FlightCode code, RectangleF cell)
        {
            string alliance=AirlineAlliances.For(code.Airline);
#if PKX_SAVER
            if(alliance!=null && capturingPage!=null){CaptureBlinkingMark(code,alliance,cell);return;}
#endif
            long elapsed=Math.Max(0,AnimationTime-(codesStart??AnimationTime));
            if(alliance!=null && elapsed/AllianceBlinkTime%2==1)code=new FlightCode{Airline="@"+alliance,Number=""};
            DrawAirlineMark(g,code,cell);
        }
        private void DrawAirlineMark(Graphics g, FlightCode code, RectangleF cell)
        {
            Image logo;
            if (!logos.TryGetValue(code.Airline, out logo))
            {
                using (var stream = code.Airline.StartsWith("@",StringComparison.Ordinal)?typeof(BoardView).Assembly.GetManifestResourceStream("Can.Alliance."+code.Airline.Substring(1)+".png"):
                    typeof(BoardView).Assembly.GetManifestResourceStream("Can.Symbol." + code.Airline + ".png") ?? typeof(BoardView).Assembly.GetManifestResourceStream("Pkx.Logo." + code.Airline + ".png"))
                {
                    if (stream != null)
                        using (var source = Image.FromStream(stream))
                            logo = new Bitmap(source);
                }
                logos[code.Airline] = logo;
            }
#if PKX_HD
            var mark = new RectangleF(cell.X, cell.Y + (cell.Height - AirlineMarkSize) / 2, AirlineMarkSize, AirlineMarkSize);
#else
            var mark = new RectangleF(cell.X, cell.Y + 10, 29, 24);
#endif
            var shared = logo == null ? AirportBoards.AirlineLogos.Mark(code.Airline) :
                AirportBoards.AirlineLogos.PreferredMark(code.Airline);
            if (shared != null)
                AirportBoards.AirlineLogos.Draw(g, shared, mark);
            else if (logo != null)
            {
                RectangleF source;
                using(var clean=typeof(BoardView).Assembly.GetManifestResourceStream("Can.Symbol."+code.Airline+".png"))
                    source = clean==null ? LogoSymbol(code.Airline,logo.Size) : new RectangleF(0,0,logo.Width,logo.Height);
                float scale = Math.Min(mark.Width / source.Width, mark.Height / source.Height);
                float width = source.Width * scale;
                float height = source.Height * scale;
                var target = new RectangleF(mark.X + (mark.Width - width) / 2, mark.Y + (mark.Height - height) / 2, width, height);
                
                // Decode/downsample the supplied large images once per displayed size, not once per row/page.
                using(var matrix=g.Transform)
                {
                    var elements=matrix.Elements;
                    int pixelsWide=Math.Max(1,(int)Math.Ceiling(target.Width*Math.Abs(elements[0])));
                    int pixelsHigh=Math.Max(1,(int)Math.Ceiling(target.Height*Math.Abs(elements[3])));
                    var key=Tuple.Create(code.Airline,pixelsWide,pixelsHigh);
                    Bitmap scaled;
                    if(!scaledLogos.TryGetValue(key,out scaled))
                    {
                        scaled=new Bitmap(pixelsWide,pixelsHigh,System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                        using(var paint=Graphics.FromImage(scaled))
                        {
                            paint.Clear(Color.Transparent);
                            paint.InterpolationMode=InterpolationMode.HighQualityBicubic;
                            paint.DrawImage(logo,new Rectangle(0,0,pixelsWide,pixelsHigh),source,GraphicsUnit.Pixel);
                        }
                        scaledLogos[key]=scaled;
                    }
                    g.DrawImage(scaled,target,new RectangleF(0,0,scaled.Width,scaled.Height),GraphicsUnit.Pixel);
                }
            }
            else
            {
                g.FillRectangle(LogoPlaceholder, mark);
                DrawText(g, code.Airline, arial, TextColor, mark, true);
            }

        }
        private static RectangleF LogoSymbol(string airline, Size size)
        {
            // These source files combine the symbol and the airline wordmark.
            if (airline == "SV")
                return new RectangleF(0, size.Height * 0.14f, size.Width * 0.34f, size.Height * 0.72f);
            if (airline == "MR")
                return new RectangleF(0, size.Height * 0.32f, size.Width * 0.18f, size.Height * 0.36f);
            if (airline == "VN")
            {
                float side = Math.Min(size.Width, size.Height) * 0.34f;
                return new RectangleF(size.Width * 0.42f - side / 2, size.Height * 0.37f - side / 2, side, side);
            }
            if (airline == "JL")
                return new RectangleF(size.Width * 0.20f, size.Height * 0.07f, size.Width * 0.60f, size.Height * 0.61f);
            if (airline == "QR")
                return new RectangleF(size.Width * 0.25f, 0, size.Width * 0.65f, size.Height * 0.58f);
            if (airline == "AK")
            {
                float side = size.Height;
                return new RectangleF((size.Width - side) / 2, 0, side, side);
            }
            if (airline == "FV")
                return new RectangleF(size.Width * 0.19f, size.Height * 0.27f, size.Width * 0.62f, size.Height * 0.49f);
            return new RectangleF(0, 0, size.Width, size.Height);
        }

        private void DrawFlightNumber(Graphics g, string value, Brush color, RectangleF cell)
        {
            float width = MeasureInk(value, arial).Width + 2;
            if(width <= cell.Width) { DrawText(g, value, arial, color, cell); return; }
            // Rare longer codes keep their full height and fit within the flight column.
            var state = g.Save();
            g.SetClip(cell, CombineMode.Intersect);
            g.TranslateTransform(cell.X, cell.Y);
            g.ScaleTransform(cell.Width / width, 1);
            DrawText(g, value, arial, color, new RectangleF(0, 0, width, cell.Height));
            g.Restore(state);
        }

        private Font TextFont(string value)
        {
            foreach(char c in value)
                if(c >= '\u2e80' && c <= '\u9fff') return yahei;
            return arial;
        }

        private void DrawText(Graphics g, string value, Font font, Brush color, RectangleF cell, bool centered = false, long? scroll = null)
        {
            if (string.IsNullOrEmpty(value))
                return;
            var key = Tuple.Create(value, font);
            float width;
            if (!widths.TryGetValue(key, out width))
                widths[key] = width = ScriptFamily(value)==null ? MeasureInk(value, font).Width + 2 : GetScriptLayout(g,value,font).Width;
            if (width > cell.Width && scroll.HasValue)
            {
#if PKX_SAVER
                CaptureMarquee(value, font, color, cell, width, scroll.Value);
#else
                GraphicsState state = g.Save();
                g.SetClip(cell, CombineMode.Intersect);
                animated = true;
                float stride = width + 32;
                const float speed = 50f;
                double phase = (frame - scroll.Value) % (850 + stride * 1000 / speed);
                float shift = (float)Math.Max(0, phase - 850) * speed / 1000;
                DrawRun(g, value, font, color, cell, cell.X - shift, width);
                if (stride - shift < cell.Width)
                    DrawRun(g, value, font, color, cell, cell.X - shift + stride, width);
                g.Restore(state);
#endif
            }
            else
            {
                GraphicsState state = g.Save();
                g.SetClip(cell, CombineMode.Intersect);
                DrawRun(g, value, font, color, cell, cell.X + (centered ? Math.Max(0, cell.Width - width) / 2 : 0), width);
                g.Restore(state);
            }
        }

        private void DrawRun(Graphics g, string value, Font font, Brush color, RectangleF cell, float x, float width)
        {
            if(DrawScript(g,value,font,color,cell,x))return;
            using (var aligned = (StringFormat)format.Clone())
            {
                aligned.LineAlignment = StringAlignment.Near;
                RectangleF ink = MeasureInk(value, font);
                float y = cell.Y + (cell.Height - ink.Height) / 2f - ink.Y;
                                GraphicsState state = g.Save();
                g.TranslateTransform(x - ink.X, y);
                g.FillPath(color, outlines[Tuple.Create(value, font)]);
                g.Restore(state);
            }
        }

        private RectangleF MeasureInk(string value, Font font)
        {
            var key = Tuple.Create(value, font);
            RectangleF ink;
            if (!inkBounds.TryGetValue(key, out ink))
            {
                float advance;
                using (var path = TrackedOutline(value,font,false,out advance))
                {
                    outlines[key] = (GraphicsPath)path.Clone();
                    inkBounds[key] = ink = path.GetBounds();
                }
            }
            return ink;
        }

        private static float Ease(float progress)
        {
            return progress * progress * (3 - 2 * progress);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
#if PKX_SAVER
                DisposeSaverPages();
                ClearLogoFrames();
#else
                animation.Dispose();
#endif
                foreach(var path in outlines.Values) path.Dispose(); outlines.Clear();
                ClearGlyphs();
                format.Dispose();
                DisposeScripts();
                foreach(var image in scaledLogos.Values)image.Dispose();scaledLogos.Clear();
                foreach (Image logo in logos.Values)
                    if (logo != null)
                        logo.Dispose();
                foreach (Font font in new[] { yahei, arial, timeFont })
                    font.Dispose();
#if PKX_HD
                DisposeHdFonts();
#else
                headerChinese.Dispose();
                headerEnglish.Dispose();
#endif
            }
            base.Dispose(disposing);
        }
    }
}













