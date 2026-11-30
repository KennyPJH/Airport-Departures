using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace PkxDepartures
{
    internal sealed class ItamiFeed : IDisposable
    {
        private const string LiveUrl = "https://airportsboard.live/api/flights/ITM?direction=departures&locale=ja";
        private static readonly TimeSpan TokyoOffset = TimeSpan.FromHours(9);
        private readonly HttpClient http = new HttpClient(new HttpClientHandler
        {
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
        }) { Timeout = TimeSpan.FromSeconds(15) };

        internal async Task<List<FlapDeparture>> ReadAsync(CancellationToken token)
        {
            var today = DateTimeOffset.UtcNow.ToOffset(TokyoOffset).Date;
            string json = await ReadTextAsync(LiveUrl, token).ConfigureAwait(false);
            var reply = Deserialize<LiveReply>(json);
            if (reply == null || reply.iata != "ITM" || reply.direction != "departures" ||
                reply.flights == null || reply.total < reply.flights.Length)
                throw new InvalidDataException("伊丹实时出港列表格式异常");
            var seen = new HashSet<string>();
            var flights = new List<FlapDeparture>();
            foreach (var row in reply.flights)
            {
                if (row == null || row.depIata != "ITM" || row.status == "departed" || row.departureConfirmed ||
                    string.IsNullOrWhiteSpace(row.flight)) continue;
                DateTimeOffset planned;
                if (!TryTokyoTime(row.depDate, row.scheduled, out planned))
                    throw new InvalidDataException("伊丹机场出港航班的计划时刻异常");
                if (planned.Date < today || planned.Date > today.AddDays(1) || !seen.Add(row.flight + " " + planned.ToString("o"))) continue;
                string number = row.flight;
                // Carry the ANA/JAL marketed number for their regional operators when supplied.
                string parent = row.airlineIata == "EH" ? "NH" :
                    row.airlineIata == "XM" || row.airlineIata == "3X" ? "JL" : null;
                if (parent != null && row.cs != null)
                    number = row.cs.FirstOrDefault(code => code != null && code.StartsWith(parent, StringComparison.Ordinal)) ?? number;
                DateTimeOffset changed;
                DateTimeOffset? revision = null;
                if (TryTokyoTime(row.depDate, row.actual, out changed) && changed != planned)
                {
                    if (changed < planned.AddHours(-12)) changed = changed.AddDays(1);
                    if (changed > planned.AddHours(12)) changed = changed.AddDays(-1);
                    revision = changed;
                }
                string local, english;
                ReadPlace(row.arrIata, row.destination, row.placeEn, out local, out english);
                string remarks, remarksEnglish;
                ReadStatus(row.status, out remarks, out remarksEnglish);
                flights.Add(ItamiSources.Make(number, null, planned, local, english, revision, remarks, remarksEnglish,
                    row.gate, confirmedRevision: revision.HasValue));
            }

            return flights;
        }

        private async Task<string> ReadTextAsync(string url, CancellationToken token)
        {
            using (var response = await http.GetAsync(url, token).ConfigureAwait(false))
            {
                response.EnsureSuccessStatusCode();
                return await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            }
        }

        private static T Deserialize<T>(string json)
        {
            return new JavaScriptSerializer { MaxJsonLength = 12000000 }.Deserialize<T>(json);
        }

        private static bool TryTokyoTime(string date, string clock, out DateTimeOffset time)
        {
            DateTime parsed;
            bool valid = DateTime.TryParseExact(date + " " + clock, "yyyy-MM-dd HH:mm",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out parsed);
            time = valid ? new DateTimeOffset(parsed, TokyoOffset) : default(DateTimeOffset);
            return valid;
        }

        private static void ReadPlace(string code, string japanese, string name, out string local, out string english)
        {
            switch (code)
            {
                case "HND": local = "東京（羽田）"; english = "Tokyo (Haneda)"; return;
                case "NRT": local = "東京（成田）"; english = "Tokyo (Narita)"; return;
                case "CTS": local = "札幌（新千歳）"; english = "Sapporo (New Chitose)"; return;
            }
            string suffix = " (" + code + ")";
            local = japanese ?? name ?? code ?? "";
            english = name ?? local;
            if (local.EndsWith(suffix, StringComparison.Ordinal)) local = local.Substring(0, local.Length - suffix.Length);
            if (english.EndsWith(suffix, StringComparison.Ordinal)) english = english.Substring(0, english.Length - suffix.Length);
        }

        private static void ReadStatus(string status, out string local, out string english)
        {
            switch (status)
            {
                case "delayed": local = "遅延"; english = "Delayed"; break;
                case "canceled": case "cancelled": local = "欠航"; english = "Cancelled"; break;
                case "boarding": local = "搭乗ご案内中"; english = "Boarding"; break;
                case "gate-closed": local = "搭乗口閉鎖"; english = "Gate Closed"; break;
                default: local = ""; english = ""; break;
            }
        }

        public void Dispose() { http.Dispose(); }

        private sealed class LiveReply
        {
            public string iata { get; set; }
            public string direction { get; set; }
            public int total { get; set; }
            public LiveFlight[] flights { get; set; }
        }
        private sealed class LiveFlight
        {
            public string flight { get; set; }
            public string airlineIata { get; set; }
            public string depIata { get; set; }
            public string arrIata { get; set; }
            public string[] cs { get; set; }
            public string destination { get; set; }
            public string placeEn { get; set; }
            public string scheduled { get; set; }
            public string actual { get; set; }
            public string gate { get; set; }
            public string depDate { get; set; }
            public string status { get; set; }
            public bool departureConfirmed { get; set; }
        }
    }
}
