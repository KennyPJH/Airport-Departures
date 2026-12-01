using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace PkxDepartures
{
    internal sealed class NativeDestinationName
    {
        public string Chinese;
        public string English;
        public string Native;
        public string Locale;
    }

    internal static partial class DestinationLanguages
    {
        private static readonly Dictionary<string, NativeDestinationName> Names = Load();
        private static readonly Dictionary<string, Dictionary<string, string>> Statuses = LoadStatuses();

        private static Dictionary<string, NativeDestinationName> Load()
        {
            var result = new Dictionary<string, NativeDestinationName>(StringComparer.OrdinalIgnoreCase);
            using (var stream = AirportBoards.RuntimeAssets.Open(typeof(DestinationLanguages).Assembly, "Native.Destinations"))
            using (var reader = new StreamReader(stream, Encoding.UTF8))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    var cells = line.Split('\t');
                    if (cells.Length == 5)
                        result[cells[0]] = new NativeDestinationName {Chinese = cells[1], English = cells[2], Native = cells[3], Locale = cells[4]};
                }
            }
            return result;
        }

        private static Dictionary<string, Dictionary<string, string>> LoadStatuses()
        {
            var result = new Dictionary<string, Dictionary<string, string>>();
            using (var stream = AirportBoards.RuntimeAssets.Open(typeof(DestinationLanguages).Assembly, "Native.Statuses"))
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

        public static bool IsKnown(string code)
        {
            return Names.ContainsKey(code ?? "");
        }

        public static NativeDestinationName For(string code, string chineseCity, string englishCity)
        {
            NativeDestinationName name;
            if (Names.TryGetValue(code ?? "", out name))
                return name;
            string city = Regex.Replace(chineseCity ?? "", @"\s*[（(].*?[)）]", "").Trim();
            return new NativeDestinationName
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
    }
}

