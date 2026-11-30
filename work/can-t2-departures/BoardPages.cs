using System;
using System.Collections.Generic;
using System.Linq;
namespace PkxDepartures {
    internal sealed class BoardRow
    {
        public Departure Flight;
        public bool DelayDetail;
        public DateTime? DateHeading;
    }

    internal static class DepartureBoard
    {
        public const int RowsPerPage = 20;

        public static List<List<BoardRow>> Pages(IEnumerable<Departure> departures, DateTime now, int panels, bool? international,
            int rowsPerPanel = RowsPerPage, int? lastPanelRows = null, bool prefiltered = false)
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
                if (!prefiltered && flight.Scheduled > now.AddHours(6) && pages.Count >= panels &&
                    (pages.Count > panels || page.Count + rows > capacity))
                    break;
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

