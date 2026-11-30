using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PkxDepartures
{
    internal sealed partial class FraBoard
    {
        private const int TurningFrames = 4;
        private const int FramesPerLetter = TurningFrames + 1;
        private const float CapHeightToFace = 0.92f;
        private const float CapHeightToRow = 0.61f;
        private const float MinuteScale = 0.61f;
        private const float HeaderFontSize = 7.5f;
        private const int GermanHeaderTop = 26;
        private const int EnglishHeaderTop = 35;
        private const int DepartureStripHeight = 28;
        private static readonly Color TileColor = Color.FromArgb(47, 49, 50);
        private static readonly Color TurningEdgeColor = Color.FromArgb(37, 39, 40);
        private static readonly Color LetterColor = Color.FromArgb(239, 240, 232);
        private static readonly Color EstimateColor = Color.FromArgb(255, 184, 71);
        private static float CounterCenter { get { return Columns[CounterColumn] + CounterBankWidth * CellPitch + CellFaceWidth / 2; } }
        private readonly int[] renderedTiles = new int[MaxPanels * MaxPanelRows * CellsPerRow];
        private Rectangle frameBounds;
        private Size renderedClientSize;
        private Bitmap frame;
        private FraTileFont tileFont;
        private int[] lampSides;
        private TileSprites[] sprites;
        private Point[] positions;
        private int[] styles;
        private bool decorationsDirty;
        private bool repaintCells;

        protected override void OnPaint(PaintEventArgs e)
        {
            if (ClientSize.Width <= 0 || ClientSize.Height <= 0) return;
            if (frame == null || ClientSize != renderedClientSize) BuildRendering();
            if (repaintCells || decorationsDirty)
            {
                using (var graphics = Graphics.FromImage(frame))
                {
                    ConfigureBlit(graphics);
                    if (repaintCells)
                    {
                        int count = VisibleRows * CellsPerRow;
                        long now = motion.ElapsedMilliseconds;
                        for (int index = 0; index < count; index++) PaintTile(graphics, index, now);
                    }
                    if (decorationsDirty) DrawDecorations(graphics);
                }
                repaintCells = decorationsDirty = false;
            }

            var dirty = Rectangle.Intersect(frameBounds, e.ClipRectangle);
            if (dirty.Width == 0 || dirty.Height == 0) return;
            ConfigureBlit(e.Graphics);
            e.Graphics.DrawImage(frame, dirty, dirty.X - frameBounds.X, dirty.Y - frameBounds.Y,
                dirty.Width, dirty.Height, GraphicsUnit.Pixel);
        }

        private static void ConfigureBlit(Graphics graphics)
        {
            graphics.CompositingMode = CompositingMode.SourceCopy;
            graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
        }

        private void BuildRendering()
        {
            ReleaseRendering();
            float scale = LayoutScale;
            int width = Math.Max(1, (int)Math.Round(BoardWidth * scale));
            int height = Math.Max(1, (int)Math.Round(BoardHeight * scale));
            frameBounds = new Rectangle((ClientSize.Width - width) / 2, (ClientSize.Height - height) / 2, width, height);
            renderedClientSize = ClientSize;
            frame = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
            lampSides = new int[VisibleRows];
            for (int i = 0; i < lampSides.Length; i++) lampSides[i] = -2;
            if (tileFont == null) tileFont = new FraTileFont(Alphabet);
            using (var graphics = Graphics.FromImage(frame))
            {
                graphics.Clear(BackColor);
                graphics.ScaleTransform(scale, scale);
                DrawChassis(graphics);
            }

            int tileWidth = Math.Max(1, (int)Math.Round(CellFaceWidth * scale));
            // Fit the dial to one shared cap height. Wide outlines fit inside individual faces.
            float em = tileFont.EmForCapHeight(RowHeight * scale * CapHeightToRow);
            float minuteEm = em * MinuteScale;
            float capHeight;
            using (var capital = tileFont.CreatePath('H', em))
                capHeight = capital.GetBounds().Height;
            int maxFaceHeight = Math.Max(1, (int)((RowHeight - 1f) * scale));
            int tileHeight = Math.Min(maxFaceHeight, (int)Math.Ceiling(capHeight / CapHeightToFace));
            float textTop = (tileHeight - capHeight) / 2;
            float faceTop = (RowHeight * scale - tileHeight) / 2;
            sprites = new[] {
                new TileSprites(tileFont, tileWidth, tileHeight, scale, em, textTop, LetterColor),
                new TileSprites(tileFont, tileWidth, tileHeight, scale, em, textTop, EstimateColor),
                new TileSprites(tileFont, tileWidth, tileHeight, scale, minuteEm, textTop, LetterColor),
                new TileSprites(tileFont, tileWidth, tileHeight, scale, minuteEm, textTop, EstimateColor)
            };
            positions = new Point[VisibleRows * CellsPerRow];
            styles = new int[positions.Length];
            var faces = new Rectangle[positions.Length];
            int index = 0;
            for (int panel = 0; panel < Panels; panel++)
            for (int row = 0; row < PanelRows; row++)
            for (int column = 0; column < Widths.Length; column++)
            for (int cell = 0; cell < Widths[column]; cell++, index++)
            {
                int slot = column == CounterColumn && cell >= CounterBankWidth ? cell + 1 : cell;
                var x = PanelLeft(panel) + Columns[column] + slot * CellPitch;
                var y = PanelTop(panel) + RowTop + row * RowHeight;
                positions[index] = new Point((int)Math.Round(x * scale), (int)Math.Round(y * scale + faceTop));
                styles[index] = column == 3 ? (cell < 2 ? 1 : 3) : column == 2 && cell >= 2 ? 2 : 0;
                faces[index] = new Rectangle(positions[index], new Size(tileWidth, tileHeight));
                renderedTiles[index] = 0;
            }
            using (var graphics = Graphics.FromImage(frame))
            using (var face = new SolidBrush(TileColor))
            using (var dash = new SolidBrush(LetterColor))
            {
                graphics.FillRectangles(face, faces);
                // The counter separator is painted on the board between two digit banks.
                int dashWidth = Math.Max(1, (int)Math.Round(4 * scale));
                int dashHeight = Math.Max(1, (int)Math.Round(1.15f * scale));
                for (int panel = 0; panel < Panels; panel++)
                for (int row = 0; row < PanelRows; row++)
                    graphics.FillRectangle(dash, (int)Math.Round((PanelLeft(panel) + CounterCenter) * scale - dashWidth / 2f),
                        (int)Math.Round((PanelTop(panel) + RowTop + (row + 0.5f) * RowHeight) * scale - dashHeight / 2f), dashWidth, dashHeight);
            }
            repaintCells = decorationsDirty = true;
        }

        private Rectangle PaintTile(Graphics graphics, int index, long now)
        {
            int phase = 0;
            long elapsed = now - due[index];
            if (current[index] != target[index] && elapsed > 0 && elapsed < FlipMilliseconds)
                phase = 1 + (int)(elapsed * TurningFrames / FlipMilliseconds);
            int key = Alphabet.IndexOf(current[index]) * FramesPerLetter + phase;
            if (renderedTiles[index] == key) return Rectangle.Empty;
            var sprite = sprites[styles[index]].Get(key);
            var position = positions[index];
            graphics.DrawImageUnscaled(sprite, position);
            renderedTiles[index] = key;
            return new Rectangle(position, sprite.Size);
        }

        private void UpdateMovingTiles(long now)
        {
            if (frame == null || renderedClientSize != ClientSize)
            {
                foreach (int index in movingCells) AdvanceTile(index, now);
                return;
            }
            var dirty = Rectangle.Empty;
            using (var graphics = Graphics.FromImage(frame))
            {
                ConfigureBlit(graphics);
                foreach (int index in movingCells)
                {
                    AdvanceTile(index, now);
                    var tile = PaintTile(graphics, index, now);
                    if (!tile.IsEmpty) dirty = dirty.IsEmpty ? tile : Rectangle.Union(dirty, tile);
                }
            }
            if (dirty.IsEmpty) return;
            dirty.Offset(frameBounds.Location);
            Invalidate(dirty);
        }

        private void TickAttention()
        {
            long elapsed = AttentionClock.ElapsedMilliseconds;
            if (frame != null && ClientSize == renderedClientSize)
            {
                using (var graphics = Graphics.FromImage(frame))
                using (var dirty = new Region(Rectangle.Empty))
                {
                    DrawAttention(graphics, FraRules.LampPhase(elapsed), DateTimeOffset.UtcNow, dirty);
                    Invalidate(dirty);
                }
            }
            ScheduleAttentionTick();
        }

        private void ScheduleAttentionTick()
        {
            int delay = FraRules.LampIntervalMs - (int)(AttentionClock.ElapsedMilliseconds % FraRules.LampIntervalMs);
            var now = DateTimeOffset.UtcNow;
            int first = page * VisibleRows;
            for (int i = first; i < Math.Min(flights.Count, first + VisibleRows); i++)
            {
                var due = FraRules.AttentionDue(flights[i]);
                if (!due.HasValue) continue;
                double milliseconds = (due.Value - now).TotalMilliseconds;
                if (milliseconds > 0 && milliseconds < delay) delay = (int)Math.Ceiling(milliseconds);
            }
            attentionTimer.Stop();
            attentionTimer.Interval = Math.Max(1, delay);
            attentionTimer.Start();
        }

        private void DrawAttention(Graphics graphics, int phase, DateTimeOffset now, Region dirty)
        {
            float scale = LayoutScale;
            var state = graphics.Save();
            graphics.ScaleTransform(scale, scale);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var slot = new SolidBrush(Color.FromArgb(21, 23, 24)))
            using (var lens = new SolidBrush(Color.FromArgb(35, 54, 46)))
            using (var glow = new SolidBrush(Color.FromArgb(82, 105, 246, 176)))
            using (var led = new SolidBrush(Color.FromArgb(105, 246, 176)))
            {
                for (int panel = 0; panel < Panels; panel++)
                for (int row = 0; row < PanelRows; row++)
                {
                    int visible = panel * PanelRows + row;
                    int index = page * VisibleRows + visible;
                    int side = index < flights.Count ? FraRules.LampSide(flights[index], now, phase) : -1;
                    if (lampSides[visible] == side) continue;
                    lampSides[visible] = side;
                    float x = PanelLeft(panel) + LampLeft;
                    float y = PanelTop(panel) + RowTop + row * RowHeight;
                    float lampTop = y + RowHeight / 2 - 2;
                    graphics.FillRectangle(slot, x, y, LampWidth, RowHeight - 1);
                    graphics.FillEllipse(lens, x + 2, lampTop, 4, 4);
                    graphics.FillEllipse(lens, x + 11, lampTop, 4, 4);
                    if (side >= 0)
                    {
                        float lit = x + 2 + side * 9;
                        graphics.FillEllipse(glow, lit - 1, lampTop - 1, 6, 6);
                        graphics.FillEllipse(led, lit, lampTop, 4, 4);
                    }
                    if (dirty != null)
                        dirty.Union(Rectangle.FromLTRB(frameBounds.X + (int)Math.Floor(x * scale),
                            frameBounds.Y + (int)Math.Floor(y * scale),
                            frameBounds.X + (int)Math.Ceiling((x + LampWidth) * scale),
                            frameBounds.Y + (int)Math.Ceiling((y + RowHeight - 1) * scale)));
                }
            }
            graphics.Restore(state);
        }

        private void DrawDecorations(Graphics graphics)
        {
            graphics.CompositingMode = CompositingMode.SourceOver;
            DrawAttention(graphics, FraRules.LampPhase(AttentionClock.ElapsedMilliseconds), DateTimeOffset.UtcNow, null);
            float scale = LayoutScale;
            float statusTop = BoardHeight - StatusBarHeight;
            float textTop = statusTop + (Panels == 1 ? 1 : 3);
            graphics.ScaleTransform(scale, scale);
            graphics.SetClip(new RectangleF(0, 0, BoardWidth, BoardHeight));
            graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            using (var ink = new SolidBrush(LetterColor))
            using (var background = new SolidBrush(BackColor))
            using (var caption = new Font("Segoe UI", Panels == 1 ? 8.5f : 10f, FontStyle.Regular, GraphicsUnit.Pixel))
            {
                bool stale = updated.HasValue && (failures > 0 || DateTimeOffset.UtcNow - updated.Value > TimeSpan.FromMinutes(3));
                string status = demo ? "DEMO  /  F5 REPLAY" : updated.HasValue ?
                    (stale ? "STALE  /  " : "") + sourceCode + "  " + TimeZoneInfo.ConvertTime(updated.Value, sourceZone).ToString("HH:mm:ss") :
                    sourceCode + (failures > 0 ? "  /  SOURCE UNAVAILABLE" : "  /  CONNECTING");
                if (!demo && updated.HasValue && !stale && flights.Count == 0) status += "  /  NO DEPARTURES";
                if (TerminalOnly) status += "  /  TERMINAL 1";
                if (!tileFont.IsUnivers) status += "  /  UNIVERS 57 NOT LOADED";
                graphics.FillRectangle(background, 0, statusTop, BoardWidth, StatusBarHeight);
                graphics.DrawString(status, caption, ink, RailWidth + 7, textTop);
                if (CanTurn)
                {
                    string pages = (page + 1) + " / " + PageCount;
                    graphics.DrawString(pages, caption, ink, BoardWidth - RailWidth - graphics.MeasureString(pages, caption).Width, textTop);
                }
            }
        }

        private void ReleaseRendering()
        {
            if (frame != null) { frame.Dispose(); frame = null; }
            if (sprites != null)
            {
                foreach (var sprite in sprites) sprite.Dispose();
                sprites = null;
            }
        }

        private void DrawChassis(Graphics g)
        {
            using (var metal = new SolidBrush(Color.FromArgb(92, 94, 99)))
            using (var panelFill = new SolidBrush(Color.FromArgb(40, 42, 43)))
            using (var blue = new SolidBrush(Color.FromArgb(57, 67, 150)))
            using (var amber = new SolidBrush(Color.FromArgb(255, 184, 71)))
            using (var metalEdge = new Pen(Color.FromArgb(161, 163, 169)))
            using (var rowDivider = new Pen(Color.FromArgb(63, 65, 66), 0.45f))
            using (var german = new Font("Arial", HeaderFontSize, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var english = new Font("Arial", HeaderFontSize, FontStyle.Bold | FontStyle.Italic, GraphicsUnit.Pixel))
            using (var departureGerman = new Font("Arial", 8.3f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var departureEnglish = new Font("Arial", 8.3f, FontStyle.Bold | FontStyle.Italic, GraphicsUnit.Pixel))
            using (var info = new Font("Georgia", 13, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var format = new StringFormat(StringFormat.GenericTypographic))
            {
                int germanTop = GermanHeaderTop - HeaderReduction;
                int englishTop = EnglishHeaderTop - HeaderReduction;
                g.FillRectangle(metal, 0, 0, BoardWidth, BoardHeight - StatusBarHeight);
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                for (int panel = 0; panel < Panels; panel++)
                {
                    int x = PanelLeft(panel);
                    var panelState = g.Save();
                    g.TranslateTransform(0, PanelTop(panel));
                    float chassisBottom = PanelHeight;
                    g.DrawLine(metalEdge, x - 5, 2, x - 5, chassisBottom - 2);
                    g.FillRectangle(panelFill, x, 3, PanelWidth, chassisBottom - 7);
                    g.DrawRectangle(Pens.Black, x, 3, PanelWidth - 1, chassisBottom - 7);
                    for (int row = 0; row <= PanelRows; row++)
                    {
                        float y = RowTop + row * RowHeight - 0.5f;
                        g.DrawLine(rowDivider, x + 2, y, x + PanelWidth - 2, y);
                    }
                    for (int col = 0; col < Widths.Length; col++)
                    {
                        if (col == CounterColumn)
                        {
                            DrawCenteredHeader(g, German[col], german, x + CounterCenter, germanTop, format);
                            DrawCenteredHeader(g, English[col], english, x + CounterCenter, englishTop, format);
                            continue;
                        }
                        Brush color = col == 3 ? amber : Brushes.WhiteSmoke;
                        float header = x + Columns[col] + HeaderOffsets[col];
                        float limit = col + 1 < Columns.Length ? x + Columns[col + 1] + HeaderOffsets[col + 1] : x + PanelWidth;
                        DrawHeader(g, German[col], german, color, header, germanTop, limit - header - 3, format);
                        DrawHeader(g, English[col], english, color, header, englishTop, limit - header - 3, format);
                    }
                    g.DrawString("über", german, Brushes.WhiteSmoke, x + Columns[1] + ViaHeaderOffset, germanTop, format);
                    g.DrawString("via", english, Brushes.WhiteSmoke, x + Columns[1] + ViaHeaderOffset, englishTop, format);
                    float strip = chassisBottom - DepartureStripHeight - 2;
                    g.FillRectangle(blue, x + 1, strip, PanelWidth - 2, DepartureStripHeight);
                    g.DrawRectangle(metalEdge, x + 1, strip, PanelWidth - 3, DepartureStripHeight - 1);
                    var state = g.Save();
                    g.TranslateTransform(x + 50, strip + 1);
                    g.ScaleTransform(1.3f, 1.3f);
                    g.FillRectangle(Brushes.WhiteSmoke, 0, 3, 15, 14);
                    g.FillRectangle(Brushes.WhiteSmoke, 18, 3, 15, 14);
                    g.DrawString("i", info, blue, 5, 2, format);
                    g.FillPolygon(blue, new[] { new Point(20, 9), new Point(27, 9), new Point(31, 6),
                        new Point(32, 7), new Point(26, 13), new Point(24, 13), new Point(26, 11) });
                    g.DrawString("Abflug", departureGerman, Brushes.WhiteSmoke, 38, 0, format);
                    g.DrawString("Departures", departureEnglish, Brushes.WhiteSmoke, 38, 9, format);
                    g.Restore(state);
                    g.Restore(panelState);
                }
            }
        }

        private static void DrawCenteredHeader(Graphics g, string text, Font font, float center, int y, StringFormat format)
        {
            using (var path = new GraphicsPath())
            {
                path.AddString(text, font.FontFamily, (int)font.Style, font.Size, new PointF(0, y), format);
                var bounds = path.GetBounds();
                var state = g.Save();
                g.TranslateTransform(center - (bounds.Left + bounds.Right) / 2, 0);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.FillPath(Brushes.WhiteSmoke, path);
                g.Restore(state);
            }
        }

        private static void DrawHeader(Graphics g, string text, Font font, Brush color, float x, int y, float width, StringFormat format)
        {
            var state = g.Save();
            g.TranslateTransform(x, y);
            g.ScaleTransform(Math.Min(1, width / g.MeasureString(text, font, PointF.Empty, format).Width), 1);
            g.DrawString(text, font, color, 0, 0, format);
            g.Restore(state);
        }

        private sealed class TileSprites : IDisposable
        {
            private const int SmallGlyphScale = 4;
            private const int SmallFaceHeight = 22;
            private readonly Bitmap[] images = new Bitmap[Alphabet.Length * FramesPerLetter];
            private readonly int width, height;
            private readonly float scale;
            private readonly SolidBrush ink;
            private readonly FraTileFont font;
            private readonly float em;
            private readonly float offsetY;

            internal TileSprites(FraTileFont font, int width, int height, float scale, float em, float textTop, Color color)
            {
                this.width = width;
                this.height = height;
                this.scale = scale;
                this.font = font;
                ink = new SolidBrush(color);
                this.em = em;
                using (var reference = font.CreatePath('H', em))
                    offsetY = textTop - reference.GetBounds().Top;
            }

            internal Bitmap Get(int key)
            {
                var cached = images[key];
                if (cached != null) return cached;
                var bitmap = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
                int phase = key % FramesPerLetter;
                int letter = key / FramesPerLetter;
                if (phase == 0 && letter != 0 && height < SmallFaceHeight)
                    DrawSmallGlyph(bitmap, Alphabet[letter]);
                else using (var g = Graphics.FromImage(bitmap))
                {
                    g.Clear(TileColor);
                    if (phase != 0) DrawTurning(g, letter, phase);
                    else DrawSettled(g, Alphabet[letter]);
                }
                images[key] = bitmap;
                return bitmap;
            }

            private void DrawSmallGlyph(Bitmap target, char letter)
            {
                const int samplesPerPixel = SmallGlyphScale * SmallGlyphScale;
                using (var sample = new Bitmap(width * SmallGlyphScale, height * SmallGlyphScale, target.PixelFormat))
                {
                    using (var raster = Graphics.FromImage(sample))
                    {
                        raster.Clear(TileColor);
                        raster.ScaleTransform(SmallGlyphScale, SmallGlyphScale);
                        DrawSettled(raster, letter);
                    }

                    // Average only the subpixels covered by this pixel, once before caching.
                    var sourceData = sample.LockBits(new Rectangle(0, 0, sample.Width, sample.Height),
                        ImageLockMode.ReadOnly, sample.PixelFormat);
                    var targetData = target.LockBits(new Rectangle(0, 0, width, height),
                        ImageLockMode.WriteOnly, target.PixelFormat);
                    try
                    {
                        var input = new byte[sourceData.Stride * sample.Height];
                        var output = new byte[targetData.Stride * height];
                        Marshal.Copy(sourceData.Scan0, input, 0, input.Length);
                        for (int y = 0; y < height; y++)
                        for (int x = 0; x < width; x++)
                        {
                            int first = y * SmallGlyphScale * sourceData.Stride + x * SmallGlyphScale * 4;
                            int pixel = y * targetData.Stride + x * 4;
                            for (int channel = 0; channel < 3; channel++)
                            {
                                int sum = 0;
                                for (int dy = 0; dy < SmallGlyphScale; dy++)
                                for (int dx = 0; dx < SmallGlyphScale; dx++)
                                    sum += input[first + dy * sourceData.Stride + dx * 4 + channel];
                                output[pixel + channel] = (byte)((sum + samplesPerPixel / 2) / samplesPerPixel);
                            }
                            output[pixel + 3] = 255;
                        }
                        Marshal.Copy(output, 0, targetData.Scan0, output.Length);
                    }
                    finally
                    {
                        target.UnlockBits(targetData);
                        sample.UnlockBits(sourceData);
                    }
                }
            }

            private void DrawSettled(Graphics g, char letter)
            {
                if (letter == ' ') return;

                using (var path = font.CreatePath(letter, em))
                {
                    var bounds = path.GetBounds();
                    // An oversize outline fits its own face without shrinking the dial.
                    float fitWidth = Math.Min(bounds.Width, Math.Max(0.5f, width - scale * 0.15f));
                    float strokeWidth = font.HorizontalStrokeWidth(letter, bounds.Height);
                    if (height < SmallFaceHeight && strokeWidth < 1f / SmallGlyphScale) strokeWidth = 0;
                    float inkOffset = font.LargeGlyphInkOffset(letter, bounds.Height);
                    // A nearly horizontal stroke adds less width at rounded diagonal tips.
                    float insideWidth = fitWidth - strokeWidth * 0.55f - 2 * inkOffset;
                    float squeeze = insideWidth / bounds.Width;
                    using (var transform = new Matrix(squeeze, 0, 0, 1,
                        (width - insideWidth) / 2 - bounds.Left * squeeze,
                        offsetY))
                    {
                        path.Transform(transform);
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        g.FillPath(ink, path);
                    }
                    if (inkOffset > 0)
                    {
                        // Offset the fill instead of increasing the pen, which rounds out narrow gaps.
                        var state = g.Save();
                        g.TranslateTransform(-inkOffset, 0);
                        g.FillPath(ink, path);
                        g.TranslateTransform(2 * inkOffset, 0);
                        g.FillPath(ink, path);
                        g.Restore(state);
                    }
                    if (strokeWidth > 0)
                    {
                        using (var stroke = new Pen(ink, strokeWidth) { LineJoin = LineJoin.Round })
                        {
                            stroke.ScaleTransform(1, 0.15f);
                            g.DrawPath(stroke, path);
                        }
                    }
                }
            }

            private void DrawTurning(Graphics g, int letter, int phase)
            {
                var previous = Get(letter * FramesPerLetter);
                var following = Get(((letter + 1) % Alphabet.Length) * FramesPerLetter);
                int hinge = height / 2;
                if (hinge == 0) { g.DrawImageUnscaled(following, 0, 0); return; }
                ConfigureBlit(g);
                g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                var top = new Rectangle(0, 0, width, hinge);
                var bottom = new Rectangle(0, hinge, width, height - hinge);
                g.DrawImage(following, top, top, GraphicsUnit.Pixel);
                g.DrawImage(previous, bottom, bottom, GraphicsUnit.Pixel);

                bool lower = phase > TurningFrames / 2;
                var source = lower ? bottom : top;
                double progress = phase / (double)FramesPerLetter;
                int folded = Math.Max(1, (int)Math.Round(source.Height * Math.Abs(Math.Cos(progress * Math.PI))));
                var destination = new Rectangle(0, lower ? hinge : hinge - folded, width, folded);
                g.DrawImage(lower ? following : previous, destination, source, GraphicsUnit.Pixel);
                if (folded > 1 && folded < source.Height)
                    using (var edge = new SolidBrush(TurningEdgeColor))
                        g.FillRectangle(edge, 0, lower ? destination.Bottom - 1 : destination.Top,
                            width, Math.Max(1, (int)(scale / 4)));
            }

            public void Dispose()
            {
                foreach (var image in images) if (image != null) image.Dispose();
                ink.Dispose();
            }
        }
    }
}
