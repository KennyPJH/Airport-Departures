using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using DaxingFlightNetwork;

namespace PkxDepartures
{
    internal sealed partial class BeijingFeed
    {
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
            var rows = await DaxingFlightApi.ReadDayAsync(date, FetchAsync, token).ConfigureAwait(false);
            return rows.Select(item => MapDaxing(item, date)).Where(flight => flight != null).ToList();
        }

        private static FlapDeparture MapDaxing(FlightRecord item, DateTime date)
        {
            if (string.IsNullOrWhiteSpace(item.fltNo) ||
                !string.IsNullOrWhiteSpace(item.depActTime) || item.status == "起飞" || item.status == "已起飞")
                return null;
            DateTime planned, estimated;
            if (!DateTime.TryParseExact(item.depSchTime, DaxingFlightApi.TimeFormat, CultureInfo.InvariantCulture,
                DateTimeStyles.None, out planned) || planned.Date != date)
                throw new InvalidDataException("大兴机场返回了错误日期的航班");
            bool hasEstimate = DateTime.TryParseExact(item.depEstTime, DaxingFlightApi.TimeFormat, CultureInfo.InvariantCulture,
                DateTimeStyles.None, out estimated) && estimated != planned;
            string local = item.arrAirportName ?? item.arrAirportCity ?? item.dest;
            string english = XmnDisplayData.EnglishPlace(local, item.dest);
            string status = item.status == "计划" || item.status == "预计" ? "" : item.status ?? "";
            string statusEnglish = status == "开始登机" ? "Boarding" :
                status == "结束登机" || status == "登机口关闭" ? "Gate Closed" : XmnDisplayData.EnglishStatus(status);
            return ItamiSources.Make(item.fltNo, item.iata, ItamiSources.ChinaTime(planned), local, english,
                hasEstimate ? (DateTimeOffset?)ItamiSources.ChinaTime(estimated) : null, status, statusEnglish, item.gateDisp);
        }
    }
}
