using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using PkxDepartures;

namespace ChnDepartures
{
    internal sealed class SaverProfile
    {
        internal readonly string Style, Airport, Terminal;
        internal readonly int Hours;
        internal readonly DisplayLayout Layout;
        internal readonly bool? International;

        internal SaverProfile(string style, string airport, string terminal, int hours, DisplayLayout layout, bool? international = null)
        {
            Style = style;
            Airport = airport;
            Terminal = terminal;
            Hours = hours;
            Layout = layout;
            International = international;
        }
    }

    internal sealed class SaverProfiles
    {
        internal static readonly string SettingsPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CHN-Departures", "screen-saver.tsv");

        private readonly Dictionary<string, SaverProfile> profiles =
            new Dictionary<string, SaverProfile>(StringComparer.OrdinalIgnoreCase);

        internal SaverProfile Get(string device)
        {
            SaverProfile profile;
            return profiles.TryGetValue(device, out profile) ? profile : null;
        }

        internal void Set(string device, SaverProfile profile)
        {
            if (profile == null) profiles.Remove(device);
            else profiles[device] = profile;
        }

        internal static SaverProfiles Load(string path, IntegratedFeeds feeds)
        {
            var settings = new SaverProfiles();
            if (!File.Exists(path)) return settings;
            foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
            {
                var fields = line.Split('\t');
                int hours, layout;
                if ((fields.Length != 6 && fields.Length != 7) || string.IsNullOrWhiteSpace(fields[0]) ||
                    !MainWindow.Styles.Any(style => style.Key == MainWindow.ActiveStyleId(fields[1])) ||
                    !int.TryParse(fields[4], NumberStyles.None, CultureInfo.InvariantCulture, out hours) ||
                    !DisplaySettings.HourOptions.Contains(hours) ||
                    !int.TryParse(fields[5], NumberStyles.None, CultureInfo.InvariantCulture, out layout) ||
                    !MainWindow.LayoutChoices.Contains((DisplayLayout)layout)) continue;
                string airportId = fields[2];
                if (airportId == "XMN-demo" || airportId == "FRA-demo" || airportId == "ITM-demo")
                    airportId = airportId.Substring(0, 3);
                var airport = feeds.Airports.FirstOrDefault(item => item.Id == airportId);
                if (airport == null || !airport.Terminals.Any(item => item.Key == fields[3])) continue;
                bool parsed;
                bool? international = airport.HasCategories && fields.Length == 7 && bool.TryParse(fields[6], out parsed) ?
                    (bool?)parsed : null;
                settings.Set(fields[0], new SaverProfile(MainWindow.ActiveStyleId(fields[1]), airportId, fields[3], hours, (DisplayLayout)layout, international));
            }
            return settings;
        }

        internal static SaverProfiles LoadUser()
        {
            try
            {
                using (var feeds = new IntegratedFeeds())
                    return Load(SettingsPath, feeds);
            }
            catch (IOException) { return new SaverProfiles(); }
            catch (UnauthorizedAccessException) { return new SaverProfiles(); }
        }

        internal void Save(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string stage = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllLines(stage, profiles.OrderBy(item => item.Key, StringComparer.OrdinalIgnoreCase).Select(item =>
                    string.Join("\t", item.Key, item.Value.Style, item.Value.Airport, item.Value.Terminal,
                        item.Value.Hours.ToString(CultureInfo.InvariantCulture),
                        ((int)item.Value.Layout).ToString(CultureInfo.InvariantCulture)) +
                        (item.Value.International.HasValue ? "\t" + item.Value.International.Value : "")), new UTF8Encoding(false));
                if (File.Exists(path)) File.Replace(stage, path, null);
                else File.Move(stage, path);
            }
            finally { if (File.Exists(stage)) File.Delete(stage); }
        }
    }
}
