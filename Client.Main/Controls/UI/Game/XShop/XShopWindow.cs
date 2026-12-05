using System;
using System.Collections.Generic;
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
    /// In-game X-Shop ("X店 · 积分商城") window using authentic MU Season 6 classic frame styling,
    /// offering timed Offline Leveling Cards plus the full S6 Cash-Shop item catalog.
    /// </summary>
    public sealed class XShopWindow : UIControl
    {
        private enum ShopCategory
        {
            OffLevel = 0,
            Pets = 1,
            Scrolls = 2,
            Potions = 3,
            Utility = 4,
            Charms = 5,
        }

        private sealed record ShopCatalogItem(
            ShopCategory Category,
            int PackageId,
            string Title,
            string Subtitle,
            int Price,
            string Badge,
            byte Group = 0,
            short Number = 0,
            byte Level = 0);

        private static readonly (ShopCategory Cat, string Label)[] s_categories =
        {
            (ShopCategory.OffLevel, "离线挂机"),
            (ShopCategory.Pets, "宠物守护"),
            (ShopCategory.Scrolls, "卷轴Buff"),
            (ShopCategory.Potions, "药水消耗"),
            (ShopCategory.Utility, "功能扩展"),
            (ShopCategory.Charms, "护符饰品"),
        };

        private static readonly ShopCatalogItem[] s_catalog =
        {
            // 1. 离线挂机
            new(ShopCategory.OffLevel, 117, "离线挂机卷（1小时）", "背包右键使用：1小时/张（有挂机卡时不扣卷）", 1, "入口", 14, 210),
            new(ShopCategory.OffLevel, 1, "离线挂机卡（1天）", "24小时内无限次服务端离线内挂打怪拾取", 10, "体验"),
            new(ShopCategory.OffLevel, 2, "离线挂机卡（7天）", "168小时超值周卡 · 可叠加续费", 50, "推荐"),
            new(ShopCategory.OffLevel, 3, "离线挂机卡（30天）", "720小时畅玩月卡 · 折合每天仅6积分", 180, "超值"),

            // 2. 宠物守护
            new(ShopCategory.Pets, 105, "强化恶魔（1天）", "攻击/魔法攻击 +40%，攻击速度 +10", 10, "1天", 13, 64),
            new(ShopCategory.Pets, 106, "强化恶魔（7天）", "攻击/魔法攻击 +40%，攻击速度 +10", 50, "7天", 13, 64),
            new(ShopCategory.Pets, 103, "强化恶魔（30天）", "攻击/魔法攻击 +40%，攻击速度 +10", 210, "30天", 13, 64),
            new(ShopCategory.Pets, 107, "守护之魂（1天）", "吸收伤害 +30%，最大生命 +50", 10, "1天", 13, 65),
            new(ShopCategory.Pets, 108, "守护之魂（7天）", "吸收伤害 +30%，最大生命 +50", 50, "7天", 13, 65),
            new(ShopCategory.Pets, 104, "守护之魂（30天）", "吸收伤害 +30%，最大生命 +50", 210, "30天", 13, 65),
            new(ShopCategory.Pets, 111, "熊猫（1天）", "经验获取 +50%，防御力 +50，自动拾取金币", 15, "1天", 13, 80),
            new(ShopCategory.Pets, 112, "熊猫（7天）", "经验获取 +50%，防御力 +50，自动拾取金币", 70, "7天", 13, 80),
            new(ShopCategory.Pets, 116, "独角兽（1天）", "金币掉落 +50%，防御力 +50", 15, "1天", 13, 106),
            new(ShopCategory.Pets, 115, "独角兽（7天）", "金币掉落 +50%，防御力 +50", 70, "7天", 13, 106),
            new(ShopCategory.Pets, 119, "鲁道夫（7天）", "自动拾取周边掉落金币", 20, "7天", 13, 67),
            new(ShopCategory.Pets, 121, "幼龙骨架（1天）", "经验获取 +30%，攻击/魔攻 +20%", 15, "1天", 13, 123),
            new(ShopCategory.Pets, 122, "幼龙骨架（7天）", "经验获取 +30%，攻击/魔攻 +20%", 70, "7天", 13, 123),

            // 3. 卷轴 Buff
            new(ShopCategory.Scrolls, 156, "敏捷卷轴", "右键使用，攻击速度提升（持续1天）", 15, "Buff", 14, 72),
            new(ShopCategory.Scrolls, 157, "防护卷轴", "右键使用，防御力提升（持续1天）", 10, "Buff", 14, 73),
            new(ShopCategory.Scrolls, 158, "愤怒卷轴", "右键使用，物理攻击力提升（持续1天）", 15, "Buff", 14, 74),
            new(ShopCategory.Scrolls, 159, "魔力卷轴", "右键使用，魔法攻击力提升（持续1天）", 15, "Buff", 14, 75),
            new(ShopCategory.Scrolls, 160, "生命卷轴", "右键使用，最大生命值上限提升（持续1天）", 10, "Buff", 14, 76),
            new(ShopCategory.Scrolls, 161, "魔法卷轴", "右键使用，最大魔法值上限提升（持续1天）", 10, "Buff", 14, 77),
            new(ShopCategory.Scrolls, 162, "战斗卷轴", "右键使用，卓越一击率提升（持续1天）", 15, "Buff", 14, 97),
            new(ShopCategory.Scrolls, 163, "强化卷轴", "右键使用，致命一击率提升（持续1天）", 15, "Buff", 14, 98),

            // 4. 药水消耗
            new(ShopCategory.Potions, 109, "大瓶治疗药水 ×255", "整组255瓶装生命药水，挂机续航必备", 2, "255装", 14, 3),
            new(ShopCategory.Potions, 110, "大瓶魔力药水 ×255", "整组255瓶装魔法药水，技能连发必备", 2, "255装", 14, 6),
            new(ShopCategory.Potions, 164, "精英治疗药水 ×20", "高回复精英红药（20瓶装）", 2, "20装", 14, 70),
            new(ShopCategory.Potions, 165, "精英魔力药水 ×20", "高回复精英蓝药（20瓶装）", 2, "20装", 14, 71),
            new(ShopCategory.Potions, 166, "精英防护药水 ×10", "高回复防护盾 SD 药水（10瓶装）", 4, "10装", 14, 133),

            // 5. 功能扩展
            new(ShopCategory.Utility, 100, "洗点卷轴", "重置角色已分配属性点，重新自由加点", 90, "功能", 13, 49),
            new(ShopCategory.Utility, 101, "魔法背包", "永久开启额外背包扩展栏位", 90, "永久", 13, 46),
            new(ShopCategory.Utility, 102, "仓库扩展", "永久开启额外个人仓库扩展页", 150, "永久", 14, 28),
            new(ShopCategory.Utility, 186, "幸运宝石", "为装备追加幸运属性（+4% 致命一击）", 50, "宝石", 12, 138),

            // 6. 护符饰品 & 箭筒
            new(ShopCategory.Charms, 130, "红宝石戒指（1天）", "最大生命 +50，攻击速度 +5", 8, "1天", 13, 109),
            new(ShopCategory.Charms, 131, "红宝石戒指（7天）", "最大生命 +50，攻击速度 +5", 40, "7天", 13, 109),
            new(ShopCategory.Charms, 132, "蓝宝石戒指（1天）", "最大魔法 +50，魔法攻击提升", 8, "1天", 13, 110),
            new(ShopCategory.Charms, 133, "蓝宝石戒指（7天）", "最大魔法 +50，魔法攻击提升", 40, "7天", 13, 110),
            new(ShopCategory.Charms, 134, "黄宝石戒指（1天）", "物理攻击力与体力提升", 8, "1天", 13, 111),
            new(ShopCategory.Charms, 135, "黄宝石戒指（7天）", "物理攻击力与体力提升", 40, "7天", 13, 111),
            new(ShopCategory.Charms, 136, "紫水晶戒指（1天）", "魔法攻击与智力提升", 8, "1天", 13, 112),
            new(ShopCategory.Charms, 137, "紫水晶戒指（7天）", "魔法攻击与智力提升", 40, "7天", 13, 112),
            new(ShopCategory.Charms, 138, "红宝石项链（1天）", "卓越一击与攻速加成", 15, "1天", 13, 113),
            new(ShopCategory.Charms, 139, "红宝石项链（7天）", "卓越一击与攻速加成", 70, "7天", 13, 113),
            new(ShopCategory.Charms, 140, "祖母绿项链（1天）", "防御成功率与敏捷提升", 9, "1天", 13, 114),
            new(ShopCategory.Charms, 141, "祖母绿项链（7天）", "防御成功率与敏捷提升", 45, "7天", 13, 114),
            new(ShopCategory.Charms, 142, "蓝宝石项链（1天）", "魔力回复与最大魔法提升", 9, "1天", 13, 115),
            new(ShopCategory.Charms, 143, "蓝宝石项链（7天）", "魔力回复与最大魔法提升", 45, "7天", 13, 115),
            new(ShopCategory.Charms, 144, "AG光环（1天）", "背包内生效：AG 自动回复提升", 12, "1天", 13, 104),
            new(ShopCategory.Charms, 145, "AG光环（7天）", "背包内生效：AG 自动回复提升", 60, "7天", 13, 104),
            new(ShopCategory.Charms, 180, "AG光环（30天）", "背包内生效：AG 自动回复提升", 180, "30天", 13, 104),
            new(ShopCategory.Charms, 146, "SD光环（1天）", "背包内生效：SD 护盾自动回复", 12, "1天", 13, 105),
            new(ShopCategory.Charms, 147, "SD光环（7天）", "背包内生效：SD 护盾自动回复", 60, "7天", 13, 105),
            new(ShopCategory.Charms, 181, "SD光环（30天）", "背包内生效：SD 护盾自动回复", 180, "30天", 13, 105),
            new(ShopCategory.Charms, 148, "橡树护符（1天）", "背包内生效：防御力提升", 3, "1天", 13, 130),
            new(ShopCategory.Charms, 149, "橡树护符（7天）", "背包内生效：防御力提升", 15, "7天", 13, 130),
            new(ShopCategory.Charms, 182, "橡树护符（30天）", "背包内生效：防御力提升", 45, "30天", 13, 130),
            new(ShopCategory.Charms, 150, "金橡树护符（1天）", "背包内生效：高额防御与减伤", 12, "1天", 13, 132),
            new(ShopCategory.Charms, 151, "金橡树护符（7天）", "背包内生效：高额防御与减伤", 60, "7天", 13, 132),
            new(ShopCategory.Charms, 183, "金橡树护符（30天）", "背包内生效：高额防御与减伤", 180, "30天", 13, 132),
            new(ShopCategory.Charms, 152, "鹰雕像（1天）", "背包内生效：攻击力提升", 8, "1天", 13, 128),
            new(ShopCategory.Charms, 153, "鹰雕像（7天）", "背包内生效：攻击力提升", 40, "7天", 13, 128),
            new(ShopCategory.Charms, 184, "鹰雕像（30天）", "背包内生效：攻击力提升", 120, "30天", 13, 128),
            new(ShopCategory.Charms, 154, "珊瑚雕像（1天）", "背包内生效：魔法攻击力提升", 8, "1天", 13, 129),
            new(ShopCategory.Charms, 155, "珊瑚雕像（7天）", "背包内生效：魔法攻击力提升", 40, "7天", 13, 129),
            new(ShopCategory.Charms, 185, "珊瑚雕像（30天）", "背包内生效：魔法攻击力提升", 120, "30天", 13, 129),
            new(ShopCategory.Charms, 167, "破旧马蹄铁（1天）", "背包内生效：移动速度与攻速提升", 8, "1天", 13, 134),
            new(ShopCategory.Charms, 168, "破旧马蹄铁（7天）", "背包内生效：移动速度与攻速提升", 40, "7天", 13, 134),
            new(ShopCategory.Charms, 169, "破旧马蹄铁（30天）", "背包内生效：移动速度与攻速提升", 120, "30天", 13, 134),
            new(ShopCategory.Charms, 171, "无限箭筒（1天）", "弓箭手无限箭矢（+9箭矢外观）", 8, "1天", 4, 15, 9),
            new(ShopCategory.Charms, 172, "无限箭筒（7天）", "弓箭手无限箭矢（+9箭矢外观）", 40, "7天", 4, 15, 9),
            new(ShopCategory.Charms, 173, "无限箭筒（30天）", "弓箭手无限箭矢（+9箭矢外观）", 100, "30天", 4, 15, 9),
            new(ShopCategory.Charms, 177, "无限弩箭筒（1天）", "弓箭手无限弩矢（+9弩矢外观）", 8, "1天", 4, 7, 9),
            new(ShopCategory.Charms, 178, "无限弩箭筒（7天）", "弓箭手无限弩矢（+9弩矢外观）", 40, "7天", 4, 7, 9),
            new(ShopCategory.Charms, 179, "无限弩箭筒（30天）", "弓箭手无限弩矢（+9弩矢外观）", 100, "30天", 4, 7, 9),
            new(ShopCategory.Charms, 175, "骷髅变身戒（1天）", "变身骷髅战士，经验获取 +30%", 10, "1天", 13, 122),
            new(ShopCategory.Charms, 176, "骷髅变身戒（7天）", "变身骷髅战士，经验获取 +30%", 50, "7天", 13, 122),
            new(ShopCategory.Charms, 174, "战旗指环（永久）", "永久巫师戒指 +3，全属性强力加成", 1200, "永久", 13, 20, 3),
        };

        private readonly MuHelperController _muHelper;
        private readonly Dictionary<int, InventoryItem> _previewItems = new();
        private readonly List<ShopCatalogItem> _filteredItems = new();
        private SpriteFont _font;

        private const int WinW = 580;
        private const int WinH = 510;
        private const int HeaderH = 58;
        private const int ItemsPerPage = 4;

        private ShopCategory _activeCategory = ShopCategory.OffLevel;
        private int _pageIndex;

        private Rectangle _closeBtnRect;
        private Rectangle _refreshBtnRect;
        private Rectangle _startOffLevelBtnRect;
        private Rectangle _prevPageBtnRect;
        private Rectangle _nextPageBtnRect;
        private readonly Rectangle[] _tabRects = new Rectangle[s_categories.Length];
        private readonly Rectangle[] _buyBtnRects = new Rectangle[ItemsPerPage];

        private bool _hoverClose;
        private bool _hoverRefresh;
        private bool _hoverStartOffLevel;
        private bool _hoverPrevPage;
        private bool _hoverNextPage;
        private int _hoverTabIndex = -1;
        private int _hoverBuyIndex = -1;

        private bool _isDragging;
        private Point _dragOffset;
        private DateTime _lastClickTime = DateTime.MinValue;

        public XShopWindow(MuHelperController muHelper)
        {
            _muHelper = muHelper;
            Visible = false;
            Interactive = true;
            AutoViewSize = false;
            ControlSize = new Point(WinW, WinH);
            ViewSize = ControlSize;
            Align = ControlAlign.HorizontalCenter | ControlAlign.VerticalCenter;
            BackgroundColor = Color.Transparent;
            BorderColor = Color.Transparent;
            BorderThickness = 0;

            RebuildFilteredItems();
        }

        public override async Task Load()
        {
            await base.Load();
            _font = GraphicsManager.Instance.Font;
            await S6ClassicFrame.EnsureLoadedAsync();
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
            if (S6ClassicFrame.Back == null)
            {
                _ = S6ClassicFrame.EnsureLoadedAsync();
            }

            Visible = true;
            BringToFront();
            RequestSyncFromServer();
        }

        public void Hide()
        {
            Visible = false;
            _isDragging = false;
        }

        private void RebuildFilteredItems()
        {
            _filteredItems.Clear();
            foreach (var item in s_catalog)
            {
                if (item.Category == _activeCategory)
                    _filteredItems.Add(item);
            }
            int maxPage = Math.Max(0, (_filteredItems.Count - 1) / ItemsPerPage);
            _pageIndex = Math.Clamp(_pageIndex, 0, maxPage);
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
                RequestDialog.ShowInfo("尚未开通离线挂机卡或已到期，请先在 X店 购买离线挂机卡。");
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

        private void ComputeLayoutRects()
        {
            Rectangle r = DisplayRectangle;
            _closeBtnRect = S6ClassicFrame.GetBuiltInCloseRect(r);

            int padX = 18;
            int statusY = r.Y + HeaderH + 6;
            int statusH = 44;
            _refreshBtnRect = new Rectangle(r.Right - padX - 66, statusY + 8, 62, 28);
            _startOffLevelBtnRect = new Rectangle(_refreshBtnRect.X - 116, statusY + 8, 110, 28);

            // Category tabs row
            int tabY = statusY + statusH + 8;
            int tabH = 24;
            int totalTabW = r.Width - padX * 2;
            int tabGap = 4;
            int tabW = (totalTabW - tabGap * (s_categories.Length - 1)) / s_categories.Length;
            for (int i = 0; i < s_categories.Length; i++)
            {
                _tabRects[i] = new Rectangle(r.X + padX + i * (tabW + tabGap), tabY, tabW, tabH);
            }

            // Item rows
            int listTop = tabY + tabH + 8;
            const int rowH = 68;
            const int rowGap = 6;
            int listW = r.Width - padX * 2;
            for (int i = 0; i < ItemsPerPage; i++)
            {
                int rowY = listTop + i * (rowH + rowGap);
                _buyBtnRects[i] = new Rectangle(r.X + padX + listW - 84, rowY + 19, 72, 30);
            }

            // Pagination footer
            int pageY = r.Bottom - 56;
            _prevPageBtnRect = new Rectangle(r.X + padX + 80, pageY, 76, 26);
            _nextPageBtnRect = new Rectangle(r.Right - padX - 156, pageY, 76, 26);
        }

        public override void Update(GameTime gameTime)
        {
            if (!Visible)
                return;

            base.Update(gameTime);

            if (MuGame.Instance.Keyboard.IsKeyDown(Keys.Escape) &&
                MuGame.Instance.PrevKeyboard.IsKeyUp(Keys.Escape) &&
                Scene?.IsKeyboardEscapeConsumedThisFrame != true)
            {
                Hide();
                Scene?.SetMouseInputConsumed();
                return;
            }

            ComputeLayoutRects();

            var mouse = MuGame.Instance.UiMouseState;
            var prev = MuGame.Instance.PrevUiMouseState;
            Point pos = mouse.Position;
            bool leftDown = mouse.LeftButton == ButtonState.Pressed;
            bool leftPressed = leftDown && prev.LeftButton == ButtonState.Released;
            bool leftReleased = !leftDown && prev.LeftButton == ButtonState.Pressed;

            bool overWin = DisplayRectangle.Contains(pos);
            _hoverClose = overWin && _closeBtnRect.Contains(pos);
            _hoverRefresh = overWin && _refreshBtnRect.Contains(pos);
            _hoverStartOffLevel = overWin && _startOffLevelBtnRect.Contains(pos);

            int totalPages = Math.Max(1, (_filteredItems.Count + ItemsPerPage - 1) / ItemsPerPage);
            _hoverPrevPage = overWin && _pageIndex > 0 && _prevPageBtnRect.Contains(pos);
            _hoverNextPage = overWin && _pageIndex < totalPages - 1 && _nextPageBtnRect.Contains(pos);

            _hoverTabIndex = -1;
            _hoverBuyIndex = -1;
            if (overWin)
            {
                for (int i = 0; i < _tabRects.Length; i++)
                {
                    if (_tabRects[i].Contains(pos))
                    {
                        _hoverTabIndex = i;
                        break;
                    }
                }

                int startIdx = _pageIndex * ItemsPerPage;
                int visibleCount = Math.Min(ItemsPerPage, Math.Max(0, _filteredItems.Count - startIdx));
                for (int i = 0; i < visibleCount; i++)
                {
                    if (_buyBtnRects[i].Contains(pos))
                    {
                        _hoverBuyIndex = i;
                        break;
                    }
                }
            }

            Rectangle headerRect = new(DisplayRectangle.X, DisplayRectangle.Y, DisplayRectangle.Width, HeaderH);
            if (leftPressed && headerRect.Contains(pos) && !_closeBtnRect.Contains(pos) &&
                !OperatingSystem.IsAndroid() && !OperatingSystem.IsIOS())
            {
                DateTime now = DateTime.Now;
                if ((now - _lastClickTime).TotalMilliseconds < 500)
                {
                    Align = ControlAlign.HorizontalCenter | ControlAlign.VerticalCenter;
                    _lastClickTime = DateTime.MinValue;
                }
                else
                {
                    _isDragging = true;
                    _dragOffset = new Point(pos.X - X, pos.Y - Y);
                    Align = ControlAlign.None;
                    _lastClickTime = now;
                }
            }
            else if (leftReleased)
            {
                _isDragging = false;
            }
            else if (_isDragging && leftDown)
            {
                X = Math.Clamp(pos.X - _dragOffset.X, 4, Math.Max(4, UiScaler.VirtualSize.X - WinW - 4));
                Y = Math.Clamp(pos.Y - _dragOffset.Y, 4, Math.Max(4, UiScaler.VirtualSize.Y - WinH - 4));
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
                if (_hoverRefresh)
                {
                    SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                    RequestSyncFromServer();
                    return;
                }
                if (_hoverStartOffLevel)
                {
                    SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                    PromptStartOfflineLeveling();
                    return;
                }
                if (_hoverTabIndex >= 0)
                {
                    SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                    _activeCategory = s_categories[_hoverTabIndex].Cat;
                    _pageIndex = 0;
                    RebuildFilteredItems();
                    return;
                }
                if (_hoverPrevPage && _pageIndex > 0)
                {
                    SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                    _pageIndex--;
                    return;
                }
                if (_hoverNextPage && _pageIndex < totalPages - 1)
                {
                    SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                    _pageIndex++;
                    return;
                }
                if (_hoverBuyIndex >= 0)
                {
                    int idx = _pageIndex * ItemsPerPage + _hoverBuyIndex;
                    if (idx >= 0 && idx < _filteredItems.Count)
                    {
                        SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                        PromptBuyPackage(_filteredItems[idx]);
                    }
                    return;
                }
            }
            else if (overWin && (leftDown || leftReleased))
            {
                Scene?.SetMouseInputConsumed();
            }
        }

        private void PromptBuyPackage(ShopCatalogItem item)
        {
            string extra = item.Category == ShopCategory.OffLevel
                ? "已开通时将自动叠加时长"
                : "购买后将直接放入角色背包";
            RequestDialog.Show(
                $"确认消耗 {item.Price} 积分购买「{item.Title}」？\n（当前积分：{XShopState.Points}，{extra}）",
                onAccept: () =>
                {
                    var net = MuGame.Network;
                    if (net == null)
                        return;
                    string devId = DeviceIdentity.GetDeviceId();
                    _ = Task.Run(async () =>
                    {
                        try
                        {
                            await net.SendPublicChatMessageAsync($"/xshop buy {item.PackageId} {devId}");
                        }
                        catch
                        {
                            // Ignore transient send errors.
                        }
                    });
                },
                acceptText: $"确认支付 {item.Price} 积分",
                rejectText: "取消");
        }

        public override void Draw(GameTime gameTime)
        {
            if (!Visible || Status != GameControlStatus.Ready)
                return;

            var sb = GraphicsManager.Instance?.Sprite;
            var pixel = GraphicsManager.Instance?.Pixel;
            _font ??= GraphicsManager.Instance?.Font;
            if (sb == null || pixel == null || _font == null)
                return;

            ComputeLayoutRects();
            Rectangle r = DisplayRectangle;

            using var scope = new SpriteBatchScope(
                sb, SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp,
                DepthStencilState.None, transform: UiScaler.SpriteTransform);

            // Authentic S6 window frame + close hover
            S6ClassicFrame.DrawWindowFrame(
                sb, r,
                "X店 · 积分商城",
                Alpha,
                subtitle: "Season 6 官方道具与离线挂机",
                titleColor: new Color(255, 224, 140));
            S6ClassicFrame.DrawBuiltInCloseHover(sb, r, _hoverClose, Alpha);

            // Account status bar
            int padX = 18;
            Rectangle statusBar = new(r.X + padX, r.Y + HeaderH + 6, r.Width - padX * 2, 44);
            S6ClassicFrame.DrawTableBox(sb, statusBar, Alpha, 0.62f);

            string ptsText = XShopState.HasSynced ? $"积分：{XShopState.Points}" : "积分：同步中...";
            string cardText = $"离线卡：{XShopState.FormatRemainingDuration()}";
            string devText = $"挂机：{XShopState.DeviceUsed}/{XShopState.DeviceLimit}";

            DrawTextShadow(sb, ptsText, new Vector2(statusBar.X + 10, statusBar.Y + 6), 0.39f, new Color(255, 216, 102));
            DrawTextShadow(sb, cardText, new Vector2(statusBar.X + 10, statusBar.Y + 24), 0.35f,
                XShopState.IsOffLevelActive ? new Color(110, 242, 154) : new Color(195, 200, 212));
            DrawTextShadow(sb, devText, new Vector2(statusBar.X + 186, statusBar.Y + 24), 0.35f,
                XShopState.DeviceUsed >= XShopState.DeviceLimit ? new Color(255, 130, 115) : new Color(150, 215, 255));

            S6ClassicFrame.DrawThreeFramePillButton(
                sb, _startOffLevelBtnRect, "开启离线挂机", _hoverStartOffLevel, false,
                selected: XShopState.IsOffLevelActive, fontSize: 12f, alpha: Alpha, useSmall: true);
            S6ClassicFrame.DrawThreeFramePillButton(
                sb, _refreshBtnRect, "刷新", _hoverRefresh, false,
                fontSize: 12f, alpha: Alpha, useSmall: true);

            // Category tabs
            for (int i = 0; i < s_categories.Length; i++)
            {
                bool active = s_categories[i].Cat == _activeCategory;
                S6ClassicFrame.DrawTabButton(sb, _tabRects[i], s_categories[i].Label, active, _hoverTabIndex == i, Alpha);
            }

            // Item rows
            int listTop = _tabRects[0].Bottom + 8;
            const int rowH = 68;
            const int rowGap = 6;
            int listW = r.Width - padX * 2;
            int startIdx = _pageIndex * ItemsPerPage;
            int visibleCount = Math.Min(ItemsPerPage, Math.Max(0, _filteredItems.Count - startIdx));

            for (int i = 0; i < visibleCount; i++)
            {
                ShopCatalogItem item = _filteredItems[startIdx + i];
                Rectangle cRect = new(r.X + padX, listTop + i * (rowH + rowGap), listW, rowH);
                bool affordable = XShopState.Points >= item.Price;

                S6ClassicFrame.DrawTableBox(sb, cRect, Alpha, 0.56f);

                // Item icon slot
                Rectangle slotRect = new(cRect.X + 10, cRect.Y + 11, 46, 46);
                S6ClassicFrame.DrawItemBoxCell(sb, slotRect, Alpha);
                DrawCatalogItemIcon(sb, pixel, item, slotRect);

                // Badge
                Rectangle badgeRect = new(slotRect.Right + 10, cRect.Y + 10, 42, 18);
                Color badgeBg = item.Badge is "30天" or "超值" or "永久"
                    ? new Color(156, 62, 32)
                    : item.Badge is "7天" or "推荐"
                        ? new Color(142, 102, 24)
                        : new Color(42, 88, 134);
                sb.Draw(pixel, badgeRect, badgeBg * Alpha);
                UiDrawHelper.DrawBorder(sb, badgeRect, new Color(210, 180, 110) * (0.7f * Alpha));
                DrawCenteredText(sb, item.Badge, badgeRect, 0.32f, Color.White);

                DrawTextShadow(sb, item.Title, new Vector2(badgeRect.Right + 8, cRect.Y + 9), 0.42f, new Color(255, 238, 194));
                DrawTextShadow(sb, item.Subtitle, new Vector2(slotRect.Right + 10, cRect.Y + 37), 0.34f, new Color(196, 200, 212));

                // Price & Buy button
                string priceLabel = $"{item.Price} 积分";
                Vector2 priceSz = _font.MeasureString(priceLabel) * 0.42f;
                DrawTextShadow(sb, priceLabel,
                    new Vector2(_buyBtnRects[i].X - priceSz.X - 10, cRect.Y + (rowH - priceSz.Y) * 0.5f),
                    0.42f, affordable ? new Color(255, 216, 96) : new Color(235, 128, 118));

                S6ClassicFrame.DrawThreeFramePillButton(
                    sb, _buyBtnRects[i], "购买", _hoverBuyIndex == i, false,
                    selected: false, disabled: !affordable, fontSize: 12.5f, alpha: Alpha, useSmall: true);
            }

            // Pagination
            int totalPages = Math.Max(1, (_filteredItems.Count + ItemsPerPage - 1) / ItemsPerPage);
            S6ClassicFrame.DrawThreeFramePillButton(
                sb, _prevPageBtnRect, "上一页", _hoverPrevPage, false,
                disabled: _pageIndex <= 0, fontSize: 12f, alpha: Alpha, useSmall: true);
            S6ClassicFrame.DrawThreeFramePillButton(
                sb, _nextPageBtnRect, "下一页", _hoverNextPage, false,
                disabled: _pageIndex >= totalPages - 1, fontSize: 12f, alpha: Alpha, useSmall: true);

            string pageText = $"第 {_pageIndex + 1} / {totalPages} 页";
            Rectangle pageCenter = new(_prevPageBtnRect.Right, _prevPageBtnRect.Y, _nextPageBtnRect.X - _prevPageBtnRect.Right, _prevPageBtnRect.Height);
            DrawCenteredText(sb, pageText, pageCenter, 0.38f, new Color(235, 224, 192));

            // Recent notice or footer rule
            var (noticeText, noticeOk, recent) = XShopState.GetRecentNotice();
            if (recent)
            {
                DrawTextShadow(sb, noticeText, new Vector2(r.X + padX, r.Bottom - 24), 0.35f,
                    noticeOk ? new Color(120, 245, 165) : new Color(255, 145, 125));
            }
            else
            {
                DrawTextShadow(sb, "提示：道具购买后直接发放至背包 · 离线挂机卡可叠加续费",
                    new Vector2(r.X + padX, r.Bottom - 24), 0.33f, new Color(180, 174, 158));
            }
        }

        private void DrawCatalogItemIcon(SpriteBatch sb, Texture2D pixel, ShopCatalogItem entry, Rectangle slotRect)
        {
            if (entry.Group == 0)
            {
                // Offline leveling card icon
                Rectangle inner = new(slotRect.X + 7, slotRect.Y + 9, slotRect.Width - 14, slotRect.Height - 18);
                UiDrawHelper.DrawVerticalGradient(sb, inner, new Color(184, 134, 42), new Color(102, 68, 16));
                UiDrawHelper.DrawBorder(sb, inner, new Color(255, 226, 136));
                DrawCenteredText(sb, "挂机", inner, 0.32f, Color.White);
                return;
            }

            if (!_previewItems.TryGetValue(entry.PackageId, out var invItem))
            {
                var def = ItemDatabase.GetItemDefinition(entry.Group, entry.Number);
                if (def != null)
                {
                    invItem = new InventoryItem(def, Point.Zero);
                }
                _previewItems[entry.PackageId] = invItem;
            }

            if (invItem?.Definition == null)
                return;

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
                tex = BmdPreviewRenderer.GetPreview(invItem, 38, 38);
            }

            if (tex != null && !tex.IsDisposed)
            {
                Rectangle dest = new(slotRect.X + 4, slotRect.Y + 4, slotRect.Width - 8, slotRect.Height - 8);
                sb.Draw(tex, dest, Color.White * Alpha);
            }
        }

        private void DrawTextShadow(SpriteBatch sb, string text, Vector2 pos, float scale, Color color)
        {
            sb.DrawString(_font, text, pos + Vector2.One, Color.Black * 0.85f, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            sb.DrawString(_font, text, pos, color, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        }

        private void DrawCenteredText(SpriteBatch sb, string text, Rectangle rect, float scale, Color color)
        {
            Vector2 sz = _font.MeasureString(text) * scale;
            Vector2 pos = new(rect.X + (rect.Width - sz.X) * 0.5f, rect.Y + (rect.Height - sz.Y) * 0.5f);
            DrawTextShadow(sb, text, pos, scale, color);
        }
    }
}
