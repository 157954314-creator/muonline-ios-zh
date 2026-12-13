using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Client.Main.Content;
using Client.Main.Controllers;
using Client.Main.Controls.UI.Common;
using Client.Main.Controls.UI.Game.Common;
using Client.Main.Controls.UI.Game.Inventory;
using Client.Main.Controls.UI.Game.MuHelper;
using Client.Main.Controls.UI.Ornate;
using Client.Main.Core.Utilities;
using Client.Main.Helpers;
using Client.Main.Models;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace Client.Main.Controls.UI.Game.XShop
{
    /// <summary>
    /// Authentic MU Season 6 In-Game X-Shop ("道具商城") using original <c>Interface/InGameShop/*</c>
    /// 640x429 stone-frame assets, 3x3 card grid with 3D BMD item previews, grouped multi-duration
    /// package selection dialog, and mobile-adapted responsive scaling, crisp <see cref="OrnateDraw"/>
    /// typography, and expanded touch hit targets.
    /// </summary>
    public sealed class XShopWindow : UIControl
    {
        private enum ShopCategory
        {
            Growth = 0,
            Utility = 1,
            OffLevel = 2,
        }

        private sealed record ShopOption(
            int PackageId,
            string DurationLabel,
            int Price,
            bool IsOffLevelCard = false);

        private sealed record ShopCardEntry(
            ShopCategory Category,
            string Title,
            string Description,
            byte Group,
            short Number,
            byte Level,
            ShopOption[] Options)
        {
            public int MinPrice
            {
                get
                {
                    int min = int.MaxValue;
                    for (int i = 0; i < Options.Length; i++)
                    {
                        if (Options[i].Price < min)
                            min = Options[i].Price;
                    }
                    return min == int.MaxValue ? 0 : min;
                }
            }

            public bool HasMultipleOptions => Options.Length > 1;
        }

        private sealed record RecentPurchaseRecord(string ItemName, string TimeText);

        private static readonly (ShopCategory Cat, string Label)[] s_categories =
        {
            (ShopCategory.Growth, "成长相关"),
            (ShopCategory.Utility, "功能道具"),
            (ShopCategory.OffLevel, "离线挂机"),
        };

        // Grouped 3x3 card catalog matching S6 PC X-Shop layout while keeping 100% live server package ID parity.
        private static readonly ShopCardEntry[] s_catalog =
        {
            // === 成长相关 (6 cards, 1 page) ===
            new(ShopCategory.Growth, "恶魔", "攻击/魔法攻击 +40%，攻击速度 +10", 13, 64, 0,
                new[]
                {
                    new ShopOption(105, "1天", 10),
                    new ShopOption(106, "7天", 50),
                    new ShopOption(103, "30天", 210),
                }),
            new(ShopCategory.Growth, "守护之魂", "吸收伤害 +30%，最大生命 +50", 13, 65, 0,
                new[]
                {
                    new ShopOption(107, "1天", 10),
                    new ShopOption(108, "7天", 50),
                    new ShopOption(104, "30天", 210),
                }),
            new(ShopCategory.Growth, "熊猫", "经验获取 +50%，防御力 +50，自动拾取金币", 13, 80, 0,
                new[]
                {
                    new ShopOption(111, "1天", 15),
                    new ShopOption(112, "7天", 70),
                }),
            new(ShopCategory.Growth, "独角兽", "金币掉落 +50%，防御力 +50", 13, 106, 0,
                new[]
                {
                    new ShopOption(116, "1天", 15),
                    new ShopOption(115, "7天", 70),
                }),
            new(ShopCategory.Growth, "鲁道夫 (7天)", "自动拾取周边掉落金币", 13, 67, 0,
                new[]
                {
                    new ShopOption(119, "7天", 20),
                }),
            new(ShopCategory.Growth, "幼龙骨架", "经验 +30%，攻/魔 +20%，攻速 +10，自动拾取金币", 13, 123, 0,
                new[]
                {
                    new ShopOption(121, "1天", 15),
                    new ShopOption(122, "7天", 70),
                }),

            // === 功能道具 Page 1 (9 cards) ===
            new(ShopCategory.Utility, "战旗指环 (永久)", "永久穿戴，经验 +15%、攻/魔 +10%、攻速 +10，背后插战旗", 13, 20, 3,
                new[] { new ShopOption(174, "永久", 1200) }),
            new(ShopCategory.Utility, "无限箭筒", "弓箭手无限箭矢（+9箭矢外观）", 4, 15, 9,
                new[]
                {
                    new ShopOption(171, "1天", 8),
                    new ShopOption(172, "7天", 40),
                    new ShopOption(173, "30天", 100),
                }),
            new(ShopCategory.Utility, "无限弩箭筒", "弓箭手无限弩矢（+9弩矢外观）", 4, 7, 9,
                new[]
                {
                    new ShopOption(177, "1天", 8),
                    new ShopOption(178, "7天", 40),
                    new ShopOption(179, "30天", 100),
                }),
            new(ShopCategory.Utility, "洗点卷轴", "安全区内右键使用，重置已分配属性点", 14, 140, 0,
                new[] { new ShopOption(100, "永久", 90) }),
            new(ShopCategory.Utility, "魔法背包", "右键使用，永久开启 64 格扩展背包（与主包同大，最多 2 页）", 14, 162, 0,
                new[] { new ShopOption(101, "永久", 90) }),
            new(ShopCategory.Utility, "仓库扩展", "右键使用，永久开启额外个人仓库扩展页", 14, 163, 0,
                new[] { new ShopOption(102, "永久", 150) }),
            new(ShopCategory.Utility, "大瓶治疗药水 (255装)", "整组255瓶装生命药水，挂机续航必备", 14, 3, 0,
                new[] { new ShopOption(109, "×255", 2) }),
            new(ShopCategory.Utility, "大瓶魔力药水 (255装)", "整组255瓶装魔法药水，技能连发必备", 14, 6, 0,
                new[] { new ShopOption(110, "×255", 2) }),
            new(ShopCategory.Utility, "离线挂机卷", "背包右键使用：1小时/张（有挂机卡时不扣卷）", 14, 210, 0,
                new[] { new ShopOption(117, "1小时", 1) }),

            // === 功能道具 Page 2 (9 cards) ===
            new(ShopCategory.Utility, "蓝宝石戒指", "最大魔法 +50，魔法攻击力 +5%", 13, 109, 0,
                new[]
                {
                    new ShopOption(132, "1天", 8),
                    new ShopOption(133, "7天", 40),
                }),
            new(ShopCategory.Utility, "红宝石戒指", "最大生命 +50，攻击速度 +5", 13, 110, 0,
                new[]
                {
                    new ShopOption(130, "1天", 8),
                    new ShopOption(131, "7天", 40),
                }),
            new(ShopCategory.Utility, "黄玉戒指", "物理/魔法攻击力 +20，最大生命 +50", 13, 111, 0,
                new[]
                {
                    new ShopOption(134, "1天", 8),
                    new ShopOption(135, "7天", 40),
                }),
            new(ShopCategory.Utility, "紫水晶戒指", "魔法攻击力 +20，最大魔法 +50", 13, 112, 0,
                new[]
                {
                    new ShopOption(136, "1天", 8),
                    new ShopOption(137, "7天", 40),
                }),
            new(ShopCategory.Utility, "骷髅变身戒", "幽灵骷髅变身+魂火光环，攻/魔/诅咒 +40（配幼龙骨架经验 +30%）", 13, 122, 0,
                new[]
                {
                    new ShopOption(175, "1天", 10),
                    new ShopOption(176, "7天", 50),
                }),
            new(ShopCategory.Utility, "红宝石项链", "卓越一击几率 +10%，攻击速度 +5", 13, 113, 0,
                new[]
                {
                    new ShopOption(138, "1天", 15),
                    new ShopOption(139, "7天", 70),
                }),
            new(ShopCategory.Utility, "绿宝石项链", "防御成功率 +10%，防御力 +25", 13, 114, 0,
                new[]
                {
                    new ShopOption(140, "1天", 9),
                    new ShopOption(141, "7天", 45),
                }),
            new(ShopCategory.Utility, "蓝宝石项链", "最大魔法 +100，魔力自动回复 +5%", 13, 115, 0,
                new[]
                {
                    new ShopOption(142, "1天", 9),
                    new ShopOption(143, "7天", 45),
                }),
            new(ShopCategory.Utility, "AG光环", "背包内自动生效：最大 AG +100、AG 回复 +5%", 13, 104, 0,
                new[]
                {
                    new ShopOption(144, "1天", 12),
                    new ShopOption(145, "7天", 60),
                    new ShopOption(180, "30天", 180),
                }),

            // === 功能道具 Page 3 (9 cards) ===
            new(ShopCategory.Utility, "SD光环", "背包内自动生效：最大 SD +200、SD 回复 +5%", 13, 105, 0,
                new[]
                {
                    new ShopOption(146, "1天", 12),
                    new ShopOption(147, "7天", 60),
                    new ShopOption(181, "30天", 180),
                }),
            new(ShopCategory.Utility, "橡树护符", "背包内自动生效：防御力 +30", 13, 130, 0,
                new[]
                {
                    new ShopOption(148, "1天", 3),
                    new ShopOption(149, "7天", 15),
                    new ShopOption(182, "30天", 45),
                }),
            new(ShopCategory.Utility, "金橡树护符", "背包内自动生效：防御力 +80、减伤 +5%", 13, 132, 0,
                new[]
                {
                    new ShopOption(150, "1天", 12),
                    new ShopOption(151, "7天", 60),
                    new ShopOption(183, "30天", 180),
                }),
            new(ShopCategory.Utility, "神鹰雕像", "背包内自动生效：物理攻击力 +30", 13, 128, 0,
                new[]
                {
                    new ShopOption(152, "1天", 8),
                    new ShopOption(153, "7天", 40),
                    new ShopOption(184, "30天", 120),
                }),
            new(ShopCategory.Utility, "山羊雕像", "背包内自动生效：魔法攻击力 +30", 13, 129, 0,
                new[]
                {
                    new ShopOption(154, "1天", 8),
                    new ShopOption(155, "7天", 40),
                    new ShopOption(185, "30天", 120),
                }),
            new(ShopCategory.Utility, "加速卷轴 (1天)", "右键使用，攻击速度提升（持续1天）", 14, 72, 0,
                new[] { new ShopOption(156, "1天", 15) }),
            new(ShopCategory.Utility, "防御卷轴 (1天)", "右键使用，防御力提升（持续1天）", 14, 73, 0,
                new[] { new ShopOption(157, "1天", 10) }),
            new(ShopCategory.Utility, "愤怒卷轴 (1天)", "右键使用，物理攻击力提升（持续1天）", 14, 74, 0,
                new[] { new ShopOption(158, "1天", 15) }),
            new(ShopCategory.Utility, "魔力卷轴 (1天)", "右键使用，魔法攻击力提升（持续1天）", 14, 75, 0,
                new[] { new ShopOption(159, "1天", 15) }),

            // === 功能道具 Page 4 (9 cards) ===
            new(ShopCategory.Utility, "体力卷轴 (1天)", "右键使用，最大生命值上限提升（持续1天）", 14, 76, 0,
                new[] { new ShopOption(160, "1天", 10) }),
            new(ShopCategory.Utility, "魔法卷轴 (1天)", "右键使用，最大魔法值上限提升（持续1天）", 14, 77, 0,
                new[] { new ShopOption(161, "1天", 10) }),
            new(ShopCategory.Utility, "战斗卷轴 (1天)", "右键使用，致命一击几率 +20%（持续1天）", 14, 97, 0,
                new[] { new ShopOption(162, "1天", 15) }),
            new(ShopCategory.Utility, "强化卷轴 (1天)", "右键使用，卓越一击几率 +20%（持续1天）", 14, 98, 0,
                new[] { new ShopOption(163, "1天", 15) }),
            new(ShopCategory.Utility, "精英治疗药水×20", "高回复精英红药（20瓶装）", 14, 70, 0,
                new[] { new ShopOption(164, "×20", 2) }),
            new(ShopCategory.Utility, "精英魔力药水×20", "高回复精英蓝药（20瓶装）", 14, 71, 0,
                new[] { new ShopOption(165, "×20", 2) }),
            new(ShopCategory.Utility, "精英防护药水×10", "高回复防护盾 SD 药水（10瓶装）", 14, 133, 0,
                new[] { new ShopOption(166, "×10", 4) }),
            new(ShopCategory.Utility, "破旧马蹄铁", "背包内自动生效：攻速 +5、防御 +20、金币掉率 +20%", 13, 134, 0,
                new[]
                {
                    new ShopOption(167, "1天", 8),
                    new ShopOption(168, "7天", 40),
                    new ShopOption(169, "30天", 120),
                }),
            new(ShopCategory.Utility, "幸运宝石", "拖到装备上使用：为装备追加幸运属性（+4% 致命一击）", 14, 53, 0,
                new[] { new ShopOption(186, "1颗", 50) }),
            new(ShopCategory.Utility, "合成保护符咒", "放入哥布林强化槽：+10~+15 强化失败免碎装并归 +0（保留全部属性）", 14, 96, 0,
                new[] { new ShopOption(187, "1张", 30) }),

            // === 离线挂机 (mobile timed cards + ticket) ===
            new(ShopCategory.OffLevel, "离线挂机卡", "服务端离线内挂打怪拾取，可叠加续费", 0, 0, 0,
                new[]
                {
                    new ShopOption(1, "1天 (24小时)", 10, IsOffLevelCard: true),
                    new ShopOption(2, "7天 (168小时)", 50, IsOffLevelCard: true),
                    new ShopOption(3, "30天 (720小时)", 180, IsOffLevelCard: true),
                }),
            new(ShopCategory.OffLevel, "离线挂机卷", "背包右键使用：1小时/张（有挂机卡时不扣卷）", 14, 210, 0,
                new[] { new ShopOption(117, "1小时", 1) }),
        };

        private static bool IsMobile => OperatingSystem.IsAndroid() || OperatingSystem.IsIOS();

        // Native S6 InGameShop canvas (Ingame_Shopback.OZJ = 640x429), dynamically scaled to fill mobile/desktop viewports cleanly.
        private const float NativeW = 640f;
        private const float NativeH = 429f;
        private const int GridCols = 3;
        private const int GridRows = 3;
        private const int ItemsPerPage = GridCols * GridRows;
        private const int StorageItemsPerPage = 6;

        // Exact pixel coordinates measured from Interface/InGameShop/Ingame_Shopback.OZJ (640x429)
        private static readonly float[] s_cardColX = { 102f, 224f, 346f };
        private static readonly float[] s_cardRowY = { 35f, 156f, 277f };
        private const float CardW = 108f;
        private const float CardH = 87f;

        // Exact logical source rects of OZT textures (guards against OZTReader POT padding)
        private static readonly Rectangle SrcShopBack = new(0, 0, 640, 429);
        private static readonly Rectangle SrcItemBoxLogo = new(0, 0, 57, 57);
        private static readonly Rectangle SrcDecoCenter = new(0, 0, 6, 8);
        private static readonly Rectangle SrcTabStorage = new(0, 0, 49, 20);
        private static readonly Rectangle SrcStoragePage = new(0, 0, 80, 25);
        private static readonly Rectangle SrcPackBack = new(0, 0, 198, 291);

        private const int TabUpW = 76;
        private const int TabUpH = 23;       // 76x46 (2 frames)
        private const int LeftBtnW = 73;
        private const int LeftBtnH = 27;     // 73x81 (3 frames)
        private const int BuyBtnW = 52;
        private const int BuyBtnH = 26;      // 52x78 (3 frames)
        private const int PageArrowW = 20;
        private const int PageArrowH = 23;   // 20x69 (3 frames)
        private const int IconBtnSize = 25;  // 25x75 (3 frames)
        private const int StorageArrowW = 18;
        private const int StorageArrowH = 20; // 18x60 (3 frames)
        private const int CheckBoxSize = 15; // 15x45 (3 frames)

        // Shared S6 InGameShop texture cache
        private static Texture2D s_texBack;
        private static Texture2D s_texTabUp;
        private static Texture2D s_texLeftBtn;
        private static Texture2D s_texBuyBtn;
        private static Texture2D s_texPageL;
        private static Texture2D s_texPageR;
        private static Texture2D s_texIconGift;
        private static Texture2D s_texIconCash;
        private static Texture2D s_texIconReset;
        private static Texture2D s_texBoxLogo;
        private static Texture2D s_texDecoCenter;
        private static Texture2D s_texTabStorage;
        private static Texture2D s_texTabGift;
        private static Texture2D s_texStoragePage;
        private static Texture2D s_texStorageLeft;
        private static Texture2D s_texStorageRight;
        private static Texture2D s_texPackBack;
        private static Texture2D s_texPackCheck;
        private static Task s_texLoadTask;

        private readonly MuHelperController _muHelper;
        private readonly Dictionary<string, InventoryItem> _previewItems = new();
        private readonly List<ShopCardEntry> _filteredCards = new();
        private readonly List<RecentPurchaseRecord> _recentPurchases = new();

        private Point _lastResponsiveViewport;
        private int _lastSafeInset;
        private float _currentScale = 1.48f;

        private ShopCategory _activeCategory = ShopCategory.Growth;
        private int _pageIndex;
        private int _selectedCardIndex = -1;
        private int _rightTabIndex; // 0 = 仓库, 1 = 礼物盒/挂机
        private int _storagePageIndex;

        // Package selection / buy confirmation modal state
        private ShopCardEntry _modalCard;
        private int _modalOptionIndex;
        private Rectangle _modalRect;
        private Rectangle _modalConfirmRect;
        private Rectangle _modalCancelRect;
        private readonly List<Rectangle> _modalOptionRects = new();
        private bool _hoverModalConfirm;
        private bool _hoverModalCancel;
        private int _hoverModalOption = -1;
        private GameTime _currentGameTime;

        // Layout hit rectangles (virtual coordinates)
        private readonly Rectangle[] _leftCatRects = new Rectangle[s_categories.Length];
        private readonly Rectangle[] _cardRects = new Rectangle[ItemsPerPage];
        private readonly Rectangle[] _buyBtnRects = new Rectangle[ItemsPerPage];
        private Rectangle _prevPageRect;
        private Rectangle _nextPageRect;
        private Rectangle _iconGiftRect;
        private Rectangle _iconCashRect;
        private Rectangle _iconResetRect;
        private Rectangle _storageTabRect;
        private Rectangle _giftTabRect;
        private Rectangle _storagePrevRect;
        private Rectangle _storageNextRect;
        private Rectangle _closeBtnRect;
        private Rectangle _useBtnRect;

        // Hover states
        private int _hoverLeftCat = -1;
        private int _hoverCard = -1;
        private int _hoverBuy = -1;
        private bool _hoverPrevPage;
        private bool _hoverNextPage;
        private bool _hoverIconGift;
        private bool _hoverIconCash;
        private bool _hoverIconReset;
        private bool _hoverStorageTab;
        private bool _hoverGiftTab;
        private bool _hoverStoragePrev;
        private bool _hoverStorageNext;
        private bool _hoverClose;
        private bool _hoverUse;

        private bool _isDragging;
        private Point _dragOffset;
        private DateTime _lastClickTime = DateTime.MinValue;
        private DateTime _lastCardTapTime = DateTime.MinValue;
        private int _lastCardTapIdx = -1;
        private string _pendingBuyDisplayName;
        private int _pendingBuyNoticeSeq;
        private DateTime _pendingBuySentUtc = DateTime.MinValue;
        private bool _ignoreClickUntilRelease;
        private DateTime _lastSyncRequestUtc = DateTime.MinValue;

        public XShopWindow(MuHelperController muHelper)
        {
            _muHelper = muHelper;
            Visible = false;
            Interactive = true;
            AutoViewSize = false;
            BackgroundColor = Color.Transparent;
            BorderColor = Color.Transparent;
            BorderThickness = 0;

            UpdateResponsiveBounds(force: true);
            RebuildFilteredCards();
        }

        public override async Task Load()
        {
            await base.Load();
            await S6ClassicFrame.EnsureLoadedAsync();
            await EnsureShopTexturesLoadedAsync();
        }

        private static bool IsUsable(Texture2D t) => t != null && !t.IsDisposed;

        private static Task EnsureShopTexturesLoadedAsync()
        {
            if (IsUsable(s_texBack) && IsUsable(s_texLeftBtn) && IsUsable(s_texBuyBtn) && IsUsable(s_texPackBack))
                return Task.CompletedTask;

            if (s_texLoadTask != null && !s_texLoadTask.IsCompleted)
                return s_texLoadTask;

            return s_texLoadTask = LoadShopTexturesCoreAsync();
        }

        private static async Task LoadShopTexturesCoreAsync()
        {
            var tl = TextureLoader.Instance;
            if (tl == null)
                return;

            static async Task<Texture2D> SafeLoad(TextureLoader loader, string path)
            {
                try { return await loader.PrepareAndGetTexture(path); }
                catch { return null; }
            }

            s_texBack = await SafeLoad(tl, "Interface/InGameShop/Ingame_Shopback.jpg");
            s_texTabUp = await SafeLoad(tl, "Interface/InGameShop/ingame_Tab_Up.tga");
            s_texLeftBtn = await SafeLoad(tl, "Interface/InGameShop/ingame_Bt01.tga");
            s_texBuyBtn = await SafeLoad(tl, "Interface/InGameShop/ingame_Bt03.tga");
            s_texPageL = await SafeLoad(tl, "Interface/InGameShop/ingame_Bt_page_L.tga");
            s_texPageR = await SafeLoad(tl, "Interface/InGameShop/ingame_Bt_page_R.tga");
            s_texIconGift = await SafeLoad(tl, "Interface/InGameShop/ingame_Bt_Gift.tga");
            s_texIconCash = await SafeLoad(tl, "Interface/InGameShop/ingame_Bt_Cash.tga");
            s_texIconReset = await SafeLoad(tl, "Interface/InGameShop/ingame_Bt_Reset.tga");
            s_texBoxLogo = await SafeLoad(tl, "Interface/InGameShop/ingame_itembox_logo.tga");
            s_texDecoCenter = await SafeLoad(tl, "Interface/InGameShop/ingame_Deco_Center.tga");
            s_texTabStorage = await SafeLoad(tl, "Interface/InGameShop/ingame_Tab01.tga");
            s_texTabGift = await SafeLoad(tl, "Interface/InGameShop/ingame_Tab02.tga");
            s_texStoragePage = await SafeLoad(tl, "Interface/InGameShop/IGS_Storage_Page.tga");
            s_texStorageLeft = await SafeLoad(tl, "Interface/InGameShop/IGS_Storage_Page_Left.tga");
            s_texStorageRight = await SafeLoad(tl, "Interface/InGameShop/IGS_Storage_Page_Right.tga");
            s_texPackBack = await SafeLoad(tl, "Interface/InGameShop/ingame_pack_back01.tga");
            s_texPackCheck = await SafeLoad(tl, "Interface/InGameShop/ingame_pack_check.tga");
        }

        private void UpdateResponsiveBounds(bool force = false)
        {
            Point virt = UiScaler.VirtualSize;
            if (virt.X < 640 || virt.Y < 420)
                virt = new Point(1280, 720);

            int safeInset = Math.Max(UiScaler.SafeInsetLeft, UiScaler.SafeInsetRight);
            if (!force && virt == _lastResponsiveViewport && safeInset == _lastSafeInset)
                return;

            _lastResponsiveViewport = virt;
            _lastSafeInset = safeInset;

            int sideMargin = IsMobile ? Math.Max(10, safeInset + 8) : 20;
            int topMargin = IsMobile ? 6 : 12;
            int bottomReserve = IsMobile ? 6 : 74;

            float availW = Math.Max(640f, virt.X - sideMargin * 2);
            float availH = Math.Max(429f, virt.Y - topMargin - bottomReserve);

            float maxScale = IsMobile ? 1.66f : 1.50f;
            float scale = Math.Clamp(Math.Min(availW / NativeW, availH / NativeH), 1.0f, maxScale);
            _currentScale = scale;

            int w = (int)MathF.Round(NativeW * scale);
            int h = (int)MathF.Round(NativeH * scale);
            ControlSize = new Point(w, h);
            ViewSize = ControlSize;

            if (!_isDragging)
            {
                // Compute X and Y directly instead of deferring horizontal centering to GameControl.AlignControl()
                // on the next Update() tick — otherwise Frame 1 draws at X=0 (flush left) and jumps to center on Frame 2.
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
            if (!IsUsable(S6ClassicFrame.BtnExit))
                _ = S6ClassicFrame.EnsureLoadedAsync();
            if (!IsUsable(s_texBack))
                _ = EnsureShopTexturesLoadedAsync();

            _isDragging = false;
            UpdateResponsiveBounds(force: true);
            ComputeLayoutRects();
            Visible = true;
            _modalCard = null;
            _ignoreClickUntilRelease = true;
            _lastSyncRequestUtc = DateTime.UtcNow;
            BringToFront();
            RequestSyncFromServer();
        }

        public void Hide()
        {
            Visible = false;
            _modalCard = null;
            _isDragging = false;
        }

        private void RebuildFilteredCards()
        {
            _filteredCards.Clear();
            for (int i = 0; i < s_catalog.Length; i++)
            {
                if (s_catalog[i].Category == _activeCategory)
                    _filteredCards.Add(s_catalog[i]);
            }

            int maxPage = Math.Max(0, (_filteredCards.Count - 1) / ItemsPerPage);
            _pageIndex = Math.Clamp(_pageIndex, 0, maxPage);
            _selectedCardIndex = -1;
        }

        public static void RequestSyncFromServer()
        {
            var net = MuGame.Network;
            if (net == null)
                return;
            string devId = DeviceIdentity.GetDeviceId();
            _ = Task.Run(async () =>
            {
                try
                {
                    await net.SendPublicChatMessageAsync($"/xshop sync {devId}");
                }
                catch
                {
                    // Ignore transient send errors.
                }
            });
        }

        public void PromptStartOfflineLeveling()
        {
            if (_muHelper == null || !_muHelper.IsRunning)
            {
                RequestDialog.ShowInfo("请先配置并点击开启游戏「挂机」（内挂处于运行中），再开启离线挂机。");
                return;
            }

            if (XShopState.HasSynced && !XShopState.IsOffLevelActive)
            {
                if (!Visible)
                    Show();
                _activeCategory = ShopCategory.OffLevel;
                _pageIndex = 0;
                RebuildFilteredCards();
                RequestDialog.ShowInfo("尚未开通离线挂机卡或已到期，请先在 X店「离线挂机」栏购买离线挂机卡。");
                return;
            }

            if (XShopState.HasSynced && XShopState.DeviceUsed >= XShopState.DeviceLimit)
            {
                RequestDialog.ShowInfo($"当前手机已同时离线挂机 {XShopState.DeviceUsed}/{XShopState.DeviceLimit} 个账号（单机上限3个），请先登录下线其中一个账号。");
                return;
            }

            string remain = XShopState.HasSynced ? $"（当前卡{XShopState.FormatRemainingDuration()}）" : string.Empty;
            RequestDialog.Show(
                $"确认立即开启服务端离线挂机？{remain}\n开启后本客户端将返回登录界面，角色继续在服务器自动打怪升级，可接着登录第 2、3 个账号。",
                onAccept: () =>
                {
                    var net = MuGame.Network;
                    if (net == null)
                        return;
                    string devId = DeviceIdentity.GetDeviceId();
                    Hide();
                    _ = Task.Run(async () =>
                    {
                        try
                        {
                            if (_muHelper != null)
                            {
                                await _muHelper.SyncForOfflineStartAsync();
                            }
                            await net.SendPublicChatMessageAsync($"/offlevel {devId}");
                        }
                        catch
                        {
                            // Ignore transient send errors.
                        }
                    });
                },
                acceptText: "开启离线挂机",
                rejectText: "取消");
        }

        private Rectangle S(Rectangle r, float nx, float ny, float nw, float nh)
        {
            float sx = r.Width / NativeW;
            float sy = r.Height / NativeH;
            return new Rectangle(
                r.X + (int)MathF.Round(nx * sx),
                r.Y + (int)MathF.Round(ny * sy),
                Math.Max(1, (int)MathF.Round(nw * sx)),
                Math.Max(1, (int)MathF.Round(nh * sy)));
        }

        private static bool HitTest(Rectangle rect, Point pos, int touchPad = 0)
        {
            if (touchPad <= 0 || !IsMobile)
                return rect.Contains(pos);
            return pos.X >= rect.X - touchPad && pos.X <= rect.Right + touchPad &&
                   pos.Y >= rect.Y - touchPad && pos.Y <= rect.Bottom + touchPad;
        }

        private void ComputeLayoutRects()
        {
            Rectangle r = DisplayRectangle;

            // Left category buttons (成长相关 / 功能道具 / 离线挂机)
            float leftBtnW = IsMobile ? 78f : LeftBtnW;
            float leftBtnH = IsMobile ? 29f : LeftBtnH;
            float leftBtnX = IsMobile ? 12.5f : 15f;
            float leftStride = IsMobile ? 36f : 33f;
            for (int i = 0; i < s_categories.Length; i++)
            {
                _leftCatRects[i] = S(r, leftBtnX, 42f + i * leftStride, leftBtnW, leftBtnH);
            }

            // 3x3 item cards & slightly wider/taller Buy buttons for effortless mobile tapping
            float buyW = IsMobile ? 62f : 56f;
            float buyH = IsMobile ? 28f : BuyBtnH;
            for (int row = 0; row < GridRows; row++)
            {
                for (int col = 0; col < GridCols; col++)
                {
                    int idx = row * GridCols + col;
                    float cx = s_cardColX[col];
                    float cy = s_cardRowY[row];
                    _cardRects[idx] = S(r, cx, cy, CardW, CardH);
                    _buyBtnRects[idx] = S(r, cx + (CardW - buyW) * 0.5f, cy + CardH + 3f, buyW, buyH);
                }
            }

            // Main pagination arrows
            _prevPageRect = S(r, 232f, 397f, PageArrowW + 2f, PageArrowH + 2f);
            _nextPageRect = S(r, 302f, 397f, PageArrowW + 2f, PageArrowH + 2f);

            // Right panel 3 icon buttons (below 3 dot rows, above divider)
            _iconGiftRect = S(r, 512f, 83f, IconBtnSize + 2f, IconBtnSize + 2f);
            _iconCashRect = S(r, 544f, 83f, IconBtnSize + 2f, IconBtnSize + 2f);
            _iconResetRect = S(r, 576f, 83f, IconBtnSize + 2f, IconBtnSize + 2f);

            // Storage / Gift Box tabs
            _storageTabRect = S(r, 486f, 122f, 52f, 21f);
            _giftTabRect = S(r, 538f, 122f, 52f, 21f);

            // Storage pager
            _storagePrevRect = S(r, 497f, 364f, StorageArrowW + 2f, StorageArrowH + 2f);
            _storageNextRect = S(r, 601f, 364f, StorageArrowW + 2f, StorageArrowH + 2f);

            // Bottom-right Exit (X) and Use (使用/挂机) buttons
            _closeBtnRect = S(r, 486f, 391f, 38f, 30f);
            _useBtnRect = S(r, 570f, 393f, 58f, 27f);

            // Package selector modal layout (clean unified alignment, zero overlap with texture inner art)
            if (_modalCard != null)
            {
                int mw = IsMobile ? 420 : 380;
                int mh = IsMobile ? 496 : 454;
                mw = Math.Min(mw, r.Width - 20);
                mh = Math.Min(mh, r.Height - 14);
                _modalRect = new Rectangle(
                    r.X + (r.Width - mw) / 2,
                    r.Y + (r.Height - mh) / 2,
                    mw,
                    mh);

                int contentX = _modalRect.X + 24;
                int contentW = _modalRect.Width - 48;
                int innerTop = _modalRect.Y + (IsMobile ? 46 : 42);
                int innerBot = _modalRect.Bottom - (IsMobile ? 18 : 16);
                int itemCardH = IsMobile ? 104 : 92;
                int optStartY = innerTop + 10 + itemCardH + 34;

                _modalOptionRects.Clear();
                int optH = IsMobile ? 46 : 38;
                int optGap = IsMobile ? 7 : 6;
                for (int i = 0; i < _modalCard.Options.Length; i++)
                {
                    _modalOptionRects.Add(new Rectangle(contentX, optStartY + i * (optH + optGap), contentW, optH));
                }

                int btnGap = 16;
                int btnW = (contentW - btnGap) / 2;
                int btnH = IsMobile ? 44 : 38;
                int btnY = innerBot - btnH - 8;
                _modalConfirmRect = new Rectangle(contentX, btnY, btnW, btnH);
                _modalCancelRect = new Rectangle(contentX + btnW + btnGap, btnY, contentW - btnW - btnGap, btnH);
            }
        }

        public override void Update(GameTime gameTime)
        {
            _currentGameTime = gameTime;
            if (!Visible)
                return;

            UpdateResponsiveBounds();
            base.Update(gameTime);
            ReconcilePendingPurchaseNotice();

            // Retry state sync gently while open if the initial sync has not arrived yet.
            if (!XShopState.HasSynced && (DateTime.UtcNow - _lastSyncRequestUtc).TotalSeconds >= 2.5)
            {
                _lastSyncRequestUtc = DateTime.UtcNow;
                RequestSyncFromServer();
            }

            // Do not process clicks underneath a higher-priority RequestDialog.
            // Note: Do NOT check Scene.IsMouseInputConsumedThisFrame here, because BaseScene marks
            // it true for ANY interactive UIControl (including XShopWindow itself) on pointer press!
            bool blockedByOverlay = false;
            if (Scene?.Controls != null)
            {
                for (int i = 0; i < Scene.Controls.Count; i++)
                {
                    if (Scene.Controls[i] is RequestDialog { Visible: true })
                    {
                        blockedByOverlay = true;
                        break;
                    }
                }
            }

            if (blockedByOverlay)
            {
                _hoverLeftCat = -1;
                _hoverCard = -1;
                _hoverBuy = -1;
                _hoverClose = false;
                _hoverUse = false;
                _hoverModalConfirm = false;
                _hoverModalCancel = false;
                _hoverModalOption = -1;
                return;
            }

            if (MuGame.Instance.Keyboard.IsKeyDown(Keys.Escape) &&
                MuGame.Instance.PrevKeyboard.IsKeyUp(Keys.Escape) &&
                Scene?.IsKeyboardEscapeConsumedThisFrame != true)
            {
                if (_modalCard != null)
                    _modalCard = null;
                else
                    Hide();
                Scene?.SetMouseInputConsumed();
                return;
            }

            ComputeLayoutRects();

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

            if (_modalCard != null)
            {
                UpdateModalInput(pos, leftDown, leftPressed, leftReleased);
                return;
            }

            bool overWin = HitTest(DisplayRectangle, pos, touchPad: 8);
            int totalPages = Math.Max(1, (_filteredCards.Count + ItemsPerPage - 1) / ItemsPerPage);
            int totalStoragePages = _recentPurchases.Count == 0
                ? 0
                : (_recentPurchases.Count + StorageItemsPerPage - 1) / StorageItemsPerPage;

            _hoverLeftCat = -1;
            _hoverCard = -1;
            _hoverBuy = -1;
            _hoverPrevPage = overWin && _pageIndex > 0 && HitTest(_prevPageRect, pos, touchPad: 10);
            _hoverNextPage = overWin && _pageIndex < totalPages - 1 && HitTest(_nextPageRect, pos, touchPad: 10);
            _hoverIconGift = overWin && HitTest(_iconGiftRect, pos, touchPad: 5);
            _hoverIconCash = overWin && HitTest(_iconCashRect, pos, touchPad: 5);
            _hoverIconReset = overWin && HitTest(_iconResetRect, pos, touchPad: 5);
            _hoverStorageTab = overWin && HitTest(_storageTabRect, pos, touchPad: 4);
            _hoverGiftTab = overWin && HitTest(_giftTabRect, pos, touchPad: 4);
            _hoverStoragePrev = overWin && _storagePageIndex > 0 && HitTest(_storagePrevRect, pos, touchPad: 8);
            _hoverStorageNext = overWin && _storagePageIndex < totalStoragePages - 1 && HitTest(_storageNextRect, pos, touchPad: 8);
            _hoverClose = overWin && HitTest(_closeBtnRect, pos, touchPad: 8);
            _hoverUse = overWin && HitTest(_useBtnRect, pos, touchPad: 6);

            if (overWin)
            {
                for (int i = 0; i < _leftCatRects.Length; i++)
                {
                    if (HitTest(_leftCatRects[i], pos, touchPad: 4))
                    {
                        _hoverLeftCat = i;
                        break;
                    }
                }

                int startIdx = _pageIndex * ItemsPerPage;
                int visibleCount = Math.Min(ItemsPerPage, Math.Max(0, _filteredCards.Count - startIdx));
                for (int i = 0; i < visibleCount; i++)
                {
                    if (HitTest(_buyBtnRects[i], pos, touchPad: 4))
                    {
                        _hoverBuy = i;
                        break;
                    }
                    if (_cardRects[i].Contains(pos))
                    {
                        _hoverCard = i;
                        break;
                    }
                }
            }

            // Desktop drag on top bar
            Rectangle dragBar = S(DisplayRectangle, 0f, 0f, NativeW, 30f);
            if (!IsMobile && leftPressed && dragBar.Contains(pos))
            {
                DateTime now = DateTime.Now;
                if ((now - _lastClickTime).TotalMilliseconds < 500)
                {
                    _isDragging = false;
                    UpdateResponsiveBounds(force: true);
                    _lastClickTime = DateTime.MinValue;
                }
                else
                {
                    // Window dragging disabled so X-Shop window stays locked in place.
                    _isDragging = false;
                }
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
                Scene?.SetMouseInputConsumed();

                if (_hoverClose)
                {
                    SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                    Hide();
                    return;
                }

                if (_hoverIconReset)
                {
                    SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                    RequestSyncFromServer();
                    return;
                }

                if (_hoverIconCash)
                {
                    SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                    PromptStartOfflineLeveling();
                    return;
                }

                if (_hoverIconGift)
                {
                    SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                    _activeCategory = ShopCategory.OffLevel;
                    _pageIndex = 0;
                    RebuildFilteredCards();
                    return;
                }

                if (_hoverStorageTab)
                {
                    SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                    _rightTabIndex = 0;
                    _selectedCardIndex = -1;
                    return;
                }

                if (_hoverGiftTab)
                {
                    SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                    _rightTabIndex = 1;
                    return;
                }

                if (_hoverStoragePrev && _storagePageIndex > 0)
                {
                    SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                    _storagePageIndex--;
                    _selectedCardIndex = -1;
                    return;
                }

                if (_hoverStorageNext && _storagePageIndex < totalStoragePages - 1)
                {
                    SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                    _storagePageIndex++;
                    _selectedCardIndex = -1;
                    return;
                }

                if (_hoverUse)
                {
                    SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                    if (_rightTabIndex == 1 || _activeCategory == ShopCategory.OffLevel)
                        PromptStartOfflineLeveling();
                    else if (_selectedCardIndex >= 0 && _selectedCardIndex < _filteredCards.Count)
                        OpenBuyModal(_filteredCards[_selectedCardIndex]);
                    else
                        RequestDialog.ShowInfo("请先点击选择一个商品卡片，或直接点击商品下方的「购买」按钮。");
                    return;
                }

                if (_hoverLeftCat >= 0)
                {
                    SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                    _activeCategory = s_categories[_hoverLeftCat].Cat;
                    _pageIndex = 0;
                    RebuildFilteredCards();
                    return;
                }

                if (_hoverPrevPage && _pageIndex > 0)
                {
                    SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                    _pageIndex--;
                    _selectedCardIndex = -1;
                    return;
                }

                if (_hoverNextPage && _pageIndex < totalPages - 1)
                {
                    SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                    _pageIndex++;
                    _selectedCardIndex = -1;
                    return;
                }

                if (_hoverBuy >= 0)
                {
                    int idx = _pageIndex * ItemsPerPage + _hoverBuy;
                    if (idx >= 0 && idx < _filteredCards.Count)
                    {
                        SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                        _selectedCardIndex = idx;
                        OpenBuyModal(_filteredCards[idx]);
                    }
                    return;
                }

                if (_hoverCard >= 0)
                {
                    int idx = _pageIndex * ItemsPerPage + _hoverCard;
                    if (idx >= 0 && idx < _filteredCards.Count)
                    {
                        SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                        DateTime now = DateTime.UtcNow;
                        bool doubleTap = idx == _lastCardTapIdx && (now - _lastCardTapTime).TotalMilliseconds <= 420;
                        _selectedCardIndex = idx;
                        _rightTabIndex = 0;
                        _lastCardTapIdx = idx;
                        _lastCardTapTime = now;
                        if (doubleTap)
                        {
                            OpenBuyModal(_filteredCards[idx]);
                        }
                    }
                    return;
                }
            }
            else if (IsMobile && (leftPressed || leftDown || leftReleased))
            {
                // On mobile, prevent taps outside the X-Shop border from walking the hero behind the modal.
                Scene?.SetMouseInputConsumed();
            }
            else if (overWin && (leftDown || leftReleased))
            {
                Scene?.SetMouseInputConsumed();
            }
        }

        private void OpenBuyModal(ShopCardEntry card)
        {
            _modalCard = card;
            _modalOptionIndex = 0;
        }

        private void UpdateModalInput(Point pos, bool leftDown, bool leftPressed, bool leftReleased)
        {
            _hoverModalConfirm = HitTest(_modalConfirmRect, pos, touchPad: 4);
            _hoverModalCancel = HitTest(_modalCancelRect, pos, touchPad: 4);
            _hoverModalOption = -1;
            for (int i = 0; i < _modalOptionRects.Count; i++)
            {
                if (_modalOptionRects[i].Contains(pos))
                {
                    _hoverModalOption = i;
                    break;
                }
            }

            if (leftPressed)
            {
                Scene?.SetMouseInputConsumed();

                if (_hoverModalOption >= 0 && _hoverModalOption < _modalCard.Options.Length)
                {
                    SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                    _modalOptionIndex = _hoverModalOption;
                    return;
                }

                if (_hoverModalCancel || !_modalRect.Contains(pos))
                {
                    SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                    _modalCard = null;
                    return;
                }

                if (_hoverModalConfirm)
                {
                    if (!string.IsNullOrEmpty(_pendingBuyDisplayName) &&
                        (DateTime.UtcNow - _pendingBuySentUtc).TotalSeconds < 1.2)
                    {
                        return;
                    }

                    ShopOption opt = _modalCard.Options[Math.Clamp(_modalOptionIndex, 0, _modalCard.Options.Length - 1)];
                    bool allowBound = AllowsBoundPoints(opt);
                    int spendable = allowBound ? XShopState.TotalXShopPoints : XShopState.Points;
                    if (XShopState.HasSynced && spendable < opt.Price)
                    {
                        SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                        string errMsg = allowBound
                            ? $"积分不足：购买「{_modalCard.Title}（{opt.DurationLabel}）」需要 {opt.Price:N0} 积分，当前通用 {XShopState.Points:N0} + 绑分 {XShopState.BoundPoints:N0}。"
                            : $"通用积分不足：购买「{_modalCard.Title}（{opt.DurationLabel}）」需 {opt.Price:N0} 通用积分（不可用绑定积分），当前通用 {XShopState.Points:N0}。";
                        RequestDialog.ShowInfo(errMsg);
                        return;
                    }

                    SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                    SendBuyRequest(_modalCard, opt);
                    _modalCard = null;
                    return;
                }
            }
            else if (leftDown || leftReleased)
            {
                Scene?.SetMouseInputConsumed();
            }
        }

        private void ReconcilePendingPurchaseNotice()
        {
            if (string.IsNullOrEmpty(_pendingBuyDisplayName))
                return;

            int currentSeq = XShopState.NoticeSequence;
            if (currentSeq != _pendingBuyNoticeSeq)
            {
                if (XShopState.LastNoticeOk)
                {
                    _recentPurchases.Insert(0, new RecentPurchaseRecord(
                        _pendingBuyDisplayName,
                        DateTime.Now.ToString("HH:mm", CultureInfo.InvariantCulture)));
                    if (_recentPurchases.Count > 24)
                        _recentPurchases.RemoveAt(_recentPurchases.Count - 1);
                    _storagePageIndex = 0;
                    _selectedCardIndex = -1;
                }

                _pendingBuyDisplayName = null;
                return;
            }

            if ((DateTime.UtcNow - _pendingBuySentUtc).TotalSeconds > 6.0)
            {
                _pendingBuyDisplayName = null;
            }
        }

        private void SendBuyRequest(ShopCardEntry card, ShopOption opt)
        {
            var net = MuGame.Network;
            if (net == null)
                return;

            _pendingBuyDisplayName = card.HasMultipleOptions ? $"{card.Title} ({opt.DurationLabel})" : card.Title;
            _pendingBuyNoticeSeq = XShopState.NoticeSequence;
            _pendingBuySentUtc = DateTime.UtcNow;

            string devId = DeviceIdentity.GetDeviceId();
            _ = Task.Run(async () =>
            {
                try
                {
                    await net.SendPublicChatMessageAsync($"/xshop buy {opt.PackageId} {devId}");
                }
                catch
                {
                    // Ignore transient send errors.
                }
            });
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

            using var scope = new SpriteBatchScope(
                sb, SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp,
                DepthStencilState.None, transform: UiScaler.SpriteTransform);

            // Subtle backdrop dim on mobile so the X-Shop stands out cleanly above the world
            if (IsMobile)
            {
                sb.Draw(pixel, new Rectangle(0, 0, UiScaler.VirtualSize.X, Math.Max(0, UiScaler.VirtualSize.Y - 52)), Color.Black * (0.42f * Alpha));
            }

            // 1. Main S6 stone background (Ingame_Shopback.OZJ 640x429)
            if (IsUsable(s_texBack))
            {
                sb.Draw(s_texBack, r, ClampSrc(s_texBack, SrcShopBack), Color.White * Alpha);
            }
            else
            {
                sb.Draw(pixel, r, new Color(26, 25, 28) * (0.96f * Alpha));
                UiDrawHelper.DrawBorder(sb, r, new Color(150, 140, 118) * Alpha, 2);
            }

            // 2. Top main category tab ("道具商城")
            Rectangle topTabRect = S(r, 102f, 8f, TabUpW + 8f, TabUpH + 1f);
            DrawVerticalFrameTexture(sb, pixel, s_texTabUp, topTabRect, TabUpW, TabUpH, frameIndex: 1, fallbackBg: new Color(46, 38, 24));
            OrnateDraw.TextCentered(sb, "道具商城", topTabRect, 14f, new Color(255, 224, 144), Alpha, bold: true);

            // 3. Left sidebar sub-category buttons (成长相关 / 功能道具 / 离线挂机)
            for (int i = 0; i < s_categories.Length; i++)
            {
                if (i > 0 && IsUsable(s_texDecoCenter))
                {
                    int decoW = (int)MathF.Round(6f * _currentScale);
                    int decoH = (int)MathF.Round(7f * _currentScale);
                    Rectangle decoRect = new(_leftCatRects[i].Center.X - decoW / 2, _leftCatRects[i].Y - decoH - 1, decoW, decoH);
                    sb.Draw(s_texDecoCenter, decoRect, ClampSrc(s_texDecoCenter, SrcDecoCenter), Color.White * Alpha);
                }

                bool selected = s_categories[i].Cat == _activeCategory;
                bool hovered = _hoverLeftCat == i;
                int frame = selected ? 2 : (hovered ? 1 : 0);
                DrawVerticalFrameTexture(sb, pixel, s_texLeftBtn, _leftCatRects[i], LeftBtnW, LeftBtnH, frame,
                    selected ? new Color(72, 62, 46) : new Color(36, 36, 40));
                Color textCol = selected ? new Color(255, 234, 165) : (hovered ? Color.White : new Color(224, 220, 210));
                float catFontSize = OrnateDraw.FitSize(s_categories[i].Label, 14.5f, _leftCatRects[i].Width - 10, 11.5f);
                OrnateDraw.TextCentered(sb, s_categories[i].Label, _leftCatRects[i], catFontSize, textCol, Alpha, bold: selected);
            }

            // 4. 3x3 Item Cards Grid
            int startIdx = _pageIndex * ItemsPerPage;
            for (int slot = 0; slot < ItemsPerPage; slot++)
            {
                Rectangle cardRect = _cardRects[slot];
                int catalogIdx = startIdx + slot;
                if (catalogIdx >= _filteredCards.Count)
                {
                    if (IsUsable(s_texBoxLogo))
                    {
                        Rectangle logoRect = S(r,
                            s_cardColX[slot % GridCols] + (CardW - 57f) * 0.5f,
                            s_cardRowY[slot / GridCols] + (CardH - 57f) * 0.5f,
                            57f, 57f);
                        sb.Draw(s_texBoxLogo, logoRect, ClampSrc(s_texBoxLogo, SrcItemBoxLogo), Color.White * (0.85f * Alpha));
                    }
                    continue;
                }

                ShopCardEntry card = _filteredCards[catalogIdx];
                bool isSelected = catalogIdx == _selectedCardIndex;
                bool isHovered = slot == _hoverCard;

                // Title strip at top of card
                int titleH = Math.Max(22, (int)MathF.Round(16.5f * _currentScale));
                Rectangle titleRect = new(cardRect.X + 5, cardRect.Y + 2, cardRect.Width - 10, titleH);
                float titleSize = OrnateDraw.FitSize(card.Title, 13.5f, titleRect.Width, 10.5f);
                OrnateDraw.TextCentered(sb, card.Title, titleRect, titleSize,
                    isSelected ? new Color(255, 234, 168) : new Color(244, 242, 234), Alpha, bold: isSelected);

                // Center 3D BMD item preview with clean, uniform dark breathing room (rotates smoothly when selected/hovered)
                int priceH = Math.Max(20, (int)MathF.Round(15.5f * _currentScale));
                int midTop = titleRect.Bottom + 3;
                int midH = Math.Max(24, cardRect.Bottom - priceH - 4 - midTop);
                Rectangle previewBounds = new(cardRect.X + 10, midTop, cardRect.Width - 20, midH);
                DrawCardItemPreview(sb, pixel, card, previewBounds, animate: isSelected || isHovered);

                // Bottom price bar inside card
                Rectangle priceRect = new(cardRect.X + 5, cardRect.Bottom - priceH - 1, cardRect.Width - 10, priceH);
                string priceText = card.HasMultipleOptions
                    ? $"{card.MinPrice:N0} 积分起"
                    : $"{card.MinPrice:N0} 积分";
                bool cardAllowsBound = card.Options.Length > 0 && AllowsBoundPoints(card.Options[0]);
                int cardSpendable = cardAllowsBound ? XShopState.TotalXShopPoints : XShopState.Points;
                bool canAffordMin = !XShopState.HasSynced || cardSpendable >= card.MinPrice;
                float priceSize = OrnateDraw.FitSize(priceText, 13f, priceRect.Width, 10.5f);
                OrnateDraw.TextCentered(sb, priceText, priceRect, priceSize,
                    canAffordMin ? new Color(252, 218, 118) : new Color(238, 132, 120), Alpha, bold: true);

                // Buy button directly below card
                bool buyHover = _hoverBuy == slot;
                int buyFrame = buyHover ? 1 : 0;
                DrawVerticalFrameTexture(sb, pixel, s_texBuyBtn, _buyBtnRects[slot], BuyBtnW, BuyBtnH, buyFrame, new Color(46, 44, 48));
                OrnateDraw.TextCentered(sb, "购买", _buyBtnRects[slot], 14f,
                    buyHover ? new Color(255, 238, 174) : new Color(238, 234, 224), Alpha, bold: buyHover);
            }

            // 5. Main Pagination (<  1 / 4  >)
            int totalPages = Math.Max(1, (_filteredCards.Count + ItemsPerPage - 1) / ItemsPerPage);
            DrawVerticalFrameTexture(sb, pixel, s_texPageL, _prevPageRect, PageArrowW, PageArrowH,
                _pageIndex <= 0 ? 0 : (_hoverPrevPage ? 1 : 0), new Color(42, 40, 44),
                tint: _pageIndex <= 0 ? new Color(130, 130, 130) : Color.White);
            DrawVerticalFrameTexture(sb, pixel, s_texPageR, _nextPageRect, PageArrowW, PageArrowH,
                _pageIndex >= totalPages - 1 ? 0 : (_hoverNextPage ? 1 : 0), new Color(42, 40, 44),
                tint: _pageIndex >= totalPages - 1 ? new Color(130, 130, 130) : Color.White);

            Rectangle pageTextRect = new(_prevPageRect.Right, _prevPageRect.Y, _nextPageRect.X - _prevPageRect.Right, _prevPageRect.Height);
            OrnateDraw.TextCentered(sb, $"{_pageIndex + 1} / {totalPages}", pageTextRect, 14.5f, new Color(244, 240, 228), Alpha, bold: true);

            // Subtle bottom-left server upkeep note (fits cleanly to the left of pagination arrows)
            const string sponsorNote = "服务器长期维护不易，自愿赞助请私聊群主";
            Rectangle sponsorRect = S(r, 14f, 401f, 212f, 18f);
            float sponsorSize = OrnateDraw.FitSize(sponsorNote, 11f, sponsorRect.Width, 8.5f);
            OrnateDraw.TextLeft(sb, sponsorNote, sponsorRect, sponsorSize, new Color(196, 186, 162), Alpha * 0.92f);

            // 6. Right Panel
            DrawRightPanel(sb, pixel, r);

            // 7. Quick icon tooltip (desktop or hover)
            if (_modalCard == null)
            {
                DrawQuickTooltip(sb, pixel, r);
            }

            // 8. Package Selection / Purchase Confirmation Modal
            if (_modalCard != null)
            {
                DrawBuyModal(sb, pixel, r);
            }
        }

        private void DrawRightPanel(SpriteBatch sb, Texture2D pixel, Rectangle r)
        {
            // Character name box
            Rectangle nameBox = S(r, 492f, 12f, 130f, 20f);
            string charName = MuGame.Network?.GetCharacterState()?.Name;
            if (string.IsNullOrWhiteSpace(charName))
                charName = "角色商城";
            float nameSize = OrnateDraw.FitSize(charName, 14.5f, nameBox.Width - 8, 11f);
            OrnateDraw.TextCentered(sb, charName, nameBox, nameSize, new Color(248, 244, 232), Alpha, bold: true);

            // 3 Golden-dot status rows
            Rectangle row1 = S(r, 497f, 37f, 130f, 14f);
            Rectangle row2 = S(r, 497f, 51.5f, 130f, 14f);
            Rectangle row3 = S(r, 497f, 66.5f, 130f, 14f);

            OrnateDraw.TextLeft(sb, "通用:", row1, 12f, new Color(228, 214, 174), Alpha);
            string ptsStr = XShopState.HasSynced ? XShopState.Points.ToString("N0", CultureInfo.InvariantCulture) : "同步中...";
            OrnateDraw.TextRight(sb, ptsStr, row1, 12.5f, new Color(255, 224, 118), Alpha, bold: true);

            OrnateDraw.TextLeft(sb, "绑分:", row2, 12f, new Color(228, 214, 174), Alpha);
            string bptsStr = XShopState.HasSynced ? XShopState.BoundPoints.ToString("N0", CultureInfo.InvariantCulture) : "-";
            OrnateDraw.TextRight(sb, bptsStr, row2, 12.5f, new Color(132, 238, 186), Alpha, bold: true);

            OrnateDraw.TextLeft(sb, "离线:", row3, 12f, new Color(228, 214, 174), Alpha);
            string offStr = $"{XShopState.FormatRemainingDuration()} ({XShopState.DeviceUsed}/{XShopState.DeviceLimit})";
            float offSz = OrnateDraw.FitSize(offStr, 11.5f, row3.Width - 42, 9.5f);
            OrnateDraw.TextRight(sb, offStr, row3, offSz,
                XShopState.IsOffLevelActive ? new Color(118, 245, 158) : new Color(188, 206, 228), Alpha);

            // 3 Square Icon Buttons (Gift = 离线挂机卡, Cash = 开启离线挂机, Reset = 刷新)
            DrawVerticalFrameTexture(sb, pixel, s_texIconGift, _iconGiftRect, IconBtnSize, IconBtnSize, _hoverIconGift ? 1 : 0, new Color(56, 48, 36));
            DrawVerticalFrameTexture(sb, pixel, s_texIconCash, _iconCashRect, IconBtnSize, IconBtnSize, _hoverIconCash ? 1 : 0, new Color(56, 48, 36));
            DrawVerticalFrameTexture(sb, pixel, s_texIconReset, _iconResetRect, IconBtnSize, IconBtnSize, _hoverIconReset ? 1 : 0, new Color(56, 48, 36));

            // Storage / Gift Box Tabs
            if (IsUsable(s_texTabStorage))
                sb.Draw(s_texTabStorage, _storageTabRect, ClampSrc(s_texTabStorage, SrcTabStorage),
                    (_rightTabIndex == 0 ? Color.White : new Color(150, 150, 150)) * Alpha);
            if (IsUsable(s_texTabGift))
                sb.Draw(s_texTabGift, _giftTabRect, ClampSrc(s_texTabGift, SrcTabStorage),
                    (_rightTabIndex == 1 ? Color.White : new Color(150, 150, 150)) * Alpha);

            OrnateDraw.TextCentered(sb, "仓库", _storageTabRect, 12f,
                _rightTabIndex == 0 ? new Color(255, 232, 165) : new Color(180, 180, 184), Alpha, bold: _rightTabIndex == 0);
            OrnateDraw.TextCentered(sb, "礼物盒", _giftTabRect, 12f,
                _rightTabIndex == 1 ? new Color(255, 232, 165) : new Color(180, 180, 184), Alpha, bold: _rightTabIndex == 1);

            // Column Header ("物品说明" | "价格" when inspecting an item, otherwise "物品名" | "时间")
            bool showingCardInfo = _rightTabIndex == 0 && GetFocusedCard() != null;
            Rectangle colNameRect = S(r, 486f, 144f, 102f, 14f);
            Rectangle colTimeRect = S(r, 588f, 144f, 42f, 14f);
            OrnateDraw.TextCentered(sb, _rightTabIndex == 0 ? (showingCardInfo ? "物品说明" : "物品名") : "状态", colNameRect, 11.5f, new Color(228, 224, 214), Alpha);
            OrnateDraw.TextCentered(sb, _rightTabIndex == 0 ? (showingCardInfo ? "价格" : "时间") : "说明", colTimeRect, 11.5f, new Color(228, 224, 214), Alpha);

            // Storage / Gift Box List Content Area
            Rectangle listBody = S(r, 488f, 160f, 140f, 194f);
            if (_rightTabIndex == 0)
                DrawStorageListContent(sb, listBody);
            else
                DrawGiftAndOffLevelInfo(sb, listBody);

            // Storage Pager (< 0 / 0 >)
            int totalStoragePages = _recentPurchases.Count == 0
                ? 0
                : (_recentPurchases.Count + StorageItemsPerPage - 1) / StorageItemsPerPage;
            Rectangle storagePageBg = S(r, 519f, 362f, 80f, 25f);
            if (IsUsable(s_texStoragePage))
                sb.Draw(s_texStoragePage, storagePageBg, ClampSrc(s_texStoragePage, SrcStoragePage), Color.White * Alpha);

            DrawVerticalFrameTexture(sb, pixel, s_texStorageLeft, _storagePrevRect, StorageArrowW, StorageArrowH,
                _storagePageIndex > 0 && _hoverStoragePrev ? 1 : 0, new Color(46, 42, 38),
                tint: _storagePageIndex <= 0 ? new Color(140, 140, 140) : Color.White);
            DrawVerticalFrameTexture(sb, pixel, s_texStorageRight, _storageNextRect, StorageArrowW, StorageArrowH,
                _storagePageIndex < totalStoragePages - 1 && _hoverStorageNext ? 1 : 0, new Color(46, 42, 38),
                tint: _storagePageIndex >= totalStoragePages - 1 ? new Color(140, 140, 140) : Color.White);

            string storagePageLabel = totalStoragePages == 0
                ? "0 / 0"
                : $"{_storagePageIndex + 1} / {totalStoragePages}";
            OrnateDraw.TextCentered(sb, storagePageLabel, storagePageBg, 12.5f, new Color(238, 234, 224), Alpha);

            // Bottom Exit (X) button & Use (使用/挂机) button
            if (IsUsable(S6ClassicFrame.BtnExit))
            {
                Rectangle exitSrc = new(0, _hoverClose ? S6ClassicFrame.SquareBtnH : 0, S6ClassicFrame.SquareBtnW, S6ClassicFrame.SquareBtnH);
                sb.Draw(S6ClassicFrame.BtnExit, _closeBtnRect, ClampSrc(S6ClassicFrame.BtnExit, exitSrc), Color.White * Alpha);
            }
            else
            {
                sb.Draw(pixel, _closeBtnRect, new Color(80, 38, 34) * Alpha);
                OrnateDraw.TextCentered(sb, "×", _closeBtnRect, 17f, Color.White, Alpha, bold: true);
            }

            DrawVerticalFrameTexture(sb, pixel, s_texBuyBtn, _useBtnRect, BuyBtnW, BuyBtnH, _hoverUse ? 1 : 0, new Color(46, 44, 48));
            string useLabel = _rightTabIndex == 1 || _activeCategory == ShopCategory.OffLevel ? "挂机" : "使用";
            OrnateDraw.TextCentered(sb, useLabel, _useBtnRect, 14f,
                _hoverUse ? new Color(255, 238, 174) : new Color(238, 234, 224), Alpha, bold: _hoverUse);
        }

        private void DrawStorageListContent(SpriteBatch sb, Rectangle body)
        {
            var pixel = GraphicsManager.Instance?.Pixel;
            var (noticeText, noticeOk, recentNotice) = XShopState.GetRecentNotice();
            int y = body.Y + 6;
            // S6 background texture draws a vertical column divider at native x=588 (~71.4% of listBody 488..628).
            int dividerX = body.X + (int)MathF.Round(body.Width * 0.705f);
            int leftW = Math.Max(64, dividerX - (body.X + 6) - 6);
            int rightX = dividerX + 3;
            int rightW = Math.Max(36, body.Right - rightX - 4);

            ShopCardEntry previewCard = GetFocusedCard();
            if (previewCard != null)
            {
                float tSz = OrnateDraw.FitSize(previewCard.Title, 13f, leftW, 10f);
                OrnateDraw.Text(sb, previewCard.Title, new Vector2(body.X + 6, y), tSz, new Color(255, 226, 134), Alpha, bold: true);
                y += 22;
                y = DrawWrappedOrnate(sb, previewCard.Description, body.X + 6, y, leftW, 11.5f, new Color(220, 224, 232), 17);
                y += 8;
                for (int i = 0; i < previewCard.Options.Length; i++)
                {
                    var o = previewCard.Options[i];
                    Rectangle leftCell = new(body.X + 6, y, leftW, 20);
                    Rectangle rightCell = new(rightX, y, rightW, 20);
                    string durText = $"· {o.DurationLabel}";
                    float durSz = OrnateDraw.FitSize(durText, 11.5f, leftCell.Width, 9.5f);
                    OrnateDraw.TextLeft(sb, durText, leftCell, durSz, new Color(194, 218, 236), Alpha);

                    string priceText = $"{o.Price:N0} 积分";
                    float pSz = OrnateDraw.FitSize(priceText, 11.5f, rightCell.Width, 9f);
                    OrnateDraw.TextRight(sb, priceText, rightCell, pSz, new Color(252, 218, 114), Alpha, bold: true);
                    y += 22;
                }
                if (_recentPurchases.Count > 0 && !recentNotice && y + 20 <= body.Bottom)
                {
                    Rectangle hintRect = new(body.X + 6, body.Bottom - 20, leftW, 18);
                    float hSz = OrnateDraw.FitSize("点「仓库」看已购", 10.5f, hintRect.Width, 9f);
                    OrnateDraw.TextLeft(sb, "点「仓库」看已购", hintRect, hSz, new Color(152, 158, 170), Alpha);
                }
            }
            else if (_recentPurchases.Count > 0)
            {
                int start = _storagePageIndex * StorageItemsPerPage;
                int count = Math.Min(StorageItemsPerPage, Math.Max(0, _recentPurchases.Count - start));
                int rowH = 30;
                for (int i = 0; i < count; i++)
                {
                    var rec = _recentPurchases[start + i];
                    Rectangle leftCell = new(body.X + 6, y, leftW, rowH);
                    Rectangle rightCell = new(rightX, y, rightW, rowH);
                    string clipped = ClipToWidth(rec.ItemName, 11.5f, leftCell.Width);
                    OrnateDraw.TextLeft(sb, clipped, leftCell, 11.5f, new Color(238, 234, 222), Alpha);
                    float timeSz = OrnateDraw.FitSize(rec.TimeText, 11f, rightCell.Width, 9f);
                    OrnateDraw.TextRight(sb, rec.TimeText, rightCell, timeSz, new Color(176, 200, 220), Alpha);
                    y += rowH;
                }
            }
            else
            {
                // Full-width helper hint: cover the empty column divider cleanly so prose reads smoothly.
                if (pixel != null)
                {
                    sb.Draw(pixel, new Rectangle(body.X + 1, body.Y + 1, body.Width - 2, body.Height - 2), new Color(8, 9, 12) * (0.94f * Alpha));
                }

                y = DrawWrappedOrnate(sb, "购买道具后将直接发放至角色背包，无需手动提取。", body.X + 6, y + 6, body.Width - 12, 12f, new Color(188, 192, 200), 20);
                y += 10;
                DrawWrappedOrnate(sb, "轻点商品查看说明，双击或点「购买」即可选购时长。", body.X + 6, y, body.Width - 12, 11.5f, new Color(156, 160, 170), 19);
            }

            if (recentNotice)
            {
                Rectangle toastRect = new(body.X + 2, body.Bottom - 54, body.Width - 4, 52);
                if (pixel != null)
                {
                    sb.Draw(pixel, toastRect, new Color(12, 14, 18) * (0.94f * Alpha));
                    UiDrawHelper.DrawBorder(sb, toastRect,
                        (noticeOk ? new Color(96, 212, 138) : new Color(224, 108, 96)) * (0.9f * Alpha));
                }
                DrawWrappedOrnate(sb, noticeText, toastRect.X + 5, toastRect.Y + 4, toastRect.Width - 10, 11f,
                    noticeOk ? new Color(128, 248, 168) : new Color(255, 148, 130), 15);
            }
        }

        private void DrawGiftAndOffLevelInfo(SpriteBatch sb, Rectangle body)
        {
            var pixel = GraphicsManager.Instance?.Pixel;
            if (pixel != null)
            {
                sb.Draw(pixel, new Rectangle(body.X + 1, body.Y + 1, body.Width - 2, body.Height - 2), new Color(8, 9, 12) * (0.95f * Alpha));
            }

            int y = body.Y + 8;
            OrnateDraw.Text(sb, "离线挂机状态", new Vector2(body.X + 6, y), 13f, new Color(255, 224, 136), Alpha, bold: true);
            y += 26;
            OrnateDraw.Text(sb, $"挂机卡：{XShopState.FormatRemainingDuration()}", new Vector2(body.X + 6, y), 12f,
                XShopState.IsOffLevelActive ? new Color(118, 245, 158) : new Color(208, 210, 218), Alpha);
            y += 24;
            OrnateDraw.Text(sb, $"本机挂机：{XShopState.DeviceUsed} / {XShopState.DeviceLimit} 账号", new Vector2(body.X + 6, y), 12f,
                new Color(158, 220, 255), Alpha);
            y += 28;
            y = DrawWrappedOrnate(sb, "挂机：开启内挂后点右下「挂机」或钱币图标启动离线。",
                body.X + 6, y, body.Width - 12, 11f, new Color(196, 200, 210), 17);
            y += 6;
            y = DrawWrappedOrnate(sb, "回收绑分：聊发 /回收(预览) /回收 确认(卓越) /回收 套装 /换积分 祝福 1",
                body.X + 6, y, body.Width - 12, 11f, new Color(142, 232, 186), 17);

            var (noticeText, noticeOk, recentNotice) = XShopState.GetRecentNotice();
            if (recentNotice)
            {
                DrawWrappedOrnate(sb, noticeText, body.X + 6, Math.Max(y + 8, body.Bottom - 48), body.Width - 12, 11.5f,
                    noticeOk ? new Color(120, 245, 165) : new Color(255, 142, 122), 18);
            }
        }

        private void DrawQuickTooltip(SpriteBatch sb, Texture2D pixel, Rectangle r)
        {
            string tip = null;
            Rectangle anchor = Rectangle.Empty;
            if (_hoverIconGift) { tip = "离线挂机卡"; anchor = _iconGiftRect; }
            else if (_hoverIconCash) { tip = "开启离线挂机"; anchor = _iconCashRect; }
            else if (_hoverIconReset) { tip = "刷新积分与状态"; anchor = _iconResetRect; }

            if (string.IsNullOrEmpty(tip))
                return;

            Vector2 sz = OrnateDraw.Measure(tip, 12.5f);
            int w = (int)sz.X + 18;
            int h = (int)sz.Y + 10;
            int tx = Math.Clamp(anchor.Center.X - w / 2, r.X + 6, r.Right - w - 6);
            int ty = anchor.Y - h - 5;
            Rectangle tipRect = new(tx, ty, w, h);
            sb.Draw(pixel, tipRect, new Color(14, 14, 18) * (0.94f * Alpha));
            UiDrawHelper.DrawBorder(sb, tipRect, new Color(196, 168, 108) * Alpha);
            OrnateDraw.TextCentered(sb, tip, tipRect, 12.5f, new Color(255, 236, 178), Alpha);
        }

        private void DrawBuyModal(SpriteBatch sb, Texture2D pixel, Rectangle r)
        {
            sb.Draw(pixel, r, Color.Black * (0.68f * Alpha));

            // Keep authentic S6 ornate silver/dark outer border & title header from s_texPackBack,
            // then lay a clean dark-stone interior canvas over its baked-in inner slots & gold coin art.
            if (IsUsable(s_texPackBack))
            {
                sb.Draw(s_texPackBack, _modalRect, ClampSrc(s_texPackBack, SrcPackBack), Color.White * Alpha);
            }
            else
            {
                sb.Draw(pixel, _modalRect, new Color(24, 24, 28) * (0.98f * Alpha));
                UiDrawHelper.DrawBorder(sb, _modalRect, new Color(188, 162, 108) * Alpha, 2);
            }

            int innerPadX = IsMobile ? 15 : 14;
            int innerTop = _modalRect.Y + (IsMobile ? 46 : 42);
            int innerBot = _modalRect.Bottom - (IsMobile ? 18 : 16);
            Rectangle innerCanvas = new(_modalRect.X + innerPadX, innerTop, _modalRect.Width - innerPadX * 2, Math.Max(40, innerBot - innerTop));
            UiDrawHelper.DrawVerticalGradient(sb, innerCanvas, new Color(20, 21, 26) * (0.98f * Alpha), new Color(12, 13, 17) * (0.99f * Alpha), 10);
            UiDrawHelper.DrawBorder(sb, innerCanvas, new Color(96, 86, 66) * (0.85f * Alpha), 1);

            // Header title centered in the ornate top bar
            Rectangle headerRect = new(_modalRect.X + 24, _modalRect.Y + 10, _modalRect.Width - 48, IsMobile ? 32 : 28);
            OrnateDraw.TextCentered(sb, "道具购买", headerRect, 16.5f, new Color(255, 226, 144), Alpha, bold: true);

            int contentX = _modalRect.X + 24;
            int contentW = _modalRect.Width - 48;

            // 1. Unified Item Info Card (icon + title + word-safe wrapped description)
            int itemCardH = IsMobile ? 104 : 92;
            Rectangle itemCardRect = new(contentX, innerTop + 10, contentW, itemCardH);
            UiDrawHelper.DrawVerticalGradient(sb, itemCardRect, new Color(28, 29, 36) * (0.96f * Alpha), new Color(18, 19, 24) * (0.98f * Alpha), 8);
            UiDrawHelper.DrawBorder(sb, itemCardRect, new Color(120, 106, 78) * (0.90f * Alpha), 1);

            int boxSize = IsMobile ? 80 : 72;
            Rectangle iconBox = new(itemCardRect.X + 12, itemCardRect.Y + (itemCardRect.Height - boxSize) / 2, boxSize, boxSize);
            sb.Draw(pixel, iconBox, new Color(10, 11, 15) * (0.94f * Alpha));
            UiDrawHelper.DrawBorder(sb, iconBox, new Color(152, 134, 96) * (0.92f * Alpha), 1);
            DrawCardItemPreview(sb, pixel, _modalCard, new Rectangle(iconBox.X + 4, iconBox.Y + 4, iconBox.Width - 8, iconBox.Height - 8), animate: true);

            int infoX = iconBox.Right + 14;
            int infoW = itemCardRect.Right - 12 - infoX;
            float modalTitleSz = OrnateDraw.FitSize(_modalCard.Title, 16.5f, infoW, 13f);
            OrnateDraw.Text(sb, _modalCard.Title, new Vector2(infoX, itemCardRect.Y + 10), modalTitleSz, new Color(255, 236, 178), Alpha, bold: true);
            DrawWrappedOrnate(sb, _modalCard.Description, infoX, itemCardRect.Y + 38, infoW, 13.5f, new Color(216, 222, 234), 20);

            // 2. Specification Selector Section
            int secLabelY = itemCardRect.Bottom + 10;
            OrnateDraw.Text(sb, _modalCard.HasMultipleOptions ? "请选择购买规格：" : "商品规格：",
                new Vector2(contentX + 2, secLabelY), 13.5f, new Color(232, 222, 194), Alpha, bold: true);

            for (int i = 0; i < _modalCard.Options.Length && i < _modalOptionRects.Count; i++)
            {
                ShopOption opt = _modalCard.Options[i];
                Rectangle optRect = _modalOptionRects[i];
                bool selected = i == _modalOptionIndex;
                bool hovered = i == _hoverModalOption;

                Color bgTop = selected
                    ? new Color(72, 58, 28)
                    : (hovered ? new Color(46, 46, 54) : new Color(28, 29, 35));
                Color bgBot = selected
                    ? new Color(44, 34, 16)
                    : (hovered ? new Color(30, 31, 38) : new Color(18, 19, 24));
                UiDrawHelper.DrawVerticalGradient(sb, optRect, bgTop * (0.96f * Alpha), bgBot * (0.98f * Alpha), 6);
                UiDrawHelper.DrawBorder(sb, optRect,
                    (selected ? new Color(246, 206, 112) : new Color(96, 94, 88)) * Alpha, selected ? 2 : 1);

                int chkSize = IsMobile ? 22 : 18;
                Rectangle chkRect = new(optRect.X + 12, optRect.Y + (optRect.Height - chkSize) / 2, chkSize, chkSize);
                if (IsUsable(s_texPackCheck))
                {
                    int chkFrame = selected ? 2 : (hovered ? 1 : 0);
                    Rectangle chkSrc = new(0, chkFrame * CheckBoxSize, CheckBoxSize, CheckBoxSize);
                    sb.Draw(s_texPackCheck, chkRect, ClampSrc(s_texPackCheck, chkSrc), Color.White * Alpha);
                }
                else
                {
                    UiDrawHelper.DrawBorder(sb, chkRect, new Color(220, 196, 128) * Alpha);
                    if (selected)
                        sb.Draw(pixel, new Rectangle(chkRect.X + 4, chkRect.Y + 4, chkRect.Width - 8, chkRect.Height - 8), new Color(255, 214, 102) * Alpha);
                }

                Rectangle textArea = new(chkRect.Right + 12, optRect.Y, optRect.Right - chkRect.Right - 24, optRect.Height);
                float optFontSize = IsMobile ? 15f : 14f;
                OrnateDraw.TextLeft(sb, opt.DurationLabel, textArea, optFontSize,
                    selected ? new Color(255, 244, 202) : new Color(224, 226, 232), Alpha, bold: selected);

                bool optAllowsBound = AllowsBoundPoints(opt);
                int optSpendable = optAllowsBound ? XShopState.TotalXShopPoints : XShopState.Points;
                bool canAffordOpt = !XShopState.HasSynced || optSpendable >= opt.Price;
                OrnateDraw.TextRight(sb, $"{opt.Price:N0} 积分", textArea, optFontSize,
                    canAffordOpt ? new Color(255, 222, 110) : new Color(248, 126, 116), Alpha, bold: true);
            }

            // 3. Dedicated Dual-Pool Balance & Delivery Info Panel (cleanly framed above buttons)
            ShopOption activeOpt = _modalCard.Options[Math.Clamp(_modalOptionIndex, 0, _modalCard.Options.Length - 1)];
            bool activeAllowsBound = AllowsBoundPoints(activeOpt);
            int activeSpendable = activeAllowsBound ? XShopState.TotalXShopPoints : XShopState.Points;
            bool affordable = !XShopState.HasSynced || activeSpendable >= activeOpt.Price;

            int summaryH = IsMobile ? 56 : 50;
            Rectangle summaryRect = new(contentX, _modalConfirmRect.Y - summaryH - 12, contentW, summaryH);
            sb.Draw(pixel, summaryRect, new Color(14, 15, 20) * (0.96f * Alpha));
            UiDrawHelper.DrawBorder(sb, summaryRect, (affordable ? new Color(118, 102, 72) : new Color(182, 82, 74)) * (0.90f * Alpha), 1);

            Rectangle topRow = new(summaryRect.X + 12, summaryRect.Y + 4, summaryRect.Width - 24, summaryH / 2);
            Rectangle botRow = new(summaryRect.X + 10, summaryRect.Y + summaryH / 2 + 1, summaryRect.Width - 20, summaryH - summaryH / 2 - 4);

            if (XShopState.HasSynced)
            {
                string leftBal = activeAllowsBound
                    ? $"通用 {XShopState.Points:N0}   绑分 {XShopState.BoundPoints:N0}"
                    : $"通用积分 {XShopState.Points:N0}";
                string rightCost = $"需消耗 {activeOpt.Price:N0}";
                float balSz = OrnateDraw.FitSize(leftBal + "   " + rightCost, 13.5f, topRow.Width, 11f);
                OrnateDraw.TextLeft(sb, leftBal, topRow, balSz,
                    activeAllowsBound ? new Color(166, 236, 198) : new Color(248, 222, 146), Alpha, bold: true);
                OrnateDraw.TextRight(sb, rightCost, topRow, balSz,
                    affordable ? new Color(255, 218, 110) : new Color(255, 120, 110), Alpha, bold: true);
            }
            else
            {
                OrnateDraw.TextCentered(sb, $"需消耗：{activeOpt.Price:N0} 积分", topRow, 13.5f, new Color(255, 222, 116), Alpha, bold: true);
            }

            string deliverHint = activeOpt.IsOffLevelCard
                ? "仅限通用积分 · 购买后自动生效，已开通时叠加时长"
                : (activeAllowsBound ? "优先消耗绑定积分 · 购买后直接发放至角色背包" : "仅限通用积分 · 购买后直接发放至角色背包");
            float hintSz = OrnateDraw.FitSize(deliverHint, 12f, botRow.Width, 10f);
            OrnateDraw.TextCentered(sb, deliverHint, botRow, hintSz, new Color(180, 186, 198), Alpha);

            // 4. Clean 3D Raised Confirm & Cancel Buttons (no overlapping baked slots)
            DrawModal3DButton(sb, pixel, _modalConfirmRect, "购买", primary: true, hovered: _hoverModalConfirm, enabled: affordable);
            DrawModal3DButton(sb, pixel, _modalCancelRect, "取消", primary: false, hovered: _hoverModalCancel, enabled: true);
        }

        private void DrawModal3DButton(SpriteBatch sb, Texture2D pixel, Rectangle rect, string label, bool primary, bool hovered, bool enabled)
        {
            sb.Draw(pixel, new Rectangle(rect.X + 2, rect.Bottom, rect.Width - 1, 3), Color.Black * (0.62f * Alpha));
            sb.Draw(pixel, new Rectangle(rect.Right, rect.Y + 2, 2, rect.Height - 1), Color.Black * (0.48f * Alpha));

            Color frame = !enabled
                ? new Color(68, 68, 74)
                : primary
                    ? (hovered ? new Color(224, 180, 88) : new Color(176, 136, 58))
                    : (hovered ? new Color(152, 158, 172) : new Color(96, 100, 112));
            sb.Draw(pixel, rect, frame * Alpha);

            Rectangle face = new(rect.X + 1, rect.Y + 1, Math.Max(1, rect.Width - 2), Math.Max(1, rect.Height - 2));
            Color top = !enabled
                ? new Color(56, 56, 62)
                : primary
                    ? (hovered ? new Color(154, 116, 48) : new Color(124, 92, 38))
                    : (hovered ? new Color(84, 90, 104) : new Color(62, 66, 78));
            Color bot = !enabled
                ? new Color(32, 32, 36)
                : primary
                    ? (hovered ? new Color(74, 52, 18) : new Color(54, 38, 14))
                    : (hovered ? new Color(38, 42, 50) : new Color(28, 30, 38));
            UiDrawHelper.DrawVerticalGradient(sb, face, top * Alpha, bot * Alpha, 10);

            int glossH = Math.Max(4, (int)(face.Height * 0.42f));
            UiDrawHelper.DrawVerticalGradient(
                sb,
                new Rectangle(face.X + 2, face.Y + 2, Math.Max(1, face.Width - 4), glossH),
                (primary ? new Color(255, 238, 176) : Color.White) * ((enabled ? (hovered ? 0.24f : 0.16f) : 0.08f) * Alpha),
                Color.Transparent,
                6);

            Color hi = (!enabled ? new Color(110, 112, 120) : primary ? new Color(255, 224, 134) : new Color(188, 194, 210)) * (0.88f * Alpha);
            Color lo = new Color(12, 12, 16) * (0.90f * Alpha);
            sb.Draw(pixel, new Rectangle(face.X, face.Y, face.Width, 2), hi);
            sb.Draw(pixel, new Rectangle(face.X, face.Y, 2, face.Height), hi * 0.78f);
            sb.Draw(pixel, new Rectangle(face.X, face.Bottom - 2, face.Width, 2), lo);
            sb.Draw(pixel, new Rectangle(face.Right - 2, face.Y, 2, face.Height), lo * 0.85f);

            Color textCol = !enabled
                ? new Color(156, 152, 152)
                : primary
                    ? (hovered ? new Color(255, 248, 206) : new Color(255, 238, 186))
                    : (hovered ? Color.White : new Color(232, 232, 238));
            OrnateDraw.TextCentered(sb, label, rect, 16f, textCol, Alpha, bold: true);
        }

        private static bool AllowsBoundPoints(ShopOption opt)
            => !opt.IsOffLevelCard && opt.PackageId != 117;

        private ShopCardEntry GetFocusedCard()
        {
            if (!IsMobile)
            {
                if (_hoverCard >= 0)
                {
                    int idx = _pageIndex * ItemsPerPage + _hoverCard;
                    if (idx >= 0 && idx < _filteredCards.Count)
                        return _filteredCards[idx];
                }
                if (_hoverBuy >= 0)
                {
                    int idx = _pageIndex * ItemsPerPage + _hoverBuy;
                    if (idx >= 0 && idx < _filteredCards.Count)
                        return _filteredCards[idx];
                }
            }
            if (_selectedCardIndex >= 0 && _selectedCardIndex < _filteredCards.Count)
                return _filteredCards[_selectedCardIndex];
            return null;
        }

        private void DrawCardItemPreview(SpriteBatch sb, Texture2D pixel, ShopCardEntry card, Rectangle area, bool animate = false)
        {
            if (card.Group == 0)
            {
                Rectangle badge = new(area.X + 8, area.Y + 12, area.Width - 16, area.Height - 24);
                UiDrawHelper.DrawVerticalGradient(sb, badge, new Color(192, 142, 46), new Color(96, 62, 14));
                UiDrawHelper.DrawBorder(sb, badge, new Color(255, 228, 138));
                OrnateDraw.TextCentered(sb, "挂机卡", badge, 13.5f, Color.White, Alpha, bold: true);
                return;
            }

            string cacheKey = $"{card.Group}:{card.Number}:{card.Level}";
            if (!_previewItems.TryGetValue(cacheKey, out var invItem))
            {
                var def = ItemDatabase.GetItemDefinition(card.Group, card.Number, card.Level);
                if (def != null)
                {
                    invItem = new InventoryItem(def, Point.Zero, durability: 255, level: card.Level);
                }
                _previewItems[cacheKey] = invItem;
            }

            if (invItem?.Definition == null)
                return;

            // Fit preview cleanly inside the dark box with balanced visual scale across pets, scrolls, rings & potions
            bool isPet = card.Category == ShopCategory.Growth;
            int slotW = Math.Max(1, invItem.Definition.Width);
            int slotH = Math.Max(1, invItem.Definition.Height);
            float fillFactor = isPet
                ? 0.84f
                : (slotW == 1 && slotH == 1)
                    ? 0.72f
                    : 0.82f;

            int maxBoxW = Math.Max(24, (int)MathF.Round(area.Width * fillFactor));
            int maxBoxH = Math.Max(24, (int)MathF.Round(area.Height * fillFactor));
            float itemAspect = Math.Clamp((float)slotW / slotH, 0.55f, 1.35f);

            int drawW, drawH;
            if (maxBoxW / itemAspect <= maxBoxH)
            {
                drawW = maxBoxW;
                drawH = Math.Max(20, (int)MathF.Round(maxBoxW / itemAspect));
            }
            else
            {
                drawH = maxBoxH;
                drawW = Math.Max(20, (int)MathF.Round(maxBoxH * itemAspect));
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
                int renderH = 72;
                int renderW = Math.Clamp((int)MathF.Round(renderH * itemAspect), 40, 96);
                if (animate && _currentGameTime != null)
                {
                    try
                    {
                        tex = BmdPreviewRenderer.GetAnimatedPreview(invItem, renderW, renderH, _currentGameTime);
                    }
                    catch
                    {
                        tex = null;
                    }
                }

                tex ??= BmdPreviewRenderer.GetPreview(invItem, renderW, renderH);
            }

            if (tex != null && !tex.IsDisposed)
            {
                sb.Draw(tex, drawRect, Color.White * Alpha);
            }
        }

        private static Rectangle ClampSrc(Texture2D tex, Rectangle src)
        {
            int x = Math.Clamp(src.X, 0, Math.Max(0, tex.Width - 1));
            int y = Math.Clamp(src.Y, 0, Math.Max(0, tex.Height - 1));
            int w = Math.Clamp(src.Width, 1, Math.Max(1, tex.Width - x));
            int h = Math.Clamp(src.Height, 1, Math.Max(1, tex.Height - y));
            return new Rectangle(x, y, w, h);
        }

        private void DrawVerticalFrameTexture(
            SpriteBatch sb,
            Texture2D pixel,
            Texture2D tex,
            Rectangle dest,
            int frameW,
            int frameH,
            int frameIndex,
            Color fallbackBg,
            Color? tint = null)
        {
            Color drawColor = (tint ?? Color.White) * Alpha;
            if (IsUsable(tex))
            {
                Rectangle src = new(0, frameIndex * frameH, frameW, frameH);
                sb.Draw(tex, dest, ClampSrc(tex, src), drawColor);
            }
            else
            {
                sb.Draw(pixel, dest, fallbackBg * (0.92f * Alpha));
                UiDrawHelper.DrawBorder(sb, dest, new Color(152, 144, 126) * Alpha);
            }
        }

        private static string ClipToWidth(string text, float fontSize, float maxWidth)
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

        private int DrawWrappedOrnate(SpriteBatch sb, string text, int x, int y, int maxWidth, float fontSize, Color color, int lineHeight)
        {
            if (string.IsNullOrEmpty(text))
                return y;

            int curY = y;
            string line = string.Empty;
            int i = 0;
            while (i < text.Length)
            {
                char ch = text[i];
                if (ch == '\n')
                {
                    OrnateDraw.Text(sb, line, new Vector2(x, curY), fontSize, color, Alpha);
                    curY += lineHeight;
                    line = string.Empty;
                    i++;
                    continue;
                }

                // Keep contiguous ASCII numeric/sign/percent/word tokens together (e.g. "+30", "+15%")
                // so "+30" never splits awkwardly across two lines as "+3" / "0".
                int start = i;
                if (IsAtomicWrapChar(ch))
                {
                    while (i < text.Length && IsAtomicWrapChar(text[i]))
                        i++;
                }
                else
                {
                    i++;
                }

                string token = text[start..i];
                string next = line + token;
                if (line.Length > 0 && OrnateDraw.Measure(next, fontSize).X > maxWidth)
                {
                    OrnateDraw.Text(sb, line.TrimEnd(), new Vector2(x, curY), fontSize, color, Alpha);
                    curY += lineHeight;
                    line = token.TrimStart();
                }
                else
                {
                    line = next;
                }
            }

            if (line.Length > 0)
            {
                OrnateDraw.Text(sb, line, new Vector2(x, curY), fontSize, color, Alpha);
                curY += lineHeight;
            }
            return curY;
        }

        private static bool IsAtomicWrapChar(char c)
            => (c >= '0' && c <= '9')
               || (c >= 'A' && c <= 'Z')
               || (c >= 'a' && c <= 'z')
               || c is '+' or '-' or '%' or '.' or '/' or '~';
    }
}
