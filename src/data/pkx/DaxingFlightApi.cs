using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace DaxingFlightNetwork
{
    internal static class DaxingFlightApi
    {
        private const string Endpoint = "https://wechat.bdia.com.cn/service/flt/getSecreenFlight" +
            "?language=CN&source=SERVICE&openId=null&userCode=&pid=null";
        internal const string TimeFormat = "yyyy-MM-dd HH:mm:ss";

        internal static async Task<List<FlightRecord>> ReadDayAsync(DateTime date,
            Func<Func<HttpRequestMessage>, CancellationToken, Task<string>> fetch, CancellationToken token)
        {
            const int requestedPageSize = 1000;
            var serializer = new JavaScriptSerializer { MaxJsonLength = 12000000 };
            string day = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            var flights = new List<FlightRecord>();
            for (int page = 1; page <= 10; page++)
            {
                string body = serializer.Serialize(new
                {
                    aord = "D", queryDate = day, airlineCode = "", beginTime = day + " 00:00:00",
                    endTime = day + " 23:59:59", pageNo = page, domint = "", status = "", pageSize = requestedPageSize
                });
                string json = await fetch(() =>
                {
                    var request = new HttpRequestMessage(HttpMethod.Post, Endpoint);
                    request.Headers.Referrer = new Uri("https://wechat.bdia.com.cn/flightShow");
                    request.Headers.Add("source", "SERVICE");
                    request.Content = new StringContent(body, Encoding.UTF8, "application/json");
                    return request;
                }, token).ConfigureAwait(false);
                FlightResponse reply;
                try { reply = serializer.Deserialize<FlightResponse>(json); }
                catch (ArgumentException ex) { throw new InvalidDataException("大兴机场返回的航班格式异常", ex); }
                if (reply == null || reply.code != "0" || reply.data == null || reply.data.pageList == null)
                    throw new InvalidDataException("大兴机场未返回可用的出港列表");
                var data = reply.data;
                if (data.pageNo != page || data.pageSize <= 0 || data.totalCount < 0 ||
                    data.pageList.Length != Math.Min(data.pageSize, Math.Max(0, data.totalCount - (page - 1) * data.pageSize)))
                    throw new InvalidDataException("大兴机场出港列表的分页信息异常");
                foreach (var row in data.pageList)
                    if (row != null && row.aord == "D" && row.orig == "PKX") flights.Add(row);
                if ((long)page * data.pageSize >= data.totalCount) return flights;
            }
            throw new InvalidDataException("大兴机场出港列表超过分页上限");
        }
    }

    internal sealed class FlightResponse
    {
        public string code { get; set; }
        public FlightList data { get; set; }
    }

    internal sealed class FlightList
    {
        public int pageNo { get; set; }
        public int pageSize { get; set; }
        public int totalCount { get; set; }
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
}
