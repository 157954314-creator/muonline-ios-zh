using System;
using Client.Main.Controllers;
using Client.Main.Controls.UI.Game.PauseMenu.Settings;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Microsoft.Xna.Framework.Input.Touch;

namespace Client.Main.Controls.UI.Game.Hud
{
    /// <summary>
    /// Full-screen interactive drag-and-drop customizer for mobile controls (inspired by 王者荣耀 -> 自定义布局).
    /// Allows players to directly drag the Left Virtual Joystick and Right Skill Cluster on a live alignment grid,
    /// switch skill presets (王者四键 / 王者三键 / 经典七键), adjust scale &amp; opacity, reset defaults, and save.
    /// </summary>
    public sealed class MobileHudLayoutEditorControl : UIControl
    {
        private readonly VirtualJoystickControl _joystick;
        private readonly TouchActionButtonsControl _touchActions;

        private int _selectedZone = 1; // 0 = Left Joystick, 1 = Right Skill Cluster
        private int _draggingZone = -1;
        private int _draggingSlider = -1; // 0 = Scale slider, 1 = Opacity slider
        private Vector2 _dragStartPos;
        private float _dragStartOffsetX;
        private float _dragStartOffsetY;
        private bool _prevPointerDown;

        private Rectangle _panelRect;
        private readonly Rectangle[] _modeBtnRects = new Rectangle[3];
        private Rectangle _selectLeftBtnRect;
        private Rectangle _selectRightBtnRect;
        private Rectangle _scaleTrackRect;
        private Rectangle _opacityTrackRect;
        private Rectangle _resetBtnRect;
        private Rectangle _saveExitBtnRect;

        public MobileHudLayoutEditorControl(VirtualJoystickControl joystick, TouchActionButtonsControl touchActions)
        {
            _joystick = joystick;
            _touchActions = touchActions;
            Visible = false;
            Interactive = true;
            AutoViewSize = false;
            SyncBounds();
        }

        protected override void OnScreenSizeChanged()
        {
            base.OnScreenSizeChanged();
            SyncBounds();
        }

        private void SyncBounds()
        {
            X = 0;
            Y = 0;
            ControlSize = UiScaler.VirtualSize;
            ViewSize = UiScaler.VirtualSize;

            int pw = 500;
            int ph = 204;
            int px = Math.Max(16, (UiScaler.VirtualSize.X - pw) / 2);
            int py = 18;
            _panelRect = new Rectangle(px, py, pw, ph);

            int modeY = py + 40;
            int modeW = 108;
            int modeGap = 10;
            int modeStartX = px + 132;
            for (int i = 0; i < 3; i++)
                _modeBtnRects[i] = new Rectangle(modeStartX + i * (modeW + modeGap), modeY, modeW, 28);

            int row2Y = py + 78;
            _selectLeftBtnRect = new Rectangle(px + 18, row2Y, 74, 24);
            _selectRightBtnRect = new Rectangle(px + 96, row2Y, 74, 24);
            _scaleTrackRect = new Rectangle(px + 184, row2Y + 6, 236, 12);

            int row3Y = py + 114;
            _opacityTrackRect = new Rectangle(px + 184, row3Y + 6, 236, 12);

            int btnY = py + 152;
            _resetBtnRect = new Rectangle(px + 116, btnY, 124, 36);
            _saveExitBtnRect = new Rectangle(px + 260, btnY, 144, 36);
        }

        public void Open()
        {
            SyncBounds();
            _draggingZone = -1;
            _draggingSlider = -1;
            _prevPointerDown = true; // consume initial click from menu so it doesn't immediately trigger
            Visible = true;
            BringToFront();
        }

        public void CloseAndSave()
        {
            SettingsPersistence.Save();
            _draggingZone = -1;
            _draggingSlider = -1;
            Visible = false;
        }

        private static bool CapturePrimaryPointer(out Vector2 virtualPos)
        {
            var touches = MuGame.Instance.Touch;
            for (int i = 0; i < touches.Count; i++)
            {
                var t = touches[i];
                if (t.State == TouchLocationState.Pressed || t.State == TouchLocationState.Moved)
                {
                    virtualPos = MuGame.Instance.ConvertTouchToVirtual(t.Position).ToVector2();
                    return true;
                }
            }

            var mouse = MuGame.Instance.UiMouseState;
            virtualPos = mouse.Position.ToVector2();
            return mouse.LeftButton == ButtonState.Pressed;
        }

        public override void Update(GameTime gameTime)
        {
            base.Update(gameTime);
            if (!Visible)
                return;

            SyncBounds();
            Scene?.SetMouseInputConsumed();

            if (MuGame.Instance.Keyboard.IsKeyDown(Keys.Escape) && !MuGame.Instance.PrevKeyboard.IsKeyDown(Keys.Escape))
            {
                CloseAndSave();
                return;
            }

            bool down = CapturePrimaryPointer(out Vector2 pos);
            bool justPressed = down && !_prevPointerDown;
            _prevPointerDown = down;

            if (!down)
            {
                _draggingZone = -1;
                _draggingSlider = -1;
                return;
            }

            Point pt = pos.ToPoint();

            if (justPressed)
            {
                // 1. Check control panel interactions first
                if (_panelRect.Contains(pt))
                {
                    for (int i = 0; i < 3; i++)
                    {
                        if (_modeBtnRects[i].Contains(pt))
                        {
                            Constants.MOBILE_SKILL_LAYOUT_MODE = i;
                            _selectedZone = 1;
                            SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                            return;
                        }
                    }

                    if (_selectLeftBtnRect.Contains(pt))
                    {
                        _selectedZone = 0;
                        SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                        return;
                    }
                    if (_selectRightBtnRect.Contains(pt))
                    {
                        _selectedZone = 1;
                        SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                        return;
                    }

                    Rectangle scaleHit = _scaleTrackRect;
                    scaleHit.Inflate(10, 12);
                    if (scaleHit.Contains(pt))
                    {
                        _draggingSlider = 0;
                        ApplySliderAt(0, pos.X);
                        return;
                    }

                    Rectangle opacityHit = _opacityTrackRect;
                    opacityHit.Inflate(10, 12);
                    if (opacityHit.Contains(pt))
                    {
                        _draggingSlider = 1;
                        ApplySliderAt(1, pos.X);
                        return;
                    }

                    if (_resetBtnRect.Contains(pt))
                    {
                        ResetDefaults();
                        SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                        return;
                    }

                    if (_saveExitBtnRect.Contains(pt))
                    {
                        SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                        CloseAndSave();
                        return;
                    }
                    return;
                }

                // 2. Check left joystick vs right skill cluster drag zones
                Rectangle leftBounds = _joystick?.GetBoundsForLayoutEditor() ?? Rectangle.Empty;
                Rectangle rightBounds = _touchActions?.GetClusterBoundsForLayoutEditor() ?? Rectangle.Empty;
                leftBounds.Inflate(18, 18);
                rightBounds.Inflate(18, 18);

                if (rightBounds.Contains(pt))
                {
                    _selectedZone = 1;
                    _draggingZone = 1;
                    _dragStartPos = pos;
                    _dragStartOffsetX = Constants.MOBILE_SKILL_OFFSET_X;
                    _dragStartOffsetY = Constants.MOBILE_SKILL_OFFSET_Y;
                    return;
                }

                if (leftBounds.Contains(pt))
                {
                    _selectedZone = 0;
                    _draggingZone = 0;
                    _dragStartPos = pos;
                    _dragStartOffsetX = Constants.MOBILE_JOYSTICK_OFFSET_X;
                    _dragStartOffsetY = Constants.MOBILE_JOYSTICK_OFFSET_Y;
                    return;
                }
            }

            // Active slider drag
            if (_draggingSlider >= 0)
            {
                ApplySliderAt(_draggingSlider, pos.X);
                return;
            }

            // Active HUD zone drag
            if (_draggingZone == 0)
            {
                Vector2 delta = pos - _dragStartPos;
                Constants.MOBILE_JOYSTICK_OFFSET_X = MathF.Round(MathHelper.Clamp(_dragStartOffsetX + delta.X, -24f, 260f));
                Constants.MOBILE_JOYSTICK_OFFSET_Y = MathF.Round(MathHelper.Clamp(_dragStartOffsetY - delta.Y, -80f, 240f));
            }
            else if (_draggingZone == 1)
            {
                Vector2 delta = pos - _dragStartPos;
                Constants.MOBILE_SKILL_OFFSET_X = MathF.Round(MathHelper.Clamp(_dragStartOffsetX - delta.X, -24f, 260f));
                Constants.MOBILE_SKILL_OFFSET_Y = MathF.Round(MathHelper.Clamp(_dragStartOffsetY - delta.Y, -80f, 240f));
            }
        }

        private void ApplySliderAt(int sliderIndex, float virtualX)
        {
            if (sliderIndex == 0)
            {
                float t = MathHelper.Clamp((virtualX - _scaleTrackRect.X) / Math.Max(1f, _scaleTrackRect.Width), 0f, 1f);
                if (_selectedZone == 0)
                {
                    float pct = MathF.Round((70f + t * 90f) / 5f) * 5f;
                    Constants.MOBILE_JOYSTICK_SCALE = MathHelper.Clamp(pct / 100f, 0.70f, 1.60f);
                }
                else
                {
                    float pct = MathF.Round((70f + t * 80f) / 5f) * 5f;
                    Constants.MOBILE_SKILL_SCALE = MathHelper.Clamp(pct / 100f, 0.70f, 1.50f);
                }
            }
            else if (sliderIndex == 1)
            {
                float t = MathHelper.Clamp((virtualX - _opacityTrackRect.X) / Math.Max(1f, _opacityTrackRect.Width), 0f, 1f);
                float pct = MathF.Round((40f + t * 60f) / 5f) * 5f;
                Constants.MOBILE_CONTROLS_OPACITY = MathHelper.Clamp(pct / 100f, 0.40f, 1.00f);
            }
        }

        private static void ResetDefaults()
        {
            Constants.MOBILE_JOYSTICK_SCALE = 1.0f;
            Constants.MOBILE_JOYSTICK_OFFSET_X = 0f;
            Constants.MOBILE_JOYSTICK_OFFSET_Y = 0f;
            Constants.MOBILE_SKILL_LAYOUT_MODE = 0;
            Constants.MOBILE_SKILL_SCALE = 1.0f;
            Constants.MOBILE_SKILL_OFFSET_X = 0f;
            Constants.MOBILE_SKILL_OFFSET_Y = 0f;
            Constants.MOBILE_CONTROLS_OPACITY = 0.95f;
        }

        public override void Draw(GameTime gameTime)
        {
            if (!Visible)
                return;

            var sb = GraphicsManager.Instance?.Sprite;
            var pixel = GraphicsManager.Instance?.Pixel;
            var font = GraphicsManager.Instance?.SmallFont ?? GraphicsManager.Instance?.Font;
            if (sb == null || pixel == null || font == null)
                return;

            int vw = UiScaler.VirtualSize.X;
            int vh = UiScaler.VirtualSize.Y;

            // 1. Subtle alignment grid (keeps live joystick & skill buttons bright underneath)
            sb.Draw(pixel, new Rectangle(0, 0, vw, vh), new Color(6, 10, 18) * 0.18f);
            Color gridCol = new Color(130, 195, 255) * 0.10f;
            for (int x = 60; x < vw; x += 60)
                sb.Draw(pixel, new Rectangle(x, 0, 1, vh), gridCol);
            for (int y = 60; y < vh; y += 60)
                sb.Draw(pixel, new Rectangle(0, y, vw, 1), gridCol);
            sb.Draw(pixel, new Rectangle(vw / 2, 0, 1, vh), new Color(255, 215, 110) * 0.22f);

            // 2. Highlight Left Joystick & Right Skill Cluster Drag Frames
            if (_joystick != null)
            {
                Rectangle lb = _joystick.GetBoundsForLayoutEditor();
                lb.Inflate(10, 10);
                DrawZoneBox(sb, pixel, font, lb, _selectedZone == 0,
                    Localization.Loc.IsChinese ? "左侧摇杆（按住拖动）" : "Left Stick (Drag)");
            }

            if (_touchActions != null)
            {
                Rectangle rb = _touchActions.GetClusterBoundsForLayoutEditor();
                rb.Inflate(6, 6);
                DrawZoneBox(sb, pixel, font, rb, _selectedZone == 1,
                    Localization.Loc.IsChinese ? "右侧技能区（按住拖动）" : "Right Skills (Drag)");
            }

            // 3. Top Floating Control Panel
            sb.Draw(pixel, _panelRect, new Color(14, 18, 26, 236));
            DrawBorder(sb, pixel, _panelRect, 2, new Color(214, 178, 102));

            bool zh = Localization.Loc.IsChinese;
            string title = zh ? "自定义手机操作布局（参考王者荣耀 · 按住两侧区域直接拖动）" : "CUSTOMIZE MOBILE CONTROLS (DRAG ZONES)";
            DrawCenteredText(sb, font, title, new Rectangle(_panelRect.X, _panelRect.Y + 8, _panelRect.Width, 24), 0.52f, new Color(255, 224, 140));

            // Row 1: Preset selector
            DrawLeftText(sb, font, zh ? "技能预设：" : "Preset:", new Vector2(_panelRect.X + 18, _modeBtnRects[0].Y + 5), 0.50f, new Color(220, 225, 235));
            string[] modeNames = zh
                ? new[] { "王者四键", "王者三键", "经典七键" }
                : new[] { "MOBA 4-Key", "MOBA 3-Key", "Classic 7" };
            int curMode = Math.Clamp(Constants.MOBILE_SKILL_LAYOUT_MODE, 0, 2);
            for (int i = 0; i < 3; i++)
            {
                DrawPillButton(sb, pixel, font, _modeBtnRects[i], modeNames[i], i == curMode, isPrimary: false);
            }

            // Row 2: Selected zone scale slider
            DrawPillButton(sb, pixel, font, _selectLeftBtnRect, zh ? "左摇杆" : "Stick", _selectedZone == 0, isPrimary: false);
            DrawPillButton(sb, pixel, font, _selectRightBtnRect, zh ? "右技能" : "Skills", _selectedZone == 1, isPrimary: false);

            float scalePct = _selectedZone == 0
                ? MathF.Round(Constants.MOBILE_JOYSTICK_SCALE * 100f)
                : MathF.Round(Constants.MOBILE_SKILL_SCALE * 100f);
            float scaleMax = _selectedZone == 0 ? 160f : 150f;
            float scaleFrac = MathHelper.Clamp((scalePct - 70f) / (scaleMax - 70f), 0f, 1f);
            DrawSlider(sb, pixel, font, _scaleTrackRect, scaleFrac, $"{scalePct:0}%");

            // Row 3: Global opacity slider
            DrawLeftText(sb, font, zh ? "按键透明度：" : "Opacity:", new Vector2(_panelRect.X + 18, _opacityTrackRect.Y - 4), 0.50f, new Color(220, 225, 235));
            float opPct = MathF.Round(Constants.MOBILE_CONTROLS_OPACITY * 100f);
            float opFrac = MathHelper.Clamp((opPct - 40f) / 60f, 0f, 1f);
            DrawSlider(sb, pixel, font, _opacityTrackRect, opFrac, $"{opPct:0}%");

            // Row 4: Reset & Save/Exit buttons
            DrawPillButton(sb, pixel, font, _resetBtnRect, zh ? "恢复默认" : "Reset", active: false, isPrimary: false);
            DrawPillButton(sb, pixel, font, _saveExitBtnRect, zh ? "保存并退出" : "Save & Exit", active: true, isPrimary: true);

            base.Draw(gameTime);
        }

        private static void DrawZoneBox(SpriteBatch sb, Texture2D pixel, SpriteFont font, Rectangle rect, bool selected, string label)
        {
            Color tint = selected ? new Color(92, 224, 255) : new Color(220, 192, 122);
            sb.Draw(pixel, rect, tint * (selected ? 0.10f : 0.04f));
            DrawBorder(sb, pixel, rect, selected ? 2 : 1, tint * (selected ? 0.92f : 0.55f));

            // Corner L-brackets
            const int arm = 14;
            const int thick = 3;
            sb.Draw(pixel, new Rectangle(rect.X, rect.Y, arm, thick), tint);
            sb.Draw(pixel, new Rectangle(rect.X, rect.Y, thick, arm), tint);
            sb.Draw(pixel, new Rectangle(rect.Right - arm, rect.Y, arm, thick), tint);
            sb.Draw(pixel, new Rectangle(rect.Right - thick, rect.Y, thick, arm), tint);
            sb.Draw(pixel, new Rectangle(rect.X, rect.Bottom - thick, arm, thick), tint);
            sb.Draw(pixel, new Rectangle(rect.X, rect.Bottom - arm, thick, arm), tint);
            sb.Draw(pixel, new Rectangle(rect.Right - arm, rect.Bottom - thick, arm, thick), tint);
            sb.Draw(pixel, new Rectangle(rect.Right - thick, rect.Bottom - arm, thick, arm), tint);

            var sz = font.MeasureString(label) * 0.46f;
            int tagW = (int)MathF.Ceiling(sz.X + 16f);
            int tagH = 22;
            int tagX = Math.Clamp(rect.X + (rect.Width - tagW) / 2, 6, Math.Max(6, UiScaler.VirtualSize.X - tagW - 6));
            int tagY = Math.Max(6, rect.Y - tagH - 4);
            var tagRect = new Rectangle(tagX, tagY, tagW, tagH);
            sb.Draw(pixel, tagRect, new Color(12, 16, 24, 220));
            DrawBorder(sb, pixel, tagRect, 1, tint * 0.85f);
            DrawCenteredText(sb, font, label, tagRect, 0.46f, selected ? new Color(175, 242, 255) : new Color(240, 218, 158));
        }

        private static void DrawSlider(SpriteBatch sb, Texture2D pixel, SpriteFont font, Rectangle track, float fraction, string valueText)
        {
            sb.Draw(pixel, track, new Color(36, 42, 56));
            int fillW = (int)MathF.Round(track.Width * fraction);
            if (fillW > 0)
                sb.Draw(pixel, new Rectangle(track.X, track.Y, fillW, track.Height), new Color(218, 178, 92));
            DrawBorder(sb, pixel, track, 1, new Color(115, 128, 152));

            int knobX = track.X + fillW - 6;
            var knob = new Rectangle(knobX, track.Y - 4, 12, track.Height + 8);
            sb.Draw(pixel, knob, new Color(255, 232, 165));
            DrawBorder(sb, pixel, knob, 1, new Color(90, 68, 28));

            DrawLeftText(sb, font, valueText, new Vector2(track.Right + 12, track.Y - 4), 0.48f, new Color(248, 224, 152));
        }

        private static void DrawPillButton(SpriteBatch sb, Texture2D pixel, SpriteFont font, Rectangle rect, string text, bool active, bool isPrimary)
        {
            Color bg = isPrimary
                ? new Color(158, 112, 34, 245)
                : (active ? new Color(42, 92, 122, 240) : new Color(28, 34, 46, 230));
            Color border = isPrimary
                ? new Color(255, 222, 132)
                : (active ? new Color(110, 224, 255) : new Color(112, 122, 142));
            Color fg = isPrimary
                ? new Color(255, 248, 220)
                : (active ? new Color(195, 246, 255) : new Color(210, 216, 228));

            sb.Draw(pixel, rect, bg);
            DrawBorder(sb, pixel, rect, active || isPrimary ? 2 : 1, border);
            DrawCenteredText(sb, font, text, rect, 0.48f, fg);
        }

        private static void DrawBorder(SpriteBatch sb, Texture2D pixel, Rectangle r, int t, Color col)
        {
            sb.Draw(pixel, new Rectangle(r.X, r.Y, r.Width, t), col);
            sb.Draw(pixel, new Rectangle(r.X, r.Bottom - t, r.Width, t), col);
            sb.Draw(pixel, new Rectangle(r.X, r.Y, t, r.Height), col);
            sb.Draw(pixel, new Rectangle(r.Right - t, r.Y, t, r.Height), col);
        }

        private static void DrawCenteredText(SpriteBatch sb, SpriteFont font, string text, Rectangle rect, float scale, Color col)
        {
            var sz = font.MeasureString(text) * scale;
            var pos = new Vector2(rect.X + (rect.Width - sz.X) * 0.5f, rect.Y + (rect.Height - sz.Y) * 0.5f);
            sb.DrawString(font, text, pos + Vector2.One, Color.Black * 0.9f, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            sb.DrawString(font, text, pos, col, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        }

        private static void DrawLeftText(SpriteBatch sb, SpriteFont font, string text, Vector2 pos, float scale, Color col)
        {
            sb.DrawString(font, text, pos + Vector2.One, Color.Black * 0.9f, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            sb.DrawString(font, text, pos, col, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        }
    }
}
