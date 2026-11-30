using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace PkxDepartures
{
    internal static class FraRules
    {
        internal const int LampIntervalMs = 1000;
        private const int ShortNotice = 30, MediumNotice = 45, LongNotice = 60;
        private const int MediumDuration = 180, LongDuration = 360;
        // Provisional FRA policy. Unknown routes use medium notice. Add route exceptions
        // here once there is evidence of longer passenger-processing requirements.
        private static readonly HashSet<string> ComplexRoutes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<char, int> FarGateStart = new Dictionary<char, int> {
            { 'A', 50 }, { 'B', 40 }, { 'Z', 50 }
        };
        private static readonly HashSet<string> SchengenAirports = Codes(
            "AGP ALC AMS ARN ATH BCN BER BGO BIO BLL BLQ BOD BRE BRU BSL BUD CDG CPH DRS DUS FCO FLR FMO " +
            "FNC GDN GOA GOT GRZ GVA HAJ HAM HEL HER IBZ INN IVL JTR KGS KLU KRK LEJ LIL LIN LIS LJU LNZ " +
            "LPA LUX LYS MAD MLA MRS MUC MXP NAP NCE NUE OPO ORY OSL OTP PDL PMI POZ PRG PSA RHO RIX " +
            "SBZ SKG SOF SPU STR SVG SZG TFS TLL TLS TRD TRN VCE VIE VLC VNO VRN WAW WRO ZAG ZRH");
        private static readonly HashSet<string> LongHaulAirports = Codes(
            "ADD ATL AUH BKK BLR BOM BOS BWI CUN CPT DEL DEN DFW DOH DTW DXB EWR EZE GIG GRU GUA HKG HND " +
            "IAD IAH ICN JFK JNB KIX KUL LAX MCO MCT MEX MIA MLE MSP NRT ORD PEK PHL PHX PVG RDU RUH " +
            "SAN SEA SFO SIN SJO TPA TPE WDH YUL YVR YYC YYZ ZNZ");
        private static readonly Regex Cancelled = new Regex(@"\b(cancelled|canceled|annulliert|gestrichen|annuliert|fällt aus|annullierung)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex Delayed = new Regex(@"\b(delayed|verspätet|verspätung)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex Departed = new Regex(@"\b(departed|airborne|off[ -]block|abgeflogen|gestartet|position verlassen)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static HashSet<string> Codes(string codes)
        {
            return new HashSet<string>(codes.Split(' '), StringComparer.OrdinalIgnoreCase);
        }

        internal static string StatusKey(string status)
        {
            status = status ?? "";
            var shared = DestinationLanguages.StatusKey(status);
            if (shared == "cancelled" || Cancelled.IsMatch(status)) return "cancelled";
            if (shared == "departed" || Departed.IsMatch(status)) return "departed";
            if (shared == "delayed" || Delayed.IsMatch(status)) return "delayed";
            return shared;
        }

        internal static string DestinationSuffix(string statusKey)
        {
            switch (statusKey)
            {
                case "delayed": return "-DELAYED";
                case "cancelled": return "-CANCELLED";
                default: return "";
            }
        }

        internal static int NoticeMinutes(FraFeed.Flight flight)
        {
            string airport = flight.FirstStop ?? flight.Airport ?? "";
            if (ComplexRoutes.Contains(airport) || flight.DurationMinutes >= LongDuration ||
                (!flight.DurationMinutes.HasValue && LongHaulAirports.Contains(airport))) return LongNotice;

            string gate = (flight.Gate ?? "").Trim().ToUpperInvariant();
            int start, number;
            bool farGate = gate.Length > 1 && FarGateStart.TryGetValue(gate[0], out start) &&
                int.TryParse(gate.Substring(1), NumberStyles.None, CultureInfo.InvariantCulture, out number) && number >= start;
            bool schengen = SchengenAirports.Contains(airport);
            return schengen && !farGate && !(flight.DurationMinutes >= MediumDuration) ? ShortNotice : MediumNotice;
        }

        internal static int LampPhase(long globalTimeMs) { return (int)(globalTimeMs / LampIntervalMs % 2); }

        internal static int LampSide(FraFeed.Flight flight, DateTimeOffset now, int phase)
        {
            string status = flight.StatusKey ?? StatusKey(flight.Status);
            if (status == "cancelled" || status == "departed") return -1;
            if (flight.Attention.HasValue) return flight.Attention.Value ? phase : -1;
            var due = AttentionDue(flight);
            return due.HasValue && now >= due.Value ? phase : -1;
        }

        internal static DateTimeOffset? AttentionDue(FraFeed.Flight flight)
        {
            string status = flight.StatusKey ?? StatusKey(flight.Status);
            if (flight.IsRail || flight.Attention.HasValue || status == "cancelled" || status == "departed") return null;
            return (flight.Estimated ?? flight.Time).AddMinutes(-NoticeMinutes(flight));
        }
    }
}
