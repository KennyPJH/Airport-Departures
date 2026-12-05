using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.CompilerServices;
using System.Windows.Forms;
using PkxDepartures;
namespace ChnDepartures
{
    internal static class ChnScreenSaver
    {
        internal static readonly string[] Order={"PEK-T3-D","PEK-T3-I","PEK-T2-D","PEK-T2-I","PKX-D","PKX-I","CAN-T2-D","CAN-T2-I","CAN-T3-D","CAN-T3-I","XMN-T3-D","XMN-T3-I","XMN-T4-D","HKG-T1-I"};
        [STAThread] static void Main(string[] args)
        {
            FidsModuleLoader.Register();
            Run(args);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Run(string[] args)
        {
            Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            string[] option=(args.Length==0?"s":args[0]).TrimStart('/','-').Split(':');
            string value=option.Length>1?option[1]:args.Length>1?args[1]:"0";
            if (!Program.CheckRuntime(!option[0].Equals("p", StringComparison.OrdinalIgnoreCase))) return;
            if(option[0].Equals("c",StringComparison.OrdinalIgnoreCase)){SaverOptions.ShowSettings();return;}
            long number;IntPtr parent=IntPtr.Zero;
            if(option[0].Equals("p",StringComparison.OrdinalIgnoreCase)){if(!long.TryParse(value,out number)||!IsWindow(new IntPtr(number)))return;parent=new IntPtr(number);}
            else if(!option[0].Equals("s",StringComparison.OrdinalIgnoreCase))return;
            IntPtr context=IntPtr.Zero;
            if(parent!=IntPtr.Zero)try{context=SetThreadDpiAwarenessContext(GetWindowDpiAwarenessContext(parent));}catch(EntryPointNotFoundException){}
            try{Application.Run(new SaverSession(parent));}finally{if(context!=IntPtr.Zero)SetThreadDpiAwarenessContext(context);}
        }
        [DllImport("user32.dll")]static extern bool IsWindow(IntPtr hwnd);
        [DllImport("user32.dll")]static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
        [DllImport("user32.dll")]static extern IntPtr GetWindowDpiAwarenessContext(IntPtr hwnd);
    }
    internal sealed class RoundTracker
    {
        string first;bool left;
        internal bool Observe(string state){if(state==null)return false;if(first==null){first=state;return false;}if(state!=first)left=true;return left&&state==first;}
    }
    internal sealed class SaverSession:ApplicationContext,IMessageFilter
    {
        private MainWindow source;
        private XmnBoard xiamen;
        private long xiamenTickAt;
        internal string RotationSelection { get { return ChnScreenSaver.Order[selection]; } }
        private bool RotationActive { get { return source != null || xiamen != null; } }
        private readonly IntPtr parent;
        private readonly bool testing;
        private readonly SaverProfiles profiles;
        private readonly Func<SaverTarget[]> detectDisplays;
        readonly Timer timer=new Timer{Interval=15};readonly Stopwatch watch=Stopwatch.StartNew();
        readonly Dictionary<string,SaverSurface> screens=new Dictionary<string,SaverSurface>();
        readonly Point cursor=Cursor.Position;
        private static readonly Size RotationAspect = new Size(16, 9);
        private Bitmap frame, outgoing;
        private Control rotationBoard;
        private MethodInfo paintBoard;
        private Rectangle dirtyFrame;
        RoundTracker round=new RoundTracker();
        int selection;long selectedAt,transitionAt=-1000,scanAt;bool stopping;
        internal SaverSession(IntPtr parent, bool testing = false, SaverProfiles profiles = null, Func<SaverTarget[]> detectDisplays = null)
        {
            this.parent = parent;
            this.testing = testing;
            this.profiles = profiles ?? (testing ? new SaverProfiles() : SaverProfiles.LoadUser());
            this.detectDisplays = detectDisplays ?? DetectDisplays;
            FitScreens();
            if(parent==IntPtr.Zero){Cursor.Hide();Application.AddMessageFilter(this);}
            timer.Tick+=(s,e)=>Tick();if(!testing)timer.Start();
        }
        internal static string State(AirportModule m,FlightSelection s)
        {
            object owner=m.Window;
            string name=m.Id=="HKG"?"pageIndex":s.International?"internationalPage":"domesticPage";
            var rows=AirportModule.Get(owner,m.Id=="HKG"?"pages":s.International?"internationalPages":"domesticPages") as ICollection;
            if(rows==null||rows.Count==0)return null;
            return Convert.ToString(AirportModule.Get(owner,name))+"|"+Convert.ToString(AirportModule.Get(owner,"english"))+"|"+Convert.ToString(AirportModule.Get(owner,"nativeLanguage"));
        }
        internal void Advance()
        {
            if (!RotationActive) return;
            ClearOutgoing();
            outgoing = (Bitmap)frame.Clone();
            selection=(selection+1)%ChnScreenSaver.Order.Length;
            SelectRotationDisplay();
            dirtyFrame = new Rectangle(Point.Empty, frame.Size);
            round=new RoundTracker();selectedAt=watch.ElapsedMilliseconds;transitionAt=selectedAt;
        }

        private void SelectRotationDisplay()
        {
            var item = AirportCatalog.Selection(RotationSelection);
            if (item.Module == "XMN")
            {
                StopLegacyDisplay();
                if (xiamen == null)
                {
                    xiamen = new XmnBoard { Size = frame.Size };
                    xiamen.ConfigureLayout(DisplayLayout.Single, false);
                    if (testing) xiamen.ToggleDemo();
                    else xiamen.Activate(true);
                }
                if (xiamen.English) xiamen.ToggleLanguage();
                xiamen.SelectFilter((XmnFilter)Enum.Parse(typeof(XmnFilter), item.Filter));
                xiamenTickAt = 0;
                WatchRotationBoard(xiamen);
                return;
            }

            StopXiamenDisplay();
            if (source == null) StartLegacyDisplay(item.Id);
            else source.SelectFlight(item.Id);
            AirportModule m=source.Module;m.Restore(new ModulePreferences{Panels=m.Id=="PEK_T2"?4:3});
            object owner=m.Window;
            foreach(string name in new[]{"english","nativeLanguage"})AirportModule.Set(owner,name,false);
            foreach(string name in new[]{"page","pageIndex","domesticPage","internationalPage"})AirportModule.Set(owner,name,0);
            if(m.Id=="HKG")AirportModule.Call(m.Window,"ShowLanguage",false);
            else AirportModule.Call(m.Window,"ShowLanguage",false,false);
            source.EnterSaverMode(frame.Size);
            WatchRotationBoard(m.Board);
        }

        private void WatchRotationBoard(Control board)
        {
            if (rotationBoard == board) return;
            if (rotationBoard != null) rotationBoard.Invalidated -= RotationInvalidated;
            rotationBoard = board;
            paintBoard = board == null ? null : board.GetType().GetMethod("OnPaint", BindingFlags.Instance | BindingFlags.NonPublic);
            if (rotationBoard != null) rotationBoard.Invalidated += RotationInvalidated;
        }

        private void RotationInvalidated(object sender, InvalidateEventArgs args)
        {
            var area = Rectangle.Intersect(args.InvalidRect, new Rectangle(Point.Empty, frame.Size));
            if (area.Width > 0 && area.Height > 0)
                dirtyFrame = dirtyFrame.IsEmpty ? area : Rectangle.Union(dirtyFrame, area);
        }

        private void ClearOutgoing()
        {
            foreach (var surface in screens.Values) surface.Outgoing = null;
            if (outgoing != null) outgoing.Dispose();
            outgoing = null;
        }

        private async void TickXiamen(XmnBoard board)
        {
            await board.TickAsync();
            if (board == xiamen && frame != null)
                dirtyFrame = new Rectangle(Point.Empty, frame.Size);
        }
        internal void Tick()
        {
            if(stopping)return;long now=watch.ElapsedMilliseconds;
            if(parent!=IntPtr.Zero&&!IsWindow(parent)){ExitThread();return;}
            if(parent==IntPtr.Zero&&(Math.Abs(Cursor.Position.X-cursor.X)>6||Math.Abs(Cursor.Position.Y-cursor.Y)>6)){ExitThread();return;}
            if(now-scanAt>=1000){FitScreens();scanAt=now;}
            if (!RotationActive) return;
            if (xiamen != null && now >= xiamenTickAt)
            {
                xiamenTickAt = now + 250;
                TickXiamen(xiamen);
            }
            var module = source == null ? null : source.Module;
            string state = xiamen != null ? xiamen.RotationState : module == null ? null : State(module, source.Selection);
            if(round.Observe(state)||(state==null&&now-selectedAt>45000))Advance();
            var updated = dirtyFrame;
            dirtyFrame = Rectangle.Empty;
            if (!updated.IsEmpty && rotationBoard != null)
            {
                using (var graphics = Graphics.FromImage(frame))
                using (var background = new SolidBrush(rotationBoard.BackColor))
                {
                    graphics.SetClip(updated);
                    if (xiamen != null) xiamen.PaintFrame(graphics);
                    else
                    {
                        graphics.FillRectangle(background, updated);
                        paintBoard.Invoke(rotationBoard, new object[] { new PaintEventArgs(graphics, updated) });
                    }
                }
            }

            bool transitioning = outgoing != null;
            if (!transitioning && updated.IsEmpty) return;
            float progress = Math.Min(1, (watch.ElapsedMilliseconds - transitionAt) / 650f);
            if (transitioning && progress >= 1) ClearOutgoing();
            foreach (var screen in screens.Values.Where(screen => screen.CustomDisplay == null))
            {
                screen.Frame = frame;
                screen.Outgoing = outgoing;
                screen.Progress = progress;
                if (transitioning) screen.Invalidate();
                else screen.InvalidateFrame(updated);
            }
        }

        private SaverTarget[] DetectDisplays()
        {
            if (parent == IntPtr.Zero)
                return Screen.AllScreens.Select(screen => new SaverTarget(screen.DeviceName, screen.Bounds, IntPtr.Zero)).ToArray();
            NativeRect rectangle;
            if (!GetClientRect(parent, out rectangle)) return new SaverTarget[0];
            var screenId = Screen.PrimaryScreen.DeviceName;
            return new[] { new SaverTarget(screenId, Rectangle.FromLTRB(rectangle.Left, rectangle.Top, rectangle.Right, rectangle.Bottom), parent) };
        }

        internal void FitScreens()
        {
            var displays = detectDisplays();
            var names = new HashSet<string>(displays.Select(display => display.Device), StringComparer.OrdinalIgnoreCase);
            foreach (string key in screens.Keys.ToArray())
                if (!names.Contains(key)) { screens[key].Dispose(); screens.Remove(key); }
            foreach (var display in displays)
            {
                SaverSurface surface;
                if (!screens.TryGetValue(display.Device, out surface))
                {
                    surface = new SaverSurface(display.Parent) { Bounds = display.Bounds };
                    screens.Add(display.Device, surface);
                    surface.Show();
                    var profile = profiles.Get(display.Device);
                    if (profile != null) surface.ShowProfile(profile, testing);
                }
                if (surface.Bounds != display.Bounds) surface.Bounds = display.Bounds;
            }
            var renderSize = screens.Values.Where(screen => screen.CustomDisplay == null)
                .Select(screen => SaverSurface.Fit(screen.ClientSize, RotationAspect).Size)
                .Where(size => size.Width > 0 && size.Height > 0)
                .OrderByDescending(size => size.Width).FirstOrDefault();
            if (renderSize.IsEmpty)
            {
                StopRotation();
                return;
            }

            if (frame == null || frame.Size != renderSize)
            {
                ClearOutgoing();
                foreach (var screen in screens.Values) screen.Frame = null;
                if (frame != null) frame.Dispose();
                frame = new Bitmap(renderSize.Width, renderSize.Height);
                if (source != null) source.EnterSaverMode(renderSize);
                if (xiamen != null) xiamen.Size = renderSize;
                dirtyFrame = new Rectangle(Point.Empty, renderSize);
            }
            if (!RotationActive) StartRotation();
            if (screens.Values.Any(screen => screen.CustomDisplay == null && screen.Frame == null))
                dirtyFrame = new Rectangle(Point.Empty, renderSize);
        }

        private void StartRotation()
        {
            selection = 0;
            selectedAt = watch.ElapsedMilliseconds;
            transitionAt = selectedAt - 1000;
            round = new RoundTracker();
            StartLegacyDisplay(RotationSelection);
        }

        private void StartLegacyDisplay(string id)
        {
            source = new MainWindow(testing, id);
            source.EnterSaverMode(frame.Size);
            source.StartPosition = FormStartPosition.Manual;
            source.Location = new Point(-30000, -30000);
            source.Opacity = 0;
            source.Show();
            if (source.Module == null) source.SelectFlight(id);
            source.EnterSaverMode(frame.Size);
            WatchRotationBoard(source.Module.Board);
        }

        private void StopRotation()
        {
            WatchRotationBoard(null);
            StopLegacyDisplay();
            StopXiamenDisplay();
            ClearOutgoing();
            if (frame != null) { frame.Dispose(); frame = null; }
        }

        private void StopLegacyDisplay()
        {
            if (source == null) return;
            source.Close();
            source.Dispose();
            source = null;
        }

        private void StopXiamenDisplay()
        {
            if (xiamen == null) return;
            xiamen.Dispose();
            xiamen = null;
        }

        public bool PreFilterMessage(ref Message m){if(m.Msg==0x100||m.Msg==0x104||m.Msg==0x201||m.Msg==0x204||m.Msg==0x207||m.Msg==0x20A||m.Msg==0x20B||m.Msg==0x20E){ExitThread();return true;}return false;}
        protected override void ExitThreadCore(){if(stopping)return;stopping=true;timer.Stop();Application.RemoveMessageFilter(this);if(parent==IntPtr.Zero)Cursor.Show();foreach(var s in screens.Values)s.Dispose();screens.Clear();StopRotation();timer.Dispose();base.ExitThreadCore();}
        [StructLayout(LayoutKind.Sequential)]struct NativeRect{internal int Left,Top,Right,Bottom;}
        [DllImport("user32.dll")]static extern bool GetClientRect(IntPtr hwnd,out NativeRect r);
        [DllImport("user32.dll")]static extern bool IsWindow(IntPtr hwnd);
    }
    internal sealed class SaverTarget
    {
        internal readonly string Device;
        internal readonly Rectangle Bounds;
        internal readonly IntPtr Parent;

        internal SaverTarget(string device, Rectangle bounds, IntPtr parent)
        { Device = device; Bounds = bounds; Parent = parent; }
    }
    internal sealed class SaverSurface:Form
    {
        readonly IntPtr parent;internal Bitmap Frame,Outgoing;internal float Progress;
        internal MainWindow CustomDisplay { get; private set; }
        internal SaverSurface(IntPtr parent){this.parent=parent;FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;AutoScaleMode=AutoScaleMode.None;DoubleBuffered=true;ResizeRedraw=true;BackColor=Color.Black;if(parent==IntPtr.Zero)TopMost=true;else TopLevel=false;}
        internal void ShowProfile(SaverProfile profile, bool testing)
        {
            CustomDisplay = new MainWindow(testing: testing, integrated: true);
            CustomDisplay.SetSaverProfile(profile);
            Controls.Add(CustomDisplay);
            CustomDisplay.Show();
        }
        protected override bool ShowWithoutActivation{get{return true;}}
        protected override CreateParams CreateParams{get{var p=base.CreateParams;if(parent!=IntPtr.Zero){p.Parent=parent;p.Style=(p.Style&~unchecked((int)0x80000000))|0x40000000;}return p;}}
        internal static Rectangle Fit(Size area,Size image){float scale=Math.Min(area.Width/(float)image.Width,area.Height/(float)image.Height);int w=(int)Math.Round(image.Width*scale),h=(int)Math.Round(image.Height*scale);return new Rectangle((area.Width-w)/2,(area.Height-h)/2,w,h);}
        internal void InvalidateFrame(Rectangle changed)
        {
            var target = Fit(ClientSize, Frame.Size);
            if (target.Size == Frame.Size)
            {
                changed.Offset(target.Location);
                Invalidate(changed);
            }
            else Invalidate(target);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Frame == null) return;
            var canvas = Fit(ClientSize, Frame.Size);
            if (canvas.Width == 0 || canvas.Height == 0) return;
            var graphics = e.Graphics;
            if (canvas.Size != Frame.Size) graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            if (Outgoing == null)
            {
                DrawFrame(graphics, Frame, canvas, e.ClipRectangle);
                return;
            }

            float progress = Math.Max(0, Math.Min(1, Progress));
            progress = progress * progress * (3 - 2 * progress);
            int move = (int)Math.Round(canvas.Height * progress);
            var state = graphics.Save();
            graphics.SetClip(canvas, CombineMode.Intersect);
            var old = canvas;
            old.Offset(0, -move);
            var next = canvas;
            next.Offset(0, canvas.Height - move);
            DrawFrame(graphics, Outgoing, old, e.ClipRectangle);
            DrawFrame(graphics, Frame, next, e.ClipRectangle);
            graphics.Restore(state);
        }

        private static void DrawFrame(Graphics graphics, Bitmap bitmap, Rectangle target, Rectangle clip)
        {
            if (target.Size != bitmap.Size)
            {
                graphics.DrawImage(bitmap, target);
                return;
            }

            var visible = Rectangle.Intersect(target, clip);
            if (visible.Width == 0 || visible.Height == 0) return;
            var source = visible;
            source.Offset(-target.X, -target.Y);
            graphics.DrawImage(bitmap, visible, source, GraphicsUnit.Pixel);
        }
    }
}
