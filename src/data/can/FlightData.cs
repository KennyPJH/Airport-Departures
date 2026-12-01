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
  public DateTime? Estimated;
  public FlightCode[] Codes;
  public bool International,Delayed;
  public string Destination,EnglishDestination,Gate,Status,EnglishStatus,BoardingTime;
  public string NativeDestination,Locale;
  public string DelayReason="";
 }
 internal sealed class AirportFeed:IDisposable {
  private readonly HttpClient client=new HttpClient(new HttpClientHandler{AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate});
  private readonly Dictionary<string,string[]> names=new Dictionary<string,string[]>(StringComparer.OrdinalIgnoreCase);
  private readonly Dictionary<string,string> english=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
  private readonly DestinationResolver resolver;
  private readonly string terminal;
  private List<Dictionary<string,object>> latestRecords;
  private int nameRevision;
#if CAN_T3
  private const string DefaultTerminal="T3";
#else
  private const string DefaultTerminal="T2";
#endif
  public AirportFeed():this(new DestinationResolver(DefaultTerminal),DefaultTerminal) { }
  internal AirportFeed(DestinationResolver destinationResolver,string terminal=DefaultTerminal) {
   if(terminal!="T2"&&terminal!="T3")throw new ArgumentOutOfRangeException("terminal");
   this.terminal=terminal;
   resolver=destinationResolver;
   client.Timeout=TimeSpan.FromSeconds(20);
   client.DefaultRequestHeaders.Referrer=new Uri("https://mobile.baiyunairport.com/");
   using(var s=AirportBoards.RuntimeAssets.Open(typeof(AirportFeed).Assembly, "Pkx.Airports"))using(var r=new StreamReader(s,Encoding.UTF8)) {
    string l;while((l=r.ReadLine())!=null){var a=l.Split('\t');if(a.Length>=2)english[a[0]]=a[1];}
   }
   using(var s=AirportBoards.RuntimeAssets.Open(typeof(AirportFeed).Assembly, "Can.Destinations"))using(var r=new StreamReader(s,Encoding.UTF8)) {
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
  private sealed class FeedPage {
   internal int Total;
   internal List<Dictionary<string,object>> Records;
  }
  private async Task<FeedPage> ReadPageAsync(int page,CancellationToken cancellation) {
   string url="https://api.baiyunairport.top/flight-info/queryDisplayScreen?page="+page+"&rows=20&toType=1&terminal="+terminal;
   for(int attempt=0;;attempt++) {
    try {
     using(var res=await client.GetAsync(url,cancellation).ConfigureAwait(false)) {
      res.EnsureSuccessStatusCode();
      var json=new JavaScriptSerializer{MaxJsonLength=12000000};
      var body=json.DeserializeObject(await res.Content.ReadAsStringAsync().ConfigureAwait(false)) as Dictionary<string,object>;
      if(body==null||S(body,"status")!="200"||!body.ContainsKey("data"))throw new InvalidDataException("Invalid official airport response.");
      var data=body["data"] as Dictionary<string,object>;
      if(data==null||!data.ContainsKey("rows")||!data.ContainsKey("total"))throw new InvalidDataException("Missing flight rows.");
      var rows=data["rows"] as object[];
      int total=Convert.ToInt32(data["total"],CultureInfo.InvariantCulture);
      if(rows==null||total<0||total>3000)throw new InvalidDataException("Invalid flight pagination.");
      return new FeedPage { Total=total, Records=rows.OfType<Dictionary<string,object>>().ToList() };
     }
    }catch(HttpRequestException) {
     if(attempt>=1)throw;
    }
    await Task.Delay(700,cancellation).ConfigureAwait(false);
   }
  }
  public async Task<List<Departure>> ReadAsync(CancellationToken cancellation) {
   var first=await ReadPageAsync(1,cancellation).ConfigureAwait(false);
   var records=new List<Dictionary<string,object>>(first.Records);
   if(first.Total>0&&first.Records.Count==0)throw new InvalidDataException("Empty first airport page.");
   int pages=(first.Total+19)/20;
   for(int page=2;page<=pages;page+=4) {
    var tasks=new List<Task<FeedPage>>();
    for(int i=page;i<page+4&&i<=pages;i++)tasks.Add(ReadPageAsync(i,cancellation));
    var batch=await Task.WhenAll(tasks).ConfigureAwait(false);
    for(int i=0;i<batch.Length;i++) {
     if(batch[i].Records.Count==0&&(page+i-1)*20<batch[i].Total)throw new InvalidDataException("Incomplete airport pagination.");
     records.AddRange(batch[i].Records);
    }
   }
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
    if(S(r,"depAirportCode")!="CAN"||S(r,"depTerminal")!=terminal||S(r,"flightTask")!="W/Z"||S(r,"isDeleted")=="1")continue;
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
    string reason=First(r,"delayReason","flightDelayReason","delayReasonName");
    bool delayed=status.Contains("延误")||reason.Length>0||S(r,"isDelay")=="1"||S(r,"isDelayed")=="true";
    if(status.Contains("取消")||status.Contains("起飞")||status.Contains("返航")||status.Contains("备降"))delayed=false;
    var board=Time(r,"boardTime");
    var estimated=Time(r,"depEstimatedDate");
    flights.Add(new Departure{Scheduled=scheduled.Value,Estimated=estimated,RelevantUntil=Time(r,"depActualDate")??estimated??scheduled.Value,
     Codes=codes.ToArray(),International=S(r,"flyType")!="2403",Destination=cn,EnglishDestination=en,Gate=CleanGate(S(r,"boardGate")),
     NativeDestination=nativeDestination,Locale=native.Locale,Delayed=delayed,DelayReason=reason,
     Status=status=="计划"?"":status,EnglishStatus=englishStatus,BoardingTime=board.HasValue?board.Value.ToString("HH:mm"):""});
   }
   return flights.GroupBy(f=>f.Scheduled.ToString("s")+f.Codes[0].Number).Select(g=>g.OrderByDescending(f=>f.Destination.Contains(" / ")).First()).OrderBy(f=>f.Scheduled).ToList();
  }
  private static string EnglishStatus(string s) {
   switch(s){case "计划":return "";case "起飞":return "Departed";case "取消":return "Cancelled";case "延误":return "Delayed";
    case "正在值机":return "Check-in";case "值机截止":return "Check-in Closed";case "催促登机":return "Last Call";case "登机":case "正在登机":return "Boarding";case "登机结束":return "Gate Closed";case "返航":return "Returned";case "备降":return "Diverted";default:return s;}
  }
  private static string First(Dictionary<string,object> record,params string[] keys) {
   foreach(string key in keys){string value=S(record,key);if(value.Length>0)return value;}return "";
  }
  internal static string DisplayStatus(Departure flight,bool en) {
   string status=flight.Status;
   if(flight.Delayed) {
    string prefix=status.Contains("值机截止")||status.Contains("值机结束")?(en?"Check-in Closed | ":"值机截止丨"):"";
    string reason=flight.DelayReason.Trim();
    if(reason.StartsWith("由于"))reason=reason.Substring(2);
    if(reason.StartsWith("因"))reason=reason.Substring(1);
    reason=Regex.Replace(reason,@"(?:而)?延误$","");
    string translated=en?EnglishDelayReason(reason):reason;
    return prefix+(en?"Delayed":"延误")+(translated.Length==0?"":en?" | "+translated:"丨由于"+translated);
   }
   if(en)return flight.EnglishStatus;
   switch(status){case "正在值机":return "值机中";case "值机截止":return "值机结束";case "登机":case "正在登机":return "登机中";default:return status;}
  }
  public static string EnglishDelayReason(string reason){
   if(reason.Contains("天气"))return "Due to weather";
   if(reason.Contains("流量")||reason.Contains("流控")||reason.Contains("空管"))return "Due to air traffic control";
   if(reason.Contains("航司")||reason.Contains("航空公司"))return "Due to airline operational reasons";
   if(reason.Contains("机械")||reason.Contains("机务")||reason.Contains("故障"))return "Due to aircraft maintenance";
   if(reason.Contains("前序")||reason.Contains("飞机晚到"))return "Due to late arrival of the aircraft";
   if(reason.Contains("旅客"))return "Due to passenger-related reasons";
   // Keep an English reason supplied by the source; never invent a cause.
   return reason.Length==0||Regex.IsMatch(reason,@"[\u4e00-\u9fff]")?"":Regex.IsMatch(reason,@"^(due to|because of)\b",RegexOptions.IgnoreCase)?reason:"Due to "+reason;
  }
  public void Dispose(){resolver.Dispose();client.Dispose();}
 }
}
