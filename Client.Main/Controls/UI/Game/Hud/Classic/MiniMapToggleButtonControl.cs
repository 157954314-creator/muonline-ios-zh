using System;
using System.Threading.Tasks;
using Client.Main.Controllers;
using Client.Main.Controls.UI.Common;
using Client.Main.Controls.UI.Game.Common;
using Client.Main.Controls.UI.Game.Map;
using Client.Main.Controls.UI.Ornate;
using Client.Main.Graphics;
using Client.Main.Models;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace Client.Main.Controls.UI.Game.Hud
{
    /// <summary>
    /// Compact dark-fantasy MiniMap toggle button in the top-right corner so mobile and
    /// mouse-only players can open/close the Tab radar map with one tap.
    /// </summary>
    public sealed class MiniMapToggleButtonControl : UIControl
    {
        private readonly MiniMapControl _miniMap;
        private static bool IsMobile => OperatingSystem.IsAndroid() || OperatingSystem.IsIOS();
        internal const int MobileBtnSize = 58;
        internal const int MobileTopY = 20;
        private static int BtnWidth => IsMobile ? MobileBtnSize : 48;
        private static int BtnHeight => IsMobile ? MobileBtnSize : 48;
        private static readonly string[] OrnatePreload = { "Emblems/hud_map" };
        private bool _pressed;
        private bool _hovered;

        public MiniMapToggleButtonControl(MiniMapControl miniMap)
        {
            _miniMap = miniMap;
            Interactive = true;
            AutoViewSize = false;
            ViewSize = new Point(BtnWidth, BtnHeight);
            ControlSize = ViewSize;
            Reposition();
        }

        public override async Task Load()
        {
            await base.Load();
            await S6ClassicFrame.EnsureLoadedAsync();
            await OrnateAssets.PreloadAsync(OrnatePreload);
        }

        private void Reposition()
        {
            bool classic = UiThemeManager.CurrentId == UiThemeId.Season6;
            int safeRight = UiScaler.SafeInsetRight;
            X = classic
                ? Math.Max(12, UiScaler.VirtualSize.X - safeRight - 248)
                : Math.Max(12, UiScaler.VirtualSize.X - safeRight - BtnWidth - 14);
            Y = IsMobile ? MobileTopY : 26;
        }

        protected override void OnScreenSizeChanged()
        {
            base.OnScreenSizeChanged();
            Reposition();
        }

        protected override void OnThemeChanged(UiThemeChangedEventArgs e)
        {
            base.OnThemeChanged(e);
            Reposition();
        }

        public override void Update(GameTime gameTime)
        {
            base.Update(gameTime);
            if (!Visible || _miniMap == null || Scene == null)
                return;

            var mouse = MuGame.Instance.UiMouseState;
            var prev = MuGame.Instance.PrevUiMouseState;
            bool down = mouse.LeftButton == ButtonState.Pressed;
            bool prevDown = prev.LeftButton == ButtonState.Pressed;
            bool inside = DisplayRectangle.Contains(mouse.Position);
            // BaseScene already sets IsMouseInputConsumedThisFrame=true whenever any UI control
            // (including this button) is pressed, so only check that THIS button is the topmost
            // interactive control under the pointer (blocked automatically whenever Inventory covers it).
            bool isTopmost = ReferenceEquals(Scene.MouseControl, this);
            _hovered = inside && isTopmost;

            if (inside && isTopmost && down && !prevDown)
            {
                _pressed = true;
                Scene.SetMouseInputConsumed();
            }
            else if (_pressed)
            {
                Scene.SetMouseInputConsumed();
                if (!down)
                {
                    _pressed = false;
                    if (inside)
                    {
                        SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                        if (_miniMap.Visible)
                            _miniMap.Hide();
                        else
                            _miniMap.Show();
                    }
                }
            }
        }

        public override void Draw(GameTime gameTime)
        {
            if (!Visible || Status != GameControlStatus.Ready)
                return;

            SpriteBatch sb = GraphicsManager.Instance?.Sprite;
            Texture2D pixel = GraphicsManager.Instance?.Pixel;
            if (sb == null || pixel == null)
                return;

            bool active = _miniMap?.Visible == true;
            Rectangle rect = DisplayRectangle;
            Rectangle drawRect = _pressed
                ? new Rectangle(rect.X, rect.Y + 1, rect.Width, rect.Height)
                : rect;

            Texture2D mapEmblem = OrnateAssets.Emblem("hud_map");
            if (mapEmblem != null && !mapEmblem.IsDisposed)
            {
                Color tint = _pressed
                    ? new Color(205, 194, 178)
                    : active || _hovered
                        ? Color.White
                        : new Color(234, 226, 212);
                sb.Draw(mapEmblem, drawRect, tint * Alpha);

                if (active)
                {
                    var dot = new Rectangle(drawRect.Right - 7, drawRect.Y + 3, 5, 5);
                    sb.Draw(pixel, new Rectangle(dot.X - 1, dot.Y - 1, 7, 7), Color.Black * (0.65f * Alpha));
                    sb.Draw(pixel, dot, new Color(255, 216, 108) * Alpha);
                }
            }
            else
            {
                Color bg = active ? new Color(54, 44, 28, 236) : new Color(28, 24, 20, 232);
                Color border = active || _pressed
                    ? new Color(246, 204, 104)
                    : new Color(156, 122, 68, 225);
                UiDrawHelper.DrawPanel(sb, drawRect, bg, border, new Color(10, 10, 12, 240), border * 0.55f);
            }

            // Soft borderless dark-shadow micro-caption at lower rim matching top HUD medallions
            string label = Localization.Loc.IsChinese ? "地图" : "Map";
            int capW = IsMobile ? 44 : 36;
            int capH = IsMobile ? 15 : 13;
            var caption = new Rectangle(drawRect.Center.X - capW / 2, drawRect.Bottom - (capH - 1), capW, capH);
            int halfCap = caption.Width / 2;
            Color capMid = new Color(6, 5, 4, 185) * Alpha;
            Color capEdge = new Color(6, 5, 4, 0);
            UiDrawHelper.DrawHorizontalGradient(sb, new Rectangle(caption.X, caption.Y + 1, halfCap, caption.Height - 1), capEdge, capMid, 8);
            UiDrawHelper.DrawHorizontalGradient(sb, new Rectangle(caption.X + halfCap, caption.Y + 1, halfCap, caption.Height - 1), capMid, capEdge, 8);
            OrnateDraw.TextCentered(sb, label, new Rectangle(caption.X, caption.Y - 1, caption.Width, caption.Height + 1),
                IsMobile ? 11f : 9.5f, active ? new Color(255, 242, 184) : new Color(238, 226, 198), Alpha, bold: active);

            base.Draw(gameTime);
        }
    }
}
