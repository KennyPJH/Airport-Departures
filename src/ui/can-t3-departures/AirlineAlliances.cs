using System;
using System.Collections.Generic;

namespace PkxDepartures
{
    internal static class AirlineAlliances
    {
        // Active members checked 2026-11-24. Codeshare partnerships alone are not membership.
        private static readonly Dictionary<string,string> Members = Build();
        private static Dictionary<string,string> Build()
        {
            var result = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            Add(result,"SKY","AR AM UX AF CI MU FM DL GA KQ KL KE ME SK SV RO VN VS MF");
            Add(result,"STAR","A3 AC CA AI NZ NH OZ OS AV SN CM OU MS ET BR AZ LO LH LX TP SA SQ TG TK UA ZH");
            Add(result,"ONE","AA AS BA CX AY IB JL MH QF QR AT RJ UL FJ WY HA");
            return result;
        }
        private static void Add(Dictionary<string,string> map,string alliance,string codes)
        {
            foreach(string code in codes.Split(' ')) map[code]=alliance;
        }
        internal static string For(string airline)
        {
            string alliance;
            // Published exit: 2026-12-16 23:59 Korea time, effective from Dec 17.
            if(string.Equals(airline,"OZ",StringComparison.OrdinalIgnoreCase) && DateTime.UtcNow>=new DateTime(2026,12,16,15,0,0,DateTimeKind.Utc)) return null;
            return airline!=null && Members.TryGetValue(airline,out alliance)?alliance:null;
        }
    }
}
