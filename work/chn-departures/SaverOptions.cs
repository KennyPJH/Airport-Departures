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
            using (var font = new Font("Microsoft YaHei UI", 9f))
            using (var dialog = new Form
            {
                Text = "Airport-Departures 屏幕保护程序设置", Font = font, AutoScaleMode = AutoScaleMode.Dpi,
                AutoScaleDimensions = new SizeF(96, 96), ClientSize = new Size(538, 306),
                StartPosition = FormStartPosition.CenterScreen, FormBorderStyle = FormBorderStyle.FixedDialog,
                MaximizeBox = false, MinimizeBox = false
            })
            {
                var tabs = new TabControl { Dock = DockStyle.Fill, Multiline = true };
                var panels = new SaverOptionPanel[screens.Length];
                for (int index = 0; index < screens.Length; index++)
                {
                    var screen = screens[index];
                    var tab = new TabPage((screen.Primary ? "主屏 · " : "") + screen.DeviceName.TrimStart('\\', '.') +
                        " · " + screen.Bounds.Width + " × " + screen.Bounds.Height);
                    panels[index] = new SaverOptionPanel(feeds.Airports, saved.Get(screen.DeviceName));
                    tab.Controls.Add(panels[index]);
                    tabs.TabPages.Add(tab);
                }
                var buttons = new FlowLayoutPanel
                {
                    Dock = DockStyle.Bottom, AutoSize = true, WrapContents = false,
                    FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(8)
                };
                var ok = new Button { Text = "确定", DialogResult = DialogResult.OK, AutoSize = true };
                var cancel = new Button { Text = "取消", DialogResult = DialogResult.Cancel, AutoSize = true };
                buttons.Controls.AddRange(new Control[] { cancel, ok });
                dialog.Controls.Add(tabs);
                dialog.Controls.Add(buttons);
                dialog.AcceptButton = ok;
                dialog.CancelButton = cancel;
                if (dialog.ShowDialog() != DialogResult.OK) return;
                for (int index = 0; index < screens.Length; index++)
                    saved.Set(screens[index].DeviceName, panels[index].Profile());
                try { saved.Save(SaverProfiles.SettingsPath); }
                catch (IOException error) { ShowSaveError(error); }
                catch (UnauthorizedAccessException error) { ShowSaveError(error); }
            }
        }

        private static void ShowSaveError(Exception error)
        {
            MessageBox.Show("无法保存屏保设置。\n" + error.Message, "Airport-Departures", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    internal sealed class SaverOptionPanel : TableLayoutPanel
    {
        private readonly ComboBox mode, style, airport, terminal, hours, layout;
        private readonly FeedAirport[] airports;
        private readonly Dictionary<string, string> terminals = new Dictionary<string, string>();
        private FeedAirport currentAirport;

        internal SaverOptionPanel(FeedAirport[] airports, SaverProfile profile)
        {
            this.airports = airports;
            Dock = DockStyle.Fill;
            ColumnCount = 2;
            Padding = new Padding(14, 12, 14, 8);
            ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            mode = Choice("模式", 0, new[] { "原版 14 项轮播", "独立航显" });
            style = Choice("UI 版式", 1, MainWindow.Styles.Select(item => item.Value));
            airport = Choice("机场 / 数据源", 2, airports.Select(item => item.Label));
            terminal = Choice("航站楼", 3, new string[0]);
            hours = Choice("时间窗", 4, DisplaySettings.HourOptions.Select(value => value + " 小时"));
            layout = Choice("屏幕布局", 5, MainWindow.LayoutChoices.Select(MainWindow.LayoutName));

            mode.SelectedIndex = profile == null ? 0 : 1;
            string initialStyle = profile == null ? "FIDS-2" : MainWindow.ActiveStyleId(profile.Style);
            var defaults = MainWindow.DefaultFeed(initialStyle);
            style.SelectedIndex = Array.FindIndex(MainWindow.Styles, item => item.Key == initialStyle);
            airport.SelectedIndex = Array.FindIndex(airports, item => item.Id == (profile == null ? defaults.Key : profile.Airport));
            hours.SelectedIndex = Array.IndexOf(DisplaySettings.HourOptions, profile == null ? 4 : profile.Hours);
            layout.SelectedIndex = Array.IndexOf(MainWindow.LayoutChoices, profile == null ? DisplayLayout.Automatic : profile.Layout);
            currentAirport = airports[airport.SelectedIndex];
            LoadTerminals(profile == null ? defaults.Value : profile.Terminal);

            mode.SelectedIndexChanged += (sender, args) => UpdateMode();
            airport.SelectedIndexChanged += (sender, args) =>
            {
                terminals[currentAirport.Id] = (string)terminal.SelectedItem;
                currentAirport = airports[airport.SelectedIndex];
                string saved;
                terminals.TryGetValue(currentAirport.Id, out saved);
                LoadTerminals(saved);
            };
            style.SelectedIndexChanged += (sender, args) =>
            {
                var choice = MainWindow.DefaultFeed(MainWindow.Styles[style.SelectedIndex].Key);
                airport.SelectedIndex = Array.FindIndex(airports, item => item.Id == choice.Key);
                terminal.SelectedItem = choice.Value;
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
        }

        internal SaverProfile Profile()
        {
            if (mode.SelectedIndex == 0) return null;
            return new SaverProfile(MainWindow.Styles[style.SelectedIndex].Key, currentAirport.Id, (string)terminal.SelectedItem,
                DisplaySettings.HourOptions[hours.SelectedIndex], MainWindow.LayoutChoices[layout.SelectedIndex]);
        }
    }
}
