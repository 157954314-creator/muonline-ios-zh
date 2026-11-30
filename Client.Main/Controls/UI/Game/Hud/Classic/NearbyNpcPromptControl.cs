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
    /// Floating dark-fantasy NPC interaction prompt anchored above the nearest interactive NPC's head
    /// whenever the hero approaches within 4.5 tiles.
    /// Designed so both mobile/touch and PC players can tap one clear bubble directly over the NPC.
    /// </summary>
    public sealed class NearbyNpcPromptControl : UIControl
    {
        private const float InteractRadiusTiles = 4.5f;
        private const double ScanIntervalMs = 120.0;
        private const int MinWidth = 148;
        private const int MaxWidth = 280;
        private const int PromptHeight = 38;
        private const float HeadOffsetZ = 56f;
        private const float FallbackWorldHeightZ = 185f;

        private NPCObject _nearestNpc;
        private string _promptText = string.Empty;
        private double _lastScanMs;
        private bool _pressed;
        private int _activeTouchId = -1;
        private Point _lastTouchPos;
        private int _pointerTipX = -1;
        private bool _isAnchoredAboveNpc;

        public NearbyNpcPromptControl()
        {
            Interactive = true;
            AutoViewSize = false;
            Visible = false;
            ViewSize = new Point(MinWidth, PromptHeight);
            ControlSize = ViewSize;
            RepositionFallback();
        }

        private void RepositionFallback()
        {
            X = (UiScaler.VirtualSize.X - ViewSize.X) / 2;
            Y = UiScaler.VirtualSize.Y - 176;
            _pointerTipX = -1;
            _isAnchoredAboveNpc = false;
        }

        private void RepositionAboveNpc()
        {
            var npc = _nearestNpc;
            var cam = Camera.Instance;
            if (npc == null || cam == null || npc.Status == Models.GameControlStatus.Disposed)
            {
                RepositionFallback();
                return;
            }

            Vector3 anchor;
            var bb = npc.BoundingBoxWorld;
            if (bb.Max.Z > bb.Min.Z + 1f)
            {
                anchor = new Vector3(
                    (bb.Min.X + bb.Max.X) * 0.5f,
                    (bb.Min.Y + bb.Max.Y) * 0.5f,
                    bb.Max.Z + HeadOffsetZ);
            }
            else
            {
                anchor = npc.WorldPosition.Translation + new Vector3(0f, 0f, FallbackWorldHeightZ);
            }

            int actualW = Math.Max(1, UiScaler.ActualSize.X);
            int actualH = Math.Max(1, UiScaler.ActualSize.Y);
            var viewport = new Viewport(0, 0, actualW, actualH);
            Vector3 projected = viewport.Project(anchor, cam.Projection, cam.View, Matrix.Identity);

            if (projected.Z < 0f || projected.Z > 1f || float.IsNaN(projected.X) || float.IsNaN(projected.Y))
            {
                RepositionFallback();
                return;
            }

            Point vp = UiScaler.ToVirtual(new Point((int)MathF.Round(projected.X), (int)MathF.Round(projected.Y)));
            int maxX = Math.Max(12, UiScaler.VirtualSize.X - ViewSize.X - 12);
            int maxY = Math.Max(14, UiScaler.VirtualSize.Y - ViewSize.Y - 130);

            X = Math.Clamp(vp.X - ViewSize.X / 2, 12, maxX);
            Y = Math.Clamp(vp.Y - ViewSize.Y - 10, 14, maxY);
            _pointerTipX = Math.Clamp(vp.X, X + 18, X + ViewSize.X - 18);
            _isAnchoredAboveNpc = true;
        }

        protected override void OnScreenSizeChanged()
        {
            base.OnScreenSizeChanged();
            RepositionAboveNpc();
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

            // Track the NPC's head smoothly every frame as the hero/camera moves.
            RepositionAboveNpc();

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

            // Downward speech-bubble pointer anchored toward the NPC's head
            if (_isAnchoredAboveNpc && _pointerTipX >= rect.X + 12 && _pointerTipX <= rect.Right - 12)
            {
                int tipX = _pointerTipX;
                int baseY = rect.Bottom;
                sb.Draw(pixel, new Rectangle(tipX - 6, baseY - 1, 12, 2), bg);
                sb.Draw(pixel, new Rectangle(tipX - 5, baseY + 1, 10, 2), borderGold);
                sb.Draw(pixel, new Rectangle(tipX - 4, baseY + 1, 8, 2), bg);
                sb.Draw(pixel, new Rectangle(tipX - 3, baseY + 3, 6, 2), borderGold);
                sb.Draw(pixel, new Rectangle(tipX - 2, baseY + 3, 4, 2), bg);
                sb.Draw(pixel, new Rectangle(tipX - 1, baseY + 5, 2, 2), borderGold);
            }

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
