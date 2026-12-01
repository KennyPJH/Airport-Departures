using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

#if PEK_T2
namespace PekT2Departures
#else
namespace PekDepartures
#endif
{
    internal sealed class DestinationName
    {
        public string Chinese;
        public string English;
        public string Native;
        public string Locale;
    }

    internal static class DestinationNames
    {
        private static readonly Dictionary<string, DestinationName> Names = Load();
        private static readonly Dictionary<string, Dictionary<string, string>> Statuses = LoadStatuses();
        private static readonly Dictionary<string, DestinationName> DisplayOverrides = LoadDisplayOverrides();

        private static Dictionary<string, DestinationName> LoadDisplayOverrides()
        {
            var overrides = new Dictionary<string, DestinationName>(StringComparer.OrdinalIgnoreCase);
            foreach (var code in new[] { "SIN", "KHI" })
            {
                DestinationName name;
                if (Names.TryGetValue(code, out name) && !string.IsNullOrEmpty(name.English))
                    overrides[name.English] = name;
            }
            return overrides;
        }

        private static Dictionary<string, DestinationName> Load()
        {
            var result = new Dictionary<string, DestinationName>(StringComparer.OrdinalIgnoreCase);
            using (var stream = AirportBoards.RuntimeAssets.Open(typeof(DestinationNames).Assembly, "Pek.Destinations"))
            using (var reader = new StreamReader(stream, Encoding.UTF8))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    var cells = line.Split('\t');
                    if (cells.Length == 5)
                        result[cells[0]] = new DestinationName {Chinese = cells[1], English = cells[2], Native = cells[3], Locale = cells[4]};
                }
            }
            return result;
        }

        private static Dictionary<string, Dictionary<string, string>> LoadStatuses()
        {
            var result = new Dictionary<string, Dictionary<string, string>>();
            using (var stream = AirportBoards.RuntimeAssets.Open(typeof(DestinationNames).Assembly, "Pek.Statuses"))
            using (var reader = new StreamReader(stream, Encoding.UTF8))
            {
                string[] keys = reader.ReadLine().Split('\t');
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    var cells = line.Split('\t');
                    if (cells.Length != keys.Length)
                        throw new InvalidDataException("Invalid status translation row: " + line);
                    var status = new Dictionary<string, string>();
                    for (int i = 1; i < keys.Length; i++)
                        status[keys[i]] = cells[i];
                    result[cells[0]] = status;
                }
            }
            return result;
        }

        public static DestinationName For(string code, string chineseCity, string englishCity)
        {
            DestinationName name;
            if (Names.TryGetValue(code ?? "", out name))
                return name;
            string city = Regex.Replace(chineseCity ?? "", @"\s*[（(].*?[)）]", "").Trim();
            return new DestinationName
            {
                Chinese = city.Length > 0 ? city : code, English = englishCity,
                Native = englishCity, Locale = "en"
            };
        }

        public static string Status(string locale, string key)
        {
            if (string.IsNullOrEmpty(key) || key == "planned")
                return "";
            Dictionary<string, string> translations;
            if (!Statuses.TryGetValue(locale ?? "en", out translations))
                translations = Statuses["en"];
            string text;
            return translations.TryGetValue(key, out text) ? text : "";
        }

        internal static string NativeDisplay(Departure flight, out string locale)
        {
            locale = flight.Locale;
            // The integrated renderer can receive labels from another airport's feed.
            var english = (flight.EnglishDestination ?? "").Split(new[] { " / " }, StringSplitOptions.None);
            var native = (flight.NativeDestination ?? "").Split(new[] { " / " }, StringSplitOptions.None);
            if (english.Length != native.Length) return flight.NativeDestination;
            for (int index = 0; index < english.Length; index++)
            {
                string name = Regex.Replace(english[index], @"\s*\([^()]+\)\s*$", "").Trim();
                DestinationName display;
                if (!DisplayOverrides.TryGetValue(name, out display)) continue;
                native[index] = display.Native;
                if (index == 0) locale = display.Locale;
            }
            return string.Join(" / ", native);
        }
    }
}
