using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using AirportBoards;

namespace ChnDepartures
{
    internal static class AirlineLogoChecks
    {
        internal static void Run(string output)
        {
            var names = AirportBoards.RuntimeAssets.Names(typeof(AirlineLogos).Assembly);
            var plates = Codes(RuntimeAssets.Names(typeof(PkxDepartures.ItamiBoard).Assembly), AirlineLogoCatalog.ItamiPrefix);
            var codes = Codes(names, AirlineLogos.SymbolPrefix).Union(Codes(names, AirlineLogos.WordmarkPrefix))
                .Union(Codes(names, AirlineLogos.CompactPrefix)).Union(plates)
                .OrderBy(code => code, StringComparer.Ordinal).ToArray();
            Require(codes.Length >= 100, "Shared airline library is incomplete");
            var haneda = Codes(RuntimeAssets.Names(typeof(PkxDepartures.HanedaBoard).Assembly), AirlineLogoCatalog.HanedaPrefix);
            var missing = haneda.Except(plates).ToArray();
            Require(missing.Length == 0, "Haneda codes missing other formats: " + string.Join(", ", missing));
            foreach (string code in codes)
            {
                var badge = AirlineLogos.Badge(code);
                var mark = AirlineLogos.Mark(code);
                Require(badge != null && badge.Width == badge.Height && badge.GetPixel(0, 0).A == 0, code + " circular badge");
                int near = badge.Width * 11 / 128;
                int far = badge.Width - 1 - near;
                Require(badge.GetPixel(near, near).A == 0 && badge.GetPixel(far, near).A == 0 &&
                    badge.GetPixel(near, far).A == 0 && badge.GetPixel(far, far).A == 0, code + " art stays within its circle");
                Require(mark != null && mark.Width == mark.Height, code + " compact mark");
                Require(plates.Contains(code), code + " missing a dedicated Itami plate");
            }
            string[] examples = { "AY", "UA", "AS", "HD", "7G" };
            Require(examples.All(code => codes.Contains(code)), "Missing an example carrier");
            var united = AirlineLogos.Badge("UA");
            int blueEdge = 0;
            for (int x = 2; x < 10; x++)
                for (int y = 54; y < 74; y++)
                {
                    Color pixel = united.GetPixel(x, y);
                    if (pixel.A == 255 && pixel.B > pixel.R + 40 && pixel.B > pixel.G + 40) blueEdge++;
                }
            Require(blueEdge >= 40, "UA circle has an inset border instead of a blue edge");
            Require(AirlineLogos.Badge("UNKNOWN") == null, "Unknown airline should retain its placeholder");
            using (var stream = AirportBoards.RuntimeAssets.Open(typeof(AirlineLogos).Assembly, AirlineLogos.BadgePrefix + "NX.png"))
            using (var artwork = new Bitmap(stream))
            using (var original = new Bitmap(artwork))
                CheckSameLogo(AirlineLogos.Badge("NX"), original, "NX original Xiamen crop");
            CheckSameLogo(AirlineLogos.Badge("ID"), AirlineLogos.Badge("OD"), "ID and OD round");
            CheckSameLogo(AirlineLogos.Mark("ID"), AirlineLogos.Mark("OD"), "ID and OD square");
            CheckSameLogo(AirlineLogos.Badge("VJ"), AirlineLogos.Badge("VZ"), "VJ and VZ round");
            CheckSameLogo(AirlineLogos.Mark("VJ"), AirlineLogos.Mark("VZ"), "VJ and VZ square");
            CheckFlightCodes("PEK_T3", new RectangleF(8, 4, 36, 36), codes);
            CheckFlightCodes("PKX", new RectangleF(10.5f, 10, 24, 24), codes, true);
            CheckFlightCodes("CAN_T2", new RectangleF(8, 6, 32, 32), codes, true);
            CheckFlightCodes("CAN_T3", new RectangleF(8, 0, 44, 44), codes, true);
            CheckCopaStripes(AirlineLogos.Badge("CM"));
            CheckCopaStripes(AirlineLogos.Mark("CM"));
            using (var fids = new PkxDepartures.XmnBoard())
            {
                CheckXmnBadges(fids, codes);
            }
            using (var itami = new PkxDepartures.ItamiBoard())
            {
                foreach (string code in plates) CheckOriginalPlate(itami, code);
                using (var vietjet = AirlineLogoCatalog.ItamiPlate(itami, "VJ"))
                using (var thaiVietjet = AirlineLogoCatalog.ItamiPlate(itami, "VZ"))
                    CheckSameLogo(vietjet, thaiVietjet, "VJ and VZ Itami");
                AirlineLogoCatalog.Write(output, itami, codes, plates, haneda);
                WriteExamples(output, itami, new[] { "BX", "SL", "EK", "FV", "SU", "SK", "6J", "7C", "B6", "BI", "U6", "VZ" });
            }
            File.WriteAllText(Path.Combine(output, "airline-logos-result.txt"), "PASS: " + codes.Length +
                " carriers resolve into badges, compact marks and plates. " + plates.Length +
                " Itami plates checked pixel for pixel. PEK T3 and XMN draw shared round badges. PKX and CAN T2/T3 draw shared square marks.\r\n");
        }

        private static void CheckCopaStripes(Bitmap image)
        {
            int white = 0;
            for (int y = 36; y < 104; y++)
                for (int x = 28; x < 100; x++)
                {
                    Color pixel = image.GetPixel(x, y);
                    if (pixel.A >= 240 && pixel.R >= 240 && pixel.G >= 240 && pixel.B >= 240) white++;
                }
            Require(white >= 100, "Copa's white stripes disappeared into the blue background");
        }

        private static void CheckSameLogo(Bitmap first, Bitmap second, string description)
        {
            Require(first.Size == second.Size, description + " logo sizes differ");
            for (int y = 0; y < first.Height; y++)
                for (int x = 0; x < first.Width; x++)
                    if (first.GetPixel(x, y).ToArgb() != second.GetPixel(x, y).ToArgb())
                        throw new InvalidOperationException(description + " must use identical artwork");
        }

        private static string[] Codes(string[] resources, string prefix)
        {
            return resources.Where(name => name.StartsWith(prefix, StringComparison.Ordinal))
                .Select(name => Path.GetFileNameWithoutExtension(name.Substring(prefix.Length)))
                .ToArray();
        }

        private static void CheckOriginalPlate(PkxDepartures.ItamiBoard itami, string code)
        {
            using (var actual = AirlineLogoCatalog.ItamiPlate(itami, code))
            using (var stream = AirportBoards.RuntimeAssets.Open(typeof(PkxDepartures.ItamiBoard).Assembly,
                AirlineLogoCatalog.ItamiPrefix + code + ".png"))
            using (var original = new Bitmap(stream))
            using (var composed = new Bitmap(original.Width, original.Height, PixelFormat.Format32bppPArgb))
            using (var expected = new Bitmap(actual.Width, actual.Height))
            using (var attributes = new ImageAttributes())
            {
                using (var graphics = Graphics.FromImage(composed))
                {
                    graphics.Clear(Color.FromArgb(221, 223, 219));
                    graphics.DrawImageUnscaled(original, 0, 0);
                }
                using (var graphics = Graphics.FromImage(expected))
                {
                    graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    attributes.SetWrapMode(WrapMode.TileFlipXY);
                    graphics.DrawImage(composed, new Rectangle(Point.Empty, expected.Size),
                        0, 0, composed.Width, composed.Height, GraphicsUnit.Pixel, attributes);
                }
                for (int y = 0; y < actual.Height; y++)
                    for (int x = 0; x < actual.Width; x++)
                        if (actual.GetPixel(x, y).ToArgb() != expected.GetPixel(x, y).ToArgb())
                            throw new InvalidOperationException(code + " Itami rendering differs from the FIDS plate");
            }
        }

        private static void WriteExamples(string output, PkxDepartures.ItamiBoard itami, string[] examples)
        {
            using (var image = new Bitmap(1140, 492))
            using (var surface = Graphics.FromImage(image))
            using (var text = new Font("Segoe UI", 12))
            using (var center = new StringFormat { Alignment = StringAlignment.Center })
            {
                surface.Clear(Color.FromArgb(28, 30, 33));
                for (int i = 0; i < examples.Length; i++)
                {
                    string code = examples[i];
                    int left = (i % 6) * 190, top = (i / 6) * 244;
                    AirlineLogos.Draw(surface, AirlineLogos.Badge(code), new RectangleF(left + 53, top + 18, 84, 84));
                    AirlineLogos.Draw(surface, AirlineLogos.Mark(code), new RectangleF(left + 70, top + 111, 50, 50));
                    using (var plate = AirlineLogoCatalog.ItamiPlate(itami, code))
                        surface.DrawImageUnscaled(plate, left + 7, top + 166);
                    surface.DrawString(code, text, Brushes.White, new PointF(left + 95, top + 204), center);
                }
                image.Save(Path.Combine(output, "airline-logo-shapes.png"));
            }
        }

        private static void CheckXmnBadges(object board, string[] codes)
        {
            var area = new Rectangle(0, 0, 38, 38);
            using (var actual = new Bitmap(area.Width, area.Height))
            using (var expected = new Bitmap(area.Width, area.Height))
            using (var actualSurface = Graphics.FromImage(actual))
            using (var expectedSurface = Graphics.FromImage(expected))
            {
                foreach (string code in codes)
                {
                    actualSurface.Clear(Color.Black);
                    expectedSurface.Clear(Color.Black);
                    AirportModule.Call(board, "DrawAirline", actualSurface, code, area.X, area.Y, area.Width);
                    AirlineLogos.Draw(expectedSurface, AirlineLogos.Badge(code), area);
                    for (int y = 0; y < area.Height; y++)
                        for (int x = 0; x < area.Width; x++)
                            if (actual.GetPixel(x, y).ToArgb() != expected.GetPixel(x, y).ToArgb())
                                throw new InvalidOperationException("XMN did not draw the standard shared badge for " + code);
                }
            }
        }

        private static void CheckFlightCodes(string moduleId, RectangleF area, string[] codes, bool square = false)
        {
            using (var module = new AirportModule(moduleId, true))
            using (var actual = new Bitmap(200, 44))
            using (var expected = new Bitmap(200, 44))
            using (var actualSurface = Graphics.FromImage(actual))
            using (var expectedSurface = Graphics.FromImage(expected))
            {
                var type = module.Board.GetType();
                var codeType = type.Assembly.GetType(type.Namespace + ".FlightCode", true);
                foreach (string code in codes)
                {
                    actualSurface.Clear(Color.Black);
                    expectedSurface.Clear(Color.Black);
                    var flightCode = Activator.CreateInstance(codeType, true);
                    AirportModule.Set(flightCode, "Number", code + "62");
                    AirportModule.Set(flightCode, "Airline", code);
                    AirportModule.Call(module.Board, moduleId.StartsWith("CAN_", StringComparison.Ordinal) ? "DrawAirlineMark" : "DrawCode",
                        actualSurface, flightCode, new RectangleF(8, 0, 180, 44));
                    AirlineLogos.Draw(expectedSurface, square ? AirlineLogos.Mark(code) : AirlineLogos.Badge(code), area);
                    for (int y = (int)area.Top; y < area.Bottom; y++)
                        for (int x = (int)area.Left; x < area.Right; x++)
                            Require(actual.GetPixel(x, y).ToArgb() == expected.GetPixel(x, y).ToArgb(),
                                moduleId + " did not draw the shared logo for " + code);
                }
            }
        }

        private static void Require(bool condition, string description)
        {
            if (!condition) throw new InvalidOperationException("Airline logos: " + description);
        }
    }
}
