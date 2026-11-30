using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using System.Threading;
using System.Threading.Tasks;

namespace ChnDepartures
{
    internal sealed class ModuleStatus
    {
        internal bool Updating, Failed, Demo;
        internal DateTime? Updated;
    }

    internal sealed class ModulePreferences
    {
        internal int Panels;
        internal bool Portrait;
    }

    internal sealed class AirportModule : IDisposable
    {
        private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private static readonly Dictionary<string, Assembly> Loaded = new Dictionary<string, Assembly>();
        internal readonly string Id;
        internal readonly Form Window;
        internal readonly Control Board;
        internal readonly ContextMenuStrip Menu;
        internal bool Started { get; private set; }
        private readonly bool testing;
        private bool disposed;

        internal static Assembly AssemblyFor(string id)
        {
            Assembly result;
            if (Loaded.TryGetValue(id, out result)) return result;
            using (var stream = typeof(AirportModule).Assembly.GetManifestResourceStream("Chn.Module." + id))
            {
                if (stream == null) throw new InvalidDataException("Missing airport module: " + id);
                var bytes = new byte[checked((int)stream.Length)];
                int offset = 0, read;
                while (offset < bytes.Length && (read = stream.Read(bytes, offset, bytes.Length - offset)) > 0) offset += read;
                if (offset != bytes.Length) throw new EndOfStreamException();
                result = Assembly.Load(bytes);
            }
            Loaded.Add(id, result);
            return result;
        }

        internal AirportModule(string id, bool testing)
        {
            Id = id; this.testing = testing;
            Type type = AssemblyFor(id).GetTypes().Single(candidate => candidate.Name == "DepartureWindow");
            var constructor = type.GetConstructors(Flags).Single(candidate => candidate.GetParameters().All(parameter => parameter.IsOptional));
            Window = (Form)constructor.Invoke(constructor.GetParameters().Select(parameter => parameter.DefaultValue).ToArray());
            Board = (Control)Get(Window, "board");
            Menu = (ContextMenuStrip)Get(Window, "menu");
            Window.Shown += (sender, args) => Started = true;
            Window.TopLevel = false;
            Window.FormBorderStyle = FormBorderStyle.None;
            Window.ShowInTaskbar = false;
            Window.MinimumSize = Size.Empty;
            Window.Dock = DockStyle.Fill;
            Window.StartPosition = FormStartPosition.Manual;
            HideOldFooter();
            // Original settings and rendering stay in their source modules. Only shared shell
            // commands are replaced, so mixed domestic/international mode cannot be selected.
            foreach (string name in new[] { "domesticItem", "internationalItem", "bothItem", "fullScreenItem", "pinItem", "filterMenu", "full", "pin" })
            {
                var item = Get(Window, name) as ToolStripItem;
                if (item != null) Menu.Items.Remove(item);
            }
            RemoveExtraSeparators(Menu.Items);
            HookSettings(Menu.Items);
            if (testing)
            {
                if (Id == "XMN") Call(Board, "ToggleDemo");
                else Set(Window, "refreshing", true);
            }
        }

        internal static void RemoveExtraSeparators(ToolStripItemCollection items)
        {
            for (int index = items.Count - 1; index >= 0; index--)
                if (items[index] is ToolStripSeparator && (index == 0 || index == items.Count - 1 || items[index - 1] is ToolStripSeparator)) items.RemoveAt(index);
        }

        private void HookSettings(ToolStripItemCollection items)
        {
            foreach (ToolStripItem item in items)
            {
                item.Click += (sender, args) => ReconcileBounds();
                var submenu = item as ToolStripMenuItem;
                if (submenu != null) HookSettings(submenu.DropDownItems);
            }
        }

        internal void HideOldFooter()
        {
            var footer = Get(Window, "footer") as Control;
            if (footer != null) footer.Hide();
        }

        internal void ReconcileBounds()
        {
            if (disposed) return;
            HideOldFooter();
            Window.WindowState = FormWindowState.Normal;
            Window.Dock = DockStyle.Fill;
            if (Window.Parent != null) Window.Bounds = Window.Parent.ClientRectangle;
        }

        internal void Select(FlightSelection selection)
        {
            if (Id == "XMN")
            {
                Type filter = Board.GetType().Assembly.GetType("PkxDepartures.XmnFilter", true);
                Call(Window, "SelectFilter", Enum.Parse(filter, selection.Filter));
            }
            else if (Id != "HKG")
            {
                Type traffic = Window.GetType().Assembly.GetType(Window.GetType().Namespace + ".Traffic", true);
                Call(Window, "SetTraffic", Enum.Parse(traffic, selection.International ? "International" : "Domestic"));
            }
            ReconcileBounds();
        }

        internal void SetExpanded(bool expanded)
        {
            Set(Window, "fullScreen", expanded);
            if (Id == "HKG") Call(Window, "RenderBoard");
            else if (Id != "XMN") Call(Window, "RenderBoard", false);
            ReconcileBounds();
        }

        internal ModulePreferences Preferences()
        {
            if (Id == "XMN") return new ModulePreferences { Panels = (int)Get(Board, "Panels"), Portrait = (bool)Get(Board, "Portrait") };
            return new ModulePreferences { Panels = Convert.ToInt32(Get(Window, "panelCount") ?? 3) };
        }

        internal void Restore(ModulePreferences preferences)
        {
            if (preferences == null) return;
            if (Id == "XMN")
            {
                Call(Window, "SelectLayout", preferences.Portrait);
                if (preferences.Portrait) Call(Window, "SelectPanels", preferences.Panels);
            }
            else if (Id != "PEK_T2") Call(Window, "SetPanelCount", preferences.Panels);
            ReconcileBounds();
        }

        internal void Panels(int count)
        {
            if (Id == "XMN") Call(Window, "SelectPanels", count);
            else if (Id != "PEK_T2") Call(Window, "SetPanelCount", count);
            ReconcileBounds();
        }

        internal void Command(string name)
        {
            var item = Get(Window, name + (Id == "XMN" ? "" : "Item")) as ToolStripItem;
            if (item != null && item.Enabled) item.PerformClick();
            ReconcileBounds();
        }

        internal ModuleStatus Status(TimeZoneInfo zone = null)
        {
            var result = new ModuleStatus();
            if (Id == "XMN")
            {
                object snapshot = Get(Board, "snapshot");
                result.Updating = Get(Board, "request") != null;
                result.Failed = (bool)Get(Board, "failed");
                result.Demo = (bool)Get(Board, "Demo");
                if (snapshot != null) result.Updated = (DateTime)Get(snapshot, "Published");
                else if (!result.Failed) result.Updating = true;
            }
            else
            {
                result.Updating = (bool)(Get(Window, "refreshing") ?? false) || (bool)(Get(Window, "initialUpdatePending") ?? false);
                result.Failed = (bool)(Get(Window, "refreshFailed") ?? false);
                object success = Get(Window, "lastSuccess");
                if (success is DateTimeOffset)
                {
                    var time = (DateTimeOffset)success;
                    result.Updated = (zone == null ? time.ToOffset(TimeSpan.FromHours(8)) : TimeZoneInfo.ConvertTime(time, zone)).DateTime;
                }
            }
            return result;
        }

        internal void StopTestTimers()
        {
            if (!testing) return;
            var timer = Get(Window, "timer") as System.Windows.Forms.Timer;
            if (timer != null) timer.Stop();
            var animation = Get(Window, "saverAnimation") as System.Windows.Forms.Timer;
            if (animation != null) animation.Stop();
        }

        internal static object Get(object target, string name)
        {
            var field = target.GetType().GetField(name, Flags);
            if (field != null) return field.GetValue(target);
            var property = target.GetType().GetProperty(name, Flags);
            return property == null ? null : property.GetValue(target, null);
        }
        internal static void Set(object target, string name, object value)
        {
            var field = target.GetType().GetField(name, Flags);
            if (field != null) field.SetValue(target, value);
        }
        internal static object Call(object target, string name, params object[] args)
        {
            var methods = target.GetType().GetMethods(Flags).Where(candidate => candidate.Name == name && candidate.GetParameters().Length == args.Length).ToArray();
            if (methods.Length != 1) throw new MissingMethodException(target.GetType().FullName, name);
            return methods[0].Invoke(target, args);
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Window.Close();
            Window.Dispose();
        }

        internal void DisposeForSaver()
        {
            if(disposed)return;disposed=true;
            Set(Window,"stop",true);
            Set(Window,"stopping",true);
            foreach(string name in new[]{"timer","saverAnimation"})
            {var timer=Get(Window,name) as System.Windows.Forms.Timer;if(timer!=null){timer.Stop();timer.Dispose();}}
            var cancellation=Get(Window,"closing") as CancellationTokenSource;
            var feed=Get(Window,"feed") as IDisposable;
            // Do not send WM_CLOSE to a hidden embedded form. Network teardown
            // runs off the UI thread, while controls are disposed by their owner.
            Task.Run(()=>{try{if(cancellation!=null)cancellation.Cancel();if(feed!=null)feed.Dispose();}
                catch(ObjectDisposedException){}finally{if(cancellation!=null)cancellation.Dispose();}});
            Window.Dispose();
            if (!Menu.IsDisposed) Menu.Dispose();
        }
    }
}
