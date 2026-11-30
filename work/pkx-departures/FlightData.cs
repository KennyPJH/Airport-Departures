using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Authentication;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace PkxDepartures
{
    internal enum Traffic { Domestic, International, Both }

    internal sealed class FlightCode
    {
        public string Number;
        public string Airline;
    }

    internal sealed class Departure
    {
        public DateTime Scheduled;
        public DateTime RelevantUntil;
        public FlightCode[] Codes;
        public bool International;
        public string Destination;
        public string EnglishDestination;
        public string NativeDestination;
        public string Locale;
        public string Gate;
        public string Status;
        public string EnglishStatus;
        public string DelayReason;
    }

    internal sealed class AirportFeed : IDisposable
    {
        private const string FlightUrl = "https://wechat.bdia.com.cn/service/flt/getSecreenFlight?language=CN&source=SERVICE&openId=null&userCode=&pid=null";
        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
        private static readonly HashSet<string> Regional = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "HKG", "MFM", "TPE", "TSA", "KHH", "RMQ", "TNN", "CYI", "HUN", "TTT", "KNH", "MZG", "LZN", "MFK"
        };
        private static readonly Dictionary<string, string> ChineseAirportNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "PEK", "北京首都" }, { "PKX", "北京大兴" }, { "SHA", "上海虹桥" }, { "PVG", "上海浦东" },
            { "CTU", "成都双流" }, { "TFU", "成都天府" }, { "ZYI", "遵义新舟" }, { "WMT", "遵义茅台" },
            { "JRJ", "瑞金" }, { "KOW", "赣州" }, { "AAT", "阿勒泰" }, { "MXZ", "梅州" },
            { "SGN", "胡志明市" }, { "DPS", "巴厘岛" }, { "URC", "乌鲁木齐" }, { "WUH", "武汉" },
            { "HKG", "香港" }, { "MFM", "澳门" }, { "TPE", "台北桃园" }, { "TSA", "台北松山" }
        };
        private static readonly Dictionary<string, string> StatusNames = new Dictionary<string, string>
        {
            { "起飞", "Departed" }, { "已起飞", "Departed" }, { "取消", "Cancelled" }, { "航班取消", "Cancelled" },
            { "延误", "Delayed" }, { "开始登机", "Boarding" }, { "正在登机", "Boarding" },
            { "预备登机", "Boarding Soon" }, { "准备登机", "Boarding Soon" }, { "催促登机", "Last Call" },
            { "最后召集", "Last Call" }, { "结束登机", "Gate Closed" }, { "截止登机", "Gate Closed" },
            { "登机结束", "Gate Closed" }, { "返航", "Returned" }, { "备降", "Diverted" }
        };
        private static readonly Dictionary<string, string> DelayReasons = new Dictionary<string, string>
        {
            { "天气原因", "Delayed due to weather" }, { "天气", "Delayed due to weather" },
            { "流量控制", "Delayed due to air traffic control" }, { "空中交通管制", "Delayed due to air traffic control" },
            { "航空公司原因", "Delayed due to airline operations" }
        };
        private readonly Dictionary<string, string> airportNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly HttpClient client = new HttpClient(new HttpClientHandler
        {
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
            UseCookies = false,
            SslProtocols = SslProtocols.Tls12
        });

        public AirportFeed()
        {
            client.Timeout = TimeSpan.FromSeconds(12);
            client.DefaultRequestHeaders.Add("source", "SERVICE");
            client.DefaultRequestHeaders.Referrer = new Uri("https://wechat.bdia.com.cn/flightShow");
            using (var stream = typeof(AirportFeed).Assembly.GetManifestResourceStream("Pkx.Airports"))
            using (var reader = new StreamReader(stream, Encoding.UTF8))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    int separator = line.IndexOf('\t');
                    if (separator > 0)
                    {
                        string name = StripParentheses(line.Substring(separator + 1));
                        if (name.Length > 0)
                            airportNames[line.Substring(0, separator)] = name;
                    }
                }
            }
        }

        public static DateTime BeijingTime()
        {
            return DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(8)).DateTime;
        }

        public Task<List<Departure>> ReadAsync(CancellationToken cancellation)
        {
            return ReadForWindowAsync(0, cancellation);
        }

        internal async Task<List<Departure>> ReadForWindowAsync(int hours, CancellationToken cancellation)
        {
            DateTime now = BeijingTime();
            var today = ReadDayAsync(now.Date, cancellation);
            var adjacent = TryReadDayAsync(now.Date.AddDays(now.Hour < 3 ? -1 : 1), cancellation);
            var tomorrow = hours == 24 && now.Hour < 3 ? TryReadDayAsync(now.Date.AddDays(1), cancellation) : null;
            var rows = await today.ConfigureAwait(false);
            rows.AddRange(await adjacent.ConfigureAwait(false));
            if (tomorrow != null) rows.AddRange(await tomorrow.ConfigureAwait(false));
            return rows.GroupBy(row => new { row.Scheduled, Number = row.Codes[0].Number, row.Destination, row.International })
                .Select(group => group.First()).OrderBy(row => row.Scheduled).ToList();
        }

        private async Task<List<Departure>> TryReadDayAsync(DateTime day, CancellationToken cancellation)
        {
            try { return await ReadDayAsync(day, cancellation).ConfigureAwait(false); }
            catch (HttpRequestException) { }
            catch (IOException) { }
            catch (OperationCanceledException) { cancellation.ThrowIfCancellationRequested(); }
            catch (InvalidOperationException) { }
            catch (ArgumentException) { }
            return new List<Departure>();
        }

        private async Task<List<Departure>> ReadDayAsync(DateTime day, CancellationToken cancellation)
        {
            string date = day.ToString("yyyy-MM-dd", Invariant);
            var serializer = new JavaScriptSerializer { MaxJsonLength = 12000000 };
            string body = serializer.Serialize(new
            {
                aord = "D", queryDate = date, airlineCode = "", beginTime = date + " 00:00:00",
                endTime = date + " 23:59:59", pageNo = 1, domint = "", status = "", pageSize = 1000
            });
            using (var content = new StringContent(body, Encoding.UTF8, "application/json"))
            using (var response = await client.PostAsync(FlightUrl, content, cancellation).ConfigureAwait(false))
            {
                response.EnsureSuccessStatusCode();
                string json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                var envelope = serializer.Deserialize<FlightResponse>(json);
                if (envelope == null || envelope.code != "0" || envelope.data == null || envelope.data.pageList == null)
                    throw new InvalidDataException("The airport did not return a flight list.");
                return envelope.data.pageList.Where(row => row != null && row.aord == "D" && row.orig == "PKX")
                    .Select(Parse).Where(row => row != null).ToList();
            }
        }

        private Departure Parse(FlightRecord row)
        {
            DateTime? scheduled = ReadTime(row.depSchTime) ?? ReadTime(row.sdtTime);
            string number = Clean(row.fltNo);
            if (!scheduled.HasValue || number.Length < 3)
                return null;

            var codes = new List<FlightCode>();
            AddCode(codes, number, row.iata);
            foreach (FlightIdentity code in row.airlineList ?? new FlightIdentity[0])
                if (code != null)
                    AddCode(codes, code.fltNo, code.iata);
            foreach (string share in (Clean(row.fltAllNo) + "," + Clean(row.fltShareNo)).Split(new[] { ',', '/', '，', ';' }))
                AddCode(codes, share, null);

            string status = Clean(row.status);
            string englishStatus;
            DateTime? estimate = ReadTime(row.depEstTime);
            DateTime? actual = ReadTime(row.depActTime);
            if (status == "预计")
            {
                bool changed = estimate.HasValue && estimate.Value != scheduled.Value;
                status = changed ? "预计 " + estimate.Value.ToString("HH:mm", Invariant) : "";
                englishStatus = changed ? "Est. " + estimate.Value.ToString("HH:mm", Invariant) : "";
            }
            else if (!StatusNames.TryGetValue(status, out englishStatus))
                englishStatus = status;

            string via = Clean(row.passRoute);
            string[] route = Clean(row.route).Split(new[] { '-' }, StringSplitOptions.RemoveEmptyEntries);
            string codeName = route.Length > 1 ? route[route.Length - 1] : Clean(row.dest);
            bool international = !string.Equals(Clean(row.mDori ?? row.dori), "D", StringComparison.OrdinalIgnoreCase) || Regional.Contains(codeName);
            bool isTicketedDestination = codeName.Equals(Clean(row.dest), StringComparison.OrdinalIgnoreCase);
            string destination = ChineseAirportName(codeName, row.arrAirportName,
                !international && isTicketedDestination ? row.arrAirportCity : null);
            string englishDestination = AirportName(codeName);
            NativeDestinationName native = DestinationLanguages.For(codeName,destination,englishDestination);
            string nativeDestination = native.Native;
            if (route.Length > 2)
            {
                string[] stops = route.Skip(1).Take(route.Length - 2).ToArray();
                var viaNames = via.Split(new[] { '/', '／', '、', ',' }, StringSplitOptions.RemoveEmptyEntries);
                via = string.Join(" / ", stops.Select((stop, index) => ChineseAirportName(stop,
                    viaNames.Length == stops.Length ? viaNames[index] : null, null)));
                englishDestination += " / " + string.Join(" / ", stops.Select(AirportName));
                nativeDestination += " / " + string.Join(" / ", stops.Select(stop => DestinationLanguages.For(stop,
                    ChineseAirportName(stop,null,null),AirportName(stop)).Native));
            }

            return new Departure
            {
                Scheduled = scheduled.Value,
                RelevantUntil = actual ?? estimate ?? scheduled.Value,
                Codes = codes.ToArray(),
                International = international,
                Destination = destination + (via.Length > 0 ? " / " + via : ""),
                EnglishDestination = englishDestination,
                NativeDestination = nativeDestination,
                Locale = native.Locale,
                Gate = Clean(row.gateDisp),
                Status = status,
                EnglishStatus = englishStatus,
                DelayReason = status.Contains("延误") && Clean(row.delayDesc) != status ? Clean(row.delayDesc) : ""
            };
        }

        private static void AddCode(List<FlightCode> codes, string rawNumber, string airline)
        {
            string number = Clean(rawNumber).Replace(" ", "").ToUpperInvariant();
            if (number.Length < 3 || codes.Any(code => code.Number == number))
                return;
            string carrier = Clean(airline).ToUpperInvariant();
            codes.Add(new FlightCode { Number = number, Airline = carrier.Length == 2 ? carrier : number.Substring(0, 2) });
        }

        public static string EnglishDelayReason(string reason)
        {
            string translation;
            if (DelayReasons.TryGetValue(reason, out translation))
                return translation;
            if (reason.Contains("天气") || reason.Contains("天氣"))
                return "Delayed due to weather";
            if (reason.Contains("流量") || reason.Contains("管制"))
                return "Delayed due to air traffic control";
            if (reason.Contains("航司") || reason.Contains("航空公司"))
                return "Delayed due to airline operations";
            if (reason.Contains("机械") || reason.Contains("機械") || reason.Contains("机务"))
                return "Delayed due to aircraft maintenance";
            if (reason.Contains("前序") || reason.Contains("晚到"))
                return "Delayed due to late inbound aircraft";
            return Regex.IsMatch(reason, @"[\p{IsCJKUnifiedIdeographs}]") ? "Flight delayed" : reason;
        }

        private string AirportName(string code)
        {
            string name;
            return airportNames.TryGetValue(code, out name) ? name : code;
        }

        private static string ChineseAirportName(string code, string airport, string city)
        {
            string name;
            if (ChineseAirportNames.TryGetValue(code, out name))
                return name;

            name = Clean(city);
            if (name.Length == 0)
                name = Clean(airport);
            return name.Length > 0 ? name : code;
        }

        private static string StripParentheses(string name)
        {
            int depth = 0;
            var result = new StringBuilder(name.Length);
            foreach (char character in name)
            {
                if (character == '(' || character == '（')
                    depth++;
                else if (character == ')' || character == '）')
                    depth = Math.Max(0, depth - 1);
                else if (depth == 0)
                    result.Append(character);
            }
            return Regex.Replace(result.ToString().Trim(), @"\s+", " ");
        }

        private static DateTime? ReadTime(string value)
        {
            DateTime parsed;
            return DateTime.TryParseExact(value, "yyyy-MM-dd HH:mm:ss", Invariant, DateTimeStyles.None, out parsed)
                ? (DateTime?)parsed : null;
        }

        private static string Clean(string value)
        {
            return string.IsNullOrWhiteSpace(value) || value.Trim().Equals("null", StringComparison.OrdinalIgnoreCase) ? "" : value.Trim();
        }

        public void Dispose() { client.Dispose(); }
    }

    internal sealed class FlightResponse
    {
        public string code { get; set; }
        public FlightList data { get; set; }
    }

    internal sealed class FlightList
    {
        public FlightRecord[] pageList { get; set; }
    }

    internal sealed class FlightIdentity
    {
        public string fltNo { get; set; }
        public string iata { get; set; }
    }

    internal sealed class FlightRecord
    {
        public string aord { get; set; }
        public string orig { get; set; }
        public string dori { get; set; }
        public string mDori { get; set; }
        public string fltNo { get; set; }
        public string fltShareNo { get; set; }
        public string fltAllNo { get; set; }
        public string iata { get; set; }
        public string dest { get; set; }
        public string arrAirportName { get; set; }
        public string arrAirportCity { get; set; }
        public string passRoute { get; set; }
        public string route { get; set; }
        public string sdtTime { get; set; }
        public string depSchTime { get; set; }
        public string depEstTime { get; set; }
        public string depActTime { get; set; }
        public string gateDisp { get; set; }
        public string status { get; set; }
        public string delayDesc { get; set; }
        public FlightIdentity[] airlineList { get; set; }
    }

    internal sealed class BoardRow
    {
        public Departure Flight;
        public bool DelayDetail;
        public DateTime? DateHeading;
    }

    internal static class DepartureBoard
    {
        public const int RowsPerPage = 21;

        public static List<List<BoardRow>> Pages(IEnumerable<Departure> departures, DateTime now, int panels, bool? international,
            int rowsPerPanel = RowsPerPage, int? lastPanelRows = null, bool prefiltered = false)
        {
            var pages = new List<List<BoardRow>>();
            List<BoardRow> page = null;
            int capacity = 0;
            DateTime date = now.Date;
            foreach (Departure flight in departures.Where(row => !international.HasValue || row.International == international.Value))
            {
                if (AirportBoards.FlightDisplayRules.HideDeparted(flight.Scheduled, now, flight.Status, flight.EnglishStatus)) continue;
                if (flight.RelevantUntil < now.AddMinutes(-30))
                    continue;
                bool dateChanged = flight.Scheduled.Date != date;
                bool hasDelayReason = flight.DelayReason.Length > 0;
                int rows = (hasDelayReason ? 2 : 1) + (dateChanged ? 1 : 0);
                if (!prefiltered && flight.Scheduled > now.AddHours(6) && pages.Count >= panels &&
                    (pages.Count > panels || page.Count + rows > capacity))
                    break;
                if (page == null || page.Count + rows > capacity)
                {
                    capacity = (pages.Count + 1) % panels == 0 ? lastPanelRows ?? rowsPerPanel : rowsPerPanel;
                    page = new List<BoardRow>();
                    pages.Add(page);
                }
                if (dateChanged)
                    page.Add(new BoardRow { DateHeading = flight.Scheduled.Date });
                page.Add(new BoardRow { Flight = flight });
                if (hasDelayReason)
                    page.Add(new BoardRow { Flight = flight, DelayDetail = true });
                date = flight.Scheduled.Date;
            }
            return pages;
        }
    }
}
