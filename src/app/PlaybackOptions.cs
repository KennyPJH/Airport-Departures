using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ChnDepartures
{
    internal sealed partial class MainWindow
    {
        private const string PlaybackSettingsKey = @"Software\Airport-Departures\Playback";
        private static readonly int[] PlaybackChoices = { 0, 3, 5, 8, 10, 12, 15, 20, 30, 45, 60, 90, 120 };
        private readonly Dictionary<string, PlaybackIntervals> playbackByStyle = new Dictionary<string, PlaybackIntervals>();

        private struct PlaybackIntervals
        {
            internal readonly int Page, Language;
            internal PlaybackIntervals(int page, int language)
            {
                Page = page;
                Language = language;
            }

            internal bool IsDefault { get { return Page == 0 && Language == 0; } }

            internal static PlaybackIntervals Parse(string value)
            {
                var fields = (value ?? "").Split(',');
                int page, language;
                if (fields.Length != 2 ||
                    !int.TryParse(fields[0], NumberStyles.None, CultureInfo.InvariantCulture, out page) ||
                    !int.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out language) ||
                    Array.IndexOf(PlaybackChoices, page) < 0 || Array.IndexOf(PlaybackChoices, language) < 0)
                    return default(PlaybackIntervals);
                return new PlaybackIntervals(page, language);
            }

            internal string Serialize()
            {
                return Page.ToString(CultureInfo.InvariantCulture) + "," + Language.ToString(CultureInfo.InvariantCulture);
            }
        }

        private PlaybackIntervals ActivePlayback()
        {
            PlaybackIntervals settings;
            if (playbackByStyle.TryGetValue(styleId, out settings)) return settings;
            if (!testing)
            {
                try
                {
                    using (var key = Registry.CurrentUser.OpenSubKey(PlaybackSettingsKey))
                        if (key != null) settings = PlaybackIntervals.Parse(key.GetValue(styleId) as string);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                catch (SecurityException) { }
            }
            playbackByStyle.Add(styleId, settings);
            return settings;
        }

        private void ApplyPlayback(PlaybackIntervals settings)
        {
            if (integratedFids != null)
                integratedFids.ConfigureIntegratedPlayback(settings.Page, settings.Language);
            else if (Module != null)
                AirportModule.Call(Module.Window, "ConfigurePlayback", settings.Page, settings.Language);
        }

        private ToolStripMenuItem BuildPlaybackMenu()
        {
            var settings = ActivePlayback();
            var menu = new ToolStripMenuItem("自动播放");
            menu.DropDownItems.Add(BuildIntervalMenu("翻页间隔", false, settings.Page));
            var language = BuildIntervalMenu("语言切换间隔", true, settings.Language);
            language.Enabled = styleId != "FIDS-2" && styleId != "FIDS-3";
            menu.DropDownItems.Add(language);
            return menu;
        }

        private ToolStripMenuItem BuildIntervalMenu(string title, bool language, int selected)
        {
            var menu = new ToolStripMenuItem(title);
            foreach (int seconds in PlaybackChoices)
            {
                var item = new ToolStripMenuItem(seconds == 0 ? "版式默认" : seconds + " 秒") { Checked = seconds == selected };
                item.Click += (sender, args) =>
                {
                    if (closing || switching || item.Checked) return;
                    var current = ActivePlayback();
                    var settings = language ? new PlaybackIntervals(current.Page, seconds) :
                        new PlaybackIntervals(seconds, current.Language);
                    playbackByStyle[styleId] = settings;
                    ApplyPlayback(settings);
                    foreach (ToolStripMenuItem option in menu.DropDownItems) option.Checked = option == item;
                    if (testing) return;
                    try
                    {
                        using (var key = Registry.CurrentUser.CreateSubKey(PlaybackSettingsKey))
                            key.SetValue(styleId, settings.Serialize());
                    }
                    catch (Exception error)
                    {
                        if (!(error is IOException || error is UnauthorizedAccessException || error is SecurityException)) throw;
                        MessageBox.Show(this, "自动播放设置已生效，但无法保存。", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                };
                menu.DropDownItems.Add(item);
            }
            return menu;
        }
    }
}
