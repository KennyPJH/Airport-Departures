using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace PkxDepartures
{
    internal static class FraFeed
    {
        internal const string Endpoint = "https://www.frankfurt-airport.com/de/_jcr_content.flights.json/filter";
        internal static DateTimeOffset LocalNow { get { return TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, Zone); } }

        internal static List<FraFeed.Flight> DemoFlights(DateTimeOffset start, bool terminalOnly, int hours, int frame)
        {
            var names = new[] { "Zürich", "Straßburg", "Antalya", "Bukarest", "Manchester", "Krakau",
                "München", "Wien", "Rom-Fiumicino", "Berlin", "Lissabon", "Kopenhagen-Kastrup", "Oslo",
                "Genf", "Paris Ch. de Gaulle", "Brüssel", "Madrid", "Prag", "Stockholm-Arlanda",
                "Hamburg", "Tallinn", "Dublin", "Helsinki", "Köln Hbf", "Stuttgart Hbf", "London-Heathrow",
                "Warschau", "München", "Bologna", "New York-JFK", "Istanbul", "Doha", "Dubai-International",
                "Montréal", "Peking", "Graz", "Neapel", "Rio de Janeiro", "Bergen", "Düsseldorf Hbf" };
            int limit = terminalOnly ? 75 : hours == 2 ? 91 : 100;
            int available = Math.Min(limit, hours * 46);
            return Enumerable.Range(0, available).Select(index => {
                var time = start.AddMinutes(index * 4 / 3);
                bool otherTerminal = !terminalOnly && index % 8 == 5;
                return new FraFeed.Flight {
                    Time = time,
                    Estimated = index % 9 == 4 || (frame == 3 && index % 9 == 3) ? time.AddMinutes(25) : (DateTimeOffset?)null,
                    Number = (otherTerminal ? "DE" : index % 10 == 4 ? "OS" : "LH") + (230 + index),
                    Destination = names[index % names.Length],
                    Via = index % names.Length == 24 ? "Mannheim Hbf" : "",
                    Terminal = otherTerminal ? "3" : "1",
                    Hall = otherTerminal ? "J" : index % 3 == 1 ? "B" : "A",
                    Counter = otherTerminal ? "804-818" : index % 3 == 1 ? "313-335" : "259-335",
                    Gate = index == 0 && frame != 0 ? "A18" : (otherTerminal ? "J" : index % 3 == 1 ? "B" : "A") + (12 + index % 46),
                    Airport = index == 30 ? "JFK" : index % 8 == 5 ? "LHR" : "MUC",
                    DurationMinutes = index == 30 ? 480 : 100,
                    IsRail = index % names.Length == 23 || index % names.Length == 24 || index % names.Length == 39,
                    Status = frame != 0 && index == 4 ? "Delayed" :
                        frame == 3 && index == 6 ? "Cancelled" : index < 9 ? "Boarding" : "",
                    Shares = index == 0 ? new[] { "LX3601", "UA9042" } : new string[0]
                };
            }).ToList();
        }

        internal static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("W. Europe Standard Time");
        private const int PageSize = 50;
        private const int MaxPages = 32;
        private static readonly Regex OffsetSuffix = new Regex(@"(?:Z|[+-]\d{2}:?\d{2})$");

        internal sealed class Flight
        {
            public DateTimeOffset Time;
            public DateTimeOffset? Estimated;
            public string Number, Destination, Via, Terminal, Hall, Counter, Gate, Status;
            public string Airport, FirstStop, StatusKey;
            public int? DurationMinutes;
            public bool IsRail;
            public bool? Attention;
            public string[] Shares;
        }

        internal sealed class Page
        {
            public int page { get; set; }
            public int? maxpage { get; set; }
            public string type { get; set; }
            public Entry[] data { get; set; }
        }

        internal sealed class Entry
        {
            public string sched { get; set; }
            public string esti { get; set; }
            public string fnr { get; set; }
            public string apname { get; set; }
            public string rouname { get; set; }
            public string halle { get; set; }
            public string schalter { get; set; }
            public string gate { get; set; }
            public string status { get; set; }
            public string terminal { get; set; }
            public string ac { get; set; }
            public string iata { get; set; }
            public string rou { get; set; }
            public int? duration { get; set; }
            // Only an explicit source flag has precedence over the inferred policy.
            public bool? attention { get; set; }
            public string[] cs { get; set; }
        }

        internal static async Task<List<Flight>> ReadAsync(HttpClient client, DateTimeOffset now, CancellationToken token,
            int? terminal = null, int windowHours = 2)
        {
            return await ReadAsync(now, async (url, cancellation) => {
                using (var request = new HttpRequestMessage(HttpMethod.Get, url))
                {
                    request.Headers.CacheControl = new System.Net.Http.Headers.CacheControlHeaderValue { NoCache = true };
                    using (var response = await client.SendAsync(request, cancellation).ConfigureAwait(false))
                    {
                        response.EnsureSuccessStatusCode();
                        return await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    }
                }
            }, token, terminal, windowHours).ConfigureAwait(false);
        }

        internal static async Task<List<Flight>> ReadAsync(DateTimeOffset now,
            Func<string, CancellationToken, Task<string>> fetch, CancellationToken token, int? terminal = null, int windowHours = 2)
        {
            var queryStart = now.AddMinutes(-15);
            var start = queryStart;
            var end = now.AddHours(windowHours);
            var localDay = TimeZoneInfo.ConvertTime(now, Zone).Date;
            var midnight = new DateTimeOffset(localDay, Zone.GetUtcOffset(localDay));
            var tomorrow = new DateTimeOffset(localDay.AddDays(1), Zone.GetUtcOffset(localDay.AddDays(1)));
            var firstPage = await ReadPageAsync(queryStart, 1, fetch, token).ConfigureAwait(false);
            bool morningPreview = false;
            if (windowHours < 24 && !firstPage.data.Where(row => IsAirInScope(row, terminal))
                .Select(Scheduled).Any(time => time >= midnight && time <= now))
            {
                // Verify against the start of the local service day. A midday gap is not a new first flight.
                var first = await FirstDepartureAsync(midnight, tomorrow, queryStart, firstPage,
                    fetch, token, terminal).ConfigureAwait(false);
                if (first.HasValue && first.Value > now)
                {
                    morningPreview = true;
                    start = first.Value;
                    end = first.Value.AddHours(windowHours);
                }
            }
            var flights = new List<Flight>();
            for (int index = 1; index <= MaxPages; index++)
            {
                token.ThrowIfCancellationRequested();
                var page = index == 1 ? firstPage : await ReadPageAsync(queryStart, index, fetch, token).ConfigureAwait(false);
                bool beyondWindow = false;
                foreach (var row in page.data)
                {
                    var time = Scheduled(row);
                    bool tooLate = (windowHours == 24 ? time >= end : time > end) || (morningPreview && time >= tomorrow);
                    beyondWindow |= tooLate;
                    if (time < start || tooLate || !InScope(row, terminal)) continue;
                    var number = Code(row.fnr);
                    if (number.Length == 0 || string.IsNullOrWhiteSpace(row.apname))
                        throw new FormatException("Incomplete FRA departure row.");
                    DateTimeOffset estimate;
                    flights.Add(new Flight {
                        Time = TimeZoneInfo.ConvertTime(time, Zone), Number = number, Destination = row.apname.Trim(),
                        Estimated = TryTime(row.esti, out estimate) && estimate != time ?
                            TimeZoneInfo.ConvertTime(estimate, Zone) : (DateTimeOffset?)null,
                        Via = (row.rouname ?? "").Trim(), Terminal = (row.terminal ?? "").Trim(),
                        Hall = (row.halle ?? "").Trim(), Counter = (row.schalter ?? "").Trim(),
                        Gate = (row.gate ?? "").Trim(), Status = (row.status ?? "").Trim(),
                        Airport = row.iata, FirstStop = string.IsNullOrWhiteSpace(row.rou) ? null : row.rou,
                        DurationMinutes = row.duration, IsRail = row.ac == "TRS", Attention = row.attention,
                        StatusKey = FraRules.StatusKey(row.status),
                        Shares = (row.cs ?? new string[0]).Select(Code).Where(code => code.Length != 0 && code != number)
                            .Distinct(StringComparer.Ordinal).ToArray()
                    });
                }
                if (index >= page.maxpage.Value || beyondWindow)
                    return flights.OrderBy(flight => flight.Time).ThenBy(flight => flight.Number, StringComparer.Ordinal)
                        .GroupBy(flight => new { flight.Time, flight.Number }).Select(group => group.First())
                        .Take(windowHours <= 2 ? 100 : int.MaxValue).ToList();
            }
            throw new FormatException("FRA pagination did not cover the departure window.");
        }

        private static async Task<DateTimeOffset?> FirstDepartureAsync(DateTimeOffset midnight, DateTimeOffset tomorrow,
            DateTimeOffset queryStart, Page firstPage, Func<string, CancellationToken, Task<string>> fetch,
            CancellationToken token, int? terminal)
        {
            var searchStart = queryStart <= midnight ? queryStart : midnight;
            for (int index = 1; index <= MaxPages; index++)
            {
                token.ThrowIfCancellationRequested();
                var page = index == 1 && searchStart == queryStart ? firstPage :
                    await ReadPageAsync(searchStart, index, fetch, token).ConfigureAwait(false);
                DateTimeOffset? first = null;
                bool nextDay = false;
                foreach (var row in page.data)
                {
                    var time = Scheduled(row);
                    nextDay |= time >= tomorrow;
                    if (time >= midnight && time < tomorrow && IsAirInScope(row, terminal) &&
                        (!first.HasValue || time < first.Value)) first = time;
                }
                if (first.HasValue || nextDay || index >= page.maxpage.Value) return first;
            }
            throw new FormatException("FRA pagination did not cover the first departure of the day.");
        }

        private static async Task<Page> ReadPageAsync(DateTimeOffset start, int index,
            Func<string, CancellationToken, Task<string>> fetch, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            string time = Uri.EscapeDataString(start.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture));
            string url = Endpoint + "?flighttype=departures&lang=de&perpage=" + PageSize + "&page=" + index + "&time=" + time;
            var page = ParsePage(await fetch(url, token).ConfigureAwait(false), index);
            token.ThrowIfCancellationRequested();
            return page;
        }

        private static DateTimeOffset Scheduled(Entry row)
        {
            DateTimeOffset time;
            if (row == null || !TryTime(row.sched, out time))
                throw new FormatException("Invalid FRA scheduled time.");
            return time;
        }

        private static bool InScope(Entry row, int? terminal)
        {
            return !terminal.HasValue || (row.ac != "TRS" &&
                (row.terminal ?? "").Trim().TrimStart('T', 't') == terminal.Value.ToString(CultureInfo.InvariantCulture));
        }

        private static bool IsAirInScope(Entry row, int? terminal)
        {
            return row != null && row.ac != "TRS" && InScope(row, terminal);
        }

        private static Page ParsePage(string json, int index)
        {
            Page page;
            try { page = new JavaScriptSerializer().Deserialize<Page>(json); }
            catch (ArgumentException error)
            {
                throw new FormatException("Invalid FRA departure response.", error);
            }
            catch (InvalidOperationException error)
            {
                throw new FormatException("Invalid FRA departure response.", error);
            }
            if (page == null || page.page != index || page.data == null || page.type != "departure" ||
                !page.maxpage.HasValue || (index < page.maxpage.Value && page.data.Length == 0))
                throw new FormatException(page == null ? "Missing FRA departure page." :
                    string.Format("Unexpected FRA departure page {0} (returned {1}, type {2}, max {3}, rows {4}).",
                        index, page.page, page.type, page.maxpage, page.data == null ? -1 : page.data.Length));
            return page;
        }

        private static string Code(string value)
        {
            return Regex.Replace(value ?? "", @"\s+", "").ToUpperInvariant();
        }

        private static bool TryTime(string value, out DateTimeOffset time)
        {
            time = default(DateTimeOffset);
            return !string.IsNullOrEmpty(value) && OffsetSuffix.IsMatch(value) &&
                DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out time);
        }
    }
}
