using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

namespace PkxDepartures
{
    internal static class XmnChecks
    {
        private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private static object Get(object value, string name) { return value.GetType().GetField(name, Flags).GetValue(value); }
        private static void Set(object value, string name, object field) { value.GetType().GetField(name, Flags).SetValue(value, field); }
        private static int IntProperty(object value, string name) { return (int)value.GetType().GetProperty(name, Flags).GetValue(value, null); }
        private static void Assert(bool condition, string label) { if (!condition) throw new Exception(label); }

        [STAThread]
        private static int Main(string[] args)
        {
            string output = args[0];
            Directory.CreateDirectory(output);
            try
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                FilterChecks();
                ParseChecks();
                XmnStatusChecks.Run(output);
                using (var board = new XmnBoard())
                {
                    board.ToggleDemo();
                    var snapshot = new XmnSnapshot { Published = new DateTime(2026, 11, 23, 21, 10, 0) };
                    for (int index = 0; index < 83; index++)
                        snapshot.Flights.Add(new XmnFlight { Number = "MF" + (8000 + index), Destination = "北京首都", DestinationCode = "PEK",
                            Gate = "05", Terminal = "T3", International = false, Status = "正在登机", Planned = TimeSpan.FromHours(22).Add(TimeSpan.FromMinutes(index)),
                            PlannedAt = snapshot.Published.AddMinutes(10 + index) });
                    Set(board, "snapshot", snapshot);
                    board.SelectFilter(XmnFilter.T3Domestic);
                    Assert(IntProperty(board, "PageCount") == 8, "Landscape page count");
                    board.SelectLayout(true);
                    for (int panels = 1; panels <= 4; panels++)
                    {
                        board.SelectPanels(panels);
                        Assert(IntProperty(board, "PageCount") == 11, "Portrait page count");
                        Assert(IntProperty(board, "PageGroups") == (11 + panels - 1) / panels, "Panel group count");
                        Set(board, "page", 0);
                        board.Turn(1);
                        Assert((int)Get(board, "page") == 1, "Group turn");
                        board.ToggleLanguage();
                        Assert(board.English, "All panels share English state");
                        AnimationChecks(board, output, panels);
                        Set(board, "page", IntProperty(board, "PageGroups") - 1);
                        board.Turn(1);
                        Assert((int)Get(board, "page") == 0, "Group wrap");
                    }
                    board.SelectLayout(false);
                    AnimationChecks(board, output, 0);
                    // Automatic English -> next page Chinese is one animation, with no intermediate page.
                    if (!board.English) board.ToggleLanguage();
                    Set(board, "page", 0);
                    Set(board, "nextPage", DateTime.UtcNow.AddSeconds(-1));
                    board.TickAsync().GetAwaiter().GetResult();
                    Assert(!board.English && (int)Get(board, "page") == 1 && Get(board, "transitionOld") != null, "Atomic automatic page/language transition");
                    board.ToggleLanguage();
                    board.ToggleLanguage();
                    board.Activate(false);
                    Assert(Get(board, "transitionOld") == null && !((System.Windows.Forms.Timer)Get(board, "animation")).Enabled, "Transition cleanup");
                }
                WindowChecks(output);
                FooterChecks(args.Skip(1).Where(arg => arg != "--live").ToArray());
                if (args.Contains("--live"))
                {
                    using (var feed = new XmnFeed())
                    {
                        var data = feed.ReadAsync(AirportFeed.BeijingTime(), CancellationToken.None).GetAwaiter().GetResult();
                        File.WriteAllLines(Path.Combine(output, "live.tsv"), new[] { "Published " + data.Published.ToString("s"), "Rows " + data.Flights.Count }
                            .Concat(data.Flights.Select(row => string.Join("\t", row.Number, row.Terminal, row.Via, row.Destination,
                                XmnFlight.FormatTime(row.Planned), row.Gate, row.Status))));
                        Assert(data.Flights.Count > 0, "Live XMN flight count");
                        File.AppendAllText(Path.Combine(output, "result.txt"), "PASS live XMN official feed: " + data.Flights.Count + " flights\r\n");
                    }
                }
                File.AppendAllText(Path.Combine(output, "result.txt"), "PASS: filtering, official HTML fields, standalone menus, footer fonts, portrait 1-4 panels, continuous page grouping, bilingual animation, fixed separators, rapid keys, cleanup.\r\n");
                return 0;
            }
            catch (Exception error) { File.WriteAllText(Path.Combine(output, "error.txt"), error.ToString()); return 1; }
        }

        private static void FilterChecks()
        {
            DateTime now = new DateTime(2026, 11, 27, 23, 55, 0);
            var row = new XmnFlight { Terminal = "T3", International = false, Status = "已起飞", PlannedAt = now.AddMinutes(-16), ActualDepartureAt = now.AddMinutes(-1) };
            foreach (string status in new[] { "起飞", "已起飞", "已起飛", "Departed", "DEPT.", "Airborne" })
            {
                row.Status = status;
                Assert(!XmnBoard.IsVisible(row, now, XmnFilter.T3Domestic), "STD departure cutoff " + status);
            }
            row.ActualDepartureAt = null;
            Assert(!XmnBoard.IsVisible(row, now, XmnFilter.T3Domestic), "Departure cutoff without actual time");
            row.PlannedAt = now.AddMinutes(-15);
            Assert(XmnBoard.IsVisible(row, now, XmnFilter.T3Domestic), "Strict STD cutoff boundary");
            row.Status = "延误";
            row.PlannedAt = now.AddHours(-2);
            Assert(XmnBoard.IsVisible(row, now, XmnFilter.T3Domestic), "Delayed old STD retained");
            row.PlannedAt = now.AddMinutes(30);
            Assert(XmnBoard.IsVisible(row, now, XmnFilter.T3Domestic), "Midnight flight retained");
            Assert(!XmnBoard.IsVisible(row, now, XmnFilter.T3International), "T3 international scope");
            row.International = true;
            Assert(XmnBoard.IsVisible(row, now, XmnFilter.T3International), "T3 international scope positive");
            row.Terminal = "T4";
            Assert(XmnBoard.IsVisible(row, now, XmnFilter.T4), "T4 scope");
        }

        private static void ParseChecks()
        {
            string html = "<select name=\"ddlDomesticCity\"><option value=\"SHE\">S- 沈阳</option><option value=\"WNZ\">W- 温州</option></select>" +
                "<div class=\"lkzn_conent_righta3\"><ul><li><a>MF8039<br>NS8039</a><a>厦门航空</a><a>T3</a><a>温州</a><a>沈阳</a><a>6:05</a><a></a><a>9:00</a><a></a><a>允许登机</a><a>05</a></li></ul></div>" +
                "<h3>数据刷新时间:2026/11/27 05:55:00</h3>";
            var data = XmnFeed.Parse(html);
            var row = data.Flights.Single();
            Assert(row.Number == "MF8039" && row.SharedNumbers.Single() == "NS8039" && row.Terminal == "T3" && row.Gate == "05" &&
                row.Via == "温州" && row.Destination == "沈阳" && row.Planned == TimeSpan.FromMinutes(365) && row.Status == "正在登机" &&
                row.Boarding == TimeSpan.FromMinutes(325), "Existing official source mapping preserved");
        }

        private static Bitmap Render(XmnBoard board)
        {
            Size size = (Size)board.GetType().GetProperty("CanvasSize", Flags).GetValue(board, null);
            board.Size = size;
            var bitmap = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
            using (var graphics = Graphics.FromImage(bitmap))
                board.GetType().GetMethod("OnPaint", Flags).Invoke(board, new object[] { new PaintEventArgs(graphics, new Rectangle(Point.Empty, size)) });
            return bitmap;
        }

        private static void AnimationChecks(XmnBoard board, string output, int panels)
        {
            board.Size = (Size)board.GetType().GetProperty("CanvasSize", Flags).GetValue(board, null);
            board.ToggleLanguage();
            long now = Stopwatch.GetTimestamp();
            Set(board, "transitionStarted", now);
            using (var first = Render(board))
            {
                Set(board, "transitionStarted", now - (long)(Stopwatch.Frequency * 0.23));
                using (var middle = Render(board))
                {
                    Set(board, "transitionStarted", now - Stopwatch.Frequency);
                    using (var final = Render(board))
                    {
                        int rows = board.Portrait ? 8 : 11, top = board.Portrait ? 166 : 174, height = board.Portrait ? 91 : 60;
                        int count = board.Portrait ? board.Panels : 1, width = board.Portrait ? 540 : 1600;
                        Color separator = board.Portrait ? Color.FromArgb(60, 91, 132) : Color.FromArgb(39, 50, 96);
                        for (int panel = 0; panel < count; panel++)
                            for (int row = 0; row <= rows; row++)
                                for (int x = 0; x < width; x++)
                                {
                                    int col = panel * (board.Portrait ? 548 : 0) + x, y = top + row * height - 1;
                                    Assert(first.GetPixel(col, y).ToArgb() == separator.ToArgb() && middle.GetPixel(col, y).ToArgb() == separator.ToArgb() &&
                                        final.GetPixel(col, y).ToArgb() == separator.ToArgb(), "Fixed full-width top-layer divider");
                                }
                        long changed = 0;
                        for (int y = top; y < top + height * rows; y += 4)
                            for (int x = 0; x < width; x += 4)
                                if (first.GetPixel(x, y) != middle.GetPixel(x, y)) changed++;
                        Assert(changed > 30, "Animation produces intermediate frames");
                        if (!board.Portrait)
                            for (int y = top + 3; y < top + height * rows - 3; y += 7)
                            {
                                int color = first.GetPixel(650, y).ToArgb();
                                Assert(middle.GetPixel(650, y).ToArgb() == color && final.GetPixel(650, y).ToArgb() == color,
                                    "Landscape background watermark remains stationary during animation");
                            }
                        else
                            Assert(first.GetPixel(270, 800).ToArgb() == Color.FromArgb(36, 69, 105).ToArgb(), "Portrait has no background watermark");
                        middle.Save(Path.Combine(output, "animation-" + panels + "-middle.png"));
                        final.Save(Path.Combine(output, "board-" + panels + ".png"));
                    }
                }
            }
        }

        private static void WindowChecks(string output)
        {
            using (var window = new DepartureWindow(true))
            {
                window.Show();
                Application.DoEvents();
                var footer = (StatusStrip)Get(window, "footer");
                var terminal = (ToolStripDropDownButton)Get(window, "terminal");
                Assert(terminal.DropDownItems.Count == 3 && terminal.DropDownItems[1].Text == "T3 国际/港澳台" &&
                    !terminal.DropDownItems.Cast<ToolStripItem>().Any(item => item.Text.Contains("全部")), "Three terminal choices with ASCII slash");
                Assert(footer.Items[1] == terminal && footer.Items[2] == Get(window, "clock"), "Terminal selector before clock");
                terminal.DropDownItems[1].PerformClick();
                Assert(((XmnBoard)Get(window, "board")).Filter == XmnFilter.T3International, "Bottom selector changes filter");
                typeof(XmnBoard).GetMethod("StopTransition", Flags).Invoke(Get(window, "board"), null);
                Assert(Math.Abs(footer.Font.SizeInPoints - 12) < 0.01, "Footer 12pt");
                window.Size = new Size(1280, 780);
                Application.DoEvents();
                Assert(footer.Items.Cast<ToolStripItem>().All(item => item.Placement == ToolStripItemPlacement.Main && item.Bounds.Left >= 0 && item.Bounds.Right <= footer.Width), "Wide footer keeps every control visible");
                File.WriteAllLines(Path.Combine(output, "footer-wide-layout.txt"), footer.Items.Cast<ToolStripItem>().Select(item => item.Text + " | " + item.Bounds + " | " + item.Placement));
                using (var bitmap = new Bitmap(window.Width, window.Height)) { window.DrawToBitmap(bitmap, new Rectangle(0, 0, window.Width, window.Height)); bitmap.Save(Path.Combine(output, "window-wide.png")); }
                window.GetType().GetMethod("SelectLayout", Flags).Invoke(window, new object[] { true });
                window.PerformLayout();
                Application.DoEvents();
                using (var bitmap = new Bitmap(window.Width, window.Height)) { window.DrawToBitmap(bitmap, new Rectangle(0, 0, window.Width, window.Height)); bitmap.Save(Path.Combine(output, "window-narrow.png")); }
                File.WriteAllLines(Path.Combine(output, "footer-layout.txt"), footer.Items.Cast<ToolStripItem>().Select(item => item.Text + " | " + item.Bounds + " | " + item.Placement));
                Assert(footer.Items.Cast<ToolStripItem>().All(item => item.Placement == ToolStripItemPlacement.Main && item.Bounds.Left >= 0 && item.Bounds.Right <= footer.Width), "Narrow footer keeps every control visible");
                window.Close();
            }
        }

        private static void FooterChecks(string[] paths)
        {
            foreach (string path in paths)
            {
                var assembly = Assembly.Load(File.ReadAllBytes(path));
                var type = assembly.GetTypes().Single(candidate => candidate.Name == "DepartureWindow");
                var constructor = type.GetConstructors(Flags).First(candidate => candidate.GetParameters().All(parameter => parameter.IsOptional));
                object[] values = constructor.GetParameters().Select(parameter => parameter.DefaultValue).ToArray();
                using (var window = (Form)constructor.Invoke(values))
                {
                    var strip = (StatusStrip)Get(window, "footer");
                    Assert(Math.Abs(strip.Font.SizeInPoints - 12) < 0.01, "Airport footer 12pt: " + path);
                    Assert(strip.Padding.Top == 4 && strip.Padding.Bottom == 4, "Airport footer spacing: " + path);
                }
            }
        }
    }
}
