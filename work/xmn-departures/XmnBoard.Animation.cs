using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Linq;
using System.Windows.Forms;

namespace PkxDepartures
{
    internal sealed partial class XmnBoard
    {
        private const double TransitionSeconds = 0.46;
        private readonly Timer animation = new Timer { Interval = 15 };
        private Bitmap transitionOld, transitionNew, backgroundLayer, foregroundLayer;
        private string backgroundKey;
        private int foregroundPage = -1, foregroundPanels;
        private bool foregroundEnglish, foregroundPortrait;
        private XmnFlight[] foregroundFlights;
        private Size foregroundClient;
        private long transitionStarted;

        private float RasterScale
        {
            get { return Math.Max(0.001f, Math.Min((float)ClientSize.Width / CanvasSize.Width, (float)ClientSize.Height / CanvasSize.Height)); }
        }
        private Point RasterOrigin
        {
            get { return new Point((int)Math.Round((ClientSize.Width - CanvasSize.Width * RasterScale) / 2),
                (int)Math.Round((ClientSize.Height - CanvasSize.Height * RasterScale) / 2)); }
        }
        private int RowPixel(int row)
        {
            int top = Portrait ? PortraitTableTop : TableTop;
            int height = Portrait ? PortraitRowHeight : RowHeight;
            return (int)Math.Round(RasterOrigin.Y + (top + row * height) * RasterScale);
        }
        private Rectangle TablePixels
        {
            get { return new Rectangle(RasterOrigin.X, RowPixel(0), Math.Max(1, (int)Math.Round(CanvasSize.Width * RasterScale)),
                Math.Max(1, RowPixel(PageSize) - RowPixel(0))); }
        }
        private double AnimationProgress
        {
            get { return transitionOld == null ? 1 : Math.Min(1, (Stopwatch.GetTimestamp() - transitionStarted) / (double)Stopwatch.Frequency / TransitionSeconds); }
        }
        private void ChangeDisplay(Action change)
        {
            Bitmap outgoing = CaptureRows(true);
            StopTransition();
            change();
            Bitmap incoming;
            try { incoming = CaptureRows(false); }
            catch { outgoing.Dispose(); throw; }
            transitionOld = outgoing;
            transitionNew = incoming;
            transitionStarted = Stopwatch.GetTimestamp();
            nextPage = DateTime.UtcNow.AddSeconds(12);
            UpdateAnimationTimer();
            Invalidate();
        }
        private Bitmap CaptureRows(bool currentAnimation)
        {
            Rectangle table = TablePixels;
            var image = new Bitmap(table.Width, table.Height, PixelFormat.Format32bppPArgb);
            using (var graphics = Graphics.FromImage(image))
            {
                if (!currentAnimation || !DrawTransition(graphics, true))
                {
                    graphics.DrawImageUnscaled(ForegroundLayer(), 0, 0);
                    DrawStatusMarquees(graphics, true);
                }
            }
            return image;
        }
        private Bitmap BackgroundLayer()
        {
            DateTime now = demo ? DemoTime : AirportFeed.BeijingTime();
            string key = string.Join("|", ClientSize, Portrait, Panels, page, PageCount, english, failed, visibleFlights.Length,
                snapshot == null, now.ToString("yyyy-MM-dd HH:mm"), SourceLabel(now), IsStale(now));
            if (backgroundLayer != null && backgroundKey == key) return backgroundLayer;
            if (backgroundLayer != null) backgroundLayer.Dispose();
            backgroundLayer = new Bitmap(Math.Max(1, ClientSize.Width), Math.Max(1, ClientSize.Height), PixelFormat.Format32bppPArgb);
            using (var graphics = Graphics.FromImage(backgroundLayer))
            {
                graphics.Clear(Navy);
                graphics.TranslateTransform(RasterOrigin.X, RasterOrigin.Y);
                graphics.ScaleTransform(RasterScale, RasterScale);
                DrawBackdrop(graphics);
            }
            backgroundKey = key;
            return backgroundLayer;
        }
        private Bitmap ForegroundLayer()
        {
            if (foregroundLayer != null && foregroundClient == ClientSize && foregroundPage == page && foregroundPanels == Panels &&
                foregroundEnglish == english && foregroundPortrait == Portrait && foregroundFlights.SequenceEqual(visibleFlights)) return foregroundLayer;
            if (foregroundLayer != null) foregroundLayer.Dispose();
            DisposeStatuses();
            Rectangle table = TablePixels;
            foregroundLayer = new Bitmap(table.Width, table.Height, PixelFormat.Format32bppPArgb);
            using (var graphics = Graphics.FromImage(foregroundLayer))
            {
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                graphics.TranslateTransform(0, RasterOrigin.Y - table.Top);
                graphics.ScaleTransform(RasterScale, RasterScale);
                int top = Portrait ? PortraitTableTop : TableTop;
                int height = Portrait ? PortraitRowHeight : RowHeight;
                for (int panel = 0; panel < VisiblePanels; panel++)
                {
                    GraphicsState state = graphics.Save();
                    if (Portrait) graphics.TranslateTransform(panel * 548, 0);
                    int row = 0;
                    foreach (var flight in visibleFlights.Skip((page * VisiblePanels + panel) * PageSize).Take(PageSize))
                        DrawClippedRow(graphics, flight, top + row++ * height, Portrait);
                    graphics.Restore(state);
                }
            }
            foregroundPage = page; foregroundPanels = Panels; foregroundEnglish = english;
            foregroundPortrait = Portrait; foregroundFlights = visibleFlights; foregroundClient = ClientSize;
            UpdateAnimationTimer();
            return foregroundLayer;
        }
        private bool DrawTransition(Graphics g) { return DrawTransition(g, false); }
        private bool DrawTransition(Graphics g, bool local)
        {
            if (transitionOld == null) return false;
            Rectangle table = TablePixels;
            float position = (float)AnimationProgress;
            float eased = position * position * (3 - 2 * position);
            GraphicsState state = g.Save();
            g.CompositingMode = CompositingMode.SourceOver;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            int x = local ? 0 : table.Left;
            int y = local ? 0 : table.Top;
            // Faces use exact monitor pixels: copy cropped strips without rescaling or redrawing text.
            for (int row = 0; row < PageSize; row++)
            {
                int top = RowPixel(row) - table.Top;
                int height = RowPixel(row + 1) - RowPixel(row);
                int move = (int)Math.Round(height * eased);
                CopyStrip(g, transitionOld, new Rectangle(0, top + move, table.Width, height - move), new Point(x, y + top));
                CopyStrip(g, transitionNew, new Rectangle(0, top, table.Width, move), new Point(x, y + top + height - move));
            }
            g.Restore(state);
            return true;
        }
        private static void CopyStrip(Graphics g, Bitmap image, Rectangle source, Point target)
        {
            if (source.Height > 0) g.DrawImage(image, new Rectangle(target, source.Size), source, GraphicsUnit.Pixel);
        }
        private void DrawClippedRow(Graphics g, XmnFlight flight, int y, bool portraitRow)
        {
            GraphicsState state = g.Save();
            g.SetClip(new Rectangle(0, y, portraitRow ? 540 : 1600, portraitRow ? PortraitRowHeight : RowHeight), CombineMode.Intersect);
            if (portraitRow) DrawPortraitRow(g, flight, y);
            else DrawRow(g, flight, y);
            g.Restore(state);
        }
        private void DrawSeparatorOverlay(Graphics g)
        {
            GraphicsState state = g.Save();
            g.CompositingMode = CompositingMode.SourceCopy;
            g.SmoothingMode = SmoothingMode.None;
            g.PixelOffsetMode = PixelOffsetMode.None;
            using (var brush = new SolidBrush(Portrait ? Color.FromArgb(60, 91, 132) : Color.FromArgb(39, 50, 96)))
                for (int panel = 0; panel < VisiblePanels; panel++)
                    for (int row = 0; row <= PageSize; row++)
                    {
                        int left = RasterOrigin.X + (int)Math.Round((Portrait ? panel * 548 : 0) * RasterScale);
                        int right = RasterOrigin.X + (int)Math.Round(((Portrait ? panel * 548 : 0) + (Portrait ? 540 : 1600)) * RasterScale);
                        g.FillRectangle(brush, left, RowPixel(row) - 1, right - left, 1);
                    }
            g.Restore(state);
        }
        protected override void OnSizeChanged(EventArgs e)
        {
            if (animation != null) StopTransition();
            DisposeLayers();
            base.OnSizeChanged(e);
        }
        private void StopTransition()
        {
            if (transitionOld != null) transitionOld.Dispose();
            if (transitionNew != null) transitionNew.Dispose();
            transitionOld = transitionNew = null;
            UpdateAnimationTimer();
        }
        private void DisposeLayers()
        {
            if (backgroundLayer != null) backgroundLayer.Dispose();
            if (foregroundLayer != null) foregroundLayer.Dispose();
            backgroundLayer = foregroundLayer = null;
            DisposeStatuses();
            if (animation != null) UpdateAnimationTimer();
        }
        private void InvalidateTable()
        {
            Rectangle bounds = TablePixels;
            bounds.Inflate(0, 1);
            Invalidate(bounds);
        }
    }
}
