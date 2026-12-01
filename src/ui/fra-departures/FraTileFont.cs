using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.IO.Packaging;
using System.Linq;
using System.Text.RegularExpressions;
using Media = System.Windows.Media;

namespace PkxDepartures
{
    internal sealed class FraTileFont : IDisposable
    {
        internal const string FileName = "UniversLTStd-Cn.otf";
        internal const string EnvironmentName = "FIDS_FRA_UNIVERS_FONT";
        private readonly Media.GlyphTypeface univers;
        private readonly FontFamily fallback;
        private readonly FontStyle fallbackWeight;
        private readonly float capHeightAt100Em;

        internal FraTileFont(string alphabet)
        {
            string configured = Environment.GetEnvironmentVariable(EnvironmentName);
            univers = ReadFile(configured, alphabet) ??
                ReadFile(AirportBoards.RuntimeAssets.FilePath(typeof(FraTileFont).Assembly, "Fra.Font." + FileName), alphabet) ??
                ReadFile(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "assets", "fonts", FileName), alphabet) ??
                ReadEmbedded(alphabet) ??
                ReadFile(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, FileName), alphabet);
            if (univers == null)
            {
                foreach (string name in new[] { "Univers LT Std 57 Cn", "Univers LT Std 57 Condensed", "Univers Std 57 Condensed", "Univers LT Std" })
                {
                    var installed = new Media.FontFamily(name);
                    foreach (var typeface in installed.GetTypefaces())
                    {
                        Media.GlyphTypeface face;
                        if (typeface.TryGetGlyphTypeface(out face) && IsTargetFace(face, alphabet))
                        {
                            univers = face;
                            break;
                        }
                    }
                    if (univers != null) break;
                }
            }

            if (univers == null)
            {
                using (var font = new Font("Arial", 11, FontStyle.Regular, GraphicsUnit.Pixel))
                {
                    fallback = font.FontFamily;
                    fallbackWeight = font.Style;
                }
            }

            using (var cap = CreatePath('H', 100))
                capHeightAt100Em = cap.GetBounds().Height;
        }

        internal bool IsUnivers { get { return univers != null; } }

        internal float HorizontalStrokeWidth(char letter, float inkHeight)
        {
            if (!IsUnivers || inkHeight <= 8) return 0;
            // At small raster sizes even a fractional outline can close the gaps between strokes.
            float effectiveHeight = inkHeight * Math.Min(1f, (inkHeight - 8) / 10);
            switch (letter)
            {
                case 'M': return effectiveHeight * 0.07f;
                case 'W': return effectiveHeight * 0.08f;
                case 'T':
                case 'V':
                case 'X': return effectiveHeight * 0.025f;
                default: return 0;
            }
        }

        internal float LargeGlyphInkOffset(char letter, float inkHeight)
        {
            if (!IsUnivers || inkHeight <= 24) return 0;
            float scaledHeight = inkHeight * Math.Min(1f, (inkHeight - 24) / 28);
            switch (letter)
            {
                case 'M': return scaledHeight * 0.020f;
                case 'W': return scaledHeight * 0.025f;
                default: return 0;
            }
        }

        internal float EmForCapHeight(float desiredCapHeight)
        {
            return 100 * desiredCapHeight / capHeightAt100Em;
        }

        private static Media.GlyphTypeface ReadFile(string path, string alphabet)
        {
            if (!File.Exists(path)) return null;
            return ReadFace(new Uri(Path.GetFullPath(path)), alphabet);
        }

        private static Media.GlyphTypeface ReadEmbedded(string alphabet)
        {
            string assembly = typeof(FraTileFont).Assembly.GetName().Name;
            var resource = new Uri("/" + Uri.EscapeDataString(assembly) + ";component/fonts/" +
                FileName.ToLowerInvariant(), UriKind.Relative);
            var uri = PackUriHelper.Create(new Uri("application:///"), resource);
            // Accessing the resource initializes WPF's pack provider in this WinForms application.
            try
            {
                using (var stream = System.Windows.Application.GetResourceStream(uri).Stream)
                    return ReadFace(uri, alphabet);
            }
            catch (IOException) { return null; }
        }

        private static Media.GlyphTypeface ReadFace(Uri uri, string alphabet)
        {
            try
            {
                var face = new Media.GlyphTypeface(uri);
                return IsTargetFace(face, alphabet) ? face : null;
            }
            catch (Exception error)
            {
                if (error is ArgumentException || error is IOException ||
                    error is FormatException || error is NotSupportedException ||
                    error is UnauthorizedAccessException) return null;
                throw;
            }
        }

        private static bool IsTargetFace(Media.GlyphTypeface face, string alphabet)
        {
            if (face.Style != System.Windows.FontStyles.Normal || face.Weight.ToOpenTypeWeight() != 400 ||
                face.Stretch != System.Windows.FontStretches.Condensed ||
                face.StyleSimulations != Media.StyleSimulations.None) return false;

            var families = face.FamilyNames.Values.Concat(face.Win32FamilyNames.Values);
            var names = families.Concat(families.SelectMany(family => face.FaceNames.Values.Select(style => family + style)));
            return names.Any(IsTargetName) && alphabet.All(letter => face.CharacterToGlyphMap.ContainsKey(letter));
        }

        internal static bool IsTargetName(string name)
        {
            switch (Regex.Replace(name ?? "", "[^A-Za-z0-9]", "").ToLowerInvariant())
            {
                case "universltstd57condensed":
                case "universstd57condensed":
                case "universltstd57cn":
                case "universltstdcn": return true;
                default: return false;
            }
        }

        internal GraphicsPath CreatePath(char letter, float em)
        {
            var path = new GraphicsPath(FillMode.Winding);
            if (univers == null)
            {
                using (var format = StringFormat.GenericTypographic)
                    path.AddString(letter.ToString(), fallback, (int)fallbackWeight, em, PointF.Empty, format);
                return path;
            }

            var geometry = univers.GetGlyphOutline(univers.CharacterToGlyphMap[letter], em, em).GetFlattenedPathGeometry();
            foreach (var figure in geometry.Figures)
            {
                var points = new System.Collections.Generic.List<PointF>();
                points.Add(new PointF((float)figure.StartPoint.X, (float)figure.StartPoint.Y));
                foreach (var segment in figure.Segments)
                {
                    var line = segment as Media.LineSegment;
                    if (line != null) points.Add(new PointF((float)line.Point.X, (float)line.Point.Y));
                    var polyline = segment as Media.PolyLineSegment;
                    if (polyline != null)
                        foreach (var point in polyline.Points) points.Add(new PointF((float)point.X, (float)point.Y));
                }
                if (points.Count >= 3) path.AddPolygon(points.ToArray());
            }
            float widthLimit = PhotoWidthLimit(letter);
            if (!float.IsPositiveInfinity(widthLimit))
            {
                var bounds = path.GetBounds();
                float targetWidth = bounds.Height * widthLimit;
                if (targetWidth < bounds.Width)
                    using (var transform = new Matrix(targetWidth / bounds.Width, 0, 0, 1, 0, 0))
                        path.Transform(transform);
            }
            return path;
        }

        // Visible ink width / height from the photographed board. Only clearly wider
        // Univers letters are corrected. Digit and punctuation outlines stay native.
        private static float PhotoWidthLimit(char letter)
        {
            switch (letter)
            {
                case 'A': return 0.65f;
                case 'G': return 0.56f;
                case 'M': return 0.58f;
                case 'N': return 0.63f;
                case 'S': return 0.55f;
                case 'T': return 0.56f;
                case 'V': return 0.63f;
                case 'W': return 0.66f;
                case 'X': return 0.65f;
                default: return float.PositiveInfinity;
            }
        }

        public void Dispose()
        {
            if (fallback != null) fallback.Dispose();
        }
    }
}
