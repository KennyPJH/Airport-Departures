using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace PkxDepartures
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
        private readonly Dictionary<Tuple<string,int,int,float>,Bitmap> logoFrames = new Dictionary<Tuple<string,int,int,float>,Bitmap>();

        private void ClearLogoFrames()
        {
            foreach(var image in logoFrames.Values)image.Dispose();
            logoFrames.Clear();
        }

        private Bitmap LogoFrame(FlightCode code,Size size,float scale,float height)
        {
            var key=Tuple.Create(code.Airline,size.Width,size.Height,scale);
            Bitmap image;
            if(!logoFrames.TryGetValue(key,out image))
                logoFrames[key]=image=MakeStrip(size,scale,g=>DrawAirlineMark(g,code,new RectangleF(0,0,AirlineMarkSize,height)));
            return image;
        }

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
            ClearLogoFrames();
            foreach(var image in scaledLogos.Values)image.Dispose();scaledLogos.Clear();
            base.OnSizeChanged(e);
        }

        internal void TickSaver(long now)
        {
            if (!Visible || saverPage == null)
                return;
            Rectangle dirty=Rectangle.Empty;
            if (outgoingPage != null)
            {
                foreach (Rectangle rows in saverPage.Rows)
                    dirty=dirty.IsEmpty?rows:Rectangle.Union(dirty,rows);
            }
            else
            {
                foreach (SaverStrip strip in saverPage.Strips)
                    if (strip.NeedsPaint(now))
                        dirty=dirty.IsEmpty?strip.Bounds:Rectangle.Union(dirty,strip.Bounds);
            }
            if (clockMinute != ClockMinute())
                dirty=dirty.IsEmpty?saverPage.Clock:Rectangle.Union(dirty,saverPage.Clock);
            // One contiguous update avoids holes between numerous separately invalidated rectangles.
            if(!dirty.IsEmpty)Invalidate(dirty);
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
                codesStart = textStart = now + PageSlideTime;
                if(saverPage!=null)saverPage.RestartAnimations(codesStart.Value);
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
                            page.RowBands.Add(page.Pixels(index, new RectangleF(0, HeaderHeight + row * RowHeight, PanelWidth, RowHeight)));
                        page.Rows.Add(Rectangle.Union(page.RowBands[page.RowBands.Count - rows],
                            page.RowBands[page.RowBands.Count - 1]));
                    }
                }
                // Save the completed static pixels once, before any scrolling glyphs are composited.
                foreach(SaverStrip strip in page.Strips)strip.CaptureBackground(page.Image);
                page.Clock = Rectangle.Union(page.Pixels(0, new RectangleF(0,PanelHeight-FooterHeight,PanelWidth,FooterHeight)), page.Pixels(count-1,new RectangleF(0,PanelHeight-FooterHeight,PanelWidth,FooterHeight)));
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
            g.SmoothingMode = SmoothingMode.AntiAlias;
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
                for(int index=0;index<saverPage.PanelX.Length;index++) {
                    SetPanelTransform(g,saverPage,index);
                    DrawHdFooter(g,index<panels.Count?panels[index]:null,index,traffic==Traffic.International||(traffic==Traffic.Both&&index==0),false);
                }
            }
            clockMinute = minute;
        }

        private void CaptureCodes(FlightCode[] codes, RectangleF cell, Brush color)
        {
            SaverPage page = capturingPage;
            Rectangle bounds = page.Pixels(capturePanel, cell);
            var strip = new SaverStrip(bounds, codesStart ?? AnimationTime, codes.Length, SeparatorHeight(page));
            page.Strips.Add(strip);
            bool alternates=false;
            foreach(var code in codes)if(AirlineAlliances.For(code.Airline)!=null){alternates=true;break;}
            if (alternates) strip.AllianceImages = new Bitmap[codes.Length];
            for (int i = 0; i < codes.Length; i++)
            {
                FlightCode code = codes[i];
                strip.Images[i] = CodeFrame(code, code.Number, bounds.Size, page.Scale, cell.Height, color);
                if (alternates)
                {
                    string alliance = AirlineAlliances.For(code.Airline);
                    FlightCode alternate = alliance == null ? code : new FlightCode {Airline = "@" + alliance, Number = ""};
                    strip.AllianceImages[i] = CodeFrame(alternate, code.Number, bounds.Size, page.Scale, cell.Height, color);
                }
            }
        }

        private Bitmap CodeFrame(FlightCode mark, string number, Size size, float scale, float height, Brush color)
        {
            return MakeStrip(size, scale, g => {
                DrawAirlineMark(g, mark, new RectangleF(0, 0, size.Width / scale, height));
                DrawFlightNumber(g, number, color, new RectangleF(CodeTextInset, 0, size.Width / scale - CodeTextInset, height));
            });
        }

        private void CaptureBlinkingMark(FlightCode code,string alliance,RectangleF cell)
        {
            var page=capturingPage;
            var box=new RectangleF(cell.X,cell.Y,AirlineMarkSize,cell.Height);
            Rectangle bounds=page.Pixels(capturePanel,box);
            var strip=new SaverStrip(bounds,codesStart ?? AnimationTime,2,SeparatorHeight(page));
            strip.Instant=true;
            strip.OwnsImages=false;
            strip.Images[0]=LogoFrame(code,bounds.Size,page.Scale,cell.Height);
            var alternate=new FlightCode{Airline="@"+alliance,Number=""};
            strip.Images[1]=LogoFrame(alternate,bounds.Size,page.Scale,cell.Height);
            page.Strips.Add(strip);
        }

        private void CaptureMarquee(string value, Font font, Brush color, RectangleF cell, float width, long start)
        {
            SaverPage page = capturingPage;
            Rectangle bounds = page.Pixels(capturePanel, cell);
            var strip = new SaverStrip(bounds, start, 1, SeparatorHeight(page));
            strip.Transparent = true;
            page.Strips.Add(strip);
            int imageWidth = (int)Math.Ceiling((width + 2) * page.Scale);
            using(var rendered = MakeStrip(new Size(imageWidth, bounds.Height), page.Scale,
                g => DrawRun(g, value, font, color, new RectangleF(0, 0, width + 2, cell.Height), 0, width), true))
                strip.Images[0] = TrimMarquee(rendered);
            float gap=Math.Max(12f,font.Size*0.278f*3-CharacterTracking*2);
            strip.Stride = strip.Images[0].Width + Math.Max(1,(int)Math.Round(gap*page.Scale));
            strip.Speed = MarqueeSpeed * page.Scale;
        }

        private static Bitmap TrimMarquee(Bitmap image)
        {
            var data=image.LockBits(new Rectangle(Point.Empty,image.Size),ImageLockMode.ReadOnly,PixelFormat.Format32bppPArgb);
            int left=image.Width,right=-1;
            try {
                var row=new int[image.Width];
                for(int y=0;y<image.Height;y++) {
                    Marshal.Copy(IntPtr.Add(data.Scan0,y*data.Stride),row,0,row.Length);
                    for(int x=0;x<row.Length;x++)if((row[x]&unchecked((int)0xff000000))!=0) {left=Math.Min(left,x);right=Math.Max(right,x);}
                }
            } finally {image.UnlockBits(data);}
            if(right<left)return new Bitmap(image);
            left=Math.Max(0,left-1);right=Math.Min(image.Width,right+2);
            return image.Clone(new Rectangle(left,0,right-left,image.Height),PixelFormat.Format32bppPArgb);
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
                if(transparent)g.Clear(Color.Transparent);
                else g.FillRectangle(Surface, 0, 0, size.Width, size.Height);
                ConfigureSaverGraphics(g);
                g.ScaleTransform(scale, scale);
                draw(g);
            }
            return image;
        }

        private sealed class SaverPage : IDisposable
        {
            internal readonly Bitmap Image;
            internal readonly List<SaverStrip> Strips = new List<SaverStrip>();
            internal readonly List<Rectangle> Rows = new List<Rectangle>();
            internal readonly List<Rectangle> RowBands = new List<Rectangle>();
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

            internal void RestartAnimations(long time)
            {
                foreach(var strip in Strips)strip.Restart(time);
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

            internal void DrawStrips(Graphics target, Rectangle clip, long time)
            {
                foreach (SaverStrip strip in Strips)
                    if (clip.IntersectsWith(strip.Bounds))
                        strip.Draw(target, clip, time);
            }

            public void Dispose()
            {
                Image.Dispose();
                foreach (SaverStrip strip in Strips)
                    strip.Dispose();
            }
        }

        private sealed class SaverStrip : IDisposable
        {
            internal readonly Rectangle Bounds;
            private readonly Rectangle crop;
            internal readonly Bitmap[] Images;
            internal int Stride;
            internal float Speed;
            internal bool Transparent;
            internal bool Instant;
            internal bool OwnsImages = true;
            internal Bitmap[] AllianceImages;
            private Bitmap background;
            private long start;
            private int lastImage = -1;
            private int lastShift = -1;
            private int lastAlliance = -1;
            private int queuedImage=-1, queuedShift=-1, queuedAlliance=-1;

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
                if(Instant){shift=0;return (int)(elapsed/AllianceBlinkTime%Images.Length);}
                if (Images.Length > 1)
                {
                    float progress;
                    int current = CodeAt(elapsed, Images.Length, out progress);
                    shift = Math.Min(Bounds.Height - 1, (int)Math.Round(Bounds.Height * Ease(progress)));
                    return current;
                }
                double distance = Math.Max(0, elapsed-MarqueePause) * Speed / 1000;
                shift = (int)Math.Floor(distance % Math.Max(1,Stride));
                return 0;
            }

            internal void Restart(long time)
            {
                start=time;queuedImage=queuedShift=queuedAlliance=-1;
            }

            internal bool NeedsPaint(long now)
            {
                int shift;
                int index = GetFrame(now, out shift);
                int alliance=AllianceImages==null?0:AlliancePhase(now);
                bool changed=index!=queuedImage || shift!=queuedShift || alliance!=queuedAlliance;
                // Track the last REQUESTED frame independently of incidental/partial paint messages.
                // Drawing a small exposed region must never suppress the next complete logo update.
                if(changed){queuedImage=index;queuedShift=shift;queuedAlliance=alliance;}
                return changed;
            }

            private int AlliancePhase(long now){return ShowCodeAlliance(now-start,Images.Length)?1:0;}

            internal void CaptureBackground(Bitmap image)
            {
                if(Transparent)background=image.Clone(Bounds,PixelFormat.Format32bppPArgb);
            }

            internal void Draw(Graphics g, Rectangle clip, long now)
            {
                int shift;
                lastImage = GetFrame(now, out shift);
                lastShift = shift;
                lastAlliance = AlliancePhase(now);
                var images=AllianceImages!=null && lastAlliance==1?AllianceImages:Images;
                if (Images.Length > 1)
                {
                    DrawImage(g, clip, images[lastImage], Bounds.X, Bounds.Y - shift);
                    if (shift > 0)
                        // The entering code always starts with its airline, regardless of the outgoing phase.
                        DrawImage(g, clip, Images[(lastImage + 1) % Images.Length], Bounds.X, Bounds.Bottom - shift);
                }
                else
                {
                    Rectangle area=Rectangle.Intersect(clip,crop);
                    if(area.IsEmpty)return;
                    // Restore the exact gradient/border pixels, also when freezing an outgoing page.
                    if(background!=null)
                        Copy(g,background,new Rectangle(area.X-Bounds.X,area.Y-Bounds.Y,area.Width,area.Height),area.Location);
                    else g.FillRectangle(Surface,area);
                    GraphicsState state=g.Save();
                    if(Transparent)g.CompositingMode=CompositingMode.SourceOver;
                    for(int x=Bounds.X-shift;x<Bounds.Right;x+=Math.Max(1,Stride))
                        DrawImage(g,clip,Images[0],x,Bounds.Y);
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
                if(background!=null)background.Dispose();
                if(OwnsImages)foreach (Bitmap image in Images)
                    if (image != null)
                        image.Dispose();
                if(OwnsImages && AllianceImages!=null)foreach(Bitmap image in AllianceImages)if(image!=null)image.Dispose();
            }
        }
    }
}

