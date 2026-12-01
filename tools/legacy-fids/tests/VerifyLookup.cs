using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using PkxDepartures;

class VerifyLookup
{
    static string root;
    static void Check(bool value, string text) { if (!value) throw new Exception(text); }
    static ResolvedDestination Name(string code)
    {
        return new ResolvedDestination { Code = code, Chinese = "哥德堡", English = "Gothenburg", Native = "Göteborg", Locale = "sv", Source = "https://www.wikidata.org/wiki/Q25287" };
    }
    static async Task Until(Func<bool> ready)
    {
        var timer = Stopwatch.StartNew();
        while (!ready()) { if (timer.ElapsedMilliseconds > 6000) throw new Exception("Background operation did not complete"); await Task.Delay(15); }
    }
    static Dictionary<string, object> Term(string text, string language)
    {
        var term = new Dictionary<string, object> { {"value",text} }; if (language != null) term["xml:lang"] = language; return term;
    }
    static Dictionary<string, object> Row(string city, string text, string language)
    {
        return new Dictionary<string, object> { {"city",Term(city,null)},{"countryCode",Term("SE",null)},{"iso",Term("sv",null)},{"name",Term(text,language)} };
    }
    static string Response(params Dictionary<string, object>[] rows)
    {
        return new JavaScriptSerializer().Serialize(new Dictionary<string, object> { {"results",new Dictionary<string, object> { {"bindings",rows} }} });
    }
    static Dictionary<string, object> Flight(string code, string via)
    {
        return new Dictionary<string, object> { {"depAirportCode","CAN"},{"depTerminal","T2"},{"flightTask","W/Z"},
            {"depScheduledDate",1795356000000L},{"flightNo","CZ1234"},{"airlineCode","CZ"},{"arrAirportCode",code},
            {"transferAirportCode",via},{"flyType","2401"},{"flightState","正在登机"} };
    }
    static async Task Offline()
    {
        string cache = Path.Combine(root,"test-cache.json");
        int calls = 0;
        var release = new TaskCompletionSource<ResolvedDestination>();
        using (var resolver = new DestinationResolver(cache, (code, token) => { Interlocked.Increment(ref calls); return release.Task; }, null, 0))
        {
            var watch = Stopwatch.StartNew();
            for (int i = 0; i < 100; i++) resolver.Request("GOT");
            Check(watch.ElapsedMilliseconds < 250, "Lookup blocked the caller");
            await Until(() => calls > 0);
            Check(calls == 1, "Repeated flights duplicated the lookup");
            foreach (string invalid in new[] { "", "per", "GOT\"}", "ABCD", "123", null }) resolver.Request(invalid);
            release.SetResult(Name("GOT"));
            await Until(() => resolver.Get("GOT") != null && File.Exists(cache));
            await Task.Delay(80);
            Check(calls == 1 && resolver.Revision == 1, "Invalid code or duplicate lookup accepted");
            Console.WriteLine("PASS: background responsiveness; duplicate suppression; code validation; cache written");
        }
        int offlineCalls = 0;
        using (var resolver = new DestinationResolver(cache, (code, token) => { offlineCalls++; throw new HttpRequestException("offline"); }, null, 0))
        using (var feed = new AirportFeed(resolver))
        {
            var flight = feed.Parse(new[] { Flight("GOT", "PER") }).Single();
            Check(flight.Destination == "哥德堡 / 珀斯" && flight.EnglishDestination == "Gothenburg / Perth" && flight.NativeDestination == "Göteborg / Perth" && flight.Locale == "sv", "Cached destination/via labels not integrated");
            Check(offlineCalls == 0, "Fresh cache requested the network");
            var known = feed.Parse(new[] { Flight("PEK", "PKX") }).Single();
            Check(known.Destination == "北京首都 / 北京大兴", "Curated airport names were overwritten");
            var missing = feed.Parse(new[] { Flight("FUK", "") }).Single();
            Check(missing.Codes.Length > 0 && missing.Destination == "FUK", "Unknown name blanked or removed flight");
            Console.WriteLine("PASS: offline cache reload; CN/EN/native/via labels; manual mappings retained; unknown flights retained");
        }
        using (var resolver = new DestinationResolver(Path.Combine(root, "terminal-cache.json"),
            (code, token) => Task.FromResult(Name(code)), null, 0))
        using (var feed = new AirportFeed(resolver, "T3"))
        {
            var t2 = Flight("PEK", "");
            var t3 = Flight("PKX", "");
            t3["depTerminal"] = "T3";
            t3["depEstimatedDate"] = Convert.ToInt64(t3["depScheduledDate"]) + 1800000;
            t3["flightState"] = "延误";
            t3["delayReason"] = "天气原因";
            var flight = feed.Parse(new[] { t2, t3 }).Single();
            Check(flight.Destination == "北京大兴" && flight.Estimated == flight.Scheduled.AddMinutes(30) &&
                flight.Delayed && flight.DelayReason == "天气原因", "CAN T3 lost its terminal filter, estimate or delay reason");
            Console.WriteLine("PASS: shared CAN feed selects T3 and retains estimated time and delay reason");
        }
        var now = DateTime.UtcNow;
        int attempts = 0;
        using (var resolver = new DestinationResolver(Path.Combine(root,"failure-cache.json"), (code, token) => { Interlocked.Increment(ref attempts); throw new HttpRequestException("offline"); }, () => now, 0))
        {
            resolver.Request("OSL"); await Until(() => attempts == 1); await Task.Delay(50);
            for (int i=0; i<20; i++) resolver.Request("OSL");
            await Task.Delay(50); Check(attempts == 1, "Failure retry did not back off");
            now = now.AddMinutes(6); resolver.Request("OSL"); await Until(() => attempts == 2); await Task.Delay(50);
            now = now.AddMinutes(6); resolver.Request("OSL"); await Task.Delay(50); Check(attempts == 2,"Second retry ignored longer backoff");
            now = now.AddMinutes(10); resolver.Request("OSL"); await Until(() => attempts == 3);
            Check(!File.Exists(Path.Combine(root,"failure-cache.json")), "Failed lookup was persisted as a name");
            Console.WriteLine("PASS: offline failures isolated; 5/15 minute backoff; no failed-name cache");
        }
        string broken = Path.Combine(root,"broken-cache.json");
        File.WriteAllText(broken,"{broken", Encoding.UTF8);
        using (var resolver = new DestinationResolver(broken, (code, token) => Task.FromResult(Name(code)), null, 0))
        {
            Check(resolver.Get("GOT") == null,"Corrupt cache accepted");
            resolver.Request("GOT"); await Until(() => resolver.Get("GOT") != null);
        }
        string city="http://www.wikidata.org/entity/Q25287";
        var sample=DestinationResolver.ParseResponse("GOT",Response(Row(city,"Gothenburg","en"),Row(city,"哥德堡","zh-hans"),Row(city,"Göteborg","sv")));
        Check(sample != null && sample.Native == "Göteborg" && sample.Locale == "sv", "Native language selection failed");
        Check(DestinationResolver.ParseResponse("GOT",Response(Row(city,"Gothenburg","en"),Row("http://www.wikidata.org/entity/Q1234","Other city","en"))) == null, "Ambiguous served city accepted");
        int staleCalls=0;
        var stale=Name("GOT");stale.CheckedUtcTicks=DateTime.UtcNow.AddDays(-40).Ticks;
        string oldCache=Path.Combine(root,"stale-cache.json"); File.WriteAllText(oldCache,new JavaScriptSerializer().Serialize(new[]{stale}),Encoding.UTF8);
        using(var resolver=new DestinationResolver(oldCache,(code,token)=>{staleCalls++;throw new HttpRequestException("offline");},null,0))
        {
            Check(resolver.Get("GOT").Native=="Göteborg","Expired cache was discarded");
            resolver.Request("GOT");await Until(()=>staleCalls>0);Check(resolver.Get("GOT")!=null,"Failed update removed cached name");
        }
        using(var resolver=new DestinationResolver(Path.Combine(root,"invalid-result.json"),(code,token)=>Task.FromResult(Name("OSL")),null,0))
        {
            resolver.Request("GOT");await Task.Delay(100);Check(resolver.Get("GOT")==null,"Mismatched response code accepted");
        }
        var refreshedName=new TaskCompletionSource<ResolvedDestination>();
        using(var resolver=new DestinationResolver(Path.Combine(root,"refresh-cache.json"),(code,token)=>refreshedName.Task,null,0))
        using(var feed=new AirportFeed(resolver))
        {
            var records=new List<Dictionary<string,object>>{Flight("GOT","")};
            typeof(AirportFeed).GetField("latestRecords",BindingFlags.NonPublic|BindingFlags.Instance).SetValue(feed,records);
            Check(feed.Parse(records).Single().Destination=="GOT","Unexpected pre-lookup Chinese label");
            List<Departure> updated;
            Check(!feed.TryGetDestinationUpdates(out updated),"Spurious name update");
            refreshedName.SetResult(Name("GOT"));await Until(()=>resolver.Revision==1);
            Check(feed.TryGetDestinationUpdates(out updated)&&updated.Single().Destination=="哥德堡"&&updated.Single().NativeDestination=="Göteborg","Completed lookup did not relabel existing flight records");
            Check(!feed.TryGetDestinationUpdates(out updated),"Name update triggered repeatedly");
            Console.WriteLine("PASS: completed lookup relabels current flight data without waiting for another flight request");
        }
        int cancelled=0;
        var cancellable=new DestinationResolver(Path.Combine(root,"cancel-cache.json"),async (code,token)=>{try{await Task.Delay(10000,token);}catch(OperationCanceledException){Interlocked.Increment(ref cancelled);throw;}return Name(code);},null,0);
        cancellable.Request("GOT");await Task.Delay(80);cancellable.Dispose();await Until(()=>cancelled>0);
        Console.WriteLine("PASS: corrupt cache; ambiguous city rejection; stale cache retention; mismatched response rejection; cancellation");
    }
    static async Task Live()
    {
        string path=Path.Combine(root,"live-cache.json");
        using(var resolver=new DestinationResolver(path,null,null,1100))
        {
            var probe=(Task<ResolvedDestination>)typeof(DestinationResolver).GetMethod("QueryAsync",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(resolver,new object[]{"PER",CancellationToken.None});
            var probeResult=await probe;
            Check(probeResult!=null,"Query returned no usable served city for PER");
            Console.WriteLine("Direct query: "+probeResult.Chinese+" / "+probeResult.English+" / "+probeResult.Native);
            foreach(string code in new[]{"PER","GOT","FUK"})resolver.Request(code);
            var watch=Stopwatch.StartNew();
            while(new[]{"PER","GOT","FUK"}.Any(code=>resolver.Get(code)==null)&&watch.ElapsedMilliseconds<60000)await Task.Delay(100);
            foreach(string code in new[]{"PER","GOT","FUK"})
            {
                var value=resolver.Get(code);Check(value!=null,"Live lookup failed: "+code);
                Console.WriteLine(code+" => "+value.Chinese+" / "+value.English+" / "+value.Native+" ["+value.Locale+"] "+value.Source);
            }
            Check(resolver.Get("PER").Chinese=="珀斯"&&resolver.Get("PER").English=="Perth","PER city mismatch");
            Check(resolver.Get("GOT").Native=="Göteborg"&&resolver.Get("FUK").Locale=="ja","Live local-language mismatch");
        }
        Console.WriteLine("PASS: real public database airport-code queries and persistent cache");
    }
    static int Main(string[] args)
    {
        try { root=Path.GetFullPath(args[0]);Directory.CreateDirectory(root);if(args.Length>1&&args[1]=="--live")Live().GetAwaiter().GetResult();else Offline().GetAwaiter().GetResult();return 0; }
        catch(Exception e) { Console.WriteLine(e);return 1; }
    }
}
