using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace PkxDepartures
{
    internal sealed partial class XmnBoard
    {
        private sealed class StatusMarquee : IDisposable
        {
            internal Rectangle Bounds;
            internal Bitmap Text;
            internal string Value;
            internal int Gap;
            internal long Started;
            public void Dispose() { Text.Dispose(); }
        }

        private readonly List<StatusMarquee> statusMarquees = new List<StatusMarquee>();
        private const double StatusPauseSeconds = 0.9;
        private const double StatusPixelsPerSecond = 38;

        private void DrawStatusText(Graphics g, string value, Font font, Color color, RectangleF cell,
            StringAlignment alignment, float embolden, float minWidthScale = 1)
        {
            if (!english || string.IsNullOrEmpty(value))
            {
                WriteOutline(g, value, font, color, cell, alignment, embolden, minWidthScale);
                return;
            }
            using (var path = new GraphicsPath(FillMode.Winding))
            {
                // Measure and rasterise the complete text, without ellipsis or horizontal compression.
                path.AddString(value, font.FontFamily, (int)font.Style, font.Size, PointF.Empty, StringFormat.GenericTypographic);
                RectangleF ink = path.GetBounds();
                if (ink.Width + embolden <= cell.Width)
                {
                    WriteOutline(g, value, font, color, cell, alignment, embolden, minWidthScale);
                    return;
                }
                PointF[] corners = { new PointF(cell.Left, cell.Top), new PointF(cell.Right, cell.Bottom) };
                using (var transform = g.Transform) transform.TransformPoints(corners);
                var bounds = Rectangle.FromLTRB((int)Math.Round(corners[0].X), (int)Math.Round(corners[0].Y),
                    (int)Math.Round(corners[1].X), (int)Math.Round(corners[1].Y));
                if (bounds.Width <= 0 || bounds.Height <= 0) return;
                float padding = embolden / 2 + 1;
                var text = new Bitmap(Math.Max(1, (int)Math.Ceiling((ink.Width + 2 * padding) * RasterScale)),
                    bounds.Height, PixelFormat.Format32bppPArgb);
                using (var graphics = Graphics.FromImage(text))
                using (var brush = new SolidBrush(color))
                {
                    graphics.SmoothingMode = SmoothingMode.AntiAlias;
                    graphics.ScaleTransform(RasterScale, RasterScale);
                    graphics.TranslateTransform(padding - ink.Left, (cell.Height - ink.Height) / 2 - ink.Top);
                    graphics.FillPath(brush, path);
                    if (embolden > 0)
                        using (var pen = new Pen(color, embolden) { LineJoin = LineJoin.Round }) graphics.DrawPath(pen, path);
                }
                statusMarquees.Add(new StatusMarquee { Bounds = bounds, Text = text, Value = value,
                    Gap = Math.Max(1, (int)Math.Round(32 * RasterScale)), Started = Stopwatch.GetTimestamp() });
            }
        }

        private void DrawStatusMarquees(Graphics g, bool local)
        {
            int dx = local ? 0 : TablePixels.Left;
            int dy = local ? 0 : TablePixels.Top;
            foreach (var marquee in statusMarquees)
            {
                Rectangle bounds = marquee.Bounds;
                bounds.Offset(dx, dy);
                if (!g.VisibleClipBounds.IntersectsWith(bounds)) continue;
                double elapsed = (Stopwatch.GetTimestamp() - marquee.Started) / (double)Stopwatch.Frequency;
                int cycle = marquee.Text.Width + marquee.Gap;
                double scrolling = Math.Max(0, elapsed - StatusPauseSeconds) * StatusPixelsPerSecond * RasterScale;
                int offset = (int)(scrolling % cycle);
                GraphicsState state = g.Save();
                g.CompositingMode = CompositingMode.SourceOver;
                g.SetClip(bounds, CombineMode.Intersect);
                // Only alpha text pixels move. The row background and coloured status tile
                // have already been copied from their fixed cached layers.
                g.DrawImageUnscaled(marquee.Text, bounds.Left - offset, bounds.Top);
                if (bounds.Left - offset + cycle < bounds.Right)
                    g.DrawImageUnscaled(marquee.Text, bounds.Left - offset + cycle, bounds.Top);
                g.Restore(state);
            }
        }

        private void InvalidateStatuses()
        {
            if (statusMarquees == null) return;
            Rectangle table = TablePixels;
            foreach (var marquee in statusMarquees)
            {
                Rectangle bounds = marquee.Bounds;
                bounds.Offset(table.Left, table.Top);
                Invalidate(bounds);
            }
        }

        private void DisposeStatuses()
        {
            if (statusMarquees == null) return;
            foreach (var marquee in statusMarquees) marquee.Dispose();
            statusMarquees.Clear();
        }

        private void UpdateAnimationTimer()
        {
            if (animation == null) return;
            if (active && (transitionOld != null || (english && statusMarquees != null && statusMarquees.Count > 0))) animation.Start();
            else animation.Stop();
        }
    }
}
