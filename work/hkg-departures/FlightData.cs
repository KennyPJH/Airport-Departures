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
using System.Web.Script.Serialization;

namespace HkgDepartures
{
    internal sealed class FlightBlock
    {
        public string date { get; set; }
        public bool arrival { get; set; }
        public bool cargo { get; set; }
        public FlightRecord[] list { get; set; }
    }

    internal sealed class FlightRecord
    {
        public string time { get; set; }
        public FlightNumber[] flight { get; set; }
        public string[] destination { get; set; }
        public string gate { get; set; }
        public string status { get; set; }
    }

    internal sealed class FlightNumber
    {
        public string no { get; set; }
    }

    internal sealed class AirportName
    {
        public string code { get; set; }
        public string[] description { get; set; }
    }

    internal sealed class Departure
    {
        public DateTime Scheduled;
        public string[] Numbers;
        public string Destination;
        public string Gate;
        public string Status;
        public string EnglishDestination;
        public string EnglishStatus;
    }

    internal sealed class AirportFeed : IDisposable
    {
        private const string BaseUrl = "https://www.hongkongairport.com/flightinfo-rest/rest/";
        private static readonly TimeSpan HongKongOffset = TimeSpan.FromHours(8);
        private readonly HttpClient client = new HttpClient(new HttpClientHandler
        {
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
            UseCookies = false
        });
        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, Dictionary<string, string>> airportNames =
            new System.Collections.Concurrent.ConcurrentDictionary<string, Dictionary<string, string>>();

        public AirportFeed()
        {
            client.Timeout = TimeSpan.FromSeconds(12);
            client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        }

        public static DateTime HongKongTime()
        {
            return DateTimeOffset.UtcNow.ToOffset(HongKongOffset).DateTime;
        }

        public async Task<List<Departure>> ReadAsync(CancellationToken cancellation)
        {
            string date = HongKongTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            var chinese = ReadLanguageAsync(date, "zh_HK", cancellation);
            var english = ReadLanguageAsync(date, "en", cancellation);
            await Task.WhenAll(chinese, english).ConfigureAwait(false);

            var departures = await chinese;
            var translations = (await english).ToLookup(flight => Tuple.Create(flight.Scheduled, flight.Numbers[0]));
            foreach (Departure departure in departures)
            {
                Departure translated = translations[Tuple.Create(departure.Scheduled, departure.Numbers[0])].FirstOrDefault();
                departure.EnglishDestination = translated == null ? departure.Destination : translated.Destination;
                departure.EnglishStatus = translated == null ? departure.Status : translated.Status;
            }
            return departures;
        }

        private async Task<List<Departure>> ReadLanguageAsync(string date, string language, CancellationToken cancellation)
        {
            string query = "flights?date=" + date + "&span=2&lang=" + language + "&cargo=false&arrival=false";
            Task<Dictionary<string, string>> namesRequest = ReadNamesAsync(language, cancellation);
            Task<FlightBlock[]> flightRequest = GetAsync<FlightBlock[]>(query, cancellation);
            await Task.WhenAll(namesRequest, flightRequest).ConfigureAwait(false);

            var departures = Parse(await flightRequest, await namesRequest);
            if (departures.Count == 0)
                throw new InvalidDataException("The airport returned no departure records.");

            return departures;
        }

        private async Task<Dictionary<string, string>> ReadNamesAsync(string language, CancellationToken cancellation)
        {
            Dictionary<string, string> names;
            if (airportNames.TryGetValue(language, out names))
                return names;

            names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                AirportName[] airports = await GetAsync<AirportName[]>("airports?lang=" + language, cancellation)
                    .ConfigureAwait(false);
                foreach (AirportName airport in airports ?? new AirportName[0])
                {
                    if (airport == null || string.IsNullOrWhiteSpace(airport.code) || airport.description == null)
                        continue;

                    string name = airport.description.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
                    if (name != null)
                        names[airport.code] = name.Trim();
                }
                if (names.Count > 0)
                    airportNames[language] = names;
            }
            // Flight records include airport codes, which remain usable during a lookup outage.
            catch (HttpRequestException) { }
            catch (OperationCanceledException) { cancellation.ThrowIfCancellationRequested(); }
            catch (IOException) { }
            catch (InvalidOperationException) { }
            catch (ArgumentException) { }
            return names;
        }

        private async Task<T> GetAsync<T>(string path, CancellationToken cancellation)
        {
            using (HttpResponseMessage response = await client.GetAsync(BaseUrl + path, cancellation).ConfigureAwait(false))
            {
                response.EnsureSuccessStatusCode();
                string json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                return new JavaScriptSerializer().Deserialize<T>(json);
            }
        }

        internal static List<Departure> Parse(FlightBlock[] blocks, IDictionary<string, string> names)
        {
            var departures = new List<Departure>();
            foreach (FlightBlock block in blocks ?? new FlightBlock[0])
            {
                if (block == null || block.arrival || block.cargo || block.list == null)
                    continue;

                foreach (FlightRecord record in block.list)
                {
                    DateTime scheduled;
                    if (record == null || record.flight == null || !DateTime.TryParseExact(
                        block.date + " " + record.time, "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture,
                        DateTimeStyles.None, out scheduled))
                        continue;

                    string[] numbers = record.flight.Where(number => number != null && !string.IsNullOrWhiteSpace(number.no))
                        .Select(number => number.no.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                    if (numbers.Length == 0)
                        continue;

                    string[] destinations = (record.destination ?? new string[0])
                        .Where(code => !string.IsNullOrWhiteSpace(code)).Select(code => code.Trim()).Select(code =>
                        {
                            string name;
                            return names.TryGetValue(code, out name) ? name : code;
                        }).ToArray();

                    departures.Add(new Departure
                    {
                        Scheduled = scheduled,
                        Numbers = numbers,
                        Destination = string.Join(" / ", destinations),
                        Gate = (record.gate ?? "").Trim(),
                        Status = (record.status ?? "").Trim()
                    });
                }
            }
            return departures.OrderBy(flight => flight.Scheduled).ToList();
        }

        public void Dispose()
        {
            client.Dispose();
        }
    }

    internal sealed class BoardRow
    {
        public Departure Flight;
        public bool Codeshare;
        public bool Blue;
    }

    internal static class DepartureBoard
    {
        public const int RowsPerPage = 28;
        private const string StatusTime = @"\s*(?<time>\d{1,2}:\d{2})(?:\s*\((?<date>\d{2}/\d{2}/\d{4})\))?$";
        private static readonly Regex Estimate = new Regex(
            @"^(?:預計|预计|Estimated|Est(?:\s+at)?\.?)" + StatusTime,
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex Departed = new Regex(
            @"^(?:啟航|启航|Departed(?:\s+at)?|Dept?\.?)" + StatusTime,
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        public static List<List<BoardRow>> Pages(IEnumerable<Departure> departures, DateTime now, int panels, bool prefiltered = false)
        {
            var pages = new List<List<BoardRow>>();
            List<BoardRow> page = null;
            DateTime horizon = now.AddHours(6);
            foreach (Departure flight in departures)
            {
                if (AirportBoards.FlightDisplayRules.HideDeparted(flight.Scheduled, now, flight.Status, flight.EnglishStatus)) continue;
                int rowCount = flight.Numbers.Length > 1 ? 2 : 1;
                DateTime estimate = EstimatedDeparture(flight);
                DateTime cutoff = IsBoarding(flight.Status) ? now.AddHours(-4) : now.AddMinutes(-20);
                if (estimate < cutoff)
                    continue;
                if (!prefiltered && flight.Scheduled > horizon && pages.Count >= panels &&
                    (pages.Count > panels || page.Count + rowCount > RowsPerPage))
                    break;

                if (page == null || page.Count + rowCount > RowsPerPage)
                {
                    page = new List<BoardRow>();
                    pages.Add(page);
                }

                bool blue = page.Count == 0 || !page[page.Count - 1].Blue;
                page.Add(new BoardRow { Flight = flight, Blue = blue });
                if (rowCount == 2)
                    page.Add(new BoardRow { Flight = flight, Codeshare = true, Blue = blue });
            }
            return pages;
        }

        private static DateTime EstimatedDeparture(Departure flight)
        {
            Match match = Estimate.Match(flight.Status);
            if (!match.Success)
                return flight.Scheduled;

            TimeSpan timeOfDay;
            if (!TimeSpan.TryParseExact(match.Groups["time"].Value, new[] { @"h\:mm", @"hh\:mm" }, CultureInfo.InvariantCulture, out timeOfDay))
                return flight.Scheduled;

            DateTime day;
            if (DateTime.TryParseExact(match.Groups["date"].Value, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out day))
                return day + timeOfDay;

            DateTime estimate = flight.Scheduled.Date + timeOfDay;
            return estimate < flight.Scheduled.AddHours(-12) ? estimate.AddDays(1) : estimate;
        }

        public static bool TryStatusTime(string status, bool english, out string caption, out string time)
        {
            Match match = Departed.Match(status);
            bool hasDeparted = match.Success;
            if (!hasDeparted)
                match = Estimate.Match(status);

            caption = hasDeparted ? (english ? "Dept." : "啟航") : (english ? "Est." : "預計");
            time = match.Groups["time"].Value;
            return match.Success;
        }

        private static bool IsBoarding(string status)
        {
            return status.Equals("Boarding", StringComparison.OrdinalIgnoreCase) ||
                   status.Equals("Boarding Soon", StringComparison.OrdinalIgnoreCase) ||
                   status.Equals("Final Call", StringComparison.OrdinalIgnoreCase) ||
                   status == "現正登機" || status == "預備登機" || status == "最後召集";
        }

        public static bool IsUrgent(string status)
        {
            return status.IndexOf("cancel", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   status.IndexOf("final call", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   status.IndexOf("gate closed", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   status.IndexOf("boarding closed", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   status.IndexOf("gate change", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   status.Contains("取消") || status.Contains("最後召集") || status.Contains("截止登機") ||
                   status.Contains("閘口更改");
        }
    }
}
