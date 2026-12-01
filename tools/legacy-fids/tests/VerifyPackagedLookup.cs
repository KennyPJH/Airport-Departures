using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
class VerifyPackagedLookup
{
    const BindingFlags Flags=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static;
    static object Call(object value,string method,params object[] args){return value.GetType().GetMethod(method,Flags).Invoke(value,args);}
    static string Property(object value,string name){return Convert.ToString(value.GetType().GetProperty(name).GetValue(value,null));}
    static void Check(bool condition,string message){if(!condition)throw new Exception(message);}
    static async Task Run(string[] args)
    {
        var assembly=Assembly.LoadFile(Path.GetFullPath(args[0]));
        Check(assembly.GetName().Version.ToString()=="1.4.0.0","Unexpected packaged version");
        var resolverType=assembly.GetType("PkxDepartures.DestinationResolver",true);
        string cache=Path.Combine(Path.GetFullPath(args[1]),"packaged-cache.json");
        using(var resolver=(IDisposable)Activator.CreateInstance(resolverType,Flags,null,new object[]{cache,null,null,1100},null))
        {
            Call(resolver,"Request","GOT");
            var timer=Stopwatch.StartNew();object name=null;
            while((name=Call(resolver,"Get","GOT"))==null&&timer.ElapsedMilliseconds<25000)await Task.Delay(100);
            Check(name!=null,"Packaged background lookup failed");
            Check(Property(name,"Chinese")=="哥德堡"&&Property(name,"Native")=="Göteborg","Packaged name mismatch");
            for(int i=0;i<30&&!File.Exists(cache);i++)await Task.Delay(50);
            Check(File.Exists(cache),"Packaged cache missing");
            var feedType=assembly.GetType("PkxDepartures.AirportFeed",true);
            using(var feed=(IDisposable)Activator.CreateInstance(feedType,Flags,null,new object[]{resolver},null))
            {
                var input=new List<Dictionary<string,object>> { new Dictionary<string,object> {{"depAirportCode","CAN"},{"depTerminal","T2"},{"flightTask","W/Z"},{"depScheduledDate",1795356000000L},{"flightNo","CZ1234"},{"airlineCode","CZ"},{"arrAirportCode","GOT"},{"transferAirportCode","PER"},{"flyType","2401"}} };
                var rows=(IList)Call(feed,"Parse",input);var flight=rows[0];
                Check((string)flight.GetType().GetField("Destination").GetValue(flight)=="哥德堡 / 珀斯","Packaged CN route label mismatch");
                Check((string)flight.GetType().GetField("NativeDestination").GetValue(flight)=="Göteborg / Perth","Packaged native route label mismatch");
            }
            Console.WriteLine("PASS: packaged 1.4.0 executable; real background query; cache write; new destination and PER via names");
        }
    }
    static int Main(string[] args){try{Run(args).GetAwaiter().GetResult();return 0;}catch(Exception e){Console.WriteLine(e);return 1;}}
}
