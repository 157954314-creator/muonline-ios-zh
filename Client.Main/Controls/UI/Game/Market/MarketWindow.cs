using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Client.Main.Content;
using Client.Main.Controllers;
using Client.Main.Controls.UI.Common;
using Client.Main.Controls.UI.Game.Common;
using Client.Main.Controls.UI.Game.Inventory;
using Client.Main.Controls.UI.Game.XShop;
using Client.Main.Controls.UI.Ornate;
using Client.Main.Core.Utilities;
using Client.Main.Core.Utilities.ItemTooltip;
using Client.Main.Helpers;
using Client.Main.Models;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace Client.Main.Controls.UI.Game.Market
{
    /// <summary>
    /// Full-featured in-game S6 dark-fantasy Auction House / Market ("全服交易行").
    /// Uses X-Shop points with 5% seller tax (min 1 pt), direct-to-bag delivery with automatic
    /// mailbox fallback, real 3D BMD item previews, and authentic S6 item tooltips.
    /// </summary>
    public sealed partial class MarketWindow : UIControl
    {
        private enum MarketTab
        {
            Stock = 0,
            Browse = 1,
            Sell = 2,
            MyStall = 3,
            Mailbox = 4,
        }

        private sealed class BagSellEntry
        {
            public byte Slot;
            public InventoryItem Item;
            public string Title;
            public string BagLabel;
            public string OptionSummary;
            public Color TitleColor;
            public bool IsStockCommodity;
        }

        private static readonly (string Key, string Label)[] s_categories =
        {
            ("all", "全部"),
            ("weapon", "武器"),
            ("armor", "防具"),
            ("wing", "翅膀"),
            ("accessory", "首饰"),
            ("jewel", "宝石"),
            ("other", "其他"),
        };

        private static readonly (string Key, string Label)[] s_sorts =
        {
            ("newest", "最新"),
            ("price_asc", "低价↑"),
            ("price_desc", "高价↓"),
            ("level_desc", "强化↓"),
        };

        private static bool IsMobile => OperatingSystem.IsAndroid() || OperatingSystem.IsIOS();

        private const int GridCols = 2;
        private const int GridRows = 4;
        private const int CardsPerPage = GridCols * GridRows;
        private const int HistoryPerPage = 7;

        private Point _lastViewport;
        private int _lastSafeInset = -1;
        private MarketTab _activeTab = MarketTab.Stock;
        private int _myStallSubTab; // 0 = 装备在售, 1 = 股市挂单, 2 = 成交记录

        // Browse filter & pagination state
        private int _categoryIdx;
        private int _sortIdx;
        private string _searchQuery = string.Empty;
        private int _browsePage = 1;
        private int _browseTotalCount;
        private List<MarketListingDto> _browseItems = new();
        private int _selectedBrowseIdx = -1;

        // Sell (bag) state
        private List<BagSellEntry> _bagEntries = new();
        private int _sellPage = 1;
        private int _selectedBagIdx = -1;

        // My Stall & Mailbox state
        private int _maxListings = 20;
        private List<MarketListingDto> _myActiveListings = new();
        private List<MarketListingDto> _myHistory = new();
        private List<MarketMailboxDto> _mailboxItems = new();
        private int _myPage = 1;
        private int _selectedMyIdx = -1;
        private int _historyPage = 1;
        private int _mailPage = 1;
        private int _selectedMailIdx = -1;

        // Preview & tooltip caches
        private readonly Dictionary<string, InventoryItem> _previewCache = new(StringComparer.Ordinal);
        private string _cachedTooltipKey = string.Empty;
        private List<(string Text, Color Color)> _cachedTooltipLines = new();
        private int _tooltipScrollOffset;

        // Async request / feedback state
        private bool _isBusy;
        private string _statusMessage = string.Empty;
        private bool _statusIsError;
        private DateTime _statusUntilUtc = DateTime.MinValue;
        private int _seenTokenSeq;
        private bool _pendingRefreshAfterAuth;
        private bool _ignoreClickUntilRelease;
        private bool _isDragging;
        private Point _dragOffset;
        private int _lastBagFingerprint;
        private Rectangle _toastRect;

        // Embedded TextFields (using native Android compact bar on mobile!)
        private readonly TextFieldControl _searchField;
        private readonly TextFieldControl _priceField;

        // Layout rectangles (recomputed cleanly each frame)
        private Rectangle _headerRect;
        private Rectangle _refreshBtnRect;
        private Rectangle _closeBtnRect;
        private readonly Rectangle[] _tabRects = new Rectangle[5];
        private Rectangle _leftPaneRect;
        private Rectangle _rightPaneRect;
        private readonly Rectangle[] _catRects = new Rectangle[7];
        private Rectangle _sortRect;
        private Rectangle _searchBtnRect;
        private Rectangle _searchClearRect;
        private Rectangle _subActiveRect;
        private Rectangle _subStockRect;
        private Rectangle _subHistoryRect;
        private readonly Rectangle[] _cardRects = new Rectangle[CardsPerPage];
        private Rectangle _prevPageRect;
        private Rectangle _nextPageRect;
        private Rectangle _actionBtnRect;
        private Rectangle _tooltipAreaRect;
        private Rectangle _searchBoxRect;
        private Rectangle _priceBoxRect;

        // Hover states
        private int _hoverTab = -1;
        private int _hoverCat = -1;
        private int _hoverCard = -1;
        private bool _hoverRefresh;
        private bool _hoverClose;
        private bool _hoverSort;
        private bool _hoverSearchBtn;
        private bool _hoverSearchClear;
        private bool _hoverPrev;
        private bool _hoverNext;
        private bool _hoverAction;
        private bool _hoverSubActive;
        private bool _hoverSubStock;
        private bool _hoverSubHistory;

        public MarketWindow()
        {
            Visible = false;
            Interactive = true;
            AutoViewSize = false;
            BackgroundColor = Color.Transparent;
            BorderColor = Color.Transparent;
            BorderThickness = 0;

            _searchField = TextFieldControl.Create();
            _searchField.AutoViewSize = false;
            _searchField.Label = "搜索交易行";
            _searchField.Placeholder = "搜索装备名/词条...";
            _searchField.Visible = false;
            OrnateWidgets.StyleTextField(_searchField, 12.5f);
            _searchField.EnterKeyPressed += (_, _) => ApplySearchAndFetch();
            Controls.Add(_searchField);

            _priceField = TextFieldControl.Create();
            _priceField.AutoViewSize = false;
            _priceField.NumericOnly = true;
            _priceField.Label = "上架定价（积分）";
            _priceField.Placeholder = "输入积分价格(最低2)";
            _priceField.Visible = false;
            OrnateWidgets.StyleTextField(_priceField, 13.5f);
            _priceField.TextColor = new Color(255, 226, 126);
            _priceField.EnterKeyPressed += (_, _) => _priceField.OnBlur();
            Controls.Add(_priceField);

            InitializeStockFields();

            UpdateResponsiveBounds(force: true);
            ComputeLayoutRects();
        }

        private void UpdateResponsiveBounds(bool force = false)
        {
            Point virt = UiScaler.VirtualSize;
            if (virt.X < 640 || virt.Y < 420)
                virt = new Point(1280, 720);

            int safeInset = Math.Max(UiScaler.SafeInsetLeft, UiScaler.SafeInsetRight);
            if (!force && virt == _lastViewport && safeInset == _lastSafeInset)
                return;

            _lastViewport = virt;
            _lastSafeInset = safeInset;

            int sideMargin = IsMobile ? Math.Max(14, safeInset + 10) : 32;
            int topMargin = IsMobile ? 8 : 16;
            int bottomReserve = IsMobile ? 54 : 74;

            int w = Math.Clamp(virt.X - sideMargin * 2, 700, IsMobile ? 1080 : 1020);
            int h = Math.Clamp(virt.Y - topMargin - bottomReserve, 460, IsMobile ? 640 : 620);

            ControlSize = new Point(w, h);
            ViewSize = ControlSize;

            if (!_isDragging)
            {
                // Compute X and Y directly so Frame 1 is pixel-centered with zero jump.
                Align = ControlAlign.None;
                X = Math.Max(0, (virt.X - w) / 2);
                int freeY = Math.Max(0, virt.Y - bottomReserve - h);
                Y = Math.Max(topMargin, freeY / 2);
            }
        }

        public void Toggle()
        {
            if (Visible)
                Hide();
            else
                Show();
        }

        public void Show()
        {
            _isDragging = false;
            UpdateResponsiveBounds(force: true);
            ComputeLayoutRects();
            Visible = true;
            _ignoreClickUntilRelease = true;
            BringToFront();

            RebuildBagEntries();
            _seenTokenSeq = MarketClient.TokenSequence;

            if (!MarketClient.HasToken)
            {
                _pendingRefreshAfterAuth = true;
                SetStatus("正在连接全服交易行...", isError: false, seconds: 5);
                MarketClient.RequestAuthTokenFromServer(force: true);
                // Fetch public board & current tab right away so players see live quotes immediately.
                _ = FetchStockBoardAsync();
                if (_activeTab != MarketTab.Stock)
                    _ = RefreshCurrentTabAsync();
            }
            else
            {
                MarketClient.RequestAuthTokenFromServer(force: false);
                _ = FetchStockBoardAsync();
                _ = FetchMyStockOrdersAsync();
                _ = FetchMyAsync();
                if (_activeTab != MarketTab.Stock)
                    _ = RefreshCurrentTabAsync();
            }
        }

        public void Hide()
        {
            Visible = false;
            _isDragging = false;
            _searchField.Visible = false;
            _priceField.Visible = false;
            _searchField.OnBlur();
            _priceField.OnBlur();
            HideStockFields();
        }

        private void SetStatus(string message, bool isError, double seconds = 4.5)
        {
            _statusMessage = message ?? string.Empty;
            _statusIsError = isError;
            _statusUntilUtc = DateTime.UtcNow.AddSeconds(seconds);
        }

        private void ApplySearchAndFetch()
        {
            _searchQuery = (_searchField.Value ?? string.Empty).Trim();
            _browsePage = 1;
            _ = FetchBrowseAsync();
        }

        private void RebuildBagEntries()
        {
            var prevSlot = (_selectedBagIdx >= 0 && _selectedBagIdx < _bagEntries.Count)
                ? _bagEntries[_selectedBagIdx].Slot
                : (byte)0;

            _bagEntries.Clear();
            var state = MuGame.Network?.GetCharacterState();
            if (state == null)
                return;

            var items = state.GetInventoryItems();
            foreach (var kv in items.OrderBy(k => k.Key))
            {
                byte slot = kv.Key;
                byte[] raw = kv.Value;
                if (slot < 12 || slot >= 204 || raw == null || raw.Length < 5)
                    continue;

                var def = ItemDatabase.GetItemDefinition(raw);
                if (def == null)
                    continue;

                // Skip quest-only items and all X-Shop catalog items
                if (def.Group == 14 && def.Id is 23 or 24 or 25 or 26 or 65 or 66 or 67 or 68)
                    continue;
                if (MarketClient.IsXShopItem(def.Group, def.Id))
                    continue;

                var details = ItemDatabase.ParseItemDetails(raw);
                var invItem = new InventoryItem(def, Point.Zero, raw, durability: details.Durability, level: details.Level);
                string title = MarketClient.GetLocalizedItemTitle(invItem, def.Name, (byte)details.Level, details.IsAncient, details.IsExcellent ? (byte)1 : (byte)0);

                string bagLabel = slot < 76 ? "主包" : (slot < 140 ? "扩1" : "扩2");
                string summary = BuildClientOptionSummary(details, def);
                Color titleCol = details.IsAncient
                    ? new Color(110, 236, 255)
                    : (details.IsExcellent
                        ? new Color(112, 245, 148)
                        : (details.Level >= 7 ? new Color(255, 218, 118) : new Color(238, 236, 228)));

                _bagEntries.Add(new BagSellEntry
                {
                    Slot = slot,
                    Item = invItem,
                    Title = title,
                    BagLabel = bagLabel,
                    OptionSummary = summary,
                    TitleColor = titleCol,
                    IsStockCommodity = MarketClient.IsStockCommodityItem(def, details),
                });
            }

            int maxPage = Math.Max(1, (_bagEntries.Count + CardsPerPage - 1) / CardsPerPage);
            _sellPage = Math.Clamp(_sellPage, 1, maxPage);

            if (prevSlot != 0)
            {
                int found = _bagEntries.FindIndex(e => e.Slot == prevSlot);
                _selectedBagIdx = found >= 0 ? found : (_bagEntries.Count > 0 ? 0 : -1);
            }
            else
            {
                _selectedBagIdx = _bagEntries.Count > 0 ? 0 : -1;
            }
        }

        private static string BuildClientOptionSummary(ItemDatabase.ItemDetails d, ItemDefinition def)
        {
            var tags = new List<string>(5);
            if (d.IsAncient) tags.Add("套装");
            if (d.IsExcellent)
            {
                int excCnt = System.Numerics.BitOperations.PopCount((uint)(d.ExcellentFlags & 0x3F));
                tags.Add(excCnt <= 1 ? "卓越" : $"卓越×{excCnt}");
            }
            if (d.HasLuck) tags.Add("幸运");
            if (d.HasSkill) tags.Add("技能");
            if (d.OptionLevel > 0) tags.Add($"追{d.OptionLevel * 4}");
            if (d.SocketCount > 0) tags.Add($"{d.SocketCount}孔");
            if (tags.Count == 0 && def.BaseDurability > 1 && def.Group is 12 or 14)
                tags.Add($"数量×{Math.Max((int)d.Durability, 1)}");
            return tags.Count > 0 ? string.Join(" ", tags) : (d.Level > 0 ? $"+{d.Level}" : "普通");
        }

        private async Task RefreshCurrentTabAsync()
        {
            switch (_activeTab)
            {
                case MarketTab.Stock:
                    MuGame.ScheduleOnMainThread(RebuildBagEntries);
                    await FetchStockBoardAsync().ConfigureAwait(false);
                    if (MarketClient.HasToken)
                        await FetchMyStockOrdersAsync().ConfigureAwait(false);
                    break;
                case MarketTab.Browse:
                    await FetchBrowseAsync().ConfigureAwait(false);
                    break;
                case MarketTab.Sell:
                    MuGame.ScheduleOnMainThread(RebuildBagEntries);
                    if (MarketClient.HasToken)
                        await FetchMyAsync().ConfigureAwait(false);
                    break;
                case MarketTab.MyStall:
                case MarketTab.Mailbox:
                    await FetchMyAsync().ConfigureAwait(false);
                    if (MarketClient.HasToken)
                        await FetchMyStockOrdersAsync().ConfigureAwait(false);
                    break;
            }
        }

        private async Task FetchBrowseAsync()
        {
            if (_isBusy)
                return;
            _isBusy = true;
            try
            {
                string cat = s_categories[Math.Clamp(_categoryIdx, 0, s_categories.Length - 1)].Key;
                string sort = s_sorts[Math.Clamp(_sortIdx, 0, s_sorts.Length - 1)].Key;
                var resp = await MarketClient.FetchListingsAsync(cat, _searchQuery, sort, _browsePage, CardsPerPage).ConfigureAwait(false);
                MuGame.ScheduleOnMainThread(() =>
                {
                    if (!resp.Ok)
                    {
                        SetStatus(resp.Error ?? "加载交易行失败", isError: true);
                        return;
                    }

                    _browseItems = resp.Items ?? new List<MarketListingDto>();
                    _browseTotalCount = resp.TotalCount;
                    _browsePage = Math.Max(1, resp.Page);
                    _selectedBrowseIdx = _browseItems.Count > 0 ? Math.Clamp(_selectedBrowseIdx, 0, _browseItems.Count - 1) : -1;
                    _tooltipScrollOffset = 0;
                    SyncPointsToXShop(resp.Points);
                });
            }
            finally
            {
                _isBusy = false;
            }
        }

        private async Task FetchMyAsync()
        {
            if (_isBusy)
                return;
            if (!MarketClient.HasToken)
            {
                _pendingRefreshAfterAuth = true;
                MarketClient.RequestAuthTokenFromServer(force: true);
                return;
            }

            _isBusy = true;
            try
            {
                var resp = await MarketClient.FetchMyOverviewAsync().ConfigureAwait(false);
                MuGame.ScheduleOnMainThread(() =>
                {
                    if (!resp.Ok)
                    {
                        SetStatus(resp.Error ?? "加载个人摊位失败", isError: true);
                        return;
                    }

                    _maxListings = Math.Max(1, resp.MaxListings);
                    _myActiveListings = resp.ActiveListings ?? new List<MarketListingDto>();
                    _mailboxItems = resp.MailboxItems ?? new List<MarketMailboxDto>();
                    _myHistory = resp.History ?? new List<MarketListingDto>();

                    int maxMyPg = Math.Max(1, (_myActiveListings.Count + CardsPerPage - 1) / CardsPerPage);
                    _myPage = Math.Clamp(_myPage, 1, maxMyPg);
                    _selectedMyIdx = _myActiveListings.Count > 0 ? Math.Clamp(_selectedMyIdx, 0, _myActiveListings.Count - 1) : -1;

                    int maxMailPg = Math.Max(1, (_mailboxItems.Count + CardsPerPage - 1) / CardsPerPage);
                    _mailPage = Math.Clamp(_mailPage, 1, maxMailPg);
                    _selectedMailIdx = _mailboxItems.Count > 0 ? Math.Clamp(_selectedMailIdx, 0, _mailboxItems.Count - 1) : -1;

                    int maxHistPg = Math.Max(1, (_myHistory.Count + HistoryPerPage - 1) / HistoryPerPage);
                    _historyPage = Math.Clamp(_historyPage, 1, maxHistPg);

                    _tooltipScrollOffset = 0;
                    SyncPointsToXShop(resp.Points);
                });
            }
            finally
            {
                _isBusy = false;
            }
        }

        private static void SyncPointsToXShop(int points)
        {
            if (MarketClient.HasToken)
                MarketClient.UpdateLiveBalances(points, null);
        }

        private void PromptBuyListing(MarketListingDto item)
        {
            if (item == null || _isBusy)
                return;

            if (!MarketClient.HasToken)
            {
                MarketClient.RequestAuthTokenFromServer(force: true);
                SetStatus("正在验证交易行会话，请稍后再点购买。", isError: true);
                return;
            }

            int curPts = GetDisplayPoints();
            if (curPts < item.PricePoints)
            {
                RequestDialog.ShowInfo($"积分不足！购买「{GetListingTitle(item)}」需要 {item.PricePoints:N0} 积分，当前积分 {curPts:N0}。");
                return;
            }

            string title = GetListingTitle(item);
            RequestDialog.Show(
                $"确认花费 {item.PricePoints:N0} 积分购买：\n【{title}】\n卖家：{item.SellerCharacter}\n（购买后直接放入背包，背包满时自动存入交易行「待领箱」）",
                onAccept: () => _ = ExecuteBuyAsync(item.Id),
                acceptText: "确认购买",
                rejectText: "取消");
        }

        private async Task ExecuteBuyAsync(long listingId)
        {
            if (_isBusy)
                return;
            _isBusy = true;
            SetStatus("正在处理购买...", isError: false, seconds: 6);
            try
            {
                var resp = await MarketClient.BuyListingAsync(listingId).ConfigureAwait(false);
                MuGame.ScheduleOnMainThread(() =>
                {
                    SetStatus(resp.Message, isError: !resp.Ok, seconds: 6);
                    if (resp.Ok)
                    {
                        SoundController.Instance?.PlayBuffer("Sound/pGem.wav");
                        XShopWindow.RequestSyncFromServer();
                    }
                    else
                    {
                        RequestDialog.ShowInfo(resp.Message);
                    }
                });
                _isBusy = false;
                await FetchBrowseAsync().ConfigureAwait(false);
                await FetchMyAsync().ConfigureAwait(false);
            }
            finally
            {
                _isBusy = false;
            }
        }

        private void PromptListSelectedBagItem()
        {
            if (_isBusy || _selectedBagIdx < 0 || _selectedBagIdx >= _bagEntries.Count)
                return;

            if (!MarketClient.HasToken)
            {
                MarketClient.RequestAuthTokenFromServer(force: true);
                SetStatus("正在验证交易行会话，请稍后再点上架。", isError: true);
                return;
            }

            var entry = _bagEntries[_selectedBagIdx];
            string rawPrice = new string((_priceField.Value ?? string.Empty).Where(char.IsDigit).ToArray());
            if (!int.TryParse(rawPrice, NumberStyles.Integer, CultureInfo.InvariantCulture, out int price) || price < 2 || price > 1_000_000)
            {
                RequestDialog.ShowInfo("请输入有效的上架积分价格（2 ~ 1,000,000 积分）。");
                return;
            }

            int fee = MarketClient.ComputeFee(price);
            int net = price - fee;
            RequestDialog.Show(
                $"确认将背包内的【{entry.Title}】上架交易行？\n上架定价：{price:N0} 积分\n成交手续费 (5%, 最低1)：-{fee:N0} 积分\n成交实得：{net:N0} 积分（卖出即自动入账）",
                onAccept: () => _ = ExecuteListAsync(entry.Slot, price, entry.Title),
                acceptText: "确认上架",
                rejectText: "取消");
        }

        private async Task ExecuteListAsync(byte slot, int price, string itemTitle)
        {
            if (_isBusy)
                return;
            _isBusy = true;
            SetStatus("正在上架商品...", isError: false, seconds: 6);
            try
            {
                var resp = await MarketClient.ListItemAsync(slot, price, itemTitle).ConfigureAwait(false);
                MuGame.ScheduleOnMainThread(() =>
                {
                    SetStatus(resp.Message, isError: !resp.Ok, seconds: 6);
                    if (resp.Ok)
                    {
                        SoundController.Instance?.PlayBuffer("Sound/pGem.wav");
                        _priceField.Value = string.Empty;
                        RebuildBagEntries();
                    }
                    else
                    {
                        RequestDialog.ShowInfo(resp.Message);
                    }
                });
                _isBusy = false;
                await FetchMyAsync().ConfigureAwait(false);
            }
            finally
            {
                _isBusy = false;
            }
        }

        private void PromptCancelListing(MarketListingDto item)
        {
            if (item == null || _isBusy)
                return;

            string title = GetListingTitle(item);
            RequestDialog.Show(
                $"确认下架【{title}】？\n下架后物品将直接退回背包（背包满时存入「待领箱」）。",
                onAccept: () => _ = ExecuteCancelAsync(item.Id),
                acceptText: "确认下架",
                rejectText: "取消");
        }

        private async Task ExecuteCancelAsync(long listingId)
        {
            if (_isBusy)
                return;
            _isBusy = true;
            SetStatus("正在下架取回...", isError: false, seconds: 6);
            try
            {
                var resp = await MarketClient.CancelListingAsync(listingId).ConfigureAwait(false);
                MuGame.ScheduleOnMainThread(() =>
                {
                    SetStatus(resp.Message, isError: !resp.Ok, seconds: 6);
                    if (resp.Ok)
                    {
                        SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                        RebuildBagEntries();
                    }
                    else
                    {
                        RequestDialog.ShowInfo(resp.Message);
                    }
                });
                _isBusy = false;
                await FetchMyAsync().ConfigureAwait(false);
                if (_activeTab == MarketTab.Browse)
                    await FetchBrowseAsync().ConfigureAwait(false);
            }
            finally
            {
                _isBusy = false;
            }
        }

        private async Task ExecuteClaimAsync(long mailboxId)
        {
            if (_isBusy)
                return;
            _isBusy = true;
            SetStatus("正在领取物品...", isError: false, seconds: 6);
            try
            {
                var resp = await MarketClient.ClaimMailboxAsync(mailboxId).ConfigureAwait(false);
                MuGame.ScheduleOnMainThread(() =>
                {
                    SetStatus(resp.Message, isError: !resp.Ok, seconds: 6);
                    if (resp.Ok)
                    {
                        SoundController.Instance?.PlayBuffer("Sound/pGem.wav");
                        RebuildBagEntries();
                    }
                    else
                    {
                        RequestDialog.ShowInfo(resp.Message);
                    }
                });
                _isBusy = false;
                await FetchMyAsync().ConfigureAwait(false);
            }
            finally
            {
                _isBusy = false;
            }
        }

        private void ComputeLayoutRects()
        {
            Rectangle r = DisplayRectangle;
            int pad = 12;

            // Header bar (34px) + live ticker strip (22px)
            _headerRect = new Rectangle(r.X + pad, r.Y + 6, r.Width - pad * 2, 34);
            _closeBtnRect = new Rectangle(_headerRect.Right - 34, _headerRect.Y + 2, 32, 28);
            _refreshBtnRect = new Rectangle(_closeBtnRect.X - 66, _headerRect.Y + 2, 60, 28);
            _tickerBarRect = new Rectangle(r.X + pad, _headerRect.Bottom + 4, r.Width - pad * 2, 22);

            // Top 5 mode tabs (30px)
            int tabY = _tickerBarRect.Bottom + 5;
            int tabH = 30;
            int tabGap = 6;
            int tabW = Math.Min(132, (r.Width - pad * 2 - tabGap * 4) / 5);
            for (int i = 0; i < 5; i++)
            {
                _tabRects[i] = new Rectangle(r.X + pad + i * (tabW + tabGap), tabY, tabW, tabH);
            }

            int bodyTop = tabY + tabH + 6;
            int bodyH = Math.Max(220, r.Bottom - bodyTop - 8);
            int rightW = Math.Clamp((int)(r.Width * 0.35f), 255, 345);
            int leftW = Math.Max(360, r.Width - pad * 2 - rightW - 10);

            _leftPaneRect = new Rectangle(r.X + pad, bodyTop, leftW, bodyH);
            _rightPaneRect = new Rectangle(_leftPaneRect.Right + 10, bodyTop, rightW, bodyH);

            // Filter row inside left pane (Browse tab)
            int filterY = _leftPaneRect.Y + 6;
            int filterH = 28;
            int catX = _leftPaneRect.X + 6;
            int catGap = 4;
            for (int i = 0; i < s_categories.Length; i++)
            {
                int cw = i == 0 ? 44 : 44;
                _catRects[i] = new Rectangle(catX, filterY, cw, filterH);
                catX += cw + catGap;
            }

            _sortRect = new Rectangle(_leftPaneRect.Right - 64, filterY, 58, filterH);

            // Search row directly below category pills (or inline if wide enough)
            int searchY = filterY + filterH + 6;
            int searchH = 28;
            _searchClearRect = new Rectangle(_leftPaneRect.Right - 44, searchY, 38, searchH);
            _searchBtnRect = new Rectangle(_searchClearRect.X - 52, searchY, 48, searchH);
            int searchFieldW = Math.Max(120, _searchBtnRect.X - (_leftPaneRect.X + 6) - 6);

            // Sub-tabs for MyStall (3 sub-tabs: 装备在售 / 股市挂单 / 成交记录)
            _subActiveRect = new Rectangle(_leftPaneRect.X + 6, filterY, 118, filterH);
            _subStockRect = new Rectangle(_subActiveRect.Right + 6, filterY, 118, filterH);
            _subHistoryRect = new Rectangle(_subStockRect.Right + 6, filterY, 108, filterH);

            // Cards grid inside left pane
            int gridTop = _activeTab == MarketTab.Browse
                ? searchY + searchH + 8
                : (_activeTab == MarketTab.MyStall ? filterY + filterH + 8 : _leftPaneRect.Y + 8);
            int footerH = 34;
            int gridBottom = _leftPaneRect.Bottom - footerH - 6;
            int gridH = Math.Max(160, gridBottom - gridTop);
            int cardGapX = 8;
            int cardGapY = 7;
            int cardW = (_leftPaneRect.Width - 12 - cardGapX) / GridCols;
            int cardH = (gridH - cardGapY * (GridRows - 1)) / GridRows;

            for (int row = 0; row < GridRows; row++)
            {
                for (int col = 0; col < GridCols; col++)
                {
                    int idx = row * GridCols + col;
                    _cardRects[idx] = new Rectangle(
                        _leftPaneRect.X + 6 + col * (cardW + cardGapX),
                        gridTop + row * (cardH + cardGapY),
                        cardW,
                        cardH);
                }
            }

            // Pagination buttons at bottom of left pane
            int pageY = _leftPaneRect.Bottom - footerH;
            _prevPageRect = new Rectangle(_leftPaneRect.X + 8, pageY + 2, 74, 28);
            _nextPageRect = new Rectangle(_leftPaneRect.Right - 82, pageY + 2, 74, 28);

            // Right inspector layout
            int actionH = 38;
            _actionBtnRect = new Rectangle(_rightPaneRect.X + 12, _rightPaneRect.Bottom - actionH - 10, _rightPaneRect.Width - 24, actionH);

            int priceBoxReserve = _activeTab == MarketTab.Sell ? 104 : 56;
            bool selIsStock = _activeTab == MarketTab.Sell && _selectedBagIdx >= 0 && _selectedBagIdx < _bagEntries.Count && _bagEntries[_selectedBagIdx].IsStockCommodity;
            int tooltipTop = _rightPaneRect.Y + (selIsStock ? 96 : 72);
            _tooltipAreaRect = new Rectangle(
                _rightPaneRect.X + 10,
                tooltipTop,
                _rightPaneRect.Width - 20,
                Math.Max(64, _actionBtnRect.Y - priceBoxReserve - tooltipTop));

            // Input box rects (drawn with OrnateWidgets.InputFrame + placeholder text)
            _searchBoxRect = new Rectangle(_leftPaneRect.X + 6, searchY, searchFieldW, searchH);
            int priceLabelW = 48;
            _priceBoxRect = new Rectangle(
                _rightPaneRect.X + 12 + priceLabelW,
                _actionBtnRect.Y - 94,
                Math.Max(90, _rightPaneRect.Width - 24 - priceLabelW),
                32);

            // Position child TextFields in local coordinates relative to DisplayRectangle
            bool showSearch = Visible && _activeTab == MarketTab.Browse;
            _searchField.Visible = showSearch;
            if (showSearch)
            {
                _searchField.X = (_searchBoxRect.X + 4) - r.X;
                _searchField.Y = _searchBoxRect.Y - r.Y;
                _searchField.ViewSize = new Point(Math.Max(60, _searchBoxRect.Width - 8), _searchBoxRect.Height);
                _searchField.ControlSize = _searchField.ViewSize;
            }

            bool showPrice = Visible && _activeTab == MarketTab.Sell && _selectedBagIdx >= 0 && _selectedBagIdx < _bagEntries.Count;
            _priceField.Visible = showPrice;
            if (showPrice)
            {
                _priceField.X = (_priceBoxRect.X + 4) - r.X;
                _priceField.Y = _priceBoxRect.Y - r.Y;
                _priceField.ViewSize = new Point(Math.Max(60, _priceBoxRect.Width - 42), _priceBoxRect.Height);
                _priceField.ControlSize = _priceField.ViewSize;
            }

            ComputeStockLayoutRects(r, pad, bodyTop, bodyH);
        }

        public override void Update(GameTime gameTime)
        {
            if (!Visible)
                return;

            UpdateResponsiveBounds();
            ComputeLayoutRects();
            base.Update(gameTime);

            // Auto-refresh once silent /market auth token arrives
            int seq = MarketClient.TokenSequence;
            if (seq != _seenTokenSeq)
            {
                _seenTokenSeq = seq;
                if (_pendingRefreshAfterAuth)
                {
                    _pendingRefreshAfterAuth = false;
                    _ = RefreshCurrentTabAsync();
                    _ = FetchMyAsync();
                }
            }

            // Live-sync bag list & stock bag counts whenever TCP ItemAppear/ItemRemoved packets arrive
            int bagFp = ComputeBagFingerprint();
            if (bagFp != _lastBagFingerprint)
            {
                _lastBagFingerprint = bagFp;
                RebuildBagEntries();
            }

            // Do not process input underneath RequestDialog
            if (Scene?.Controls != null)
            {
                for (int i = 0; i < Scene.Controls.Count; i++)
                {
                    if (Scene.Controls[i] is RequestDialog { Visible: true })
                        return;
                }
            }

            if (MuGame.Instance.Keyboard.IsKeyDown(Keys.Escape) &&
                MuGame.Instance.PrevKeyboard.IsKeyUp(Keys.Escape) &&
                Scene?.IsKeyboardEscapeConsumedThisFrame != true)
            {
                Hide();
                Scene?.SetMouseInputConsumed();
                return;
            }

            var mouse = MuGame.Instance.UiMouseState;
            var prev = MuGame.Instance.PrevUiMouseState;
            Point pos = mouse.Position;
            bool leftDown = mouse.LeftButton == ButtonState.Pressed;
            if (_ignoreClickUntilRelease)
            {
                if (!leftDown)
                    _ignoreClickUntilRelease = false;
                Scene?.SetMouseInputConsumed();
                return;
            }

            bool leftPressed = leftDown && prev.LeftButton == ButtonState.Released;
            bool leftReleased = !leftDown && prev.LeftButton == ButtonState.Pressed;
            bool overWin = DisplayRectangle.Contains(pos);

            // Scroll tooltip with mouse wheel
            int wheelDelta = mouse.ScrollWheelValue - prev.ScrollWheelValue;
            if (overWin && wheelDelta != 0 && _tooltipAreaRect.Contains(pos))
            {
                _tooltipScrollOffset = Math.Max(0, _tooltipScrollOffset - Math.Sign(wheelDelta) * 2);
            }

            _hoverTab = -1;
            _hoverCat = -1;
            _hoverCard = -1;
            _hoverRefresh = overWin && _refreshBtnRect.Contains(pos);
            _hoverClose = overWin && _closeBtnRect.Contains(pos);
            _hoverSort = overWin && _activeTab == MarketTab.Browse && _sortRect.Contains(pos);
            _hoverSearchBtn = overWin && _activeTab == MarketTab.Browse && _searchBtnRect.Contains(pos);
            _hoverSearchClear = overWin && _activeTab == MarketTab.Browse && _searchClearRect.Contains(pos);
            _hoverPrev = overWin && _prevPageRect.Contains(pos);
            _hoverNext = overWin && _nextPageRect.Contains(pos);
            _hoverAction = overWin && _actionBtnRect.Contains(pos);
            _hoverSubActive = overWin && _activeTab == MarketTab.MyStall && _subActiveRect.Contains(pos);
            _hoverSubStock = overWin && _activeTab == MarketTab.MyStall && _subStockRect.Contains(pos);
            _hoverSubHistory = overWin && _activeTab == MarketTab.MyStall && _subHistoryRect.Contains(pos);
            UpdateStockHover(pos, overWin);

            if (overWin)
            {
                for (int i = 0; i < _tabRects.Length; i++)
                {
                    if (_tabRects[i].Contains(pos)) { _hoverTab = i; break; }
                }

                if (_activeTab == MarketTab.Browse)
                {
                    for (int i = 0; i < _catRects.Length; i++)
                    {
                        if (_catRects[i].Contains(pos)) { _hoverCat = i; break; }
                    }
                }

                bool hasCardGrid = _activeTab is MarketTab.Browse or MarketTab.Sell or MarketTab.Mailbox
                    || (_activeTab == MarketTab.MyStall && _myStallSubTab == 0);
                if (hasCardGrid)
                {
                    for (int i = 0; i < _cardRects.Length; i++)
                    {
                        if (_cardRects[i].Contains(pos)) { _hoverCard = i; break; }
                    }
                }
            }

            // Desktop drag on header bar
            if (!IsMobile && leftPressed && _headerRect.Contains(pos) && !_hoverClose && !_hoverRefresh)
            {
                _isDragging = true;
                _dragOffset = new Point(pos.X - X, pos.Y - Y);
            }
            else if (leftReleased)
            {
                _isDragging = false;
            }
            else if (_isDragging && leftDown)
            {
                X = Math.Clamp(pos.X - _dragOffset.X, 4, Math.Max(4, UiScaler.VirtualSize.X - ControlSize.X - 4));
                Y = Math.Clamp(pos.Y - _dragOffset.Y, 4, Math.Max(4, UiScaler.VirtualSize.Y - ControlSize.Y - 4));
            }

            if (leftPressed && overWin)
            {
                // Let child TextFieldControls handle clicks inside their own frames (including padding / unit suffix)
                if (TryFocusStockInputOnPress(pos))
                {
                    if (_searchField.IsFocused) _searchField.OnBlur();
                    if (_priceField.IsFocused) _priceField.OnBlur();
                }
                else
                {
                    bool clickedSearchField = _searchField.Visible && (_searchBoxRect.Contains(pos) || _searchField.DisplayRectangle.Contains(pos));
                    bool clickedPriceField = _priceField.Visible && (_priceBoxRect.Contains(pos) || _priceField.DisplayRectangle.Contains(pos));
                    if (clickedSearchField)
                    {
                        if (!_searchField.IsFocused)
                            Scene?.FocusControlIfInteractive(_searchField);
                        BlurStockInputs();
                        Scene?.SetMouseInputConsumed();
                    }
                    else if (clickedPriceField)
                    {
                        if (!_priceField.IsFocused)
                            Scene?.FocusControlIfInteractive(_priceField);
                        BlurStockInputs();
                        Scene?.SetMouseInputConsumed();
                    }
                    else
                    {
                        if (_searchField.IsFocused) _searchField.OnBlur();
                        if (_priceField.IsFocused) _priceField.OnBlur();
                        BlurStockInputs();
                        Scene?.SetMouseInputConsumed();
                        HandleClick(pos);
                    }
                }
            }
            else if (overWin && (leftDown || leftReleased))
            {
                bool overTextField = (_searchField.Visible && (_searchBoxRect.Contains(pos) || _searchField.DisplayRectangle.Contains(pos)))
                    || (_priceField.Visible && (_priceBoxRect.Contains(pos) || _priceField.DisplayRectangle.Contains(pos)))
                    || IsPointerOverStockInput(pos);
                if (!overTextField)
                    Scene?.SetMouseInputConsumed();
            }
        }

        private void HandleClick(Point pos)
        {
            if (_hoverClose)
            {
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                Hide();
                return;
            }

            // Dismiss floating top toast cleanly on tap without triggering controls underneath
            if (!string.IsNullOrEmpty(_statusMessage) && DateTime.UtcNow <= _statusUntilUtc && _toastRect.Contains(pos))
            {
                _statusMessage = string.Empty;
                return;
            }

            if (_hoverRefresh)
            {
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                _ = RefreshCurrentTabAsync();
                if (_activeTab != MarketTab.Stock)
                    _ = FetchStockBoardAsync();
                return;
            }

            if (HandleTickerBarClick(pos))
                return;

            if (_hoverTab >= 0)
            {
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                var nextTab = (MarketTab)_hoverTab;
                if (nextTab != _activeTab)
                {
                    _activeTab = nextTab;
                    _tooltipScrollOffset = 0;
                    _ = RefreshCurrentTabAsync();
                }
                return;
            }

            if (_activeTab == MarketTab.Stock)
            {
                HandleStockClick();
                return;
            }

            if (_activeTab == MarketTab.Browse)
            {
                if (_hoverCat >= 0)
                {
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    if (_categoryIdx != _hoverCat)
                    {
                        _categoryIdx = _hoverCat;
                        _browsePage = 1;
                        _selectedBrowseIdx = 0;
                        _ = FetchBrowseAsync();
                    }
                    return;
                }

                if (_hoverSort)
                {
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    _sortIdx = (_sortIdx + 1) % s_sorts.Length;
                    _browsePage = 1;
                    _ = FetchBrowseAsync();
                    return;
                }

                if (_hoverSearchBtn)
                {
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    ApplySearchAndFetch();
                    return;
                }

                if (_hoverSearchClear)
                {
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    _searchField.Value = string.Empty;
                    _searchQuery = string.Empty;
                    _browsePage = 1;
                    _ = FetchBrowseAsync();
                    return;
                }

                if (_hoverCard >= 0 && _hoverCard < _browseItems.Count)
                {
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    _selectedBrowseIdx = _hoverCard;
                    _tooltipScrollOffset = 0;
                    return;
                }

                if (_hoverPrev && _browsePage > 1)
                {
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    _browsePage--;
                    _ = FetchBrowseAsync();
                    return;
                }

                int totalBrowsePages = Math.Max(1, (_browseTotalCount + CardsPerPage - 1) / CardsPerPage);
                if (_hoverNext && _browsePage < totalBrowsePages)
                {
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    _browsePage++;
                    _ = FetchBrowseAsync();
                    return;
                }

                if (_hoverAction && _selectedBrowseIdx >= 0 && _selectedBrowseIdx < _browseItems.Count)
                {
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    var item = _browseItems[_selectedBrowseIdx];
                    if (item.IsMine)
                        PromptCancelListing(item);
                    else
                        PromptBuyListing(item);
                    return;
                }
            }
            else if (_activeTab == MarketTab.Sell)
            {
                int start = (_sellPage - 1) * CardsPerPage;
                if (_hoverCard >= 0 && start + _hoverCard < _bagEntries.Count)
                {
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    _selectedBagIdx = start + _hoverCard;
                    _tooltipScrollOffset = 0;
                    return;
                }

                if (_hoverPrev && _sellPage > 1)
                {
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    _sellPage--;
                    return;
                }

                int totalSellPages = Math.Max(1, (_bagEntries.Count + CardsPerPage - 1) / CardsPerPage);
                if (_hoverNext && _sellPage < totalSellPages)
                {
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    _sellPage++;
                    return;
                }

                if (_hoverJumpToStock && _selectedBagIdx >= 0 && _selectedBagIdx < _bagEntries.Count && _bagEntries[_selectedBagIdx].IsStockCommodity)
                {
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    var e = _bagEntries[_selectedBagIdx];
                    string sym = $"{e.Item.Definition.Group}:{e.Item.Definition.Id}:{e.Item.Level}";
                    _activeTab = MarketTab.Stock;
                    SelectStockSymbol(sym, sellMode: true);
                    _ = FetchStockBoardAsync();
                    return;
                }

                if (_hoverAction)
                {
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    PromptListSelectedBagItem();
                    return;
                }
            }
            else if (_activeTab == MarketTab.MyStall)
            {
                if (_hoverSubActive)
                {
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    _myStallSubTab = 0;
                    return;
                }

                if (_hoverSubStock)
                {
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    _myStallSubTab = 1;
                    _ = FetchMyStockOrdersAsync();
                    return;
                }

                if (_hoverSubHistory)
                {
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    _myStallSubTab = 2;
                    return;
                }

                if (_myStallSubTab == 0)
                {
                    int start = (_myPage - 1) * CardsPerPage;
                    if (_hoverCard >= 0 && start + _hoverCard < _myActiveListings.Count)
                    {
                        SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                        _selectedMyIdx = start + _hoverCard;
                        _tooltipScrollOffset = 0;
                        return;
                    }

                    if (_hoverPrev && _myPage > 1) { _myPage--; return; }
                    int maxPg = Math.Max(1, (_myActiveListings.Count + CardsPerPage - 1) / CardsPerPage);
                    if (_hoverNext && _myPage < maxPg) { _myPage++; return; }

                    if (_hoverAction && _selectedMyIdx >= 0 && _selectedMyIdx < _myActiveListings.Count)
                    {
                        SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                        PromptCancelListing(_myActiveListings[_selectedMyIdx]);
                        return;
                    }
                }
                else if (_myStallSubTab == 1)
                {
                    if (HandleMyStockOrderClick(pos))
                        return;
                    if (_hoverPrev && _myStockOrderPage > 1) { _myStockOrderPage--; return; }
                    int maxPg = Math.Max(1, (_myStockOrders.Count + MyStockOrdersPerPage - 1) / MyStockOrdersPerPage);
                    if (_hoverNext && _myStockOrderPage < maxPg) { _myStockOrderPage++; return; }
                }
                else
                {
                    if (_hoverPrev && _historyPage > 1) { _historyPage--; return; }
                    int maxPg = Math.Max(1, (_myHistory.Count + HistoryPerPage - 1) / HistoryPerPage);
                    if (_hoverNext && _historyPage < maxPg) { _historyPage++; return; }
                }
            }
            else if (_activeTab == MarketTab.Mailbox)
            {
                int start = (_mailPage - 1) * CardsPerPage;
                if (_hoverCard >= 0 && start + _hoverCard < _mailboxItems.Count)
                {
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    _selectedMailIdx = start + _hoverCard;
                    _tooltipScrollOffset = 0;
                    return;
                }

                if (_hoverPrev && _mailPage > 1) { _mailPage--; return; }
                int maxPg = Math.Max(1, (_mailboxItems.Count + CardsPerPage - 1) / CardsPerPage);
                if (_hoverNext && _mailPage < maxPg) { _mailPage++; return; }

                if (_hoverAction && _selectedMailIdx >= 0 && _selectedMailIdx < _mailboxItems.Count)
                {
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    _ = ExecuteClaimAsync(_mailboxItems[_selectedMailIdx].Id);
                    return;
                }
            }
        }

        public override void Draw(GameTime gameTime)
        {
            if (!Visible || Status != GameControlStatus.Ready)
                return;

            var sb = GraphicsManager.Instance?.Sprite;
            var pixel = GraphicsManager.Instance?.Pixel;
            if (sb == null || pixel == null)
                return;

            UpdateResponsiveBounds();
            ComputeLayoutRects();
            Rectangle r = DisplayRectangle;

            using (new SpriteBatchScope(
                sb, SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp,
                DepthStencilState.None, transform: UiScaler.SpriteTransform))
            {
                // Soft backdrop dim
                sb.Draw(pixel, new Rectangle(0, 0, UiScaler.VirtualSize.X, Math.Max(0, UiScaler.VirtualSize.Y - 50)), Color.Black * (0.56f * Alpha));

                // Flagship MU Dark-Fantasy Ornate Window (stone tile, drop shadow, ambient gold lighting, metallic border & sculpted corners)
                OrnateDraw.Window(sb, r, Alpha);

                // Header bar with warm obsidian-to-bronze metallic gradient & gold hairline
                UiDrawHelper.DrawVerticalGradient(sb, _headerRect, new Color(46, 36, 22) * (0.96f * Alpha), new Color(22, 18, 16) * (0.96f * Alpha), 10);
                UiDrawHelper.DrawBorder(sb, _headerRect, new Color(158, 124, 66) * (0.85f * Alpha), 1);
                sb.Draw(pixel, new Rectangle(_headerRect.X + 1, _headerRect.Y + 1, _headerRect.Width - 2, 1), new Color(236, 198, 118) * (0.38f * Alpha));

                // Left golden medallion emblem + title
                int titleOffsetX = 12;
                Texture2D emblemTex = TextureLoader.Instance.GetTexture2D("BundledUi/Interface/Ornate/Emblems/hud_market.webp");
                if (emblemTex != null && !emblemTex.IsDisposed)
                {
                    int emSz = _headerRect.Height - 6;
                    sb.Draw(emblemTex, new Rectangle(_headerRect.X + 6, _headerRect.Y + 3, emSz, emSz), Color.White * Alpha);
                    titleOffsetX = emSz + 12;
                }
                OrnateDraw.TextLeft(sb, "全服交易行 · 积分股市", new Rectangle(_headerRect.X + titleOffsetX, _headerRect.Y, 270, _headerRect.Height), 15f, new Color(255, 232, 152), Alpha, bold: true);

                // Glowing antique-gold Points balance pill
                int pts = GetDisplayPoints();
                string ptsText = $"积分：{pts:N0}";
                int pillW = Math.Clamp((int)Math.Ceiling(OrnateDraw.Measure(ptsText, 13.5f).X) + 26, 118, 196);
                Rectangle ptsPill = new(_refreshBtnRect.X - pillW - 10, _headerRect.Y + 3, pillW, _headerRect.Height - 6);
                UiDrawHelper.DrawVerticalGradient(sb, ptsPill, new Color(56, 42, 18) * Alpha, new Color(28, 22, 14) * Alpha, 8);
                UiDrawHelper.DrawBorder(sb, ptsPill, new Color(214, 174, 88) * (0.88f * Alpha), 1);
                OrnateDraw.TextCentered(sb, ptsText, ptsPill, 13.5f, new Color(255, 224, 112), Alpha, bold: true);

                // Refresh & Close buttons
                DrawButton(sb, pixel, _refreshBtnRect, _isBusy || _stockBusy ? "同步..." : "刷新", _hoverRefresh, accent: false);
                DrawButton(sb, pixel, _closeBtnRect, "×", _hoverClose, danger: true);

                // Live Market Ticker Strip (clickable!)
                DrawTickerBar(sb, pixel);

                // 5 Main Metallic Tabs with gold crown highlight on active tab
                int mailCnt = MarketClient.MailboxCount;
                int myTotalCnt = _myActiveListings.Count + _myStockOrders.Count;
                string[] tabLabels =
                {
                    "大盘股市",
                    "装备大厅",
                    "我要上架",
                    $"我的摊位 ({myTotalCnt})",
                    mailCnt > 0 ? $"待领箱 ({mailCnt})" : "待领箱",
                };
                for (int i = 0; i < 5; i++)
                {
                    bool active = (int)_activeTab == i;
                    bool hovered = _hoverTab == i;
                    bool highlightBadge = i == 4 && mailCnt > 0 && !active;
                    Rectangle tr = _tabRects[i];
                    if (active)
                    {
                        UiDrawHelper.DrawVerticalGradient(sb, tr, new Color(118, 86, 32) * (0.98f * Alpha), new Color(62, 44, 18) * (0.98f * Alpha), 8);
                        UiDrawHelper.DrawBorder(sb, tr, new Color(246, 206, 112) * Alpha, 2);
                        sb.Draw(pixel, new Rectangle(tr.X + 4, tr.Y + 1, tr.Width - 8, 2), new Color(255, 236, 158) * Alpha);
                    }
                    else
                    {
                        Color topC = hovered ? new Color(52, 48, 56) : (highlightBadge ? new Color(66, 36, 26) : new Color(32, 34, 44));
                        Color botC = hovered ? new Color(30, 28, 36) : new Color(18, 20, 28);
                        UiDrawHelper.DrawVerticalGradient(sb, tr, topC * (0.95f * Alpha), botC * (0.95f * Alpha), 8);
                        Color border = highlightBadge ? new Color(240, 134, 88) : (hovered ? new Color(152, 128, 84) : new Color(84, 76, 66));
                        UiDrawHelper.DrawBorder(sb, tr, border * Alpha, 1);
                    }

                    Color fg = active
                        ? new Color(255, 242, 184)
                        : (highlightBadge ? new Color(255, 182, 124) : new Color(206, 208, 218));
                    OrnateDraw.TextCentered(sb, tabLabels[i], tr, 12.5f, fg, Alpha, bold: active || highlightBadge);
                }

                if (_activeTab == MarketTab.Stock)
                {
                    DrawStockTab(sb, pixel);
                }
                else
                {
                    // Left & right recessed obsidian wells with ornate bronze-gold borders
                    OrnateDraw.Inset(sb, _leftPaneRect, Alpha, 0.56f);
                    UiDrawHelper.DrawBorder(sb, _leftPaneRect, new Color(110, 88, 52) * (0.85f * Alpha), 1);

                    OrnateDraw.Inset(sb, _rightPaneRect, Alpha, 0.52f);
                    UiDrawHelper.DrawBorder(sb, _rightPaneRect, new Color(148, 118, 66) * (0.9f * Alpha), 1);

                    // Tab contents
                    switch (_activeTab)
                    {
                        case MarketTab.Browse:
                            DrawBrowseTab(sb, pixel);
                            break;
                        case MarketTab.Sell:
                            DrawSellTab(sb, pixel);
                            break;
                        case MarketTab.MyStall:
                            DrawMyStallTab(sb, pixel);
                            break;
                        case MarketTab.Mailbox:
                            DrawMailboxTab(sb, pixel);
                            break;
                    }
                }

                // Non-blocking floating top status toast (never covers action buttons or pagination; tap to dismiss)
                if (!string.IsNullOrEmpty(_statusMessage) && DateTime.UtcNow <= _statusUntilUtc)
                {
                    int tw = Math.Clamp((int)Math.Ceiling(OrnateDraw.Measure(_statusMessage, 12f).X) + 34, 240, r.Width - 60);
                    _toastRect = new Rectangle(r.Center.X - tw / 2, _headerRect.Bottom + 4, tw, 28);
                    Rectangle shadow = new(_toastRect.X + 2, _toastRect.Y + 3, _toastRect.Width, _toastRect.Height);
                    sb.Draw(pixel, shadow, Color.Black * (0.65f * Alpha));
                    UiDrawHelper.DrawVerticalGradient(sb, _toastRect,
                        (_statusIsError ? new Color(72, 22, 24) : new Color(18, 54, 34)) * (0.97f * Alpha),
                        (_statusIsError ? new Color(42, 14, 16) : new Color(12, 34, 22)) * (0.97f * Alpha), 8);
                    UiDrawHelper.DrawBorder(sb, _toastRect, (_statusIsError ? new Color(242, 108, 102) : new Color(102, 232, 152)) * Alpha, 1);
                    OrnateDraw.TextCentered(sb, _statusMessage, _toastRect, 12f,
                        _statusIsError ? new Color(255, 178, 170) : new Color(164, 255, 192), Alpha, bold: true);
                }
                else
                {
                    _toastRect = Rectangle.Empty;
                }
            }

            // Draw child TextFields (_searchField / _priceField) on top
            base.Draw(gameTime);
        }

        private void DrawBrowseTab(SpriteBatch sb, Texture2D pixel)
        {
            // Category pills
            for (int i = 0; i < s_categories.Length; i++)
            {
                bool active = i == _categoryIdx;
                bool hov = i == _hoverCat;
                Color bg = active ? new Color(72, 56, 26) : (hov ? new Color(40, 42, 52) : new Color(24, 26, 34));
                Color bd = active ? new Color(230, 188, 98) : new Color(76, 76, 86);
                sb.Draw(pixel, _catRects[i], bg * Alpha);
                UiDrawHelper.DrawBorder(sb, _catRects[i], bd * Alpha, 1);
                OrnateDraw.TextCentered(sb, s_categories[i].Label, _catRects[i], 12f,
                    active ? new Color(255, 232, 152) : new Color(204, 208, 218), Alpha, bold: active);
            }

            DrawButton(sb, pixel, _sortRect, s_sorts[_sortIdx].Label, _hoverSort, accent: false);
            DrawButton(sb, pixel, _searchBtnRect, "搜索", _hoverSearchBtn, accent: true);
            DrawButton(sb, pixel, _searchClearRect, "清", _hoverSearchClear, accent: false);

            // Search input recessed frame + placeholder
            OrnateWidgets.InputFrame(sb, _searchBoxRect, _searchField.IsFocused, false, Alpha);
            if (string.IsNullOrEmpty(_searchField.Value))
            {
                OrnateDraw.TextLeft(sb, "搜索装备名 / 词条...",
                    new Rectangle(_searchBoxRect.X + 8, _searchBoxRect.Y, _searchBoxRect.Width - 14, _searchBoxRect.Height),
                    12f, new Color(136, 142, 158), Alpha);
            }

            // Listing cards
            if (_browseItems.Count == 0)
            {
                string emptyMsg = _isBusy ? "正在加载交易行商品..." : "当前分类暂无在售商品，快去「我要上架」挂单吧！";
                OrnateDraw.TextCentered(sb, emptyMsg, _leftPaneRect, 13.5f, new Color(158, 164, 178), Alpha);
            }
            else
            {
                for (int i = 0; i < _browseItems.Count && i < CardsPerPage; i++)
                {
                    var item = _browseItems[i];
                    DrawListingCard(sb, pixel, _cardRects[i], item, selected: i == _selectedBrowseIdx, hovered: i == _hoverCard);
                }
            }

            int totalPages = Math.Max(1, (_browseTotalCount + CardsPerPage - 1) / CardsPerPage);
            DrawPaginationFooter(sb, pixel, _browsePage, totalPages, $"共 {_browseTotalCount} 件在售");

            // Right inspector
            if (_selectedBrowseIdx >= 0 && _selectedBrowseIdx < _browseItems.Count)
            {
                var sel = _browseItems[_selectedBrowseIdx];
                var preview = GetOrBuildPreview($"L:{sel.Id}", sel.ItemBytesBase64, sel.Group, sel.Number, sel.Durability, sel.Level);
                string title = GetListingTitle(sel);
                DrawInspectorPanel(sb, pixel, $"L:{sel.Id}", preview, title, GetListingTitleColor(sel), $"卖家：{sel.SellerCharacter}");

                // Price box above action button
                Rectangle priceInfo = new(_rightPaneRect.X + 12, _actionBtnRect.Y - 48, _rightPaneRect.Width - 24, 42);
                int curPts = GetDisplayPoints();
                bool canAfford = sel.IsMine || curPts >= sel.PricePoints;
                OrnateDraw.TextLeft(sb, "售价：", new Rectangle(priceInfo.X, priceInfo.Y, 64, 22), 13f, new Color(216, 208, 186), Alpha);
                OrnateDraw.TextRight(sb, $"{sel.PricePoints:N0} 积分", new Rectangle(priceInfo.X + 54, priceInfo.Y, priceInfo.Width - 54, 22), 15f,
                    canAfford ? new Color(255, 220, 108) : new Color(255, 118, 110), Alpha, bold: true);
                OrnateDraw.TextCentered(sb, sel.IsMine ? "这是您自己上架的商品" : "买后直接进背包 · 满包存待领箱",
                    new Rectangle(priceInfo.X, priceInfo.Y + 23, priceInfo.Width, 18), 11f, new Color(156, 164, 178), Alpha);

                if (sel.IsMine)
                    DrawButton(sb, pixel, _actionBtnRect, "下架取回", _hoverAction, danger: true, fontSize: 14.5f);
                else
                    DrawButton(sb, pixel, _actionBtnRect, canAfford ? $"立即购买 ({sel.PricePoints:N0} 积分)" : "积分不足", _hoverAction && canAfford, accent: canAfford, fontSize: 14f);
            }
            else
            {
                OrnateDraw.TextCentered(sb, "轻点左侧商品查看完整属性", _rightPaneRect, 13f, new Color(150, 156, 168), Alpha);
            }
        }

        private void DrawSellTab(SpriteBatch sb, Texture2D pixel)
        {
            int totalPages = Math.Max(1, (_bagEntries.Count + CardsPerPage - 1) / CardsPerPage);
            int start = (_sellPage - 1) * CardsPerPage;

            if (_bagEntries.Count == 0)
            {
                OrnateDraw.TextCentered(sb, "背包中暂无可上架的物品（穿戴中的装备需先卸下到背包）", _leftPaneRect, 13f, new Color(158, 164, 178), Alpha);
            }
            else
            {
                for (int slot = 0; slot < CardsPerPage && start + slot < _bagEntries.Count; slot++)
                {
                    int idx = start + slot;
                    var entry = _bagEntries[idx];
                    DrawBagCard(sb, pixel, _cardRects[slot], entry, selected: idx == _selectedBagIdx, hovered: slot == _hoverCard);
                }
            }

            DrawPaginationFooter(sb, pixel, _sellPage, totalPages, $"可上架 {_bagEntries.Count} 件");

            // Right side: inspector + price input + fee preview + confirm button
            if (_selectedBagIdx >= 0 && _selectedBagIdx < _bagEntries.Count)
            {
                var sel = _bagEntries[_selectedBagIdx];
                DrawInspectorPanel(sb, pixel, $"B:{sel.Slot}:{sel.Title}", sel.Item, sel.Title, sel.TitleColor, $"位置：{sel.BagLabel}");

                if (sel.IsStockCommodity)
                {
                    DrawButton(sb, pixel, _jumpToStockBtnRect, "标准品：去「大盘股市」挂卖 / 一键秒卖 →", _hoverJumpToStock, emerald: true, fontSize: 11.5f);
                }

                string digits = new string((_priceField.Value ?? string.Empty).Where(char.IsDigit).ToArray());
                int.TryParse(digits, NumberStyles.Integer, CultureInfo.InvariantCulture, out int price);
                bool invalidPrice = !string.IsNullOrEmpty(_priceField.Value) && (price < 2 || price > 1_000_000);
                int fee = price >= 2 ? MarketClient.ComputeFee(price) : 0;
                int net = price >= 2 ? Math.Max(0, price - fee) : 0;

                // Price label + recessed gold-rimmed input frame + placeholder + unit suffix
                Rectangle priceLabelRect = new(_rightPaneRect.X + 12, _priceBoxRect.Y, 46, _priceBoxRect.Height);
                OrnateDraw.TextLeft(sb, "售价：", priceLabelRect, 13f, new Color(255, 224, 136), Alpha, bold: true);

                OrnateWidgets.InputFrame(sb, _priceBoxRect, _priceField.IsFocused, invalidPrice, Alpha);
                if (string.IsNullOrEmpty(_priceField.Value))
                {
                    OrnateDraw.TextLeft(sb, "点此输入积分 (>=2)",
                        new Rectangle(_priceBoxRect.X + 8, _priceBoxRect.Y, _priceBoxRect.Width - 46, _priceBoxRect.Height),
                        12f, new Color(142, 148, 164), Alpha);
                }
                OrnateDraw.TextRight(sb, "积分",
                    new Rectangle(_priceBoxRect.Right - 40, _priceBoxRect.Y, 34, _priceBoxRect.Height),
                    12f, new Color(220, 190, 114), Alpha);

                int infoY = _actionBtnRect.Y - 56;
                Rectangle feeRow = new(_rightPaneRect.X + 12, infoY, _rightPaneRect.Width - 24, 22);
                Rectangle netRow = new(_rightPaneRect.X + 12, infoY + 23, _rightPaneRect.Width - 24, 24);
                OrnateDraw.TextLeft(sb, "手续费 (5%, 最低1)：", feeRow, 12f, new Color(196, 198, 208), Alpha);
                OrnateDraw.TextRight(sb, price >= 2 ? $"-{fee:N0} 积分" : "--", feeRow, 12.5f, new Color(245, 152, 132), Alpha);
                OrnateDraw.TextLeft(sb, "成交实得：", netRow, 12.5f, new Color(216, 212, 196), Alpha);
                OrnateDraw.TextRight(sb, price >= 2 ? $"{net:N0} 积分" : "请先输入定价", netRow, 14f,
                    price >= 2 ? new Color(118, 248, 162) : new Color(156, 160, 172), Alpha, bold: price >= 2);

                DrawButton(sb, pixel, _actionBtnRect, "确认上架", _hoverAction, accent: true, fontSize: 14.5f);
            }
            else
            {
                OrnateDraw.TextCentered(sb, "轻点左侧背包物品设置积分定价", _rightPaneRect, 13f, new Color(150, 156, 168), Alpha);
            }
        }

        private void DrawMyStallTab(SpriteBatch sb, Texture2D pixel)
        {
            DrawSubTabButton(sb, pixel, _subActiveRect, $"装备在售 ({_myActiveListings.Count}/{_maxListings})", _myStallSubTab == 0, _hoverSubActive);
            DrawSubTabButton(sb, pixel, _subStockRect, $"股市挂单 ({_myStockOrders.Count})", _myStallSubTab == 1, _hoverSubStock);
            DrawSubTabButton(sb, pixel, _subHistoryRect, $"成交记录 ({_myHistory.Count})", _myStallSubTab == 2, _hoverSubHistory);

            if (_myStallSubTab == 1)
            {
                DrawMyStockOrdersSubTab(sb, pixel);
                return;
            }

            if (_myStallSubTab == 0)
            {
                int totalPages = Math.Max(1, (_myActiveListings.Count + CardsPerPage - 1) / CardsPerPage);
                int start = (_myPage - 1) * CardsPerPage;

                if (_myActiveListings.Count == 0)
                {
                    OrnateDraw.TextCentered(sb, "您当前没有在售商品，点「我要上架」开始寄售！", _leftPaneRect, 13f, new Color(158, 164, 178), Alpha);
                }
                else
                {
                    for (int i = 0; i < CardsPerPage && start + i < _myActiveListings.Count; i++)
                    {
                        var item = _myActiveListings[start + i];
                        DrawListingCard(sb, pixel, _cardRects[i], item, selected: start + i == _selectedMyIdx, hovered: i == _hoverCard);
                    }
                }

                DrawPaginationFooter(sb, pixel, _myPage, totalPages, $"在售 {_myActiveListings.Count}/{_maxListings}");

                if (_selectedMyIdx >= 0 && _selectedMyIdx < _myActiveListings.Count)
                {
                    var sel = _myActiveListings[_selectedMyIdx];
                    var preview = GetOrBuildPreview($"M:{sel.Id}", sel.ItemBytesBase64, sel.Group, sel.Number, sel.Durability, sel.Level);
                    int fee = MarketClient.ComputeFee(sel.PricePoints);
                    DrawInspectorPanel(sb, pixel, $"M:{sel.Id}", preview, GetListingTitle(sel), GetListingTitleColor(sel),
                        $"上架时间：{MarketClient.FormatTimestamp(sel.CreatedAtUnix)}");

                    Rectangle info = new(_rightPaneRect.X + 12, _actionBtnRect.Y - 46, _rightPaneRect.Width - 24, 40);
                    OrnateDraw.TextCentered(sb, $"定价 {sel.PricePoints:N0} 积分 · 成交实得 {sel.PricePoints - fee:N0} 积分", info, 12.5f, new Color(255, 224, 134), Alpha);
                    DrawButton(sb, pixel, _actionBtnRect, "下架取回", _hoverAction, danger: true, fontSize: 14.5f);
                }
                else
                {
                    OrnateDraw.TextCentered(sb, "选择在售商品可查看详情或下架", _rightPaneRect, 13f, new Color(150, 156, 168), Alpha);
                }
            }
            else
            {
                // Trade history rows
                int totalPages = Math.Max(1, (_myHistory.Count + HistoryPerPage - 1) / HistoryPerPage);
                int start = (_historyPage - 1) * HistoryPerPage;
                int rowTop = _subActiveRect.Bottom + 10;
                int rowH = Math.Max(34, (_leftPaneRect.Bottom - 40 - rowTop) / HistoryPerPage);

                if (_myHistory.Count == 0)
                {
                    OrnateDraw.TextCentered(sb, "暂无历史成交记录", _leftPaneRect, 13f, new Color(158, 164, 178), Alpha);
                }
                else
                {
                    for (int i = 0; i < HistoryPerPage && start + i < _myHistory.Count; i++)
                    {
                        var rec = _myHistory[start + i];
                        Rectangle rowRect = new(_leftPaneRect.X + 8, rowTop + i * rowH, _leftPaneRect.Width - 16, rowH - 4);
                        sb.Draw(pixel, rowRect, new Color(22, 25, 34) * (0.92f * Alpha));
                        UiDrawHelper.DrawBorder(sb, rowRect, new Color(64, 64, 74) * (0.7f * Alpha), 1);

                        bool isSale = rec.IsMine;
                        string tag = isSale ? "[售出]" : "[购入]";
                        Color tagCol = isSale ? new Color(110, 245, 156) : new Color(128, 206, 255);
                        OrnateDraw.TextLeft(sb, tag, new Rectangle(rowRect.X + 6, rowRect.Y, 52, rowRect.Height), 12f, tagCol, Alpha, bold: true);

                        string title = ClipText(GetListingTitle(rec), 12.5f, rowRect.Width - 230);
                        OrnateDraw.TextLeft(sb, title, new Rectangle(rowRect.X + 58, rowRect.Y, rowRect.Width - 220, rowRect.Height), 12.5f, GetListingTitleColor(rec), Alpha);

                        string deltaText = isSale
                            ? $"+{rec.SellerNetPoints:N0} 积分 (税-{rec.FeePoints})"
                            : $"-{rec.PricePoints:N0} 积分";
                        OrnateDraw.TextRight(sb, deltaText, new Rectangle(rowRect.Right - 172, rowRect.Y + 2, 164, rowRect.Height / 2), 11.5f, tagCol, Alpha, bold: true);

                        string meta = $"{(isSale ? "买家:" + (rec.BuyerCharacter ?? "-") : "卖家:" + rec.SellerCharacter)} · {MarketClient.FormatTimestamp(rec.SoldAtUnix ?? rec.CreatedAtUnix)}";
                        OrnateDraw.TextRight(sb, meta, new Rectangle(rowRect.Right - 210, rowRect.Y + rowRect.Height / 2, 202, rowRect.Height / 2), 10.5f, new Color(152, 158, 172), Alpha);
                    }
                }

                DrawPaginationFooter(sb, pixel, _historyPage, totalPages, $"共 {_myHistory.Count} 条成交");

                OrnateDraw.TextCentered(sb, "售出所得积分（扣除5%手续费后）\n均已实时自动入账至您的积分余额\n离线卖出上线即可直接使用", _rightPaneRect, 12.5f, new Color(196, 202, 214), Alpha);
            }
        }

        private void DrawMailboxTab(SpriteBatch sb, Texture2D pixel)
        {
            int totalPages = Math.Max(1, (_mailboxItems.Count + CardsPerPage - 1) / CardsPerPage);
            int start = (_mailPage - 1) * CardsPerPage;

            if (_mailboxItems.Count == 0)
            {
                OrnateDraw.TextCentered(sb, "待领箱为空！\n（背包满时买到或下架的物品会自动暂存于此）", _leftPaneRect, 13f, new Color(158, 164, 178), Alpha);
            }
            else
            {
                for (int i = 0; i < CardsPerPage && start + i < _mailboxItems.Count; i++)
                {
                    var mail = _mailboxItems[start + i];
                    DrawMailboxCard(sb, pixel, _cardRects[i], mail, selected: start + i == _selectedMailIdx, hovered: i == _hoverCard);
                }
            }

            DrawPaginationFooter(sb, pixel, _mailPage, totalPages, $"待领 {_mailboxItems.Count} 件");

            if (_selectedMailIdx >= 0 && _selectedMailIdx < _mailboxItems.Count)
            {
                var sel = _mailboxItems[_selectedMailIdx];
                var preview = GetOrBuildPreview($"X:{sel.Id}", sel.ItemBytesBase64, sel.Group, sel.Number, sel.Durability, sel.Level);
                string reasonStr = sel.Reason == "purchase" ? "来源：交易行购入" : "来源：下架退回";
                string title = MarketClient.GetLocalizedItemTitle(preview, sel.ItemName, sel.Level, preview?.Details.IsAncient ?? false, preview?.Details.IsExcellent == true ? (byte)1 : (byte)0);
                DrawInspectorPanel(sb, pixel, $"X:{sel.Id}", preview, title, new Color(255, 226, 138), $"{reasonStr} · {MarketClient.FormatTimestamp(sel.CreatedAtUnix)}");

                Rectangle hint = new(_rightPaneRect.X + 12, _actionBtnRect.Y - 40, _rightPaneRect.Width - 24, 34);
                OrnateDraw.TextCentered(sb, "请确保背包有足够空位后领取", hint, 11.5f, new Color(172, 180, 194), Alpha);
                DrawButton(sb, pixel, _actionBtnRect, "领取入包", _hoverAction, emerald: true, fontSize: 14.5f);
            }
            else
            {
                OrnateDraw.TextCentered(sb, "轻点左侧待领物品即可提取入包", _rightPaneRect, 13f, new Color(150, 156, 168), Alpha);
            }
        }

        private void DrawListingCard(SpriteBatch sb, Texture2D pixel, Rectangle rect, MarketListingDto item, bool selected, bool hovered)
        {
            Color topBg = selected ? new Color(72, 56, 26) : (hovered ? new Color(36, 40, 52) : new Color(24, 27, 37));
            Color botBg = selected ? new Color(40, 32, 18) : new Color(15, 17, 24);
            Color rarityStripe = item.IsAncient
                ? new Color(96, 228, 255)
                : (item.ExcellentCount > 0 ? new Color(92, 224, 132) : (item.Level >= 7 ? new Color(248, 206, 108) : new Color(120, 112, 98)));
            Color border = selected ? new Color(252, 212, 112) : (hovered ? new Color(138, 118, 82) : new Color(68, 66, 74));

            UiDrawHelper.DrawVerticalGradient(sb, rect, topBg * (0.95f * Alpha), botBg * (0.95f * Alpha), 10);
            UiDrawHelper.DrawBorder(sb, rect, border * Alpha, selected ? 2 : 1);
            sb.Draw(pixel, new Rectangle(rect.X + 1, rect.Y + 3, 3, rect.Height - 6), rarityStripe * (selected ? Alpha : 0.72f * Alpha));

            int iconSz = Math.Min(rect.Height - 12, 48);
            Rectangle iconBox = new(rect.X + 8, rect.Y + (rect.Height - iconSz) / 2, iconSz, iconSz);
            sb.Draw(pixel, iconBox, new Color(9, 11, 16) * Alpha);
            UiDrawHelper.DrawBorder(sb, iconBox, (selected ? new Color(216, 178, 96) : rarityStripe) * (0.68f * Alpha), 1);

            var preview = GetOrBuildPreview($"L:{item.Id}", item.ItemBytesBase64, item.Group, item.Number, item.Durability, item.Level);
            DrawItemPreview(sb, preview, new Rectangle(iconBox.X + 2, iconBox.Y + 2, iconBox.Width - 4, iconBox.Height - 4));

            int tx = iconBox.Right + 8;
            int tw = Math.Max(40, rect.Right - tx - 8);
            string title = ClipText(GetListingTitle(item), 12.5f, tw);
            OrnateDraw.TextLeft(sb, title, new Rectangle(tx, rect.Y + 4, tw, 20), 12.5f, GetListingTitleColor(item), Alpha, bold: true);

            string summary = ClipText(item.OptionSummary, 11f, tw);
            OrnateDraw.TextLeft(sb, summary, new Rectangle(tx, rect.Y + 24, tw, 17), 11f, new Color(150, 200, 236), Alpha);

            int botY = rect.Bottom - 21;
            string seller = ClipText(item.IsMine ? "我的摊位" : item.SellerCharacter, 11f, Math.Max(40, tw - 78));
            OrnateDraw.TextLeft(sb, seller, new Rectangle(tx, botY, tw - 70, 18), 11f,
                item.IsMine ? new Color(134, 234, 168) : new Color(148, 154, 168), Alpha);
            OrnateDraw.TextRight(sb, $"{item.PricePoints:N0} 积分", new Rectangle(tx, botY, tw, 18), 12.5f, new Color(255, 218, 108), Alpha, bold: true);
        }

        private void DrawBagCard(SpriteBatch sb, Texture2D pixel, Rectangle rect, BagSellEntry entry, bool selected, bool hovered)
        {
            Color topBg = selected ? new Color(72, 56, 26) : (hovered ? new Color(36, 40, 52) : new Color(24, 27, 37));
            Color botBg = selected ? new Color(40, 32, 18) : new Color(15, 17, 24);
            Color border = selected ? new Color(252, 212, 112) : (hovered ? new Color(138, 118, 82) : new Color(68, 66, 74));

            UiDrawHelper.DrawVerticalGradient(sb, rect, topBg * (0.95f * Alpha), botBg * (0.95f * Alpha), 10);
            UiDrawHelper.DrawBorder(sb, rect, border * Alpha, selected ? 2 : 1);
            sb.Draw(pixel, new Rectangle(rect.X + 1, rect.Y + 3, 3, rect.Height - 6), entry.TitleColor * (selected ? Alpha : 0.65f * Alpha));

            int iconSz = Math.Min(rect.Height - 12, 48);
            Rectangle iconBox = new(rect.X + 8, rect.Y + (rect.Height - iconSz) / 2, iconSz, iconSz);
            sb.Draw(pixel, iconBox, new Color(9, 11, 16) * Alpha);
            UiDrawHelper.DrawBorder(sb, iconBox, border * (0.65f * Alpha), 1);
            DrawItemPreview(sb, entry.Item, new Rectangle(iconBox.X + 2, iconBox.Y + 2, iconBox.Width - 4, iconBox.Height - 4));

            int tx = iconBox.Right + 8;
            int tw = Math.Max(40, rect.Right - tx - 8);
            string title = ClipText(entry.Title, 12.5f, tw);
            OrnateDraw.TextLeft(sb, title, new Rectangle(tx, rect.Y + 6, tw, 20), 12.5f, entry.TitleColor, Alpha, bold: true);
            OrnateDraw.TextLeft(sb, ClipText(entry.OptionSummary, 11f, tw), new Rectangle(tx, rect.Y + 27, tw, 17), 11f, new Color(150, 200, 236), Alpha);
            OrnateDraw.TextLeft(sb, entry.IsStockCommodity ? $"{entry.BagLabel} · 可上股市" : entry.BagLabel, new Rectangle(tx, rect.Bottom - 20, tw, 16), 10.5f,
                entry.IsStockCommodity ? new Color(134, 224, 166) : new Color(156, 162, 176), Alpha);
        }

        private void DrawMailboxCard(SpriteBatch sb, Texture2D pixel, Rectangle rect, MarketMailboxDto mail, bool selected, bool hovered)
        {
            Color topBg = selected ? new Color(34, 64, 46) : (hovered ? new Color(34, 42, 46) : new Color(22, 26, 34));
            Color botBg = selected ? new Color(20, 38, 28) : new Color(14, 17, 24);
            Color border = selected ? new Color(122, 244, 166) : new Color(76, 108, 92);

            UiDrawHelper.DrawVerticalGradient(sb, rect, topBg * (0.95f * Alpha), botBg * (0.95f * Alpha), 10);
            UiDrawHelper.DrawBorder(sb, rect, border * Alpha, selected ? 2 : 1);
            sb.Draw(pixel, new Rectangle(rect.X + 1, rect.Y + 3, 3, rect.Height - 6), new Color(114, 236, 160) * (selected ? Alpha : 0.65f * Alpha));

            int iconSz = Math.Min(rect.Height - 12, 48);
            Rectangle iconBox = new(rect.X + 8, rect.Y + (rect.Height - iconSz) / 2, iconSz, iconSz);
            sb.Draw(pixel, iconBox, new Color(9, 11, 16) * Alpha);
            UiDrawHelper.DrawBorder(sb, iconBox, border * (0.65f * Alpha), 1);

            var preview = GetOrBuildPreview($"X:{mail.Id}", mail.ItemBytesBase64, mail.Group, mail.Number, mail.Durability, mail.Level);
            DrawItemPreview(sb, preview, new Rectangle(iconBox.X + 2, iconBox.Y + 2, iconBox.Width - 4, iconBox.Height - 4));

            int tx = iconBox.Right + 8;
            int tw = Math.Max(40, rect.Right - tx - 8);
            string title = ClipText(MarketClient.GetLocalizedItemTitle(preview, mail.ItemName, mail.Level, preview?.Details.IsAncient ?? false, preview?.Details.IsExcellent == true ? (byte)1 : (byte)0), 12.5f, tw);
            OrnateDraw.TextLeft(sb, title, new Rectangle(tx, rect.Y + 5, tw, 20), 12.5f, new Color(255, 228, 146), Alpha, bold: true);
            OrnateDraw.TextLeft(sb, ClipText(mail.OptionSummary, 11f, tw), new Rectangle(tx, rect.Y + 26, tw, 17), 11f, new Color(150, 200, 236), Alpha);
            string tag = mail.Reason is "purchase" or "stock_buy" ? "交易行购入" : "撤单/下架退回";
            OrnateDraw.TextLeft(sb, $"{tag} · {MarketClient.FormatTimestamp(mail.CreatedAtUnix)}", new Rectangle(tx, rect.Bottom - 20, tw, 16), 10.5f, new Color(138, 224, 168), Alpha);
        }

        private void DrawInspectorPanel(
            SpriteBatch sb,
            Texture2D pixel,
            string cacheKey,
            InventoryItem invItem,
            string title,
            Color titleColor,
            string subtitle)
        {
            Rectangle iconBox = new(_rightPaneRect.X + 12, _rightPaneRect.Y + 10, 54, 54);
            sb.Draw(pixel, iconBox, new Color(8, 10, 14) * Alpha);
            UiDrawHelper.DrawBorder(sb, iconBox, new Color(152, 124, 72) * Alpha, 1);
            DrawItemPreview(sb, invItem, new Rectangle(iconBox.X + 3, iconBox.Y + 3, iconBox.Width - 6, iconBox.Height - 6));

            int tx = iconBox.Right + 10;
            int tw = Math.Max(60, _rightPaneRect.Right - tx - 10);
            float tSz = OrnateDraw.FitSize(title, 14f, tw, 11f);
            OrnateDraw.TextLeft(sb, title, new Rectangle(tx, iconBox.Y + 4, tw, 24), tSz, titleColor, Alpha, bold: true);
            OrnateDraw.TextLeft(sb, ClipText(subtitle, 11.5f, tw), new Rectangle(tx, iconBox.Y + 30, tw, 20), 11.5f, new Color(172, 178, 192), Alpha);

            // Tooltip box
            sb.Draw(pixel, _tooltipAreaRect, new Color(9, 11, 16) * (0.94f * Alpha));
            UiDrawHelper.DrawBorder(sb, _tooltipAreaRect, new Color(56, 56, 68) * Alpha, 1);

            if (invItem != null)
            {
                if (_cachedTooltipKey != cacheKey)
                {
                    _cachedTooltipKey = cacheKey;
                    _cachedTooltipLines = ItemUiHelper.BuildTooltipLines(invItem, new ItemTooltipContext
                    {
                        Type = ItemTooltipType.Inventory,
                        NpcShopOpen = false,
                        IsEquipped = false,
                    });
                    _tooltipScrollOffset = 0;
                }

                int lineH = 18;
                int maxVisible = Math.Max(1, (_tooltipAreaRect.Height - 10) / lineH);
                int maxScroll = Math.Max(0, _cachedTooltipLines.Count - maxVisible);
                _tooltipScrollOffset = Math.Clamp(_tooltipScrollOffset, 0, maxScroll);

                int y = _tooltipAreaRect.Y + 6;
                int shown = 0;
                for (int i = _tooltipScrollOffset; i < _cachedTooltipLines.Count && shown < maxVisible; i++)
                {
                    var (lineText, lineCol) = _cachedTooltipLines[i];
                    if (string.IsNullOrWhiteSpace(lineText))
                    {
                        y += 6;
                        continue;
                    }
                    string clipped = ClipText(lineText, 11.5f, _tooltipAreaRect.Width - 14);
                    OrnateDraw.TextCentered(sb, clipped, new Rectangle(_tooltipAreaRect.X + 6, y, _tooltipAreaRect.Width - 12, lineH), 11.5f, lineCol, Alpha);
                    y += lineH;
                    shown++;
                }
            }
        }

        private void DrawPaginationFooter(SpriteBatch sb, Texture2D pixel, int page, int totalPages, string countText)
        {
            DrawButton(sb, pixel, _prevPageRect, "< 上一页", _hoverPrev && page > 1, accent: false, disabled: page <= 1);
            DrawButton(sb, pixel, _nextPageRect, "下一页 >", _hoverNext && page < totalPages, accent: false, disabled: page >= totalPages);
            Rectangle mid = new(_prevPageRect.Right + 6, _prevPageRect.Y, _nextPageRect.X - _prevPageRect.Right - 12, _prevPageRect.Height);
            OrnateDraw.TextCentered(sb, $"{page} / {totalPages}   ({countText})", mid, 12f, new Color(214, 212, 204), Alpha);
        }

        private void DrawSubTabButton(SpriteBatch sb, Texture2D pixel, Rectangle rect, string label, bool active, bool hovered)
        {
            if (active)
                UiDrawHelper.DrawVerticalGradient(sb, rect, new Color(104, 76, 28) * Alpha, new Color(58, 42, 18) * Alpha, 8);
            else
                UiDrawHelper.DrawVerticalGradient(sb, rect, (hovered ? new Color(46, 46, 56) : new Color(28, 30, 40)) * Alpha, new Color(18, 20, 28) * Alpha, 8);
            Color bd = active ? new Color(238, 198, 106) : (hovered ? new Color(128, 114, 82) : new Color(76, 74, 82));
            UiDrawHelper.DrawBorder(sb, rect, bd * Alpha, 1);
            OrnateDraw.TextCentered(sb, label, rect, 12f, active ? new Color(255, 238, 168) : new Color(198, 202, 212), Alpha, bold: active);
        }

        private void DrawButton(
            SpriteBatch sb,
            Texture2D pixel,
            Rectangle rect,
            string label,
            bool hovered,
            bool accent = false,
            bool danger = false,
            bool emerald = false,
            bool disabled = false,
            float fontSize = 12.5f)
        {
            Color topBg, botBg, bd, fg, sheen;
            if (disabled)
            {
                topBg = new Color(28, 30, 38);
                botBg = new Color(18, 20, 26);
                bd = new Color(56, 58, 66);
                fg = new Color(108, 112, 122);
                sheen = Color.Transparent;
            }
            else if (danger)
            {
                topBg = hovered ? new Color(168, 56, 52) : new Color(132, 42, 40);
                botBg = hovered ? new Color(110, 34, 34) : new Color(84, 24, 26);
                bd = hovered ? new Color(246, 142, 134) : new Color(210, 112, 104);
                fg = Color.White;
                sheen = new Color(255, 190, 184) * 0.32f;
            }
            else if (emerald)
            {
                topBg = hovered ? new Color(42, 152, 92) : new Color(30, 118, 70);
                botBg = hovered ? new Color(24, 98, 58) : new Color(18, 76, 46);
                bd = hovered ? new Color(148, 248, 184) : new Color(108, 216, 148);
                fg = Color.White;
                sheen = new Color(196, 255, 218) * 0.30f;
            }
            else if (accent)
            {
                topBg = hovered ? new Color(196, 148, 54) : new Color(158, 116, 38);
                botBg = hovered ? new Color(128, 92, 30) : new Color(98, 70, 22);
                bd = hovered ? new Color(255, 228, 148) : new Color(236, 196, 106);
                fg = Color.White;
                sheen = new Color(255, 244, 196) * 0.36f;
            }
            else
            {
                topBg = hovered ? new Color(64, 62, 72) : new Color(42, 44, 54);
                botBg = hovered ? new Color(36, 38, 48) : new Color(24, 26, 34);
                bd = hovered ? new Color(162, 138, 92) : new Color(104, 100, 96);
                fg = hovered ? new Color(255, 244, 212) : new Color(228, 228, 236);
                sheen = new Color(224, 216, 198) * 0.16f;
            }

            UiDrawHelper.DrawVerticalGradient(sb, rect, topBg * Alpha, botBg * Alpha, 8);
            UiDrawHelper.DrawBorder(sb, rect, bd * Alpha, 1);
            if (!disabled && rect.Height >= 16)
            {
                sb.Draw(pixel, new Rectangle(rect.X + 2, rect.Y + 1, Math.Max(0, rect.Width - 4), 1), sheen * Alpha);
            }
            OrnateDraw.TextCentered(sb, label, rect, fontSize, fg, Alpha, bold: accent || danger || emerald);
        }

        private static int ComputeBagFingerprint()
        {
            var state = MuGame.Network?.GetCharacterState();
            if (state == null)
                return 0;
            var items = state.GetInventoryItems();
            int hash = items.Count * 397 ^ (int)state.InventoryZen;
            foreach (var kv in items)
            {
                if (kv.Key < 12 || kv.Key >= 204 || kv.Value == null)
                    continue;
                int b0 = kv.Value.Length > 0 ? kv.Value[0] : 0;
                int b1 = kv.Value.Length > 1 ? kv.Value[1] : 0;
                int b2 = kv.Value.Length > 2 ? kv.Value[2] : 0;
                hash ^= ((kv.Key << 16) ^ (b0 << 8) ^ b1 ^ (b2 << 4)) * 31;
            }
            return hash;
        }

        private InventoryItem GetOrBuildPreview(string key, string base64, byte group, short number, byte dur, byte level)
        {
            if (_previewCache.TryGetValue(key, out var cached))
                return cached;

            if (_previewCache.Count > 160)
                _previewCache.Clear();

            var built = MarketClient.BuildPreviewItem(base64, group, number, dur, level);
            _previewCache[key] = built;
            return built;
        }

        private void DrawItemPreview(SpriteBatch sb, InventoryItem invItem, Rectangle area)
        {
            if (invItem?.Definition == null || area.Width <= 4 || area.Height <= 4)
                return;

            int slotW = Math.Max(1, invItem.Definition.Width);
            int slotH = Math.Max(1, invItem.Definition.Height);
            float itemAspect = Math.Clamp((float)slotW / slotH, 0.55f, 1.35f);
            int maxW = Math.Max(16, (int)(area.Width * 0.88f));
            int maxH = Math.Max(16, (int)(area.Height * 0.88f));

            int drawW, drawH;
            if (maxW / itemAspect <= maxH)
            {
                drawW = maxW;
                drawH = Math.Max(14, (int)MathF.Round(maxW / itemAspect));
            }
            else
            {
                drawH = maxH;
                drawW = Math.Max(14, (int)MathF.Round(maxH * itemAspect));
            }

            Rectangle drawRect = new(
                area.X + (area.Width - drawW) / 2,
                area.Y + (area.Height - drawH) / 2,
                drawW,
                drawH);

            Texture2D tex = null;
            if (!string.IsNullOrEmpty(invItem.Definition.TexturePath) &&
                !invItem.Definition.TexturePath.EndsWith(".bmd", StringComparison.OrdinalIgnoreCase))
            {
                tex = TextureLoader.Instance.GetTexture2D(invItem.Definition.TexturePath);
                if (tex == null)
                    _ = TextureLoader.Instance.Prepare(invItem.Definition.TexturePath);
            }
            else
            {
                int renderH = 64;
                int renderW = Math.Clamp((int)MathF.Round(renderH * itemAspect), 36, 84);
                tex = BmdPreviewRenderer.GetPreview(invItem, renderW, renderH);
            }

            if (tex != null && !tex.IsDisposed)
                sb.Draw(tex, drawRect, Color.White * Alpha);
        }

        private int GetDisplayPoints()
        {
            if (MarketClient.HasToken)
                return MarketClient.Points;
            return XShopState.HasSynced ? XShopState.Points : 0;
        }

        private string GetListingTitle(MarketListingDto item)
        {
            var preview = GetOrBuildPreview($"L:{item.Id}", item.ItemBytesBase64, item.Group, item.Number, item.Durability, item.Level);
            return MarketClient.GetLocalizedItemTitle(preview, item.ItemName, item.Level, item.IsAncient, item.ExcellentCount);
        }

        private static Color GetListingTitleColor(MarketListingDto item)
        {
            if (item.IsAncient) return new Color(110, 236, 255);
            if (item.ExcellentCount > 0) return new Color(112, 245, 148);
            if (item.Level >= 7) return new Color(255, 218, 118);
            return new Color(238, 236, 228);
        }

        private static string ClipText(string text, float fontSize, float maxWidth)
        {
            if (string.IsNullOrEmpty(text))
                return string.Empty;
            if (OrnateDraw.Measure(text, fontSize).X <= maxWidth)
                return text;
            string s = text;
            while (s.Length > 1 && OrnateDraw.Measure(s + "…", fontSize).X > maxWidth)
                s = s[..^1];
            return s + "…";
        }
    }
}
