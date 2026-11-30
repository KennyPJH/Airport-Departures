using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Authentication;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace PekFlightNetwork
{
    internal sealed class FlightDay
    {
        internal DateTime Date, FetchedUtc;
        internal string Json;
        internal bool Complete;
        internal int SlotMask;
    }
    internal sealed class FeedException : IOException
    {
        internal readonly bool Retryable;
        internal FeedException(string message, bool retryable) : base(message) { Retryable = retryable; }
    }

    // Normal public HTTP session only; no challenge emulation or certificate validation bypass.
    internal sealed class FlightTransport : IDisposable
    {
        private static readonly Uri Endpoint = new Uri("https://www.bcia.com.cn/bcia/flight/coloudflightlist");
        private const int MaximumBytes = 20000000;
        private readonly string terminal, directory;
        private readonly Func<HttpClient> factory;
        private readonly int headerMs, bodyMs, retryMs;
        private readonly bool timeSlices;
        private readonly SemaphoreSlim network = new SemaphoreSlim(1, 1);
        private readonly CancellationTokenSource stopping = new CancellationTokenSource();
        private readonly object logLock = new object();
        private HttpClient client;
        private DateTime sessionStarted;
        private bool disposed;
        internal string LastError { get; private set; }
        internal string LogPath { get { return Path.Combine(directory, "connection.log"); } }
        internal FlightTransport(string terminal, string cacheDirectory = null, Func<HttpClient> clientFactory = null,
            int headerTimeoutMs = 45000, int bodyTimeoutMs = 60000, int retryDelayMs = 1200, bool useTimeSlices = true)
        {
            this.terminal = terminal;
            directory = cacheDirectory ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PEK-" + terminal + "-Departures");
            factory = clientFactory ?? CreateClient;
            headerMs = headerTimeoutMs; bodyMs = bodyTimeoutMs; retryMs = retryDelayMs;
            timeSlices = useTimeSlices;
            LastError = "";
        }
        private static HttpClient CreateClient()
        {
            var handler = new HttpClientHandler { AllowAutoRedirect = false, UseCookies = true,
                CookieContainer = new CookieContainer(), SslProtocols = SslProtocols.Tls12,
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate };
            var http = new HttpClient(handler);
            http.DefaultRequestHeaders.Referrer = new Uri("https://www.bcia.com.cn/hbsk.html");
            http.DefaultRequestHeaders.Add("X-Requested-With", "XMLHttpRequest");
            http.DefaultRequestHeaders.UserAgent.ParseAdd("PEK-Departure-Board/1.3");
            http.DefaultRequestHeaders.Accept.ParseAdd("application/json");
            http.DefaultRequestHeaders.ExpectContinue = false;
            return http;
        }
        private void ResetClient()
        {
            if (client != null) client.Dispose();
            client = factory(); client.Timeout = Timeout.InfiniteTimeSpan;
            sessionStarted = DateTime.UtcNow;
        }
        internal async Task<FlightDay> FetchAsync(int offset, CancellationToken cancellation, Action<FlightDay> progress = null)
        {
            using (var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellation, stopping.Token))
            {
                var token = linked.Token;
                await network.WaitAsync(token).ConfigureAwait(false);
                try
                {
                    int attempts = timeSlices ? 1 : offset == 0 ? 2 : 1;
                    for (int attempt = 0; attempt < attempts; attempt++)
                    {
                        token.ThrowIfCancellationRequested();
                        var elapsed = Stopwatch.StartNew();
                        try
                        {
                            if (client == null || attempt > 0 || DateTime.UtcNow - sessionStarted > TimeSpan.FromMinutes(10)) ResetClient();
                            DateTime date = BeijingTime().Date.AddDays(offset);
                            string json = timeSlices ? await ReadSlicesAsync(offset, date, token, progress).ConfigureAwait(false) : await SendAsync(offset, token).ConfigureAwait(false);
                            if (date != BeijingTime().Date.AddDays(offset) && Validate(json, BeijingTime().Date.AddDays(offset))) date = BeijingTime().Date.AddDays(offset);
                            if (!Validate(json, date)) throw new FeedException("官网未返回有效的" + terminal + "出港列表", true);
                            var day = new FlightDay { Json = json, Date = date, FetchedUtc = DateTime.UtcNow, Complete = true, SlotMask = 4095 };
                            Save(day);
                            LastError = "";
                            Log("day=" + offset + " attempt=" + (attempt + 1) + " OK bytes=" + Encoding.UTF8.GetByteCount(json) + " ms=" + elapsed.ElapsedMilliseconds);
                            return day;
                        }
                        catch (Exception error)
                        {
                            token.ThrowIfCancellationRequested();
                            if (!(error is IOException) && !(error is HttpRequestException) && !(error is OperationCanceledException)) throw;
                            LastError = error is OperationCanceledException ? "官网连接超时" : error.Message;
                            Log("day=" + offset + " attempt=" + (attempt + 1) + " FAILED ms=" + elapsed.ElapsedMilliseconds + " " + error.GetType().Name + ": " + error.Message);
                            var known = error as FeedException;
                            if (attempt + 1 == attempts || (known != null && !known.Retryable))
                            {
                                if (client != null) client.Dispose();
                                client = null;
                                throw new FeedException(LastError, false);
                            }
                        }
                        await Task.Delay(retryMs, token).ConfigureAwait(false);
                    }
                    throw new FeedException("未能读取官网航班", false);
                }
                finally { network.Release(); }
            }
        }
        private async Task<string> ReadSlicesAsync(int offset, DateTime date, CancellationToken cancellation, Action<FlightDay> progress)
        {
            var records = new List<object>();
            int current = BeijingTime().Hour / 2;
            // All dates contain all twelve periods. Tomorrow starts with midnight/morning;
            // yesterday starts with late departures, without dropping the rest of either day.
            var slots = Enumerable.Range(0,12).OrderBy(s => (s-(offset==0?current:offset<0?8:0)+12)%12).ToArray();
            int mask=0;
            var failedSlots=new List<int>();
            foreach (int slot in slots)
            {
                bool completed = false;
                int attempts = 2;
                for (int attempt = 0; attempt < attempts && !completed; attempt++)
                {
                    var elapsed = Stopwatch.StartNew();
                    try
                    {
                        if (attempt > 0) ResetClient();
                        int apiDay=(date-BeijingTime().Date).Days;
                        if(apiDay < -1 || apiDay > 1)throw new FeedException("目标日期已超出官网查询范围",false);
                        string text = await SendAsync(apiDay, cancellation, slot).ConfigureAwait(false);
                        var root = new JavaScriptSerializer { MaxJsonLength = MaximumBytes }.DeserializeObject(text) as Dictionary<string,object>;
                        object error, data;
                        if (root == null || !root.TryGetValue("error_no",out error) || Convert.ToString(error,CultureInfo.InvariantCulture)!="0" ||
                            !root.TryGetValue("data",out data) || (data!=null && !(data is object[]))) throw new FeedException("官网时段列表格式错误",true);
                        foreach (var row in ((object[])data??new object[0]).OfType<Dictionary<string,object>>())
                        {
                            DateTime scheduled;
                            if (DateTime.TryParse(Field(row,"plan_dep_time"),CultureInfo.InvariantCulture,DateTimeStyles.AllowWhiteSpaces,out scheduled) &&
                                scheduled.Date == date && scheduled.Hour/2 == slot) records.Add(row);
                        }
                        completed = true;
                        Log("day="+offset+" slot="+slot+" attempt="+(attempt+1)+" OK ms="+elapsed.ElapsedMilliseconds);
                    }
                    catch (Exception error)
                    {
                        cancellation.ThrowIfCancellationRequested();
                        if (!(error is IOException) && !(error is HttpRequestException) && !(error is OperationCanceledException) &&
                            !(error is ArgumentException) && !(error is InvalidOperationException)) throw;
                        Log("day="+offset+" slot="+slot+" attempt="+(attempt+1)+" FAILED ms="+elapsed.ElapsedMilliseconds+" "+error.Message);
                        var known=error as FeedException;
                        if(known!=null&&!known.Retryable)throw new FeedException(error.Message,false);
                        if(attempt+1==attempts){failedSlots.Add(slot);break;}
                    }
                    if (!completed) await Task.Delay(retryMs,cancellation).ConfigureAwait(false);
                }
                if(!completed)continue;
                mask |= 1<<slot;
                if(progress!=null)
                {
                    string partial=EncodeDay(records,mask);
                    if(Validate(partial,date))progress(new FlightDay{Date=date,Json=partial,FetchedUtc=DateTime.UtcNow,Complete=mask==4095,SlotMask=mask});
                }
            }
            if(failedSlots.Count>0)throw new FeedException("部分时段暂未读取："+string.Join(",",failedSlots)+"；其余时段已补入显示",false);
            return EncodeDay(records,mask);
        }
        private static string EncodeDay(List<object> records,int mask)
        {
            return new JavaScriptSerializer { MaxJsonLength = MaximumBytes }.Serialize(new Dictionary<string,object> {
                {"error_no",0},{"data",records.ToArray()},{"_screen_slot_mask",mask},{"_screen_complete_day",mask==4095} });
        }
        private async Task<string> SendAsync(int offset, CancellationToken cancellation, int slot = -1)
        {
            for (int redirect = 0; redirect < 4; redirect++)
            using (var request = new HttpRequestMessage(HttpMethod.Post, Endpoint))
            using (var headers = CancellationTokenSource.CreateLinkedTokenSource(cancellation))
            {
                request.Content = new FormUrlEncodedContent(new Dictionary<string, string> { {"direction","0"},{"con",""},
                    {"date",offset.ToString(CultureInfo.InvariantCulture)},{"time",slot.ToString(CultureInfo.InvariantCulture)} });
                headers.CancelAfter(offset == 0 && slot < 0 ? headerMs : Math.Min(headerMs, 20000));
                HttpResponseMessage response;
                try { response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, headers.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) { cancellation.ThrowIfCancellationRequested(); throw new FeedException("官网响应超时（连接／响应头）", true); }
                headers.CancelAfter(Timeout.Infinite);
                using (response)
                {
                    int status = (int)response.StatusCode;
                    if (status == 307 || status == 308)
                    {
                        var location = response.Headers.Location;
                        if (location == null || new Uri(Endpoint, location) != Endpoint)
                            throw new FeedException("官网返回了不支持的跳转地址", false);
                        Log("day=" + offset + " normal session redirect=" + status);
                        continue;
                    }
                    if (!response.IsSuccessStatusCode)
                        throw new FeedException("官网 HTTP " + status, status == 408 || status == 429 || status >= 500);
                    using (var body = CancellationTokenSource.CreateLinkedTokenSource(cancellation))
                    {
                        body.CancelAfter(offset == 0 ? bodyMs : Math.Min(bodyMs, 30000));
                        using (body.Token.Register(() => response.Dispose()))
                        try
                        {
                            using (var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                            using (var data = new MemoryStream())
                            {
                                var buffer = new byte[32768]; int count;
                                while ((count = await stream.ReadAsync(buffer, 0, buffer.Length, body.Token).ConfigureAwait(false)) > 0)
                                {
                                    data.Write(buffer, 0, count);
                                    if (data.Length > MaximumBytes) throw new FeedException("官网响应超过安全大小限制", false);
                                }
                                return Encoding.UTF8.GetString(data.ToArray()).TrimStart('\ufeff');
                            }
                        }
                        catch (Exception error)
                        {
                            cancellation.ThrowIfCancellationRequested();
                            if (body.IsCancellationRequested) throw new FeedException("官网航班列表下载超时", true);
                            if (error is ObjectDisposedException) throw new FeedException("官网连接已断开", true);
                            throw;
                        }
                    }
                }
            }
            throw new FeedException("官网会话跳转未完成", true);
        }
        internal bool Validate(string json, DateTime expected)
        {
            try
            {
                var root = new JavaScriptSerializer { MaxJsonLength = MaximumBytes }.DeserializeObject(json) as Dictionary<string, object>;
                object error, rows;
                if (root == null || !root.TryGetValue("error_no", out error) || Convert.ToString(error, CultureInfo.InvariantCulture) != "0" ||
                    !root.TryGetValue("data", out rows) || !(rows is object[])) return false;
                foreach (var row in ((object[])rows).OfType<Dictionary<string, object>>())
                {
                    DateTime scheduled;
                    if (Field(row,"dep_terminal") == terminal && Field(row,"dep_airport") == "PEK" && Field(row,"flight_mvin") == "D" &&
                        DateTime.TryParse(Field(row,"plan_dep_time"), CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out scheduled) && scheduled.Date == expected) return true;
                }
            }
            catch (ArgumentException) { }
            catch (InvalidOperationException) { }
            return false;
        }
        private static string Field(Dictionary<string, object> row, string key)
        {
            object value; return row.TryGetValue(key, out value) ? Convert.ToString(value, CultureInfo.InvariantCulture) : "";
        }
        internal FlightDay Cached(DateTime date)
        {
            try
            {
                string path = Path.Combine(directory, date.ToString("yyyyMMdd") + ".json");
                var file = new FileInfo(path);
                if (!file.Exists || file.Length > MaximumBytes || file.LastWriteTimeUtc > DateTime.UtcNow.AddMinutes(5) ||
                    file.LastWriteTimeUtc < DateTime.UtcNow.AddHours(-18)) return null;
                string json = File.ReadAllText(path, Encoding.UTF8);
                if (Validate(json, date))
                {
                    var metadata=new JavaScriptSerializer{MaxJsonLength=MaximumBytes}.DeserializeObject(json) as Dictionary<string,object>;
                    object complete,mask;int slots=0;
                    bool full=metadata.TryGetValue("_screen_complete_day",out complete)&&complete is bool&&(bool)complete;
                    if(metadata.TryGetValue("_screen_slot_mask",out mask))int.TryParse(Convert.ToString(mask,CultureInfo.InvariantCulture),out slots);
                    return new FlightDay { Json = json, Date = date, FetchedUtc = file.LastWriteTimeUtc, Complete=full, SlotMask=slots };
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return null;
        }
        private void Save(FlightDay day)
        {
            string temporary = null;
            try
            {
                Directory.CreateDirectory(directory);
                string path = Path.Combine(directory, day.Date.ToString("yyyyMMdd") + ".json");
                temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                File.WriteAllText(temporary, day.Json, new UTF8Encoding(false));
                if (File.Exists(path)) File.Replace(temporary, path, null); else File.Move(temporary, path);
                foreach (string old in Directory.GetFiles(directory, "????????.json"))
                {
                    DateTime date;
                    if (DateTime.TryParseExact(Path.GetFileNameWithoutExtension(old), "yyyyMMdd", CultureInfo.InvariantCulture,
                        DateTimeStyles.None, out date) && date < BeijingTime().Date.AddDays(-2)) File.Delete(old);
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            finally
            {
                try { if (temporary != null && File.Exists(temporary)) File.Delete(temporary); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
        internal void Log(string text)
        {
            lock (logLock)
            try
            {
                Directory.CreateDirectory(directory);
                if (File.Exists(LogPath) && new FileInfo(LogPath).Length > 250000)
                    File.WriteAllText(LogPath, "Log rotated\r\n", Encoding.UTF8);
                File.AppendAllText(LogPath, DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(8)).ToString("yyyy-MM-dd HH:mm:ss zzz") +
                    " " + terminal + " " + text.Replace('\r',' ').Replace('\n',' ') + "\r\n", Encoding.UTF8);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        internal static DateTime BeijingTime() { return DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(8)).DateTime; }
        public void Dispose()
        {
            if (disposed) return;
            disposed = true; stopping.Cancel();
            if (client != null) client.Dispose();
        }
    }
}
