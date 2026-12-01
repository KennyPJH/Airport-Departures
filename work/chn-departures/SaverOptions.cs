using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using PkxDepartures;

namespace ChnDepartures
{
    internal static class SaverOptions
    {
        internal static void ShowSettings()
        {
            var screens = Screen.AllScreens.OrderByDescending(screen => screen.Primary).ThenBy(screen => screen.DeviceName).ToArray();
            if (screens.Length == 0) return;
            var saved = SaverProfiles.LoadUser();
            using (var feeds = new IntegratedFeeds())
            {
                string[] labels = screens.Select(screen =>
                    (screen.Primary ? "主屏 · " : "") + screen.DeviceName.TrimStart('\\', '.') +
                        " · " + screen.Bounds.Width + " × " + screen.Bounds.Height).ToArray();
                var panels = screens.Select(screen => new SaverOptionPanel(feeds.Airports, saved.Get(screen.DeviceName))).ToArray();
                using (var font = new Font("Microsoft YaHei UI", 9f))
                using (var dialog = CreateDialog(labels, panels, font))
                {
                    if (dialog.ShowDialog() != DialogResult.OK) return;
                    for (int index = 0; index < screens.Length; index++)
                        saved.Set(screens[index].DeviceName, panels[index].Profile());
                    try { saved.Save(SaverProfiles.SettingsPath); }
                    catch (IOException error) { ShowSaveError(error); }
                    catch (UnauthorizedAccessException error) { ShowSaveError(error); }
                }
            }
        }

        internal static Form CreateDialog(string[] displays, SaverOptionPanel[] panels, Font font)
        {
            var dialog = new Form
            {
                Text = "Airport-Departures 屏幕保护程序设置", Font = font, AutoScaleMode = AutoScaleMode.Dpi,
                AutoScaleDimensions = new SizeF(96, 96), ClientSize = new Size(486, 320),
                StartPosition = FormStartPosition.CenterScreen, FormBorderStyle = FormBorderStyle.FixedDialog,
                MaximizeBox = false, MinimizeBox = false
            };
            var display = new ComboBox { AccessibleName = "显示器", DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
            display.Items.AddRange(displays);
            var displayRow = new TableLayoutPanel
            {
                Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 2, RowCount = 1, Padding = new Padding(14, 8, 14, 0)
            };
            displayRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            displayRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            displayRow.Controls.Add(new Label { Text = "显示器", AutoSize = true, Anchor = AnchorStyles.Left,
                Margin = new Padding(0, 3, 14, 3) }, 0, 0);
            displayRow.Controls.Add(display, 1, 0);

            var options = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
            foreach (var panel in panels)
            {
                panel.Hide();
                options.Controls.Add(panel);
            }
            display.SelectedIndexChanged += (sender, args) =>
            {
                for (int index = 0; index < panels.Length; index++)
                    panels[index].Visible = index == display.SelectedIndex;
                options.AutoScrollPosition = Point.Empty;
            };
            display.SelectedIndex = 0;

            var buttons = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = false, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(8)
            };
            var ok = new Button { Text = "确定", DialogResult = DialogResult.OK, AutoSize = true };
            var cancel = new Button { Text = "取消", DialogResult = DialogResult.Cancel, AutoSize = true };
            buttons.Controls.AddRange(new Control[] { cancel, ok });
            dialog.Controls.Add(options);
            dialog.Controls.Add(displayRow);
            dialog.Controls.Add(buttons);
            dialog.AcceptButton = ok;
            dialog.CancelButton = cancel;

            dialog.Shown += (sender, args) => FitDialog(dialog, display, displayRow, panels, buttons);
            dialog.DpiChanged += (sender, args) => dialog.BeginInvoke(new Action(() =>
                FitDialog(dialog, display, displayRow, panels, buttons)));
            return dialog;
        }

        private static void FitDialog(Form dialog, ComboBox display, TableLayoutPanel displayRow,
            SaverOptionPanel[] panels, FlowLayoutPanel buttons)
        {
            var screen = Screen.FromControl(dialog).WorkingArea;
            var border = dialog.Size - dialog.ClientSize;
            int dpi = dialog.DeviceDpi;
            int displayWidth = display.Items.Cast<string>().Max(label => TextRenderer.MeasureText(label, display.Font).Width);
            int labelWidth = TextRenderer.MeasureText("显示器", display.Font).Width;
            int width = Math.Min(Math.Max(486 * dpi / 96, displayWidth + labelWidth + 80 * dpi / 96),
                screen.Width - border.Width);
            var offered = new Size(width, 0);
            int height = displayRow.GetPreferredSize(offered).Height + buttons.GetPreferredSize(offered).Height +
                panels.Max(panel => panel.GetPreferredSize(offered).Height) + 8 * dpi / 96;
            dialog.ClientSize = new Size(width, Math.Min(height, screen.Height - border.Height));
            dialog.Location = new Point(
                Math.Max(screen.Left, Math.Min(dialog.Left, screen.Right - dialog.Width)),
                Math.Max(screen.Top, Math.Min(dialog.Top, screen.Bottom - dialog.Height)));
        }

        private static void ShowSaveError(Exception error)
        {
            MessageBox.Show("无法保存屏保设置。\n" + error.Message, "Airport-Departures", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    internal sealed class SaverOptionPanel : TableLayoutPanel
    {
        private readonly ComboBox mode, style, airport, terminal, category, hours, layout;
        private readonly FeedAirport[] airports;
        private readonly Dictionary<string, string> terminals = new Dictionary<string, string>();
        private FeedAirport currentAirport;
        private DisplayLayout[] layouts;

        internal SaverOptionPanel(FeedAirport[] airports, SaverProfile profile)
        {
            this.airports = airports;
            Dock = DockStyle.Top;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            ColumnCount = 2;
            Padding = new Padding(14, 12, 14, 8);
            ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            mode = Choice("模式", 0, new[] { "原版 14 项轮播", "独立航显" });
            style = Choice("UI 版式", 1, MainWindow.Styles.Select(item => item.Value));
            airport = Choice("机场 / 数据源", 2, airports.Select(item => item.Label));
            terminal = Choice("航站楼", 3, new string[0]);
            category = Choice("航班类别", 4, new string[0]);
            hours = Choice("时间窗", 5, DisplaySettings.HourOptions.Select(value => value + " 小时"));
            layout = Choice("屏幕布局", 6, new string[0]);

            mode.SelectedIndex = profile == null ? 0 : 1;
            string initialStyle = profile == null ? "FIDS-2" : MainWindow.ActiveStyleId(profile.Style);
            var defaults = MainWindow.DefaultFeed(initialStyle);
            style.SelectedIndex = Array.FindIndex(MainWindow.Styles, item => item.Key == initialStyle);
            airport.SelectedIndex = Array.FindIndex(airports, item => item.Id == (profile == null ? defaults.Key : profile.Airport));
            hours.SelectedIndex = Array.IndexOf(DisplaySettings.HourOptions, profile == null ? 4 : profile.Hours);
            currentAirport = airports[airport.SelectedIndex];
            LoadTerminals(profile == null ? defaults.Value : profile.Terminal);
            LoadCategories(profile == null ? null : profile.International);
            LoadLayouts(initialStyle, profile == null ? DisplayLayout.Automatic : profile.Layout);

            mode.SelectedIndexChanged += (sender, args) => UpdateMode();
            airport.SelectedIndexChanged += (sender, args) =>
            {
                terminals[currentAirport.Id] = (string)terminal.SelectedItem;
                currentAirport = airports[airport.SelectedIndex];
                string saved;
                terminals.TryGetValue(currentAirport.Id, out saved);
                LoadTerminals(saved);
                LoadCategories(SelectedCategory);
                UpdateMode();
            };
            style.SelectedIndexChanged += (sender, args) =>
            {
                string styleId = MainWindow.Styles[style.SelectedIndex].Key;
                var choice = MainWindow.DefaultFeed(styleId);
                airport.SelectedIndex = Array.FindIndex(airports, item => item.Id == choice.Key);
                terminal.SelectedItem = choice.Value;
                if (styleId == "FIDS-4") LoadCategories(true);
                LoadLayouts(styleId, layouts[layout.SelectedIndex]);
            };
            UpdateMode();
        }

        private ComboBox Choice(string name, int row, IEnumerable<string> values)
        {
            RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var label = new Label { Text = name, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 4, 14, 4) };
            var list = new ComboBox { AccessibleName = name, DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
            list.Items.AddRange(values.ToArray());
            Controls.Add(label, 0, row);
            Controls.Add(list, 1, row);
            return list;
        }

        private void LoadTerminals(string selected)
        {
            terminal.Items.Clear();
            terminal.Items.AddRange(currentAirport.Terminals.Select(item => item.Key).ToArray());
            int index = selected == null ? -1 : terminal.Items.IndexOf(selected);
            terminal.SelectedIndex = index < 0 ? 0 : index;
        }

        private void UpdateMode()
        {
            foreach (var item in new[] { style, airport, terminal, hours, layout }) item.Enabled = mode.SelectedIndex == 1;
            category.Enabled = mode.SelectedIndex == 1 && currentAirport.HasCategories;
        }

        private bool? SelectedCategory
        {
            get { return category.SelectedIndex == 0 ? (bool?)null : category.SelectedIndex == 2; }
        }

        private void LoadCategories(bool? international)
        {
            category.Items.Clear();
            category.Items.AddRange(currentAirport.HasCategories ? MainWindow.CategoryLabels : new[] { MainWindow.CategoryLabels[0] });
            category.SelectedIndex = !currentAirport.HasCategories || !international.HasValue ? 0 : international.Value ? 2 : 1;
        }

        private void LoadLayouts(string styleId, DisplayLayout previous)
        {
            layouts = MainWindow.LayoutChoices.Where(choice => MainWindow.SupportsIntegratedLayout(styleId, choice)).ToArray();
            layout.Items.Clear();
            layout.Items.AddRange(layouts.Select(choice => MainWindow.LayoutLabel(styleId, choice)).ToArray());
            layout.SelectedIndex = Math.Max(0, Array.IndexOf(layouts, previous));
        }

        internal SaverProfile Profile()
        {
            if (mode.SelectedIndex == 0) return null;
            return new SaverProfile(MainWindow.Styles[style.SelectedIndex].Key, currentAirport.Id, (string)terminal.SelectedItem,
                DisplaySettings.HourOptions[hours.SelectedIndex], layouts[layout.SelectedIndex], SelectedCategory);
        }
    }
}
