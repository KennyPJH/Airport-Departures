using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using PkxDepartures;

namespace ChnDepartures
{
    internal sealed class FeedAirport
    {
        internal readonly string Id, Label;
        internal readonly KeyValuePair<string, FlapSource>[] Terminals;
        internal bool HasCategories { get { return Id == "PEK" || Id == "PKX" || Id == "CAN" || Id == "XMN" || Id == "HND"; } }

        internal FeedAirport(string id, string label, params KeyValuePair<string, FlapSource>[] terminals)
        {
            Id = id;
            Label = label;
            Terminals = terminals;
        }
    }

    internal sealed class IntegratedFeeds : IDisposable
    {
        internal readonly ItamiSources Fids = new ItamiSources();
        internal readonly FeedAirport[] Airports;
        private readonly Dictionary<string, IDisposable> native = new Dictionary<string, IDisposable>();

        internal IntegratedFeeds(bool testing = false)
        {
            // Offline checks use the same airport IDs and selectors as the live application.
            string xiamen = testing ? "XMN-demo" : "XMN";
            string itami = testing ? "ITM-demo" : "ITM";
            Airports = new[]
            {
                WithAllTerminals("PEK", "北京 · 首都机场", Entry("T3", Native("PEK_T3", "PEK", "T3")), Entry("T2", Native("PEK_T2", "PEK", "T2"))),
                new FeedAirport("PKX", "北京 · 大兴机场", Entry("全部", Native("PKX", "PKX", ""))),
                WithAllTerminals("CAN", "广州 · 白云机场", Terminal("T2", "CAN"), Entry("T3", Native("CAN_T3", "CAN", "T3"))),
                new FeedAirport("XMN", "厦门 · 高崎机场", Terminal("全部", xiamen), Terminal("T3", xiamen), Terminal("T4", xiamen)),
                WithAllTerminals("HKG", "香港 · 赤鱲角機場", Entry("T1", Native("HKG", "HKG", "T1"))),
                new FeedAirport("FRA", "法兰克福 · FRA", Terminal("全部", "FRA"), Terminal("T1", "FRA T1"), Terminal("T3", "FRA T3")),
                new FeedAirport("HND", "东京 · 羽田机场", Terminal("全部", "HND-all"), Terminal("T1", "HND-all"),
                    Terminal("T2", "HND-all"), Terminal("T3", "HND-all")),
                new FeedAirport("ITM", "大阪 · 伊丹机场", Terminal("全部", itami))
            };
        }

        internal static FeedAirport WithAllTerminals(string id, string label, params KeyValuePair<string, FlapSource>[] terminals)
        {
            var sources = terminals.Select(item => item.Value).ToArray();
            var all = sources[0];
            if (sources.Length > 1)
                all = new FlapSource(label, id, all.Zone.Id, async (hours, token) =>
                {
                    var rows = await Task.WhenAll(sources.Select(source => source.Read(hours, token))).ConfigureAwait(false);
                    return rows.SelectMany(list => list).GroupBy(row => new { row.Time, row.Number })
                        .Select(group => group.First()).OrderBy(row => row.Time).ToList();
                });
            return new FeedAirport(id, label, new[] { Entry("全部", all) }.Concat(terminals).ToArray());
        }

        private KeyValuePair<string, FlapSource> Terminal(string terminal, string id)
        {
            var source = Fids.Find(id);
            if (source == null) throw new InvalidOperationException("Unknown data source " + id);
            return Entry(terminal, source);
        }

        private static KeyValuePair<string, FlapSource> Entry(string terminal, FlapSource source)
        {
            return new KeyValuePair<string, FlapSource>(terminal, source);
        }

        internal FlapSource Select(FeedAirport airport, string terminal, bool? international)
        {
            var source = airport.Terminals.Single(item => item.Key == terminal).Value;
            if (!airport.HasCategories) international = null;
            if (airport.Id == "HND" && international.HasValue)
                source = Fids.Find(international.Value ? "HND-international" : "HND-domestic");
            return new FlapSource(airport.Label, source.Code, source.Zone.Id, async (hours, token) =>
            {
                var rows = await source.Read(hours, token).ConfigureAwait(false);
                if (airport.Id == "FRA") return rows;
                return rows.Where(row =>
                    (terminal == "全部" || SameTerminal(row.Terminal, terminal) ||
                        (string.IsNullOrEmpty(row.Terminal) && airport.Id == "PEK")) &&
                    (!international.HasValue || row.International == international)).ToList();
            }, source.Live, (int)source.RefreshInterval.TotalMinutes, source.Id + "/" + terminal, source.Windowed);
        }

        private static bool SameTerminal(string left, string right)
        {
            return string.Equals((left ?? "").Trim().TrimStart('T', 't'), right.TrimStart('T'), StringComparison.OrdinalIgnoreCase);
        }

        private FlapSource Native(string module, string code, string terminal)
        {
            return new FlapSource(code, code, "China Standard Time", async (hours, token) =>
            {
                IDisposable feed;
                lock (native)
                {
                    if (!native.TryGetValue(module, out feed))
                    {
                        Type type = AirportModule.AssemblyFor(module).GetTypes().Single(candidate => candidate.Name == "AirportFeed");
                        feed = (IDisposable)Activator.CreateInstance(type, true);
                        native.Add(module, feed);
                    }
                }
                var read = module == "PKX" ?
                    (Task)AirportModule.Call(feed, "ReadForWindowAsync", hours, token) :
                    (Task)AirportModule.Call(feed, "ReadAsync", token);
                await read.ConfigureAwait(false);
                var rows = (IEnumerable)read.GetType().GetProperty("Result").GetValue(read, null);
                return rows.Cast<object>().Select(row => ConvertNative(row, terminal)).Where(row => row != null).ToList();
            });
        }

        private static FlapDeparture ConvertNative(object row, string terminal)
        {
            var codes = AirportModule.Get(row, "Codes") as Array;
            var numbers = AirportModule.Get(row, "Numbers") as string[];
            if (codes != null)
                numbers = codes.Cast<object>().Select(code => Value(code, "Number")).ToArray();
            if (numbers == null || numbers.Length == 0 || string.IsNullOrWhiteSpace(numbers[0])) return null;
            var scheduled = (DateTime)AirportModule.Get(row, "Scheduled");
            var latest = (DateTime?)AirportModule.Get(row, "RelevantUntil");
            DateTimeOffset? revised = latest.HasValue && latest.Value > scheduled ? ItamiSources.ChinaTime(latest.Value) : (DateTimeOffset?)null;
            var result = ItamiSources.Make(numbers[0], codes == null ? null : Value(codes.GetValue(0), "Airline"),
                ItamiSources.ChinaTime(scheduled), Value(row, "Destination"),
                Value(row, "EnglishDestination"), revised, Value(row, "Status"), Value(row, "EnglishStatus"), Value(row, "Gate"));
            result.Terminal = terminal;
            result.International = (bool?)AirportModule.Get(row, "International") ?? (terminal == "T1" ? (bool?)true : null);
            result.SharedNumbers = numbers.Skip(1).ToArray();
            result.BoardingTime = Value(row, "BoardingTime");
            result.Original = row;
            return result;
        }

        internal static string Value(object row, string field)
        {
            return Convert.ToString(AirportModule.Get(row, field), CultureInfo.InvariantCulture) ?? "";
        }

        public void Dispose()
        {
            Fids.Dispose();
            lock (native) foreach (var feed in native.Values) feed.Dispose();
        }
    }

    internal static class LegacyFlightAdapter
    {
        private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic;

        internal static void Bind(AirportModule module, FlapSource source, int hours, bool? rendererInternational)
        {
            object target = module.Id == "XMN" ? (object)module.Board : module.Window;
            AirportModule.Set(target, "integratedAllFlights", !rendererInternational.HasValue);
            AirportModule.Set(module.Board, "integratedAllFlights", !rendererInternational.HasValue);
            var read = target.GetType().GetField("integratedRead", Fields);
            Type resultType = read.FieldType.GetGenericArguments()[1].GetGenericArguments()[0];
            DateTime? sampleTime = null;
            Func<DateTime> clock = () => sampleTime ?? source.LocalTime(DateTimeOffset.UtcNow).DateTime;
            target.GetType().GetField("integratedClock", Fields).SetValue(target, clock);
            read.SetValue(target, typeof(LegacyFlightAdapter).GetMethod("Reader", BindingFlags.Static | BindingFlags.NonPublic)
                .MakeGenericMethod(resultType).Invoke(null, new object[] { source, hours, rendererInternational, clock,
                    new Action<DateTime>(time => sampleTime = time) }));
        }

        private static Func<CancellationToken, Task<T>> Reader<T>(FlapSource source, int hours,
            bool? rendererInternational, Func<DateTime> clock, Action<DateTime> setSampleTime)
        {
            return async token =>
            {
                var rows = await source.Read(hours, token);
                token.ThrowIfCancellationRequested();
                if (!source.Live && rows.Count > 0)
                    setSampleTime(source.LocalTime(rows.Min(row => row.Time)).DateTime);
                bool tomorrow;
                var selected = ItamiSources.SelectWindow(source, rows, hours, out tomorrow, true);
                Type result = typeof(T);
                bool xmn = result.Name == "XmnSnapshot";
                var output = Activator.CreateInstance(result, true);
                var list = xmn ? (IList)AirportModule.Get(output, "Flights") : (IList)output;
                Type type = list.GetType().GetGenericArguments()[0];
                DateTime anchor = clock();
                if (xmn) AirportModule.Set(output, "Published", selected.Select(row => row.Published).Min() ?? anchor);
                foreach (var row in selected)
                    list.Add(ConvertRow(row, type, source, rendererInternational, xmn));
                return (T)output;
            };
        }

        private static object ConvertRow(FlapDeparture row, Type type, FlapSource source, bool? international, bool xmn)
        {
            DateTime scheduled = source.LocalTime(row.Time).DateTime;
            var flight = Activator.CreateInstance(type, true);
            var shares = ItamiSources.Codeshares(row);
            string status = row.Revised == "欠航" ? "取消" : row.Remarks;
            string statusEnglish = row.Revised == "欠航" ? "Cancelled" : row.RemarksEnglish;
            if (row.Original != null && row.Original.GetType() == type)
                foreach (var field in type.GetFields()) field.SetValue(flight, field.GetValue(row.Original));
            AirportModule.Set(flight, "International", xmn ? row.International : (bool?)(international ?? row.International ?? false));
            AirportModule.Set(flight, "Destination", row.XmnFlight != null && xmn ? row.XmnFlight.Destination : row.Destination);
            AirportModule.Set(flight, "EnglishDestination", string.IsNullOrEmpty(row.English) ? row.Destination : row.English);
            // PEK T3's own feed already supplies the third-language name and locale.
            if (type.Namespace != "PekDepartures" || row.Original == null || row.Original.GetType() != type)
            {
                AirportModule.Set(flight, "NativeDestination", row.CanFlight == null ? row.Destination : row.CanFlight.NativeDestination);
                AirportModule.Set(flight, "Locale", row.CanFlight == null ? "" : row.CanFlight.Locale);
            }
            AirportModule.Set(flight, "Gate", row.Gate);
            AirportModule.Set(flight, "Status", status);
            AirportModule.Set(flight, "EnglishStatus", statusEnglish);
            if (xmn)
            {
                AirportModule.Set(flight, "Number", row.Number);
                AirportModule.Set(flight, "IntegratedEnglish", string.IsNullOrEmpty(row.English) ? row.Destination : row.English);
                AirportModule.Set(flight, "IntegratedStatus", statusEnglish);
                AirportModule.Set(flight, "SharedNumbers", shares);
                AirportModule.Set(flight, "Terminal", row.Terminal);
                AirportModule.Set(flight, "PlannedAt", scheduled);
                AirportModule.Set(flight, "Planned", scheduled.TimeOfDay);
                if (row.XmnFlight != null)
                {
                    AirportModule.Set(flight, "Via", row.XmnFlight.Via);
                    AirportModule.Set(flight, "ViaCode", row.XmnFlight.ViaCode);
                    AirportModule.Set(flight, "DestinationCode", row.XmnFlight.DestinationCode);
                    AirportModule.Set(flight, "ActualDepartureAt", row.XmnFlight.ActualDepartureAt);
                }
                else AirportModule.Set(flight, "DestinationCode", row.English);
                return flight;
            }
            AirportModule.Set(flight, "Scheduled", scheduled);
            AirportModule.Set(flight, "RelevantUntil", source.LocalTime(row.WindowTime).DateTime);
            AirportModule.Set(flight, "EstimatedTime", row.Estimate.HasValue ? source.LocalTime(row.Estimate.Value).ToString("HH:mm", CultureInfo.InvariantCulture) : "");
            AirportModule.Set(flight, "BoardingTime", row.CanFlight != null ? row.CanFlight.BoardingTime :
                row.XmnFlight != null ? XmnFlight.FormatTime(row.XmnFlight.Boarding) : row.BoardingTime ?? "");
            AirportModule.Set(flight, "StatusKey", DestinationLanguages.StatusKey(status));
            if (row.Original == null || row.Original.GetType() != type)
                AirportModule.Set(flight, "DelayReason", "");
            var numbers = new[] { row.Number }.Concat(shares).ToArray();
            AirportModule.Set(flight, "Numbers", numbers);
            var codes = type.GetField("Codes");
            if (codes != null)
            {
                Type codeType = codes.FieldType.GetElementType();
                var items = Array.CreateInstance(codeType, numbers.Length);
                for (int index = 0; index < numbers.Length; index++)
                {
                    var code = Activator.CreateInstance(codeType, true);
                    AirportModule.Set(code, "Number", numbers[index]);
                    AirportModule.Set(code, "Airline", index == 0 ? row.Airline : numbers[index].Substring(0, Math.Min(2, numbers[index].Length)));
                    items.SetValue(code, index);
                }
                codes.SetValue(flight, items);
            }
            return flight;
        }
    }
}
