using System;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]
[assembly: System.Reflection.AssemblyTitle("XMN Departures")]
[assembly: System.Reflection.AssemblyVersion("1.0.2.0")]
[assembly: System.Reflection.AssemblyDescription("Standalone Xiamen Gaoqi departure board")]

namespace PkxDepartures
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            if (args.Length >= 2 && args[0] == "--xmn-preview")
            {
                XmnBoard.SavePreview(args[1], args.Contains("--en"), args.Contains("--portrait"));
                return;
            }
            Application.Run(new DepartureWindow(args.Contains("--demo")));
        }
    }

    internal sealed class DepartureWindow : Form
    {
        private readonly XmnBoard board = new XmnBoard { Dock = DockStyle.Fill };
        private readonly StatusStrip footer = new StatusStrip { Dock = DockStyle.Bottom, SizingGrip = true };
        private readonly ToolStripStatusLabel connection = new ToolStripStatusLabel { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
        private readonly ToolStripDropDownButton terminal = new ToolStripDropDownButton("选择航站楼/航班");
        private readonly ToolStripStatusLabel clock = new ToolStripStatusLabel();
        private readonly ToolStripDropDownButton controls = new ToolStripDropDownButton("选项");
        private readonly ContextMenuStrip menu = new ContextMenuStrip();
        private readonly ToolStripMenuItem filterMenu = new ToolStripMenuItem("选择航站楼/航班");
        private readonly ToolStripMenuItem[] filterItems = new ToolStripMenuItem[3];
        private readonly ToolStripMenuItem[] terminalItems = new ToolStripMenuItem[3];
        private readonly ToolStripMenuItem layoutMenu = new ToolStripMenuItem("屏幕布局");
        private readonly ToolStripMenuItem landscape = new ToolStripMenuItem("横屏 · 16:9");
        private readonly ToolStripMenuItem portrait = new ToolStripMenuItem("竖屏 · 9:16");
        private readonly ToolStripMenuItem panelsMenu = new ToolStripMenuItem("并排显示");
        private readonly ToolStripMenuItem[] panelItems = new ToolStripMenuItem[4];
        private readonly ToolStripMenuItem refresh = new ToolStripMenuItem("刷新航班", null, null, Keys.F5);
        private readonly ToolStripMenuItem previous = new ToolStripMenuItem("上一页");
        private readonly ToolStripMenuItem next = new ToolStripMenuItem("下一页");
        private readonly ToolStripMenuItem pause = new ToolStripMenuItem("暂停自动翻页");
        private readonly ToolStripMenuItem language = new ToolStripMenuItem("English");
        private readonly ToolStripMenuItem sample = new ToolStripMenuItem("厦门样例数据");
        private readonly ToolStripMenuItem pin = new ToolStripMenuItem("置顶");
        private readonly ToolStripMenuItem full = new ToolStripMenuItem("全屏");
        private readonly Timer timer = new Timer { Interval = 1000 };
        private bool fullScreen, stopping;
        private bool arrangingFooter, narrowFooter;
        private Rectangle normalBounds;
        private FormWindowState normalState;

        internal DepartureWindow(bool demo = false)
        {
            AutoScaleMode = AutoScaleMode.Dpi;
            StartPosition = FormStartPosition.CenterScreen;
            MinimumSize = new Size(360, 360);
            Rectangle area = Screen.PrimaryScreen.WorkingArea;
            Size = new Size(Math.Min(1500, area.Width), Math.Min(800, area.Height));
            BackColor = board.BackColor;
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            KeyPreview = true;
            Text = "厦门高崎机场 · XMN Departures";
            footer.BackColor = Color.FromArgb(22, 26, 45);
            footer.ForeColor = Color.FromArgb(211, 221, 241);
            footer.Font = BoardView.DisplayFont(12f, GraphicsUnit.Point);
            menu.Font = BoardView.DisplayFont(12f, GraphicsUnit.Point);
            terminal.DropDown.Font = menu.Font;
            footer.Padding = new Padding(10, 4, 10, 4);
            footer.Items.AddRange(new ToolStripItem[] { connection, terminal, clock, controls });
            Controls.Add(board);
            Controls.Add(footer);

            string[] labels = { "T3 国内", "T3 国际/港澳台", "T4" };
            for (int index = 0; index < labels.Length; index++)
            {
                XmnFilter filter = (XmnFilter)index;
                var contextOption = new ToolStripMenuItem(labels[index]);
                var bottomOption = new ToolStripMenuItem(labels[index]);
                contextOption.Click += (sender, args) => SelectFilter(filter);
                bottomOption.Click += (sender, args) => SelectFilter(filter);
                filterItems[index] = contextOption;
                terminalItems[index] = bottomOption;
                filterMenu.DropDownItems.Add(contextOption);
                terminal.DropDownItems.Add(bottomOption);
            }
            terminal.DropDownDirection = ToolStripDropDownDirection.AboveLeft;
            layoutMenu.DropDownItems.AddRange(new ToolStripItem[] { landscape, portrait });
            landscape.Click += (sender, args) => SelectLayout(false);
            portrait.Click += (sender, args) => SelectLayout(true);
            for (int index = 0; index < panelItems.Length; index++)
            {
                int count = index + 1;
                var item = new ToolStripMenuItem(count + " 屏") { ShortcutKeyDisplayString = "Ctrl+" + count };
                item.Click += (sender, args) => SelectPanels(count);
                panelItems[index] = item;
                panelsMenu.DropDownItems.Add(item);
            }
            refresh.Click += async (sender, args) => { await board.RefreshAsync(); UpdateFooter(); };
            previous.Click += (sender, args) => { board.Turn(-1); UpdateFooter(); };
            next.Click += (sender, args) => { board.Turn(1); UpdateFooter(); };
            pause.Click += (sender, args) => { board.TogglePause(); UpdateFooter(); };
            language.ShortcutKeyDisplayString = "E";
            language.Click += (sender, args) => { board.ToggleLanguage(); UpdateFooter(); };
            sample.Click += (sender, args) => { board.ToggleDemo(); UpdateFooter(); };
            pin.Click += (sender, args) => { TopMost = !TopMost; UpdateFooter(); };
            full.ShortcutKeyDisplayString = "F11";
            full.Click += (sender, args) => ToggleFullScreen();
            menu.Items.AddRange(new ToolStripItem[] { filterMenu, layoutMenu, panelsMenu, new ToolStripSeparator(),
                refresh, previous, next, pause, language, new ToolStripSeparator(), sample, pin, full });
            board.ContextMenuStrip = menu;
            controls.DropDown = menu;
            controls.DropDownDirection = ToolStripDropDownDirection.AboveLeft;
            board.DoubleClick += (sender, args) => ToggleFullScreen();
            timer.Tick += async (sender, args) =>
            {
                if (stopping) return;
                await board.TickAsync();
                if (!stopping) UpdateFooter();
            };
            Shown += async (sender, args) =>
            {
                board.Activate(true);
                timer.Start();
                await board.RefreshAsync();
                if (!stopping) UpdateFooter();
            };
            if (demo) board.ToggleDemo();
            UpdateFooter();
        }

        private void SelectFilter(XmnFilter filter) { board.SelectFilter(filter); UpdateFooter(); }
        private void SelectLayout(bool value) { board.SelectLayout(value); FitBoard(); UpdateFooter(); }
        private void SelectPanels(int count)
        {
            if (!board.Portrait) return;
            board.SelectPanels(count);
            FitBoard();
            UpdateFooter();
        }

        private void FitBoard()
        {
            if (fullScreen || WindowState != FormWindowState.Normal) return;
            Rectangle area = Screen.FromControl(this).WorkingArea;
            double aspect = board.Portrait ? (540.0 * board.Panels + 8 * (board.Panels - 1)) / 960 : 1600.0 / 900;
            int frameWidth = Width - ClientSize.Width;
            int frameHeight = Height - ClientSize.Height + footer.Height;
            int boardHeight = Math.Min(740, area.Height - frameHeight - 12);
            int width = (int)Math.Round(boardHeight * aspect) + frameWidth;
            if (width > area.Width)
            {
                width = area.Width;
                boardHeight = (int)((width - frameWidth) / aspect);
            }
            int height = boardHeight + frameHeight;
            SetBounds(Math.Max(area.Left, Math.Min(area.Right - width, Left + (Width - width) / 2)),
                Math.Max(area.Top, Math.Min(area.Bottom - height, Top)), width, height);
        }

        private void UpdateFooter()
        {
            connection.Text = board.Demo ? "厦门 · 样例数据" : "厦门 · 高崎机场";
            clock.Text = AirportFeed.BeijingTime().ToString("HH:mm", CultureInfo.InvariantCulture) + " UTC+8";
            for (int index = 0; index < filterItems.Length; index++)
                filterItems[index].Checked = terminalItems[index].Checked = (int)board.Filter == index;
            landscape.Checked = !board.Portrait;
            portrait.Checked = board.Portrait;
            panelsMenu.Enabled = board.Portrait;
            for (int index = 0; index < panelItems.Length; index++) panelItems[index].Checked = board.Panels == index + 1;
            previous.Enabled = next.Enabled = board.CanTurn;
            refresh.Enabled = !board.Demo;
            pause.Checked = board.Paused;
            sample.Checked = board.Demo;
            pin.Checked = TopMost;
            full.Checked = fullScreen;
            language.Text = board.English ? "简体中文" : "English";
            ArrangeFooter();
        }

        protected override void OnClientSizeChanged(EventArgs e)
        {
            base.OnClientSizeChanged(e);
            if (footer != null && terminal != null && controls != null) ArrangeFooter();
        }

        private void ArrangeFooter()
        {
            if (arrangingFooter || footer.Items.Count == 0) return;
            arrangingFooter = true;
            try
            {
                int needed = terminal.GetPreferredSize(Size.Empty).Width + controls.GetPreferredSize(Size.Empty).Width +
                    TextRenderer.MeasureText("23:59 UTC+8", footer.Font).Width + TextRenderer.MeasureText(connection.Text, footer.Font).Width + 50;
                bool narrow = ClientSize.Width < needed;
                if (narrow != narrowFooter || footer.LayoutStyle != ToolStripLayoutStyle.Flow)
                {
                    narrowFooter = narrow;
                    footer.SuspendLayout();
                    footer.Items.Clear();
                    footer.LayoutStyle = ToolStripLayoutStyle.Flow;
                    connection.Spring = false;
                    connection.AutoSize = false;
                    footer.Items.AddRange(narrow ? new ToolStripItem[] { connection, controls, terminal, clock } :
                        new ToolStripItem[] { connection, terminal, clock, controls });
                    var flow = (FlowLayoutSettings)footer.LayoutSettings;
                    flow.WrapContents = true;
                    flow.SetFlowBreak(controls, narrow);
                    footer.ResumeLayout();
                }
                clock.Text = AirportFeed.BeijingTime().ToString("HH:mm", CultureInfo.InvariantCulture) + (narrow ? "" : " UTC+8");
                clock.ToolTipText = "北京时间 UTC+8";
                int reserved = controls.GetPreferredSize(Size.Empty).Width + controls.Margin.Horizontal;
                if (!narrow) reserved += terminal.GetPreferredSize(Size.Empty).Width + terminal.Margin.Horizontal +
                    clock.GetPreferredSize(Size.Empty).Width + clock.Margin.Horizontal;
                connection.Width = Math.Max(1, footer.ClientSize.Width - footer.Padding.Horizontal - connection.Margin.Horizontal - reserved - 4);
                connection.Height = controls.GetPreferredSize(Size.Empty).Height;
                footer.PerformLayout();
            }
            finally { arrangingFooter = false; }
        }

        private void ToggleFullScreen()
        {
            fullScreen = !fullScreen;
            if (fullScreen)
            {
                normalBounds = Bounds;
                normalState = WindowState;
                WindowState = FormWindowState.Normal;
                FormBorderStyle = FormBorderStyle.None;
                footer.Hide();
                Bounds = Screen.FromControl(this).Bounds;
            }
            else
            {
                FormBorderStyle = FormBorderStyle.Sizable;
                Bounds = normalBounds;
                WindowState = normalState;
                footer.Show();
            }
            UpdateFooter();
        }

        protected override bool ProcessCmdKey(ref Message message, Keys keyData)
        {
            switch (keyData)
            {
                case Keys.E: board.ToggleLanguage(); UpdateFooter(); return true;
                case Keys.F11: ToggleFullScreen(); return true;
                case Keys.Escape: if (fullScreen) { ToggleFullScreen(); return true; } break;
                case Keys.Space: board.TogglePause(); UpdateFooter(); return true;
                case Keys.Right: case Keys.PageDown: board.Turn(1); UpdateFooter(); return true;
                case Keys.Left: case Keys.PageUp: board.Turn(-1); UpdateFooter(); return true;
                case Keys.F6: SelectFilter(XmnFilter.T3Domestic); return true;
                case Keys.F7: SelectFilter(XmnFilter.T3International); return true;
                case Keys.F8: SelectFilter(XmnFilter.T4); return true;
                case Keys.Control | Keys.D1: SelectPanels(1); return true;
                case Keys.Control | Keys.D2: SelectPanels(2); return true;
                case Keys.Control | Keys.D3: SelectPanels(3); return true;
                case Keys.Control | Keys.D4: SelectPanels(4); return true;
            }
            return base.ProcessCmdKey(ref message, keyData);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            stopping = true;
            timer.Stop();
            board.Activate(false);
            base.OnFormClosed(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { timer.Dispose(); menu.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
