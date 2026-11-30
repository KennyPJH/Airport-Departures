using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
namespace PkxDepartures {
 internal enum Traffic { Domestic, International, Both }
 internal sealed class FlightCode { public string Number; public string Airline; }
 internal sealed class Departure {
  public DateTime Scheduled,RelevantUntil;
  public FlightCode[] Codes;
  public bool International;
  public string Destination,EnglishDestination,Gate,Status,EnglishStatus,BoardingTime;
  public string NativeDestination,Locale;
  public string DelayReason="";
 }
 internal sealed class AirportFeed:IDisposable {
  private readonly HttpClient client=new HttpClient(new HttpClientHandler{AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate});
  private readonly Dictionary<string,string[]> names=new Dictionary<string,string[]>(StringComparer.OrdinalIgnoreCase);
  private readonly Dictionary<string,string> english=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
  private readonly DestinationResolver resolver;
  private List<Dictionary<string,object>> latestRecords;
  private int nameRevision;
  public AirportFeed():this(new DestinationResolver()) { }
  internal AirportFeed(DestinationResolver destinationResolver) {
   resolver=destinationResolver;
   ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
   client.Timeout=TimeSpan.FromSeconds(20);
   client.DefaultRequestHeaders.Referrer=new Uri("https://mobile.baiyunairport.com/");
   using(var s=typeof(AirportFeed).Assembly.GetManifestResourceStream("Pkx.Airports"))using(var r=new StreamReader(s,Encoding.UTF8)) {
    string l;while((l=r.ReadLine())!=null){var a=l.Split('\t');if(a.Length>=2)english[a[0]]=a[1];}
   }
   using(var s=typeof(AirportFeed).Assembly.GetManifestResourceStream("Can.Destinations"))using(var r=new StreamReader(s,Encoding.UTF8)) {
    string l;while((l=r.ReadLine())!=null){var a=l.Split('\t');if(a.Length>=3)names[a[0]]=new[]{a[1],a[2]};}
   }
   Add("CHC","基督城","Christchurch");Add("NBJ","罗安达","Luanda");Add("PLW","帕卢","Palu");Add("RGN","仰光","Yangon");Add("ADL","阿德莱德","Adelaide");Add("LHE","拉合尔","Lahore");
   Add("DPS","巴厘岛","Denpasar");Add("ICN","首尔仁川","Seoul Incheon");Add("GMP","首尔金浦","Seoul Gimpo");Add("BKK","曼谷素万那普","Bangkok Suvarnabhumi");Add("DMK","曼谷廊曼","Bangkok Don Mueang");
   Add("JRJ","瑞金","Ruijin");Add("LZG","阆中","Langzhong");Add("JNH","嘉兴","Jiaxing");Add("HQQ","安阳","Anyang");Add("DZH","达州","Dazhou");Add("LIJ","丽水","Lishui");Add("BZJ","亳州","Bozhou");
   Add("PEK","北京首都","Beijing Capital");Add("PKX","北京大兴","Beijing Daxing");
  }
  private void Add(string c,string cn,string en){names[c]=new[]{cn,en};}
  internal static DateTime BeijingTime(){return DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(8)).DateTime;}
  private static string S(Dictionary<string,object>d,string k){object v;return d.TryGetValue(k,out v)&&v!=null?Convert.ToString(v,CultureInfo.InvariantCulture).Trim():"";}
  private static string Number(string value){return Regex.Replace((value??"").Normalize(NormalizationForm.FormKC),@"[\s\p{Cf}\-]+","").ToUpperInvariant();}
  private static string CleanGate(string gate){
   var parts=gate.Split(new[]{',','，','/',';','；'},StringSplitOptions.RemoveEmptyEntries).Select(p=>p.Trim()).Where(p=>p.Length>0&&p!="待定").Distinct().ToArray();
   if(parts.Any(p=>Regex.IsMatch(p,@"^[A-Z]?\d{1,4}[A-Z]?$",RegexOptions.IgnoreCase)))parts=parts.Where(p=>Regex.IsMatch(p,@"^[A-Z]?\d{1,4}[A-Z]?$",RegexOptions.IgnoreCase)).ToArray();
   return string.Join("/",parts);
  }
  private static DateTime? Time(Dictionary<string,object>d,string k){long t;return long.TryParse(S(d,k),out t)&&t>0?(DateTime?)new DateTime(1970,1,1).AddMilliseconds(t).AddHours(8):null;}
  private string Name(string code,string city,string airport,bool en) {
   string[] n;if(names.TryGetValue(code,out n))return n[en?1:0];
   if(DestinationLanguages.IsKnown(code)){var known=DestinationLanguages.For(code,city,code);return en?known.English:known.Chinese;}
   var resolved=resolver.Get(code);if(resolved!=null)return en?resolved.English:resolved.Chinese;
   string e;if(en)return english.TryGetValue(code,out e)?Regex.Replace(e,@"\s*[（(].*?[)）]","").Trim():code;
   string cn=city.Length>0?city:airport;
   cn=Regex.Replace(cn,@"(国际机场|国际|机场)$","");
   if(cn.EndsWith("市"))cn=cn.Substring(0,cn.Length-1);
   return cn.Length>0?cn:code;
  }
  public async Task<List<Departure>> ReadAsync(CancellationToken cancellation) {
   var records=new List<Dictionary<string,object>>();int page=1,total=1;
   var json=new JavaScriptSerializer{MaxJsonLength=12000000};
   do {
    string url="https://api.baiyunairport.top/flight-info/queryDisplayScreen?page="+page+"&rows=20&toType=1&terminal=T2";
    using(var res=await client.GetAsync(url,cancellation).ConfigureAwait(false)) {
     res.EnsureSuccessStatusCode();var body=(Dictionary<string,object>)json.DeserializeObject(await res.Content.ReadAsStringAsync().ConfigureAwait(false));
     if(S(body,"status")!="200"||!body.ContainsKey("data"))throw new InvalidDataException("Invalid official airport response.");
     var data=body["data"] as Dictionary<string,object>;if(data==null||!data.ContainsKey("rows"))throw new InvalidDataException("Missing flight rows.");
     total=Convert.ToInt32(data["total"],CultureInfo.InvariantCulture);var rows=data["rows"] as object[];
     if(rows==null||rows.Length==0){if(records.Count<total)throw new InvalidDataException("Incomplete airport pagination.");break;}
     records.AddRange(rows.OfType<Dictionary<string,object>>());
    }
    if(++page>150)throw new InvalidDataException("Unexpected airport page count.");
   }while(records.Count<total);
   latestRecords=records;
   nameRevision=resolver.Revision;
   return Parse(records);
  }
  internal bool TryGetDestinationUpdates(out List<Departure> updated) {
   updated=null;
   int current=resolver.Revision;
   if(latestRecords==null||current==nameRevision)return false;
   nameRevision=current;updated=Parse(latestRecords);return true;
  }
  private NativeDestinationName NativeName(string code,string cn,string en) {
   if(!DestinationLanguages.IsKnown(code)) {
    resolver.Request(code);
    var resolved=resolver.Get(code);
    if(resolved!=null)return new NativeDestinationName{Chinese=cn,English=en,Native=resolved.Native,Locale=resolved.Locale};
   }
   return DestinationLanguages.For(code,cn,en);
  }
  internal List<Departure> Parse(IEnumerable<Dictionary<string,object>> records) {
   var flights=new List<Departure>();
   foreach(var r in records) {
    if(S(r,"depAirportCode")!="CAN"||S(r,"depTerminal")!="T2"||S(r,"flightTask")!="W/Z"||S(r,"isDeleted")=="1")continue;
    DateTime? scheduled=Time(r,"depScheduledDate");string number=Number(S(r,"flightNo"));if(!scheduled.HasValue||number.Length<3)continue;
    string operatingAirline=Number(S(r,"airlineCode"));if(operatingAirline.Length==0)operatingAirline=number.Substring(0,2);
    var codes=new List<FlightCode>{new FlightCode{Number=number,Airline=operatingAirline}};
    foreach(string raw in S(r,"shareFlightNo").Split(new[]{',','/','，',';'},StringSplitOptions.RemoveEmptyEntries)) {
     string n=Number(raw);
     if(n.Length>=3&&n.Substring(0,2)!=operatingAirline&&n.Substring(0,2)!=number.Substring(0,2)&&!codes.Any(c=>c.Number==n))codes.Add(new FlightCode{Number=n,Airline=n.Substring(0,2)});
    }
    string dest=S(r,"arrAirportCode"),via=S(r,"transferAirportCode");
    string cn=Name(dest,S(r,"arrCity"),S(r,"arrAirport"),false),en=Name(dest,S(r,"arrCity"),S(r,"arrAirport"),true);
    NativeDestinationName native=NativeName(dest,cn,en);string nativeDestination=native.Native;
    if(via.Length>0&&via!=dest&&via!="CAN")nativeDestination+=" / "+NativeName(via,Name(via,S(r,"transferCity"),S(r,"transferAirport"),false),Name(via,S(r,"transferCity"),S(r,"transferAirport"),true)).Native;
    if(via.Length>0&&via!=dest&&via!="CAN") {cn+=" / "+Name(via,S(r,"transferCity"),S(r,"transferAirport"),false);en+=" / "+Name(via,S(r,"transferCity"),S(r,"transferAirport"),true);}
    string status=S(r,"flightState"),englishStatus=EnglishStatus(status);
    var board=Time(r,"boardTime");
    flights.Add(new Departure{Scheduled=scheduled.Value,RelevantUntil=Time(r,"depActualDate")??Time(r,"depEstimatedDate")??scheduled.Value,
     Codes=codes.ToArray(),International=S(r,"flyType")!="2403",Destination=cn,EnglishDestination=en,Gate=CleanGate(S(r,"boardGate")),
     NativeDestination=nativeDestination,Locale=native.Locale,
     Status=status=="计划"?"":status,EnglishStatus=englishStatus,BoardingTime=board.HasValue?board.Value.ToString("HH:mm"):""});
   }
   return flights.GroupBy(f=>f.Scheduled.ToString("s")+f.Codes[0].Number).Select(g=>g.OrderByDescending(f=>f.Destination.Contains(" / ")).First()).OrderBy(f=>f.Scheduled).ToList();
  }
  private static string EnglishStatus(string s) {
   switch(s){case "计划":return "";case "起飞":return "Departed";case "取消":return "Cancelled";case "延误":return "Delayed";
    case "正在值机":return "Check-in";case "值机截止":return "Check-in Closed";case "催促登机":return "Last Call";case "登机":case "正在登机":return "Boarding";case "登机结束":return "Gate Closed";case "返航":return "Returned";case "备降":return "Diverted";default:return s;}
  }
  public static string EnglishDelayReason(string reason){return "Flight delayed";}
  public void Dispose(){resolver.Dispose();client.Dispose();}
 }
}
