using System;
using Client.Main.Controllers;
using Client.Main.Controls.UI.Common;
using Client.Main.Controls.UI.Game.Common;
using Client.Main.Graphics;
using Client.Main.Objects;
using Client.Main.Scenes;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Microsoft.Xna.Framework.Input.Touch;

namespace Client.Main.Controls.UI.Game.Hud
{
    /// <summary>
    /// Floating dark-fantasy NPC interaction prompt that appears above the bottom HUD
    /// whenever the hero approaches within 4.5 tiles of an interactive NPC.
    /// Designed so mobile/touch players can tap one clear button instead of hunting tiny 3D NPCs.
    /// </summary>
    public sealed class NearbyNpcPromptControl : UIControl
    {
        private const float InteractRadiusTiles = 4.5f;
        private const double ScanIntervalMs = 120.0;
        private const int MinWidth = 176;
        private const int MaxWidth = 280;
        private const int PromptHeight = 40;

        private NPCObject _nearestNpc;
        private string _promptText = string.Empty;
        private double _lastScanMs;
        private bool _pressed;
        private int _activeTouchId = -1;
        private Point _lastTouchPos;

        public NearbyNpcPromptControl()
        {
            Interactive = true;
            AutoViewSize = false;
            Visible = false;
            ViewSize = new Point(MinWidth, PromptHeight);
            ControlSize = ViewSize;
            Reposition();
        }

        private void Reposition()
        {
            X = (UiScaler.VirtualSize.X - ViewSize.X) / 2;
            Y = UiScaler.VirtualSize.Y - 176;
        }

        protected override void OnScreenSizeChanged()
        {
            base.OnScreenSizeChanged();
            Reposition();
        }

        public override void Update(GameTime gameTime)
        {
            base.Update(gameTime);

            if (Scene is not GameScene gs || gs.Hero == null || !gs.Hero.IsAlive() || gs.World == null)
            {
                _nearestNpc = null;
                Visible = false;
                return;
            }

            // Hide whenever a modal or NPC window is already open.
            if (IsAnyBlockingWindowOpen(gs))
            {
                _nearestNpc = null;
                Visible = false;
                _pressed = false;
                _activeTouchId = -1;
                return;
            }

            double nowMs = Environment.TickCount64;
            if ((nowMs - _lastScanMs) >= ScanIntervalMs || _nearestNpc == null || _nearestNpc.Status == Models.GameControlStatus.Disposed)
            {
                _lastScanMs = nowMs;
                _nearestNpc = FindNearestNpc(gs);
                if (_nearestNpc != null)
                {
                    string npcName = string.IsNullOrWhiteSpace(_nearestNpc.DisplayName)
                        ? (Localization.Loc.IsChinese ? "NPC" : "NPC")
                        : _nearestNpc.DisplayName;
                    _promptText = Localization.Loc.IsChinese ? $"对话：{npcName}" : $"Talk: {npcName}";

                    SpriteFont font = GraphicsManager.GetUiFont(14f, out float scale) ?? GraphicsManager.Instance?.Font;
                    int desiredW = MinWidth;
                    if (font != null)
                    {
                        float textW = font.MeasureString(_promptText).X * scale;
                        desiredW = Math.Clamp((int)MathF.Ceiling(textW) + 46, MinWidth, MaxWidth);
                    }
                    if (ViewSize.X != desiredW)
                    {
                        ViewSize = new Point(desiredW, PromptHeight);
                        ControlSize = ViewSize;
                    }
                    Reposition();
                    Visible = true;
                }
                else
                {
                    Visible = false;
                    _pressed = false;
                    _activeTouchId = -1;
                    return;
                }
            }

            if (!Visible || _nearestNpc == null)
                return;

            // Inflated touch target so mobile taps register reliably even near edges.
            Rectangle hitRect = DisplayRectangle;
            hitRect.Inflate(8, 6);

            var touches = MuGame.Instance.Touch;
            if (touches.Count > 0 || _activeTouchId != -1)
            {
                if (_activeTouchId == -1)
                {
                    for (int i = 0; i < touches.Count; i++)
                    {
                        var t = touches[i];
                        var tp = UiScaler.ToVirtual(new Point((int)t.Position.X, (int)t.Position.Y));
                        if (!hitRect.Contains(tp))
                            continue;

                        if (t.State == TouchLocationState.Pressed)
                        {
                            _activeTouchId = t.Id;
                            _lastTouchPos = tp;
                            _pressed = true;
                            Scene.SetMouseInputConsumed();
                            break;
                        }
                        if (t.State == TouchLocationState.Released)
                        {
                            // Single-frame quick tap
                            Scene.SetMouseInputConsumed();
                            TriggerNpcClick();
                            break;
                        }
                    }
                }
                else
                {
                    Scene.SetMouseInputConsumed();
                    bool found = false;
                    for (int i = 0; i < touches.Count; i++)
                    {
                        var t = touches[i];
                        if (t.Id != _activeTouchId)
                            continue;

                        found = true;
                        var tp = UiScaler.ToVirtual(new Point((int)t.Position.X, (int)t.Position.Y));
                        _lastTouchPos = tp;
                        if (t.State == TouchLocationState.Released || t.State == TouchLocationState.Invalid)
                        {
                            _activeTouchId = -1;
                            _pressed = false;
                            if (hitRect.Contains(tp))
                                TriggerNpcClick();
                        }
                        break;
                    }

                    if (!found)
                    {
                        bool insideLast = hitRect.Contains(_lastTouchPos);
                        _activeTouchId = -1;
                        _pressed = false;
                        if (insideLast)
                            TriggerNpcClick();
                    }
                }
                return;
            }

            var mouse = MuGame.Instance.UiMouseState;
            var prev = MuGame.Instance.PrevUiMouseState;
            bool down = mouse.LeftButton == ButtonState.Pressed;
            bool prevDown = prev.LeftButton == ButtonState.Pressed;
            bool inside = hitRect.Contains(mouse.Position);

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
                        TriggerNpcClick();
                    }
                }
            }
        }

        private void TriggerNpcClick()
        {
            var npc = _nearestNpc;
            if (npc == null || npc.Status == Models.GameControlStatus.Disposed)
                return;

            // Stop any residual walk/joystick movement so OnHeroMoved cannot abort the NPC dialog.
            if (Scene is GameScene gs && gs.Hero != null)
            {
                gs.Hero.StopMovement();
            }

            npc.OnClick();
        }

        public override bool OnClick()
        {
            // Handled via press/release above; return true to keep BaseScene from leaking clicks to world movement.
            return true;
        }

        private static bool IsAnyBlockingWindowOpen(GameScene gs)
        {
            if (gs.InventoryControl?.Visible == true) return true;
            if (gs.PauseMenu?.Visible == true) return true;
            var controls = gs.Controls;
            if (controls != null)
            {
                for (int i = 0; i < controls.Count; i++)
                {
                    var c = controls[i];
                    if (c == null || !c.Visible) continue;
                    if (c is DialogControl) return true;
                    string name = c.GetType().Name;
                    if (name.Contains("Shop", StringComparison.OrdinalIgnoreCase) ||
                        name.Contains("Vault", StringComparison.OrdinalIgnoreCase) ||
                        name.Contains("Chaos", StringComparison.OrdinalIgnoreCase) ||
                        name.Contains("ChatInput", StringComparison.OrdinalIgnoreCase) ||
                        name.Contains("Settings", StringComparison.OrdinalIgnoreCase))
                        return true;
                }
            }
            return false;
        }

        private static NPCObject FindNearestNpc(GameScene gs)
        {
            var objects = gs.World?.Objects;
            if (objects == null)
                return null;

            Vector2 heroLoc = gs.Hero.Location;
            float bestDistSq = InteractRadiusTiles * InteractRadiusTiles;
            NPCObject best = null;

            for (int i = 0; i < objects.Count; i++)
            {
                if (objects[i] is not NPCObject npc || !npc.Interactive || npc.Hidden)
                    continue;
                if (npc.Status == Models.GameControlStatus.Disposed)
                    continue;

                float dx = npc.Location.X - heroLoc.X;
                float dy = npc.Location.Y - heroLoc.Y;
                float distSq = dx * dx + dy * dy;
                if (distSq <= bestDistSq)
                {
                    bestDistSq = distSq;
                    best = npc;
                }
            }

            return best;
        }

        public override void Draw(GameTime gameTime)
        {
            if (!Visible || _nearestNpc == null)
                return;

            SpriteBatch sb = GraphicsManager.Instance?.Sprite;
            Texture2D pixel = GraphicsManager.Instance?.Pixel;
            if (sb == null || pixel == null)
                return;

            Rectangle rect = DisplayRectangle;
            float pulse = 0.85f + 0.15f * MathF.Sin((float)gameTime.TotalGameTime.TotalSeconds * 3.5f);
            Color bg = _pressed ? new Color(36, 28, 16, 240) : new Color(16, 18, 26, 225);
            Color borderOuter = new Color(92, 68, 26, 245);
            Color borderGold = new Color(238, 192, 82) * pulse;

            UiDrawHelper.DrawPanel(sb, rect, bg, borderGold, borderOuter, borderGold * 0.6f, withGlow: true, glowColor: ModernHudTheme.AccentGlow * 0.45f);

            // Subtle gold diamond accent on left side
            int dot = 8;
            sb.Draw(pixel, new Rectangle(rect.X + 14, rect.Y + (rect.Height - dot) / 2, dot, dot), borderGold);

            SpriteFont font = GraphicsManager.GetUiFont(14f, out float scale) ?? GraphicsManager.Instance?.Font;
            if (font != null)
            {
                Vector2 sz = font.MeasureString(_promptText) * scale;
                Vector2 pos = new(rect.X + 30 + (rect.Width - 38 - sz.X) * 0.5f, rect.Y + (rect.Height - sz.Y) * 0.5f);
                sb.DrawString(font, _promptText, pos + new Vector2(1f, 1f), Color.Black * 0.85f, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
                sb.DrawString(font, _promptText, pos, new Color(255, 232, 162), 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            }

            base.Draw(gameTime);
        }
    }
}
