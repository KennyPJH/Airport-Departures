using System;
using System.Collections.Generic;
using System.Linq;

namespace ChnDepartures
{
    internal sealed class FlightSelection
    {
        internal string Id, Module, Label, Terminal, Filter;
        internal bool International;
        internal FlightSelection(string id, string module, string label, string terminal, bool international, string filter = null)
        { Id = id; Module = module; Label = label; Terminal = terminal; International = international; Filter = filter; }
    }

    internal sealed class AirportDefinition
    {
        internal string Id, City, Name, DefaultSelection;
        internal FlightSelection[] Selections;
        internal AirportDefinition(string id, string city, string name, string defaultSelection, params FlightSelection[] selections)
        { Id = id; City = city; Name = name; DefaultSelection = defaultSelection; Selections = selections; }
        internal string MenuLabel { get { return City + " · " + Name; } }
        internal string Identity(FlightSelection selection)
        {
            if (Id == "HKG") return MenuLabel + " · 離港";
            return MenuLabel + (selection.Terminal.Length == 0 ? "" : " · " + selection.Terminal) + " · " +
                (selection.International ? "国际/港澳台出发" : "国内出发");
        }
    }

    internal static class AirportCatalog
    {
        internal static readonly AirportDefinition[] All = {
            new AirportDefinition("PEK", "北京", "首都机场", "PEK-T3-D",
                new FlightSelection("PEK-T2-D", "PEK_T2", "T2 国内", "T2", false),
                new FlightSelection("PEK-T2-I", "PEK_T2", "T2 国际/港澳台", "T2", true),
                new FlightSelection("PEK-T3-D", "PEK_T3", "T3 国内", "T3", false),
                new FlightSelection("PEK-T3-I", "PEK_T3", "T3 国际/港澳台", "T3", true)),
            new AirportDefinition("PKX", "北京", "大兴机场", "PKX-D",
                new FlightSelection("PKX-D", "PKX", "国内", "", false),
                new FlightSelection("PKX-I", "PKX", "国际/港澳台", "", true)),
            new AirportDefinition("CAN", "广州", "白云机场", "CAN-T2-D",
                new FlightSelection("CAN-T2-D", "CAN_T2", "T2 国内", "T2", false),
                new FlightSelection("CAN-T2-I", "CAN_T2", "T2 国际/港澳台", "T2", true),
                new FlightSelection("CAN-T3-D", "CAN_T3", "T3 国内", "T3", false),
                new FlightSelection("CAN-T3-I", "CAN_T3", "T3 国际/港澳台", "T3", true)),
            new AirportDefinition("XMN", "厦门", "高崎机场", "XMN-T3-D",
                new FlightSelection("XMN-T3-D", "XMN", "T3 国内", "T3", false, "T3Domestic"),
                new FlightSelection("XMN-T3-I", "XMN", "T3 国际/港澳台", "T3", true, "T3International"),
                new FlightSelection("XMN-T4-D", "XMN", "T4 国内", "T4", false, "T4")),
            new AirportDefinition("HKG", "香港", "赤鱲角機場", "HKG-T1-I",
                new FlightSelection("HKG-T1-I", "HKG", "T1 国际/港澳台", "T1", true))
        };
        internal static AirportDefinition Airport(string id) { return All.Single(item => item.Id == id); }
        internal static FlightSelection Selection(string id) { return All.SelectMany(item => item.Selections).Single(item => item.Id == id); }
    }
}
