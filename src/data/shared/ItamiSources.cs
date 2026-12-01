using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace PkxDepartures
{
    internal sealed class FlapDeparture
    {
        internal DateTimeOffset Time;
        internal DateTimeOffset? Estimate, CapitalPublishedTime;
        internal string CapitalServiceKey;
        internal DateTimeOffset WindowTime { get { return Estimate ?? CapitalPublishedTime ?? Time; } }
        internal string Airline, Flight, Destination, English, Revised, Remarks, RemarksEnglish, Gate;
        internal bool Boarding;
        internal string Number, Terminal;
        internal string DestinationZh, DestinationKo;
        internal bool? International;
        internal DateTime? Published;
        internal object Original = null;
        internal string[] SharedNumbers = null;
        internal string BoardingTime = null;
        internal Departure CanFlight;
        internal XmnFlight XmnFlight;
        internal FraFeed.Flight FraFlight;
    }

    internal sealed class FlapSource
    {
        internal readonly string Label, Code, Id;
        internal readonly bool Windowed;
        internal readonly TimeZoneInfo Zone;
        internal readonly Func<int, CancellationToken, Task<List<FlapDeparture>>> Read;
        internal readonly bool Live;
        internal readonly TimeSpan RefreshInterval;

        internal FlapSource(string label, string code, string timezone,
            Func<int, CancellationToken, Task<List<FlapDeparture>>> read, bool live = true, int refreshMinutes = 1, string id = null, bool windowed = false)
        {
            Label = label;
            Code = code;
            Id = id ?? code;
            Windowed = windowed;
            Zone = TimeZoneInfo.FindSystemTimeZoneById(timezone);
            Read = read;
            Live = live;
            RefreshInterval = TimeSpan.FromMinutes(refreshMinutes);
        }

        internal DateTimeOffset LocalTime(DateTimeOffset time) { return TimeZoneInfo.ConvertTime(time, Zone); }
    }

    internal sealed class ItamiSources : IDisposable
    {
        private readonly XmnFeed xmn = new XmnFeed();
        private readonly AirportFeed can;
        private readonly HttpClient fra = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        private readonly bool shareFraReads;
        private readonly CancellationTokenSource closing = new CancellationTokenSource();
        private readonly Dictionary<Tuple<int?, int>, Tuple<DateTimeOffset, Task<List<FraFeed.Flight>>>> fraReads =
            new Dictionary<Tuple<int?, int>, Tuple<DateTimeOffset, Task<List<FraFeed.Flight>>>>();
        private readonly BeijingFeed beijing = new BeijingFeed();
        private readonly HanedaFeed haneda = new HanedaFeed();
        private readonly ItamiFeed itami = new ItamiFeed();
        private readonly SemaphoreSlim canRead = new SemaphoreSlim(1);

        internal readonly FlapSource Sample = new FlapSource("大阪伊丹 · ITM（演示）", "ITM", "Tokyo Standard Time",
            (hours, token) => Task.FromResult(Demo()), false, id: "ITM-demo");
        internal readonly FlapSource[] Live;

        internal readonly FlapSource XmnSample, FraSample;
        internal FlapSource[] Options { get { return Live.Concat(new[] { Sample, XmnSample, FraSample }).ToArray(); } }

        internal ItamiSources() : this(false) { }

        internal ItamiSources(bool shareFraReads)
        {
            this.shareFraReads = shareFraReads;
            can = new AirportFeed();
            XmnSample = new FlapSource("厦门 · XMN（演示）", "XMN", "China Standard Time",
                (hours, token) => Task.FromResult(XmnDisplayData.Example().Flights.Where(f => f.PlannedAt.HasValue).Select(f => FromXmn(f, null)).ToList()),
                false, id: "XMN-demo");
            FraSample = new FlapSource("法兰克福 · FRA（演示）", "FRA", "W. Europe Standard Time",
                (hours, token) => Task.FromResult(FraFeed.DemoFlights(FraFeed.LocalNow, false, hours, 0).Select(FromFra).ToList()),
                false, id: "FRA-demo");
            Live = new[]
            {
                new FlapSource("广州白云 T2 · CAN", "CAN", "China Standard Time", async (hours, token) =>
                {
                    await canRead.WaitAsync(token).ConfigureAwait(false);
                    List<Departure> rows;
                    try { rows = await can.ReadAsync(token).ConfigureAwait(false); }
                    finally { canRead.Release(); }
                    return rows.Where(f => !string.Equals(f.EnglishStatus, "Departed", StringComparison.OrdinalIgnoreCase) &&
                        f.RelevantUntil >= AirportFeed.BeijingTime().AddMinutes(-30)).Select(FromCan).ToList();
                }),
                new FlapSource("厦门 · XMN", "XMN", "China Standard Time", async (hours, token) =>
                {
                    var now = AirportFeed.BeijingTime();
                    var snapshot = await xmn.ReadAsync(now, token).ConfigureAwait(false);
                    if (now - snapshot.Published > TimeSpan.FromMinutes(20))
                        throw new System.IO.InvalidDataException("厦门机场发布的数据已超过 20 分钟");
                    return snapshot.Flights.Where(f => !string.IsNullOrWhiteSpace(f.Destination) &&
                        f.PlannedAt.HasValue && (f.ActualDepartureAt ?? f.PlannedAt.Value) >= now.AddMinutes(-15))
                        .Select(flight => FromXmn(flight, snapshot.Published)).ToList();
                }, refreshMinutes: 5),
                new FlapSource("北京首都 T2 · PEK", "PEK T2", "China Standard Time",
                    (hours, token) => beijing.ReadCapitalAsync("T2", hours, token), refreshMinutes: 5),
                new FlapSource("北京首都 T3 · PEK", "PEK T3", "China Standard Time",
                    (hours, token) => beijing.ReadCapitalAsync("T3", hours, token), refreshMinutes: 5),
                new FlapSource("北京大兴 · PKX（机场官网）", "PKX", "China Standard Time",
                    beijing.ReadDaxingAsync, refreshMinutes: 5),
                new FlapSource("东京羽田 · HND（国内）", "HND", "Tokyo Standard Time",
                    (hours, token) => haneda.ReadAsync(false, hours, token), refreshMinutes: 5, id: "HND-domestic"),
                new FlapSource("东京羽田 · HND（国际）", "HND", "Tokyo Standard Time",
                    (hours, token) => haneda.ReadAsync(true, hours, token), refreshMinutes: 5, id: "HND-international"),
                new FlapSource("东京羽田 · HND（全部）", "HND", "Tokyo Standard Time",
                    (hours, token) => haneda.ReadAsync(null, hours, token), refreshMinutes: 5, id: "HND-all"),
                new FlapSource("大阪伊丹 · ITM（实时 · AirportsBoard）", "ITM", "Tokyo Standard Time",
                    (hours, token) => itami.ReadAsync(token), refreshMinutes: 5),
                FraTerminalSource(1),
                FraTerminalSource(3),
                new FlapSource("法兰克福 · FRA（全部）", "FRA", "W. Europe Standard Time",
                    (hours, token) => ReadFra(null, hours, token), windowed: true)
            };
        }

        internal FlapSource Find(string id)
        {
            return Options.FirstOrDefault(source => source.Id == id);
        }

        internal FlapSource Preview(FlapSource selected)
        {
            if (!selected.Live) return selected;
            var sample = selected.Code == "XMN" ? XmnSample :
                selected.Code.StartsWith("FRA", StringComparison.Ordinal) ? FraSample : Sample;
            return new FlapSource(selected.Label + "（演示）", selected.Code, selected.Zone.Id,
                async (hours, token) =>
                {
                    var rows = await sample.Read(hours, token).ConfigureAwait(false);
                    if (sample == Sample)
                        foreach (var row in rows) row.Time = selected.LocalTime(row.Time);
                    return rows;
                }, false, id: selected.Id + "-preview");
        }

        private FlapSource FraTerminalSource(int terminal)
        {
            string code = "FRA T" + terminal;
            return new FlapSource("法兰克福 · " + code, code, "W. Europe Standard Time",
                (hours, token) => ReadFra(terminal, hours, token), windowed: true);
        }

        private async Task<List<FlapDeparture>> ReadFra(int? terminal, int hours, CancellationToken token)
        {
            var now = DateTimeOffset.UtcNow;
            if (!shareFraReads)
                return (await FraFeed.ReadAsync(fra, now, token, terminal, hours).ConfigureAwait(false)).Select(FromFra).ToList();

            Task<List<FraFeed.Flight>> read;
            lock (fraReads)
            {
                var key = Tuple.Create(terminal, hours);
                Tuple<DateTimeOffset, Task<List<FraFeed.Flight>>> previous;
                if (!fraReads.TryGetValue(key, out previous) || previous.Item2.IsCanceled || previous.Item2.IsFaulted ||
                    (previous.Item2.IsCompleted && now - previous.Item1 >= TimeSpan.FromSeconds(45)))
                {
                    read = FraFeed.ReadAsync(fra, now, closing.Token, terminal, hours);
                    fraReads[key] = Tuple.Create(now, read);
                }
                else read = previous.Item2;
            }
            var cancelled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            using (token.Register(() => cancelled.TrySetResult(true)))
            {
                await Task.WhenAny(read, cancelled.Task).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                return (await read.ConfigureAwait(false)).Select(FromFra).ToList();
            }
        }

        private static FlapDeparture FromCan(Departure flight)
        {
            var row = Make(flight.Codes[0].Number, flight.Codes[0].Airline, ChinaTime(flight.Scheduled),
                flight.Destination, flight.EnglishDestination,
                flight.Estimated.HasValue && flight.Estimated.Value != flight.Scheduled
                    ? (DateTimeOffset?)ChinaTime(flight.Estimated.Value) : null,
                flight.Status, flight.EnglishStatus, flight.Gate);
            row.CanFlight = flight;
            row.International = flight.International;
            row.Terminal = "T2";
            return row;
        }

        private static FlapDeparture FromXmn(XmnFlight flight, DateTime? published)
        {
            string local = flight.Destination, english = XmnDisplayData.EnglishPlace(flight.Destination, flight.DestinationCode);
            if (!string.IsNullOrEmpty(flight.Via))
            {
                local = flight.Via + " / " + local;
                english = XmnDisplayData.EnglishPlace(flight.Via, flight.ViaCode) + " / " + english;
            }
            string remarks = flight.Status == "计划" ? "" : flight.Status;
            var row = Make(flight.Number, null, ChinaTime(flight.PlannedAt.Value), local, english, null, remarks,
                XmnDisplayData.EnglishStatus(remarks), flight.Gate);
            row.XmnFlight = flight;
            row.Published = published;
            row.Terminal = flight.Terminal;
            row.International = flight.International;
            return row;
        }

        private static FlapDeparture FromFra(FraFeed.Flight flight)
        {
            string destination = string.IsNullOrEmpty(flight.Via) ? flight.Destination : flight.Via + " / " + flight.Destination;
            var row = Make(flight.Number, null, flight.Time, destination, destination, flight.Estimated,
                flight.Status, flight.Status, flight.Gate, flight.Estimated.HasValue && flight.Time != flight.Estimated.Value);
            row.FraFlight = flight;
            row.Terminal = flight.Terminal;
            return row;
        }

        internal static async Task<List<FraFeed.Flight>> ReadForFraAsync(FlapSource selected, int hours, CancellationToken token)
        {
            var rows = await selected.Read(hours, token).ConfigureAwait(false);
            bool tomorrow;
            return SelectWindow(selected, rows, hours, out tomorrow).Select(row =>
                row.FraFlight ?? new FraFeed.Flight
                {
                    Time = selected.LocalTime(row.Time),
                    Estimated = row.Estimate.HasValue ? selected.LocalTime(row.Estimate.Value) : (DateTimeOffset?)null,
                    Number = row.Number, Destination = string.IsNullOrEmpty(row.English) ? row.Destination : row.English,
                    Terminal = (row.Terminal ?? "").TrimStart('T'), Gate = row.Gate,
                    Status = row.Revised == "欠航" ? "Cancelled" : row.RemarksEnglish,
                    Attention = row.Boarding ? true : (bool?)null,
                    Shares = Codeshares(row)
                }).ToList();
        }

        internal static string[] Codeshares(FlapDeparture flight)
        {
            if (flight.XmnFlight != null) return flight.XmnFlight.SharedNumbers;
            if (flight.FraFlight != null) return flight.FraFlight.Shares ?? new string[0];
            if (flight.CanFlight != null) return flight.CanFlight.Codes.Skip(1).Select(code => code.Number).ToArray();
            return flight.SharedNumbers ?? new string[0];
        }

        internal static List<FlapDeparture> SelectWindow(FlapSource source, List<FlapDeparture> rows, int hours,
            out bool tomorrow, bool includeRecentXmnDepartures = false)
        {
            var local = source.LocalTime(DateTimeOffset.UtcNow);
            var now = !source.Live && rows.Count > 0 ? rows.Min(row => row.Time) : local;
            if (source.Windowed)
            {
                tomorrow = rows.Count > 0 && rows.All(row => source.LocalTime(row.Time).Date > now.Date);
                return rows;
            }
            var upcoming = rows.Where(row => row.XmnFlight == null ||
                (!row.XmnFlight.ActualDepartureAt.HasValue && row.XmnFlight.Status != "起飞") ||
                (includeRecentXmnDepartures && row.XmnFlight.ActualDepartureAt >= now.DateTime.AddMinutes(-15)));
            var selected = InWindow(upcoming, now, hours, out tomorrow);
            if (!source.Live) tomorrow = false;
            return selected;
        }

        internal static DateTimeOffset ChinaTime(DateTime time)
        {
            return new DateTimeOffset(DateTime.SpecifyKind(time, DateTimeKind.Unspecified), TimeSpan.FromHours(8));
        }

        internal static string Clock(DateTimeOffset time) { return time.ToString("HH:mm", CultureInfo.InvariantCulture); }

        internal static List<FlapDeparture> InWindow(IEnumerable<FlapDeparture> rows, DateTimeOffset now,
            int hours, out bool tomorrow)
        {
            var upcoming = rows.Where(row => row.WindowTime >= now.AddMinutes(-15)).ToList();
            DateTime nextDay = now.Date.AddDays(1);
            tomorrow = !HasToday(upcoming, now);
            if (tomorrow && hours < 24)
            {
                upcoming = upcoming.Where(row => row.WindowTime.Date == nextDay).ToList();
                if (upcoming.Count == 0) return upcoming;
                now = upcoming.Min(row => row.WindowTime);
            }
            var end = now.AddHours(hours);
            return upcoming.Where(row => row.WindowTime < end).OrderBy(row => row.Time).ToList();
        }

        internal static bool HasToday(IEnumerable<FlapDeparture> rows, DateTimeOffset now)
        {
            return rows.Any(row => row.WindowTime.Date == now.Date &&
                (row.WindowTime >= now || (row.Boarding && row.WindowTime >= now.AddMinutes(-15))));
        }

        internal static FlapDeparture Make(string number, string airline, DateTimeOffset time,
            string destination, string english, DateTimeOffset? estimate, string remarks, string remarksEnglish, string gate,
            bool confirmedRevision = false)
        {
            number = Regex.Replace(number.Trim(), @"\s+", "").ToUpperInvariant();
            var match = Regex.Match(number, @"^([A-Z0-9]{2})(\d+[A-Z]?)$");
            string mark = string.IsNullOrWhiteSpace(airline) && match.Success ? match.Groups[1].Value : airline;
            mark = (mark ?? "").Trim().ToUpperInvariant();
            remarks = (remarks ?? "").Trim();
            remarksEnglish = (remarksEnglish ?? "").Trim();
            string statusKey = DestinationLanguages.StatusKey(remarks);
            bool cancelled = statusKey == "cancelled" || new[] { "Cancelled", "Canceled", "欠航" }.Any(status =>
                string.Equals(status, remarks, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(status, remarksEnglish, StringComparison.OrdinalIgnoreCase));
            bool delayed = statusKey == "delayed" || remarks == "航班延误" || remarks == "遅延" ||
                string.Equals(remarks, "Delayed", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(remarksEnglish, "Delayed", StringComparison.OrdinalIgnoreCase);
            string revision = estimate.HasValue && (confirmedRevision || (delayed && estimate.Value > time))
                ? Clock(estimate.Value.ToOffset(time.Offset)) : "";
            return new FlapDeparture
            {
                Number = number, Time = time, Estimate = cancelled ? null : estimate, Airline = mark,
                Flight = match.Success && mark == match.Groups[1].Value ? match.Groups[2].Value : number,
                Destination = destination ?? "", English = english ?? "",
                Revised = cancelled ? "欠航" : revision,
                Remarks = cancelled ? "" : remarks, RemarksEnglish = cancelled ? "" : remarksEnglish,
                Gate = cancelled ? "" : gate ?? "",
                Boarding = new[] { "Boarding", "Last Call", "Final Call", "Final Boarding Call", "Now Boarding", "Proceed To Gate", "搭乗ご案内中", "正在登机", "登机", "催促登机", "立即登机" }
                    .Any(status => string.Equals(status, remarks, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(status, remarksEnglish, StringComparison.OrdinalIgnoreCase))
            };
        }

        internal static List<FlapDeparture> Demo()
        {
            var date = new DateTimeOffset(2025, 4, 7, 0, 0, 0, TimeSpan.FromHours(9));
            return new List<FlapDeparture>
            {
                Make("NH30", "NH", date.AddMinutes(900), "東京", "Tokyo", date.AddMinutes(920), "搭乗ご案内中", "Now Boarding", "10", true),
                Make("FW81", "FW", date.AddMinutes(945), "福島", "Fukushima", null, "欠航", "Cancelled", ""),
                Make("NH3181", "NH", date.AddMinutes(945), "福島", "Fukushima", null, "欠航", "Cancelled", ""),
                Make("NH777", "NH", date.AddMinutes(945), "札幌", "Sapporo", date.AddMinutes(975), "ゲートへお越し下さい", "Proceed To Gate", "12", true),
                Make("NH1611", "NH", date.AddMinutes(950), "高知", "Kochi", null, "ゲートへお越し下さい", "Proceed To Gate", "4B"),
                Make("NH507", "NH", date.AddMinutes(955), "宮崎", "Miyazaki", null, "天候調査中", "Weather Check", "7"),
                Make("NH32", "NH", date.AddMinutes(960), "東京", "Tokyo", null, "ゲートへお越し下さい", "Proceed To Gate", "9"),
                Make("NH527", "NH", date.AddMinutes(1005), "熊本", "Kumamoto", null, "ゲートへお越し下さい", "Proceed To Gate", "6"),
                Make("JL128", "JL", date.AddMinutes(1020), "東京", "Tokyo", null, "", "", "17"),
                Make("JL2087", "JL", date.AddMinutes(1030), "沖縄", "Okinawa", null, "", "", "15")
            };
        }

        public void Dispose()
        {
            closing.Cancel();
            fra.Dispose();
            xmn.Dispose();
            can.Dispose();
            beijing.Dispose();
            haneda.Dispose();
            itami.Dispose();
            closing.Dispose();
        }
    }
}
