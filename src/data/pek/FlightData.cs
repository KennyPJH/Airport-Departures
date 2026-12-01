using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Authentication;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

#if PEK_T2
namespace PekT2Departures
#else
namespace PekDepartures
#endif
{
    internal enum Traffic { Domestic, International, Both }

    internal sealed class FlightCode
    {
        public string Number;
        public string Airline;
    }

    internal sealed class Departure
    {
        public DateTime Scheduled;
        public DateTime RelevantUntil;
        public FlightCode[] Codes;
        public bool International;
        public string Destination;
        public string EnglishDestination;
        public string NativeDestination;
        public string Locale;
        public string StatusKey;
        public DateTime? EstimatedAt;
        public string EstimatedTime;
        public string Gate;
        public string Status;
        public string EnglishStatus;
        public string DelayReason;
        public string Distance;
    }

    internal sealed class BoardRow
    {
        public Departure Flight;
        public bool DelayDetail;
        public DateTime? DateHeading;
    }

    internal static class DepartureBoard
    {
        internal static bool SamePages(List<List<BoardRow>> current, List<List<BoardRow>> next)
        {
            if (current.Count != next.Count) return false;
            for (int panel = 0; panel < current.Count; panel++)
            {
                var left = current[panel]; var right = next[panel];
                if (ReferenceEquals(left, right)) continue;
                if (left == null || right == null || left.Count != right.Count) return false;
                for (int row = 0; row < left.Count; row++)
                {
                    var a = left[row]; var b = right[row];
                    if (ReferenceEquals(a, b)) continue;
                    if (a == null || b == null || a.DateHeading != b.DateHeading || a.DelayDetail != b.DelayDetail || !SameFlight(a.Flight, b.Flight)) return false;
                }
            }
            return true;
        }

        private static bool SameFlight(Departure a, Departure b)
        {
            if (ReferenceEquals(a, b)) return true;
            if (a == null || b == null || a.Scheduled != b.Scheduled || a.International != b.International ||
                a.Destination != b.Destination || a.EnglishDestination != b.EnglishDestination || a.NativeDestination != b.NativeDestination ||
                a.Locale != b.Locale || a.StatusKey != b.StatusKey || a.EstimatedTime != b.EstimatedTime || a.Gate != b.Gate ||
                a.Status != b.Status || a.EnglishStatus != b.EnglishStatus || a.DelayReason != b.DelayReason || a.Distance != b.Distance) return false;
            if (ReferenceEquals(a.Codes, b.Codes)) return true;
            if (a.Codes == null || b.Codes == null || a.Codes.Length != b.Codes.Length) return false;
            for (int index = 0; index < a.Codes.Length; index++)
                if (a.Codes[index].Number != b.Codes[index].Number || a.Codes[index].Airline != b.Codes[index].Airline) return false;
            return true;
        }

#if PEK_T2
        public const int RowsPerPage = 6;
#else
        public const int RowsPerPage = 20;
#endif

        public static List<List<BoardRow>> Pages(IEnumerable<Departure> departures, DateTime now, int panels, bool? international,
            int rowsPerPanel = RowsPerPage, int? lastPanelRows = null)
        {
            var pages = new List<List<BoardRow>>();
            List<BoardRow> page = null;
            int capacity = 0;
            DateTime date = now.Date;
            foreach (Departure flight in departures.Where(row => !international.HasValue || row.International == international.Value))
            {
                if (AirportBoards.FlightDisplayRules.HideDeparted(flight.Scheduled, now, flight.Status, flight.EnglishStatus)) continue;
                if (flight.RelevantUntil < now.AddMinutes(-30))
                    continue;
                bool dateChanged = flight.Scheduled.Date != date;
                bool hasDelayReason = flight.DelayReason.Length > 0;
                int rows = (hasDelayReason ? 2 : 1) + (dateChanged ? 1 : 0);
                if (page == null || page.Count + rows > capacity)
                {
                    capacity = (pages.Count + 1) % panels == 0 ? lastPanelRows ?? rowsPerPanel : rowsPerPanel;
                    page = new List<BoardRow>();
                    pages.Add(page);
                }
                if (dateChanged)
                    page.Add(new BoardRow { DateHeading = flight.Scheduled.Date });
                page.Add(new BoardRow { Flight = flight });
                if (hasDelayReason)
                    page.Add(new BoardRow { Flight = flight, DelayDetail = true });
                date = flight.Scheduled.Date;
            }
            return pages;
        }
    }
}


