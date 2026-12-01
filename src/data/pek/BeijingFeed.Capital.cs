using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using PekFlightNetwork;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace PkxDepartures
{
    internal sealed partial class BeijingFeed
    {
        internal async Task<List<FlapDeparture>> ReadCapitalAsync(string terminal, int hours, CancellationToken token)
        {
            var now = ItamiSources.ChinaTime(AirportFeed.BeijingTime());
            var end = now.AddHours(hours);
            int firstSlot = Math.Max(0, now.Hour / 2 - 1);
            int lastSlot = end.Date == now.Date ? end.Hour / 2 : 11;
            var initial = Enumerable.Range(firstSlot, lastSlot - firstSlot + 1)
                .Select(slot => ReadCapitalSlotAsync(terminal, now.Date, 0, slot, token));
            var flights = (await Task.WhenAll(initial).ConfigureAwait(false)).SelectMany(rows => rows).ToList();
            bool hasToday = ItamiSources.HasToday(flights, now);
            for (int slot = lastSlot + 1; !hasToday && slot < 12; slot++)
            {
                var later = await ReadCapitalSlotAsync(terminal, now.Date, 0, slot, token).ConfigureAwait(false);
                flights.AddRange(later);
                hasToday = ItamiSources.HasToday(later, now);
            }
            if (!hasToday || end.Date > now.Date)
            {
                var tomorrow = now.Date.AddDays(1);
                DateTime? limit = hasToday ? end.DateTime : (DateTime?)null;
                for (int slot = 0; slot < 12 && tomorrow.AddHours(2 * slot) < (limit ?? tomorrow.AddDays(1)); slot++)
                {
                    var later = await ReadCapitalSlotAsync(terminal, tomorrow, 1, slot, token).ConfigureAwait(false);
                    flights.AddRange(later);
                    if (!limit.HasValue && later.Count > 0) limit = later.Min(f => f.WindowTime).DateTime.AddHours(hours);
                }
            }
            return flights;
        }

        private async Task<List<FlapDeparture>> ReadCapitalSlotAsync(string terminal, DateTime date, int day, int slot, CancellationToken token)
        {
            string json = await FetchAsync(() => CapitalFlightApi.CreateRequest(day, slot), token).ConfigureAwait(false);
            return ParseCapital(json, terminal, date);
        }

        internal static List<FlapDeparture> ParseCapital(string json, string terminal, DateTime date)
        {
            var serializer = new JavaScriptSerializer { MaxJsonLength = 12000000 };
            PekResponse reply;
            try { reply = serializer.Deserialize<PekResponse>(json); }
            catch (ArgumentException ex) { throw new InvalidDataException("首都机场返回的航班格式异常", ex); }
            if (reply == null || reply.error_no != "0")
                throw new InvalidDataException("首都机场未返回可用的出港列表");
            var result = new List<FlapDeparture>();
            foreach (var item in reply.data ?? new PekFlight[0])
            {
                DateTime planned, estimated;
                if (!DateTime.TryParseExact(item.plan_dep_time, "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out planned) || planned.Date != date)
                    throw new InvalidDataException("首都机场返回了错误日期的航班");
                if (item.dep_airport != "PEK" || item.dep_terminal != terminal ||
                    !string.IsNullOrEmpty(item.main_flight_no) || !string.IsNullOrWhiteSpace(item.actual_dep_time) ||
                    item.flight_status == "DPT" || DestinationLanguages.StatusKey(item.flight_status_desc) == "departed" ||
                    string.IsNullOrWhiteSpace(item.flight_no)) continue;
                bool hasEstimate = DateTime.TryParseExact(item.estimate_dep_time, "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out estimated) && estimated != planned;
                string local = item.arr_airport_short_name ?? item.arr_city_name ?? item.arr_airport;
                string english = XmnDisplayData.EnglishPlace(local, item.arr_airport);
                if (english == local && !string.IsNullOrWhiteSpace(item.arr_airport_third_lang_name))
                    english = item.arr_airport_third_lang_name;
                string status = item.flight_status == "CAN" ? "取消" : (item.flight_status_desc ?? "").Trim();
                if (status == "计划" || status == "预计") status = "";
                string statusEnglish = status == "立即登机" ? "Final Call" :
                    status == "登机口关闭" ? "Gate Closed" :
                    status == "延误登机" ? "Boarding Delayed" :
                    status == "航班延误" ? "Delayed" : XmnDisplayData.EnglishStatus(status);
                // PEK can publish a later departure estimate under 预计 or an operational status.
                var flight = ItamiSources.Make(item.flight_no, item.airline, ItamiSources.ChinaTime(planned), local, english,
                    hasEstimate ? (DateTimeOffset?)ItamiSources.ChinaTime(estimated) : null, status, statusEnglish,
                    item.gate_data_list == null ? "" : string.Join("/", item.gate_data_list
                        .Select(g => g.gate_no).Where(g => !string.IsNullOrEmpty(g)).Distinct()),
                    confirmedRevision: hasEstimate && estimated > planned);
                if (!string.IsNullOrWhiteSpace(item.arr_airport))
                    flight.CapitalServiceKey = item.flight_no.Trim().ToUpperInvariant() + "/" + item.arr_airport.Trim().ToUpperInvariant();
                result.Add(flight);
            }
            return result;
        }
    }
}
