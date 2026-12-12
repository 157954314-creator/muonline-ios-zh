#nullable enable
using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Client.Main.Configuration;

namespace Client.Main.Networking
{
    /// <summary>
    /// Dynamically resolves the active mobile ConnectServer and Market HTTP endpoints from the OSS
    /// <c>version.json</c> manifest so the operator can migrate servers or switch behind a DDoS shield
    /// within seconds without requiring players to reinstall the APK.
    /// </summary>
    public static class ServerRouteResolver
    {
        public const string DefaultManifestUrl = "https://luopeng.oss-cn-beijing.aliyuncs.com/mobile/version.json";
        public const int DefaultConnectPort = 44415;
        public const int DefaultMarketPort = 5018;

        private static readonly object s_lock = new();
        private static readonly HttpClient s_http = new()
        {
            Timeout = TimeSpan.FromSeconds(3.5),
        };

        private static DateTime s_lastFetchUtc = DateTime.MinValue;
        private static string? s_resolvedHost;
        private static int s_resolvedPort;
        private static string? s_resolvedMarketHost;
        private static int s_resolvedMarketPort;
        private static List<ServerEndpointEntry> s_fallbacks = new();

        public sealed class ServerEndpointEntry
        {
            [JsonPropertyName("host")]
            public string? Host { get; set; }

            [JsonPropertyName("port")]
            public int Port { get; set; }

            [JsonPropertyName("marketHost")]
            public string? MarketHost { get; set; }

            [JsonPropertyName("marketPort")]
            public int MarketPort { get; set; }
        }

        private sealed class RouteManifestDto
        {
            [JsonPropertyName("serverHost")]
            public string? ServerHost { get; set; }

            [JsonPropertyName("serverPort")]
            public int ServerPort { get; set; }

            [JsonPropertyName("marketHost")]
            public string? MarketHost { get; set; }

            [JsonPropertyName("marketPort")]
            public int MarketPort { get; set; }

            [JsonPropertyName("fallbackServers")]
            public List<ServerEndpointEntry>? FallbackServers { get; set; }
        }

        public static bool ShouldUseDynamicRouting(MuOnlineSettings? settings)
        {
            return OperatingSystem.IsAndroid() ||
                   OperatingSystem.IsIOS() ||
                   (settings?.MobilePublicReleaseMode == true);
        }

        public static void SeedFromManifest(
            string? serverHost,
            int serverPort,
            string? marketHost,
            int marketPort,
            List<ServerEndpointEntry>? fallbacks = null)
        {
            lock (s_lock)
            {
                if (!string.IsNullOrWhiteSpace(serverHost))
                    s_resolvedHost = serverHost.Trim();
                if (serverPort > 0 && serverPort <= 65535)
                    s_resolvedPort = serverPort;
                if (!string.IsNullOrWhiteSpace(marketHost))
                    s_resolvedMarketHost = marketHost.Trim();
                if (marketPort > 0 && marketPort <= 65535)
                    s_resolvedMarketPort = marketPort;
                if (fallbacks != null)
                    s_fallbacks = fallbacks;
                s_lastFetchUtc = DateTime.UtcNow;
            }
        }

        public static void ApplyCachedToSettings(MuOnlineSettings? settings)
        {
            if (settings == null || !ShouldUseDynamicRouting(settings))
                return;

            lock (s_lock)
            {
                if (!string.IsNullOrWhiteSpace(s_resolvedHost))
                    settings.ConnectServerHost = s_resolvedHost;
                if (s_resolvedPort > 0 && s_resolvedPort <= 65535)
                    settings.ConnectServerPort = s_resolvedPort;
            }
        }

        public static async Task<bool> TryRefreshAsync(
            MuOnlineSettings? settings,
            bool force = false,
            CancellationToken ct = default)
        {
            if (settings == null || !ShouldUseDynamicRouting(settings))
                return false;

            if (!force)
            {
                lock (s_lock)
                {
                    if ((DateTime.UtcNow - s_lastFetchUtc).TotalSeconds < 30 && !string.IsNullOrWhiteSpace(s_resolvedHost))
                    {
                        ApplyCachedToSettings(settings);
                        return true;
                    }
                }
            }

            try
            {
                string manifestBase = !string.IsNullOrWhiteSpace(settings.MobileUpdateManifestUrl)
                    ? settings.MobileUpdateManifestUrl.Trim()
                    : DefaultManifestUrl;
                string sep = manifestBase.Contains('?') ? "&" : "?";
                string url = $"{manifestBase}{sep}rt={DateTimeOffset.UtcNow.ToUnixTimeSeconds()}";

                using var req = new HttpRequestMessage(HttpMethod.Get, url);
                req.Headers.TryAddWithoutValidation("Cache-Control", "no-cache");
                using var resp = await s_http.SendAsync(req, ct).ConfigureAwait(false);
                if (!resp.IsSuccessStatusCode)
                    return false;

                string json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                var dto = JsonSerializer.Deserialize<RouteManifestDto>(json);
                if (dto == null)
                    return false;

                SeedFromManifest(dto.ServerHost, dto.ServerPort, dto.MarketHost, dto.MarketPort, dto.FallbackServers);
                ApplyCachedToSettings(settings);
                return !string.IsNullOrWhiteSpace(dto.ServerHost);
            }
            catch
            {
                return false;
            }
        }

        public static List<(string Host, int Port, string? MarketHost, int MarketPort)> GetFallbackEndpoints(MuOnlineSettings? settings)
        {
            var result = new List<(string Host, int Port, string? MarketHost, int MarketPort)>();
            string currentHost = settings?.ConnectServerHost?.Trim() ?? string.Empty;
            int currentPort = settings?.ConnectServerPort ?? 0;

            lock (s_lock)
            {
                if (!string.IsNullOrWhiteSpace(s_resolvedHost))
                {
                    int p = s_resolvedPort > 0 ? s_resolvedPort : DefaultConnectPort;
                    if (!string.Equals(s_resolvedHost, currentHost, StringComparison.OrdinalIgnoreCase) || p != currentPort)
                    {
                        result.Add((s_resolvedHost, p, s_resolvedMarketHost, s_resolvedMarketPort > 0 ? s_resolvedMarketPort : DefaultMarketPort));
                    }
                }

                foreach (var entry in s_fallbacks)
                {
                    if (string.IsNullOrWhiteSpace(entry.Host))
                        continue;
                    string h = entry.Host.Trim();
                    int p = entry.Port is > 0 and <= 65535 ? entry.Port : DefaultConnectPort;
                    if (string.Equals(h, currentHost, StringComparison.OrdinalIgnoreCase) && p == currentPort)
                        continue;
                    int mp = entry.MarketPort is > 0 and <= 65535 ? entry.MarketPort : DefaultMarketPort;
                    result.Add((h, p, string.IsNullOrWhiteSpace(entry.MarketHost) ? h : entry.MarketHost.Trim(), mp));
                }
            }

            return result;
        }

        public static void SetActiveMarketEndpoint(string? marketHost, int marketPort)
        {
            lock (s_lock)
            {
                if (!string.IsNullOrWhiteSpace(marketHost))
                    s_resolvedMarketHost = marketHost.Trim();
                if (marketPort is > 0 and <= 65535)
                    s_resolvedMarketPort = marketPort;
            }
        }

        public static string ResolveMarketBaseUrl(MuOnlineSettings? settings)
        {
            string? host;
            int port;
            lock (s_lock)
            {
                host = !string.IsNullOrWhiteSpace(s_resolvedMarketHost) ? s_resolvedMarketHost : s_resolvedHost;
                port = s_resolvedMarketPort > 0 ? s_resolvedMarketPort : DefaultMarketPort;
            }

            if (string.IsNullOrWhiteSpace(host))
                host = settings?.ConnectServerHost;
            if (string.IsNullOrWhiteSpace(host))
                host = "47.107.70.67";

            return $"http://{host.Trim()}:{port}/api/market";
        }
    }
}
