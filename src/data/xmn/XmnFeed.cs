using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace PkxDepartures
{
    internal sealed class XmnFlight
    {
        public string Number, Via, Destination, ViaCode, DestinationCode, Gate, Status, Terminal;
        public string[] SharedNumbers = new string[0];
        public bool? International;
        public string DisplayEnglish, StatusEnglish;
        public TimeSpan? Planned, ActualDeparture;
        public DateTime? PlannedAt, ActualDepartureAt;

        public TimeSpan? Boarding
        {
            get
            {
                if (DisplayEnglish != null || !Planned.HasValue || !International.HasValue) return null;
                return TimeSpan.FromMinutes((Planned.Value.TotalMinutes + 1440 - (International.Value ? 45 : 40)) % 1440);
            }
        }

        internal static string FormatTime(TimeSpan? value)
        {
            return value.HasValue ? value.Value.ToString(@"hh\:mm", CultureInfo.InvariantCulture) : "";
        }
    }

    internal sealed class XmnSnapshot
    {
        public readonly List<XmnFlight> Flights = new List<XmnFlight>();
        public DateTime Published;
        public int Page = 1, Pages = 1;
        public int? Total;
    }

    internal sealed class XmnFeed : IDisposable
    {
        private const string DepartureUrl = "https://www.xiamenairport.com.cn/hbxx/hbxx.aspx";
        private static readonly Regex Section = new Regex(@"<div\s+class=""lkzn_conent_righta3""\s*>(?<rows>.*?)</div>", RegexOptions.Singleline);
        private static readonly Regex Row = new Regex(@"<li\b[^>]*>(.*?)</li>", RegexOptions.Singleline);
        private static readonly Regex Cell = new Regex(@"<a\b[^>]*>(.*?)</a>", RegexOptions.Singleline);
        private static readonly Regex Tag = new Regex(@"<[^>]*>");
        private static readonly Regex FlightNumber = new Regex(@"^[A-Z0-9]{2}\d{2,5}[A-Z]?$");
        private static readonly Regex Option = new Regex(@"<option\s+value=""([A-Z]{3})""[^>]*>\s*(?:[A-Z]-\s*)?(.*?)</option>", RegexOptions.Singleline);
        private static readonly Dictionary<string, string> InternationalAliases = new Dictionary<string, string>
        {
            { "悉尼", "SYD" }, { "伦敦希思罗", "LHR" }, { "伦敦", "LHR" }, { "巴黎戴高乐", "CDG" },
            { "巴黎", "CDG" }, { "墨尔本", "MEL" }, { "温哥华", "YVR" }, { "多哈", "DOH" },
            { "纽约肯尼迪", "JFK" }, { "纽约", "JFK" }, { "旧金山", "SFO" }, { "阿姆斯特丹", "AMS" },
            { "台北", "TPE" }, { "台北松山", "TSA" }, { "台北桃园", "TPE" }, { "高雄", "KHH" },
            { "澳门", "MFM" }, { "香港", "HKG" }, { "首尔仁川", "ICN" }, { "马尼拉", "MNL" },
            { "新加坡", "SIN" }, { "雅加达", "CGK" }, { "胡志明市", "SGN" }, { "东京成田", "NRT" },
            { "吉隆坡", "KUL" }, { "曼谷", "BKK" }, { "马累", "MLE" }, { "普吉", "HKT" },
            { "金边", "PNH" }, { "金边德崇", "KTI" }, { "万象", "VTE" }, { "河内", "HAN" }, { "帝力", "DIL" }
        };
        private readonly HttpClient client = new HttpClient(new HttpClientHandler
        {
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
        }) { Timeout = TimeSpan.FromSeconds(18) };

        public async Task<XmnSnapshot> ReadAsync(DateTime now, CancellationToken token)
        {
            var snapshot = await ReadPageAsync(1, now, token).ConfigureAwait(false);
            for (int start = 2; start <= snapshot.Pages; start += 3)
            {
                var batch = Enumerable.Range(start, Math.Min(3, snapshot.Pages - start + 1))
                    .Select(page => ReadPageAsync(page, now, token));
                foreach (var item in await Task.WhenAll(batch).ConfigureAwait(false))
                {
                    if (item.Pages != snapshot.Pages || item.Total != snapshot.Total)
                        throw new InvalidDataException("Inconsistent XMN departure pages.");
                    if (item.Published < snapshot.Published) snapshot.Published = item.Published;
                    snapshot.Flights.AddRange(item.Flights);
                }
            }
            CompleteSnapshot(snapshot);
            return snapshot;
        }

        internal static void CompleteSnapshot(XmnSnapshot snapshot)
        {
            if (snapshot.Total.HasValue && snapshot.Flights.Count != snapshot.Total.Value)
                throw new InvalidDataException("Incomplete XMN departure list.");

            AssignDepartureDates(snapshot);
            var flights = new Dictionary<Tuple<string, string, string, DateTime>, XmnFlight>();
            snapshot.Flights.RemoveAll(flight =>
            {
                if (!flight.PlannedAt.HasValue) return false;
                var key = Tuple.Create(flight.Number, flight.Via, flight.Destination, flight.PlannedAt.Value);
                XmnFlight existing;
                if (!flights.TryGetValue(key, out existing))
                {
                    flights.Add(key, flight);
                    return false;
                }

                existing.SharedNumbers = existing.SharedNumbers.Union(flight.SharedNumbers).ToArray();
                if (!existing.ActualDepartureAt.HasValue && flight.ActualDepartureAt.HasValue)
                {
                    existing.ActualDeparture = flight.ActualDeparture;
                    existing.ActualDepartureAt = flight.ActualDepartureAt;
                    if (!string.IsNullOrEmpty(flight.Status)) existing.Status = flight.Status;
                    if (!string.IsNullOrEmpty(flight.Gate)) existing.Gate = flight.Gate;
                }
                if (string.IsNullOrEmpty(existing.Status)) existing.Status = flight.Status;
                if (string.IsNullOrEmpty(existing.Gate)) existing.Gate = flight.Gate;
                if (string.IsNullOrEmpty(existing.Terminal)) existing.Terminal = flight.Terminal;
                return true;
            });
        }

        internal static void AssignDepartureDates(XmnSnapshot snapshot)
        {
            // The site gives times only. Its complete list can carry a late flight at the front
            // and place departures after midnight after the evening flights.
            TimeSpan evening = TimeSpan.FromHours(18);
            TimeSpan firstMorning = TimeSpan.FromHours(4);
            int firstDaytime = snapshot.Flights.FindIndex(flight => flight.Planned >= firstMorning && flight.Planned < evening);
            DateTime baseDay = snapshot.Published.Date;
            DateTime departureDay = baseDay;
            TimeSpan? previousPlanned = null;
            for (int i = 0; i < snapshot.Flights.Count; i++)
            {
                var flight = snapshot.Flights[i];
                bool previousEvening = i < firstDaytime && flight.Planned >= evening;
                if (!previousEvening && departureDay == baseDay && previousPlanned >= evening && flight.Planned.HasValue &&
                    previousPlanned.Value - flight.Planned.Value >= TimeSpan.FromHours(8))
                    departureDay = baseDay.AddDays(1);

                DateTime day = previousEvening ? baseDay.AddDays(-1) : departureDay;
                if (flight.Planned.HasValue)
                {
                    flight.PlannedAt = day.Add(flight.Planned.Value);
                    if (!previousEvening) previousPlanned = flight.Planned.Value;
                }
                if (flight.ActualDeparture.HasValue)
                {
                    DateTime actual = day.Add(flight.ActualDeparture.Value);
                    if (flight.PlannedAt.HasValue && actual < flight.PlannedAt.Value.AddHours(-8))
                        actual = actual.AddDays(1);
                    else if (actual > snapshot.Published.AddMinutes(5))
                        actual = actual.AddDays(-1);
                    flight.ActualDepartureAt = actual;
                }
            }
        }

        private async Task<XmnSnapshot> ReadPageAsync(int page, DateTime now, CancellationToken token)
        {
            try { return await RequestPageAsync(page, now, token).ConfigureAwait(false); }
            catch (HttpRequestException) { token.ThrowIfCancellationRequested(); }
            catch (OperationCanceledException) { token.ThrowIfCancellationRequested(); }
            await Task.Delay(400, token).ConfigureAwait(false);
            try { return await RequestPageAsync(page, now, token).ConfigureAwait(false); }
            catch (OperationCanceledException error)
            {
                token.ThrowIfCancellationRequested();
                throw new IOException("XMN departure page " + page + " timed out twice.", error);
            }
        }

        private async Task<XmnSnapshot> RequestPageAsync(int page, DateTime now, CancellationToken token)
        {
            string uri = DepartureUrl + "?page=" + page.ToString(CultureInfo.InvariantCulture);
            using (var response = await client.GetAsync(uri, token).ConfigureAwait(false))
            {
                response.EnsureSuccessStatusCode();
                XmnSnapshot item;
                try { item = Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false)); }
                catch (InvalidDataException error)
                {
                    throw new InvalidDataException("XMN departure page " + page + ": " + error.Message, error);
                }
                if (item.Page != page || item.Pages > 30 || item.Published.Date != now.Date ||
                    item.Published > now.AddMinutes(10))
                    throw new InvalidDataException("Invalid service day or page in XMN departure response.");
                return item;
            }
        }

        internal static XmnSnapshot Parse(string html)
        {
            var section = Section.Match(html);
            var stamp = Regex.Match(html, @"数据刷新时间\s*[:：]\s*(\d{4}/\d{1,2}/\d{1,2}\s+\d{1,2}:\d{2}:\d{2})");
            DateTime published;
            if (!section.Success || !stamp.Success ||
                !DateTime.TryParseExact(stamp.Groups[1].Value, "yyyy/M/d H:mm:ss", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out published))
                throw new InvalidDataException("XMN departure table or publication time is missing.");

            var result = new XmnSnapshot { Published = published };
            var domestic = ReadCities(html, "ddlDomesticCity");
            var international = ReadCities(html, "gw");
            foreach (var alias in InternationalAliases)
                if (!international.ContainsKey(alias.Key)) international.Add(alias.Key, alias.Value);
            var pager = Regex.Match(html, @"共\s*(\d+)\s*条\s*\|\s*第\s*(\d+)\s*/\s*(\d+)\s*页");
            if (pager.Success)
            {
                result.Total = int.Parse(pager.Groups[1].Value, CultureInfo.InvariantCulture);
                result.Page = int.Parse(pager.Groups[2].Value, CultureInfo.InvariantCulture);
                result.Pages = int.Parse(pager.Groups[3].Value, CultureInfo.InvariantCulture);
            }

            foreach (Match row in Row.Matches(section.Groups["rows"].Value))
            {
                var cells = Cell.Matches(row.Groups[1].Value);
                string[] fields = cells.Cast<Match>()
                    .Select(cell => WebUtility.HtmlDecode(Tag.Replace(cell.Groups[1].Value, "")).Trim()).ToArray();
                string[] numbers = cells.Count == 11 ? Regex.Split(WebUtility.HtmlDecode(
                    Tag.Replace(cells[0].Groups[1].Value, " ")).Trim(), @"[\s/,，、;；]+") : new string[0];
                if (numbers.Length == 0 || numbers.Any(number => !FlightNumber.IsMatch(number)))
                    throw new InvalidDataException("Unexpected XMN departure row (" + fields.Length +
                        " fields): " + string.Join(" | ", fields));
                string via = NormalizePlace(fields[3]), destination = NormalizePlace(fields[4]);
                if (numbers[0] == "8G882" && destination.Length == 0) destination = "帝力";
                string viaCode, code;
                bool? overseas = Classify(destination, domestic, international, out code);
                bool? viaOverseas = Classify(via, domestic, international, out viaCode);
                result.Flights.Add(new XmnFlight
                {
                    Number = numbers[0], SharedNumbers = numbers.Skip(1).Where(number => number != numbers[0]).Distinct().ToArray(),
                    Terminal = fields[2], Via = via, Destination = destination,
                    ViaCode = viaCode, DestinationCode = code, International = viaOverseas == true ? true : overseas,
                    Planned = Clock(fields[5]), ActualDeparture = Clock(fields[6]),
                    Status = fields[9] == "允许登机" ? "正在登机" : fields[9],
                    Gate = fields[10] == "待定" ? "" : fields[10]
                });
            }
            if ((result.Total > 0 && result.Flights.Count == 0) ||
                (result.Flights.Count == 0 && section.Groups["rows"].Value.IndexOf("<li", StringComparison.OrdinalIgnoreCase) >= 0))
                throw new InvalidDataException("Unrecognized XMN table content.");
            return result;
        }

        internal static string NormalizePlace(string value)
        {
            return value.Replace("(", "").Replace(")", "").Replace("（", "").Replace("）", "").Trim();
        }

        private static Dictionary<string, string> ReadCities(string html, string field)
        {
            var select = Regex.Match(html, "<select\\b[^>]*\\bname=\"" + field + "\"[^>]*>(.*?)</select>",
                RegexOptions.Singleline | RegexOptions.IgnoreCase);
            var cities = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (Match option in Option.Matches(select.Groups[1].Value))
                cities[NormalizePlace(WebUtility.HtmlDecode(option.Groups[2].Value))] = option.Groups[1].Value;
            return cities;
        }

        private static bool? Classify(string place, Dictionary<string, string> domestic,
            Dictionary<string, string> international, out string code)
        {
            if (international.TryGetValue(place, out code)) return true;
            if (domestic.TryGetValue(place, out code)) return false;
            return null;
        }

        internal static TimeSpan? Clock(string value)
        {
            TimeSpan parsed;
            return TimeSpan.TryParseExact(value, new[] { @"h\:mm", @"hh\:mm" }, CultureInfo.InvariantCulture, out parsed)
                ? (TimeSpan?)parsed : null;
        }

        public void Dispose() { client.Dispose(); }
    }
}
