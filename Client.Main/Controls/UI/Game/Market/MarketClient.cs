using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Client.Main.Controls.UI.Game.Inventory;
using Client.Main.Controls.UI.Game.XShop;
using Client.Main.Core.Utilities;
using Microsoft.Xna.Framework;

namespace Client.Main.Controls.UI.Game.Market
{
    public sealed class MarketListingDto
    {
        public long Id { get; set; }
        public string SellerCharacter { get; set; } = string.Empty;
        public bool IsMine { get; set; }
        public byte Group { get; set; }
        public short Number { get; set; }
        public string ItemName { get; set; } = string.Empty;
        public string Category { get; set; } = "other";
        public byte Level { get; set; }
        public byte Durability { get; set; }
        public bool HasSkill { get; set; }
        public bool HasLuck { get; set; }
        public byte OptionLevel { get; set; }
        public byte ExcellentCount { get; set; }
        public bool IsAncient { get; set; }
        public byte SocketCount { get; set; }
        public string OptionSummary { get; set; } = string.Empty;
        public string ItemBytesBase64 { get; set; } = string.Empty;
        public int PricePoints { get; set; }
        public int Status { get; set; }
        public string BuyerCharacter { get; set; }
        public int FeePoints { get; set; }
        public int SellerNetPoints { get; set; }
        public long CreatedAtUnix { get; set; }
        public long? SoldAtUnix { get; set; }
    }

    public sealed class MarketMailboxDto
    {
        public long Id { get; set; }
        public string Reason { get; set; } = string.Empty;
        public byte Group { get; set; }
        public short Number { get; set; }
        public string ItemName { get; set; } = string.Empty;
        public byte Level { get; set; }
        public byte Durability { get; set; }
        public string OptionSummary { get; set; } = string.Empty;
        public string ItemBytesBase64 { get; set; } = string.Empty;
        public long CreatedAtUnix { get; set; }
    }

    public sealed class MarketListingsResponse
    {
        public bool Ok { get; set; }
        public string Error { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 8;
        public int TotalCount { get; set; }
        public int Points { get; set; }
        public int MailboxCount { get; set; }
        public List<MarketListingDto> Items { get; set; } = new();
    }

    public sealed class MarketMyResponse
    {
        public bool Ok { get; set; }
        public string Error { get; set; }
        public int Points { get; set; }
        public int MaxListings { get; set; } = 20;
        public List<MarketListingDto> ActiveListings { get; set; } = new();
        public List<MarketMailboxDto> MailboxItems { get; set; } = new();
        public List<MarketListingDto> History { get; set; } = new();
    }

    public sealed class MarketActionResponse
    {
        public bool Ok { get; set; }
        public string Message { get; set; } = string.Empty;
        public int? Points { get; set; }
        public bool? DeliveredToBag { get; set; }
        public long? ListingId { get; set; }
        public int? MailboxCount { get; set; }
    }

    /// <summary>
    /// Session token bridge & lightweight HTTP REST client for the in-game Mobile Market ("交易行")
    /// served on port 5010 of the game server.
    /// </summary>
    public static class MarketClient
    {
        private const int MarketHttpPort = 5018;
        private const string TokenHeader = "X-Market-Token";

        private static readonly object s_lock = new();
        private static readonly HttpClient s_http = new()
        {
            Timeout = TimeSpan.FromSeconds(8),
        };
        private static readonly JsonSerializerOptions s_jsonOptions = new()
        {
            PropertyNameCaseInsensitive = true,
        };

        private static string s_token = string.Empty;
        private static int s_points;
        private static int s_mailboxCount;
        private static int s_tokenSequence;
        private static DateTime s_lastAuthRequestUtc = DateTime.MinValue;

        public static string Token { get { lock (s_lock) return s_token; } }
        public static bool HasToken { get { lock (s_lock) return !string.IsNullOrEmpty(s_token); } }
        public static int Points { get { lock (s_lock) return s_points; } }
        public static int MailboxCount { get { lock (s_lock) return s_mailboxCount; } }
        public static int TokenSequence { get { lock (s_lock) return s_tokenSequence; } }

        public static void Reset()
        {
            lock (s_lock)
            {
                s_token = string.Empty;
                s_points = 0;
                s_mailboxCount = 0;
                s_lastAuthRequestUtc = DateTime.MinValue;
            }
        }

        public static void UpdateLiveBalances(int? points, int? mailboxCount)
        {
            lock (s_lock)
            {
                if (points.HasValue)
                    s_points = points.Value;
                if (mailboxCount.HasValue)
                    s_mailboxCount = mailboxCount.Value;
            }
        }

        /// <summary>
        /// Intercepts silent <c>[MARKET_TOKEN]|token=...|points=...|mailbox=...</c> server messages.
        /// </summary>
        public static bool TryApplyTokenMessage(string strippedMessage)
        {
            if (string.IsNullOrWhiteSpace(strippedMessage) ||
                !strippedMessage.StartsWith("[MARKET_TOKEN]|", StringComparison.Ordinal))
                return false;

            string token = string.Empty;
            int points = 0;
            int mailbox = 0;
            bool hasPoints = false;
            bool hasMailbox = false;

            string[] parts = strippedMessage.Split('|', StringSplitOptions.RemoveEmptyEntries);
            for (int i = 1; i < parts.Length; i++)
            {
                int eq = parts[i].IndexOf('=');
                if (eq <= 0 || eq >= parts[i].Length - 1)
                    continue;
                string key = parts[i][..eq];
                string val = parts[i][(eq + 1)..];
                switch (key)
                {
                    case "token":
                        token = val.Trim();
                        break;
                    case "points":
                        if (int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out int p))
                        {
                            points = p;
                            hasPoints = true;
                        }
                        break;
                    case "mailbox":
                        if (int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out int m))
                        {
                            mailbox = m;
                            hasMailbox = true;
                        }
                        break;
                }
            }

            if (string.IsNullOrEmpty(token))
                return true;

            lock (s_lock)
            {
                s_token = token;
                if (hasPoints) s_points = points;
                if (hasMailbox) s_mailboxCount = mailbox;
                s_tokenSequence++;
            }

            return true;
        }

        public static void RequestAuthTokenFromServer(bool force = false)
        {
            lock (s_lock)
            {
                if (!force && (DateTime.UtcNow - s_lastAuthRequestUtc).TotalSeconds < 2.0)
                    return;
                s_lastAuthRequestUtc = DateTime.UtcNow;
            }

            var net = MuGame.Network;
            if (net == null)
                return;

            _ = Task.Run(async () =>
            {
                try
                {
                    await net.SendPublicChatMessageAsync("/market auth").ConfigureAwait(false);
                }
                catch
                {
                    // Ignore transient send errors.
                }
            });
        }

        private static string GetBaseUrl()
        {
            string host = MuGame.AppSettings?.ConnectServerHost;
            if (string.IsNullOrWhiteSpace(host))
                host = "47.107.70.67";
            host = host.Trim();
            return $"http://{host}:{MarketHttpPort}/api/market";
        }

        private static HttpRequestMessage CreateRequest(HttpMethod method, string pathAndQuery, object payload = null)
        {
            var req = new HttpRequestMessage(method, GetBaseUrl() + pathAndQuery);
            string tok = Token;
            if (!string.IsNullOrEmpty(tok))
                req.Headers.TryAddWithoutValidation(TokenHeader, tok);

            if (payload != null)
            {
                string json = JsonSerializer.Serialize(payload);
                req.Content = new StringContent(json, Encoding.UTF8, "application/json");
            }

            return req;
        }

        public static async Task<MarketListingsResponse> FetchListingsAsync(
            string category,
            string search,
            string sort,
            int page,
            int pageSize = 8)
        {
            try
            {
                string q = $"/listings?category={Uri.EscapeDataString(category ?? "all")}&search={Uri.EscapeDataString(search ?? string.Empty)}&sort={Uri.EscapeDataString(sort ?? "newest")}&page={page}&pageSize={pageSize}";
                using var req = CreateRequest(HttpMethod.Get, q);
                using var resp = await s_http.SendAsync(req).ConfigureAwait(false);
                string body = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (!resp.IsSuccessStatusCode)
                    return new MarketListingsResponse { Ok = false, Error = $"请求失败 ({(int)resp.StatusCode})" };

                var parsed = JsonSerializer.Deserialize<MarketListingsResponse>(body, s_jsonOptions)
                    ?? new MarketListingsResponse { Ok = false, Error = "解析交易行数据失败" };
                if (parsed.Ok && HasToken)
                    UpdateLiveBalances(parsed.Points, parsed.MailboxCount);
                return parsed;
            }
            catch (Exception ex)
            {
                return new MarketListingsResponse { Ok = false, Error = $"无法连接交易行：{ex.Message}" };
            }
        }

        public static async Task<MarketMyResponse> FetchMyOverviewAsync()
        {
            try
            {
                using var req = CreateRequest(HttpMethod.Get, "/my");
                using var resp = await s_http.SendAsync(req).ConfigureAwait(false);
                string body = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (resp.StatusCode == HttpStatusCode.Unauthorized)
                {
                    RequestAuthTokenFromServer(force: true);
                    return new MarketMyResponse { Ok = false, Error = "正在刷新交易行会话，请稍候..." };
                }

                if (!resp.IsSuccessStatusCode)
                    return new MarketMyResponse { Ok = false, Error = $"请求失败 ({(int)resp.StatusCode})" };

                var parsed = JsonSerializer.Deserialize<MarketMyResponse>(body, s_jsonOptions)
                    ?? new MarketMyResponse { Ok = false, Error = "解析个人摊位数据失败" };
                if (parsed.Ok)
                    UpdateLiveBalances(parsed.Points, parsed.MailboxItems?.Count ?? 0);
                return parsed;
            }
            catch (Exception ex)
            {
                return new MarketMyResponse { Ok = false, Error = $"无法连接交易行：{ex.Message}" };
            }
        }

        public static Task<MarketActionResponse> ListItemAsync(byte slot, int price, string itemName)
            => PostActionAsync("/list", new { slot, price, itemName });

        public static Task<MarketActionResponse> BuyListingAsync(long listingId)
            => PostActionAsync("/buy", new { listingId });

        public static Task<MarketActionResponse> CancelListingAsync(long listingId)
            => PostActionAsync("/cancel", new { listingId });

        public static Task<MarketActionResponse> ClaimMailboxAsync(long mailboxId)
            => PostActionAsync("/claim", new { mailboxId });

        private static async Task<MarketActionResponse> PostActionAsync(string path, object payload)
        {
            try
            {
                using var req = CreateRequest(HttpMethod.Post, path, payload);
                using var resp = await s_http.SendAsync(req).ConfigureAwait(false);
                string body = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (resp.StatusCode == HttpStatusCode.Unauthorized)
                {
                    RequestAuthTokenFromServer(force: true);
                    return new MarketActionResponse { Ok = false, Message = "会话已过期，正在自动重连，请再试一次。" };
                }

                var parsed = JsonSerializer.Deserialize<MarketActionResponse>(body, s_jsonOptions);
                if (parsed == null)
                    return new MarketActionResponse { Ok = false, Message = $"操作失败 ({(int)resp.StatusCode})" };

                UpdateLiveBalances(parsed.Points, parsed.MailboxCount);
                return parsed;
            }
            catch (Exception ex)
            {
                return new MarketActionResponse { Ok = false, Message = $"网络请求失败：{ex.Message}" };
            }
        }

        public static InventoryItem BuildPreviewItem(string itemBytesBase64, byte group, short number, byte durability, byte level)
        {
            byte[] raw = Array.Empty<byte>();
            if (!string.IsNullOrEmpty(itemBytesBase64))
            {
                try { raw = Convert.FromBase64String(itemBytesBase64); }
                catch { raw = Array.Empty<byte>(); }
            }

            ItemDefinition def = raw.Length >= 5
                ? ItemDatabase.GetItemDefinition(raw)
                : null;
            def ??= ItemDatabase.GetItemDefinition(group, number, level);
            if (def == null)
                return null;

            return new InventoryItem(def, Point.Zero, raw, durability: durability, level: level);
        }

        public static int ComputeFee(int price) => price <= 0 ? 0 : Math.Max(1, (int)Math.Ceiling(price * 0.05));

        public static string FormatTimestamp(long unixSeconds)
        {
            if (unixSeconds <= 0)
                return string.Empty;
            var dt = DateTimeOffset.FromUnixTimeSeconds(unixSeconds).ToLocalTime();
            return dt.ToString("MM-dd HH:mm", CultureInfo.InvariantCulture);
        }

        public static string GetLocalizedItemTitle(InventoryItem invItem, string fallbackName, byte level, bool isAncient, byte excCount)
        {
            string baseName = invItem?.Definition?.Name;
            if (string.IsNullOrWhiteSpace(baseName))
                baseName = fallbackName;

            string prefix = string.Empty;
            if (isAncient && !baseName.Contains("套装", StringComparison.Ordinal))
                prefix = "套装 ";
            else if (excCount > 0 && !baseName.StartsWith("卓越", StringComparison.Ordinal))
                prefix = "卓越 ";

            string lvl = level > 0 ? $" +{level}" : string.Empty;
            return $"{prefix}{baseName}{lvl}";
        }
    }
}
