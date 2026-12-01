using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace PekT2Departures
{
    internal sealed partial class BoardView
    {
        private void DrawAirlineBadge(Graphics g, string airline, Image logo, RectangleF area)
        {
            float side = Math.Min(area.Width, area.Height);
            var circle = new RectangleF(area.X + (area.Width - side) / 2, area.Y + (area.Height - side) / 2, side, side);
            bool symbol = symbolLogos.Contains(airline);
            RectangleF source = symbol ? SymbolCrop(airline, logo.Size) : LogoSymbol(airline, logo.Size);
            GraphicsState state = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = new GraphicsPath())
            {
                path.AddEllipse(circle);
                g.SetClip(path, CombineMode.Intersect);
            }
            using (var background = new SolidBrush(BadgeColor(airline)))
                g.FillEllipse(background, circle);
            float padding = airline == "TG" || airline == "NH" || airline == "TV" ? side * 0.15f :
                airline == "CA" || airline == "ZH" || airline == "G5" || airline == "OS" || airline == "BR" ? side * 0.08f : 0;
            float scale = Math.Min((side - padding * 2) / source.Width, (side - padding * 2) / source.Height);
            var target = new RectangleF(circle.X + (side - source.Width * scale) / 2,
                circle.Y + (side - source.Height * scale) / 2, source.Width * scale, source.Height * scale);
            if (airline == "ZH" && symbol)
            {
                using (var attributes = new ImageAttributes())
                {
                    attributes.SetColorMatrix(new ColorMatrix(new[]
                    {
                        new float[]{0,0,0,0,0}, new float[]{0,0,0,0,0}, new float[]{0,0,0,0,0},
                        new float[]{0,0,0,1,0}, new float[]{1,1,1,0,1}
                    }));
                    g.DrawImage(logo, new[]{new PointF(target.Left,target.Top), new PointF(target.Right,target.Top),
                        new PointF(target.Left,target.Bottom)}, source, GraphicsUnit.Pixel, attributes);
                }
            }
            else
                g.DrawImage(logo, target, source, GraphicsUnit.Pixel);
            g.Restore(state);
        }

        private static Color BadgeColor(string airline)
        {
            switch (airline)
            {
                case "ZH": return Color.FromArgb(221, 28, 43);
                case "NZ": return Color.Black;
                case "LO": return Color.FromArgb(8, 0, 86);
                case "CX": return Color.FromArgb(0, 90, 80);
                case "IA": return Color.FromArgb(17, 78, 20);
                case "QR": return Color.FromArgb(99, 0, 65);
                case "VN": return Color.FromArgb(0, 102, 130);
                case "TV": return Color.White;
                case "HO": return Color.FromArgb(149, 27, 79);
                case "BR": return Color.FromArgb(0, 166, 80);
                default: return Color.White;
            }
        }

        private static RectangleF SymbolCrop(string airline, Size size)
        {
            float x = 0, y = 0, width = 1, height = 1;
            switch (airline)
            {
                case "GJ": x = .27f; y = .06f; width = .46f; height = .50f; break;
            }
            return new RectangleF(x * size.Width, y * size.Height, width * size.Width, height * size.Height);
        }
    }
}
