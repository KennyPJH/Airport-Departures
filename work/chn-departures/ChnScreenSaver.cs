using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
namespace ChnDepartures
{
    internal static class ChnScreenSaver
    {
        internal static readonly string[] Order={"PEK-T3-D","PEK-T3-I","PEK-T2-D","PEK-T2-I","PKX-D","PKX-I","CAN-T2-D","CAN-T2-I","CAN-T3-D","CAN-T3-I","XMN-T3-D","XMN-T3-I","XMN-T4-D","HKG-T1-I"};
        [STAThread] static void Main(string[] args)
        {
            Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            string[] option=(args.Length==0?"s":args[0]).TrimStart('/','-').Split(':');
            string value=option.Length>1?option[1]:args.Length>1?args[1]:"0";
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
        private readonly IntPtr parent;
        private readonly bool testing;
        private readonly SaverProfiles profiles;
        private readonly Func<SaverTarget[]> detectDisplays;
        readonly Timer timer=new Timer{Interval=33};readonly Stopwatch watch=Stopwatch.StartNew();
        readonly Dictionary<string,SaverSurface> screens=new Dictionary<string,SaverSurface>();
        readonly Point cursor=Cursor.Position;
        Bitmap frame=new Bitmap(1920,1080),outgoing;RoundTracker round=new RoundTracker();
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
            object owner=m.Id=="XMN"?(object)m.Board:m.Window;
            string name=m.Id=="XMN"?"page":m.Id=="HKG"?"pageIndex":s.International?"internationalPage":"domesticPage";
            var rows=AirportModule.Get(owner,m.Id=="XMN"?"visibleFlights":m.Id=="HKG"?"pages":s.International?"internationalPages":"domesticPages") as ICollection;
            if(rows==null||rows.Count==0)return null;
            return Convert.ToString(AirportModule.Get(owner,name))+"|"+Convert.ToString(AirportModule.Get(owner,"english"))+"|"+Convert.ToString(AirportModule.Get(owner,"nativeLanguage"));
        }
        internal void Advance()
        {
            if (source == null) return;
            foreach(var surface in screens.Values)surface.Outgoing=null;
            if(outgoing!=null)outgoing.Dispose();outgoing=(Bitmap)frame.Clone();
            selection=(selection+1)%ChnScreenSaver.Order.Length;source.SelectFlight(ChnScreenSaver.Order[selection]);
            AirportModule m=source.Module;m.Restore(new ModulePreferences{Panels=m.Id=="PEK_T2"?4:3,Portrait=false});
            object owner=m.Id=="XMN"?(object)m.Board:m.Window;
            foreach(string name in new[]{"english","nativeLanguage"})AirportModule.Set(owner,name,false);
            foreach(string name in new[]{"page","pageIndex","domesticPage","internationalPage"})AirportModule.Set(owner,name,0);
            if(m.Id=="XMN"){AirportModule.Call(m.Board,"ToggleLanguage");AirportModule.Call(m.Board,"ToggleLanguage");}
            else if(m.Id=="HKG")AirportModule.Call(m.Window,"ShowLanguage",false);
            else AirportModule.Call(m.Window,"ShowLanguage",false,false);
            source.EnterSaverMode();round=new RoundTracker();selectedAt=watch.ElapsedMilliseconds;transitionAt=selectedAt;
        }
        internal void Tick()
        {
            if(stopping)return;long now=watch.ElapsedMilliseconds;
            if(parent!=IntPtr.Zero&&!IsWindow(parent)){ExitThread();return;}
            if(parent==IntPtr.Zero&&(Math.Abs(Cursor.Position.X-cursor.X)>6||Math.Abs(Cursor.Position.Y-cursor.Y)>6)){ExitThread();return;}
            if(now-scanAt>=1000){FitScreens();scanAt=now;}
            if (source == null) return;
            string state=source.Module==null?null:State(source.Module,source.Selection);
            if(round.Observe(state)||(state==null&&now-selectedAt>45000))Advance();
            if(source.Module!=null)
                using(var g=Graphics.FromImage(frame))
                {
                    g.Clear(source.Module.Board.BackColor);
                    source.Module.Board.GetType().GetMethod("OnPaint",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(
                        source.Module.Board,new object[]{new PaintEventArgs(g,new Rectangle(Point.Empty,frame.Size))});
                }
            float progress=Math.Min(1,(watch.ElapsedMilliseconds-transitionAt)/650f);
            if(progress>=1&&outgoing!=null){foreach(var surface in screens.Values)surface.Outgoing=null;outgoing.Dispose();outgoing=null;}
            foreach (var screen in screens.Values.Where(screen => screen.CustomDisplay == null))
            {
                screen.Frame = frame;
                screen.Outgoing = outgoing;
                screen.Progress = progress;
                screen.Invalidate();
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
            if (screens.Values.Any(screen => screen.CustomDisplay == null))
            {
                if (source == null) StartRotation();
            }
            else StopRotation();
        }

        private void StartRotation()
        {
            selection = 0;
            selectedAt = watch.ElapsedMilliseconds;
            transitionAt = selectedAt - 1000;
            round = new RoundTracker();
            source = new MainWindow(testing, ChnScreenSaver.Order[0]);
            source.EnterSaverMode();
            source.StartPosition = FormStartPosition.Manual;
            source.Location = new Point(-30000, -30000);
            source.Opacity = 0;
            source.Show();
            source.EnterSaverMode();
        }

        private void StopRotation()
        {
            if (source == null) return;
            source.Close();
            source.Dispose();
            source = null;
            if (outgoing != null) { outgoing.Dispose(); outgoing = null; }
        }

        public bool PreFilterMessage(ref Message m){if(m.Msg==0x100||m.Msg==0x104||m.Msg==0x201||m.Msg==0x204||m.Msg==0x207||m.Msg==0x20A||m.Msg==0x20B||m.Msg==0x20E){ExitThread();return true;}return false;}
        protected override void ExitThreadCore(){if(stopping)return;stopping=true;timer.Stop();Application.RemoveMessageFilter(this);if(parent==IntPtr.Zero)Cursor.Show();foreach(var s in screens.Values)s.Dispose();screens.Clear();StopRotation();timer.Dispose();frame.Dispose();base.ExitThreadCore();}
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
        internal SaverSurface(IntPtr parent){this.parent=parent;FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;AutoScaleMode=AutoScaleMode.None;DoubleBuffered=true;BackColor=Color.Black;if(parent==IntPtr.Zero)TopMost=true;else TopLevel=false;}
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
        protected override void OnPaint(PaintEventArgs e){if(Frame==null)return;e.Graphics.InterpolationMode=InterpolationMode.Bilinear;Rectangle r=Fit(ClientSize,Frame.Size);if(Outgoing==null){e.Graphics.DrawImage(Frame,r);return;}float p=Math.Max(0,Math.Min(1,Progress));p=p*p*(3-2*p);var state=e.Graphics.Save();e.Graphics.SetClip(r);int move=(int)Math.Round(r.Height*p);var old=r;old.Y-=move;var next=r;next.Y+=r.Height-move;e.Graphics.DrawImage(Outgoing,old);e.Graphics.DrawImage(Frame,next);e.Graphics.Restore(state);}
    }
}
