using System;
using System.Threading.Tasks;
using Client.Main.Controllers;
using Client.Main.Controls.UI.Common;
using Client.Main.Controls.UI.Game.Common;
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
    /// In-game X-Shop ("X店 · 积分商城") window for purchasing timed Offline Leveling Cards
    /// (1d = 10 pts / 7d = 50 pts / 30d = 180 pts) and launching server-side /offlevel.
    /// </summary>
    public sealed class XShopWindow : UIControl
    {
        private sealed record ShopCard(int PackageId, string Title, string Subtitle, int Price, string Badge);

        private static readonly ShopCard[] s_cards =
        {
            new(1, "离线挂机卡（1天）", "24小时内无限次服务端离线内挂打怪拾取", 10, "体验"),
            new(2, "离线挂机卡（7天）", "168小时超值周卡 · 可叠加续费", 50, "推荐"),
            new(3, "离线挂机卡（30天）", "720小时畅玩月卡 · 折合每天仅6积分", 180, "超值"),
        };

        private readonly MuHelperController _muHelper;
        private SpriteFont _font;

        private const int WinW = 520;
        private const int WinH = 420;
        private const int HeaderH = 42;

        private Rectangle _closeBtnRect;
        private Rectangle _refreshBtnRect;
        private Rectangle _startOffLevelBtnRect;
        private readonly Rectangle[] _buyBtnRects = new Rectangle[3];

        private bool _hoverClose;
        private bool _hoverRefresh;
        private bool _hoverStartOffLevel;
        private int _hoverBuyIndex = -1;

        private bool _isDragging;
        private Point _dragOffset;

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
            Visible = true;
            BringToFront();
            RequestSyncFromServer();
        }

        public void Hide()
        {
            Visible = false;
            _isDragging = false;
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
            _closeBtnRect = new Rectangle(r.Right - 36, r.Y + 8, 28, 26);

            int cardX = r.X + 18;
            int cardW = r.Width - 36;
            int cardY = r.Y + HeaderH + 62;
            const int cardH = 68;
            const int cardGap = 10;

            for (int i = 0; i < s_cards.Length; i++)
            {
                int y = cardY + i * (cardH + cardGap);
                _buyBtnRects[i] = new Rectangle(cardX + cardW - 96, y + 17, 84, 34);
            }

            int footerY = r.Bottom - 68;
            _startOffLevelBtnRect = new Rectangle(r.X + 18, footerY, r.Width - 134, 38);
            _refreshBtnRect = new Rectangle(_startOffLevelBtnRect.Right + 10, footerY, 88, 38);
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
            _hoverBuyIndex = -1;
            if (overWin)
            {
                for (int i = 0; i < _buyBtnRects.Length; i++)
                {
                    if (_buyBtnRects[i].Contains(pos))
                    {
                        _hoverBuyIndex = i;
                        break;
                    }
                }
            }

            Rectangle headerRect = new(DisplayRectangle.X, DisplayRectangle.Y, DisplayRectangle.Width - 42, HeaderH);
            if (leftPressed && headerRect.Contains(pos) && !OperatingSystem.IsAndroid() && !OperatingSystem.IsIOS())
            {
                _isDragging = true;
                _dragOffset = new Point(pos.X - X, pos.Y - Y);
                Align = ControlAlign.None;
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
                if (_hoverBuyIndex >= 0)
                {
                    SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                    PromptBuyPackage(s_cards[_hoverBuyIndex]);
                    return;
                }
            }
            else if (overWin && (leftDown || leftReleased))
            {
                Scene?.SetMouseInputConsumed();
            }
        }

        private void PromptBuyPackage(ShopCard card)
        {
            RequestDialog.Show(
                $"确认消耗 {card.Price} 积分购买「{card.Title}」？\n（当前积分：{XShopState.Points}，已开通时将自动叠加时长）",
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
                            await net.SendPublicChatMessageAsync($"/xshop buy {card.PackageId} {devId}");
                        }
                        catch
                        {
                            // Ignore transient send errors.
                        }
                    });
                },
                acceptText: $"确认支付 {card.Price} 积分",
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

            // Outer frame & dark obsidian gradient
            UiDrawHelper.DrawVerticalGradient(sb, r, new Color(22, 24, 34, 246), new Color(11, 13, 20, 250), 12);
            UiDrawHelper.DrawBorder(sb, r, OrnateStyle.Gold * 0.9f, 2);

            // Header bar
            Rectangle header = new(r.X + 2, r.Y + 2, r.Width - 4, HeaderH);
            UiDrawHelper.DrawVerticalGradient(sb, header, new Color(46, 36, 20, 240), new Color(24, 19, 12, 245), 8);
            sb.Draw(pixel, new Rectangle(r.X + 2, header.Bottom, r.Width - 4, 1), OrnateStyle.Gold * 0.65f);
            DrawTextShadow(sb, "X店 · 积分商城（离线挂机专区）", new Vector2(r.X + 16, r.Y + 11), 0.50f, new Color(255, 226, 148));

            // Close button
            DrawButton(sb, pixel, _closeBtnRect, "X", _hoverClose,
                new Color(120, 38, 38, 235), new Color(72, 20, 20, 245), new Color(235, 130, 120), Color.White, 0.44f);

            // Account status bar
            Rectangle statusBar = new(r.X + 18, r.Y + HeaderH + 10, r.Width - 36, 42);
            UiDrawHelper.DrawVerticalGradient(sb, statusBar, new Color(28, 32, 46, 235), new Color(18, 21, 32, 240), 6);
            UiDrawHelper.DrawBorder(sb, statusBar, new Color(110, 125, 160, 150));

            string ptsText = XShopState.HasSynced ? $"积分：{XShopState.Points}" : "积分：同步中...";
            string cardText = $"离线卡：{XShopState.FormatRemainingDuration()}";
            string devText = $"本机挂机：{XShopState.DeviceUsed}/{XShopState.DeviceLimit}";

            DrawTextShadow(sb, ptsText, new Vector2(statusBar.X + 12, statusBar.Y + 11), 0.44f, new Color(255, 216, 102));
            DrawTextShadow(sb, cardText, new Vector2(statusBar.X + 150, statusBar.Y + 11), 0.44f,
                XShopState.IsOffLevelActive ? new Color(110, 242, 154) : new Color(195, 200, 212));
            DrawTextShadow(sb, devText, new Vector2(statusBar.Right - 132, statusBar.Y + 11), 0.44f,
                XShopState.DeviceUsed >= XShopState.DeviceLimit ? new Color(255, 130, 115) : new Color(150, 215, 255));

            // 3 Product cards
            int cardX = r.X + 18;
            int cardW = r.Width - 36;
            int cardY = r.Y + HeaderH + 62;
            const int cardH = 68;
            const int cardGap = 10;

            for (int i = 0; i < s_cards.Length; i++)
            {
                ShopCard card = s_cards[i];
                Rectangle cRect = new(cardX, cardY + i * (cardH + cardGap), cardW, cardH);
                bool affordable = XShopState.Points >= card.Price;
                UiDrawHelper.DrawVerticalGradient(sb, cRect, new Color(30, 34, 48, 238), new Color(18, 21, 32, 245), 8);
                UiDrawHelper.DrawBorder(sb, cRect, i == 1 ? OrnateStyle.Gold * 0.85f : new Color(96, 108, 136, 180));

                // Small badge
                Rectangle badgeRect = new(cRect.X + 12, cRect.Y + 12, 42, 20);
                Color badgeBg = i == 2 ? new Color(168, 62, 34) : (i == 1 ? new Color(156, 112, 26) : new Color(46, 98, 146));
                sb.Draw(pixel, badgeRect, badgeBg);
                UiDrawHelper.DrawBorder(sb, badgeRect, Color.White * 0.4f);
                DrawCenteredText(sb, card.Badge, badgeRect, 0.34f, Color.White);

                DrawTextShadow(sb, card.Title, new Vector2(badgeRect.Right + 8, cRect.Y + 10), 0.46f, new Color(255, 242, 206));
                DrawTextShadow(sb, card.Subtitle, new Vector2(cRect.X + 12, cRect.Y + 40), 0.36f, new Color(184, 192, 210));

                // Price label to the left of Buy button
                string priceLabel = $"{card.Price} 积分";
                Vector2 priceSz = _font.MeasureString(priceLabel) * 0.46f;
                DrawTextShadow(sb, priceLabel,
                    new Vector2(_buyBtnRects[i].X - priceSz.X - 12, cRect.Y + (cardH - priceSz.Y) * 0.5f),
                    0.46f, affordable ? new Color(255, 216, 96) : new Color(235, 128, 118));

                DrawButton(sb, pixel, _buyBtnRects[i], "购买", _hoverBuyIndex == i,
                    affordable ? new Color(34, 124, 72, 245) : new Color(76, 62, 52, 220),
                    affordable ? new Color(18, 76, 44, 250) : new Color(48, 40, 34, 230),
                    affordable ? new Color(120, 240, 165) : new Color(160, 140, 120),
                    Color.White, 0.44f);
            }

            // Recent status notice banner (if any)
            var (noticeText, noticeOk, recent) = XShopState.GetRecentNotice();
            if (recent)
            {
                DrawTextShadow(sb, noticeText, new Vector2(r.X + 18, r.Bottom - 92), 0.37f,
                    noticeOk ? new Color(120, 245, 165) : new Color(255, 145, 125));
            }

            // Bottom action buttons
            DrawButton(sb, pixel, _startOffLevelBtnRect, "立即开启离线挂机（需先开启内挂）", _hoverStartOffLevel,
                new Color(32, 102, 168, 245), new Color(18, 58, 104, 250),
                new Color(126, 206, 255), Color.White, 0.44f);

            DrawButton(sb, pixel, _refreshBtnRect, "刷新", _hoverRefresh,
                new Color(62, 54, 38, 240), new Color(34, 28, 18, 245),
                OrnateStyle.Gold * 0.85f, new Color(252, 228, 164), 0.42f);

            // Footer rule reminder
            DrawTextShadow(sb, "规则：每台手机最多同时挂 3 个不同账号 · 重登自动接管 · 积分仅限充值/官方发放",
                new Vector2(r.X + 18, r.Bottom - 23), 0.33f, new Color(166, 174, 192));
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

        private void DrawButton(SpriteBatch sb, Texture2D pixel, Rectangle rect, string label, bool hover,
            Color top, Color bot, Color border, Color textCol, float scale)
        {
            Color t = hover ? Color.Lerp(top, Color.White, 0.16f) : top;
            Color b = hover ? Color.Lerp(bot, Color.White, 0.12f) : bot;
            UiDrawHelper.DrawVerticalGradient(sb, rect, t, b, 6);
            UiDrawHelper.DrawBorder(sb, rect, hover ? Color.White : border);
            DrawCenteredText(sb, label, rect, scale, textCol);
        }
    }
}
