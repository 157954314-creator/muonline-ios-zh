using System;
using Client.Main.Controllers;
using Client.Main.Controls.UI.Common;
using Client.Main.Controls.UI.Game.Common;
using Client.Main.Graphics;
using Client.Main.Models;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace Client.Main.Controls.UI.Game.Hud
{
    /// <summary>
    /// High-visibility golden Map Warp ("地图传送") button docked next to the MiniMap button
    /// so mobile players can spot and tap teleport immediately without hunting for tiny text.
    /// </summary>
    public sealed class WarpToggleButtonControl : UIControl
    {
        private readonly MoveCommandWindow _moveWindow;
        private readonly bool _isMobile;
        private bool _pressed;

        private int BtnWidth => _isMobile ? 104 : 88;
        private int BtnHeight => _isMobile ? 38 : 32;

        public WarpToggleButtonControl(MoveCommandWindow moveWindow)
        {
            _moveWindow = moveWindow;
            _isMobile = OperatingSystem.IsAndroid() || OperatingSystem.IsIOS();
            Interactive = true;
            AutoViewSize = false;
            ViewSize = new Point(BtnWidth, BtnHeight);
            ControlSize = ViewSize;
            Reposition();
        }

        private void Reposition()
        {
            bool classic = UiThemeManager.CurrentId == UiThemeId.Season6;
            const int miniMapWidth = 76;
            const int gap = 10;
            int miniMapX = classic
                ? Math.Max(12, UiScaler.VirtualSize.X - 248)
                : Math.Max(12, UiScaler.VirtualSize.X - miniMapWidth - 14);
            int miniMapY = classic ? 12 : 44;

            X = Math.Max(12, miniMapX - BtnWidth - gap);
            // Vertically center with the 32px MiniMap button
            Y = Math.Max(6, miniMapY - (BtnHeight - 32) / 2);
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
            if (!Visible || _moveWindow == null || Scene == null)
                return;

            var mouse = MuGame.Instance.UiMouseState;
            var prev = MuGame.Instance.PrevUiMouseState;
            bool down = mouse.LeftButton == ButtonState.Pressed;
            bool prevDown = prev.LeftButton == ButtonState.Pressed;
            bool inside = DisplayRectangle.Contains(mouse.Position);

            if (inside && down && !prevDown)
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
                        _moveWindow.ToggleVisibility();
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

            bool active = _moveWindow?.Visible == true;
            Rectangle rect = DisplayRectangle;

            // High-contrast dark-fantasy gold pill: unmistakably clickable on mobile screens.
            Color topGrad = _pressed
                ? new Color(214, 152, 42, 248)
                : active
                    ? new Color(224, 166, 52, 245)
                    : _isMobile
                        ? new Color(188, 128, 28, 242)
                        : new Color(148, 102, 24, 232);
            Color botGrad = _pressed
                ? new Color(138, 86, 16, 248)
                : active
                    ? new Color(148, 96, 20, 245)
                    : _isMobile
                        ? new Color(112, 66, 12, 242)
                        : new Color(84, 52, 12, 232);

            Color borderOuter = new Color(36, 20, 6, 245);
            Color borderGold = active || _pressed
                ? new Color(255, 240, 164)
                : new Color(255, 214, 96);

            // Soft golden outer glow on mobile or when active
            if (_isMobile || active)
            {
                Rectangle glowRect = new(rect.X - 2, rect.Y - 2, rect.Width + 4, rect.Height + 4);
                sb.Draw(pixel, glowRect, new Color(255, 198, 64, active ? 95 : 58));
            }

            // Outer frame + warm gold vertical gradient body
            sb.Draw(pixel, rect, borderOuter);
            Rectangle inner = new(rect.X + 2, rect.Y + 2, Math.Max(1, rect.Width - 4), Math.Max(1, rect.Height - 4));
            UiDrawHelper.DrawVerticalGradient(sb, inner, topGrad, botGrad);

            // Bright top specular highlight
            sb.Draw(pixel, new Rectangle(inner.X, inner.Y, inner.Width, 2), new Color(255, 246, 198, 175));

            // Crisp gold inner border
            UiDrawHelper.DrawBorder(sb, new Rectangle(rect.X + 1, rect.Y + 1, rect.Width - 2, rect.Height - 2), borderGold, 2);

            string label = Localization.Loc.IsChinese ? "地图传送" : "Warp";
            float fontSize = _isMobile ? 15f : 13.5f;
            SpriteFont font = GraphicsManager.GetUiFont(fontSize, out float scale) ?? GraphicsManager.Instance?.Font;
            if (font != null)
            {
                Vector2 sz = font.MeasureString(label) * scale;
                float textY = rect.Y + (rect.Height - sz.Y) * 0.5f + (_pressed ? 1f : 0f);
                Vector2 pos = new(rect.X + (rect.Width - sz.X) * 0.5f, textY);
                // Strong dark outline/shadow for crisp readability over gold fill
                sb.DrawString(font, label, pos + new Vector2(1.5f, 1.5f), new Color(26, 14, 4, 235), 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
                sb.DrawString(font, label, pos + new Vector2(-1f, 0f), new Color(26, 14, 4, 160), 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
                sb.DrawString(font, label, pos, Color.White, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            }

            base.Draw(gameTime);
        }
    }
}
