using System;
using System.Collections;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

namespace PkxDepartures
{
    internal static class XmnStatusChecks
    {
        private const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        private static object Get(object value, string name) { return value.GetType().GetField(name, Flags).GetValue(value); }
        private static void Set(object value, string name, object field) { value.GetType().GetField(name, Flags).SetValue(value, field); }
        private static void Call(object value, string name) { value.GetType().GetMethod(name, Flags).Invoke(value, null); }
        private static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
        private static Bitmap Render(XmnBoard board)
        {
            var image = new Bitmap(board.Width, board.Height);
            using (var graphics = Graphics.FromImage(image))
                board.GetType().GetMethod("OnPaint", Flags).Invoke(board, new object[] { new PaintEventArgs(graphics, board.ClientRectangle) });
            return image;
        }

        internal static void Run(string output)
        {
            using (var board = new XmnBoard())
            {
                board.ToggleDemo();
                var data = new XmnSnapshot { Published = new DateTime(2026, 11, 23, 21, 10, 0) };
                string[] states = { "值机截止", "Check-in Closed at this gate", "催促登机 Check-in Closed", "正在登机" };
                for (int index = 0; index < 40; index++)
                    data.Flights.Add(new XmnFlight { Number = "MF" + (8000 + index), Terminal = "T3", International = false,
                        Destination = "北京首都", DestinationCode = "PEK", Gate = "05", Status = states[index % states.Length],
                        PlannedAt = data.Published.AddMinutes(index + 60), Planned = TimeSpan.FromHours(22).Add(TimeSpan.FromMinutes(index)) });
                Set(board, "snapshot", data);
                board.SelectFilter(XmnFilter.T3Domestic);
                Set(board, "english", true);
                foreach (int panels in new[] { 0, 1, 3, 4 })
                {
                    board.SelectLayout(panels != 0);
                    if (panels != 0) board.SelectPanels(panels);
                    board.Size = panels == 0 ? new Size(1600, 900) : new Size(540 * panels + 8 * (panels - 1), 960);
                    using (var warmup = Render(board)) { }
                    object[] entries = ((IEnumerable)Get(board, "statusMarquees")).Cast<object>().ToArray();
                    Check(entries.Length > 0, "Overflowing English statuses must scroll");
                    if (panels != 0) Check(entries.Any(entry => (string)Get(entry, "Value") == "Check-in Closed"), "Check-in Closed must scroll in portrait");
                    foreach (var entry in entries)
                    {
                        var text = (Bitmap)Get(entry, "Text");
                        var bounds = (Rectangle)Get(entry, "Bounds");
                        Check(text.Width > bounds.Width && text.GetPixel(0, 0).A == 0, "Full text must have transparent backing");
                        for (int y = 0; y < text.Height; y += 3)
                            for (int x = 0; x < text.Width; x += 3)
                            {
                                Color pixel = text.GetPixel(x, y);
                                Check(pixel.A < 128 || (pixel.R > 225 && pixel.G > 225 && pixel.B > 225), "Text raster contains a dark background fringe");
                            }
                        Set(entry, "Started", Stopwatch.GetTimestamp());
                    }
                    object background = Get(board, "backgroundLayer"), foreground = Get(board, "foregroundLayer");
                    Point origin = ((Rectangle)board.GetType().GetProperty("TablePixels", Flags).GetValue(board, null)).Location;
                    Rectangle[] boundsAll = entries.Select(entry => { Rectangle box = (Rectangle)Get(entry, "Bounds"); box.Offset(origin); return box; }).ToArray();
                    using (var initial = Render(board))
                    {
                        foreach (var entry in entries) Set(entry, "Started", Stopwatch.GetTimestamp() - Stopwatch.Frequency * 2);
                        using (var moving = Render(board))
                        {
                            int changes = 0;
                            for (int y = 0; y < initial.Height; y += 2)
                                for (int x = 0; x < initial.Width; x += 2)
                                    if (initial.GetPixel(x, y) != moving.GetPixel(x, y))
                                    {
                                        changes++;
                                        Check(boundsAll.Any(bounds => bounds.Contains(x, y)), "Scrolling changed pixels outside the text column");
                                    }
                            Check(changes > 50, "Status text did not move");
                            // Top/bottom inside each status card remain unchanged while the text traverses it.
                            foreach (Rectangle bounds in boundsAll)
                                for (int x = bounds.Left + 10; x < bounds.Right - 10; x++)
                                {
                                    Check(initial.GetPixel(x, bounds.Top + 3) == moving.GetPixel(x, bounds.Top + 3), "Status tile top moved");
                                    Check(initial.GetPixel(x, bounds.Bottom - 4) == moving.GetPixel(x, bounds.Bottom - 4), "Status tile bottom moved");
                                }
                            moving.Save(Path.Combine(output, "status-scroll-" + panels + ".png"));
                        }
                    }
                    Check(ReferenceEquals(background, Get(board, "backgroundLayer")) && ReferenceEquals(foreground, Get(board, "foregroundLayer")), "Marquee rebuilt a full layer every frame");
                    Check(((Timer)Get(board, "animation")).Enabled, "Horizontal scroll timer must keep running");
                    board.ToggleLanguage();
                    Set(board, "transitionStarted", Stopwatch.GetTimestamp() - Stopwatch.Frequency);
                    using (var finalChinese = Render(board)) { }
                    Call(board, "StopTransition");
                    Check(!((Timer)Get(board, "animation")).Enabled, "Chinese page retained an unnecessary scroll timer");
                    board.ToggleLanguage();
                    Set(board, "transitionStarted", Stopwatch.GetTimestamp() - Stopwatch.Frequency);
                    using (var finalEnglish = Render(board)) { }
                    Call(board, "StopTransition");
                    Check(((Timer)Get(board, "animation")).Enabled, "Status scroll stopped after an upward page transition");
                }
                board.Activate(false);
                Check(!((Timer)Get(board, "animation")).Enabled, "Inactive board retained a scroll timer");
            }
            File.AppendAllText(Path.Combine(output, "result.txt"), "PASS: English status overflow scrolls; full transparent glyphs; stationary card/background; no dark fringe; landscape/portrait 1/3/4 panels; cache reuse and timer lifecycle.\r\n");
        }
    }
}
