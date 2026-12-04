using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace LightFlowSync.Core
{
    /// <summary>
    /// Finds Hue bridges: Hue mDNS on the local network (port 5353) first, then
    /// the cloud lookup at discovery.meethue.com, which lists the local
    /// addresses of the bridges behind this home's internet address. The setup
    /// search uses both. Reconnecting asks mDNS every time and the cloud lookup
    /// at most once an hour (see NativeSyncService.Rediscover). Neither carries
    /// credentials, and a found address must still pass BridgeTrust before use.
    /// </summary>
    public static class BridgeDiscovery
    {
        public static PairingBridge[] All(CancellationToken token)
        {
            var addresses = Mdns(token);
            // Keep local results even when the optional internet fallback fails.
            foreach (string ip in Cloud(token))
            {
                if (addresses.Count >= 16) break;
                if (!addresses.Contains(ip)) addresses.Add(ip);
            }
            var bridges = new List<PairingBridge>();
            foreach (string ip in addresses.Take(16))
            {
                token.ThrowIfCancellationRequested();
                PairingBridge bridge = Probe(ip, token);
                if (bridge != null && !bridges.Any(b => string.Equals(b.Id, bridge.Id, StringComparison.OrdinalIgnoreCase)))
                    bridges.Add(bridge);
            }
            return bridges.OrderBy(b => b.Name, StringComparer.OrdinalIgnoreCase).ThenBy(b => b.Id).ToArray();
        }

        public static PairingBridge Probe(string ip, CancellationToken token)
        {
            if (!IPAddress.TryParse(ip, out var address) || IPAddress.IsLoopback(address)
                || address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any)) return null;
            try
            {
                // Identity discovery ONLY; application credentials are never attached.
                var handler = new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false };
                handler.ServerCertificateCustomValidationCallback = (request, cert, chain, errors) => true;
                using (var http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(4), MaxResponseContentBufferSize = 65536 })
                using (var response = http.GetAsync(new UriBuilder("https", address.ToString(), 443, "/api/config").Uri, token).GetAwaiter().GetResult())
                {
                    if (!response.IsSuccessStatusCode) return null;
                    using (var reader = new JsonTextReader(new System.IO.StringReader(response.Content.ReadAsStringAsync().GetAwaiter().GetResult())) { MaxDepth = 16 })
                    {
                        var config = JObject.Load(reader);
                        string id = config["bridgeid"]?.Type == JTokenType.String ? (string)config["bridgeid"] : null;
                        if (!SyncConfiguration.IsHex(id, 16)) return null;
                        return new PairingBridge(id.ToLowerInvariant(), address.ToString(),
                            config["name"]?.Type == JTokenType.String ? (string)config["name"] : null,
                            config["modelid"]?.Type == JTokenType.String ? (string)config["modelid"] : null);
                    }
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch (Exception) { return null; }
        }

        /// <summary>
        /// The address where the bridge with this id answers, from mDNS, or from
        /// the cloud lookup when <paramref name="cloud"/> is set. Null when not found.
        /// </summary>
        public static string Find(string expectedId, bool cloud, CancellationToken token)
        {
            foreach (string candidate in cloud ? Cloud(token) : Mdns(token))
                if (Matches(candidate, expectedId, token)) return candidate;
            return null;
        }

        /// <summary>The addresses the cloud lookup lists, or none when it cannot be reached.</summary>
        private static List<string> Cloud(CancellationToken token)
        {
            var addresses = new List<string>();
            try
            {
                using (var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false })
                    { Timeout = TimeSpan.FromSeconds(5), MaxResponseContentBufferSize = 65536 })
                using (var response = http.GetAsync("https://discovery.meethue.com/", token).GetAwaiter().GetResult())
                {
                    if (!response.IsSuccessStatusCode) return addresses;
                    var entries = JArray.Parse(response.Content.ReadAsStringAsync().GetAwaiter().GetResult());
                    foreach (var entry in entries.OfType<JObject>())
                    {
                        string ip = entry["internalipaddress"]?.Type == JTokenType.String ? (string)entry["internalipaddress"] : null;
                        if (IPAddress.TryParse(ip, out _) && !addresses.Contains(ip)) addresses.Add(ip);
                        if (addresses.Count >= 16) break;
                    }
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch (Exception) { /* no internet is normal */ }
            return addresses;
        }

        private static List<string> Mdns(CancellationToken token)
        {
            var addresses = new List<string>();
            var query = new List<byte> { 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0 };
            foreach (string label in new[] { "_hue", "_tcp", "local" })
            { query.Add((byte)label.Length); query.AddRange(Encoding.ASCII.GetBytes(label)); }
            query.AddRange(new byte[] { 0, 0, 12, 0, 1 });
            try
            {
                using (var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp))
                {
                    socket.SendTo(query.ToArray(), new IPEndPoint(IPAddress.Parse("224.0.0.251"), 5353));
                    double deadline = MonotonicClock.Instance.Now + 3;
                    var buffer = new byte[4096];
                    while (MonotonicClock.Instance.Now < deadline)
                    {
                        token.ThrowIfCancellationRequested();
                        if (!socket.Poll(100000, SelectMode.SelectRead)) continue;
                        EndPoint from = new IPEndPoint(IPAddress.Any, 0);
                        int length = socket.ReceiveFrom(buffer, ref from);
                        if (Encoding.ASCII.GetString(buffer, 0, length).IndexOf("hue", StringComparison.OrdinalIgnoreCase) < 0) continue;
                        string ip = ((IPEndPoint)from).Address.ToString();
                        if (!addresses.Contains(ip) && addresses.Count < 16) addresses.Add(ip);
                    }
                }
            }
            catch (SocketException) { }
            return addresses;
        }

        private static bool Matches(string ip, string expectedId, CancellationToken token)
        {
            try
            {
                // Deliberately unauthenticated, as in Python's discovery probe.
                // No application key is attached and redirects are refused.
                var handler = new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false };
                handler.ServerCertificateCustomValidationCallback = (request, cert, chain, errors) => true;
                using (var http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(4), MaxResponseContentBufferSize = 65536 })
                using (var response = http.GetAsync(new UriBuilder("https", ip, 443, "/api/config").Uri, token).GetAwaiter().GetResult())
                {
                    if (!response.IsSuccessStatusCode) return false;
                    JObject config = JObject.Parse(response.Content.ReadAsStringAsync().GetAwaiter().GetResult());
                    return string.Equals((string)config["bridgeid"], expectedId, StringComparison.OrdinalIgnoreCase);
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch (Exception) { return false; }
        }
    }
}
