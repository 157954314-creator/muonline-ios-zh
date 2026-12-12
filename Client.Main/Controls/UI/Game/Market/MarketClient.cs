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

    public sealed class StockTickerDto
    {
        public string SymbolKey { get; set; } = string.Empty;
        public byte Group { get; set; }
        public short Number { get; set; }
        public byte Level { get; set; }
        public string ItemName { get; set; } = string.Empty;
        public int LastPrice { get; set; }
        public int Open24hPrice { get; set; }
        public double ChangePercent24h { get; set; }
        public int High24h { get; set; }
        public int Low24h { get; set; }
        public int Volume24h { get; set; }
        public int BestAsk { get; set; }
        public int BestAskQty { get; set; }
        public int BestBid { get; set; }
        public int BestBidQty { get; set; }
        public int TotalAskQty { get; set; }
        public int TotalBidQty { get; set; }
        public bool IsPinned { get; set; }
        public int BagCount { get; set; }
    }

    public sealed class StockBookLevelDto
    {
        public int UnitPrice { get; set; }
        public int TotalQty { get; set; }
        public int OrderCount { get; set; }
    }

    public sealed class StockTradeTickDto
    {
        public long Id { get; set; }
        public int UnitPrice { get; set; }
        public int Quantity { get; set; }
        public long ExecutedAtUnix { get; set; }
        public string BuyerCharacter { get; set; } = string.Empty;
        public string SellerCharacter { get; set; } = string.Empty;
    }

    public sealed class StockOrderDto
    {
        public long Id { get; set; }
        public string SymbolKey { get; set; } = string.Empty;
        public byte Group { get; set; }
        public short Number { get; set; }
        public byte Level { get; set; }
        public string ItemName { get; set; } = string.Empty;
        public short Side { get; set; }
        public int UnitPrice { get; set; }
        public int OriginalQty { get; set; }
        public int RemainingQty { get; set; }
        public int EscrowPoints { get; set; }
        public long CreatedAtUnix { get; set; }
    }

    public sealed class StockBoardResponse
    {
        public bool Ok { get; set; }
        public string Error { get; set; }
        public int Points { get; set; }
        public int MailboxCount { get; set; }
        public int MyOpenOrderCount { get; set; }
        public List<StockTickerDto> Symbols { get; set; } = new();
    }

    public sealed class StockDetailResponse
    {
        public bool Ok { get; set; }
        public string Error { get; set; }
        public int Points { get; set; }
        public int MailboxCount { get; set; }
        public StockTickerDto Ticker { get; set; }
        public List<StockBookLevelDto> Asks { get; set; } = new();
        public List<StockBookLevelDto> Bids { get; set; } = new();
        public List<StockTradeTickDto> PriceHistory { get; set; } = new();
        public List<StockTradeTickDto> RecentTrades { get; set; } = new();
        public List<StockOrderDto> MyOrders { get; set; } = new();
    }

    public sealed class MyStockOrdersResponse
    {
        public bool Ok { get; set; }
        public string Error { get; set; }
        public int Points { get; set; }
        public int MailboxCount { get; set; }
        public List<StockOrderDto> OpenOrders { get; set; } = new();
    }

    public sealed class StockActionResponse
    {
        public bool Ok { get; set; }
        public string Message { get; set; } = string.Empty;
        public int? Points { get; set; }
        public int? MailboxCount { get; set; }
        public int FilledQty { get; set; }
        public int RemainingQty { get; set; }
        public int TotalPoints { get; set; }
        public long? OrderId { get; set; }
    }

    /// <summary>
    /// Session token bridge & lightweight HTTP REST client for the in-game Mobile Market ("交易行")
    /// served on port 5010 of the game server.
    /// </summary>
    public static class MarketClient
    {
        private const int MarketHttpPort = 5018;
        private const string TokenHeader = "X-Market-Token";
        private const string ClientGateHeader = "X-Mu-Client";
        private const string ClientGateSecret = "mm-s6-7f3a9c2e8b41";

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
            return Client.Main.Networking.ServerRouteResolver.ResolveMarketBaseUrl(MuGame.AppSettings);
        }

        private static HttpRequestMessage CreateRequest(HttpMethod method, string pathAndQuery, object payload = null)
        {
            var req = new HttpRequestMessage(method, GetBaseUrl() + pathAndQuery);
            req.Headers.TryAddWithoutValidation(ClientGateHeader, ClientGateSecret);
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

        // --- Stock Exchange API ---

        public static async Task<StockBoardResponse> FetchStockBoardAsync(string sort = "hot", string search = "")
        {
            try
            {
                string q = $"/stock/board?sort={Uri.EscapeDataString(sort ?? "hot")}&search={Uri.EscapeDataString(search ?? string.Empty)}";
                using var req = CreateRequest(HttpMethod.Get, q);
                using var resp = await s_http.SendAsync(req).ConfigureAwait(false);
                string body = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (!resp.IsSuccessStatusCode)
                    return new StockBoardResponse { Ok = false, Error = $"行情加载失败 ({(int)resp.StatusCode})" };

                var parsed = JsonSerializer.Deserialize<StockBoardResponse>(body, s_jsonOptions)
                    ?? new StockBoardResponse { Ok = false, Error = "解析大盘行情失败" };
                if (parsed.Ok && HasToken)
                    UpdateLiveBalances(parsed.Points, parsed.MailboxCount);
                return parsed;
            }
            catch (Exception ex)
            {
                return new StockBoardResponse { Ok = false, Error = $"无法连接交易行：{ex.Message}" };
            }
        }

        public static async Task<StockDetailResponse> FetchStockDetailAsync(string symbolKey)
        {
            try
            {
                string q = $"/stock/detail?symbol={Uri.EscapeDataString(symbolKey ?? string.Empty)}";
                using var req = CreateRequest(HttpMethod.Get, q);
                using var resp = await s_http.SendAsync(req).ConfigureAwait(false);
                string body = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (!resp.IsSuccessStatusCode)
                    return new StockDetailResponse { Ok = false, Error = $"盘口加载失败 ({(int)resp.StatusCode})" };

                var parsed = JsonSerializer.Deserialize<StockDetailResponse>(body, s_jsonOptions)
                    ?? new StockDetailResponse { Ok = false, Error = "解析盘口数据失败" };
                if (parsed.Ok && HasToken)
                    UpdateLiveBalances(parsed.Points, parsed.MailboxCount);
                return parsed;
            }
            catch (Exception ex)
            {
                return new StockDetailResponse { Ok = false, Error = $"无法连接交易行：{ex.Message}" };
            }
        }

        public static async Task<MyStockOrdersResponse> FetchMyStockOrdersAsync()
        {
            try
            {
                using var req = CreateRequest(HttpMethod.Get, "/stock/my");
                using var resp = await s_http.SendAsync(req).ConfigureAwait(false);
                string body = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (resp.StatusCode == HttpStatusCode.Unauthorized)
                {
                    RequestAuthTokenFromServer(force: true);
                    return new MyStockOrdersResponse { Ok = false, Error = "正在刷新交易行会话..." };
                }

                if (!resp.IsSuccessStatusCode)
                    return new MyStockOrdersResponse { Ok = false, Error = $"挂单加载失败 ({(int)resp.StatusCode})" };

                var parsed = JsonSerializer.Deserialize<MyStockOrdersResponse>(body, s_jsonOptions)
                    ?? new MyStockOrdersResponse { Ok = false, Error = "解析挂单数据失败" };
                if (parsed.Ok)
                    UpdateLiveBalances(parsed.Points, parsed.MailboxCount);
                return parsed;
            }
            catch (Exception ex)
            {
                return new MyStockOrdersResponse { Ok = false, Error = $"无法连接交易行：{ex.Message}" };
            }
        }

        public static Task<StockActionResponse> PlaceStockBuyAsync(byte group, short number, byte level, int unitPrice, int quantity, bool marketOrder, string itemName)
            => PostStockActionAsync("/stock/buy", new { group, number, level, unitPrice, quantity, marketOrder, itemName });

        public static Task<StockActionResponse> PlaceStockSellAsync(byte group, short number, byte level, int unitPrice, int quantity, bool marketOrder, string itemName)
            => PostStockActionAsync("/stock/sell", new { group, number, level, unitPrice, quantity, marketOrder, itemName });

        public static Task<StockActionResponse> CancelStockOrderAsync(long orderId)
            => PostStockActionAsync("/stock/cancel", new { orderId });

        private static async Task<StockActionResponse> PostStockActionAsync(string path, object payload)
        {
            try
            {
                using var req = CreateRequest(HttpMethod.Post, path, payload);
                using var resp = await s_http.SendAsync(req).ConfigureAwait(false);
                string body = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (resp.StatusCode == HttpStatusCode.Unauthorized)
                {
                    RequestAuthTokenFromServer(force: true);
                    return new StockActionResponse { Ok = false, Message = "会话已过期，正在自动重连，请再试一次。" };
                }

                var parsed = JsonSerializer.Deserialize<StockActionResponse>(body, s_jsonOptions);
                if (parsed == null)
                    return new StockActionResponse { Ok = false, Message = $"操作失败 ({(int)resp.StatusCode})" };

                UpdateLiveBalances(parsed.Points, parsed.MailboxCount);
                return parsed;
            }
            catch (Exception ex)
            {
                return new StockActionResponse { Ok = false, Message = $"网络请求失败：{ex.Message}" };
            }
        }

        /// <summary>
        /// Mirrors MobileShopService.ItemCatalog so X-Shop items are hidden from sellable bag lists
        /// (server also enforces this authoritatively).
        /// </summary>
        public static bool IsXShopItem(int group, int number)
        {
            return (group, number) switch
            {
                (4, 7) or (4, 15) => true,
                (13, 20) or (13, 64) or (13, 65) or (13, 67) or (13, 80) or (13, 104) or (13, 105)
                    or (13, 106) or (13, 109) or (13, 110) or (13, 111) or (13, 112) or (13, 113)
                    or (13, 114) or (13, 115) or (13, 122) or (13, 123) or (13, 128) or (13, 129)
                    or (13, 130) or (13, 132) or (13, 134) => true,
                (14, 3) or (14, 6) or (14, 53) or (14, 70) or (14, 71) or (14, 72) or (14, 73)
                    or (14, 74) or (14, 75) or (14, 76) or (14, 77) or (14, 97) or (14, 98)
                    or (14, 133) or (14, 140) or (14, 162) or (14, 163) or (14, 210) => true,
                _ => false,
            };
        }

        public static bool IsStockCommodityItem(ItemDefinition def, ItemDatabase.ItemDetails details)
        {
            if (def == null || IsXShopItem(def.Group, def.Id))
                return false;
            if (def.Group == 14 && def.Id is 23 or 24 or 25 or 26 or 65 or 66 or 67 or 68)
                return false;
            if (def.Group < 12)
                return false;
            // Exclude wings & accessories/pets
            if (def.Group == 12 && ((def.Id >= 0 && def.Id <= 6) || (def.Id >= 36 && def.Id <= 43) || def.Id is 49 or 50 || (def.Id >= 130 && def.Id <= 135)))
                return false;
            if (def.Group == 13 && (def.Id is 0 or 1 or 2 or 3 or 4 or 5 or 8 or 9 or 10 or 12 or 13 or 21 or 22 or 23 or 24 or 25 or 26 or 27 or 28 or 30 or 37 or 38 or 39 or 40 or 41 or 42 or 76 or 77 or 78))
                return false;
            if (details.Durability > 1 || details.HasSkill || details.HasLuck || details.OptionLevel > 0 || details.IsExcellent || details.IsAncient || details.SocketCount > 0)
                return false;
            return true;
        }

        public static string ResolveStockDisplayName(StockTickerDto t)
        {
            if (t == null) return string.Empty;
            if (t.Group == 14 && t.Number == 15 && t.Level == 0)
                return "1000万金币";
            if (t.Group == 13 && t.Number == 14 && t.Level == 1)
                return "国王卷轴";
            var def = ItemDatabase.GetItemDefinition(t.Group, t.Number, t.Level);
            if (def != null && !string.IsNullOrWhiteSpace(def.Name))
            {
                string nm = def.Name;
                return t.Level > 0 && !nm.Contains($"+{t.Level}") ? $"{nm} +{t.Level}" : nm;
            }
            return t.ItemName;
        }

        public static string FormatTradeTime(long unixSeconds)
        {
            if (unixSeconds <= 0) return string.Empty;
            return DateTimeOffset.FromUnixTimeSeconds(unixSeconds).ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture);
        }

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
