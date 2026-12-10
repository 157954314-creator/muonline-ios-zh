using System;
using System.Threading.Tasks;
using Client.Main.Controllers;
using Client.Main.Controls.UI.Common;
using Client.Main.Controls.UI.Game.Common;
using Client.Main.Controls.UI.Game.Map;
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
        private const int BtnWidth = 76;
        private const int BtnHeight = 32;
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
        }

        private void Reposition()
        {
            bool classic = UiThemeManager.CurrentId == UiThemeId.Season6;
            int safeRight = UiScaler.SafeInsetRight;
            X = classic
                ? Math.Max(12, UiScaler.VirtualSize.X - safeRight - 248)
                : Math.Max(12, UiScaler.VirtualSize.X - safeRight - BtnWidth - 14);
            Y = classic ? 26 : 68;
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

            // Grounded drop shadow + authentic S6 carved stone plaque matching the top HUD bar
            sb.Draw(pixel, new Rectangle(rect.X + 2, rect.Y + 3, rect.Width, rect.Height),
                Color.Black * (0.42f * Alpha));

            var stoneBtnTex = S6ClassicFrame.BtnSmallPill;
            if (stoneBtnTex != null && !stoneBtnTex.IsDisposed)
            {
                int frame = _pressed ? 2 : (_hovered ? 1 : 0);
                var src = new Rectangle(0, frame * S6ClassicFrame.SmallPillH, S6ClassicFrame.SmallPillW, S6ClassicFrame.SmallPillH);
                Color tint = active
                    ? new Color(255, 232, 174)
                    : _hovered
                        ? new Color(246, 236, 212)
                        : new Color(224, 218, 206);
                sb.Draw(stoneBtnTex, drawRect, src, tint * Alpha);

                Color rim = active
                    ? new Color(246, 204, 104) * (0.92f * Alpha)
                    : (_hovered ? new Color(218, 184, 114) * (0.85f * Alpha) : new Color(138, 126, 102) * (0.72f * Alpha));
                UiDrawHelper.DrawBorder(sb, drawRect, rim, 1);

                if (active)
                {
                    var dotRect = new Rectangle(drawRect.Right - 7, drawRect.Y + 4, 4, 4);
                    sb.Draw(pixel, new Rectangle(dotRect.X - 1, dotRect.Y - 1, 6, 6), Color.Black * (0.55f * Alpha));
                    sb.Draw(pixel, dotRect, new Color(255, 216, 108) * Alpha);
                }
            }
            else
            {
                Color bg = active ? new Color(54, 44, 28, 236) : new Color(28, 26, 28, 232);
                Color border = active || _pressed
                    ? new Color(246, 204, 104)
                    : new Color(148, 134, 104, 225);
                UiDrawHelper.DrawPanel(sb, drawRect, bg, border, new Color(10, 10, 12, 240), border * 0.55f);
            }

            string label = Localization.Loc.IsChinese ? "小地图" : "Map";
            SpriteFont font = GraphicsManager.GetUiFont(13f, out float scale) ?? GraphicsManager.Instance?.Font;
            if (font != null)
            {
                Vector2 sz = font.MeasureString(label) * scale;
                Vector2 pos = new(drawRect.X + (drawRect.Width - sz.X) * 0.5f, drawRect.Y + (drawRect.Height - sz.Y) * 0.5f);
                sb.DrawString(font, label, pos + new Vector2(1f, 1f), Color.Black * (0.88f * Alpha), 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
                sb.DrawString(font, label, pos, (active ? new Color(255, 244, 198) : new Color(234, 228, 214)) * Alpha, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            }

            base.Draw(gameTime);
        }
    }
}
