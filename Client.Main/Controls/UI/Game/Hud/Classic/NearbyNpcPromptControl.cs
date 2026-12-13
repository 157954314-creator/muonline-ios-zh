using System;
using System.Threading.Tasks;
using Client.Main.Content;
using Client.Main.Controllers;
using Client.Main.Controls.UI.Common;
using Client.Main.Controls.UI.Game.Common;
using Client.Main.Controls.UI.Ornate;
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
    /// Modern dark-fantasy mobile MMO NPC interaction button anchored in the right thumb zone
    /// whenever the hero approaches within 3.5 tiles of an interactive NPC.
    /// Features a circular ornate bronze medallion on the left, a sleek translucent obsidian-gold
    /// action ribbon with two-line NPC name + action subtitle, and a gentle breathing chevron cue.
    /// </summary>
    public sealed class NearbyNpcPromptControl : UIControl
    {
        private const float InteractRadiusTiles = 3.5f;
        private const double ScanIntervalMs = 120.0;
        private static bool IsMobile => OperatingSystem.IsAndroid() || OperatingSystem.IsIOS();
        private static int MinWidth => IsMobile ? 196 : 168;
        private const int MaxWidth = 276;
        private static int PromptHeight => IsMobile ? 54 : 46;
        private const float HeadOffsetZ = 56f;
        private const float FallbackWorldHeightZ = 185f;

        private static readonly string[] OrnatePreload = { "Emblems/hud_chat", "Emblems/hud_market", "Emblems/inventory" };

        private NPCObject _nearestNpc;
        private string _promptText = string.Empty;
        private string _actionSubtitle = string.Empty;
        private string _emblemName = "hud_chat";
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
            RepositionFallback();
        }

        public override async Task Load()
        {
            await base.Load();
            await OrnateAssets.PreloadAsync(OrnatePreload);
        }

        private void RepositionFallback()
        {
            if (IsMobile)
            {
                RepositionMobileRightThumbZone();
                return;
            }

            X = (UiScaler.VirtualSize.X - ViewSize.X) / 2;
            Y = UiScaler.VirtualSize.Y - 176;
        }

        private void RepositionMobileRightThumbZone()
        {
            int vw = UiScaler.VirtualSize.X;
            int vh = UiScaler.VirtualSize.Y;

            // Anchor cleanly at bottom-center above the HUD bar so it NEVER overlaps
            // the right-side PK skill fan, upper-right [和平/拾取] buttons, or left joystick.
            X = Math.Clamp((vw - ViewSize.X) / 2, 16, Math.Max(16, vw - ViewSize.X - 16));
            Y = Math.Clamp(vh - ViewSize.Y - 148, 120, Math.Max(120, vh - ViewSize.Y - 116));
        }

        private void RepositionAboveNpc()
        {
            if (IsMobile)
            {
                RepositionMobileRightThumbZone();
                return;
            }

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
                        ? "NPC"
                        : _nearestNpc.DisplayName.Trim();
                    _promptText = npcName;
                    (_actionSubtitle, _emblemName) = ResolveActionMeta(npcName);

                    float nameW = OrnateDraw.Measure(_promptText, 15.5f).X;
                    float subW = OrnateDraw.Measure(_actionSubtitle, 12f).X;
                    int textColW = (int)MathF.Ceiling(MathF.Max(nameW, subW));
                    // Left circular medallion (50) + gap (12) + text column + right chevron (32)
                    int desiredW = Math.Clamp(50 + 12 + textColW + 32, MinWidth, MaxWidth);
                    if (ViewSize.X != desiredW || ViewSize.Y != PromptHeight)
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
                        var tp = MuGame.Instance.ConvertTouchToVirtual(t.Position);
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
                        var tp = MuGame.Instance.ConvertTouchToVirtual(t.Position);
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
                        name.Contains("Guild", StringComparison.OrdinalIgnoreCase) ||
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

        private static (string subtitle, string emblem) ResolveActionMeta(string npcName)
        {
            bool zh = Localization.Loc.IsChinese;
            if (npcName.Contains("仓库", StringComparison.OrdinalIgnoreCase) || npcName.Contains("Vault", StringComparison.OrdinalIgnoreCase))
                return (zh ? "点击打开仓库" : "Open Vault", "inventory");
            if (npcName.Contains("商", StringComparison.OrdinalIgnoreCase) ||
                npcName.Contains("老板娘", StringComparison.OrdinalIgnoreCase) ||
                npcName.Contains("铁匠", StringComparison.OrdinalIgnoreCase) ||
                npcName.Contains("魔导士", StringComparison.OrdinalIgnoreCase) ||
                npcName.Contains("杂货", StringComparison.OrdinalIgnoreCase) ||
                npcName.Contains("武器", StringComparison.OrdinalIgnoreCase) ||
                npcName.Contains("防具", StringComparison.OrdinalIgnoreCase))
                return (zh ? "点击打开商店" : "Open Shop", "hud_market");
            if (npcName.Contains("战盟使者", StringComparison.OrdinalIgnoreCase) || npcName.Contains("Guild Master", StringComparison.OrdinalIgnoreCase))
                return (zh ? "点击创建战盟" : "Create Guild", "hud_chat");
            if (npcName.Contains("幻影导师", StringComparison.OrdinalIgnoreCase))
                return (zh ? "点击领取祝福" : "Receive Buff", "hud_chat");
            if (npcName.Contains("哥布林", StringComparison.OrdinalIgnoreCase) || npcName.Contains("玛雅", StringComparison.OrdinalIgnoreCase))
                return (zh ? "点击合成物品" : "Chaos Mix", "hud_chat");
            return (zh ? "点击对话交互" : "Tap to Talk", "hud_chat");
        }

        public override void Draw(GameTime gameTime)
        {
            if (!Visible || _nearestNpc == null)
                return;

            SpriteBatch sb = GraphicsManager.Instance?.Sprite;
            Texture2D pixel = GraphicsManager.Instance?.Pixel;
            if (sb == null || pixel == null)
                return;

            float t = (float)gameTime.TotalGameTime.TotalSeconds;
            float pulse = 0.5f + 0.5f * MathF.Sin(t * 3.4f);

            Rectangle rect = DisplayRectangle;
            if (_pressed)
                rect.Y += 1;

            int medSize = Math.Min(50, rect.Height);
            var medRect = new Rectangle(rect.X, rect.Y + (rect.Height - medSize) / 2, medSize, medSize);

            // Unified S6 dark-stone & antique-bronze 3D raised plaque anchored seamlessly behind the left medallion
            int ribLeft = medRect.Center.X;
            int ribTop = rect.Y + 3;
            int ribH = rect.Height - 6;
            var ribbon = new Rectangle(ribLeft, ribTop, Math.Max(80, rect.Right - ribLeft), ribH);

            // 1. Cast drop shadow so the dark plaque lifts cleanly off bright snow or dark dungeon tiles
            sb.Draw(pixel, new Rectangle(ribbon.X + 2, ribbon.Bottom, ribbon.Width, 3), Color.Black * (0.62f * Alpha));
            sb.Draw(pixel, new Rectangle(ribbon.Right, ribbon.Y + 2, 2, ribbon.Height), Color.Black * (0.48f * Alpha));

            // 2. Outer metallic antique-gold/bronze casing
            float rimBright = _pressed ? 1.0f : (0.82f + 0.16f * pulse);
            Color outerRim = (_pressed ? new Color(214, 172, 86) : new Color(156, 126, 68)) * (rimBright * Alpha);
            sb.Draw(pixel, ribbon, outerRim);

            // 3. Dark obsidian-slate 3D interior face (matches S6 Vault / XShop / MuHelper aesthetic)
            Rectangle face = new(ribbon.X + 1, ribbon.Y + 1, Math.Max(1, ribbon.Width - 2), Math.Max(1, ribbon.Height - 2));
            Color bgTop = _pressed ? new Color(56, 46, 30) : new Color(36, 38, 46);
            Color bgBot = _pressed ? new Color(28, 22, 14) : new Color(15, 16, 22);
            UiDrawHelper.DrawVerticalGradient(sb, face, bgTop * (0.96f * Alpha), bgBot * (0.98f * Alpha), 10);

            // 4. Subtle convex top gloss (strictly premultiplied to Color.Transparent — zero additive yellow wash)
            int glossH = Math.Max(6, (int)(face.Height * 0.42f));
            UiDrawHelper.DrawVerticalGradient(
                sb,
                new Rectangle(face.X + 2, face.Y + 2, Math.Max(1, face.Width - 4), glossH),
                (_pressed ? new Color(255, 226, 152) : new Color(220, 226, 240)) * ((_pressed ? 0.18f : (0.10f + 0.04f * pulse)) * Alpha),
                Color.Transparent,
                6);

            // 5. Crisp 2px top light bevel + 2px bottom/right dark bevel + corner gold rivets
            Color hiBevel = (_pressed ? new Color(255, 224, 136) : new Color(196, 168, 108)) * (0.88f * Alpha);
            Color loBevel = new Color(8, 9, 13) * (0.92f * Alpha);
            sb.Draw(pixel, new Rectangle(face.X, face.Y, face.Width, 2), hiBevel);
            sb.Draw(pixel, new Rectangle(face.X, face.Bottom - 2, face.Width, 2), loBevel);
            sb.Draw(pixel, new Rectangle(face.Right - 2, face.Y, 2, face.Height), loBevel * 0.85f);

            Color rivet = new Color(246, 214, 134) * (rimBright * Alpha);
            sb.Draw(pixel, new Rectangle(face.Right - 5, face.Y + 3, 2, 2), rivet);
            sb.Draw(pixel, new Rectangle(face.Right - 5, face.Bottom - 5, 2, 2), rivet * 0.75f);

            // Left circular ornate bronze medallion
            Texture2D emblem = OrnateAssets.Emblem(_emblemName) ?? OrnateAssets.Emblem("hud_chat");
            if (emblem != null && !emblem.IsDisposed)
            {
                Color medTint = _pressed ? new Color(235, 220, 194) : Color.White;
                sb.Draw(emblem, medRect, medTint * Alpha);
            }
            else
            {
                sb.Draw(pixel, medRect, new Color(24, 24, 30) * (0.96f * Alpha));
                UiDrawHelper.DrawBorder(sb, medRect, outerRim, 1);
            }

            // Two-line crisp high-contrast text inside the dark plaque (NPC Name + Action Subtitle)
            int textX = medRect.Right + 10;
            int chevronZone = 26;
            int textW = Math.Max(48, ribbon.Right - textX - chevronZone);
            var nameRect = new Rectangle(textX, face.Y + 4, textW, 22);
            var subRect = new Rectangle(textX, face.Bottom - 20, textW, 17);

            Color nameCol = _pressed ? new Color(255, 224, 134) : new Color(255, 238, 184);
            Color subCol = new Color(196, 206, 222);
            float nameSz = OrnateDraw.FitSize(_promptText, 15.5f, textW, 12.5f);
            float subSz = OrnateDraw.FitSize(_actionSubtitle, 12f, textW, 10f);
            OrnateDraw.TextLeft(sb, _promptText, nameRect, nameSz, nameCol, Alpha, bold: true);
            OrnateDraw.TextLeft(sb, _actionSubtitle, subRect, subSz, subCol, Alpha, bold: false);

            // Animated right chevron indicator (gently nudges right by 2px so interactivity is unmistakable)
            int nudgeX = _pressed ? 2 : (int)MathF.Round(pulse * 2.5f);
            Texture2D arrow = OrnateAssets.ArrowLeft;
            if (arrow != null && !arrow.IsDisposed)
            {
                const int aw = 10;
                const int ah = 15;
                var arrowRect = new Rectangle(
                    ribbon.Right - 18 + nudgeX,
                    ribbon.Y + (ribbon.Height - ah) / 2,
                    aw,
                    ah);
                sb.Draw(arrow, arrowRect, null, new Color(252, 220, 138) * (rimBright * Alpha), 0f, Vector2.Zero, SpriteEffects.FlipHorizontally, 0f);
            }
            else
            {
                OrnateDraw.TextCentered(sb, ">", new Rectangle(ribbon.Right - 20 + nudgeX, ribbon.Y, 16, ribbon.Height), 14f, new Color(252, 220, 138), Alpha, bold: true);
            }

            base.Draw(gameTime);
        }
    }
}
