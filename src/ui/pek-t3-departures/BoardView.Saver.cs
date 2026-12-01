using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace PekDepartures
{
    internal sealed partial class BoardView
    {
        private const int PageSlideTime = 600;
        private const int MarqueePause = 850;
        private const float MarqueeSpeed = 50f;
        private SaverPage saverPage;
        private SaverPage outgoingPage;
        private SaverPage capturingPage;
        private int capturePanel;
        private long clockMinute = -1;

        private void RetireSaverPage(bool slide, long now)
        {
            if (outgoingPage != null)
                outgoingPage.Dispose();
            outgoingPage = slide ? saverPage : null;
            if (!slide && saverPage != null)
                saverPage.Dispose();
            if (outgoingPage != null)
                outgoingPage.CompositeStrips(now);
            saverPage = null;
        }

        private void DisposeSaverPages()
        {
            if (saverPage != null)
                saverPage.Dispose();
            if (outgoingPage != null)
                outgoingPage.Dispose();
            saverPage = outgoingPage = null;
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            DisposeSaverPages();
            base.OnSizeChanged(e);
        }

        internal void TickSaver(long now)
        {
            if (!Visible || saverPage == null)
                return;
            if (outgoingPage != null)
            {
                foreach (Rectangle rows in saverPage.Rows)
                    Invalidate(rows);
            }
            else
            {
                foreach (SaverStrip strip in saverPage.Strips)
                    if (strip.NeedsPaint(now))
                        Invalidate(strip.Bounds);
            }
            if (clockMinute != ClockMinute())
                Invalidate(saverPage.Clock);
        }

        internal void PrepareSaverSlide()
        {
            if (outgoingPage != null && Width >= 20 && Height >= 20)
                saverPage = BuildSaverPage();
        }

        internal void StartSaverSlide(long now)
        {
            if (outgoingPage != null)
            {
                transitionStart = now;
                Invalidate();
            }
        }

        private void PaintSaver(Graphics target, Rectangle clip, long now)
        {
            target.CompositingMode = CompositingMode.SourceCopy;
            target.InterpolationMode = InterpolationMode.NearestNeighbor;
            target.PixelOffsetMode = PixelOffsetMode.Half;
            if (saverPage == null)
                saverPage = BuildSaverPage();
            if (clockMinute != ClockMinute() && clip.IntersectsWith(saverPage.Clock))
                UpdateSaverClock();
            float progress = (now - transitionStart) / (float)PageSlideTime;
            if (outgoingPage != null && progress >= 1)
            {
                outgoingPage.Dispose();
                outgoingPage = null;
            }

            if (outgoingPage == null)
            {
                Copy(target, saverPage.Image, clip, clip.Location);
                saverPage.DrawStrips(target, clip, now);
                saverPage.DrawSeparators(target, clip);
                return;
            }

            using (var outsideRows = new Region(clip))
            {
                foreach (Rectangle rows in saverPage.Rows)
                    outsideRows.Exclude(rows);
                GraphicsState state = target.Save();
                target.SetClip(outsideRows, CombineMode.Intersect);
                Copy(target, saverPage.Image, clip, clip.Location);
                target.Restore(state);
            }
            saverPage.PrepareSlide(transitionStart);
            float slide = Ease(Math.Max(0, progress));
            foreach (Rectangle row in saverPage.RowBands)
            {
                Rectangle visible = Rectangle.Intersect(row, clip);
                if (visible.IsEmpty)
                    continue;
                int move = (int)Math.Round(row.Height * slide);
                int cut = row.Bottom - move;
                DrawMovingRow(target, outgoingPage, visible, visible.Top, Math.Min(visible.Bottom, cut), move);
                DrawMovingRow(target, saverPage, visible, Math.Max(visible.Top, cut), visible.Bottom, move - row.Height);
            }
            saverPage.DrawSeparators(target, clip);
        }

        private static void DrawMovingRow(Graphics target, SaverPage page, Rectangle visible, int top, int bottom, int dy)
        {
            if (top >= bottom)
                return;
            var source = new Rectangle(visible.X, top + dy, visible.Width, bottom - top);
            Copy(target, page.Image, source, new Point(visible.X, top));
        }

        private static void Copy(Graphics target, Bitmap image, Rectangle source, Point destination)
        {
            if (source.Width > 0 && source.Height > 0)
                target.DrawImage(image, new Rectangle(destination, source.Size), source, GraphicsUnit.Pixel);
        }

        private SaverPage BuildSaverPage()
        {
            var page = new SaverPage(ClientSize);
            long minute = ClockMinute();
            try
            {
                int count = Math.Max(1, panels.Count);
                float width = PanelWidth * count + PanelGap * (count - 1);
                float inset = fullScreen ? 0 : 8;
                page.Scale = Math.Min((Width - inset) / width, (Height - inset) / PanelHeight);
                page.SeparatorImage = new Bitmap(Width, Math.Max(1, (int)Math.Round(1.3f * page.Scale)), PixelFormat.Format32bppPArgb);
                using (var line = Graphics.FromImage(page.SeparatorImage))
                    line.Clear(Color.White);
                float x = (Width - width * page.Scale) / 2f;
                page.Top = (Height - PanelHeight * page.Scale) / 2f;
                page.PanelX = new float[count];
                using (var g = Graphics.FromImage(page.Image))
                {
                    g.Clear(BackColor);
                    ConfigureSaverGraphics(g);
                    capturingPage = page;
                    for (int index = 0; index < count; index++)
                    {
                        capturePanel = index;
                        page.PanelX[index] = x + index * (PanelWidth + PanelGap) * page.Scale;
                        SetPanelTransform(g, page, index);
                        bool last = index == count - 1;
                        DrawPanel(g, index, traffic == Traffic.International || (traffic == Traffic.Both && index == 0), 0);
                        int rows = last ? HdClockRows : VisibleRows;
                        for (int row = 0; row < rows; row++)
                        {
                            page.RowBands.Add(page.Pixels(index, new RectangleF(0, HeaderHeight + row * RowHeight, PanelWidth, RowHeight)));
                            BoardRow item = RowAt(index < panels.Count ? panels[index] : null, row);
                            if (item == null || item.DateHeading.HasValue || item.DelayDetail || item.Flight.DelayReason.Length == 0)
                                page.Separators.Add(page.Pixels(index, new RectangleF(15, HeaderHeight + (row + 1) * RowHeight, PanelWidth - 30, 0)));
                        }
                        page.Rows.Add(Rectangle.Union(page.RowBands[page.RowBands.Count - rows],
                            page.RowBands[page.RowBands.Count - 1]));
                    }
                }
                page.Clock = page.Pixels(count - 1, new RectangleF(0, HeaderHeight + HdClockRows * RowHeight,
                    PanelWidth, PanelHeight - FooterHeight - HeaderHeight - HdClockRows * RowHeight));
                clockMinute = minute;
                return page;
            }
            catch
            {
                page.Dispose();
                throw;
            }
            finally { capturingPage = null; }
        }

        private static void ConfigureSaverGraphics(Graphics g)
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        }

        private static void SetPanelTransform(Graphics g, SaverPage page, int index)
        {
            g.ResetTransform();
            g.TranslateTransform(page.PanelX[index], page.Top);
            g.ScaleTransform(page.Scale, page.Scale);
        }

        private static long ClockMinute()
        {
            return DateTime.UtcNow.Ticks / TimeSpan.TicksPerMinute;
        }

        private void UpdateSaverClock()
        {
            long minute = ClockMinute();
            using (var g = Graphics.FromImage(saverPage.Image))
            {
                ConfigureSaverGraphics(g);
                SetPanelTransform(g, saverPage, saverPage.PanelX.Length - 1);
                DrawHdClock(g);
            }
            clockMinute = minute;
        }

        private void CaptureCodes(FlightCode[] codes, RectangleF cell)
        {
            SaverPage page = capturingPage;
            Rectangle bounds = page.Pixels(capturePanel, cell);
            var strip = new SaverStrip(bounds, codesStart ?? AnimationTime, codes.Length, SeparatorHeight(page));
            page.Strips.Add(strip);
            for (int i = 0; i < codes.Length; i++)
            {
                strip.Images[i] = MakeStrip(bounds.Size, page.Scale, g =>
                    DrawCode(g, codes[i], new RectangleF(0, 0, cell.Width, cell.Height)));
            }
        }

        private void CaptureMarquee(string value, Font font, Brush color, RectangleF cell, float width, long start)
        {
            SaverPage page = capturingPage;
            Rectangle bounds = page.Pixels(capturePanel, cell);
            var strip = new SaverStrip(bounds, start, 1, SeparatorHeight(page));
            strip.Background = page.Image.Clone(bounds, PixelFormat.Format32bppPArgb);
            page.Strips.Add(strip);
            int imageWidth = (int)Math.Ceiling((width + 2) * page.Scale);
            strip.Images[0] = MakeStrip(new Size(imageWidth, bounds.Height), page.Scale,
                g => DrawRun(g, value, font, color, new RectangleF(0, 0, width + 2, cell.Height), 0, width), true);
            strip.Stride = (int)Math.Ceiling((width + 32) * page.Scale);
            strip.Speed = MarqueeSpeed * page.Scale;
        }

        private static int SeparatorHeight(SaverPage page)
        {
            return Math.Max(1, (int)Math.Ceiling(1.6f * page.Scale));
        }

        private static Bitmap MakeStrip(Size size, float scale, Action<Graphics> draw, bool transparent = false)
        {
            var image = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(image))
            {
                if (!transparent) g.FillRectangle(Surface, 0, 0, size.Width, size.Height);
                ConfigureSaverGraphics(g);
                g.ScaleTransform(scale, scale);
                draw(g);
            }
            return image;
        }

        private sealed class SaverPage : IDisposable
        {
            internal readonly Bitmap Image;
            internal Bitmap SeparatorImage;
            internal readonly List<SaverStrip> Strips = new List<SaverStrip>();
            internal readonly List<Rectangle> Rows = new List<Rectangle>();
            internal readonly List<Rectangle> RowBands = new List<Rectangle>();
            internal readonly List<Rectangle> Separators = new List<Rectangle>();
            internal float Scale;
            internal float Top;
            internal float[] PanelX;
            internal Rectangle Clock;
            private bool frozen;

            internal SaverPage(Size size)
            {
                Image = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
            }

            internal Rectangle Pixels(int panel, RectangleF cell)
            {
                return Rectangle.FromLTRB((int)Math.Round(PanelX[panel] + cell.Left * Scale),
                    (int)Math.Round(Top + cell.Top * Scale), (int)Math.Round(PanelX[panel] + cell.Right * Scale),
                    (int)Math.Round(Top + cell.Bottom * Scale));
            }

            internal void PrepareSlide(long time)
            {
                if (frozen)
                    return;
                CompositeStrips(time);
                frozen = true;
            }

            internal void CompositeStrips(long time)
            {
                using (Graphics g = Graphics.FromImage(Image))
                {
                    g.CompositingMode = CompositingMode.SourceCopy;
                    g.InterpolationMode = InterpolationMode.NearestNeighbor;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    DrawStrips(g, new Rectangle(Point.Empty, Image.Size), time);
                }
            }

            internal void DrawSeparators(Graphics g, Rectangle clip)
            {
                var state = g.Save();
                g.SetClip(clip, CombineMode.Intersect);
                // The separator layer stays above every animation. Cached row images contain no lines.
                foreach (Rectangle line in Separators)
                {
                    var band = new Rectangle(line.Left, line.Y - 1, line.Width, SeparatorImage.Height);
                    Rectangle visible = Rectangle.Intersect(band, clip);
                    if (!visible.IsEmpty)
                        Copy(g, SeparatorImage, new Rectangle(visible.X, visible.Y - band.Y, visible.Width, visible.Height), visible.Location);
                }
                g.Restore(state);
            }

            internal void DrawStrips(Graphics target, Rectangle clip, long time)
            {
                foreach (SaverStrip strip in Strips)
                    if (clip.IntersectsWith(strip.Bounds))
                        strip.Draw(target, clip, time);
            }

            public void Dispose()
            {
                Image.Dispose();
                if (SeparatorImage != null) SeparatorImage.Dispose();
                foreach (SaverStrip strip in Strips)
                    strip.Dispose();
            }
        }

        private sealed class SaverStrip : IDisposable
        {
            internal readonly Rectangle Bounds;
            private readonly Rectangle crop;
            internal readonly Bitmap[] Images;
            internal Bitmap Background;
            internal int Stride;
            internal float Speed;
            private readonly long start;
            private int lastImage = -1;
            private int lastShift = -1;

            internal SaverStrip(Rectangle bounds, long start, int count, int separatorHeight)
            {
                Bounds = bounds;
                crop = new Rectangle(bounds.X, bounds.Y, bounds.Width, Math.Max(0, bounds.Height - separatorHeight));
                this.start = start;
                Images = new Bitmap[count];
            }

            private int GetFrame(long now, out int shift)
            {
                long elapsed = Math.Max(0, now - start);
                if (Images.Length > 1)
                {
                    float progress;
                    int current = CodeAt(elapsed, Images.Length, out progress);
                    shift = Math.Min(Bounds.Height - 1, (int)Math.Round(Bounds.Height * Ease(progress)));
                    return current;
                }
                double phase = elapsed % (MarqueePause + Stride * 1000 / Speed);
                shift = (int)Math.Round(Math.Max(0, phase - MarqueePause) * Speed / 1000);
                return 0;
            }

            internal bool NeedsPaint(long now)
            {
                int shift;
                int index = GetFrame(now, out shift);
                return index != lastImage || shift != lastShift;
            }

            internal void Draw(Graphics g, Rectangle clip, long now)
            {
                int shift;
                lastImage = GetFrame(now, out shift);
                lastShift = shift;
                if (Images.Length > 1)
                {
                    DrawImage(g, clip, Images[lastImage], Bounds.X, Bounds.Y - shift);
                    if (shift > 0)
                        DrawImage(g, clip, Images[(lastImage + 1) % Images.Length], Bounds.X, Bounds.Bottom - shift);
                }
                else
                {
                    var backgroundArea = Rectangle.Intersect(clip, crop);
                    Copy(g, Background, new Rectangle(backgroundArea.X - Bounds.X, backgroundArea.Y - Bounds.Y,
                        backgroundArea.Width, backgroundArea.Height), backgroundArea.Location);
                    var state = g.Save();
                    g.CompositingMode = CompositingMode.SourceOver;
                    DrawImage(g, clip, Images[0], Bounds.X - shift, Bounds.Y);
                    if (Stride - shift < Bounds.Width)
                        DrawImage(g, clip, Images[0], Bounds.X + Stride - shift, Bounds.Y);
                    g.Restore(state);
                }
            }

            private void DrawImage(Graphics g, Rectangle clip, Bitmap image, int x, int y)
            {
                Rectangle target = Rectangle.Intersect(Rectangle.Intersect(crop, clip), new Rectangle(x, y, image.Width, image.Height));
                Copy(g, image, new Rectangle(target.X - x, target.Y - y, target.Width, target.Height), target.Location);
            }

            public void Dispose()
            {
                if (Background != null) Background.Dispose();
                foreach (Bitmap image in Images)
                    if (image != null)
                        image.Dispose();
            }
        }
    }
}

