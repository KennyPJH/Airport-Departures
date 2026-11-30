using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using PkxDepartures;

namespace ChnDepartures
{
    internal sealed partial class MainWindow
    {
        internal static readonly KeyValuePair<string, string>[] Styles =
        {
            Style("PEK_T3", "北京首都 T3"),
            Style("PEK_T2", "北京首都 T2"),
            Style("PKX", "北京大兴"),
            Style("CAN_T2", "广州白云 T2"),
            Style("CAN_T3", "广州白云 T3"),
            Style("XMN", "厦门高崎（原版）"),
            Style("HKG", "香港赤鱲角"),
            Style("FIDS-0", "厦门高崎（FIDS）"),
            Style("FIDS-1", "广州白云 T2（FIDS）"),
            Style("FIDS-2", "法兰克福机械翻页"),
            Style("FIDS-3", "伊丹机械翻页")
        };
        private const DisplayLayout PortraitTwo = (DisplayLayout)7;
        private const DisplayLayout PortraitThree = (DisplayLayout)8;
        private const DisplayLayout PortraitFour = (DisplayLayout)9;
        private static readonly DisplayLayout[] PortraitLayouts = { DisplayLayout.Portrait, PortraitTwo, PortraitThree, PortraitFour };
        internal static readonly DisplayLayout[] LayoutChoices =
            Enum.GetValues(typeof(DisplayLayout)).Cast<DisplayLayout>().Concat(PortraitLayouts.Skip(1)).ToArray();

        private IntegratedFeeds integratedFeeds;
        private PkxDepartures.DepartureWindow integratedFids;
        private ContextMenuStrip integratedMenu;
        private ToolStripMenuItem rendererOptions;
        private FeedAirport dataAirport;
        private string dataTerminal, styleId = "PEK_T3";
        private int windowHours = 4;
        private DisplayLayout screenLayout = DisplayLayout.Automatic;
        private bool? international = false;
        private FlapSource dataSource;
        private readonly Dictionary<string, string> terminals = new Dictionary<string, string>();

        private static KeyValuePair<string, string> Style(string id, string name)
        {
            return new KeyValuePair<string, string>(id, name);
        }

        private void InitializeIntegrated()
        {
            integratedFeeds = new IntegratedFeeds();
            integratedMenu = new ContextMenuStrip { Font = Footer.Font };
            Footer.Options.DropDown = integratedMenu;
            Footer.Airports.Text = "机场 / 数据源";
            Footer.Flights.Text = "航站楼";
            Display.ContextMenuStrip = integratedMenu;
            dataAirport = testing ? integratedFeeds.Airports.Single(item => item.Id == "XMN-demo") : integratedFeeds.Airports[0];
            dataTerminal = dataAirport.Terminals[0].Key;
        }

        private async void StartIntegrated() { await ChangeData(); }

        private async Task ChangeData()
        {
            dataSource = integratedFeeds.Select(dataAirport, dataTerminal, international);
            await ShowIntegratedStyle();
        }

        private async Task ShowIntegratedStyle()
        {
            if (closing || switching) return;
            switching = true;
            try
            {
                RemoveIntegratedRenderer();
                if (IsFidsStyle)
                {
                    integratedFids = new PkxDepartures.DepartureWindow(integratedFeeds.Fids);
                    integratedFids.MountIntegrated(saverMode ? null : integratedMenu, saverMode);
                    await integratedFids.ConfigureIntegrated(FidsStyle, dataSource, windowHours, screenLayout);
                    if (closing) return;
                    Display.Controls.Add(integratedFids);
                    integratedFids.Show();
                }
                else
                {
                    Module = new AirportModule(styleId, false);
                    bool displayInternational = dataAirport.HasCategories && international == true;
                    if (styleId != "XMN")
                        Module.Select(new FlightSelection("", styleId, "", "", displayInternational));
                    LegacyFlightAdapter.Bind(Module, dataSource, windowHours, displayInternational);
                    Display.Controls.Add(Module.Window);
                    ApplyIntegratedLayout();
                    Module.SetExpanded(FullScreen);
                    Module.Window.ContextMenuStrip = saverMode ? null : integratedMenu;
                    Module.Board.ContextMenuStrip = saverMode ? null : integratedMenu;
                    Module.Window.Show();
                    Module.ReconcileBounds();
                }
                if (!saverMode)
                {
                    BuildIntegratedMenus();
                    UpdateIntegratedFooter();
                }
            }
            finally { switching = false; }
        }

        private bool IsFidsStyle { get { return styleId.StartsWith("FIDS-", StringComparison.Ordinal); } }
        private DisplayStyle FidsStyle { get { return (DisplayStyle)(styleId[5] - '0'); } }

        private bool SupportsIntegratedLayout(DisplayLayout layout)
        {
            if (IsFidsStyle) return layout <= DisplayLayout.FourAcross && DisplaySettings.Supports(FidsStyle, layout);
            if (styleId == "PEK_T2") return layout == DisplayLayout.Automatic;
            if (styleId == "XMN") return layout == DisplayLayout.Automatic || layout == DisplayLayout.Single || PortraitLayouts.Contains(layout);
            return layout <= DisplayLayout.FourAcross && layout != DisplayLayout.Portrait && layout != DisplayLayout.Stacked;
        }

        internal static string LayoutName(DisplayLayout layout)
        {
            if (layout > DisplayLayout.FourAcross) return ((int)layout - 5) + " 屏竖向并排";
            return DisplaySettings.LayoutLabels[(int)layout];
        }

        private string LayoutLabel(DisplayLayout layout) { return styleId == "PEK_T2" ? "自动（2×2）" : LayoutName(layout); }

        private void ApplyIntegratedLayout()
        {
            var layout = SupportsIntegratedLayout(screenLayout) ? screenLayout : DisplayLayout.Automatic;
            if (integratedFids != null) { integratedFids.ChangeIntegratedLayout(layout); return; }
            if (Module == null) return;
            int portraitPanels = Array.IndexOf(PortraitLayouts, layout) + 1;
            if (saverMode && layout == DisplayLayout.Automatic && styleId == "XMN" && Display.Width < Display.Height)
                portraitPanels = 1;
            int panels = portraitPanels > 0 ? portraitPanels : layout == DisplayLayout.Single ? 1 : layout == DisplayLayout.Across ? 2 :
                layout == DisplayLayout.FourAcross || styleId == "PEK_T2" ? 4 : 3;
            Module.Restore(new ModulePreferences { Panels = panels, Portrait = portraitPanels > 0 });
        }

        private static void ClearOptions(ToolStripItemCollection items)
        {
            while (items.Count != 0) items[0].Dispose();
        }

        private static ToolStripMenuItem Option(string label, bool selected, Func<Task> select)
        {
            var item = new ToolStripMenuItem(label) { Checked = selected };
            item.Click += async (sender, args) => await select();
            return item;
        }

        private void AddDataAirports(ToolStripItemCollection items)
        {
            foreach (var airport in integratedFeeds.Airports)
                items.Add(Option(airport.Label, dataAirport == airport, () => SelectDataAirport(airport)));
        }

        private void AddDataTerminals(ToolStripItemCollection items)
        {
            foreach (var terminal in dataAirport.Terminals)
                items.Add(Option(terminal.Key, dataTerminal == terminal.Key, () => SelectDataTerminal(terminal.Key)));
        }

        private void BuildIntegratedMenus()
        {
            ClearOptions(Footer.Airports.DropDownItems);
            ClearOptions(Footer.Flights.DropDownItems);
            ClearOptions(integratedMenu.Items);
            AddDataAirports(Footer.Airports.DropDownItems);
            AddDataTerminals(Footer.Flights.DropDownItems);
            var styles = new ToolStripMenuItem("UI 版式");
            foreach (var style in Styles)
                styles.DropDownItems.Add(Option(style.Value, styleId == style.Key, () => SelectIntegratedStyle(style.Key)));
            var airports = new ToolStripMenuItem("机场 / 数据源");
            AddDataAirports(airports.DropDownItems);
            var terminal = new ToolStripMenuItem("航站楼");
            AddDataTerminals(terminal.DropDownItems);
            var categories = new ToolStripMenuItem("航班类别") { Enabled = dataAirport.HasCategories };
            categories.DropDownItems.Add(Option("全部", !international.HasValue, () => SelectIntegratedCategory(null)));
            categories.DropDownItems.Add(Option("国内", international == false, () => SelectIntegratedCategory(false)));
            categories.DropDownItems.Add(Option("国际 / 港澳台", international == true, () => SelectIntegratedCategory(true)));
            var window = new ToolStripMenuItem("时间窗");
            foreach (int hours in DisplaySettings.HourOptions)
                window.DropDownItems.Add(Option(hours + " 小时", windowHours == hours, () => SelectIntegratedHours(hours)));
            var layouts = new ToolStripMenuItem("屏幕布局");
            var choices = Enum.GetValues(typeof(DisplayLayout)).Cast<DisplayLayout>();
            if (styleId == "XMN") choices = choices.Concat(PortraitLayouts.Skip(1));
            foreach (DisplayLayout layout in choices)
            {
                if (!SupportsIntegratedLayout(layout)) continue;
                layouts.DropDownItems.Add(Option(LayoutLabel(layout), screenLayout == layout ||
                    (layout == DisplayLayout.Automatic && !SupportsIntegratedLayout(screenLayout)), () => SelectIntegratedLayout(layout)));
            }
            hostFull = Option("全屏", FullScreen, () => { ToggleFullScreen(); return Task.FromResult(0); });
            hostPin = Option("置顶", TopMost, () => { TopMost = !TopMost; UpdateIntegratedFooter(); return Task.FromResult(0); });
            integratedMenu.Items.AddRange(new ToolStripItem[] { styles, airports, terminal, categories, window, layouts });
            if (Module != null)
            {
                foreach (string name in new[] { "panelCountItem", "layoutMenu", "panelsMenu" })
                {
                    var old = AirportModule.Get(Module.Window, name) as ToolStripItem;
                    if (old != null) Module.Menu.Items.Remove(old);
                }
                rendererOptions = new ToolStripMenuItem("原版显示选项") { DropDown = Module.Menu };
                integratedMenu.Items.Add(rendererOptions);
            }
            integratedMenu.Items.Add(new ToolStripSeparator());
            integratedMenu.Items.Add(hostPin);
            integratedMenu.Items.Add(hostFull);
        }

        private Task SelectDataAirport(FeedAirport airport)
        {
            if (switching || closing || dataAirport == airport) return Task.FromResult(0);
            dataAirport = airport;
            if (!terminals.TryGetValue(airport.Id, out dataTerminal)) dataTerminal = airport.Terminals[0].Key;
            return ChangeData();
        }

        private Task SelectDataTerminal(string terminal)
        {
            if (switching || closing || terminal == dataTerminal) return Task.FromResult(0);
            dataTerminal = terminal;
            terminals[dataAirport.Id] = terminal;
            return ChangeData();
        }

        private Task SelectIntegratedStyle(string style)
        {
            if (switching || closing || styleId == style) return Task.FromResult(0);
            styleId = style;
            return ShowIntegratedStyle();
        }

        private Task SelectIntegratedCategory(bool? category)
        {
            if (switching || closing || !dataAirport.HasCategories || international == category) return Task.FromResult(0);
            international = category;
            return ChangeData();
        }

        private Task SelectIntegratedHours(int hours)
        {
            if (switching || closing || windowHours == hours) return Task.FromResult(0);
            windowHours = hours;
            return ShowIntegratedStyle();
        }

        private Task SelectIntegratedLayout(DisplayLayout layout)
        {
            if (switching || closing || !SupportsIntegratedLayout(layout) || screenLayout == layout) return Task.FromResult(0);
            screenLayout = layout;
            ApplyIntegratedLayout();
            foreach (ToolStripMenuItem item in ((ToolStripMenuItem)integratedMenu.Items[5]).DropDownItems)
                item.Checked = item.Text == LayoutLabel(layout);
            return Task.FromResult(0);
        }

        private void UpdateIntegratedFooter()
        {
            if (closing || saverMode || dataSource == null) return;
            Footer.Identity.Text = dataAirport.Label + (dataTerminal == "全部" ? "" : " · " + dataTerminal);
            Footer.Clock.Text = dataSource.LocalTime(DateTimeOffset.UtcNow).ToString("HH:mm 'UTC'zzz");
            if (integratedFids != null) Footer.UpdateStatus.Text = integratedFids.IntegratedStatus;
            else if (Module != null)
            {
                var status = Module.Status();
                Footer.UpdateStatus.Text = status.Failed ? "上次数据" : status.Updating ? "正在更新" :
                    status.Updated.HasValue ? "更新 " + status.Updated.Value.ToString("HH:mm:ss") : "等待数据";
            }
            Footer.UpdateStatus.ToolTipText = dataSource.Live ? "机场航班数据" : "样例数据";
            if (hostFull != null) { hostFull.Checked = FullScreen; hostFull.Text = FullScreen ? "退出全屏" : "全屏"; }
            if (hostPin != null) hostPin.Checked = TopMost;
            Footer.ArrangeItems();
        }

        private bool RouteIntegratedKey(Keys key)
        {
            switch (key)
            {
                case Keys.F11: ToggleFullScreen(); return true;
                case Keys.Escape: if (FullScreen) { ToggleFullScreen(); return true; } return false;
                case Keys.Alt | Keys.F4: Close(); return true;
                case Keys.F6: RunIntegrated(() => SelectIntegratedCategory(false)); return true;
                case Keys.F7: RunIntegrated(() => SelectIntegratedCategory(true)); return true;
                case Keys.F8: RunIntegrated(() => SelectIntegratedCategory(null)); return true;
                case Keys.F9:
                    RunIntegrated(() => SelectIntegratedStyle(Styles[(Array.FindIndex(Styles, item => item.Key == styleId) + 1) % Styles.Length].Key));
                    return true;
                case Keys.Control | Keys.D1: RunIntegrated(() => SelectIntegratedLayout(DisplayLayout.Single)); return true;
                case Keys.Control | Keys.D2: RunIntegrated(() => SelectIntegratedLayout(DisplayLayout.Across)); return true;
                case Keys.Control | Keys.D3: RunIntegrated(() => SelectIntegratedLayout(DisplayLayout.ThreeAcross)); return true;
                case Keys.Control | Keys.D4: RunIntegrated(() => SelectIntegratedLayout(DisplayLayout.FourAcross)); return true;
                case Keys.F5: return BoardKey(key, "refresh");
                case Keys.E: return BoardKey(key, "language");
                case Keys.Space: return BoardKey(key, "pause");
                case Keys.Left: case Keys.PageUp: return BoardKey(key, "previous");
                case Keys.Right: case Keys.PageDown: return BoardKey(key, "next");
            }
            return false;
        }

        private async void RunIntegrated(Func<Task> work) { await work(); }

        private bool BoardKey(Keys key, string command)
        {
            if (integratedFids != null) integratedFids.IntegratedKey(key);
            else if (Module != null) Module.Command(command);
            return true;
        }

        private void CloseIntegrated()
        {
            if (integratedFeeds == null) return;
            RemoveIntegratedRenderer();
            integratedFeeds.Dispose();
            integratedFeeds = null;
            integratedMenu.Dispose();
        }

        internal void SetSaverProfile(SaverProfile profile)
        {
            saverMode = true;
            FullScreen = true;
            TopLevel = false;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            MinimumSize = Size.Empty;
            Dock = DockStyle.Fill;
            Footer.Hide();
            Display.ContextMenuStrip = null;
            styleId = profile.Style;
            dataAirport = integratedFeeds.Airports.Single(airport => airport.Id == profile.Airport);
            dataTerminal = profile.Terminal;
            windowHours = profile.Hours;
            screenLayout = profile.Layout;
            international = null;
            Display.SizeChanged += (sender, args) =>
            {
                if (Module != null && styleId == "XMN" && screenLayout == DisplayLayout.Automatic)
                    ApplyIntegratedLayout();
            };
        }

        private void RemoveIntegratedRenderer()
        {
            if (rendererOptions != null)
            {
                rendererOptions.DropDown = new ToolStripDropDown();
                rendererOptions.Dispose();
                rendererOptions = null;
            }
            if (Module != null)
            {
                Module.Window.ContextMenuStrip = null;
                Module.Board.ContextMenuStrip = null;
                Module.DisposeForSaver();
                Module = null;
            }
            if (integratedFids != null)
            {
                integratedFids.Dispose();
                integratedFids = null;
            }
        }
    }
}
