using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace ChnDepartures
{
    internal sealed partial class MainWindow : Form, IMessageFilter
    {
        internal readonly UnifiedFooter Footer = new UnifiedFooter();
        internal readonly Panel Display = new Panel { Dock = DockStyle.Fill, BackColor = Color.Black };
        internal AirportModule Module { get; private set; }
        internal AirportDefinition Airport { get; private set; }
        internal FlightSelection Selection { get; private set; }
        internal bool FullScreen { get; private set; }
        private readonly bool testing;
        private readonly Timer pulse = new Timer { Interval = 250 };
        private readonly Dictionary<string, string> remembered = new Dictionary<string, string>();
        private readonly Dictionary<string, ModulePreferences> preferences = new Dictionary<string, ModulePreferences>();
        private readonly ContextMenuStrip emptyMenu = new ContextMenuStrip();
        private ToolStripMenuItem hostPin, hostFull;
        private Rectangle normalBounds;
        private FormWindowState normalState;
        private bool switching, closing, wasUpdating, saverMode;
        private DateTime requestStarted;

        internal MainWindow(bool testing = false, string initialSelection = "PEK-T3-D", bool integrated = false, bool startHaneda = false)
        {
            this.testing = testing;
            AutoScaleMode = AutoScaleMode.Dpi;
            StartPosition = FormStartPosition.CenterScreen;
            MinimumSize = new Size(720, 480);
            Rectangle area = Screen.PrimaryScreen.WorkingArea;
            Size = new Size(Math.Min(1680, area.Width), Math.Min(980, area.Height));
            Text = "Airport-Departures";
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            KeyPreview = true;
            BackColor = Color.Black;
            Controls.Add(Display);
            Controls.Add(Footer);
            Footer.Options.DropDown = emptyMenu;
            if (integrated) InitializeIntegrated(startHaneda);
            else PopulateAirports(Footer.Airports.DropDownItems);
            pulse.Tick += (sender, args) => UpdateFooter();
            Shown += (sender, args) =>
            {
                if (integrated) StartIntegrated();
                else if (Module == null) SelectFlight(initialSelection);
                if (!saverMode)
                {
                    int rightWidth = new ToolStripItem[] { Footer.Airports, Footer.Flights, Footer.Clock, Footer.Options }
                        .Sum(item => item.GetPreferredSize(Size.Empty).Width + item.Margin.Horizontal);
                    MinimumSize = new Size(Math.Max(720, rightWidth + Footer.Padding.Horizontal + Width - ClientSize.Width + 2), 480);
                }
                pulse.Start();
            };
            Application.AddMessageFilter(this);
        }

        private void PopulateAirports(ToolStripItemCollection items)
        {
            items.Clear();
            foreach (var airport in AirportCatalog.All.Where(item => item.Id != "XMN"))
            {
                AirportDefinition selected = airport;
                var item = new ToolStripMenuItem(airport.MenuLabel) { Tag = airport.Id, Checked = Airport != null && Airport.Id == airport.Id };
                item.Click += (sender, args) => SelectAirport(selected.Id);
                items.Add(item);
            }
        }

        private void PopulateFlights(ToolStripItemCollection items)
        {
            items.Clear();
            if (Airport == null) return;
            foreach (var selection in Airport.Selections)
            {
                FlightSelection selected = selection;
                var item = new ToolStripMenuItem(selection.Label) { Tag = selection.Id, Checked = Selection != null && Selection.Id == selection.Id };
                item.Click += (sender, args) => SelectFlight(selected.Id);
                items.Add(item);
            }
        }

        internal void SelectAirport(string id)
        {
            AirportDefinition airport = AirportCatalog.Airport(id);
            string selected;
            if (!remembered.TryGetValue(id, out selected)) selected = airport.DefaultSelection;
            SelectFlight(selected);
        }

        internal void SelectFlight(string id)
        {
            if (switching || closing) return;
            FlightSelection selection = AirportCatalog.Selection(id);
            AirportDefinition airport = AirportCatalog.All.Single(item => item.Selections.Contains(selection));
            switching = true;
            UseWaitCursor = true;
            try
            {
                if (Module == null || Module.Id != selection.Module)
                {
                    Footer.UpdateStatus.Text = "正在更新 " + BeijingTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture);
                    Footer.Update();
                    if (Module != null)
                    {
                        preferences[Module.Id] = Module.Preferences();
                        Footer.Options.HideDropDown();
                        Footer.Options.DropDown = emptyMenu;
                        Display.Controls.Remove(Module.Window);
                        if(saverMode)Module.DisposeForSaver();else Module.Dispose();
                        Module = null;
                    }
                    Module = new AirportModule(selection.Module, testing);
                    Display.Controls.Add(Module.Window);
                    Module.Select(selection);
                    ModulePreferences saved;
                    if (preferences.TryGetValue(selection.Module, out saved)) Module.Restore(saved);
                    else Module.Restore(new ModulePreferences { Panels = selection.Module == "PEK_T2" ? 4 : 3 });
                    BuildOptions();
                    Module.SetExpanded(FullScreen);
                    Module.Window.Show();
                    Module.ReconcileBounds();
                    Module.StopTestTimers();
                }
                else Module.Select(selection);
                Airport = airport;
                Selection = selection;
                remembered[airport.Id] = selection.Id;
                wasUpdating = false;
                PopulateAirports(Footer.Airports.DropDownItems);
                PopulateFlights(Footer.Flights.DropDownItems);
                BuildSharedSelectors();
                UpdateFooter();
            }
            finally { UseWaitCursor = false; switching = false; }
        }

        private void BuildOptions()
        {
            hostPin = new ToolStripMenuItem("置顶") { CheckOnClick = false };
            hostPin.Click += (sender, args) => { TopMost = !TopMost; UpdateFooter(); };
            hostFull = new ToolStripMenuItem("全屏") { ShortcutKeyDisplayString = "F11" };
            hostFull.Click += (sender, args) => ToggleFullScreen();
            Module.Menu.Items.Add(new ToolStripSeparator());
            Module.Menu.Items.Add(hostPin);
            Module.Menu.Items.Add(hostFull);
            Module.Menu.Font = Footer.Font;
            Footer.Options.DropDown = Module.Menu;
        }

        private void BuildSharedSelectors()
        {
            for (int index = Module.Menu.Items.Count - 1; index >= 0; index--)
                if ((Module.Menu.Items[index].Tag as string) == "CHN-selector")
                {
                    var item = Module.Menu.Items[index];
                    Module.Menu.Items.RemoveAt(index); item.Dispose();
                }
            var airports = new ToolStripMenuItem("选择机场") { Tag = "CHN-selector" };
            var flights = new ToolStripMenuItem("选择航站楼/航班") { Tag = "CHN-selector" };
            PopulateAirports(airports.DropDownItems);
            PopulateFlights(flights.DropDownItems);
            Module.Menu.Items.Insert(0, new ToolStripSeparator { Tag = "CHN-selector" });
            Module.Menu.Items.Insert(0, flights);
            Module.Menu.Items.Insert(0, airports);
        }

        internal static DateTime BeijingTime() { return DateTime.UtcNow.AddHours(8); }

        internal void EnterSaverMode(Size renderSize)
        {
            saverMode = true;
            FullScreen = true; FormBorderStyle = FormBorderStyle.None; MinimumSize = Size.Empty;
            Footer.Hide(); ShowInTaskbar = false; ClientSize = renderSize;
            if (Module != null) Module.SetExpanded(true);
        }

        internal void UpdateFooter()
        {
            if (integratedFeeds != null) { UpdateIntegratedFooter(); return; }
            if (closing || Module == null || Airport == null || Selection == null) return;
            Module.StopTestTimers();
            Module.HideOldFooter();
            Footer.Identity.Text = Airport.Identity(Selection);
            UpdateFooterStatus(Module.Status(), BeijingTime());
            Footer.Clock.Text = BeijingTime().ToString("HH:mm", CultureInfo.InvariantCulture) + " UTC+8";
            if (hostPin != null) hostPin.Checked = TopMost;
            if (hostFull != null) { hostFull.Checked = FullScreen; hostFull.Text = FullScreen ? "退出全屏" : "全屏"; }
            Footer.ArrangeItems();
            Footer.AlignTextMargins();
        }

        private void UpdateFooterStatus(ModuleStatus status, DateTime now)
        {
            if (status.Updating && !wasUpdating) requestStarted = now;
            wasUpdating = status.Updating;
            DateTime? stamp = status.Updated ?? (status.Updating ? (DateTime?)requestStarted : null);
            Footer.UpdateStatus.Text = (status.Updating ? "正在更新 " : "更新 ") +
                (stamp.HasValue ? stamp.Value.ToString("HH:mm:ss", CultureInfo.InvariantCulture) : "--:--:--");
            Footer.UpdateStatus.ForeColor = status.Failed ? Color.FromArgb(255, 200, 133) : Footer.ForeColor;
            Footer.UpdateStatus.ToolTipText = status.Demo ? "样例数据" : status.Failed ? "本次更新未成功，当前显示上次数据；程序会自动重试。" :
                status.Updating ? "正在读取机场航班信息" : "上次更新的航班信息";
        }

        internal void ToggleFullScreen()
        {
            FullScreen = !FullScreen;
            if (FullScreen)
            {
                normalBounds = Bounds;
                normalState = WindowState;
                Rectangle monitor = Screen.FromControl(this).Bounds;
                WindowState = FormWindowState.Normal;
                FormBorderStyle = FormBorderStyle.None;
                Footer.Hide();
                Bounds = monitor;
            }
            else
            {
                FormBorderStyle = FormBorderStyle.Sizable;
                Bounds = normalBounds;
                WindowState = normalState;
                Footer.Show();
            }
            if (Module != null) Module.SetExpanded(FullScreen);
            UpdateFooter();
        }

        private void SelectCategory(bool international)
        {
            if (Airport == null) return;
            FlightSelection candidate = Airport.Selections.FirstOrDefault(item => item.Terminal == Selection.Terminal && item.International == international) ??
                Airport.Selections.FirstOrDefault(item => item.International == international);
            if (candidate != null) SelectFlight(candidate.Id);
        }

        internal bool RouteKey(Keys keys)
        {
            if (saverMode) return false;
            if (integratedFeeds != null) return RouteIntegratedKey(keys);
            if (Module == null) return false;
            switch (keys)
            {
                case Keys.F11: ToggleFullScreen(); return true;
                case Keys.Escape: if (FullScreen) { ToggleFullScreen(); return true; } return false;
                case Keys.Alt | Keys.F4: Close(); return true;
                case Keys.F8: return true;
                case Keys.F6: SelectCategory(false); return true;
                case Keys.F7: SelectCategory(true); return true;
                case Keys.F9: SelectAirport(AirportCatalog.All[(Array.IndexOf(AirportCatalog.All, Airport) + 1) % AirportCatalog.All.Length].Id); return true;
                case Keys.E: Module.Command("language"); UpdateFooter(); return true;
                case Keys.F5: Module.Command("refresh"); UpdateFooter(); return true;
                case Keys.Space: Module.Command("pause"); UpdateFooter(); return true;
                case Keys.Left: case Keys.PageUp: Module.Command("previous"); return true;
                case Keys.Right: case Keys.PageDown: Module.Command("next"); return true;
                case Keys.Control | Keys.D1: Module.Panels(1); return true;
                case Keys.Control | Keys.D2: Module.Panels(2); return true;
                case Keys.Control | Keys.D3: Module.Panels(3); return true;
                case Keys.Control | Keys.D4: Module.Panels(4); return true;
            }
            return false;
        }

        public bool PreFilterMessage(ref Message message)
        {
            if (saverMode) return false;
            if (integratedFeeds != null)
            {
                if (closing || (!ContainsFocus && !Footer.Options.DropDown.Visible)) return false;
                var board = integratedFids == null ? Module == null ? null : Module.Board : integratedFids.IntegratedBoard;
                if (message.Msg == 0x203 && board != null && Control.FromHandle(message.HWnd) == board)
                { ToggleFullScreen(); return true; }
                return (message.Msg == 0x100 || message.Msg == 0x104) && RouteKey((Keys)message.WParam.ToInt32() | ModifierKeys);
            }
            if (saverMode || closing || Module == null || (!ContainsFocus && !Footer.Options.DropDown.Visible)) return false;
            if (message.Msg == 0x203 && Control.FromHandle(message.HWnd) == Module.Board)
            { ToggleFullScreen(); return true; }
            if (message.Msg == 0x100 || message.Msg == 0x104)
                return RouteKey((Keys)message.WParam.ToInt32() | ModifierKeys);
            return false;
        }

        protected override bool ProcessCmdKey(ref Message message, Keys keys)
        { return RouteKey(keys) || base.ProcessCmdKey(ref message, keys); }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            closing = true;
            pulse.Stop();
            Application.RemoveMessageFilter(this);
            Footer.Options.DropDown = emptyMenu;
            CloseIntegrated();
            if (Module != null) { if(saverMode)Module.DisposeForSaver();else Module.Dispose(); Module = null; }
            base.OnFormClosed(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                closing = true;
                CloseIntegrated();
                Application.RemoveMessageFilter(this);
                pulse.Dispose();
                emptyMenu.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
