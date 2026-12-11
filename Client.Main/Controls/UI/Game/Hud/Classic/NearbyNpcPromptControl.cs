using System;
using System.Threading.Tasks;
using Client.Main.Content;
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
    /// Floating S6 carved-stone NPC interaction prompt anchored above the nearest interactive NPC's head
    /// whenever the hero approaches within 3.5 tiles.
    /// Styled with authentic MU Season 6 dark granite + silver filigree border (Interface/message_back.tga)
    /// matching the classic dragon login dialog.
    /// </summary>
    public sealed class NearbyNpcPromptControl : UIControl
    {
        private const float InteractRadiusTiles = 3.5f;
        private const double ScanIntervalMs = 120.0;
        private static bool IsMobile => OperatingSystem.IsAndroid() || OperatingSystem.IsIOS();
        private static int MinWidth => IsMobile ? 148 : 96;
        private const int MaxWidth = 232;
        private static int PromptHeight => IsMobile ? 46 : 38;
        private const float HeadOffsetZ = 56f;
        private const float FallbackWorldHeightZ = 185f;

        // Interface/message_back.OZT unpadded art bounds (OZTReader POT-pads 352x113 into 512x128)
        private const string FrameTexturePath = "Interface/message_back.tga";
        private const int FrameSrcW = 352;
        private const int FrameSrcH = 113;
        private const int SliceSrcL = 58;
        private const int SliceSrcR = 58;
        private const int SliceSrcT = 34;
        private const int SliceSrcB = 24;
        private const int SliceDstL = 22;
        private const int SliceDstR = 22;
        private const int SliceDstT = 15;
        private const int SliceDstB = 11;

        private NPCObject _nearestNpc;
        private string _promptText = string.Empty;
        private Texture2D _frameTexture;
        private bool _frameLoadRequested;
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
            await EnsureFrameTextureLoadedAsync();
        }

        private async Task EnsureFrameTextureLoadedAsync()
        {
            if (_frameTexture != null || _frameLoadRequested)
                return;

            _frameLoadRequested = true;
            try
            {
                await TextureLoader.Instance.Prepare(FrameTexturePath);
                _frameTexture = TextureLoader.Instance.GetTexture2D(FrameTexturePath);
            }
            catch
            {
                _frameTexture = null;
            }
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
            int safeRight = UiScaler.SafeInsetRight;
            int vw = UiScaler.VirtualSize.X;
            int vh = UiScaler.VirtualSize.Y;

            // Right-edge thumb zone cleanly below the top-right MiniMap button (Y=26..74)
            // and directly above the right-side Peace/Skill cluster (~Y=365+).
            X = Math.Max(12, vw - safeRight - ViewSize.X - 24);
            Y = Math.Clamp((int)MathF.Round(vh * 0.32f), 110, Math.Max(110, vh - ViewSize.Y - 360));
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

                    SpriteFont font = GraphicsManager.GetUiFont(13f, out float scale) ?? GraphicsManager.Instance?.Font;
                    int desiredW = MinWidth;
                    if (font != null)
                    {
                        float textW = font.MeasureString(_promptText).X * scale;
                        desiredW = Math.Clamp((int)MathF.Ceiling(textW) + 38, MinWidth, MaxWidth);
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

            if (_frameTexture == null)
            {
                _frameTexture = TextureLoader.Instance.GetTexture2D(FrameTexturePath);
                if (_frameTexture == null && !_frameLoadRequested)
                {
                    _ = EnsureFrameTextureLoadedAsync();
                }
            }

            Rectangle rect = DisplayRectangle;
            if (_pressed)
            {
                rect.Y += 1;
            }

            // Soft drop shadow so the carved stone plaque stands out cleanly against both snow and dark ground
            sb.Draw(pixel, new Rectangle(rect.X + 2, rect.Y + 3, rect.Width, rect.Height), Color.Black * 0.48f);

            if (_frameTexture != null && !_frameTexture.IsDisposed)
            {
                float pulse = _pressed ? 0.88f : (0.94f + 0.06f * MathF.Sin((float)gameTime.TotalGameTime.TotalSeconds * 3.0f));
                Color tint = _pressed
                    ? new Color(215, 206, 192, 248)
                    : new Color(
                        (byte)Math.Clamp((int)(255 * pulse), 220, 255),
                        (byte)Math.Clamp((int)(255 * pulse), 220, 255),
                        (byte)Math.Clamp((int)(255 * pulse), 220, 255),
                        (byte)248);

                DrawNineSliceStoneFrame(sb, _frameTexture, rect, tint);
            }
            else
            {
                // Fallback dark granite + metallic silver bevel while texture prepares
                Color bg = _pressed ? new Color(28, 28, 32, 240) : new Color(22, 23, 27, 236);
                Color outerBorder = new Color(18, 19, 22, 250);
                Color silverBorder = new Color(168, 174, 184, 235);
                UiDrawHelper.DrawPanel(sb, rect, bg, silverBorder, outerBorder, silverBorder * 0.45f, withGlow: false);
            }

            SpriteFont font = GraphicsManager.GetUiFont(13f, out float scale) ?? GraphicsManager.Instance?.Font;
            if (font != null)
            {
                Vector2 totalSz = font.MeasureString(_promptText) * scale;
                // Optical vertical center inside the carved stone frame (top bezel 15px vs bottom 11px -> +1.5px)
                Vector2 pos = new(
                    rect.X + (rect.Width - totalSz.X) * 0.5f,
                    rect.Y + (rect.Height - totalSz.Y) * 0.5f + 1.5f);

                Color shadow = Color.Black * 0.90f;
                Color nameColor = _pressed ? new Color(235, 198, 112) : new Color(255, 226, 146);

                sb.DrawString(font, _promptText, pos + new Vector2(1f, 1f), shadow, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
                sb.DrawString(font, _promptText, pos, nameColor, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            }

            base.Draw(gameTime);
        }

        private static void DrawNineSliceStoneFrame(SpriteBatch sb, Texture2D tex, Rectangle dst, Color tint)
        {
            int sw = Math.Min(FrameSrcW, tex.Width);
            int sh = Math.Min(FrameSrcH, tex.Height);

            int sl = Math.Min(SliceSrcL, sw / 2);
            int sr = Math.Min(SliceSrcR, sw - sl);
            int st = Math.Min(SliceSrcT, sh / 2);
            int sbH = Math.Min(SliceSrcB, sh - st);
            int smw = Math.Max(1, sw - sl - sr);
            int smh = Math.Max(1, sh - st - sbH);

            int dl = Math.Min(SliceDstL, dst.Width / 2);
            int dr = Math.Min(SliceDstR, dst.Width - dl);
            int dt = Math.Min(SliceDstT, dst.Height / 2);
            int db = Math.Min(SliceDstB, dst.Height - dt);
            int dmw = Math.Max(0, dst.Width - dl - dr);
            int dmh = Math.Max(0, dst.Height - dt - db);

            int x0 = dst.X;
            int x1 = dst.X + dl;
            int x2 = dst.X + dst.Width - dr;
            int y0 = dst.Y;
            int y1 = dst.Y + dt;
            int y2 = dst.Y + dst.Height - db;

            // Top row (ornate silver corners + carved double bezel)
            sb.Draw(tex, new Rectangle(x0, y0, dl, dt), new Rectangle(0, 0, sl, st), tint);
            if (dmw > 0) sb.Draw(tex, new Rectangle(x1, y0, dmw, dt), new Rectangle(sl, 0, smw, st), tint);
            sb.Draw(tex, new Rectangle(x2, y0, dr, dt), new Rectangle(sw - sr, 0, sr, st), tint);

            // Middle row (dark granite stone cavity + metallic side borders)
            if (dmh > 0)
            {
                sb.Draw(tex, new Rectangle(x0, y1, dl, dmh), new Rectangle(0, st, sl, smh), tint);
                if (dmw > 0) sb.Draw(tex, new Rectangle(x1, y1, dmw, dmh), new Rectangle(sl, st, smw, smh), tint);
                sb.Draw(tex, new Rectangle(x2, y1, dr, dmh), new Rectangle(sw - sr, st, sr, smh), tint);
            }

            // Bottom row (ornate silver bottom corners + carved bottom border)
            sb.Draw(tex, new Rectangle(x0, y2, dl, db), new Rectangle(0, sh - sbH, sl, sbH), tint);
            if (dmw > 0) sb.Draw(tex, new Rectangle(x1, y2, dmw, db), new Rectangle(sl, sh - sbH, smw, sbH), tint);
            sb.Draw(tex, new Rectangle(x2, y2, dr, db), new Rectangle(sw - sr, sh - sbH, sr, sbH), tint);
        }
    }
}
