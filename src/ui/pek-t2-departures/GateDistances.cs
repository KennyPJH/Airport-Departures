using System.Collections.Generic;

namespace PekT2Departures
{
    internal static class GateDistances
    {
        // Metres transcribed from the user's T2C departure-board photographs.
        private static readonly Dictionary<string, int> Metres = new Dictionary<string, int>
        {
            {"C01",590},{"C02",585},{"C03",500},{"C04",390},{"C05",310},{"C06",225},
            {"C08",70},{"C10",130},{"C11",230},{"C12",230},{"C13",310},{"C14",310},
            {"C16",420},{"C17",520},{"C18",520},{"C19",565},{"C20",565},{"C21",545},
            {"C22",545},{"C23",435},{"C24",435},{"C25",335},{"C26",335},{"C27",245},
            {"C28",245},{"C29",145},{"C30",145},{"C31",145},{"C32",170},{"C33",260},
            {"C34",330},{"C35",440},{"C51",230},{"C52",230},{"C53",230},{"C55",420},
            {"C56",420},{"C57",435},{"C58",435},{"C59",435}
        };

        public static string For(string gate)
        {
            int metres;
            return Metres.TryGetValue(gate ?? "", out metres) ? metres + "m" : "";
        }
    }
}
