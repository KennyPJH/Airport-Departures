using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace PkxDepartures
{
    internal sealed class BeijingFeed : IDisposable
    {
        private const string CapitalEndpoint = "https://www.bcia.com.cn/bcia/flight/coloudflightlist";
        private const string DaxingEndpoint = "https://wechat.bdia.com.cn/service/flt/getSecreenFlight" +
            "?language=CN&source=SERVICE&openId=null&userCode=&pid=null";
        private const string DaxingTimeFormat = "yyyy-MM-dd HH:mm:ss";
        private const int DaxingPageSize = 1000;
        private readonly HttpClient client = new HttpClient(new HttpClientHandler
        {
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
        }) { Timeout = TimeSpan.FromSeconds(18) };
        public BeijingFeed()
        {
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0");
        }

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
            string json = await FetchAsync(() =>
            {
                var request = new HttpRequestMessage(HttpMethod.Post, CapitalEndpoint);
                request.Headers.Referrer = new Uri("https://www.bcia.com.cn/hbsk.html");
                request.Headers.Add("X-Requested-With", "XMLHttpRequest");
                request.Content = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    { "direction", "0" }, { "con", "" }, { "date", day.ToString(CultureInfo.InvariantCulture) },
                    { "time", slot.ToString(CultureInfo.InvariantCulture) }
                });
                return request;
            }, token).ConfigureAwait(false);
            return ParseCapital(json, terminal, date);
        }

        internal static List<FlapDeparture> ParseCapital(string json, string terminal, DateTime date)
        {
            var serializer = new JavaScriptSerializer { MaxJsonLength = 12000000 };
            CapitalReply reply;
            try { reply = serializer.Deserialize<CapitalReply>(json); }
            catch (ArgumentException ex) { throw new InvalidDataException("首都机场返回的航班格式异常", ex); }
            if (reply == null || reply.error_no != 0)
                throw new InvalidDataException("首都机场未返回可用的出港列表");
            var result = new List<FlapDeparture>();
            foreach (var item in reply.data ?? new CapitalFlight[0])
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
                string english = XmnBoard.EnglishPlace(local, item.arr_airport);
                if (english == local && !string.IsNullOrWhiteSpace(item.arr_airport_third_lang_name))
                    english = item.arr_airport_third_lang_name;
                string status = item.flight_status == "CAN" ? "取消" : (item.flight_status_desc ?? "").Trim();
                if (status == "计划" || status == "预计") status = "";
                string statusEnglish = status == "立即登机" ? "Final Call" :
                    status == "登机口关闭" ? "Gate Closed" :
                    status == "延误登机" ? "Boarding Delayed" :
                    status == "航班延误" ? "Delayed" : XmnBoard.EnglishStatus(status);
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

        internal async Task<List<FlapDeparture>> ReadDaxingAsync(int hours, CancellationToken token)
        {
            var now = ItamiSources.ChinaTime(AirportFeed.BeijingTime());
            var flights = await ReadDaxingDayAsync(now.Date, token).ConfigureAwait(false);
            if (!ItamiSources.HasToday(flights, now) || now.AddHours(hours).Date > now.Date)
                flights.AddRange(await ReadDaxingDayAsync(now.Date.AddDays(1), token).ConfigureAwait(false));
            return flights;
        }

        private async Task<List<FlapDeparture>> ReadDaxingDayAsync(DateTime date, CancellationToken token)
        {
            var serializer = new JavaScriptSerializer { MaxJsonLength = 12000000 };
            string day = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            var flights = new List<FlapDeparture>();
            for (int page = 1; page <= 10; page++)
            {
                string body = serializer.Serialize(new
                {
                    aord = "D", queryDate = day, airlineCode = "", beginTime = day + " 00:00:00",
                    endTime = day + " 23:59:59", pageNo = page, domint = "", status = "", pageSize = DaxingPageSize
                });
                string json = await FetchAsync(() =>
                {
                    var request = new HttpRequestMessage(HttpMethod.Post, DaxingEndpoint);
                    request.Headers.Referrer = new Uri("https://wechat.bdia.com.cn/flightShow");
                    request.Headers.Add("source", "SERVICE");
                    request.Content = new StringContent(body, Encoding.UTF8, "application/json");
                    return request;
                }, token).ConfigureAwait(false);
                DaxingReply reply;
                try { reply = serializer.Deserialize<DaxingReply>(json); }
                catch (ArgumentException ex) { throw new InvalidDataException("大兴机场返回的航班格式异常", ex); }
                if (reply == null || reply.code != "0" || reply.data == null || reply.data.pageList == null)
                    throw new InvalidDataException("大兴机场未返回可用的出港列表");
                var data = reply.data;
                if (data.pageNo != page || data.pageSize <= 0 || data.totalCount < 0 ||
                    data.pageList.Length != Math.Min(data.pageSize, Math.Max(0, data.totalCount - (page - 1) * data.pageSize)))
                    throw new InvalidDataException("大兴机场出港列表的分页信息异常");
                foreach (var item in data.pageList)
                {
                    var flight = MapDaxing(item, date);
                    if (flight != null) flights.Add(flight);
                }
                if (page * data.pageSize >= data.totalCount) return flights;
            }
            throw new InvalidDataException("大兴机场出港列表超过分页上限");
        }

        private async Task<string> FetchAsync(Func<HttpRequestMessage> createRequest, CancellationToken token)
        {
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    using (var request = createRequest())
                    using (var response = await client.SendAsync(request, token).ConfigureAwait(false))
                    {
                        if (attempt == 0 && (int)response.StatusCode >= 500)
                        {
                            await Task.Delay(400, token).ConfigureAwait(false);
                            continue;
                        }
                        response.EnsureSuccessStatusCode();
                        return await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    }
                }
                catch (OperationCanceledException error)
                {
                    token.ThrowIfCancellationRequested();
                    if (attempt > 0) throw new IOException("北京机场航班查询超时", error);
                }
                catch (HttpRequestException error)
                {
                    token.ThrowIfCancellationRequested();
                    if (attempt > 0 || error.InnerException == null) throw;
                }
                await Task.Delay(400, token).ConfigureAwait(false);
            }
        }

        private static FlapDeparture MapDaxing(DaxingFlight item, DateTime date)
        {
            if (item.orig != "PKX" || item.aord != "D" || string.IsNullOrWhiteSpace(item.fltNo) ||
                !string.IsNullOrWhiteSpace(item.depActTime) || item.status == "起飞" || item.status == "已起飞")
                return null;
            DateTime planned, estimated;
            if (!DateTime.TryParseExact(item.depSchTime, DaxingTimeFormat, CultureInfo.InvariantCulture,
                DateTimeStyles.None, out planned) || planned.Date != date)
                throw new InvalidDataException("大兴机场返回了错误日期的航班");
            bool hasEstimate = DateTime.TryParseExact(item.depEstTime, DaxingTimeFormat, CultureInfo.InvariantCulture,
                DateTimeStyles.None, out estimated) && estimated != planned;
            string local = item.arrAirportName ?? item.arrAirportCity ?? item.dest;
            string english = XmnBoard.EnglishPlace(local, item.dest);
            string status = item.status == "计划" || item.status == "预计" ? "" : item.status ?? "";
            string statusEnglish = status == "开始登机" ? "Boarding" :
                status == "结束登机" || status == "登机口关闭" ? "Gate Closed" : XmnBoard.EnglishStatus(status);
            return ItamiSources.Make(item.fltNo, item.iata, ItamiSources.ChinaTime(planned), local, english,
                hasEstimate ? (DateTimeOffset?)ItamiSources.ChinaTime(estimated) : null, status, statusEnglish, item.gateDisp);
        }

        public void Dispose() { client.Dispose(); }

        private sealed class CapitalReply
        {
            public int? error_no { get; set; }
            public CapitalFlight[] data { get; set; }
        }

        private sealed class CapitalFlight
        {
            public string airline { get; set; }
            public string flight_no { get; set; }
            public string main_flight_no { get; set; }
            public string dep_airport { get; set; }
            public string dep_terminal { get; set; }
            public string arr_airport { get; set; }
            public string arr_city_name { get; set; }
            public string arr_airport_short_name { get; set; }
            public string arr_airport_third_lang_name { get; set; }
            public string plan_dep_time { get; set; }
            public string estimate_dep_time { get; set; }
            public string actual_dep_time { get; set; }
            public string flight_status { get; set; }
            public string flight_status_desc { get; set; }
            public Gate[] gate_data_list { get; set; }
        }

        private sealed class Gate { public string gate_no { get; set; } }

        private sealed class DaxingReply
        {
            public string code { get; set; }
            public DaxingPage data { get; set; }
        }

        private sealed class DaxingPage
        {
            public int pageNo { get; set; }
            public int pageSize { get; set; }
            public int totalCount { get; set; }
            public DaxingFlight[] pageList { get; set; }
        }

        private sealed class DaxingFlight
        {
            public string aord { get; set; }
            public string orig { get; set; }
            public string dest { get; set; }
            public string arrAirportName { get; set; }
            public string arrAirportCity { get; set; }
            public string iata { get; set; }
            public string fltNo { get; set; }
            public string depSchTime { get; set; }
            public string depEstTime { get; set; }
            public string depActTime { get; set; }
            public string status { get; set; }
            public string gateDisp { get; set; }
        }
    }
}
