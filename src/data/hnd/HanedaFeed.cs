using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace PkxDepartures
{
    internal sealed class HanedaFeed : IDisposable
    {
        private const string Host = "https://tokyo-haneda.com";
        private static readonly TimeSpan TokyoOffset = TimeSpan.FromHours(9);
        private static readonly Regex Space = new Regex(@"\s+");
        private readonly HttpClient client = new HttpClient(new HttpClientHandler
        {
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
        }) { Timeout = TimeSpan.FromSeconds(15) };
        private readonly Dictionary<bool, Dictionary<string, CityNames>> cityNames =
            new Dictionary<bool, Dictionary<string, CityNames>>();

        internal async Task<List<FlapDeparture>> ReadAsync(bool? international, int hours, CancellationToken token)
        {
            var now = DateTimeOffset.UtcNow.ToOffset(TokyoOffset);
            var kinds = international.HasValue ? new[] { international.Value } : new[] { false, true };
            var flights = await ReadDayAsync(kinds, now.Date, token).ConfigureAwait(false);
            if (!ItamiSources.HasToday(flights, now) || now.AddHours(hours).Date > now.Date)
                flights.AddRange(await ReadDayAsync(kinds, now.Date.AddDays(1), token).ConfigureAwait(false));
            return flights;
        }

        private async Task<List<FlapDeparture>> ReadDayAsync(bool[] kinds, DateTime date, CancellationToken token)
        {
            var results = await Task.WhenAll(kinds.Select(kind => ReadTypeAsync(kind, date, token))).ConfigureAwait(false);
            return results.SelectMany(rows => rows).OrderBy(row => row.Time).ToList();
        }

        private async Task<List<FlapDeparture>> ReadTypeAsync(bool international, DateTime date, CancellationToken token)
        {
            string day = date.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
            var body = new JavaScriptSerializer().Serialize(new
            {
                flightType = international ? 2 : 1, arrivalType = 1, searchDt = day,
                airportCodes = new string[0], airlineCodes = new string[0], flightNumber = "", status = new[] { 0 }
            });
            var names = ReadCitiesAsync(international, token);
            var data = ReadFlightsAsync(body, token);
            await Task.WhenAll(data, names).ConfigureAwait(false);
            var response = await data.ConfigureAwait(false);
            var places = await names.ConfigureAwait(false);
            string kind = international ? "international" : "domestic";
            if (response == null || response.count != (response.flightlists == null ? -1 : response.flightlists.Length))
                throw new InvalidDataException("羽田机场出港列表格式异常");
            var dayRows = response.flightlists.Where(row => row != null && row.direction == "departure" &&
                row.flightType == kind && row.date != null && row.date.key == day).ToList();
            if (dayRows.Count == 0 && response.count > 0)
                throw new InvalidDataException("羽田机场没有返回所选日期和类别的出港航班");
            return dayRows.Select(row => MapFlight(row, date, places)).Where(row => row != null).ToList();
        }

        private async Task<FlightReply> ReadFlightsAsync(string body, CancellationToken token)
        {
            using (var content = new StringContent(body, Encoding.UTF8, "application/json"))
            using (var response = await client.PostAsync(Host + "/en/app/api/v2/flight/search", content, token).ConfigureAwait(false))
                return await ReadJsonAsync<FlightReply>(response).ConfigureAwait(false);
        }

        private async Task<Dictionary<string, CityNames>> ReadCitiesAsync(bool international, CancellationToken token)
        {
            Dictionary<string, CityNames> names;
            lock (cityNames)
                if (cityNames.TryGetValue(international, out names)) return names;
            string path = "/site_resource/flight/data/" + (international ? "int" : "dms") + "/city_list_search.json";
            try
            {
                Dictionary<string, CityList> lists;
                using (var response = await client.GetAsync(Host + path, token).ConfigureAwait(false))
                    lists = await ReadJsonAsync<Dictionary<string, CityList>>(response).ConfigureAwait(false);
                if (lists == null || !lists.ContainsKey("en")) return null;
                var japanese = CityIndex(lists, "ja");
                var chinese = CityIndex(lists, "zh-Hans");
                var korean = CityIndex(lists, "ko");
                names = new Dictionary<string, CityNames>(StringComparer.OrdinalIgnoreCase);
                foreach (var city in CityIndex(lists, "en"))
                    names[Space.Replace(city.Value, "")] = new CityNames
                    {
                        Japanese = Lookup(japanese, city.Key), Chinese = Lookup(chinese, city.Key),
                        Korean = Lookup(korean, city.Key)
                    };
                lock (cityNames) cityNames[international] = names;
                return names;
            }
            catch (HttpRequestException) { return null; }
            catch (InvalidDataException) { return null; }
            catch (OperationCanceledException)
            {
                token.ThrowIfCancellationRequested();
                return null;
            }
        }

        private static async Task<T> ReadJsonAsync<T>(HttpResponseMessage response)
        {
            response.EnsureSuccessStatusCode();
            string body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            var serializer = new JavaScriptSerializer { MaxJsonLength = 12000000 };
            try { return serializer.Deserialize<T>(body); }
            catch (ArgumentException ex) { throw new InvalidDataException("羽田机场数据格式异常", ex); }
            catch (InvalidOperationException ex) { throw new InvalidDataException("羽田机场数据格式异常", ex); }
        }

        private static FlapDeparture MapFlight(FlightRow row, DateTime date, Dictionary<string, CityNames> places)
        {
            string category = row.status == null ? "" : row.status.category;
            if (category == "departed") return null;
            var carrier = row.airlines == null ? null : row.airlines.FirstOrDefault();
            if (carrier == null || string.IsNullOrWhiteSpace(carrier.flightNumber) ||
                string.IsNullOrWhiteSpace(row.area_name))
                throw new InvalidDataException("羽田机场出港航班缺少航班号或目的地");
            TimeSpan clock;
            if (!TimeSpan.TryParseExact(row.on_time, @"hh\:mm", CultureInfo.InvariantCulture, out clock))
                throw new InvalidDataException("羽田机场出港航班的计划时刻异常");
            var scheduled = new DateTimeOffset(date.Add(clock), TokyoOffset);
            DateTime revised;
            DateTimeOffset? estimate = null;
            if (DateTime.TryParseExact(row.date.change_date + " " + row.change_time, "yyyy/MM/dd HH:mm",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out revised) && revised != scheduled.DateTime)
                estimate = new DateTimeOffset(revised, TokyoOffset);
            string japanese = Place(row, places, name => name.Japanese, true);
            string english = string.IsNullOrWhiteSpace(row.via_area_name) ? row.area_name : row.via_area_name + " / " + row.area_name;
            string status = row.status == null ? "" : (row.status.text ?? "").Trim();
            string localStatus;
            switch (status.ToUpperInvariant())
            {
                case "CHECK-IN": localStatus = "搭乗手続き中"; break;
                case "BOARDING": localStatus = "搭乗ご案内中"; break;
                case "FINAL CALL":
                case "FINAL BOARDING CALL":
                case "LAST CALL": localStatus = "最終案内"; break;
                case "GATE CLOSED": localStatus = "搭乗口閉鎖"; break;
                case "DELAYED": localStatus = "遅延"; break;
                case "手続き中止中": localStatus = status; status = "Check-in Suspended"; break;
                case "天候調査中": localStatus = status; status = "Weather Check"; break;
                default: localStatus = status; break;
            }
            if (category == "canceled") { localStatus = "欠航"; status = "Cancelled"; }
            var gate = (row.options ?? new FlightOption[0]).Where(option => option != null &&
                (option.type == "gate" || option.type == "gateDep"))
                .SelectMany(option => option.items ?? new OptionItem[0]).Where(item => item != null).Select(item => item.name)
                .Where(name => !string.IsNullOrWhiteSpace(name) && name != "-").Distinct();
            var flight = ItamiSources.Make(carrier.flightNumber, null, scheduled, japanese, english, estimate,
                localStatus, status, string.Join("/", gate), confirmedRevision: estimate.HasValue);
            flight.International = row.flightType == "international" ? true :
                row.flightType == "domestic" ? (bool?)false : null;
            string terminal = row.terminal == null ? null : row.terminal.terminal;
            flight.Terminal = string.IsNullOrWhiteSpace(terminal) || terminal.Trim() == "-" ? null : terminal.Trim();
            flight.SharedNumbers = row.airlines.Skip(1).Where(item => item != null && !string.IsNullOrWhiteSpace(item.flightNumber))
                .Select(item => Space.Replace(item.flightNumber, "").ToUpperInvariant())
                .Where(number => number != flight.Number).Distinct().ToArray();
            flight.DestinationZh = Place(row, places, name => name.Chinese, false);
            flight.DestinationKo = Place(row, places, name => name.Korean, false);
            return flight;
        }

        private sealed class CityNames { internal string Japanese, Chinese, Korean; }

        private static Dictionary<string, string> CityIndex(Dictionary<string, CityList> lists, string language)
        {
            CityList list;
            var result = new Dictionary<string, string>();
            if (lists.TryGetValue(language, out list) && list != null && list.items != null)
                foreach (var city in list.items.Where(g => g != null && g.children != null).SelectMany(g => g.children))
                    if (city != null && !string.IsNullOrWhiteSpace(city.airportCode) && !string.IsNullOrWhiteSpace(city.text))
                        result[city.airportCode] = city.text;
            if (language == "zh-Hans" && Lookup(result, "LAX") == "洛杉机")
                result["LAX"] = "洛杉矶";
            return result;
        }

        private static string Lookup(Dictionary<string, string> index, string code)
        {
            string text;
            return index.TryGetValue(code, out text) ? text : "";
        }

        private static string Place(FlightRow row, Dictionary<string, CityNames> places, Func<CityNames, string> select, bool fallback)
        {
            var segments = new List<string>();
            foreach (string part in new[] { row.via_area_name, row.area_name }.Where(x => !string.IsNullOrWhiteSpace(x)))
            {
                CityNames names;
                string label = places != null && places.TryGetValue(Space.Replace(part, ""), out names) ? select(names) : null;
                if (string.IsNullOrEmpty(label) && !fallback) return "";
                segments.Add(string.IsNullOrEmpty(label) ? part : label);
            }
            return string.Join(" / ", segments);
        }

        public void Dispose() { client.Dispose(); }

        private sealed class FlightReply
        {
            public int count { get; set; }
            public FlightRow[] flightlists { get; set; }
        }

        private sealed class FlightRow
        {
            public string flightType { get; set; }
            public string direction { get; set; }
            public string area_name { get; set; }
            public string via_area_name { get; set; }
            public string on_time { get; set; }
            public string change_time { get; set; }
            public FlightDate date { get; set; }
            public FlightTerminal terminal { get; set; }
            public FlightStatus status { get; set; }
            public Carrier[] airlines { get; set; }
            public FlightOption[] options { get; set; }
        }

        private sealed class FlightDate
        {
            public string key { get; set; }
            public string change_date { get; set; }
        }

        private sealed class FlightStatus
        {
            public string text { get; set; }
            public string category { get; set; }
        }

        private sealed class FlightTerminal { public string terminal { get; set; } }
        private sealed class Carrier { public string flightNumber { get; set; } }
        private sealed class FlightOption
        {
            public string type { get; set; }
            public OptionItem[] items { get; set; }
        }
        private sealed class OptionItem { public string name { get; set; } }
        private sealed class CityList { public CityGroup[] items { get; set; } }
        private sealed class CityGroup { public City[] children { get; set; } }
        private sealed class City
        {
            public string text { get; set; }
            public string airportCode { get; set; }
        }
    }
}
