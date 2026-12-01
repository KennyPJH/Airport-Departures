using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net.Http;

namespace PekFlightNetwork
{
    internal static class CapitalFlightApi
    {
        internal static readonly Uri Endpoint = new Uri("https://www.bcia.com.cn/bcia/flight/coloudflightlist");

        internal static HttpRequestMessage CreateRequest(int day, int slot)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, Endpoint);
            request.Headers.Referrer = new Uri("https://www.bcia.com.cn/hbsk.html");
            request.Headers.Add("X-Requested-With", "XMLHttpRequest");
            request.Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                { "direction", "0" }, { "con", "" }, { "date", day.ToString(CultureInfo.InvariantCulture) },
                { "time", slot.ToString(CultureInfo.InvariantCulture) }
            });
            return request;
        }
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
        public string actual_dep_time { get; set; } public string flight_status { get; set; } public string flight_status_desc { get; set; }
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
