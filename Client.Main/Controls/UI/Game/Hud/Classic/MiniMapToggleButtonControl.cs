using System;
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

        public MiniMapToggleButtonControl(MiniMapControl miniMap)
        {
            _miniMap = miniMap;
            Interactive = true;
            AutoViewSize = false;
            ViewSize = new Point(BtnWidth, BtnHeight);
            ControlSize = ViewSize;
            Reposition();
        }

        private void Reposition()
        {
            bool classic = UiThemeManager.CurrentId == UiThemeId.Season6;
            int safeRight = UiScaler.SafeInsetRight;
            X = classic
                ? Math.Max(12, UiScaler.VirtualSize.X - safeRight - 248)
                : Math.Max(12, UiScaler.VirtualSize.X - safeRight - BtnWidth - 14);
            Y = classic ? 12 : 44;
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
            Color bg = _pressed
                ? new Color(46, 36, 18, 240)
                : active
                    ? new Color(36, 28, 16, 232)
                    : new Color(16, 18, 26, 212);
            Color border = active || _pressed
                ? new Color(242, 198, 88)
                : new Color(175, 138, 62, 220);

            UiDrawHelper.DrawPanel(sb, rect, bg, border, new Color(10, 12, 18, 235), border * 0.55f,
                withGlow: active, glowColor: ModernHudTheme.AccentGlow * 0.4f);

            string label = Localization.Loc.IsChinese ? "小地图" : "Map";
            SpriteFont font = GraphicsManager.GetUiFont(13f, out float scale) ?? GraphicsManager.Instance?.Font;
            if (font != null)
            {
                Vector2 sz = font.MeasureString(label) * scale;
                Vector2 pos = new(rect.X + (rect.Width - sz.X) * 0.5f, rect.Y + (rect.Height - sz.Y) * 0.5f);
                sb.DrawString(font, label, pos + new Vector2(1f, 1f), Color.Black * 0.85f, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
                sb.DrawString(font, label, pos, active ? new Color(255, 236, 168) : new Color(235, 226, 200), 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            }

            base.Draw(gameTime);
        }
    }
}
