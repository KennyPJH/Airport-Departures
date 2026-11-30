using System;
using System.Text.RegularExpressions;

namespace PkxDepartures
{
    internal static partial class DestinationLanguages
    {
        internal static string StatusKey(string value)
        {
            value = (value ?? "").Trim();
            if (value.StartsWith("预计")) return "estimated";
            switch (value)
            {
                case "": case "计划": return "";
                case "起飞": case "已起飞": return "departed";
                case "取消": case "航班取消": case "提前取消": return "cancelled";
                case "登机": case "开始登机": case "正在登机": case "过站登机": return "boarding";
                case "立即登机": return "boardnow";
                case "催促登机": case "最后召集": return "lastcall";
                case "登机结束": case "结束登机": case "截止登机": case "登机口关闭": return "closed";
                case "预备登机": case "准备登机": return "soon";
                case "延误": return "delayed";
                case "延误登机": return "boardingdelayed";
                case "登机口变更": return "gatechanged";
                case "返航": return "returned";
                case "备降": return "diverted";
                case "正在值机": return "checkin";
                case "值机截止": return "checkinclosed";
                default: return "";
            }
        }

        internal static string TranslateStatus(string chinese, string locale, string english)
        {
            string key = StatusKey(chinese);
            if (key.Length == 0) return english ?? "";
            string text = Status(locale, key);
            if (key == "estimated")
            {
                Match time = Regex.Match(chinese ?? "", @"\d{1,2}:\d{2}");
                if (time.Success) text += " " + time.Value;
            }
            return text;
        }
    }
}
