using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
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
            Style("FIDS-0", "厦门高崎"),
            Style("HKG", "香港赤鱲角"),
            Style("FIDS-2", "法兰克福·FRA T1"),
            Style("FIDS-3", "伊丹机械翻页"),
            Style("FIDS-4", "东京羽田")
        };
        private const DisplayLayout PortraitTwo = (DisplayLayout)7;
        private const DisplayLayout PortraitThree = (DisplayLayout)8;
        private const DisplayLayout PortraitFour = (DisplayLayout)9;
        private static readonly DisplayLayout[] PortraitLayouts = { DisplayLayout.Portrait, PortraitTwo, PortraitThree, PortraitFour };
        internal static readonly DisplayLayout[] LayoutChoices =
            Enum.GetValues(typeof(DisplayLayout)).Cast<DisplayLayout>().Concat(PortraitLayouts.Skip(1)).ToArray();
        internal static readonly string[] CategoryLabels = { "全部", "国内", "国际 / 港澳台" };

        private IntegratedFeeds integratedFeeds;
        private PkxDepartures.DepartureWindow integratedFids;
        private ContextMenuStrip integratedMenu;
        private ToolStripItem[] rendererItems = new ToolStripItem[0];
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

        internal static string ActiveStyleId(string style)
        {
            if (style == "XMN") return "FIDS-0";
            if (style == "FIDS-1") return "CAN_T2";
            return style;
        }

        internal static KeyValuePair<string, string> DefaultFeed(string style)
        {
            switch (style)
            {
                case "PEK_T3": return Style("PEK", "T3");
                case "PEK_T2": return Style("PEK", "T2");
                case "PKX": return Style("PKX", "全部");
                case "CAN_T2": return Style("CAN", "T2");
                case "CAN_T3": return Style("CAN", "T3");
                case "FIDS-0": return Style("XMN", "全部");
                case "HKG": return Style("HKG", "T1");
                case "FIDS-2": return Style("FRA", "T1");
                case "FIDS-4": return Style("HND", "全部");
                case "FIDS-3": return Style("ITM", "全部");
                default: throw new ArgumentOutOfRangeException("style");
            }
        }

        private static bool HasTerminalStyles(FeedAirport airport)
        {
            return airport.Id == "PEK" || airport.Id == "CAN";
        }

        private void InitializeIntegrated(bool startHaneda)
        {
            if (startHaneda) { styleId = "FIDS-4"; international = true; }
            integratedFeeds = new IntegratedFeeds(testing);
            integratedMenu = new ContextMenuStrip();
            integratedMenu.Opening += (sender, args) =>
            {
                if (integratedFids != null) integratedFids.RefreshIntegratedMenuCommands();
            };
            Footer.AddIntegratedSelectors(integratedMenu.Font);
            Footer.Options.DropDown = integratedMenu;
            Footer.Airports.Text = "机场 / 数据源";
            Footer.Flights.Text = "航站楼";
            Display.ContextMenuStrip = integratedMenu;
            var defaults = DefaultFeed(styleId);
            dataAirport = integratedFeeds.Airports.Single(item => item.Id == (testing ? "XMN" : defaults.Key));
            dataTerminal = testing ? dataAirport.Terminals[0].Key : defaults.Value;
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
                wasUpdating = false;
                if (IsFidsStyle)
                {
                    integratedFids = new PkxDepartures.DepartureWindow(integratedFeeds.Fids);
                    integratedFids.MountIntegrated(saverMode ? null : integratedMenu, saverMode);
                    await integratedFids.ConfigureIntegrated(FidsStyle, dataSource, windowHours);
                    if (closing) return;
                    Display.Controls.Add(integratedFids);
                    ApplyIntegratedLayout();
                    integratedFids.Show();
                }
                else
                {
                    Module = new AirportModule(styleId, false);
                    bool displayInternational = dataAirport.HasCategories && international == true;
                    Module.Select(new FlightSelection("", styleId, "", "", displayInternational));
                    LegacyFlightAdapter.Bind(Module, dataSource, windowHours,
                        dataAirport.HasCategories ? international : (bool?)false);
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
                    var playback = ActivePlayback();
                    if (!playback.IsDefault) ApplyPlayback(playback);
                    BuildIntegratedMenus();
                    UpdateIntegratedFooter();
                }
            }
            finally { switching = false; }
        }

        private bool IsFidsStyle { get { return styleId.StartsWith("FIDS-", StringComparison.Ordinal); } }
        private DisplayStyle FidsStyle { get { return (DisplayStyle)(styleId[5] - '0'); } }
        internal static bool SupportsIntegratedLayout(string style, DisplayLayout layout)
        {
            if (style.StartsWith("FIDS-", StringComparison.Ordinal))
                return layout > DisplayLayout.FourAcross ? style == "FIDS-0" :
                    DisplaySettings.Supports((DisplayStyle)(style[5] - '0'), layout);
            if (style == "PEK_T2") return layout == DisplayLayout.Automatic;
            return layout <= DisplayLayout.FourAcross && layout != DisplayLayout.Portrait && layout != DisplayLayout.Stacked;
        }

        internal static string LayoutName(DisplayLayout layout)
        {
            if (layout > DisplayLayout.FourAcross) return ((int)layout - 5) + " 屏竖向并排";
            return DisplaySettings.LayoutLabels[(int)layout];
        }

        internal static string LayoutLabel(string style, DisplayLayout layout) { return style == "PEK_T2" ? "自动（2×2）" : LayoutName(layout); }

        private void ApplyIntegratedLayout()
        {
            var layout = SupportsIntegratedLayout(styleId, screenLayout) ? screenLayout : DisplayLayout.Automatic;
            if (integratedFids != null)
            {
                int portraitPanels = Array.IndexOf(PortraitLayouts, layout) + 1;
                integratedFids.ChangeIntegratedLayout(portraitPanels > 0 ? DisplayLayout.Portrait : layout, portraitPanels);
                return;
            }
            if (Module == null) return;
            int panels = layout == DisplayLayout.Single ? 1 : layout == DisplayLayout.Across ? 2 :
                layout == DisplayLayout.FourAcross || styleId == "PEK_T2" ? 4 : 3;
            Module.Restore(new ModulePreferences { Panels = panels });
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
            ClearOptions(integratedMenu.Items);
            AddIntegratedSelector(Footer.Airports, AddDataAirports);
            AddIntegratedSelector(Footer.Flights, AddDataTerminals);
            AddIntegratedSelector(Footer.Styles, items =>
            {
                foreach (var style in Styles)
                    items.Add(Option(style.Value, styleId == style.Key, () => SelectIntegratedStyle(style.Key)));
            });
            AddIntegratedSelector(Footer.Categories, items =>
            {
                items.Add(Option(CategoryLabels[0], !dataAirport.HasCategories || !international.HasValue, () => SelectIntegratedCategory(null)));
                if (dataAirport.HasCategories)
                {
                    items.Add(Option(CategoryLabels[1], international == false, () => SelectIntegratedCategory(false)));
                    items.Add(Option(CategoryLabels[2], international == true, () => SelectIntegratedCategory(true)));
                }
            });
            AddIntegratedSelector(Footer.TimeWindow, items =>
            {
                foreach (int hours in DisplaySettings.HourOptions)
                    items.Add(Option(hours + " 小时", windowHours == hours, () => SelectIntegratedHours(hours)));
            });
            AddIntegratedSelector(Footer.Layouts, AddIntegratedLayouts);
            integratedMenu.Items.Add(BuildPlaybackMenu());
            hostFull = Option("全屏", FullScreen, () => { ToggleFullScreen(); return Task.FromResult(0); });
            hostPin = Option("置顶", TopMost, () => { TopMost = !TopMost; UpdateIntegratedFooter(); return Task.FromResult(0); });
            if (Module != null)
            {
                foreach (string name in new[] { "panelCountItem", "layoutMenu", "panelsMenu" })
                {
                    var old = AirportModule.Get(Module.Window, name) as ToolStripItem;
                    if (old != null) Module.Menu.Items.Remove(old);
                }
                AirportModule.RemoveExtraSeparators(Module.Menu.Items);
                rendererItems = Module.Menu.Items.Cast<ToolStripItem>().ToArray();
                if (rendererItems.Length != 0) integratedMenu.Items.Add(new ToolStripSeparator());
                foreach (var item in rendererItems)
                {
                    Module.Menu.Items.Remove(item);
                    integratedMenu.Items.Add(item);
                }
            }
            else if (integratedFids != null)
            {
                integratedMenu.Items.Add(new ToolStripSeparator());
                integratedFids.MoveIntegratedMenuCommands(integratedMenu);
            }
            integratedMenu.Items.Add(new ToolStripSeparator());
            integratedMenu.Items.Add(hostPin);
            integratedMenu.Items.Add(hostFull);
            UnifiedFooter.ApplyMenuFont(integratedMenu.Items, integratedMenu.Font);
        }

        private void AddIntegratedSelector(ToolStripDropDownButton button, Action<ToolStripItemCollection> populate)
        {
            ClearOptions(button.DropDownItems);
            populate(button.DropDownItems);
            UnifiedFooter.ApplyMenuFont(button.DropDownItems, integratedMenu.Font);
            var menu = new ToolStripMenuItem(button.Text) { Enabled = button.Enabled };
            populate(menu.DropDownItems);
            integratedMenu.Items.Add(menu);
        }

        private void AddIntegratedLayouts(ToolStripItemCollection items)
        {
            bool savedLayoutSupported = SupportsIntegratedLayout(styleId, screenLayout);
            foreach (DisplayLayout layout in LayoutChoices.Where(choice => SupportsIntegratedLayout(styleId, choice)))
            {
                items.Add(Option(LayoutLabel(styleId, layout), layout == (savedLayoutSupported ? screenLayout : DisplayLayout.Automatic),
                    () => SelectIntegratedLayout(layout)));
            }
        }

        private Task SelectDataAirport(FeedAirport airport)
        {
            if (switching || closing || dataAirport == airport) return Task.FromResult(0);
            dataAirport = airport;
            styleId = airport.Id == "PEK" ? "PEK_T3" : airport.Id == "CAN" ? "CAN_T2" :
                Styles.Single(style => DefaultFeed(style.Key).Key == airport.Id).Key;
            if (HasTerminalStyles(airport)) dataTerminal = DefaultFeed(styleId).Value;
            else if (!terminals.TryGetValue(airport.Id, out dataTerminal)) dataTerminal = airport.Terminals[0].Key;
            if (airport.Id == "HND") international = true;
            return ChangeData();
        }

        private Task SelectDataTerminal(string terminal)
        {
            if (switching || closing || terminal == dataTerminal) return Task.FromResult(0);
            dataTerminal = terminal;
            if (!HasTerminalStyles(dataAirport)) terminals[dataAirport.Id] = terminal;
            else if (terminal != "全部")
            {
                var terminalFeed = Style(dataAirport.Id, terminal);
                var terminalStyle = Styles.FirstOrDefault(style => DefaultFeed(style.Key).Equals(terminalFeed)).Key;
                if (terminalStyle != null) styleId = terminalStyle;
            }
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
            if (switching || closing || !SupportsIntegratedLayout(styleId, layout) || screenLayout == layout) return Task.FromResult(0);
            screenLayout = layout;
            ApplyIntegratedLayout();
            var rightClickLayouts = (ToolStripMenuItem)integratedMenu.Items[5];
            foreach (var item in rightClickLayouts.DropDownItems.Cast<ToolStripMenuItem>()
                .Concat(Footer.Layouts.DropDownItems.Cast<ToolStripMenuItem>()))
                item.Checked = item.Text == LayoutLabel(styleId, layout);
            return Task.FromResult(0);
        }

        private void UpdateIntegratedFooter()
        {
            if (closing || saverMode || dataSource == null) return;
            Footer.Identity.Text = dataAirport.Label + (dataTerminal == "全部" ? "" : " · " + dataTerminal);
            var now = dataSource.LocalTime(DateTimeOffset.UtcNow);
            var offset = now.Offset.Duration();
            Footer.Clock.Text = now.ToString("HH:mm", CultureInfo.InvariantCulture) + " UTC" + (now.Offset.Ticks < 0 ? "-" : "+") +
                offset.Hours.ToString(CultureInfo.InvariantCulture) +
                (offset.Minutes == 0 ? "" : ":" + offset.Minutes.ToString("00", CultureInfo.InvariantCulture));
            var status = integratedFids != null ? integratedFids.ReadIntegratedStatus() :
                Module != null ? Module.Status(dataSource.Zone) : new ModuleStatus { Updating = true };
            status.Demo = !dataSource.Live;
            UpdateFooterStatus(status, now.DateTime);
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
            styleId = ActiveStyleId(profile.Style);
            dataAirport = integratedFeeds.Airports.Single(airport => airport.Id == profile.Airport);
            dataTerminal = profile.Terminal;
            windowHours = profile.Hours;
            screenLayout = profile.Layout;
            international = dataAirport.HasCategories ? profile.International : null;
        }

        private void RemoveIntegratedRenderer()
        {
            if (Module != null)
            {
                foreach (var item in rendererItems)
                {
                    integratedMenu.Items.Remove(item);
                    Module.Menu.Items.Add(item);
                }
                rendererItems = new ToolStripItem[0];
                Module.Window.ContextMenuStrip = null;
                Module.Board.ContextMenuStrip = null;
                Module.DisposeForSaver();
                Module = null;
            }
            if (integratedFids != null)
            {
                integratedFids.MoveIntegratedMenuCommands(null);
                integratedFids.Dispose();
                integratedFids = null;
            }
        }
    }
}
