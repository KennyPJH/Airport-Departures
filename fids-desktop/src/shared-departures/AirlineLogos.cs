using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;

namespace AirportBoards
{
    internal static class AirlineLogos
    {
        internal const string SymbolPrefix = "Airline.Shared.Symbol.";
        internal const string CompactPrefix = "Airline.Compact.";
        internal const string WordmarkPrefix = "Airline.Shared.Wordmark.";
        internal static readonly Color NeutralPlate = Color.FromArgb(221, 223, 219);
        private const int BadgeSize = 128;
        private enum Shape { Badge, Mark, Plate }
        private static readonly Dictionary<string, Bitmap> Badges = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, Bitmap> Marks = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, Bitmap> Plates = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> BadgeOverrides = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> CompactMarks = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        internal static Bitmap Badge(string code) { return Get(Badges, code, Shape.Badge); }
        internal static Bitmap Mark(string code) { return Get(Marks, code, Shape.Mark); }
        internal static Bitmap FallbackPlate(string code) { return Get(Plates, code, Shape.Plate); }

        internal static Bitmap PreferredBadge(string code)
        {
            lock (Badges)
            {
                var badge = Badge(code);
                return code != null && BadgeOverrides.Contains(code) ? badge : null;
            }
        }

        internal static Bitmap PreferredMark(string code)
        {
            lock (Marks)
            {
                var mark = Mark(code);
                return code != null && CompactMarks.Contains(code) ? mark : null;
            }
        }

        private static Bitmap Get(Dictionary<string, Bitmap> cache, string code, Shape shape)
        {
            if (string.IsNullOrEmpty(code)) return null;
            lock (cache)
            {
                Bitmap result;
                if (cache.TryGetValue(code, out result)) return result;
                string artworkCode = code.Equals("VZ", StringComparison.OrdinalIgnoreCase) ? "VJ" : code.ToUpperInvariant();
                string name = artworkCode + ".png";
                bool preferWordmark = shape == Shape.Plate;
                Stream compact = preferWordmark ? null : Open(CompactPrefix + name);
                using (Stream stream = compact ?? Open((preferWordmark ? WordmarkPrefix : SymbolPrefix) + name) ??
                    Open((preferWordmark ? SymbolPrefix : WordmarkPrefix) + name))
                {
                    if (stream != null)
                        using (var artwork = new Bitmap(stream))
                        {
                            bool fullBleed;
                            result = Compose(artwork, shape, artworkCode, out fullBleed);
                            if (shape == Shape.Badge && (compact != null || fullBleed)) BadgeOverrides.Add(code);
                            if (shape == Shape.Mark && compact != null) CompactMarks.Add(code);
                        }
                }
                cache.Add(code, result);
                return result;
            }
        }

        private static Stream Open(string name)
        {
            var entry = Assembly.GetEntryAssembly();
            return (entry == null ? null : entry.GetManifestResourceStream(name)) ??
                typeof(AirlineLogos).Assembly.GetManifestResourceStream(name);
        }

        private static Bitmap Compose(Bitmap artwork, Shape shape, string code, out bool fullBleed)
        {
            Color foreground;
            Rectangle content = ContentBounds(artwork, out foreground);
            Color tile = shape == Shape.Plate ? Color.Empty : TileColor(artwork, content);
            if (shape != Shape.Plate && code == "UA") tile = artwork.GetPixel(content.Right - 1, content.Top);
            // These tiles carry artwork through their corners, including light stripes.
            if (shape != Shape.Plate && (code == "VJ" || code == "CM"))
                tile = artwork.GetPixel(content.Left, content.Top);
            fullBleed = shape == Shape.Badge && !tile.IsEmpty;
            var result = new Bitmap(shape == Shape.Plate ? 704 : BadgeSize, shape == Shape.Plate ? 152 : BadgeSize, PixelFormat.Format32bppPArgb);
            var frame = new RectangleF(0, 0, result.Width, result.Height);
            using (var graphics = Graphics.FromImage(result))
            {
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                bool lightInk = foreground.GetBrightness() > .72f;
                var background = !tile.IsEmpty ? tile : lightInk ? Color.FromArgb(28, 35, 53) : Color.White;
                if (code == "8G") background = Color.FromArgb(224, 235, 255);
                if (shape == Shape.Badge)
                {
                    using (var brush = new SolidBrush(background))
                        graphics.FillEllipse(brush, frame);
                    using (var circle = new GraphicsPath())
                    {
                        circle.AddEllipse(frame);
                        graphics.SetClip(circle, CombineMode.Intersect);
                    }
                    if (fullBleed)
                    {
                        using (var tileArtwork = artwork.Clone(content, PixelFormat.Format32bppArgb))
                        using (var attributes = new ImageAttributes())
                        {
                            attributes.SetWrapMode(WrapMode.TileFlipXY);
                            float scale = (float)BadgeSize / Math.Min(tileArtwork.Width, tileArtwork.Height);
                            int width = (int)Math.Ceiling(tileArtwork.Width * scale), height = (int)Math.Ceiling(tileArtwork.Height * scale);
                            var target = new Rectangle((BadgeSize - width) / 2, (BadgeSize - height) / 2, width, height);
                            graphics.DrawImage(tileArtwork, target, 0, 0, tileArtwork.Width, tileArtwork.Height, GraphicsUnit.Pixel, attributes);
                        }
                    }
                    else
                    {
                        // Keep the outer Croatia checker tiles clear of the circular edge.
                        int inset = code == "OU" ? 23 : 17;
                        DrawFit(graphics, artwork, RectangleF.Inflate(frame, -inset, -inset), content);
                    }
                }
                else
                {
                    graphics.Clear(shape == Shape.Plate && !lightInk ? NeutralPlate : background);
                    var area = shape == Shape.Plate ? new RectangleF(36, 7, 632, 138) : RectangleF.Inflate(frame, -8, -8);
                    DrawFit(graphics, artwork, tile.IsEmpty ? area : frame, content);
                }
            }
            return result;
        }

        private static Color TileColor(Bitmap image, Rectangle content)
        {
            if (content.Width < 12 || content.Height < 12 ||
                Math.Max(content.Width, content.Height) > 1.17 * Math.Min(content.Width, content.Height))
                return Color.Empty;
            int x = Math.Max(2, content.Width / 16), y = Math.Max(2, content.Height / 16);
            int left = content.Left + x, right = content.Right - x - 1;
            int top = content.Top + y, bottom = content.Bottom - y - 1;
            Color pixel = image.GetPixel(left, top);
            if (pixel.A < 250 || NearWhite(pixel))
                return Color.Empty;
            return Near(pixel, image.GetPixel(right, top)) && Near(pixel, image.GetPixel(left, bottom)) &&
                Near(pixel, image.GetPixel(right, bottom))
                ? pixel : Color.Empty;
        }

        private static bool Near(Color left, Color right)
        {
            return right.A >= 250 && Math.Abs(left.R - right.R) <= 20 &&
                Math.Abs(left.G - right.G) <= 20 && Math.Abs(left.B - right.B) <= 20;
        }

        private static Rectangle ContentBounds(Bitmap image, out Color average)
        {
            bool whiteMatte = NearWhite(image.GetPixel(0, 0)) && NearWhite(image.GetPixel(image.Width - 1, 0)) &&
                NearWhite(image.GetPixel(0, image.Height - 1)) && NearWhite(image.GetPixel(image.Width - 1, image.Height - 1));
            int left = image.Width, top = image.Height, right = -1, bottom = -1;
            int stride = Math.Max(1, Math.Max(image.Width, image.Height) / 320);
            long count = 0, red = 0, green = 0, blue = 0;
            for (int y = 0; y < image.Height; y += stride)
                for (int x = 0; x < image.Width; x += stride)
                {
                    Color pixel = image.GetPixel(x, y);
                    if (pixel.A < 36 || (whiteMatte && NearWhite(pixel))) continue;
                    left = Math.Min(left, x);
                    top = Math.Min(top, y);
                    right = Math.Max(right, x);
                    bottom = Math.Max(bottom, y);
                    count++;
                    red += pixel.R;
                    green += pixel.G;
                    blue += pixel.B;
                }
            average = count == 0 ? Color.Black : Color.FromArgb((int)(red / count), (int)(green / count), (int)(blue / count));
            return count == 0 ? new Rectangle(Point.Empty, image.Size) :
                Rectangle.FromLTRB(Math.Max(0, left - stride + 1), Math.Max(0, top - stride + 1),
                    Math.Min(image.Width, right + stride), Math.Min(image.Height, bottom + stride));
        }

        private static bool NearWhite(Color pixel)
        {
            return pixel.A >= 240 && pixel.R >= 245 && pixel.G >= 245 && pixel.B >= 245;
        }

        internal static void Draw(Graphics graphics, Image image, RectangleF area)
        {
            DrawFit(graphics, image, area, new Rectangle(Point.Empty, image.Size));
        }

        private static void DrawFit(Graphics graphics, Image image, RectangleF area, Rectangle source)
        {
            float scale = Math.Min(area.Width / source.Width, area.Height / source.Height);
            float width = source.Width * scale, height = source.Height * scale;
            var target = new RectangleF(area.X + (area.Width - width) / 2, area.Y + (area.Height - height) / 2, width, height);
            graphics.DrawImage(image, target, source, GraphicsUnit.Pixel);
        }
    }
}
