using System;
using System.Collections.Generic;
using System.Drawing;

namespace PkxDepartures
{
    internal sealed class AirlineArtwork : IDisposable
    {
        internal readonly Bitmap Image;
        private readonly PointF anchor;
        private readonly SizeF centeredExtent;

        internal AirlineArtwork(Bitmap image, Color? markBackground = null, bool includeSilhouetteWeight = false)
        {
            Image = image;
            Rectangle bounds = OpaqueBounds(image);
            if (bounds.IsEmpty) bounds = new Rectangle(0, 0, image.Width, image.Height);
            var silhouetteCenter = new PointF(bounds.Left + bounds.Width / 2f, bounds.Top + bounds.Height / 2f);
            anchor = markBackground.HasValue
                ? FindInkCenter(image, markBackground.Value, includeSilhouetteWeight, silhouetteCenter)
                : silhouetteCenter;
            centeredExtent = new SizeF(
                Math.Max(1f, 2f * Math.Max(anchor.X - bounds.Left, bounds.Right - anchor.X)),
                Math.Max(1f, 2f * Math.Max(anchor.Y - bounds.Top, bounds.Bottom - anchor.Y)));
        }

        private static PointF FindInkCenter(Bitmap image, Color background, bool includeSilhouetteWeight, PointF fallback)
        {
            double total = 0, weightedX = 0, weightedY = 0;
            for (int y = 0; y < image.Height; y++)
                for (int x = 0; x < image.Width; x++)
                {
                    Color pixel = image.GetPixel(x, y);
                    if (pixel.A == 0) continue;
                    double contrast = Math.Max(Math.Abs(pixel.R - background.R),
                        Math.Max(Math.Abs(pixel.G - background.G), Math.Abs(pixel.B - background.B))) / 255.0;
                    double weight = pixel.A * (includeSilhouetteWeight ? 0.2 + 0.8 * contrast : contrast);
                    total += weight;
                    weightedX += (x + 0.5) * weight;
                    weightedY += (y + 0.5) * weight;
                }
            return total > 0
                ? new PointF((float)(weightedX / total), (float)(weightedY / total))
                : fallback;
        }

        internal RectangleF Placement(int x, int y, int diameter, float circleFill)
        {
            float scale = Math.Min(diameter * 0.82f / Image.Width, diameter * 0.69f / Image.Height);
            scale = Math.Min(scale, Math.Min(diameter * 0.96f / centeredExtent.Width, diameter * 0.88f / centeredExtent.Height));
            if (circleFill > 0)
                scale = diameter * circleFill / Math.Max(centeredExtent.Width, centeredExtent.Height);
            return new RectangleF(x + diameter / 2f - anchor.X * scale,
                y + diameter / 2f - anchor.Y * scale, Image.Width * scale, Image.Height * scale);
        }

        public void Dispose() { Image.Dispose(); }

        internal static Bitmap WithoutWhiteMatte(Bitmap source)
        {
            var image = new Bitmap(source);
            Rectangle bounds = OpaqueBounds(source);
            if (bounds.IsEmpty || !HasWhiteCorners(source, bounds)) return image;

            var visited = new bool[source.Width * source.Height];
            var pending = new Queue<Point>();
            for (int x = bounds.Left; x < bounds.Right; x++)
            {
                pending.Enqueue(new Point(x, bounds.Top));
                pending.Enqueue(new Point(x, bounds.Bottom - 1));
            }
            for (int y = bounds.Top; y < bounds.Bottom; y++)
            {
                pending.Enqueue(new Point(bounds.Left, y));
                pending.Enqueue(new Point(bounds.Right - 1, y));
            }

            while (pending.Count > 0)
            {
                Point point = pending.Dequeue();
                if (!bounds.Contains(point)) continue;
                int index = point.Y * source.Width + point.X;
                if (visited[index]) continue;
                visited[index] = true;
                Color pixel = source.GetPixel(point.X, point.Y);
                if (pixel.A > 0 && !IsWhite(pixel)) continue;
                image.SetPixel(point.X, point.Y, Color.Transparent);
                pending.Enqueue(new Point(point.X - 1, point.Y));
                pending.Enqueue(new Point(point.X + 1, point.Y));
                pending.Enqueue(new Point(point.X, point.Y - 1));
                pending.Enqueue(new Point(point.X, point.Y + 1));
            }

            if (!OpaqueBounds(image).IsEmpty) return image;
            image.Dispose();
            return new Bitmap(source);
        }

        private static Rectangle OpaqueBounds(Bitmap image)
        {
            if (image.GetPixel(0, 0).A >= 128 && image.GetPixel(image.Width - 1, image.Height - 1).A >= 128)
                return new Rectangle(0, 0, image.Width, image.Height);

            int left = image.Width, right = -1, top = image.Height, bottom = -1;
            for (int y = 0; y < image.Height; y++)
                for (int x = 0; x < image.Width; x++)
                    if (image.GetPixel(x, y).A >= 128)
                    {
                        left = Math.Min(left, x);
                        right = Math.Max(right, x);
                        top = Math.Min(top, y);
                        bottom = Math.Max(bottom, y);
                    }
            return right < 0 ? Rectangle.Empty : Rectangle.FromLTRB(left, top, right + 1, bottom + 1);
        }

        private static bool HasWhiteCorners(Bitmap image, Rectangle bounds)
        {
            int inset = Math.Min(2, Math.Min(bounds.Width, bounds.Height) / 10);
            int left = bounds.Left + inset, right = bounds.Right - 1 - inset;
            int top = bounds.Top + inset, bottom = bounds.Bottom - 1 - inset;
            return IsWhite(image.GetPixel(left, top)) && IsWhite(image.GetPixel(right, top)) &&
                IsWhite(image.GetPixel(left, bottom)) && IsWhite(image.GetPixel(right, bottom));
        }

        private static bool IsWhite(Color pixel)
        {
            return pixel.A > 0 && pixel.R >= 240 && pixel.G >= 240 && pixel.B >= 240;
        }
    }
}
