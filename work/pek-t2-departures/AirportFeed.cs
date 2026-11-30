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

namespace PekT2Departures
{
    internal sealed class AirportFeed : IDisposable
    {
        private readonly PekFlightNetwork.FlightTransport transport = new PekFlightNetwork.FlightTransport("T2");
        private readonly object dayLock = new object();
        private readonly Dictionary<DateTime, PekFlightNetwork.FlightDay> days = new Dictionary<DateTime, PekFlightNetwork.FlightDay>();
        private readonly CancellationTokenSource stopping = new CancellationTokenSource();
        private Task adjacentWork;
        private int revision, appliedRevision;
        private readonly object parseLock = new object();
        private Task<ParsedSnapshot> supplementWork;
        internal string LastFailure { get { return transport.LastError; } }
        internal string DiagnosticPath { get { return transport.LogPath; } }
        private readonly Dictionary<string, string> englishNames = new Dictionary<string, string>();
        private static readonly Dictionary<string, string> StatusNames = new Dictionary<string, string>
        {
            {"计划",""},{"已起飞","Departed"},{"取消","Cancelled"},{"正在登机","Boarding"},
            {"立即登机","Last Call"},{"登机口关闭","Gate Closed"},{"登机口变更","Gate Changed"},
            {"延误登机","Boarding Delayed"},{"延误","Delayed"},{"预备登机","Boarding Soon"},
            {"最后召集","Last Call"},{"返航","Returned"},{"备降","Diverted"}
        };

        public AirportFeed()
        {



            using (var stream = typeof(AirportFeed).Assembly.GetManifestResourceStream("Pkx.Airports"))
            using (var reader = new StreamReader(stream, Encoding.UTF8))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    int tab = line.IndexOf('\t');
                    if (tab > 0)
                        englishNames[line.Substring(0, tab)] = Regex.Replace(line.Substring(tab + 1), @"\s*[（(].*?[)）]", "");
                }
            }
        }

        public static DateTime BeijingTime()
        {
            return DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(8)).DateTime;
        }

        public async Task<List<Departure>> ReadAsync(CancellationToken cancellation)
        {
            var today = await transport.FetchAsync(0, cancellation, StoreDay).ConfigureAwait(false);
            if (today.Date != BeijingTime().Date) today = await transport.FetchAsync(0, cancellation, StoreDay).ConfigureAwait(false);
            StoreDay(today);
            var result = CurrentFlights();
            if (result.Count == 0) throw new InvalidDataException("官网未返回可显示的出港航班。");
            // Tomorrow/yesterday is supplemental. Never delay a usable today's board for it.
            lock (dayLock)
                if (adjacentWork == null || adjacentWork.IsCompleted)
                    adjacentWork = Task.Run((Func<Task>)RefreshAdjacentAsync);
            return result;
        }

        private void StoreDay(PekFlightNetwork.FlightDay day)
        {
            PekFlightNetwork.FlightDay previous;
            lock(dayLock)days.TryGetValue(day.Date,out previous);
            if(!day.Complete && previous!=null && day.SlotMask!=0)
            {
                var serializer=new JavaScriptSerializer{MaxJsonLength=20000000};
                var old=serializer.Deserialize<PekResponse>(previous.Json);
                var fresh=serializer.Deserialize<PekResponse>(day.Json);
                var retained=(old.data??new PekFlight[0]).Where(r=>r!=null && Time(r.plan_dep_time).HasValue && (day.SlotMask & (1<<(Time(r.plan_dep_time).Value.Hour/2)))==0);
                day=new PekFlightNetwork.FlightDay{Date=day.Date,FetchedUtc=day.FetchedUtc,SlotMask=previous.SlotMask|day.SlotMask,Complete=false,
                    Json=serializer.Serialize(new PekResponse{error_no="0",data=retained.Concat(fresh.data??new PekFlight[0]).ToArray()})};
            }
            lock(dayLock){days[day.Date]=day;revision++;}
        }
        private async Task RefreshAdjacentAsync()
        {
            // Always include tomorrow, also after midnight. Yesterday supplies delayed carry-over flights.
            foreach(int offset in new[]{1,-1})
            try
            {
                stopping.Token.ThrowIfCancellationRequested();
                lock(dayLock)
                {
                    PekFlightNetwork.FlightDay previous;
                    if(days.TryGetValue(BeijingTime().Date.AddDays(offset),out previous) && previous.Complete && previous.FetchedUtc>DateTime.UtcNow.AddMinutes(offset==1?-5:-10))continue;
                }
                var day=await transport.FetchAsync(offset,stopping.Token,StoreDay).ConfigureAwait(false);
                StoreDay(day);
            }
            catch(OperationCanceledException){if(stopping.IsCancellationRequested)return;}
            catch(IOException){}
            catch(HttpRequestException){}
        }
        private sealed class ParsedSnapshot
        {
            internal int Revision;
            internal List<Departure> Flights;
        }

        private ParsedSnapshot ParseCurrentFlights()
        {
            // Serialise parsing on a worker, never while holding the publication lock.
            lock (parseLock)
            {
                PekFlightNetwork.FlightDay[] snapshot;
                int snapshotRevision;
                DateTime today = BeijingTime().Date;
                lock (dayLock)
                {
                    snapshot = days.Values.Where(d => d.Date >= today.AddDays(-1) && d.Date <= today.AddDays(1)).ToArray();
                    snapshotRevision = revision;
                    foreach (var old in days.Keys.Where(date => date < today.AddDays(-1) || date > today.AddDays(1)).ToArray()) days.Remove(old);
                }
                var rows = new List<PekFlight>();
                foreach (var day in snapshot)
                {
                    stopping.Token.ThrowIfCancellationRequested();
                    var response = new JavaScriptSerializer { MaxJsonLength = 20000000 }.Deserialize<PekResponse>(day.Json);
                    if (response != null && response.data != null) rows.AddRange(response.data);
                }
                return new ParsedSnapshot { Revision = snapshotRevision, Flights = Parse(rows) };
            }
        }

        private List<Departure> CurrentFlights()
        {
            var parsed = ParseCurrentFlights();
            lock (dayLock) appliedRevision = Math.Max(appliedRevision, parsed.Revision);
            return parsed.Flights;
        }

        internal bool TryGetSupplement(out List<Departure> updated)
        {
            updated = null;
            Task<ParsedSnapshot> ready;
            lock (dayLock)
            {
                ready = supplementWork;
                if (ready == null)
                {
                    if (revision != appliedRevision && !stopping.IsCancellationRequested)
                        supplementWork = Task.Run((Func<ParsedSnapshot>)ParseCurrentFlights, stopping.Token);
                    return false;
                }
                if (!ready.IsCompleted) return false;
                supplementWork = null;
            }
            ParsedSnapshot result;
            try { result = ready.GetAwaiter().GetResult(); }
            catch (OperationCanceledException) { return false; }
            catch (Exception error)
            {
                Task.Run(() => RecordFailure(error));
                return false;
            }
            lock (dayLock)
            {
                // A direct refresh may already have delivered a newer snapshot.
                if (result.Revision <= appliedRevision) return false;
                appliedRevision = result.Revision;
            }
            updated = result.Flights;
            return true;
        }

        internal bool TryLoadCached(out List<Departure> cached, out DateTimeOffset fetched)
        {
            cached = null; fetched = DateTimeOffset.MinValue;
            DateTime today = BeijingTime().Date;
            var loaded=new List<PekFlightNetwork.FlightDay>();
            foreach(int offset in new[]{0,1,-1}){var entry=transport.Cached(today.AddDays(offset));if(entry!=null)loaded.Add(entry);}
            if(loaded.Count==0)return false;
            lock(dayLock){foreach(var entry in loaded)days[entry.Date]=entry;revision++;}
            var day=loaded.FirstOrDefault(d=>d.Date==today)??loaded.OrderByDescending(d=>d.FetchedUtc).First();
            try { cached = CurrentFlights(); }
            catch (ArgumentException) { return false; }
            catch (InvalidOperationException) { return false; }
            fetched = new DateTimeOffset(day.FetchedUtc, TimeSpan.Zero);
            return cached.Count > 0;
        }

        internal void RecordFailure(Exception error) { transport.Log("UI refresh failed: " + error.ToString()); }
        internal List<Departure> Parse(IEnumerable<PekFlight> rows)
        {
            var result = new List<Departure>();
            foreach (var group in CompleteFlightGroups(rows.Where(r => r != null && r.dep_terminal == "T2")))
            {
                PekFlight first = group.OrderByDescending(r => FlightPath(r).Length).ThenBy(r => string.IsNullOrEmpty(r.main_flight_no) ? 0 : 1).First();
                var codes = new List<FlightCode>();
                string operating = OperatingNumber(first);
                AddCode(codes, operating, string.IsNullOrEmpty(first.main_flight_no) ? first.airline : first.main_airline);
                foreach (PekFlight record in group)
                    AddCode(codes, record.flight_no, record.airline);
                if (codes.Count == 0)
                    continue;
                DateTime scheduled = Time(first.plan_dep_time).Value;
                DateTime? estimated = Time(first.estimate_dep_time, scheduled), actual = Time(first.actual_dep_time, scheduled);
                string status = Clean(first.flight_status_desc);
                if (status == "计划") status = "";
                string english;
                if (!StatusNames.TryGetValue(status, out english))
                    english = Regex.IsMatch(status, "[一-龥]") ? "" : status;
                string statusKey = StatusKey(status);
                bool estimateStatus = status.StartsWith("预计", StringComparison.Ordinal);
                if (estimateStatus && !estimated.HasValue)
                {
                    Match time = Regex.Match(status, @"\b\d{1,2}:\d{2}\b");
                    if (time.Success)
                        estimated = Time(time.Value, scheduled);
                }
                if (estimateStatus || (status.Length == 0 && estimated.HasValue && estimated.Value != scheduled))
                {
                    statusKey = estimated.HasValue ? "estimated" : "pending";
                    string suffix = estimated.HasValue ? " " + estimated.Value.ToString("HH:mm", CultureInfo.InvariantCulture) : "";
                    status = DestinationNames.Status("zh", statusKey) + suffix;
                    english = DestinationNames.Status("en", statusKey) + suffix;
                }
                DestinationName city = DestinationNames.For(first.arr_airport,
                    Clean(first.arr_city_name).Length > 0 ? first.arr_city_name : first.arr_airport_short_name,
                    EnglishName(first.arr_airport, first.arr_airport_third_lang_name));
                string destination = city.Chinese;
                string englishDestination = city.English;
                string nativeDestination = city.Native;
                PekRoute[] route = first.route_list ?? new PekRoute[0];
                var stops = route.Where(r => r != null && r.airport != "PEK" && r.airport != first.arr_airport).ToArray();
                if (stops.Length > 0)
                {
                    var names = stops.Select(s => DestinationNames.For(s.airport,
                        Clean(s.city_name).Length > 0 ? s.city_name : s.airport_short_name, EnglishName(s.airport, s.airport_third_lang_name))).ToArray();
                    destination += " / " + string.Join(" / ", names.Select(s => s.Chinese));
                    englishDestination += " / " + string.Join(" / ", names.Select(s => s.English));
                    nativeDestination += " / " + string.Join(" / ", names.Select(s => s.Native));
                }
                string gate = string.Join("/", (first.gate_data_list ?? new PekGate[0]).Where(g => g != null).Select(g => Clean(g.gate_no)).Where(s => s.Length > 0).Distinct());
                result.Add(new Departure
                {
                    Scheduled = scheduled, RelevantUntil = actual ?? estimated ?? scheduled, Codes = codes.ToArray(),
                    International = first.flight_line != "D" || new[]{"HKG","MFM","TPE","TSA","KHH"}.Contains(first.arr_airport),
                    Destination = destination, EnglishDestination = englishDestination, Gate = gate,
                    NativeDestination = nativeDestination, Locale = city.Locale, StatusKey = statusKey,
                    EstimatedTime = estimated.HasValue ? estimated.Value.ToString("HH:mm", CultureInfo.InvariantCulture) : "",
                    Distance = GateDistances.For(gate), Status = status, EnglishStatus = english,
                    DelayReason = ""
                });
            }
            return result.OrderBy(r => r.Scheduled).ThenBy(r => r.Codes[0].Number).ToList();
        }

        private sealed class RouteGroup
        {
            public List<PekFlight> Records;
            public string[] Path;
        }

        // The feed lists a through flight once for each sellable destination.
        // Combine only proven prefix routes; unrelated destinations remain separate.
        private static IEnumerable<List<PekFlight>> CompleteFlightGroups(IEnumerable<PekFlight> rows)
        {
            foreach (var departure in rows.Where(r => r != null && r.dep_airport == "PEK" && r.flight_mvin == "D" &&
                Time(r.plan_dep_time).HasValue).GroupBy(r => new { Scheduled = Time(r.plan_dep_time).Value,
                    Number = OperatingNumber(r), r.dep_airport, r.dep_terminal }))
            {
                var routes = departure.GroupBy(r => Clean(r.arr_airport)).Select(g => new RouteGroup
                {
                    Records = g.OrderByDescending(r => FlightPath(r).Length)
                        .ThenBy(r => string.IsNullOrEmpty(r.main_flight_no) ? 0 : 1).ToList(),
                    Path = g.Select(FlightPath).OrderByDescending(p => p.Length).First()
                }).ToList();
                foreach (RouteGroup full in routes.Where(shorter => !routes.Any(longer => IsRoutePrefix(shorter.Path, longer.Path))))
                {
                    var records = new List<PekFlight>(full.Records);
                    foreach (RouteGroup stop in routes.Where(shorter => IsRoutePrefix(shorter.Path, full.Path)))
                        records.AddRange(stop.Records);
                    yield return records;
                }
            }
        }

        private static string[] FlightPath(PekFlight record)
        {
            var path = (record.route_list ?? new PekRoute[0]).Where(r => r != null)
                .Select(r => Clean(r.airport).ToUpperInvariant()).Where(code => code.Length > 0).ToList();
            string origin = Clean(record.dep_airport).ToUpperInvariant(), destination = Clean(record.arr_airport).ToUpperInvariant();
            if (path.Count == 0 || path[0] != origin) path.Insert(0, origin);
            int end = path.LastIndexOf(destination);
            if (end >= 0) path = path.Take(end + 1).ToList();
            else path.Add(destination);
            return path.ToArray();
        }

        private static bool IsRoutePrefix(string[] shorter, string[] longer)
        {
            return shorter.Length < longer.Length && shorter.SequenceEqual(longer.Take(shorter.Length));
        }
        private static void AddCode(List<FlightCode> codes, string number, string airline)
        {
            number = Clean(number).Replace(" ", "");
            if (number.Length >= 3 && !codes.Any(c => c.Number == number))
                codes.Add(new FlightCode { Number = number, Airline = string.IsNullOrEmpty(airline) ? number.Substring(0, 2) : airline });
        }

        private static string OperatingNumber(PekFlight r) { return Clean(string.IsNullOrEmpty(r.main_flight_no) ? r.flight_no : r.main_flight_no); }
        private static string Clean(string s) { return string.IsNullOrWhiteSpace(s) ? "" : s.Trim(); }
        private static DateTime? Time(string s, DateTime? reference = null)
        {
            DateTime time;
            if (string.IsNullOrWhiteSpace(s))
                return null;
            if (reference.HasValue && DateTime.TryParseExact(s.Trim(), new[]{"HH:mm","HH:mm:ss"}, CultureInfo.InvariantCulture, DateTimeStyles.None, out time))
                return reference.Value.Date.Add(time.TimeOfDay);
            return DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out time) ? (DateTime?)time : null;
        }
        private static string StatusKey(string status)
        {
            switch (status)
            {
                case "已起飞": return "departed";
                case "取消": return "cancelled";
                case "正在登机": return "boarding";
                case "立即登机": return "boardnow";
                case "登机口关闭": return "closed";
                case "登机口变更": return "gatechanged";
                case "延误登机": return "boardingdelayed";
                case "延误": return "delayed";
                case "预备登机": return "soon";
                case "最后召集": return "lastcall";
                case "返航": return "returned";
                case "备降": return "diverted";
                default: return "";
            }
        }
        private string EnglishName(string code, string fallback)
        {
            string name;
            return englishNames.TryGetValue(code ?? "", out name) ? name : Clean(fallback).Length > 0 ? fallback : code;
        }
        public static string EnglishDelayReason(string reason) { return "Delayed"; }
        public void Dispose() { stopping.Cancel(); transport.Dispose(); }
    }

    internal sealed class PekResponse { public string error_no { get; set; } public PekFlight[] data { get; set; } }
    internal sealed class PekFlight
    {
        public string flight_no { get; set; } public string airline { get; set; }
        public string main_flight_no { get; set; } public string main_airline { get; set; }
        public string dep_terminal { get; set; } public string dep_airport { get; set; }
        public string flight_mvin { get; set; } public string flight_line { get; set; }
        public string arr_airport { get; set; } public string arr_city_name { get; set; }
        public string arr_airport_short_name { get; set; } public string arr_airport_third_lang_name { get; set; }
        public string plan_dep_time { get; set; } public string estimate_dep_time { get; set; }
        public string actual_dep_time { get; set; } public string flight_status_desc { get; set; }
        public PekGate[] gate_data_list { get; set; } public PekRoute[] route_list { get; set; }
    }
    internal sealed class PekGate { public string gate_no { get; set; } }
    internal sealed class PekRoute
    {
        public string airport { get; set; } public string airport_short_name { get; set; }
        public string city_name { get; set; }
        public string airport_third_lang_name { get; set; }
    }
}
