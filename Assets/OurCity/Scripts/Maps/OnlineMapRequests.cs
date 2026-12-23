using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace OurCity.Maps
{
    internal sealed class MapProviderSettings
    {
        public string Geoapify = "", VWorld = "", Domain = "";

        public static MapProviderSettings Load() => new MapProviderSettings
        {
            Geoapify = PlayerPrefs.GetString("GeoapifyKey"),
            VWorld = PlayerPrefs.GetString("VWorldKey"),
            Domain = PlayerPrefs.GetString("VWorldDomain")
        };

        public void Save()
        {
            PlayerPrefs.SetString("GeoapifyKey", Geoapify.Trim());
            PlayerPrefs.SetString("VWorldKey", VWorld.Trim());
            PlayerPrefs.SetString("VWorldDomain", Domain.Trim());
            PlayerPrefs.Save();
        }

        public void RequireGeoapify()
        {
            if (string.IsNullOrWhiteSpace(Geoapify))
                throw new InvalidDataException("Enter a Geoapify key in Settings → Map Providers.");
        }

        public void RequireBuildings()
        {
            if (string.IsNullOrWhiteSpace(VWorld))
                throw new InvalidDataException("Enter a VWorld key authorized for GIS Building WFS in Settings → Map Providers.");
        }
    }

    internal static class OnlineMapRequests
    {
        static readonly HttpClient Client = new HttpClient(new HttpClientHandler
        {
            AllowAutoRedirect = false, AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
        }) { Timeout = Timeout.InfiniteTimeSpan };

        public static string Escape(string text) => Uri.EscapeDataString(text);

        public static async Task<byte[]> Get(string url, string service, int byteLimit, CancellationToken cancellation,
            Action<int> observeStatus = null, Action<byte[]> observePartial = null, Action<bool> observeAttempt = null)
        {
            for (int attempt = 0; attempt < 3; attempt++)
            {
                cancellation.ThrowIfCancellationRequested();
                observeAttempt?.Invoke(attempt != 0);
                using var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
                budget.CancelAfter(TimeSpan.FromSeconds(16));
                try
                {
                    using var response = await Client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, budget.Token)
                        .ConfigureAwait(false);
                    int status = (int)response.StatusCode;
                    observeStatus?.Invoke(status);
                    if (status == 401 || status == 403)
                        throw new InvalidDataException(service + " denied access. Check the API key, service entitlement and registered domain.");
                    if (status == 429)
                        throw new InvalidDataException(service + " quota or rate limit reached. Check usage or try again later.");
                    if (status >= 500 || status == 408) throw new HttpRequestException();
                    if (!response.IsSuccessStatusCode)
                        throw new InvalidDataException($"{service} returned HTTP {status}. Verify service configuration or coverage.");
                    if (response.Content.Headers.ContentLength > byteLimit)
                        throw new InvalidDataException(service + " response exceeded the supported size. Try a smaller radius.");
                    using var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
                    using var abortRead = budget.Token.Register(stream.Dispose);
                    using var bytes = new MemoryStream();
                    var buffer = new byte[16384];
                    try
                    {
                        int n;
                        while ((n = await stream.ReadAsync(buffer, 0, buffer.Length, budget.Token).ConfigureAwait(false)) != 0)
                        {
                            if (bytes.Length + n > byteLimit)
                                throw new InvalidDataException(service + " response exceeded the supported size. Try a smaller radius.");
                            bytes.Write(buffer, 0, n);
                        }
                        budget.Token.ThrowIfCancellationRequested();
                        return bytes.ToArray();
                    }
                    catch (Exception ex) when (observePartial != null && bytes.Length > 0 &&
                        !cancellation.IsCancellationRequested && IsTransient(ex))
                    {
                        observePartial(bytes.ToArray());
                        throw;
                    }
                }
                catch (Exception ex) when (IsTransient(ex))
                {
                    cancellation.ThrowIfCancellationRequested();
                    if (attempt == 2)
                        throw new InvalidDataException(service + " is unavailable or timed out. Check the connection and retry.");
                }
                await Task.Delay(450 * (attempt + 1), cancellation).ConfigureAwait(false);
            }
            throw new InvalidDataException(service + " request failed.");
        }

        static bool IsTransient(Exception ex) => ex is HttpRequestException || ex is OperationCanceledException ||
            ex is ObjectDisposedException || (ex is IOException && !(ex is InvalidDataException));
    }
}
