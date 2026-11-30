using System;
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

namespace PkxDepartures
{
    internal sealed class ResolvedDestination
    {
        public string Code { get; set; }
        public string Chinese { get; set; }
        public string English { get; set; }
        public string Native { get; set; }
        public string Locale { get; set; }
        public string Source { get; set; }
        public long CheckedUtcTicks { get; set; }
    }

    // Independent of the flight connection: slow/failed name lookups cannot blank the board.
    internal sealed class DestinationResolver : IDisposable
    {
        private readonly object gate = new object();
        private readonly Dictionary<string, ResolvedDestination> entries = new Dictionary<string, ResolvedDestination>();
        private readonly Dictionary<string, int> failures = new Dictionary<string, int>();
        private readonly Dictionary<string, DateTime> retryAt = new Dictionary<string, DateTime>();
        private readonly HashSet<string> pending = new HashSet<string>();
        private readonly Queue<string> queue = new Queue<string>();
        private readonly CancellationTokenSource stopping = new CancellationTokenSource();
        private readonly HttpClient client;
        private readonly string cachePath;
        private readonly Func<string, CancellationToken, Task<ResolvedDestination>> lookup;
        private readonly Func<DateTime> utcNow;
        private readonly int requestGap;
        private bool running, disposed;
        private int revision;

        internal DestinationResolver() : this(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "CAN-T3-Departures", "destination-cache.json"), null, null, 1100) { }

        internal DestinationResolver(string path, Func<string, CancellationToken, Task<ResolvedDestination>> fetch,
            Func<DateTime> clock, int gap)
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            cachePath = path;
            utcNow = clock ?? (() => DateTime.UtcNow);
            requestGap = gap;
            client = new HttpClient(new HttpClientHandler { AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate });
            client.Timeout = TimeSpan.FromSeconds(15);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("CAN-T3-Departures/1.0 (public airport city-name lookup)");
            client.DefaultRequestHeaders.Accept.ParseAdd("application/sparql-results+json");
            lookup = fetch ?? QueryAsync;
            Load();
        }

        internal int Revision { get { lock (gate) return revision; } }

        internal ResolvedDestination Get(string code)
        {
            ResolvedDestination name;
            lock (gate) return code != null && entries.TryGetValue(code, out name) ? name : null;
        }

        internal void Request(string code)
        {
            if (!ValidCode(code)) return;
            lock (gate)
            {
                if (disposed || pending.Contains(code) || pending.Count >= 128) return;
                ResolvedDestination old;
                if (entries.TryGetValue(code, out old) && new DateTime(old.CheckedUtcTicks, DateTimeKind.Utc).AddDays(30) > utcNow()) return;
                DateTime next;
                if (retryAt.TryGetValue(code, out next) && next > utcNow()) return;
                pending.Add(code);
                queue.Enqueue(code);
                if (!running)
                {
                    running = true;
                    Task.Run((Func<Task>)RunAsync);
                }
            }
        }

        private async Task RunAsync()
        {
            while (true)
            {
                string code;
                lock (gate)
                {
                    if (disposed || queue.Count == 0) { running = false; return; }
                    code = queue.Dequeue();
                }
                ResolvedDestination result = null;
                try { result = await lookup(code, stopping.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) { }
                catch (HttpRequestException) { }
                catch (IOException) { }
                catch (InvalidOperationException) { }
                catch (ArgumentException) { }
                catch (KeyNotFoundException) { }
                catch (FormatException) { }
                catch (OverflowException) { }
                bool save = false;
                lock (gate)
                {
                    pending.Remove(code);
                    if (disposed) { running = false; return; }
                    if (ValidEntry(result) && result.Code == code)
                    {
                        result.CheckedUtcTicks = utcNow().Ticks;
                        entries[code] = result;
                        failures.Remove(code);
                        retryAt.Remove(code);
                        revision++;
                        save = true;
                    }
                    else
                    {
                        int count;
                        failures.TryGetValue(code, out count);
                        failures[code] = ++count;
                        int[] minutes = { 5, 15, 60, 360, 1440 };
                        retryAt[code] = utcNow().AddMinutes(minutes[Math.Min(count - 1, minutes.Length - 1)]);
                    }
                }
                if (save) Save();
                try { await Task.Delay(requestGap, stopping.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) { lock (gate) running = false; return; }
            }
        }

        private async Task<ResolvedDestination> QueryAsync(string code, CancellationToken cancellation)
        {
            // Exact airport IATA claim and a served human settlement; never use the country or region as a city.
            string query = "SELECT DISTINCT ?city ?countryCode ?iso ?name ?nativeName WHERE { " +
                "?airport wdt:P238 \"" + code + "\"; wdt:P931 ?city; wdt:P17 ?country. " +
                "FILTER EXISTS { ?city wdt:P31/wdt:P279* wd:Q486972. } " +
                "OPTIONAL { ?country wdt:P297 ?countryCode. } " +
                "OPTIONAL { ?country wdt:P37 ?language. ?language wdt:P218 ?iso. } " +
                "OPTIONAL { ?city wdt:P1705 ?nativeName. } ?city rdfs:label ?name. " +
                "FILTER(LANG(?name) IN (\"en\",\"zh-hans\",\"zh-cn\",\"zh\",\"zh-hant\",\"zh-tw\") || LANG(?name)=?iso) } LIMIT 500";
            string url = "https://query.wikidata.org/sparql?format=json&query=" + Uri.EscapeDataString(query);
            using (var response = await client.GetAsync(url, cancellation).ConfigureAwait(false))
            {
                response.EnsureSuccessStatusCode();
                string json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                return ParseResponse(code, json);
            }
        }

        internal static ResolvedDestination ParseResponse(string code, string json)
        {
            if (!ValidCode(code)) return null;
            var body = new JavaScriptSerializer { MaxJsonLength = 2000000 }.DeserializeObject(json) as Dictionary<string, object>;
            var results = ObjectAt(body, "results");
            object raw;
            if (results == null || !results.TryGetValue("bindings", out raw)) return null;
            var array = raw as object[];
            if (array == null || array.Length == 0 || array.Length >= 500) return null;
            var rows = array.OfType<Dictionary<string, object>>().ToList();
            // Ambiguous served cities are deliberately left to the airport's original data/manual mappings.
            var cities = rows.Select(r => Value(r, "city")).Distinct().ToArray();
            var countries = rows.Select(r => Value(r, "countryCode")).Distinct().ToArray();
            if (cities.Length != 1 || !Regex.IsMatch(cities[0], @"^https?://www\.wikidata\.org/entity/Q[0-9]+$") || countries.Length != 1 || !Regex.IsMatch(countries[0], "^[A-Z]{2}$")) return null;
            var labels = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var nativeNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var row in rows)
            {
                PutLabel(labels, row, "name");
                PutLabel(nativeNames, row, "nativeName");
            }
            string cn = Label(labels, "zh-hans", "zh-cn", "zh"), en = Label(labels, "en");
            var languages = rows.Select(r => Value(r, "iso")).Where(l => Regex.IsMatch(l, "^[a-z]{2,3}$")).Distinct().OrderBy(l => l).ToArray();
            string locale = PreferredLocale(countries[0], languages);
            string local = locale == "zh-Hant" ? Label(labels, "zh-tw", "zh-hant", "zh") : Label(labels, locale);
            if (local.Length == 0) local = Label(nativeNames, locale);
            if (local.Length == 0) local = en;
            if (locale == "zh") local = cn;
            cn = CleanCity(cn);
            if (cn.Length > 2 && cn.EndsWith("市", StringComparison.Ordinal)) cn = cn.Substring(0, cn.Length - 1);
            if (locale == "zh") local = cn;
            return new ResolvedDestination { Code = code, Chinese = cn, English = CleanCity(en),
                Native = CleanCity(local), Locale = locale,
                Source = "https://www.wikidata.org/wiki/" + cities[0].Substring(cities[0].LastIndexOf('/') + 1) };
        }

        private static string PreferredLocale(string country, string[] languages)
        {
            // Match existing destination-language choices for countries with several official languages.
            var preferred = new Dictionary<string, string> { {"CN","zh"},{"TW","zh-Hant"},{"HK","zh-Hant"},{"MO","zh-Hant"},
                {"SG","ms"},{"KE","sw"},{"TZ","sw"},{"IN","hi"},{"PK","ur"},{"CA","en"},{"AU","en"},{"US","en"},{"GB","en"},
                {"NZ","en"},{"IE","en"},{"ZA","en"},{"BE","nl"},{"CH","de"},{"FI","fi"},{"NO","nb"} };
            string chosen;
            if (preferred.TryGetValue(country, out chosen)) return chosen;
            return languages.Length == 0 ? "en" : languages[0];
        }

        private static string CleanCity(string text)
        {
            return Regex.Replace(text ?? "", @"\s*[（(].*?[)）]", "").Trim();
        }
        private static Dictionary<string, object> ObjectAt(Dictionary<string, object> d, string key)
        {
            object value; return d != null && d.TryGetValue(key, out value) ? value as Dictionary<string, object> : null;
        }
        private static string Value(Dictionary<string, object> d, string key)
        {
            var item = ObjectAt(d, key); object value;
            return item != null && item.TryGetValue("value", out value) ? Convert.ToString(value, CultureInfo.InvariantCulture) : "";
        }
        private static void PutLabel(Dictionary<string, string> labels, Dictionary<string, object> row, string key)
        {
            var item = ObjectAt(row, key); object language;
            if (item == null || !item.TryGetValue("xml:lang", out language)) return;
            string value = Value(row, key);
            if (value.Length > 0) labels[Convert.ToString(language, CultureInfo.InvariantCulture)] = value;
        }
        private static string Label(Dictionary<string, string> labels, params string[] languages)
        {
            foreach (string language in languages) { string text; if (labels.TryGetValue(language, out text)) return text; }
            return "";
        }
        private static bool ValidCode(string code) { return code != null && Regex.IsMatch(code, "^[A-Z]{3}$"); }
        private static bool ValidText(string text)
        {
            return !string.IsNullOrWhiteSpace(text) && text.Length <= 180 && !Regex.IsMatch(text, @"[<>\r\n\t\x00-\x1f]") && !Regex.IsMatch(text, "^[A-Z]{3}$");
        }
        private static bool ValidEntry(ResolvedDestination entry)
        {
            return entry != null && ValidCode(entry.Code) && ValidText(entry.Chinese) && Regex.IsMatch(entry.Chinese, @"[\u3400-\u9fff]") &&
                ValidText(entry.English) && ValidText(entry.Native) && entry.Locale != null && Regex.IsMatch(entry.Locale, "^[a-z]{2,3}(-Hant)?$") &&
                entry.Source != null && Regex.IsMatch(entry.Source, @"^https://www\.wikidata\.org/wiki/Q[0-9]+$");
        }

        private void Load()
        {
            try
            {
                if (!File.Exists(cachePath) || new FileInfo(cachePath).Length > 2000000) return;
                var cached = new JavaScriptSerializer { MaxJsonLength = 2000000 }.Deserialize<ResolvedDestination[]>(File.ReadAllText(cachePath, Encoding.UTF8));
                if (cached == null) return;
                foreach (var entry in cached.Take(5000))
                    if (ValidEntry(entry) && entry.CheckedUtcTicks > DateTime.MinValue.Ticks && entry.CheckedUtcTicks <= utcNow().AddDays(1).Ticks)
                        entries[entry.Code] = entry;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (ArgumentException) { }
            catch (InvalidOperationException) { }
        }

        private void Save()
        {
            string temporary = null;
            try
            {
                ResolvedDestination[] snapshot;
                lock (gate) snapshot = entries.Values.ToArray();
                Directory.CreateDirectory(Path.GetDirectoryName(cachePath));
                temporary = cachePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
                File.WriteAllText(temporary, new JavaScriptSerializer { MaxJsonLength = 2000000 }.Serialize(snapshot), new UTF8Encoding(false));
                if (File.Exists(cachePath)) File.Replace(temporary, cachePath, null);
                else File.Move(temporary, cachePath);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (ArgumentException) { }
            catch (InvalidOperationException) { }
            finally
            {
                try { if (temporary != null && File.Exists(temporary)) File.Delete(temporary); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        public void Dispose()
        {
            lock (gate) { if (disposed) return; disposed = true; }
            stopping.Cancel();
            client.Dispose();
        }
    }
}
