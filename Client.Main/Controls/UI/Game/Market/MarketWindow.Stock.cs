using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Client.Main.Controllers;
using Client.Main.Controls.UI.Common;
using Client.Main.Controls.UI.Game.Common;
using Client.Main.Controls.UI.Game.XShop;
using Client.Main.Controls.UI.Ornate;
using Client.Main.Helpers;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Client.Main.Controls.UI.Game.Market
{
    public sealed partial class MarketWindow
    {
        private static readonly (string Key, string Label)[] s_stockSorts =
        {
            ("hot", "热门"),
            ("gainers", "涨幅↑"),
            ("losers", "跌幅↓"),
            ("volume", "成交量"),
            ("bag", "我持有"),
        };

        // Chinese stock convention: Red = Up, Green = Down
        private static readonly Color StockUpColor = new(252, 92, 92);
        private static readonly Color StockUpBg = new(92, 24, 28);
        private static readonly Color StockDownColor = new(68, 222, 134);
        private static readonly Color StockDownBg = new(20, 72, 46);
        private static readonly Color StockFlatColor = new(168, 174, 188);
        private static readonly Color StockFlatBg = new(38, 42, 54);

        private const int StockRowsPerPage = 8;
        private const int MyStockOrdersPerPage = 6;

        // Stock Exchange state
        private int _stockSortIdx;
        private int _stockPage = 1;
        private List<StockTickerDto> _stockBoard = new();
        private string _selectedSymbolKey = "14:15:0";
        private StockDetailResponse _stockDetail;
        private List<StockOrderDto> _myStockOrders = new();
        private int _myStockOrderPage = 1;
        private bool _stockSellMode; // false = Buy / 求购, true = Sell / 挂卖
        private bool _stockBusy;

        // Child TextFields for Stock trade ticket
        private TextFieldControl _stockPriceField;
        private TextFieldControl _stockQtyField;

        // Stock layout rects
        private Rectangle _tickerBarRect;
        private readonly List<(Rectangle Rect, string SymbolKey)> _tickerChipRects = new();
        private Rectangle _stockLeftPaneRect;
        private Rectangle _stockRightPaneRect;
        private readonly Rectangle[] _stockSortRects = new Rectangle[5];
        private readonly Rectangle[] _stockRowRects = new Rectangle[StockRowsPerPage];
        private Rectangle _stockPrevRect;
        private Rectangle _stockNextRect;
        private int _visibleBookLevels = 5;

        // Right stock detail rects
        private Rectangle _stockHeaderRect;
        private Rectangle _stockBookRect;
        private Rectangle _stockChartRect;
        private Rectangle _stockTapeRect;
        private readonly Rectangle[] _askLevelRects = new Rectangle[5];
        private readonly Rectangle[] _bidLevelRects = new Rectangle[5];
        private Rectangle _stockBuyTabRect;
        private Rectangle _stockSellTabRect;
        private Rectangle _stockPriceBoxRect;
        private Rectangle _stockQtyMinusRect;
        private Rectangle _stockQtyBoxRect;
        private Rectangle _stockQtyPlusRect;
        private Rectangle _stockQtyMaxRect;
        private Rectangle _stockLimitBtnRect;
        private Rectangle _stockMarketBtnRect;

        // MyStall -> Stock Orders cancel button rects
        private readonly List<(Rectangle Rect, StockOrderDto Order)> _myStockCancelRects = new();

        // Jump-to-Stock button inside Sell tab when a standard commodity is selected
        private Rectangle _jumpToStockBtnRect;
        private bool _hoverJumpToStock;

        // Stock hover state
        private int _hoverStockSort = -1;
        private int _hoverStockRow = -1;
        private int _hoverAskIdx = -1;
        private int _hoverBidIdx = -1;
        private bool _hoverStockPrev;
        private bool _hoverStockNext;
        private bool _hoverStockBuyTab;
        private bool _hoverStockSellTab;
        private bool _hoverStockLimitBtn;
        private bool _hoverStockMarketBtn;
        private bool _hoverQtyMinus;
        private bool _hoverQtyPlus;
        private bool _hoverQtyMax;

        private void InitializeStockFields()
        {
            _stockPriceField = TextFieldControl.Create();
            _stockPriceField.AutoViewSize = false;
            _stockPriceField.NumericOnly = true;
            _stockPriceField.Label = "委托单价（积分）";
            _stockPriceField.Placeholder = "输入单价";
            _stockPriceField.Visible = false;
            OrnateWidgets.StyleTextField(_stockPriceField, 13f);
            _stockPriceField.TextColor = new Color(255, 226, 126);
            _stockPriceField.EnterKeyPressed += (_, _) => _stockPriceField.OnBlur();
            Controls.Add(_stockPriceField);

            _stockQtyField = TextFieldControl.Create();
            _stockQtyField.AutoViewSize = false;
            _stockQtyField.NumericOnly = true;
            _stockQtyField.Label = "委托数量";
            _stockQtyField.Placeholder = "1";
            _stockQtyField.Value = "1";
            _stockQtyField.Visible = false;
            OrnateWidgets.StyleTextField(_stockQtyField, 13f);
            _stockQtyField.TextColor = Color.White;
            _stockQtyField.EnterKeyPressed += (_, _) => _stockQtyField.OnBlur();
            Controls.Add(_stockQtyField);
        }

        private void HideStockFields()
        {
            if (_stockPriceField != null)
            {
                _stockPriceField.Visible = false;
                _stockPriceField.OnBlur();
            }

            if (_stockQtyField != null)
            {
                _stockQtyField.Visible = false;
                _stockQtyField.OnBlur();
            }
        }

        private void ComputeStockLayoutRects(Rectangle r, int pad, int bodyTop, int bodyH)
        {
            // Left: Market board (45%), Right: Pro order book + chart + trade ticket (55%)
            int leftW = Math.Clamp((int)((r.Width - pad * 2 - 10) * 0.45f), 290, 440);
            int rightW = Math.Max(340, r.Width - pad * 2 - leftW - 10);
            _stockLeftPaneRect = new Rectangle(r.X + pad, bodyTop, leftW, bodyH);
            _stockRightPaneRect = new Rectangle(_stockLeftPaneRect.Right + 10, bodyTop, rightW, bodyH);

            // Sort pills at top of stock left pane
            int sortY = _stockLeftPaneRect.Y + 6;
            int sortH = 26;
            int sortGap = 4;
            int sortW = (_stockLeftPaneRect.Width - 12 - sortGap * (s_stockSorts.Length - 1)) / s_stockSorts.Length;
            for (int i = 0; i < s_stockSorts.Length; i++)
            {
                _stockSortRects[i] = new Rectangle(_stockLeftPaneRect.X + 6 + i * (sortW + sortGap), sortY, sortW, sortH);
            }

            // Column header (18px) + 8 ticker rows + footer (32px)
            int listTop = sortY + sortH + 22;
            int footerH = 32;
            int listBottom = _stockLeftPaneRect.Bottom - footerH - 4;
            int rowH = Math.Max(26, (listBottom - listTop) / StockRowsPerPage);
            for (int i = 0; i < StockRowsPerPage; i++)
            {
                _stockRowRects[i] = new Rectangle(_stockLeftPaneRect.X + 6, listTop + i * rowH, _stockLeftPaneRect.Width - 12, rowH - 3);
            }

            int pageY = _stockLeftPaneRect.Bottom - footerH;
            _stockPrevRect = new Rectangle(_stockLeftPaneRect.X + 8, pageY + 2, 70, 26);
            _stockNextRect = new Rectangle(_stockLeftPaneRect.Right - 78, pageY + 2, 70, 26);

            // Right detail layout
            int rx = _stockRightPaneRect.X + 8;
            int rw = _stockRightPaneRect.Width - 16;
            _stockHeaderRect = new Rectangle(rx, _stockRightPaneRect.Y + 6, rw, 44);

            // Bottom trade ticket (fixed 130px height)
            int ticketH = 128;
            int ticketTop = _stockRightPaneRect.Bottom - ticketH - 6;

            // Middle area between header and trade ticket: Left 47% Order Book, Right 53% Chart + Tape
            int midTop = _stockHeaderRect.Bottom + 6;
            int midH = Math.Max(140, ticketTop - midTop - 6);
            int bookW = Math.Clamp((int)(rw * 0.47f), 160, 260);
            int chartW = Math.Max(140, rw - bookW - 8);
            _stockBookRect = new Rectangle(rx, midTop, bookW, midH);

            int chartH = Math.Max(78, (int)(midH * 0.58f));
            _stockChartRect = new Rectangle(_stockBookRect.Right + 8, midTop, chartW, chartH);
            _stockTapeRect = new Rectangle(_stockChartRect.X, _stockChartRect.Bottom + 5, chartW, Math.Max(50, midH - chartH - 5));

            // Adaptive 5-level (or 3-level on short viewports) asks + center spread + bids (zero overflow!)
            int bookInnerTop = _stockBookRect.Y + 20;
            int bookInnerH = Math.Max(90, _stockBookRect.Height - 24);
            int midBarH = 22;
            _visibleBookLevels = bookInnerH >= (midBarH + 10 * 14) ? 5 : 3;
            int halfH = Math.Max(36, (bookInnerH - midBarH) / 2);
            int lvlH = Math.Max(12, halfH / _visibleBookLevels);
            for (int i = 0; i < 5; i++)
            {
                _askLevelRects[i] = i < _visibleBookLevels
                    ? new Rectangle(_stockBookRect.X + 4, bookInnerTop + i * lvlH, _stockBookRect.Width - 8, lvlH - 1)
                    : Rectangle.Empty;
            }

            int bidStartY = bookInnerTop + lvlH * _visibleBookLevels + midBarH;
            for (int i = 0; i < 5; i++)
            {
                _bidLevelRects[i] = i < _visibleBookLevels
                    ? new Rectangle(_stockBookRect.X + 4, bidStartY + i * lvlH, _stockBookRect.Width - 8, lvlH - 1)
                    : Rectangle.Empty;
            }

            // Trade ticket controls
            int modeH = 26;
            int halfBtnW = (rw - 8) / 2;
            _stockBuyTabRect = new Rectangle(rx, ticketTop, halfBtnW, modeH);
            _stockSellTabRect = new Rectangle(rx + halfBtnW + 8, ticketTop, halfBtnW, modeH);

            int inputY = ticketTop + modeH + 8;
            int inputH = 30;
            // Price input on left half, Qty input + [-][+][MAX] on right half
            int priceLblW = 36;
            int priceBoxW = Math.Max(80, halfBtnW - priceLblW);
            _stockPriceBoxRect = new Rectangle(rx + priceLblW, inputY, priceBoxW, inputH);

            int qtySectionX = rx + halfBtnW + 8;
            int qtyLblW = 36;
            int btnSq = 24;
            int maxW = 34;
            int qtyBoxW = Math.Max(36, halfBtnW - qtyLblW - btnSq * 2 - maxW - 9);
            _stockQtyMinusRect = new Rectangle(qtySectionX + qtyLblW, inputY + 3, btnSq, btnSq);
            _stockQtyBoxRect = new Rectangle(_stockQtyMinusRect.Right + 3, inputY, qtyBoxW, inputH);
            _stockQtyPlusRect = new Rectangle(_stockQtyBoxRect.Right + 3, inputY + 3, btnSq, btnSq);
            _stockQtyMaxRect = new Rectangle(_stockQtyPlusRect.Right + 3, inputY + 3, maxW, btnSq);

            int actionY = ticketTop + ticketH - 34;
            _stockLimitBtnRect = new Rectangle(rx, actionY, (int)(rw * 0.54f), 34);
            _stockMarketBtnRect = new Rectangle(_stockLimitBtnRect.Right + 8, actionY, rw - _stockLimitBtnRect.Width - 8, 34);

            // Position child TextFields cleanly
            bool showStockInputs = Visible && _activeTab == MarketTab.Stock;
            if (_stockPriceField != null)
            {
                _stockPriceField.Visible = showStockInputs;
                if (showStockInputs)
                {
                    _stockPriceField.X = (_stockPriceBoxRect.X + 4) - r.X;
                    _stockPriceField.Y = _stockPriceBoxRect.Y - r.Y;
                    _stockPriceField.ViewSize = new Point(Math.Max(40, _stockPriceBoxRect.Width - 34), _stockPriceBoxRect.Height);
                    _stockPriceField.ControlSize = _stockPriceField.ViewSize;
                }
            }

            if (_stockQtyField != null)
            {
                _stockQtyField.Visible = showStockInputs;
                if (showStockInputs)
                {
                    _stockQtyField.X = (_stockQtyBoxRect.X + 4) - r.X;
                    _stockQtyField.Y = _stockQtyBoxRect.Y - r.Y;
                    _stockQtyField.ViewSize = new Point(Math.Max(26, _stockQtyBoxRect.Width - 8), _stockQtyBoxRect.Height);
                    _stockQtyField.ControlSize = _stockQtyField.ViewSize;
                }
            }

            // Quick jump button inside Sell tab (above tooltip area)
            _jumpToStockBtnRect = new Rectangle(_rightPaneRect.X + 12, _rightPaneRect.Y + 68, _rightPaneRect.Width - 24, 24);
        }

        private void UpdateStockHover(Point pos, bool overWin)
        {
            _hoverStockSort = -1;
            _hoverStockRow = -1;
            _hoverAskIdx = -1;
            _hoverBidIdx = -1;
            _hoverStockPrev = false;
            _hoverStockNext = false;
            _hoverStockBuyTab = false;
            _hoverStockSellTab = false;
            _hoverStockLimitBtn = false;
            _hoverStockMarketBtn = false;
            _hoverQtyMinus = false;
            _hoverQtyPlus = false;
            _hoverQtyMax = false;
            _hoverJumpToStock = overWin && _activeTab == MarketTab.Sell && _jumpToStockBtnRect.Contains(pos);

            if (!overWin || _activeTab != MarketTab.Stock)
                return;

            for (int i = 0; i < _stockSortRects.Length; i++)
            {
                if (_stockSortRects[i].Contains(pos)) { _hoverStockSort = i; break; }
            }

            for (int i = 0; i < _stockRowRects.Length; i++)
            {
                if (_stockRowRects[i].Contains(pos)) { _hoverStockRow = i; break; }
            }

            for (int i = 0; i < _visibleBookLevels; i++)
            {
                if (_askLevelRects[i].Contains(pos)) { _hoverAskIdx = i; break; }
                if (_bidLevelRects[i].Contains(pos)) { _hoverBidIdx = i; break; }
            }

            _hoverStockPrev = _stockPrevRect.Contains(pos);
            _hoverStockNext = _stockNextRect.Contains(pos);
            _hoverStockBuyTab = _stockBuyTabRect.Contains(pos);
            _hoverStockSellTab = _stockSellTabRect.Contains(pos);
            _hoverStockLimitBtn = _stockLimitBtnRect.Contains(pos);
            _hoverStockMarketBtn = _stockMarketBtnRect.Contains(pos);
            _hoverQtyMinus = _stockQtyMinusRect.Contains(pos);
            _hoverQtyPlus = _stockQtyPlusRect.Contains(pos);
            _hoverQtyMax = _stockQtyMaxRect.Contains(pos);
        }

        private bool TryFocusStockInputOnPress(Point pos)
        {
            if (_activeTab != MarketTab.Stock)
                return false;

            if (_stockPriceField is { Visible: true } && (_stockPriceBoxRect.Contains(pos) || _stockPriceField.DisplayRectangle.Contains(pos)))
            {
                if (!_stockPriceField.IsFocused)
                    Scene?.FocusControlIfInteractive(_stockPriceField);
                if (_stockQtyField is { IsFocused: true })
                    _stockQtyField.OnBlur();
                Scene?.SetMouseInputConsumed();
                return true;
            }

            if (_stockQtyField is { Visible: true } && (_stockQtyBoxRect.Contains(pos) || _stockQtyField.DisplayRectangle.Contains(pos)))
            {
                if (!_stockQtyField.IsFocused)
                    Scene?.FocusControlIfInteractive(_stockQtyField);
                if (_stockPriceField is { IsFocused: true })
                    _stockPriceField.OnBlur();
                Scene?.SetMouseInputConsumed();
                return true;
            }

            return false;
        }

        private bool IsPointerOverStockInput(Point pos)
        {
            if (_activeTab != MarketTab.Stock)
                return false;
            return (_stockPriceField is { Visible: true } && (_stockPriceBoxRect.Contains(pos) || _stockPriceField.DisplayRectangle.Contains(pos)))
                || (_stockQtyField is { Visible: true } && (_stockQtyBoxRect.Contains(pos) || _stockQtyField.DisplayRectangle.Contains(pos)));
        }

        private void BlurStockInputs()
        {
            if (_stockPriceField is { IsFocused: true }) _stockPriceField.OnBlur();
            if (_stockQtyField is { IsFocused: true }) _stockQtyField.OnBlur();
        }

        private bool HandleTickerBarClick(Point pos)
        {
            if (!_tickerBarRect.Contains(pos))
                return false;

            for (int i = 0; i < _tickerChipRects.Count; i++)
            {
                if (_tickerChipRects[i].Rect.Contains(pos))
                {
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    _activeTab = MarketTab.Stock;
                    SelectStockSymbol(_tickerChipRects[i].SymbolKey, sellMode: null);
                    return true;
                }
            }

            return true;
        }

        private void SelectStockSymbol(string symbolKey, bool? sellMode)
        {
            if (string.IsNullOrWhiteSpace(symbolKey))
                return;
            bool changed = !string.Equals(_selectedSymbolKey, symbolKey, StringComparison.Ordinal);
            _selectedSymbolKey = symbolKey;
            if (sellMode.HasValue)
                _stockSellMode = sellMode.Value;
            if (changed && _stockPriceField != null)
                _stockPriceField.Value = string.Empty;
            if (_stockQtyField != null)
                _stockQtyField.Value = "1";
            _ = FetchStockDetailAsync(_selectedSymbolKey);
        }

        private void HandleStockClick()
        {
            if (_hoverStockSort >= 0)
            {
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                if (_stockSortIdx != _hoverStockSort)
                {
                    _stockSortIdx = _hoverStockSort;
                    _stockPage = 1;
                    _ = FetchStockBoardAsync();
                }
                return;
            }

            int start = (_stockPage - 1) * StockRowsPerPage;
            if (_hoverStockRow >= 0 && start + _hoverStockRow < _stockBoard.Count)
            {
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                var picked = _stockBoard[start + _hoverStockRow];
                SelectStockSymbol(picked.SymbolKey, sellMode: null);
                return;
            }

            if (_hoverStockPrev && _stockPage > 1)
            {
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                _stockPage--;
                return;
            }

            int totalPages = Math.Max(1, (_stockBoard.Count + StockRowsPerPage - 1) / StockRowsPerPage);
            if (_hoverStockNext && _stockPage < totalPages)
            {
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                _stockPage++;
                return;
            }

            // Click on Ask1..AskN or Bid1..BidN -> auto-fill price input!
            if (_hoverAskIdx >= 0 && _stockDetail?.Asks != null)
            {
                int askIdx = (_visibleBookLevels - 1) - _hoverAskIdx;
                if (askIdx >= 0 && askIdx < _stockDetail.Asks.Count)
                {
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    _stockPriceField.Value = _stockDetail.Asks[askIdx].UnitPrice.ToString(CultureInfo.InvariantCulture);
                    return;
                }
            }

            if (_hoverBidIdx >= 0 && _stockDetail?.Bids != null && _hoverBidIdx < _stockDetail.Bids.Count)
            {
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                _stockPriceField.Value = _stockDetail.Bids[_hoverBidIdx].UnitPrice.ToString(CultureInfo.InvariantCulture);
                return;
            }

            if (_hoverStockBuyTab)
            {
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                _stockSellMode = false;
                return;
            }

            if (_hoverStockSellTab)
            {
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                _stockSellMode = true;
                return;
            }

            if (_hoverQtyMinus)
            {
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                int cur = ParseStockQty();
                _stockQtyField.Value = Math.Max(1, cur - 1).ToString(CultureInfo.InvariantCulture);
                return;
            }

            if (_hoverQtyPlus)
            {
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                int cur = ParseStockQty();
                int cap = _stockSellMode ? Math.Max(1, Math.Min(50, GetSelectedStockBagCount())) : 50;
                _stockQtyField.Value = Math.Min(cap, cur + 1).ToString(CultureInfo.InvariantCulture);
                return;
            }

            if (_hoverQtyMax)
            {
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                if (_stockSellMode)
                {
                    int bagCnt = Math.Clamp(GetSelectedStockBagCount(), 1, 50);
                    _stockQtyField.Value = bagCnt.ToString(CultureInfo.InvariantCulture);
                }
                else
                {
                    int price = ParseStockPrice();
                    if (price <= 0)
                        price = _stockDetail?.Ticker?.BestAsk > 0 ? _stockDetail.Ticker.BestAsk : 2;
                    int affordable = Math.Clamp(GetDisplayPoints() / Math.Max(2, price), 1, 50);
                    _stockQtyField.Value = affordable.ToString(CultureInfo.InvariantCulture);
                }
                return;
            }

            if (_hoverStockLimitBtn)
            {
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                PromptPlaceStockOrder(marketOrder: false);
                return;
            }

            if (_hoverStockMarketBtn)
            {
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                PromptPlaceStockOrder(marketOrder: true);
                return;
            }
        }

        private bool HandleMyStockOrderClick(Point pos)
        {
            for (int i = 0; i < _myStockCancelRects.Count; i++)
            {
                if (_myStockCancelRects[i].Rect.Contains(pos))
                {
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    PromptCancelStockOrder(_myStockCancelRects[i].Order);
                    return true;
                }
            }

            return false;
        }

        private int ParseStockPrice()
        {
            string digits = new string((_stockPriceField?.Value ?? string.Empty).Where(char.IsDigit).ToArray());
            return int.TryParse(digits, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : 0;
        }

        private int ParseStockQty()
        {
            string digits = new string((_stockQtyField?.Value ?? string.Empty).Where(char.IsDigit).ToArray());
            return int.TryParse(digits, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) && v > 0 ? Math.Min(50, v) : 1;
        }

        private StockTickerDto GetCurrentStockTicker()
        {
            if (_stockDetail?.Ticker != null && _stockDetail.Ticker.SymbolKey == _selectedSymbolKey)
                return _stockDetail.Ticker;
            return _stockBoard.FirstOrDefault(s => s.SymbolKey == _selectedSymbolKey) ?? _stockBoard.FirstOrDefault();
        }

        private int GetSelectedStockBagCount()
        {
            var t = GetCurrentStockTicker();
            if (t == null) return 0;
            // Count live from local bag so it updates instantly after any trade
            int local = CountLocalBagCommodity(t.Group, t.Number, t.Level);
            return local > 0 ? local : t.BagCount;
        }

        private int CountLocalBagCommodity(byte group, short number, byte level)
        {
            if (group == 14 && number == 15 && level == 0)
            {
                uint zen = MuGame.Network?.GetCharacterState()?.InventoryZen ?? 0;
                return (int)Math.Min(int.MaxValue, zen / 10_000_000UL);
            }

            int count = 0;
            for (int i = 0; i < _bagEntries.Count; i++)
            {
                var e = _bagEntries[i];
                if (e.IsStockCommodity
                    && e.Item?.Definition != null
                    && e.Item.Definition.Group == group
                    && e.Item.Definition.Id == number
                    && e.Item.Level == level)
                {
                    count++;
                }
            }
            return count;
        }

        private void PromptPlaceStockOrder(bool marketOrder)
        {
            if (_stockBusy)
                return;

            var ticker = GetCurrentStockTicker();
            if (ticker == null)
            {
                SetStatus("请先在左侧选择一支交易标的。", isError: true);
                return;
            }

            if (!MarketClient.HasToken)
            {
                MarketClient.RequestAuthTokenFromServer(force: true);
                SetStatus("正在验证交易行会话，请稍后再试。", isError: true);
                return;
            }

            string dispName = MarketClient.ResolveStockDisplayName(ticker);
            int qty = ParseStockQty();
            int price = ParseStockPrice();

            if (!marketOrder && (price < 2 || price > 1_000_000))
            {
                RequestDialog.ShowInfo("请输入有效的单价（2 ~ 1,000,000 积分），或直接点击上方买卖五档价格自动填入。");
                return;
            }

            if (_stockSellMode)
            {
                int bagCnt = GetSelectedStockBagCount();
                if (bagCnt < qty)
                {
                    RequestDialog.ShowInfo($"背包中可卖的「{dispName}」数量不足（当前持有 {bagCnt} 件，需要 {qty} 件）。");
                    return;
                }

                if (marketOrder)
                {
                    if (ticker.BestBid <= 0)
                    {
                        RequestDialog.ShowInfo($"当前「{dispName}」盘口暂无求购单，无法市价秒卖。\n请先输入单价并点击「限价挂卖」。");
                        return;
                    }

                    RequestDialog.Show(
                        $"确认按盘口买单价格一键市价卖出？\n标的：【{dispName}】×{qty}\n当前买一价：{ticker.BestBid:N0} 积分\n（按买一往下自动撮合，每笔扣 5% 税，未成交部分自动退回背包）",
                        onAccept: () => _ = ExecuteStockOrderAsync(isSell: true, ticker, dispName, 0, qty, marketOrder: true),
                        acceptText: "确认秒卖",
                        rejectText: "取消");
                }
                else
                {
                    long gross = (long)price * qty;
                    int fee = gross <= int.MaxValue ? MarketClient.ComputeFee((int)gross) : (int)Math.Ceiling(gross * 0.05);
                    long net = Math.Max(0L, gross - fee);
                    RequestDialog.Show(
                        $"确认限价挂卖【{dispName}】×{qty}？\n委托单价：{price:N0} 积分（总价 {gross:N0}）\n预计成交实得：{net:N0} 积分（已扣 5% 税）\n（若盘口已有 >={price:N0} 的求购单将瞬间成交！）",
                        onAccept: () => _ = ExecuteStockOrderAsync(isSell: true, ticker, dispName, price, qty, marketOrder: false),
                        acceptText: "确认挂卖",
                        rejectText: "取消");
                }
            }
            else
            {
                if (marketOrder)
                {
                    if (ticker.BestAsk <= 0)
                    {
                        RequestDialog.ShowInfo($"当前「{dispName}」盘口暂无卖单，无法市价买入。\n您可以输入期望单价并点击「限价求购」，等其他玩家出货自动成交！");
                        return;
                    }

                    RequestDialog.Show(
                        $"确认按盘口最低卖价一键买入？\n标的：【{dispName}】×{qty}\n当前卖一价：{ticker.BestAsk:N0} 积分\n（按卖一往上自动扫货成交，买后直入背包/待领箱）",
                        onAccept: () => _ = ExecuteStockOrderAsync(isSell: false, ticker, dispName, 0, qty, marketOrder: true),
                        acceptText: "确认买入",
                        rejectText: "取消");
                }
                else
                {
                    long freeze = (long)price * qty;
                    int curPts = GetDisplayPoints();
                    if (curPts < freeze)
                    {
                        RequestDialog.ShowInfo($"积分不足！挂买 {qty} 件（单价 {price:N0}）需冻结 {freeze:N0} 积分，当前余额 {curPts:N0}。");
                        return;
                    }

                    RequestDialog.Show(
                        $"确认限价求购【{dispName}】×{qty}？\n求购单价：{price:N0} 积分\n需冻结积分：{freeze:N0} 积分\n（若盘口已有 <={price:N0} 的卖单将按更低卖价立刻成交并退还差价；随时撤单全额退积分！）",
                        onAccept: () => _ = ExecuteStockOrderAsync(isSell: false, ticker, dispName, price, qty, marketOrder: false),
                        acceptText: "确认求购",
                        rejectText: "取消");
                }
            }
        }

        private async Task ExecuteStockOrderAsync(bool isSell, StockTickerDto ticker, string dispName, int unitPrice, int qty, bool marketOrder)
        {
            if (_stockBusy)
                return;
            _stockBusy = true;
            SetStatus(isSell ? "正在撮合卖单..." : "正在撮合买单...", isError: false, seconds: 6);
            try
            {
                var resp = isSell
                    ? await MarketClient.PlaceStockSellAsync(ticker.Group, ticker.Number, ticker.Level, unitPrice, qty, marketOrder, dispName).ConfigureAwait(false)
                    : await MarketClient.PlaceStockBuyAsync(ticker.Group, ticker.Number, ticker.Level, unitPrice, qty, marketOrder, dispName).ConfigureAwait(false);

                MuGame.ScheduleOnMainThread(() =>
                {
                    SetStatus(resp.Message, isError: !resp.Ok, seconds: 6);
                    if (resp.Ok)
                    {
                        SoundController.Instance?.PlayBuffer("Sound/pGem.wav");
                        XShopWindow.RequestSyncFromServer();
                        RebuildBagEntries();
                    }
                    else
                    {
                        RequestDialog.ShowInfo(resp.Message);
                    }
                });

                _stockBusy = false;
                await FetchStockBoardAsync().ConfigureAwait(false);
                await FetchStockDetailAsync(ticker.SymbolKey).ConfigureAwait(false);
                await FetchMyStockOrdersAsync().ConfigureAwait(false);
            }
            finally
            {
                _stockBusy = false;
            }
        }

        private void PromptCancelStockOrder(StockOrderDto order)
        {
            if (order == null || _stockBusy)
                return;

            string sideText = order.Side == 0 ? "求购单" : "挂卖单";
            string refundNote = order.Side == 0
                ? $"撤销后冻结的 {order.EscrowPoints:N0} 积分将立即全额退还。"
                : $"撤销后剩余的 {order.RemainingQty} 件物品将直接退回背包（满包存待领箱）。";

            RequestDialog.Show(
                $"确认撤销{sideText}：【{order.ItemName}】？\n单价：{order.UnitPrice:N0} 积分 · 剩余：{order.RemainingQty}/{order.OriginalQty}\n{refundNote}",
                onAccept: () => _ = ExecuteCancelStockOrderAsync(order.Id),
                acceptText: "确认撤单",
                rejectText: "取消");
        }

        private async Task ExecuteCancelStockOrderAsync(long orderId)
        {
            if (_stockBusy)
                return;
            _stockBusy = true;
            SetStatus("正在撤单...", isError: false, seconds: 5);
            try
            {
                var resp = await MarketClient.CancelStockOrderAsync(orderId).ConfigureAwait(false);
                MuGame.ScheduleOnMainThread(() =>
                {
                    SetStatus(resp.Message, isError: !resp.Ok, seconds: 6);
                    if (resp.Ok)
                    {
                        SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                        XShopWindow.RequestSyncFromServer();
                        RebuildBagEntries();
                    }
                    else
                    {
                        RequestDialog.ShowInfo(resp.Message);
                    }
                });

                _stockBusy = false;
                await FetchMyStockOrdersAsync().ConfigureAwait(false);
                await FetchStockBoardAsync().ConfigureAwait(false);
                if (!string.IsNullOrEmpty(_selectedSymbolKey))
                    await FetchStockDetailAsync(_selectedSymbolKey).ConfigureAwait(false);
            }
            finally
            {
                _stockBusy = false;
            }
        }

        private async Task FetchStockBoardAsync()
        {
            string sort = s_stockSorts[Math.Clamp(_stockSortIdx, 0, s_stockSorts.Length - 1)].Key;
            var resp = await MarketClient.FetchStockBoardAsync(sort, string.Empty).ConfigureAwait(false);
            MuGame.ScheduleOnMainThread(() =>
            {
                if (!resp.Ok)
                {
                    if (_activeTab == MarketTab.Stock)
                        SetStatus(resp.Error ?? "加载大盘行情失败", isError: true);
                    return;
                }

                _stockBoard = resp.Symbols ?? new List<StockTickerDto>();
                int maxPg = Math.Max(1, (_stockBoard.Count + StockRowsPerPage - 1) / StockRowsPerPage);
                _stockPage = Math.Clamp(_stockPage, 1, maxPg);

                if (_stockBoard.Count > 0 && !_stockBoard.Any(s => s.SymbolKey == _selectedSymbolKey))
                    _selectedSymbolKey = _stockBoard[0].SymbolKey;

                SyncPointsToXShop(resp.Points);
            });

            if (!string.IsNullOrEmpty(_selectedSymbolKey))
                await FetchStockDetailAsync(_selectedSymbolKey).ConfigureAwait(false);
        }

        private async Task FetchStockDetailAsync(string symbolKey)
        {
            var resp = await MarketClient.FetchStockDetailAsync(symbolKey).ConfigureAwait(false);
            MuGame.ScheduleOnMainThread(() =>
            {
                if (!resp.Ok)
                    return;

                _stockDetail = resp;
                SyncPointsToXShop(resp.Points);

                // Auto-populate suggested price if input is currently empty
                if (_stockPriceField != null && string.IsNullOrEmpty(_stockPriceField.Value) && resp.Ticker != null)
                {
                    int suggested = _stockSellMode
                        ? (resp.Ticker.BestBid > 0 ? resp.Ticker.BestBid : resp.Ticker.LastPrice)
                        : (resp.Ticker.BestAsk > 0 ? resp.Ticker.BestAsk : resp.Ticker.LastPrice);
                    if (suggested >= 2)
                        _stockPriceField.Value = suggested.ToString(CultureInfo.InvariantCulture);
                }
            });
        }

        private async Task FetchMyStockOrdersAsync()
        {
            if (!MarketClient.HasToken)
                return;
            var resp = await MarketClient.FetchMyStockOrdersAsync().ConfigureAwait(false);
            MuGame.ScheduleOnMainThread(() =>
            {
                if (!resp.Ok)
                    return;
                _myStockOrders = resp.OpenOrders ?? new List<StockOrderDto>();
                int maxPg = Math.Max(1, (_myStockOrders.Count + MyStockOrdersPerPage - 1) / MyStockOrdersPerPage);
                _myStockOrderPage = Math.Clamp(_myStockOrderPage, 1, maxPg);
                SyncPointsToXShop(resp.Points);
            });
        }

        // --- Rendering ---

        private void DrawTickerBar(SpriteBatch sb, Texture2D pixel)
        {
            _tickerChipRects.Clear();
            OrnateDraw.Inset(sb, _tickerBarRect, Alpha, 0.58f);
            UiDrawHelper.DrawBorder(sb, _tickerBarRect, new Color(118, 94, 52) * (0.72f * Alpha), 1);

            Rectangle tagRect = new(_tickerBarRect.X + 3, _tickerBarRect.Y + 2, 70, _tickerBarRect.Height - 4);
            UiDrawHelper.DrawVerticalGradient(sb, tagRect, new Color(108, 78, 30) * Alpha, new Color(62, 44, 18) * Alpha, 6);
            UiDrawHelper.DrawBorder(sb, tagRect, new Color(214, 174, 92) * (0.85f * Alpha), 1);
            OrnateDraw.TextCentered(sb, "实时大盘", tagRect, 10.5f, new Color(255, 236, 164), Alpha, bold: true);

            if (_stockBoard.Count == 0)
            {
                OrnateDraw.TextLeft(sb, "正在同步全服大盘行情...", new Rectangle(tagRect.Right + 8, _tickerBarRect.Y, _tickerBarRect.Width - 84, _tickerBarRect.Height), 11f, new Color(148, 154, 168), Alpha);
                return;
            }

            Point mousePos = MuGame.Instance.UiMouseState.Position;
            int x = tagRect.Right + 8;
            int rightLimit = _tickerBarRect.Right - 6;
            for (int i = 0; i < _stockBoard.Count && x < rightLimit - 95; i++)
            {
                var s = _stockBoard[i];
                string nm = MarketClient.ResolveStockDisplayName(s);
                if (s.Group == 14 && s.Number == 15 && s.Level == 0) nm = "金币";
                else if (nm.Length > 4) nm = nm[..4];

                string priceStr = s.LastPrice > 0 ? $"{s.LastPrice}" : (s.BestAsk > 0 ? $"卖{s.BestAsk}" : "--");
                string pctStr = s.LastPrice > 0 && s.Open24hPrice > 0
                    ? (s.ChangePercent24h > 0 ? $"↑+{s.ChangePercent24h:0.#}%" : (s.ChangePercent24h < 0 ? $"↓{s.ChangePercent24h:0.#}%" : "0%"))
                    : string.Empty;

                Color col = s.ChangePercent24h > 0 ? StockUpColor : (s.ChangePercent24h < 0 ? StockDownColor : new Color(236, 214, 148));
                string chip = string.IsNullOrEmpty(pctStr) ? $"{nm} {priceStr}" : $"{nm} {priceStr} {pctStr}";
                int w = Math.Min(rightLimit - x, (int)Math.Ceiling(OrnateDraw.Measure(chip, 11f).X) + 12);
                if (w < 60) break;

                Rectangle chipRect = new(x, _tickerBarRect.Y + 2, w, _tickerBarRect.Height - 4);
                bool active = _activeTab == MarketTab.Stock && s.SymbolKey == _selectedSymbolKey;
                bool hov = chipRect.Contains(mousePos);
                if (active)
                {
                    sb.Draw(pixel, chipRect, new Color(74, 56, 24) * (0.92f * Alpha));
                    UiDrawHelper.DrawBorder(sb, chipRect, new Color(218, 178, 96) * (0.75f * Alpha), 1);
                }
                else if (hov)
                {
                    sb.Draw(pixel, chipRect, new Color(46, 42, 34) * (0.8f * Alpha));
                }

                OrnateDraw.TextCentered(sb, chip, chipRect, 11f, col, Alpha, bold: active);
                _tickerChipRects.Add((chipRect, s.SymbolKey));

                x += w + 4;
                if (x < rightLimit - 10)
                    sb.Draw(pixel, new Rectangle(x - 2, _tickerBarRect.Y + 5, 1, _tickerBarRect.Height - 10), new Color(86, 74, 52) * (0.7f * Alpha));
            }
        }

        private void DrawStockTab(SpriteBatch sb, Texture2D pixel)
        {
            // Left & right recessed obsidian wells with ornate bronze-gold borders
            OrnateDraw.Inset(sb, _stockLeftPaneRect, Alpha, 0.56f);
            UiDrawHelper.DrawBorder(sb, _stockLeftPaneRect, new Color(110, 88, 52) * (0.85f * Alpha), 1);

            OrnateDraw.Inset(sb, _stockRightPaneRect, Alpha, 0.52f);
            UiDrawHelper.DrawBorder(sb, _stockRightPaneRect, new Color(148, 118, 66) * (0.9f * Alpha), 1);

            // --- Left Pane: Sort Pills & Market Board ---
            for (int i = 0; i < s_stockSorts.Length; i++)
            {
                bool active = i == _stockSortIdx;
                bool hov = i == _hoverStockSort;
                if (active)
                    UiDrawHelper.DrawVerticalGradient(sb, _stockSortRects[i], new Color(102, 74, 28) * Alpha, new Color(62, 44, 18) * Alpha, 8);
                else
                    UiDrawHelper.DrawVerticalGradient(sb, _stockSortRects[i], (hov ? new Color(48, 46, 56) : new Color(30, 32, 42)) * Alpha, new Color(20, 22, 30) * Alpha, 8);
                Color bd = active ? new Color(238, 196, 104) : (hov ? new Color(132, 112, 76) : new Color(76, 72, 68));
                UiDrawHelper.DrawBorder(sb, _stockSortRects[i], bd * Alpha, 1);
                Color fg = active
                    ? new Color(255, 238, 174)
                    : (i == 1 ? StockUpColor : (i == 2 ? StockDownColor : new Color(206, 208, 218)));
                OrnateDraw.TextCentered(sb, s_stockSorts[i].Label, _stockSortRects[i], 11.5f, fg, Alpha, bold: active);
            }

            // Column headers
            int colY = _stockSortRects[0].Bottom + 3;
            int lx = _stockLeftPaneRect.X + 8;
            int lw = _stockLeftPaneRect.Width - 16;
            OrnateDraw.TextLeft(sb, "标的 / 持有", new Rectangle(lx, colY, lw / 2, 16), 10.5f, new Color(172, 158, 128), Alpha);
            OrnateDraw.TextRight(sb, "最新/卖一", new Rectangle(lx + lw - 134, colY, 64, 16), 10.5f, new Color(172, 158, 128), Alpha);
            OrnateDraw.TextRight(sb, "24H涨跌", new Rectangle(lx + lw - 66, colY, 66, 16), 10.5f, new Color(172, 158, 128), Alpha);

            int start = (_stockPage - 1) * StockRowsPerPage;
            int totalPages = Math.Max(1, (_stockBoard.Count + StockRowsPerPage - 1) / StockRowsPerPage);
            if (_stockBoard.Count == 0)
            {
                OrnateDraw.TextCentered(sb, _stockSortIdx == 4 ? "背包中暂无可上股市的标准道具" : "正在加载大盘数据...", _stockLeftPaneRect, 12.5f, new Color(156, 162, 176), Alpha);
            }
            else
            {
                for (int i = 0; i < StockRowsPerPage && start + i < _stockBoard.Count; i++)
                {
                    var s = _stockBoard[start + i];
                    var row = _stockRowRects[i];
                    bool sel = s.SymbolKey == _selectedSymbolKey;
                    bool hov = i == _hoverStockRow;

                    if (sel)
                        UiDrawHelper.DrawVerticalGradient(sb, row, new Color(70, 54, 26) * (0.96f * Alpha), new Color(40, 32, 18) * (0.96f * Alpha), 8);
                    else
                        UiDrawHelper.DrawVerticalGradient(sb, row, (hov ? new Color(36, 38, 48) : new Color(23, 25, 34)) * (0.94f * Alpha), new Color(16, 18, 26) * (0.94f * Alpha), 8);

                    Color bd = sel ? new Color(244, 202, 108) : (hov ? new Color(122, 104, 72) : new Color(56, 54, 62));
                    UiDrawHelper.DrawBorder(sb, row, bd * Alpha, sel ? 2 : 1);

                    // Left trend accent bar
                    Color accentBar = s.ChangePercent24h > 0 ? StockUpColor : (s.ChangePercent24h < 0 ? StockDownColor : new Color(142, 118, 72));
                    sb.Draw(pixel, new Rectangle(row.X + 1, row.Y + 3, 3, row.Height - 6), accentBar * (sel ? Alpha : 0.65f * Alpha));

                    // Small icon inside dark socket
                    int icoSz = Math.Min(row.Height - 6, 26);
                    Rectangle icoRect = new(row.X + 7, row.Y + (row.Height - icoSz) / 2, icoSz, icoSz);
                    sb.Draw(pixel, icoRect, new Color(9, 11, 16) * Alpha);
                    UiDrawHelper.DrawBorder(sb, icoRect, new Color(104, 86, 54) * (0.75f * Alpha), 1);
                    var preview = GetOrBuildPreview($"S:{s.SymbolKey}", string.Empty, s.Group, s.Number, 1, s.Level);
                    DrawItemPreview(sb, preview, new Rectangle(icoRect.X + 1, icoRect.Y + 1, icoRect.Width - 2, icoRect.Height - 2));

                    // Name + bag count badge
                    int localBag = CountLocalBagCommodity(s.Group, s.Number, s.Level);
                    int bagShown = localBag > 0 ? localBag : s.BagCount;
                    string dispName = MarketClient.ResolveStockDisplayName(s);
                    string nameLine = bagShown > 0 ? $"{dispName} [×{bagShown}]" : dispName;
                    int nameX = icoRect.Right + 6;
                    int nameW = Math.Max(60, row.Width - icoSz - 148);
                    OrnateDraw.TextLeft(sb, ClipText(nameLine, 12f, nameW), new Rectangle(nameX, row.Y, nameW, row.Height), 12f,
                        sel ? new Color(255, 240, 176) : (bagShown > 0 ? new Color(242, 232, 194) : new Color(226, 228, 236)), Alpha, bold: sel);

                    // Price column (latest trade or best ask)
                    string priceStr = s.LastPrice > 0 ? $"{s.LastPrice:N0}" : (s.BestAsk > 0 ? $"卖{s.BestAsk:N0}" : "--");
                    Color priceCol = s.LastPrice > 0
                        ? (s.ChangePercent24h > 0 ? StockUpColor : (s.ChangePercent24h < 0 ? StockDownColor : new Color(255, 222, 124)))
                        : new Color(172, 178, 192);
                    OrnateDraw.TextRight(sb, priceStr, new Rectangle(row.Right - 134, row.Y, 64, row.Height), 12f, priceCol, Alpha, bold: s.LastPrice > 0);

                    // 24H % change pill (Red up, Green down)
                    Rectangle badge = new(row.Right - 64, row.Y + 4, 58, row.Height - 8);
                    Color badgeBg, badgeFg, badgeBd;
                    string pctLabel;
                    if (s.LastPrice <= 0)
                    {
                        badgeBg = StockFlatBg;
                        badgeFg = StockFlatColor;
                        badgeBd = new Color(70, 74, 88);
                        pctLabel = s.BestBid > 0 ? $"买{s.BestBid}" : "待成交";
                    }
                    else if (s.ChangePercent24h > 0)
                    {
                        badgeBg = StockUpBg;
                        badgeFg = StockUpColor;
                        badgeBd = new Color(186, 66, 68);
                        pctLabel = $"+{s.ChangePercent24h:0.#}%";
                    }
                    else if (s.ChangePercent24h < 0)
                    {
                        badgeBg = StockDownBg;
                        badgeFg = StockDownColor;
                        badgeBd = new Color(46, 152, 92);
                        pctLabel = $"{s.ChangePercent24h:0.#}%";
                    }
                    else
                    {
                        badgeBg = StockFlatBg;
                        badgeFg = StockFlatColor;
                        badgeBd = new Color(70, 74, 88);
                        pctLabel = "0.0%";
                    }

                    sb.Draw(pixel, badge, badgeBg * Alpha);
                    UiDrawHelper.DrawBorder(sb, badge, badgeBd * (0.75f * Alpha), 1);
                    OrnateDraw.TextCentered(sb, pctLabel, badge, 10.5f, badgeFg, Alpha, bold: s.ChangePercent24h != 0);
                }
            }

            // Left pagination footer
            DrawButton(sb, pixel, _stockPrevRect, "< 上页", _hoverStockPrev && _stockPage > 1, disabled: _stockPage <= 1, fontSize: 11.5f);
            DrawButton(sb, pixel, _stockNextRect, "下页 >", _hoverStockNext && _stockPage < totalPages, disabled: _stockPage >= totalPages, fontSize: 11.5f);
            Rectangle pgMid = new(_stockPrevRect.Right + 4, _stockPrevRect.Y, _stockNextRect.X - _stockPrevRect.Right - 8, _stockPrevRect.Height);
            OrnateDraw.TextCentered(sb, $"{_stockPage}/{totalPages} (共{_stockBoard.Count}支)", pgMid, 11f, new Color(204, 198, 184), Alpha);

            // --- Right Pane: Symbol Header, Order Book, Line Chart, Trade Tape, Trade Ticket ---
            var ticker = GetCurrentStockTicker();
            if (ticker == null)
            {
                OrnateDraw.TextCentered(sb, "轻点左侧标的查看买卖五档与价格走势", _stockRightPaneRect, 13f, new Color(150, 156, 168), Alpha);
                return;
            }

            DrawStockHeader(sb, pixel, ticker);
            DrawStockOrderBook(sb, pixel, ticker);
            DrawStockLineChart(sb, pixel, ticker);
            DrawStockTradeTape(sb, pixel);
            DrawStockTradeTicket(sb, pixel, ticker);
        }

        private void DrawStockHeader(SpriteBatch sb, Texture2D pixel, StockTickerDto ticker)
        {
            UiDrawHelper.DrawVerticalGradient(sb, _stockHeaderRect, new Color(36, 30, 22) * (0.96f * Alpha), new Color(18, 20, 28) * (0.96f * Alpha), 10);
            UiDrawHelper.DrawBorder(sb, _stockHeaderRect, new Color(142, 114, 66) * (0.88f * Alpha), 1);

            Rectangle icoBox = new(_stockHeaderRect.X + 4, _stockHeaderRect.Y + 4, 36, 36);
            sb.Draw(pixel, icoBox, new Color(8, 10, 14) * Alpha);
            UiDrawHelper.DrawBorder(sb, icoBox, new Color(188, 150, 82) * Alpha, 1);
            var preview = GetOrBuildPreview($"S:{ticker.SymbolKey}", string.Empty, ticker.Group, ticker.Number, 1, ticker.Level);
            DrawItemPreview(sb, preview, new Rectangle(icoBox.X + 2, icoBox.Y + 2, icoBox.Width - 4, icoBox.Height - 4));

            string dispName = MarketClient.ResolveStockDisplayName(ticker);
            int bagCnt = GetSelectedStockBagCount();
            bool isZenTicker = ticker.Group == 14 && ticker.Number == 15 && ticker.Level == 0;
            int tx = icoBox.Right + 8;
            OrnateDraw.TextLeft(sb, dispName, new Rectangle(tx, _stockHeaderRect.Y + 2, 160, 22), 14f, new Color(255, 236, 162), Alpha, bold: true);
            string subInfo = isZenTicker
                ? $"可卖：{bagCnt} 份（{(MuGame.Network?.GetCharacterState()?.InventoryZen ?? 0):N0} 金）· 24H量：{ticker.Volume24h:N0}"
                : $"背包可卖：{bagCnt} 件 · 24H量：{ticker.Volume24h:N0}";
            OrnateDraw.TextLeft(sb, subInfo, new Rectangle(tx, _stockHeaderRect.Y + 23, 255, 18), 11f, new Color(178, 176, 168), Alpha);

            // Big live price + 24H pct on the right
            Color pCol = ticker.ChangePercent24h > 0 ? StockUpColor : (ticker.ChangePercent24h < 0 ? StockDownColor : new Color(255, 224, 122));
            string bigPrice = ticker.LastPrice > 0 ? $"{ticker.LastPrice:N0} 积分" : "暂无成交";
            string pctText = ticker.LastPrice > 0
                ? (ticker.ChangePercent24h > 0 ? $"↑ +{ticker.ChangePercent24h:0.##}%" : (ticker.ChangePercent24h < 0 ? $"↓ {ticker.ChangePercent24h:0.##}%" : "— 0.0%"))
                : (ticker.BestAsk > 0 ? $"卖一 {ticker.BestAsk:N0}" : "欢迎挂单开盘");
            OrnateDraw.TextRight(sb, bigPrice, new Rectangle(_stockHeaderRect.Right - 150, _stockHeaderRect.Y + 2, 142, 22), 14.5f, pCol, Alpha, bold: true);
            OrnateDraw.TextRight(sb, pctText, new Rectangle(_stockHeaderRect.Right - 150, _stockHeaderRect.Y + 23, 142, 18), 11f, pCol, Alpha, bold: ticker.ChangePercent24h != 0);
        }

        private void DrawStockOrderBook(SpriteBatch sb, Texture2D pixel, StockTickerDto ticker)
        {
            OrnateDraw.Inset(sb, _stockBookRect, Alpha, 0.62f);
            UiDrawHelper.DrawBorder(sb, _stockBookRect, new Color(92, 78, 56) * (0.85f * Alpha), 1);

            string depthCaption = _visibleBookLevels == 5 ? "买卖五档 (点击填价)" : "买卖三档 (点击填价)";
            OrnateDraw.TextLeft(sb, depthCaption, new Rectangle(_stockBookRect.X + 6, _stockBookRect.Y + 2, _stockBookRect.Width - 12, 16), 10.5f, new Color(224, 196, 130), Alpha, bold: true);

            var asks = _stockDetail?.Asks ?? new List<StockBookLevelDto>();
            var bids = _stockDetail?.Bids ?? new List<StockBookLevelDto>();
            int maxQty = 1;
            for (int i = 0; i < asks.Count; i++) maxQty = Math.Max(maxQty, asks[i].TotalQty);
            for (int i = 0; i < bids.Count; i++) maxQty = Math.Max(maxQty, bids[i].TotalQty);

            // Asks: AskN (top, i=0) down to Ask1 (i=_visibleBookLevels-1)
            for (int i = 0; i < _visibleBookLevels; i++)
            {
                var rr = _askLevelRects[i];
                int askIdx = (_visibleBookLevels - 1) - i;
                bool has = askIdx < asks.Count;
                bool hov = i == _hoverAskIdx && has;
                if (hov)
                    sb.Draw(pixel, rr, new Color(40, 62, 52) * (0.85f * Alpha));

                if (has)
                {
                    var lvl = asks[askIdx];
                    int barW = Math.Max(4, (int)(rr.Width * Math.Min(1f, lvl.TotalQty / (float)maxQty)));
                    sb.Draw(pixel, new Rectangle(rr.Right - barW, rr.Y, barW, rr.Height), StockDownBg * (0.68f * Alpha));
                    OrnateDraw.TextLeft(sb, $"卖{askIdx + 1}", new Rectangle(rr.X + 3, rr.Y, 32, rr.Height), 10.5f, new Color(148, 218, 174), Alpha);
                    OrnateDraw.TextCentered(sb, $"{lvl.UnitPrice:N0}", new Rectangle(rr.X + 32, rr.Y, rr.Width - 72, rr.Height), 11.5f, StockDownColor, Alpha, bold: askIdx == 0);
                    OrnateDraw.TextRight(sb, $"×{lvl.TotalQty}", new Rectangle(rr.Right - 44, rr.Y, 40, rr.Height), 10.5f, new Color(220, 228, 224), Alpha);
                }
                else
                {
                    OrnateDraw.TextLeft(sb, $"卖{askIdx + 1}", new Rectangle(rr.X + 3, rr.Y, 32, rr.Height), 10.5f, new Color(84, 92, 98), Alpha);
                    OrnateDraw.TextCentered(sb, "--", rr, 10.5f, new Color(76, 80, 92), Alpha);
                }
            }

            // Middle divider (latest price / spread)
            Rectangle midBar = new(_stockBookRect.X + 3, _askLevelRects[_visibleBookLevels - 1].Bottom + 2, _stockBookRect.Width - 6, 18);
            UiDrawHelper.DrawVerticalGradient(sb, midBar, new Color(42, 36, 26) * Alpha, new Color(24, 24, 34) * Alpha, 6);
            UiDrawHelper.DrawBorder(sb, midBar, new Color(116, 94, 56) * (0.65f * Alpha), 1);
            string midLabel = ticker.LastPrice > 0
                ? $"最新 {ticker.LastPrice:N0} 积分"
                : (ticker.BestAsk > 0 ? $"卖一 {ticker.BestAsk:N0} 积分" : "— 盘口待开盘 —");
            Color midCol = ticker.ChangePercent24h > 0 ? StockUpColor : (ticker.ChangePercent24h < 0 ? StockDownColor : new Color(255, 226, 138));
            OrnateDraw.TextCentered(sb, midLabel, midBar, 11f, midCol, Alpha, bold: true);

            // Bids: Bid1 (top, i=0) down to BidN (i=_visibleBookLevels-1)
            for (int i = 0; i < _visibleBookLevels; i++)
            {
                var rr = _bidLevelRects[i];
                bool has = i < bids.Count;
                bool hov = i == _hoverBidIdx && has;
                if (hov)
                    sb.Draw(pixel, rr, new Color(70, 34, 38) * (0.85f * Alpha));

                if (has)
                {
                    var lvl = bids[i];
                    int barW = Math.Max(4, (int)(rr.Width * Math.Min(1f, lvl.TotalQty / (float)maxQty)));
                    sb.Draw(pixel, new Rectangle(rr.Right - barW, rr.Y, barW, rr.Height), StockUpBg * (0.68f * Alpha));
                    OrnateDraw.TextLeft(sb, $"买{i + 1}", new Rectangle(rr.X + 3, rr.Y, 32, rr.Height), 10.5f, new Color(242, 156, 156), Alpha);
                    OrnateDraw.TextCentered(sb, $"{lvl.UnitPrice:N0}", new Rectangle(rr.X + 32, rr.Y, rr.Width - 72, rr.Height), 11.5f, StockUpColor, Alpha, bold: i == 0);
                    OrnateDraw.TextRight(sb, $"×{lvl.TotalQty}", new Rectangle(rr.Right - 44, rr.Y, 40, rr.Height), 10.5f, new Color(232, 220, 220), Alpha);
                }
                else
                {
                    OrnateDraw.TextLeft(sb, $"买{i + 1}", new Rectangle(rr.X + 3, rr.Y, 32, rr.Height), 10.5f, new Color(84, 92, 98), Alpha);
                    OrnateDraw.TextCentered(sb, "--", rr, 10.5f, new Color(76, 80, 92), Alpha);
                }
            }
        }

        private void DrawStockLineChart(SpriteBatch sb, Texture2D pixel, StockTickerDto ticker)
        {
            sb.Draw(pixel, _stockChartRect, new Color(9, 11, 17) * (0.96f * Alpha));
            UiDrawHelper.DrawBorder(sb, _stockChartRect, new Color(62, 62, 74) * Alpha, 1);

            OrnateDraw.TextLeft(sb, "价格走势", new Rectangle(_stockChartRect.X + 6, _stockChartRect.Y + 2, 74, 16), 10.5f, new Color(204, 188, 138), Alpha, bold: true);

            var pts = _stockDetail?.PriceHistory;
            if (pts == null || pts.Count == 0)
            {
                OrnateDraw.TextCentered(sb, "暂无成交走势\n成交后自动绘线", _stockChartRect, 11f, new Color(122, 128, 144), Alpha);
                return;
            }

            int minP = int.MaxValue, maxP = int.MinValue;
            for (int i = 0; i < pts.Count; i++)
            {
                if (pts[i].UnitPrice < minP) minP = pts[i].UnitPrice;
                if (pts[i].UnitPrice > maxP) maxP = pts[i].UnitPrice;
            }

            OrnateDraw.TextRight(sb, $"高:{maxP} 低:{minP}", new Rectangle(_stockChartRect.X + 76, _stockChartRect.Y + 2, _stockChartRect.Width - 82, 16), 10f, new Color(156, 162, 176), Alpha);

            Rectangle plot = new(_stockChartRect.X + 8, _stockChartRect.Y + 22, _stockChartRect.Width - 16, Math.Max(24, _stockChartRect.Height - 28));

            // Horizontal reference gridlines
            for (int g = 0; g < 3; g++)
            {
                int gy = plot.Y + (plot.Height * g) / 2;
                sb.Draw(pixel, new Rectangle(plot.X, gy, plot.Width, 1), new Color(36, 40, 52) * (0.7f * Alpha));
            }

            Color lineCol = ticker.ChangePercent24h < 0 ? StockDownColor : (ticker.ChangePercent24h > 0 ? StockUpColor : new Color(242, 202, 102));
            int span = Math.Max(1, maxP - minP);

            if (pts.Count == 1)
            {
                int cx = plot.Center.X;
                int cy = plot.Center.Y;
                sb.Draw(pixel, new Rectangle(plot.X, cy, plot.Width, 1), lineCol * (0.4f * Alpha));
                sb.Draw(pixel, new Rectangle(cx - 3, cy - 3, 6, 6), lineCol * Alpha);
                return;
            }

            Vector2 prev = Vector2.Zero;
            for (int i = 0; i < pts.Count; i++)
            {
                float nx = i / (float)(pts.Count - 1);
                float ny = maxP == minP ? 0.5f : (pts[i].UnitPrice - minP) / (float)span;
                Vector2 cur = new(plot.X + nx * plot.Width, plot.Bottom - ny * plot.Height);

                // Subtle area column under point
                int colH = Math.Max(1, (int)(plot.Bottom - cur.Y));
                sb.Draw(pixel, new Rectangle((int)cur.X, (int)cur.Y, 2, colH), lineCol * (0.12f * Alpha));

                if (i > 0)
                {
                    DrawLineSegment(sb, pixel, prev, cur, lineCol * Alpha, 2f);
                }

                if (i == pts.Count - 1 || pts.Count <= 12)
                {
                    sb.Draw(pixel, new Rectangle((int)cur.X - 2, (int)cur.Y - 2, 5, 5), lineCol * Alpha);
                }

                prev = cur;
            }
        }

        private static void DrawLineSegment(SpriteBatch sb, Texture2D pixel, Vector2 a, Vector2 b, Color color, float thickness)
        {
            Vector2 delta = b - a;
            float len = delta.Length();
            if (len < 0.5f) return;
            float angle = MathF.Atan2(delta.Y, delta.X);
            sb.Draw(pixel, a, null, color, angle, new Vector2(0f, 0.5f), new Vector2(len, thickness), SpriteEffects.None, 0f);
        }

        private void DrawStockTradeTape(SpriteBatch sb, Texture2D pixel)
        {
            sb.Draw(pixel, _stockTapeRect, new Color(9, 11, 17) * (0.95f * Alpha));
            UiDrawHelper.DrawBorder(sb, _stockTapeRect, new Color(62, 62, 74) * Alpha, 1);

            OrnateDraw.TextLeft(sb, "最新逐笔成交", new Rectangle(_stockTapeRect.X + 6, _stockTapeRect.Y + 2, _stockTapeRect.Width - 12, 16), 10.5f, new Color(204, 188, 138), Alpha, bold: true);

            var trades = _stockDetail?.RecentTrades;
            if (trades == null || trades.Count == 0)
            {
                OrnateDraw.TextCentered(sb, "暂无成交记录", new Rectangle(_stockTapeRect.X, _stockTapeRect.Y + 18, _stockTapeRect.Width, _stockTapeRect.Height - 18), 10.5f, new Color(118, 124, 140), Alpha);
                return;
            }

            int rowH = 15;
            int maxRows = Math.Max(1, (_stockTapeRect.Height - 20) / rowH);
            int y = _stockTapeRect.Y + 18;
            for (int i = 0; i < trades.Count && i < maxRows; i++)
            {
                var tr = trades[i];
                string tStr = MarketClient.FormatTradeTime(tr.ExecutedAtUnix);
                OrnateDraw.TextLeft(sb, tStr, new Rectangle(_stockTapeRect.X + 6, y, 42, rowH), 10f, new Color(142, 148, 164), Alpha);
                OrnateDraw.TextCentered(sb, $"{tr.UnitPrice:N0} 积分", new Rectangle(_stockTapeRect.X + 44, y, _stockTapeRect.Width - 88, rowH), 10.5f, new Color(255, 224, 136), Alpha);
                OrnateDraw.TextRight(sb, $"×{tr.Quantity}", new Rectangle(_stockTapeRect.Right - 46, y, 40, rowH), 10f, new Color(188, 222, 204), Alpha);
                y += rowH;
            }
        }

        private void DrawStockTradeTicket(SpriteBatch sb, Texture2D pixel, StockTickerDto ticker)
        {
            // Buy / Sell mode switcher with metallic gradient
            bool buyActive = !_stockSellMode;
            if (buyActive)
                UiDrawHelper.DrawVerticalGradient(sb, _stockBuyTabRect, new Color(152, 44, 48) * Alpha, new Color(96, 26, 30) * Alpha, 8);
            else
                UiDrawHelper.DrawVerticalGradient(sb, _stockBuyTabRect, (_hoverStockBuyTab ? new Color(56, 38, 42) : new Color(28, 30, 38)) * Alpha, new Color(18, 20, 26) * Alpha, 8);
            UiDrawHelper.DrawBorder(sb, _stockBuyTabRect, (buyActive ? StockUpColor : new Color(82, 76, 82)) * Alpha, buyActive ? 2 : 1);
            OrnateDraw.TextCentered(sb, "买入 / 求购", _stockBuyTabRect, 12f, buyActive ? Color.White : new Color(196, 170, 174), Alpha, bold: buyActive);

            bool sellActive = _stockSellMode;
            if (sellActive)
                UiDrawHelper.DrawVerticalGradient(sb, _stockSellTabRect, new Color(34, 124, 74) * Alpha, new Color(20, 78, 46) * Alpha, 8);
            else
                UiDrawHelper.DrawVerticalGradient(sb, _stockSellTabRect, (_hoverStockSellTab ? new Color(34, 56, 46) : new Color(28, 30, 38)) * Alpha, new Color(18, 20, 26) * Alpha, 8);
            UiDrawHelper.DrawBorder(sb, _stockSellTabRect, (sellActive ? StockDownColor : new Color(82, 76, 82)) * Alpha, sellActive ? 2 : 1);
            OrnateDraw.TextCentered(sb, $"卖出 / 挂卖 (持有{GetSelectedStockBagCount()})", _stockSellTabRect, 12f, sellActive ? Color.White : new Color(172, 206, 186), Alpha, bold: sellActive);

            // Price input frame
            int price = ParseStockPrice();
            int qty = ParseStockQty();
            bool badPrice = !string.IsNullOrEmpty(_stockPriceField?.Value) && (price < 2 || price > 1_000_000);
            OrnateDraw.TextLeft(sb, "单价", new Rectangle(_stockBuyTabRect.X, _stockPriceBoxRect.Y, 34, _stockPriceBoxRect.Height), 11.5f, new Color(224, 212, 184), Alpha);
            OrnateWidgets.InputFrame(sb, _stockPriceBoxRect, _stockPriceField?.IsFocused == true, badPrice, Alpha);
            if (string.IsNullOrEmpty(_stockPriceField?.Value))
            {
                OrnateDraw.TextLeft(sb, "输入单价", new Rectangle(_stockPriceBoxRect.X + 6, _stockPriceBoxRect.Y, _stockPriceBoxRect.Width - 36, _stockPriceBoxRect.Height), 11f, new Color(136, 142, 158), Alpha);
            }
            OrnateDraw.TextRight(sb, "分", new Rectangle(_stockPriceBoxRect.Right - 28, _stockPriceBoxRect.Y, 22, _stockPriceBoxRect.Height), 11f, new Color(224, 194, 118), Alpha);

            // Qty input frame + [-][+][MAX]
            OrnateDraw.TextLeft(sb, "数量", new Rectangle(_stockSellTabRect.X, _stockQtyBoxRect.Y, 34, _stockQtyBoxRect.Height), 11.5f, new Color(224, 212, 184), Alpha);
            DrawButton(sb, pixel, _stockQtyMinusRect, "-", _hoverQtyMinus, fontSize: 13f);
            OrnateWidgets.InputFrame(sb, _stockQtyBoxRect, _stockQtyField?.IsFocused == true, false, Alpha);
            DrawButton(sb, pixel, _stockQtyPlusRect, "+", _hoverQtyPlus, fontSize: 13f);
            DrawButton(sb, pixel, _stockQtyMaxRect, "最大", _hoverQtyMax, fontSize: 10.5f);

            // Summary line between inputs and action buttons (use long to avoid int overflow!)
            int sumY = _stockPriceBoxRect.Bottom + 4;
            Rectangle sumRect = new(_stockBuyTabRect.X, sumY, _stockRightPaneRect.Width - 16, 20);
            if (_stockSellMode)
            {
                if (price >= 2 && price <= 1_000_000)
                {
                    long gross = (long)price * qty;
                    int fee = gross <= int.MaxValue ? MarketClient.ComputeFee((int)gross) : (int)Math.Ceiling(gross * 0.05);
                    OrnateDraw.TextLeft(sb, $"挂卖总价：{gross:N0} 积分", sumRect, 11f, new Color(196, 200, 212), Alpha);
                    OrnateDraw.TextRight(sb, $"预计实得：{gross - fee:N0} 积分 (扣5%税)", sumRect, 11.5f, StockDownColor, Alpha, bold: true);
                }
                else
                {
                    string hint = ticker.BestBid > 0 ? $"当前买一价：{ticker.BestBid:N0} 积分（可直接市价秒卖）" : "输入期望单价挂卖，成交自动扣5%税入账";
                    OrnateDraw.TextCentered(sb, hint, sumRect, 11f, new Color(164, 170, 184), Alpha);
                }
            }
            else
            {
                if (price >= 2 && price <= 1_000_000)
                {
                    long freeze = (long)price * qty;
                    bool ok = GetDisplayPoints() >= freeze;
                    OrnateDraw.TextLeft(sb, $"委托 {qty} 件 × {price:N0} 积分", sumRect, 11f, new Color(196, 200, 212), Alpha);
                    OrnateDraw.TextRight(sb, $"需冻结：{freeze:N0} 积分", sumRect, 11.5f, ok ? new Color(255, 222, 118) : StockUpColor, Alpha, bold: true);
                }
                else
                {
                    string hint = ticker.BestAsk > 0 ? $"当前卖一价：{ticker.BestAsk:N0} 积分（可直接一键买入）" : "输入心理价位挂求购单，撤单全额退积分";
                    OrnateDraw.TextCentered(sb, hint, sumRect, 11f, new Color(164, 170, 184), Alpha);
                }
            }

            // Action buttons
            if (_stockSellMode)
            {
                DrawButton(sb, pixel, _stockLimitBtnRect, "限价挂卖", _hoverStockLimitBtn, emerald: true, fontSize: 13.5f);
                string mktLabel = ticker.BestBid > 0 ? $"市价秒卖 ({ticker.BestBid})" : "市价秒卖 (无买单)";
                DrawButton(sb, pixel, _stockMarketBtnRect, mktLabel, _hoverStockMarketBtn && ticker.BestBid > 0, accent: ticker.BestBid > 0, disabled: ticker.BestBid <= 0, fontSize: 12.5f);
            }
            else
            {
                DrawButton(sb, pixel, _stockLimitBtnRect, "限价求购 / 挂买", _hoverStockLimitBtn, danger: true, fontSize: 13.5f);
                string mktLabel = ticker.BestAsk > 0 ? $"市价一键买 ({ticker.BestAsk})" : "市价买 (无卖单)";
                DrawButton(sb, pixel, _stockMarketBtnRect, mktLabel, _hoverStockMarketBtn && ticker.BestAsk > 0, accent: ticker.BestAsk > 0, disabled: ticker.BestAsk <= 0, fontSize: 12.5f);
            }
        }

        private void DrawMyStockOrdersSubTab(SpriteBatch sb, Texture2D pixel)
        {
            _myStockCancelRects.Clear();
            int totalPages = Math.Max(1, (_myStockOrders.Count + MyStockOrdersPerPage - 1) / MyStockOrdersPerPage);
            int start = (_myStockOrderPage - 1) * MyStockOrdersPerPage;
            int rowTop = _subActiveRect.Bottom + 10;
            int rowH = Math.Max(38, (_leftPaneRect.Bottom - 40 - rowTop) / MyStockOrdersPerPage);

            if (_myStockOrders.Count == 0)
            {
                OrnateDraw.TextCentered(sb, "当前没有进行中的股市挂单\n前往「大盘股市」即可挂买求购或挂卖！", _leftPaneRect, 13f, new Color(158, 164, 178), Alpha);
            }
            else
            {
                Point mousePos = MuGame.Instance.UiMouseState.Position;
                for (int i = 0; i < MyStockOrdersPerPage && start + i < _myStockOrders.Count; i++)
                {
                    var ord = _myStockOrders[start + i];
                    Rectangle row = new(_leftPaneRect.X + 8, rowTop + i * rowH, _leftPaneRect.Width - 16, rowH - 5);
                    sb.Draw(pixel, row, new Color(21, 24, 33) * (0.94f * Alpha));
                    UiDrawHelper.DrawBorder(sb, row, (ord.Side == 0 ? new Color(148, 66, 70) : new Color(56, 132, 88)) * (0.85f * Alpha), 1);

                    bool isBuy = ord.Side == 0;
                    Rectangle tag = new(row.X + 6, row.Y + (row.Height - 20) / 2, 44, 20);
                    sb.Draw(pixel, tag, (isBuy ? StockUpBg : StockDownBg) * Alpha);
                    OrnateDraw.TextCentered(sb, isBuy ? "求购" : "挂卖", tag, 11f, isBuy ? StockUpColor : StockDownColor, Alpha, bold: true);

                    string title = ClipText(ord.ItemName, 12.5f, row.Width - 260);
                    OrnateDraw.TextLeft(sb, title, new Rectangle(tag.Right + 8, row.Y + 3, row.Width - 250, 18), 12.5f, new Color(246, 232, 180), Alpha, bold: true);

                    string sub = isBuy
                        ? $"单价 {ord.UnitPrice:N0} · 剩余 {ord.RemainingQty}/{ord.OriginalQty} · 冻结 {ord.EscrowPoints:N0} 积分"
                        : $"单价 {ord.UnitPrice:N0} · 剩余 {ord.RemainingQty}/{ord.OriginalQty} · {MarketClient.FormatTimestamp(ord.CreatedAtUnix)}";
                    OrnateDraw.TextLeft(sb, sub, new Rectangle(tag.Right + 8, row.Y + 20, row.Width - 140, 16), 10.5f, new Color(168, 174, 188), Alpha);

                    Rectangle cancelBtn = new(row.Right - 66, row.Y + (row.Height - 26) / 2, 58, 26);
                    DrawButton(sb, pixel, cancelBtn, "撤单", cancelBtn.Contains(mousePos), danger: true, fontSize: 11.5f);
                    _myStockCancelRects.Add((cancelBtn, ord));
                }
            }

            DrawPaginationFooter(sb, pixel, _myStockOrderPage, totalPages, $"挂单 {_myStockOrders.Count} 笔");

            OrnateDraw.TextCentered(
                sb,
                "股市挂单规则说明\n\n· 求购单撤单：剩余冻结积分全额秒退\n· 挂卖单撤单：剩余物品直接退回背包\n· 成交扣 5% 税，离线成交积分自动入账",
                _rightPaneRect,
                12f,
                new Color(192, 198, 212),
                Alpha);
        }
    }
}
