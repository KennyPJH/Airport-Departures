using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using PkxDepartures;
namespace ChnDepartures
{
    internal static class ChnSaverChecks
    {
        static void Check(bool ok,string text){if(!ok)throw new Exception(text);}
        internal static void Run(string output)
        {
            Check(ChnScreenSaver.Order.SequenceEqual(new[]{"PEK-T3-D","PEK-T3-I","PEK-T2-D","PEK-T2-I","PKX-D","PKX-I","CAN-T2-D","CAN-T2-I","CAN-T3-D","CAN-T3-I","XMN-T3-D","XMN-T3-I","XMN-T4-D","HKG-T1-I"}),"Saver order");
            foreach(int pages in new[]{1,2,3})foreach(int languages in new[]{2,3})
            {
                var tracker=new RoundTracker();Check(!tracker.Observe(null),"Loading counted as round");
                for(int p=0;p<pages;p++)for(int lang=0;lang<languages;lang++)Check(!tracker.Observe(p+"|"+lang),"Premature cycle completion");
                Check(tracker.Observe("0|0"),"Round did not complete");
            }
            foreach(var size in new[]{new Size(1920,1080),new Size(2560,1440),new Size(1080,1920),new Size(1366,768)})
            {var r=SaverSurface.Fit(size,new Size(1920,1080));Check(r.X>=0&&r.Y>=0&&r.Right<=size.Width&&r.Bottom<=size.Height,"Screen cropping");Check(Math.Abs(r.Width/(float)r.Height-16f/9)<0.01,"Screen stretch");}
            using(var host=new Form{Opacity=0,ClientSize=new Size(640,360),ShowInTaskbar=false})
            {
                host.Show();
                File.WriteAllText(Path.Combine(output,"saver-progress.txt"),"Creating session\r\n");
                var session=new SaverSession(host.Handle,true);
                Application.DoEvents();
                File.AppendAllText(Path.Combine(output,"saver-progress.txt"),"Created session\r\n");
                try
                {
                    XmnBoard xiamen = null;
                    for(int i=0;i<14;i++)
                    {
                        File.AppendAllText(Path.Combine(output,"saver-progress.txt"),"Selection "+i+"\r\n");
                        session.Tick();
                        File.AppendAllText(Path.Combine(output,"saver-progress.txt"),"Painted "+i+"\r\n");
                        var window=(MainWindow)AirportModule.Get(session,"source");
                        Check(session.RotationSelection==ChnScreenSaver.Order[i],"Actual saver order mismatch");
                        if (i >= 10 && i <= 12)
                        {
                            var board = (XmnBoard)AirportModule.Get(session, "xiamen");
                            Check(window == null && board != null && !board.Portrait,
                                "XMN rotation must use the FIDS landscape board");
                            if (xiamen == null) xiamen = board;
                            Check(ReferenceEquals(xiamen, board), "XMN scopes must share the same live board");
                            CheckXiamenScope(board, i == 10 ? XmnFilter.T3Domestic : i == 11 ? XmnFilter.T3International : XmnFilter.T4);
                            ((Bitmap)AirportModule.Get(session,"frame")).Save(Path.Combine(output, "saver-" + session.RotationSelection + ".png"));
                        }
                        else
                        {
                            Check(window != null && window.Selection.Id == ChnScreenSaver.Order[i],
                                "Original board differs from rotation selection");
                            if (i == 13) Check(xiamen.IsDisposed, "XMN board must be disposed after its last scope");
                        }
                        if(i==0)((Bitmap)AirportModule.Get(session,"frame")).Save(Path.Combine(output,"saver-preview.png"));
                        if (i == 10) CheckXiamenRound(session, xiamen);
                        else session.Advance();
                        File.AppendAllText(Path.Combine(output,"saver-progress.txt"),"Advanced "+i+"\r\n");
                        Application.DoEvents();
                    }
                }
                finally{session.ExitThread();session.Dispose();}
                host.Close();
            }
            using(var old=new Bitmap(320,180))using(var current=new Bitmap(320,180))using(var image=new Bitmap(320,180))
            using(var a=Graphics.FromImage(old))using(var b=Graphics.FromImage(current))
            using(var surface=new SaverSurface(IntPtr.Zero){ClientSize=new Size(320,180),Frame=current,Outgoing=old,Progress=0.5f})
            {a.Clear(Color.Red);b.Clear(Color.Blue);surface.DrawToBitmap(image,new Rectangle(0,0,320,180));Check(image.GetPixel(160,20).R>200&&image.GetPixel(160,160).B>200,"Upward airport animation");image.Save(Path.Combine(output,"saver-airport-transition.png"));}
            CheckRotationRendering();
            CheckProfiles(output);
            CheckSettingsLayout(output);
            CheckMixedDisplays(output);
            File.WriteAllText(Path.Combine(output,"saver-result.txt"),"PASS: 14-item order, FIDS Xiamen scopes and bilingual pagination, settings layout and round-trip by device, independent monitors with shared rotation, and hot-plug cleanup.\r\n");
        }

        private static void CheckRotationRendering()
        {
            using (var host = new Form { Opacity = 0, ShowInTaskbar = false })
            {
                host.Show();
                var resolution = new Size(3840, 2160);
                using (var session = new SaverSession(host.Handle, true, detectDisplays: () =>
                    new[] { new SaverTarget("rotation", new Rectangle(Point.Empty, resolution), host.Handle) }))
                {
                    try
                    {
                        session.Tick();
                        var frame = (Bitmap)AirportModule.Get(session, "frame");
                        var board = ((MainWindow)AirportModule.Get(session, "source")).Module.Board;
                        Check(frame.Size == resolution && board.ClientSize == resolution,
                            "4K rotation paints at the display's native resolution");

                        var original = frame.GetPixel(10, 10);
                        frame.SetPixel(10, 10, Color.Magenta);
                        frame.SetPixel(50, 50, Color.Magenta);
                        board.Invalidate(new Rectangle(8, 8, 5, 5));
                        session.Tick();
                        Check(frame.GetPixel(10, 10) == original && frame.GetPixel(50, 50).ToArgb() == Color.Magenta.ToArgb(),
                            "Rotation repaints only the invalidated area");

                        resolution = new Size(1080, 1920);
                        session.FitScreens();
                        session.Tick();
                        frame = (Bitmap)AirportModule.Get(session, "frame");
                        var fitted = SaverSurface.Fit(resolution, new Size(16, 9));
                        Check(frame.Size == fitted.Size && board.ClientSize == fitted.Size,
                            "Rotation resize keeps the landscape aspect ratio without rendering unused pixels");
                    }
                    finally { session.ExitThread(); }
                }
                host.Close();
            }
        }

        private static void CheckXiamenScope(XmnBoard board, XmnFilter filter)
        {
            var rows = (XmnFlight[])AirportModule.Get(board, "visibleFlights");
            string terminal = filter == XmnFilter.T4 ? "T4" : "T3";
            bool international = filter == XmnFilter.T3International;
            Check(board.Filter == filter && board.RotationState == "0|False" &&
                rows.Length > 0 && rows.All(row => row.Terminal == terminal && row.International == international),
                "XMN rotation must start at the first Chinese page for the selected terminal and category");
        }

        private static void CheckXiamenRound(SaverSession session, XmnBoard board)
        {
            var snapshot = (XmnSnapshot)AirportModule.Get(board, "snapshot");
            DateTime first = snapshot.Published.AddHours(1);
            for (int n = 0; n < 12; n++)
                snapshot.Flights.Add(new XmnFlight {
                    Number = "MF" + (8200 + n), Terminal = "T3", International = false, Status = "正在值机",
                    Destination = "上海", PlannedAt = first.AddMinutes(n), Planned = first.AddMinutes(n).TimeOfDay
                });

            foreach (string expected in new[] { "0|True", "1|False", "1|True", "0|False" })
            {
                AirportModule.Set(board, "nextPage", DateTime.MinValue);
                board.TickAsync().GetAwaiter().GetResult();
                Check(board.RotationState == expected, "XMN pagination/language rotation mismatch: " + expected);
                session.Tick();
                Check(session.RotationSelection == (expected == "0|False" ? "XMN-T3-I" : "XMN-T3-D"),
                    "XMN must advance only after the full bilingual round");
            }
        }

        private static void CheckSettingsLayout(string output)
        {
            using (var feeds = new IntegratedFeeds())
            using (var font = new Font("Microsoft YaHei UI", 9f))
            {
                var panels = new[] {
                    new SaverOptionPanel(feeds.Airports, null),
                    new SaverOptionPanel(feeds.Airports, new SaverProfile("FIDS-2", "FRA", "T1", 24, DisplayLayout.Single)),
                    new SaverOptionPanel(feeds.Airports, new SaverProfile("FIDS-0", "XMN", "T3", 4, DisplayLayout.Portrait))
                };
                var displays = new[] { "主屏 · DISPLAY2 · 3840 × 2160", "DISPLAY1 · 2880 × 1800", "DISPLAY3 · 1080 × 1920" };
                using (var dialog = SaverOptions.CreateDialog(displays, panels, font))
                {
                    dialog.Opacity = 0;
                    dialog.ShowInTaskbar = false;
                    dialog.Show();
                    Application.DoEvents();
                    var selector = dialog.Controls.OfType<TableLayoutPanel>().Single().Controls.OfType<ComboBox>().Single();
                    Check(selector.Items.Cast<string>().SequenceEqual(displays) && selector.SelectedIndex == 0,
                        "Display selector should list all monitors and start with the primary display");
                    for (int index = 0; index < panels.Length; index++)
                    {
                        selector.SelectedIndex = index;
                        Application.DoEvents();
                        var panel = panels[index];
                        var viewport = panel.Parent;
                        var rows = panel.Controls.OfType<ComboBox>().Where(box => box.Visible).ToArray();
                        Check(panels.Count(candidate => candidate.Visible) == 1 && rows.Length == 7 &&
                            rows.All(box =>
                            {
                                var bounds = box.Bounds;
                                bounds.Offset(panel.Location);
                                return panel.ClientRectangle.Contains(box.Bounds) && viewport.ClientRectangle.Contains(bounds);
                            }),
                            "Display " + index + " must show all seven settings without clipping");
                    }
                    selector.SelectedIndex = 1;
                    Check(panels[1].Profile().Hours == 24 && panels[2].Profile().Hours == 4 && panels[0].Profile() == null,
                        "Switching the selected display must retain its independent settings");
                    using (var screenshot = new Bitmap(dialog.Width, dialog.Height))
                    {
                        dialog.DrawToBitmap(screenshot, new Rectangle(Point.Empty, screenshot.Size));
                        screenshot.Save(Path.Combine(output, "saver-settings.png"));
                    }
                }
            }
        }

        private static void CheckProfiles(string output)
        {
            using (var feeds = new IntegratedFeeds())
            {
                string path = Path.Combine(output, "saver-check-profiles.tsv");
                var saved = new SaverProfiles();
                var profile = new SaverProfile("FIDS-2", "XMN", "T3", 24, DisplayLayout.Single, true);
                saved.Set("demo-1", profile);
                saved.Set("disconnected", new SaverProfile("FIDS-3", "ITM-demo", "全部", 2, DisplayLayout.Stacked));
                saved.Save(path);
                File.AppendAllText(path, "malformed\ninvalid\tFIDS-2\tXMN-demo\tT9\t4\t0\n" +
                    "old-xmn\tXMN\tXMN-demo\tT4\t6\t9\nold-can\tFIDS-1\tXMN-demo\tT3\t4\t0\n");
                var loaded = SaverProfiles.Load(path, feeds);
                var recovered = loaded.Get("DEMO-1");
                Check(recovered.Style == profile.Style && recovered.Airport == profile.Airport &&
                    recovered.Terminal == profile.Terminal && recovered.Hours == profile.Hours &&
                    recovered.Layout == profile.Layout && recovered.International == true, "Screen profile round trip");
                Check(loaded.Get("invalid") == null && loaded.Get("new-screen") == null, "Unknown profile falls back to rotation");
                Check(loaded.Get("old-xmn").Style == "FIDS-0" && loaded.Get("old-xmn").Terminal == "T4" &&
                    loaded.Get("old-xmn").Layout == (DisplayLayout)9 && loaded.Get("old-xmn").Airport == "XMN",
                    "Old Xiamen style and demo source migrate with their settings");
                Check(loaded.Get("old-can").Style == "CAN_T2" && loaded.Get("old-can").Airport == "XMN" &&
                    !loaded.Get("old-can").International.HasValue &&
                    loaded.Get("disconnected").Airport == "ITM", "Old profiles use the corresponding live airports");
                using (var rotation = new SaverOptionPanel(feeds.Airports, null))
                using (var custom = new SaverOptionPanel(feeds.Airports, recovered))
                {
                    Func<SaverOptionPanel, string, ComboBox> choice = (panel, name) =>
                        panel.Controls.OfType<ComboBox>().Single(item => item.AccessibleName == name);
                    Check(rotation.Profile() == null && !choice(rotation, "UI 版式").Enabled, "Default options stay in rotation");
                    Check(new[] { "机场 / 数据源", "航站楼", "UI 版式" }
                        .Select(name => custom.GetRow(choice(custom, name))).SequenceEqual(new[] { 1, 2, 3 }),
                        "Saver settings list airport and terminal before style");
                    Check((string)choice(custom, "时间窗").SelectedItem == "24 小时", "Restores the 24-hour choice");
                    Check((string)choice(custom, "航班类别").SelectedItem == "国际 / 港澳台", "Restores the selected flight category");
                    Check(choice(custom, "机场 / 数据源").Items.Cast<string>().All(item => !item.Contains("演示")) &&
                        choice(custom, "机场 / 数据源").Items.Count == 8, "Only real airports are selectable in saver profiles");
                    choice(custom, "UI 版式").SelectedIndex = Array.FindIndex(MainWindow.Styles, item => item.Key == "FIDS-3");
                    var changed = custom.Profile();
                    Check(changed.Style == "FIDS-3" && changed.Airport == "ITM" && changed.Terminal == "全部" &&
                        changed.Hours == recovered.Hours && changed.Layout == recovered.Layout, "Changing style selects its default airport and terminal");
                    choice(custom, "机场 / 数据源").SelectedIndex = Array.FindIndex(feeds.Airports, item => item.Id == "FRA");
                    Check(custom.Profile().Terminal == "全部" && custom.Profile().Style == "FIDS-3", "Airport change lists its own terminals");
                    choice(custom, "机场 / 数据源").SelectedIndex = Array.FindIndex(feeds.Airports, item => item.Id == "XMN");
                    Check(custom.Profile().Terminal == "T3", "Previous terminal is remembered");
                    choice(custom, "UI 版式").SelectedIndex = Array.FindIndex(MainWindow.Styles, item => item.Key == "FIDS-0");
                    var layouts = choice(custom, "屏幕布局");
                    layouts.SelectedItem = MainWindow.LayoutName(DisplayLayout.Portrait);
                    Check(custom.Profile().Layout == DisplayLayout.Portrait, "Xiamen offers a portrait layout");
                    choice(custom, "UI 版式").SelectedIndex = Array.FindIndex(MainWindow.Styles, item => item.Key == "PEK_T2");
                    Check(layouts.Items.Cast<string>().SequenceEqual(new[] { "自动（2×2）" }) &&
                        custom.Profile().Layout == DisplayLayout.Automatic, "Beijing T2 only offers its fixed layout");
                    Check(choice(custom, "航站楼").Items.Cast<string>().SequenceEqual(new[] { "全部", "T3", "T2" }),
                        "Beijing Capital can combine both terminals");
                    choice(custom, "机场 / 数据源").SelectedIndex = Array.FindIndex(feeds.Airports, item => item.Id == "CAN");
                    choice(custom, "航站楼").SelectedItem = "全部";
                    choice(custom, "航班类别").SelectedItem = "全部";
                    Check(custom.Profile().Terminal == "全部" && !custom.Profile().International.HasValue,
                        "Guangzhou can select all terminals and all categories at the same time");
                }
                loaded.Set("demo-1", null);
                loaded.Save(path);
                var after = SaverProfiles.Load(path, feeds);
                Check(after.Get("demo-1") == null && after.Get("disconnected") != null, "Switching to rotation preserves the other screens");
            }
        }

        private static void CheckMixedDisplays(string output)
        {
            Exception failure = null;
            using (var host = new Form { Opacity = 0, ClientSize = new Size(1200, 500), ShowInTaskbar = false })
            {
                host.Shown += async (sender, args) =>
                {
                    try { await RunMixedDisplays(host, output); }
                    catch (Exception error) { failure = error; }
                    finally { host.Close(); }
                };
                Application.Run(host);
            }
            if (failure != null) throw new InvalidOperationException("Mixed saver session", failure);
        }

        private static async Task RunMixedDisplays(Form host, string output)
        {
            var original = new SaverTarget("rotation", new Rectangle(0, 0, 480, 270), host.Handle);
            var landscape = new SaverTarget("landscape", new Rectangle(480, 0, 500, 300), host.Handle);
            var portrait = new SaverTarget("portrait", new Rectangle(980, 0, 220, 495), host.Handle);
            var connected = new[] { original, landscape, portrait };
            var profiles = new SaverProfiles();
            profiles.Set("landscape", new SaverProfile("FIDS-2", "XMN", "T3", 24, DisplayLayout.Single, true));
            profiles.Set("portrait", new SaverProfile("FIDS-3", "ITM", "全部", 2, DisplayLayout.Stacked));
            using (var session = new SaverSession(host.Handle, true, profiles, () => connected))
            {
                try
                {
                    var surfaces = (Dictionary<string, SaverSurface>)AirportModule.Get(session, "screens");
                    var first = surfaces["landscape"].CustomDisplay;
                    var second = surfaces["portrait"].CustomDisplay;
                    await WaitForRows(first, second);
                    var rotation = (MainWindow)AirportModule.Get(session, "source");
                    Check(rotation.Selection.Id == ChnScreenSaver.Order[0], "Mixed session starts the original rotation");
                    Check(!first.Footer.Visible && !second.Footer.Visible && surfaces["portrait"].ClientSize == portrait.Bounds.Size,
                        "Independent windows fit their monitor and hide the desktop footer");
                    Check((int)AirportModule.Get(first, "windowHours") == 24 && (string)AirportModule.Get(first, "dataTerminal") == "T3" &&
                        (int)AirportModule.Get(second, "windowHours") == 2 && (string)AirportModule.Get(second, "dataTerminal") == "全部",
                        "Two independent displays retain their own terminal and time window");
                    Check((bool?)AirportModule.Get(first, "international") == true && AirportModule.Get(second, "international") == null,
                        "Each saver display applies its own category");
                    var firstSource = (FlapSource)AirportModule.Get(first, "dataSource");
                    var secondSource = (FlapSource)AirportModule.Get(second, "dataSource");
                    Check(firstSource.Code == "XMN" && secondSource.Code == "ITM", "Independent sources remain separate");
                    session.Tick();
                    session.Advance();
                    session.Tick();
                    Check(rotation.Selection.Id == ChnScreenSaver.Order[1] && surfaces["rotation"].Frame != null, "Original screen still advances");
                    Check(surfaces["landscape"].CustomDisplay == first && surfaces["portrait"].CustomDisplay == second &&
                        surfaces["landscape"].Frame == null && surfaces["portrait"].Frame == null, "Original transition does not redraw custom screens");
                    var fra = ((DepartureWindow)AirportModule.Get(first, "integratedFids")).IntegratedBoard;
                    for (int retry = 0; retry < 120 && !((char[])AirportModule.Get(fra, "current")).SequenceEqual((char[])AirportModule.Get(fra, "target")); retry++)
                        await Task.Delay(100);
                    Check(((char[])AirportModule.Get(fra, "current")).SequenceEqual((char[])AirportModule.Get(fra, "target")),
                        "Saver FRA flap animation settles");
                    using (var preview = new Bitmap(first.Width, first.Height))
                    {
                        first.DrawToBitmap(preview, new Rectangle(Point.Empty, preview.Size));
                        preview.Save(Path.Combine(output, "saver-custom-fra-xmn.png"));
                    }
                    var fraBoard = (FraBoard)fra;
                    fraBoard.LoadDemo();
                    Check(fraBoard.CanTurn, "FRA saver sample has multiple pages");
                    int page = (int)AirportModule.Get(fraBoard, "page");
                    AirportModule.Set(fraBoard, "nextPage", DateTimeOffset.MinValue);
                    for (int retry = 0; retry < 30 && (int)AirportModule.Get(fraBoard, "page") == page; retry++)
                        await Task.Delay(100);
                    Check((int)AirportModule.Get(fraBoard, "page") != page &&
                        ((List<int>)AirportModule.Get(fraBoard, "movingCells")).Count > 0,
                        "Independent FRA saver advances automatically with mechanical flips");
                    double dwell = ((DateTimeOffset)AirportModule.Get(fraBoard, "nextPage") - DateTimeOffset.UtcNow).TotalSeconds;
                    Check(dwell > 27 && dwell <= 30, "Independent FRA saver uses the 30-second pagination interval");
                    connected = new[] { landscape, portrait };
                    session.FitScreens();
                    Check(AirportModule.Get(session, "source") == null && surfaces.Count == 2 && !first.IsDisposed, "All-custom setup stops the unused rotation");
                    connected = new[] { original, portrait };
                    session.FitScreens();
                    Check(first.IsDisposed && !second.IsDisposed && AirportModule.Get(session, "source") != null, "Reconnected rotation leaves other display intact");
                }
                finally { session.ExitThread(); }
            }
        }

        private static async Task WaitForRows(params MainWindow[] windows)
        {
            for (int retry = 0; retry < 120; retry++)
            {
                if (windows.All(window =>
                {
                    var control = AirportModule.Get(window, "integratedFids") as DepartureWindow;
                    if (control == null) return false;
                    var rows = AirportModule.Get(control.IntegratedBoard, "flights") as System.Collections.ICollection;
                    return rows != null && rows.Count > 0;
                })) return;
                await Task.Delay(40);
            }
            Check(false, "Custom displays render the sample rows");
        }
    }
}
