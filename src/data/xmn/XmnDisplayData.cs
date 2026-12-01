using System;
using System.Collections.Generic;
using System.IO;

namespace PkxDepartures
{
    internal static class XmnDisplayData
    {
        internal static readonly DateTime DemoTime = new DateTime(2026, 11, 23, 21, 10, 0);
        private static readonly Dictionary<string, string> englishNames = ReadEnglishNames();
        private static readonly Dictionary<string, string> englishCodes = ReadEnglishCodes();

        internal static string EnglishPlace(string value, string code)
        {
            if (string.IsNullOrEmpty(value)) return "";
            string name;
            if (englishNames.TryGetValue(value, out name)) return name;
            return code != null && englishCodes.TryGetValue(code, out name) ? name : value;
        }

        private static Dictionary<string, string> ReadEnglishCodes()
        {
            var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var assembly = typeof(XmnDisplayData).Assembly;
            foreach (var resource in new[] { "Pkx.Airports", "Can.Destinations" })
            {
                int column = resource == "Pkx.Airports" ? 1 : 2;
                using (var reader = new StreamReader(AirportBoards.RuntimeAssets.Open(assembly, resource)))
                {
                    string line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        var fields = line.Split('\t');
                        if (fields.Length > column && fields[column].Length > 0)
                            names[fields[0]] = fields[column];
                    }
                }
            }
            names["PKX"] = "Beijing Daxing";
            names["PEK"] = "Beijing Capital";
            names["CDG"] = "Paris Charles de Gaulle";
            return names;
        }

        private static Dictionary<string, string> ReadEnglishNames()
        {
            var names = new Dictionary<string, string>();
            using (var stream = AirportBoards.RuntimeAssets.Open(typeof(XmnDisplayData).Assembly, "Can.Destinations"))
            using (var reader = new StreamReader(stream))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    var cells = line.Split('\t');
                    if (cells.Length >= 3) names[cells[1]] = cells[2];
                }
            }
            names["悉尼"] = "Sydney";
            names["墨尔本"] = "Melbourne";
            names["曼谷"] = "Bangkok";
            names["温哥华"] = "Vancouver";
            names["吉隆坡"] = "Kuala Lumpur";
            names["巴黎戴高乐"] = "Paris Charles de Gaulle";
            names["北京大兴"] = "Beijing Daxing";
            names["北京首都"] = "Beijing Capital";
            names["胡志明市"] = "Ho Chi Minh City";
            names["纽约肯尼迪"] = "New York JFK";
            names["帝力"] = "Dili";
            return names;
        }

        internal static string EnglishStatus(string status)
        {
            switch (status)
            {
                case "登机": case "正在登机": return "Boarding";
                case "候机": return "Wait at Gate";
                case "正在值机": return "Check-in";
                case "催促登机": return "Final Call";
                case "登机结束": case "登机截止": return "Gate Closed";
                case "值机截止": case "停止值机": case "值机关闭": return "Check-in Closed";
                case "延误": return "Delayed";
                case "取消": return "Cancelled";
                case "起飞": return "Departed";
                case "计划": return "Scheduled";
                case "返航": return "Returned";
                case "备降": return "Diverted";
                default: return status;
            }
        }

        internal static XmnSnapshot Example()
        {
            var result = new XmnSnapshot { Published = DemoTime };
            string[] rows = {
                "MF801||悉尼|22:00|I|09|正在登机|QF5086 / NS5801",
                "MF803||墨尔本|22:15|I|15|候机",
                "MF805||温哥华|22:40|I|17|候机",
                "OD679||吉隆坡|23:30|I|16|",
                "MF825||巴黎戴高乐|00:10|I|11|候机",
                "MF8039|温州|沈阳|00:15|D||延误|NS8039",
                "8G882||帝力|00:15|I|12|正在值机",
                "CZ8696||武汉|00:20|D|8L|催促登机",
                "CA1872||北京大兴|00:25|D|05|正在值机",
                "SC2153||雅加达|00:30|I|19|正在值机",
                "MU5640||上海虹桥|01:05|D||"
            };
            foreach (string row in rows)
            {
                string[] cells = row.Split('|');
                result.Flights.Add(new XmnFlight { Number = cells[0], Via = cells[1], Destination = cells[2],
                    Planned = XmnFeed.Clock(cells[3]), International = cells[4] == "I", Gate = cells[5], Status = cells[6],
                    Terminal = cells[0].StartsWith("CA") || cells[0].StartsWith("MU") ? "T4" : "T3",
                    SharedNumbers = cells.Length == 8 ? cells[7].Split(new[] { " / " }, StringSplitOptions.None) : new string[0] });
            }
            XmnFeed.AssignDepartureDates(result);
            return result;
        }
    }
}
