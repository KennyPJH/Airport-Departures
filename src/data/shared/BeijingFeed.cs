using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace PkxDepartures
{
    internal sealed partial class BeijingFeed : IDisposable
    {
        private readonly HttpClient client = new HttpClient(new HttpClientHandler
        {
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
        }) { Timeout = TimeSpan.FromSeconds(18) };
        public BeijingFeed()
        {
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0");
        }

        private async Task<string> FetchAsync(Func<HttpRequestMessage> createRequest, CancellationToken token)
        {
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    using (var request = createRequest())
                    using (var response = await client.SendAsync(request, token).ConfigureAwait(false))
                    {
                        if (attempt == 0 && (int)response.StatusCode >= 500)
                        {
                            await Task.Delay(400, token).ConfigureAwait(false);
                            continue;
                        }
                        response.EnsureSuccessStatusCode();
                        return await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    }
                }
                catch (OperationCanceledException error)
                {
                    token.ThrowIfCancellationRequested();
                    if (attempt > 0) throw new IOException("北京机场航班查询超时", error);
                }
                catch (HttpRequestException error)
                {
                    token.ThrowIfCancellationRequested();
                    if (attempt > 0 || error.InnerException == null) throw;
                }
                await Task.Delay(400, token).ConfigureAwait(false);
            }
        }

        public void Dispose() { client.Dispose(); }
    }
}
