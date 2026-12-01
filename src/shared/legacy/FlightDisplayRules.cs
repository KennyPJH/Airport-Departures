using System;
using System.Text.RegularExpressions;

namespace AirportBoards
{
    internal static class FlightDisplayRules
    {
        private static readonly Regex Departed = new Regex(
            @"^(?:(?:已(?:经|經)?\s*)?(?:起[飞飛]|[启啟]航|[离離]港|[离離]站)|departed(?:\s+at)?|dept\.?|dep\.?|taken[ -]?off|take[ -]?off|airborne)(?=$|\s|[0-9（(：:])",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        internal static bool HideDeparted(DateTime scheduled, DateTime now, params string[] statuses)
        {
            if (scheduled >= now.AddMinutes(-15)) return false;
            foreach (string status in statuses)
                if (!string.IsNullOrWhiteSpace(status) && Departed.IsMatch(status.Trim())) return true;
            return false;
        }
    }
}
