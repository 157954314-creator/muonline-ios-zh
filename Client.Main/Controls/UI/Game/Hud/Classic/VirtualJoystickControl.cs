using System;
using System.Threading.Tasks;
using Client.Main.Content;
using Client.Main.Controllers;
using Client.Main.Controls;
using Client.Main.Controls.UI;
using Client.Main.Models;
using Client.Main.Objects.Player;
using Client.Main.Scenes;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Microsoft.Xna.Framework.Input.Touch;

// Virtual joystick used by the Classic mobile HUD.
namespace Client.Main.Controls.UI.Game.Hud
{
    /// <summary>
    /// Virtual movement joystick in the lower-left corner, matching the MU mobile style.
    /// While dragged, it moves the character continuously in the stick direction.
    /// Behavior reference: Main_JoyStickUI.lua from MU Dragon Havoc
    /// (drag -> direction -> targetCell = cell + direction -> MoveTo; release -> stop).
    /// </summary>
    public sealed class VirtualJoystickControl : UIControl
    {
        // Ergonomic default lower-left joystick; scaled and positioned dynamically via player settings.
        private const float DefaultBaseRadius = 82f;
        private const float DefaultKnobRadius = 32f;
        // Tight dead zone (~5px) for instant mobile ARPG responsiveness.
        private const float DeadZone = 0.06f;

        private float _appliedScale = -1f;
        private float _appliedOffsetX = float.NaN;
        private float _appliedOffsetY = float.NaN;

        private static float EffectiveScale => MathHelper.Clamp(Constants.MOBILE_JOYSTICK_SCALE, 0.70f, 1.60f);
        private float BaseRadius => DefaultBaseRadius * EffectiveScale;
        private float KnobRadius => DefaultKnobRadius * EffectiveScale;

        // Joystick artwork extracted from MU Immortal (atlas_main: stick_bg/stick_main).
        private const string StickBgPath = "Interface/DH/mi_stick_bg.OZP";
        private const string StickKnobPath = "Interface/DH/mi_stick_knob.OZP";
        private Texture2D _texBase;
        private Texture2D _texKnob;
        private UiThemeId _loadedTheme = (UiThemeId)(-1);

        private bool _active;
        private bool _isFloatingOrigin;
        private int _activeTouchId = -1; // Dedicated multi-touch finger ID on mobile (-1 = mouse fallback)
        private static int _globalActiveTouchId = -1;
        private static VirtualJoystickControl _primaryInstance;
        private static double _lastReleaseMs = -10000d;
        private Vector2 _center;        // Active base center in virtual UI coordinates.
        private Vector2 _floatingCenter;
        private Vector2 _knob;          // Current knob position in virtual UI coordinates.

        public bool IsActive => _active;
        public static int ActiveTouchId => _globalActiveTouchId;
        public Vector2 CurrentWorldDirection { get; private set; }

        public VirtualJoystickControl()
        {
            Interactive = true;
            AutoViewSize = false;
            _primaryInstance = this;
            ApplyPosition();
        }

        public override bool ContainsScreenPoint(Point point)
        {
            if (!Visible || Status != GameControlStatus.Ready || ShouldSuppressForOpenUi())
                return false;

            // Keep owning the pointer while steering even if the thumb drags outside the visible ring,
            // without blocking a second right-hand touch (multi-touch attack/skill).
            if (_active && IsCurrentPrimaryPointerOwnedByThis())
                return true;

            var p = new Vector2(point.X, point.Y);
            if (Vector2.Distance(p, Center) > BaseRadius * 1.45f)
                return false;

            return !IsTouchBlockedByOtherUi(p);
        }

        /// <summary>
        /// True when the pointer currently driving <see cref="MuGame.Mouse"/> / <see cref="MuGame.UiMouseState"/>
        /// belongs to the virtual joystick (either actively steering, landing inside the joystick's 1.45x catch halo
        /// on frame 1 before <see cref="Update"/> runs, or within a brief post-release grace window inside the catch zone).
        /// Prevents <see cref="WalkableWorldControl"/> from ever firing click-to-move on joystick touches.
        /// </summary>
        internal static bool ShouldBlockWorldPointer()
        {
            var inst = _primaryInstance;
            if (inst == null || !inst.Visible || inst.Status != GameControlStatus.Ready || inst.ShouldSuppressForOpenUi())
                return false;

            if (inst._active && inst.IsCurrentPrimaryPointerOwnedByThis())
                return true;

            Point uiPos = MuGame.Instance.UiMouseState.Position;
            var p = new Vector2(uiPos.X, uiPos.Y);
            float catchRadius = inst.BaseRadius * 1.45f;
            if (Vector2.Distance(p, inst.Center) <= catchRadius && !inst.IsTouchBlockedByOtherUi(p))
            {
                if (MuGame.Instance.UiMouseState.LeftButton == ButtonState.Pressed)
                    return true;

                double nowMs = MuGame.Instance?.GameTime?.TotalGameTime.TotalMilliseconds ?? Environment.TickCount64;
                if (nowMs - _lastReleaseMs <= 140d)
                    return true;
            }

            return false;
        }

        private bool IsCurrentPrimaryPointerOwnedByThis()
        {
            if (!_active)
                return false;

            var touches = MuGame.Instance.Touch;
            if (_activeTouchId >= 0)
                return touches.Count > 0 && MuGame.Instance.PrimaryTouch.Id == _activeTouchId;

            return touches.Count == 0;
        }

        private void ApplyPosition()
        {
            float scale = EffectiveScale;
            float offsetX = MathHelper.Clamp(Constants.MOBILE_JOYSTICK_OFFSET_X, -64f, 260f);
            float offsetY = MathHelper.Clamp(Constants.MOBILE_JOYSTICK_OFFSET_Y, -80f, 240f);
            _appliedScale = scale;
            _appliedOffsetX = offsetX;
            _appliedOffsetY = offsetY;

            bool modernOverlay = UiThemeManager.CurrentId == UiThemeId.Modern;
            int vw = UiScaler.VirtualSize.X > 0 ? UiScaler.VirtualSize.X : Constants.BASE_UI_WIDTH;
            int vh = UiScaler.VirtualSize.Y > 0 ? UiScaler.VirtualSize.Y : Constants.BASE_UI_HEIGHT;

            // Aspect-ratio-adaptive ergonomic left-thumb inset:
            // stays compact on 16:9 / 4:3 screens and pulls naturally inward on wide 19.5:9~21:9 phones,
            // while sitting level with the right-hand combat cluster and cleanly above the bottom HUD dock.
            int extraW = Math.Max(0, vw - 1280);
            int adaptiveSideInset = Math.Clamp((int)MathF.Round(extraW * 0.16f), 0, 56);
            int marginX = (modernOverlay ? 32 : 36) + adaptiveSideInset + UiScaler.SafeInsetLeft + (int)MathF.Round(offsetX);
            int marginBottom = (modernOverlay ? 90 : 44) + (int)MathF.Round(offsetY);
            int size = (int)MathF.Round(BaseRadius * 2f);
            ControlSize = new Point(size, size);
            ViewSize = new Point(size, size);
            X = Math.Clamp(marginX, 6, Math.Max(6, vw - size - 6));
            Y = Math.Clamp(vh - size - marginBottom, 6, Math.Max(6, vh - size - 6));
        }

        internal Rectangle GetBoundsForLayoutEditor()
        {
            SyncLayoutFromSettingsIfNeeded();
            return DisplayRectangle;
        }

        private void SyncLayoutFromSettingsIfNeeded()
        {
            if (MathF.Abs(_appliedScale - EffectiveScale) > 0.001f ||
                MathF.Abs(_appliedOffsetX - Constants.MOBILE_JOYSTICK_OFFSET_X) > 0.5f ||
                MathF.Abs(_appliedOffsetY - Constants.MOBILE_JOYSTICK_OFFSET_Y) > 0.5f)
            {
                ApplyPosition();
            }
        }

        protected override void OnScreenSizeChanged()
        {
            base.OnScreenSizeChanged();
            ApplyPosition();
        }

        protected override void OnThemeChanged(UiThemeChangedEventArgs e)
        {
            base.OnThemeChanged(e);
            ApplyPosition();
        }

        public override async Task Load()
        {
            await base.Load();
            if (_loadedTheme == UiThemeManager.CurrentId)
                return;
            try { _texBase = await UiThemeManager.LoadThemeTextureAsync(StickBgPath); } catch { _texBase = null; }
            try { _texKnob = await UiThemeManager.LoadThemeTextureAsync(StickKnobPath); } catch { _texKnob = null; }
            _loadedTheme = UiThemeManager.CurrentId;
        }

        private Vector2 Center =>
            new(DisplayRectangle.X + DisplayRectangle.Width / 2f,
                DisplayRectangle.Y + DisplayRectangle.Height / 2f);

        private bool IsTouchBlockedByOtherUi(Vector2 p)
        {
            if (Scene == null)
                return true;

            var pt = new Point((int)MathF.Round(p.X), (int)MathF.Round(p.Y));

            // Check actual HUD art (buttons/orbs/bar) rather than ModernBottomHud's full-width bounding box,
            // and never use Scene.MouseHoverControl (which only tracks Touch[0] and breaks multi-touch steering
            // whenever the right thumb is holding an attack or skill button!).
            if (Scene is GameScene gs && gs.ModernHud != null && gs.ModernHud.IsPointOverHudArt(pt))
                return true;

            var controls = Scene.Controls.GetSnapshotArray();
            for (int i = controls.Length - 1; i >= 0; i--)
            {
                var ctrl = controls[i];
                if (ctrl == this || ctrl == Scene.World || !ctrl.Visible || !ctrl.Interactive)
                    continue;
                if (ctrl is ModernBottomHud)
                    continue;
                if (ctrl.DisplayRectangle.Contains(pt))
                    return true;
            }

            return false;
        }

        private bool CanActivateAt(Vector2 p, out bool floatingOrigin)
        {
            floatingOrigin = false;

            // Generous touch catch radius around the lower-left joystick wheel so thumb landings
            // slightly outside the visible ring still steer immediately without missing touches.
            Vector2 restCenter = Center;
            float startR = BaseRadius * 1.45f;
            if (Vector2.Distance(p, restCenter) > startR)
                return false;

            if (IsTouchBlockedByOtherUi(p))
                return false;

            // Keep rest center when landing inside the visible disc (immediate directional push);
            // softly tether when landing in the outer halo so thumb reversals stay effortless.
            floatingOrigin = true;
            return true;
        }

        private void ReleaseJoystick(HeroObject hero)
        {
            _active = false;
            _isFloatingOrigin = false;
            _activeTouchId = -1;
            _globalActiveTouchId = -1;
            _lastReleaseMs = MuGame.Instance?.GameTime?.TotalGameTime.TotalMilliseconds ?? Environment.TickCount64;
            _knob = Vector2.Zero;
            CurrentWorldDirection = Vector2.Zero;
            _lastDx = _lastDy = 0;
            _lastTarget = new Vector2(-1, -1);
            // Finish the current tile cleanly instead of freezing mid-tile so client and
            // OpenMU server stay on the exact same tile (prevents rubber-band / teleport).
            hero?.ClearQueuedSteps();
        }

        public override void Dispose()
        {
            if (_activeTouchId >= 0 && _globalActiveTouchId == _activeTouchId)
                _globalActiveTouchId = -1;
            if (ReferenceEquals(_primaryInstance, this))
                _primaryInstance = null;
            base.Dispose();
        }

        private bool ShouldSuppressForOpenUi()
        {
            if (Scene == null)
                return true;

            if (Scene.IsTextInputActive)
                return true;

            if (VaultControl.Instance?.Visible == true ||
                Inventory.InventoryControl.Instance?.Visible == true ||
                NpcShopControl.IsOpen ||
                ChaosMixControl.Instance?.Visible == true ||
                Trade.TradeControl.Instance?.Visible == true ||
                BloodCastleEnterControl.Instance?.Visible == true ||
                DevilSquareEnterControl.Instance?.Visible == true ||
                (Scene as GameScene)?.IsMobileHudLayoutEditorOpen == true ||
                (Scene as GameScene)?.OwnPlayerShop?.Visible == true ||
                (Scene as GameScene)?.PlayerShop?.Visible == true ||
                (Scene as GameScene)?.ChatInput?.Visible == true)
            {
                return true;
            }

            var controls = Scene.Controls.GetSnapshotArray();
            for (int i = controls.Length - 1; i >= 0; i--)
            {
                if (!controls[i].Visible)
                    continue;
                if (controls[i] is DialogControl ||
                    controls[i] is Client.Main.Controls.UI.Ornate.OrnateWindowControl ||
                    controls[i] is Character.CharacterInfoWindowControl ||
                    controls[i] is Skills.SkillSelectionPanel ||
                    controls[i] is MoveCommandWindow ||
                    controls[i] is Friends.MessengerWindowBase ||
                    controls[i] is Guild.GuildInfoWindow ||
                    controls[i] is Guild.GuildCreateWindow)
                    return true;
            }

            return false;
        }

        public override void Update(GameTime gameTime)
        {
            SyncLayoutFromSettingsIfNeeded();
            base.Update(gameTime);

            if (!Visible || Scene == null)
                return;

            var hero = (Scene as GameScene)?.Hero;
            if (hero == null || hero.IsDead || !hero.IsAlive())
            {
                if (_active)
                    ReleaseJoystick(null);
                return;
            }
            if (ShouldSuppressForOpenUi())
            {
                if (_active)
                    ReleaseJoystick(hero);
                return;
            }
            var touches = MuGame.Instance.Touch;
            bool pointerDown = false;
            Vector2 p = Vector2.Zero;

            // ── True Multi-Touch tracking on mobile (left thumb steers while right thumb attacks) ──
            if (_active && _activeTouchId >= 0)
            {
                for (int i = 0; i < touches.Count; i++)
                {
                    var t = touches[i];
                    if (t.Id == _activeTouchId)
                    {
                        if (t.State == TouchLocationState.Pressed || t.State == TouchLocationState.Moved)
                        {
                            var vp = MuGame.Instance.ConvertTouchToVirtual(t.Position);
                            p = new Vector2(vp.X, vp.Y);
                            pointerDown = true;
                        }
                        break;
                    }
                }
            }
            else if (!_active && touches.Count > 0)
            {
                for (int i = 0; i < touches.Count; i++)
                {
                    var t = touches[i];
                    if (t.State != TouchLocationState.Pressed && t.State != TouchLocationState.Moved)
                        continue;

                    var vp = MuGame.Instance.ConvertTouchToVirtual(t.Position);
                    var tp = new Vector2(vp.X, vp.Y);
                    if (CanActivateAt(tp, out bool floating))
                    {
                        _active = true;
                        _activeTouchId = t.Id;
                        _globalActiveTouchId = t.Id;
                        _isFloatingOrigin = floating;
                        _floatingCenter = Center;
                        _center = _floatingCenter;
                        p = tp;
                        pointerDown = true;
                        break;
                    }
                }
            }
            else
            {
                // Desktop / mouse fallback
                var mouse = MuGame.Instance.UiMouseState;
                var prev = MuGame.Instance.PrevUiMouseState;
                bool down = mouse.LeftButton == ButtonState.Pressed;
                bool prevDown = prev.LeftButton == ButtonState.Pressed;
                p = new Vector2(mouse.Position.X, mouse.Position.Y);
                pointerDown = down;

                if (!_active && down && !prevDown && CanActivateAt(p, out bool floating))
                {
                    _active = true;
                    _activeTouchId = -1;
                    _isFloatingOrigin = floating;
                    _floatingCenter = Center;
                    _center = _floatingCenter;
                }
            }

            _center = _active && _isFloatingOrigin ? _floatingCenter : Center;

            if (_active)
            {
                // Always consume mouse-emulated pointer while steering so Touch[0] never fires world click-to-move.
                Scene.SetMouseInputConsumed();

                if (!pointerDown)
                {
                    ReleaseJoystick(hero);
                    return;
                }

                // Stick vector (screen space, Y down), with soft center tether when pulled past the outer rim
                // so quick 180-degree reversals never require dragging across a huge dead diameter.
                Vector2 v = p - _center;
                float dist = v.Length();
                if (_isFloatingOrigin && dist > BaseRadius * 1.05f)
                {
                    Vector2 pullDir = v / dist;
                    Vector2 desiredCenter = p - pullDir * BaseRadius;
                    Vector2 rest = Center;
                    Vector2 offset = desiredCenter - rest;
                    float maxTether = BaseRadius * 0.45f;
                    float offLen = offset.Length();
                    if (offLen > maxTether)
                        offset = offset / offLen * maxTether;
                    _floatingCenter = rest + offset;
                    _center = _floatingCenter;
                    v = p - _center;
                    dist = v.Length();
                }

                float clamped = MathHelper.Clamp(dist, 0f, BaseRadius);
                Vector2 dir = dist > 0.0001f ? v / dist : Vector2.Zero;
                _knob = dir * clamped;

                float norm = clamped / BaseRadius; // 0..1
                if (norm < DeadZone || hero == null)
                {
                    CurrentWorldDirection = Vector2.Zero;
                    hero?.ClearQueuedSteps();
                    _lastDx = _lastDy = 0;
                    return;
                }

                Vector2 isoDir = new(dir.X + dir.Y, dir.X - dir.Y);
                if (isoDir.LengthSquared() > 0.0001f)
                    isoDir.Normalize();
                CurrentWorldDirection = isoDir;

                DriveMovement(hero, dir);
            }
        }

        // Synchronous 0-frame walk projection: project 3 tiles ahead and extend seamlessly
        // before reaching the final tile so running never stutters while keeping OpenMU server sync tight.
        private const int ProjectTiles = 3;
        private const double DirChangeCooldownMs = 40.0;
        private const double ContinuousExtendMs = 120.0;
        private int _lastDx, _lastDy;
        private Vector2 _lastTarget = new(-1, -1);
        private double _lastEmitMs;

        private static bool IsStepWalkable(WalkableWorldControl world, int fromX, int fromY, int dx, int dy)
        {
            int nx = fromX + dx;
            int ny = fromY + dy;
            if (nx < 0 || ny < 0 || nx >= Constants.TERRAIN_SIZE || ny >= Constants.TERRAIN_SIZE)
                return false;
            if (world == null)
                return true;
            if (!world.IsWalkable(new Vector2(nx, ny)))
                return false;
            // Corner-cut guard for diagonal steps so synchronous BuildDirectPath never clips walls.
            if (dx != 0 && dy != 0)
            {
                if (!world.IsWalkable(new Vector2(fromX + dx, fromY)) ||
                    !world.IsWalkable(new Vector2(fromX, fromY + dy)))
                    return false;
            }
            return true;
        }

        private static int TraceSteps(WalkableWorldControl world, int startX, int startY, int dx, int dy, out int lastX, out int lastY)
        {
            int steps = 0;
            lastX = startX;
            lastY = startY;
            for (int i = 1; i <= ProjectTiles; i++)
            {
                if (!IsStepWalkable(world, lastX, lastY, dx, dy))
                    break;
                lastX += dx;
                lastY += dy;
                steps++;
            }
            return steps;
        }

        private static bool TryFindNearestWalkableEscape(
            WalkableWorldControl world,
            int startX,
            int startY,
            int preferDx,
            int preferDy,
            int maxRadius,
            out int bestX,
            out int bestY)
        {
            bestX = startX;
            bestY = startY;
            bool found = false;
            int bestScore = int.MinValue;

            for (int r = 1; r <= maxRadius; r++)
            {
                for (int oy = -r; oy <= r; oy++)
                {
                    for (int ox = -r; ox <= r; ox++)
                    {
                        if (Math.Max(Math.Abs(ox), Math.Abs(oy)) != r)
                            continue;

                        int cx = startX + ox;
                        int cy = startY + oy;
                        if (cx < 0 || cy < 0 || cx >= Constants.TERRAIN_SIZE || cy >= Constants.TERRAIN_SIZE)
                            continue;
                        if (!world.IsWalkable(new Vector2(cx, cy)))
                            continue;

                        int score = ox * preferDx + oy * preferDy;
                        if (!found || score > bestScore)
                        {
                            found = true;
                            bestScore = score;
                            bestX = cx;
                            bestY = cy;
                        }
                    }
                }

                if (found)
                    return true;
            }

            return false;
        }

        private void DriveMovement(HeroObject hero, Vector2 screenDir)
        {
            float sx = screenDir.X;
            float sy = screenDir.Y;
            Vector2 raw = new(sx + sy, sx - sy);
            if (raw.LengthSquared() < 0.0001f)
                return;

            // Snap to 8-way direction cleanly using 22.5-degree sectors (tan(22.5°) ≈ 0.4142).
            float ax = MathF.Abs(raw.X);
            float ay = MathF.Abs(raw.Y);
            int dx = (ax >= ay * 0.4142f) ? Math.Sign(raw.X) : 0;
            int dy = (ay >= ax * 0.4142f) ? Math.Sign(raw.Y) : 0;
            if (dx == 0 && dy == 0)
                return;

            double nowMs = Environment.TickCount64;
            var loc = hero.Location;
            bool firstStep = _lastDx == 0 && _lastDy == 0;
            bool dirChanged = dx != _lastDx || dy != _lastDy;
            bool stopped = !hero.IsMoving;
            float distToLastTarget = _lastTarget.X >= 0
                ? MathF.Max(MathF.Abs(loc.X - _lastTarget.X), MathF.Abs(loc.Y - _lastTarget.Y))
                : 0f;
            bool nearEnd = distToLastTarget <= 1.5f;

            if (firstStep)
            {
                // Zero-latency first step on initial thumb press.
            }
            else if (dirChanged)
            {
                if ((nowMs - _lastEmitMs) < DirChangeCooldownMs)
                    return;
            }
            else if (!stopped)
            {
                if (!nearEnd || (nowMs - _lastEmitMs) < ContinuousExtendMs)
                    return;
            }

            var world = Scene?.World as WalkableWorldControl;
            int startX = (int)loc.X;
            int startY = (int)loc.Y;

            int usedDx = dx;
            int usedDy = dy;
            int steps = TraceSteps(world, startX, startY, usedDx, usedDy, out int lastX, out int lastY);

            // Wall-slide fallback: if diagonal is blocked, smoothly slide along the stronger free axis.
            if (steps == 0 && dx != 0 && dy != 0)
            {
                if (ax >= ay)
                {
                    steps = TraceSteps(world, startX, startY, dx, 0, out lastX, out lastY);
                    if (steps > 0) { usedDx = dx; usedDy = 0; }
                    else
                    {
                        steps = TraceSteps(world, startX, startY, 0, dy, out lastX, out lastY);
                        if (steps > 0) { usedDx = 0; usedDy = dy; }
                    }
                }
                else
                {
                    steps = TraceSteps(world, startX, startY, 0, dy, out lastX, out lastY);
                    if (steps > 0) { usedDx = 0; usedDy = dy; }
                    else
                    {
                        steps = TraceSteps(world, startX, startY, dx, 0, out lastX, out lastY);
                        if (steps > 0) { usedDx = dx; usedDy = 0; }
                    }
                }
            }

            if (steps == 0 && world != null && !world.IsWalkable(new Vector2(startX, startY)))
            {
                // Unstuck fallback: if standing on a client-unwalkable border tile, step 1 tile toward
                // the nearest walkable tile within radius 4 (preferring the joystick direction).
                if (TryFindNearestWalkableEscape(world, startX, startY, dx, dy, 4, out int escX, out int escY))
                {
                    usedDx = Math.Sign(escX - startX);
                    usedDy = Math.Sign(escY - startY);
                    lastX = startX + usedDx;
                    lastY = startY + usedDy;
                    steps = 1;
                }
            }

            if (steps == 0)
                return;

            var target = new Vector2(lastX, lastY);
            if (target == loc || (!dirChanged && !stopped && target == _lastTarget))
                return;

            _lastEmitMs = nowMs;
            _lastDx = usedDx;
            _lastDy = usedDy;
            _lastTarget = target;

            // Synchronous direct path (0-frame latency; corner collisions already verified above).
            hero.MoveTo(target, sendToServer: true, usePathfinding: false);
        }

        private bool IsSettingsWindowVisible()
        {
            if (Scene is GameScene gs &&
                (gs.IsMobileHudLayoutEditorOpen || gs.PauseMenu?.IsSettingsOpen == true))
            {
                return true;
            }

            if (Scene == null)
                return false;

            var controls = Scene.Controls.GetSnapshotArray();
            for (int i = controls.Length - 1; i >= 0; i--)
            {
                if (controls[i].Visible &&
                    controls[i] is PauseMenu.Settings.SettingsWindow)
                {
                    return true;
                }
            }
            return false;
        }

        public override void Draw(GameTime gameTime)
        {
            if (!Visible) return;
            SyncLayoutFromSettingsIfNeeded();
            bool previewingInSettings = false;
            if (ShouldSuppressForOpenUi())
            {
                if (!IsSettingsWindowVisible())
                    return;
                previewingInSettings = true;
            }

            var pixel = GraphicsManager.Instance?.Pixel;
            var sb = GraphicsManager.Instance?.Sprite;
            if (pixel == null || sb == null) return;

            _center = _active && _isFloatingOrigin ? _floatingCenter : Center;
            Vector2 knobPos = _center + (_active ? _knob : Vector2.Zero);

            float userOpacity = MathHelper.Clamp(Constants.MOBILE_CONTROLS_OPACITY, 0.40f, 1.00f);
            float alpha = (_active ? 1.0f : (previewingInSettings ? 0.90f : 0.62f)) * userOpacity;

            // Arte real do Dragon Havoc, se carregada; senão desenho procedural.
            if (_texBase != null && !_texBase.IsDisposed && _texKnob != null && !_texKnob.IsDisposed)
            {
                var baseRect = CenteredRect(_center, BaseRadius);
                var knobRect = CenteredRect(knobPos, KnobRadius);
                sb.Draw(_texBase, baseRect, Color.White * alpha);
                // Crisp outer border ring around the movement wheel
                DrawRing(sb, pixel, _center, BaseRadius + 2f, 2f, new Color(14, 16, 22) * (alpha * 0.85f));
                Color ringColor = _active
                    ? new Color(235, 200, 120) * alpha
                    : new Color(195, 175, 130) * (alpha * 0.9f);
                DrawRing(sb, pixel, _center, BaseRadius + 0.5f, 2.5f, ringColor);
                sb.Draw(_texKnob, knobRect, Color.White * alpha);
            }
            else
            {
                // Fallback procedural (sprite ausente).
                DrawRing(sb, pixel, _center, BaseRadius, 3f, new Color(230, 230, 235) * (alpha * 0.9f));
                DrawDisc(sb, pixel, _center, BaseRadius - 3f, new Color(20, 24, 30) * (alpha * 0.5f));
                DrawTick(sb, pixel, _center, BaseRadius);
                DrawDisc(sb, pixel, knobPos, KnobRadius, new Color(60, 70, 85) * alpha);
                DrawRing(sb, pixel, knobPos, KnobRadius, 3f, new Color(235, 200, 120) * alpha);
                DrawDisc(sb, pixel, knobPos, KnobRadius * 0.5f, new Color(235, 200, 120) * (alpha * 0.6f));
            }

            base.Draw(gameTime);
        }

        private static Rectangle CenteredRect(Vector2 center, float radius)
            => new((int)(center.X - radius), (int)(center.Y - radius), (int)(radius * 2f), (int)(radius * 2f));

        // ── Helpers de desenho (círculos com o pixel branco) ─────────────
        private static void DrawDisc(SpriteBatch sb, Texture2D pixel, Vector2 c, float r, Color color)
        {
            int ir = (int)r;
            for (int y = -ir; y <= ir; y++)
            {
                int half = (int)MathF.Sqrt(r * r - y * y);
                sb.Draw(pixel, new Rectangle((int)(c.X - half), (int)(c.Y + y), half * 2, 1), color);
            }
        }

        private static void DrawRing(SpriteBatch sb, Texture2D pixel, Vector2 c, float r, float thickness, Color color)
        {
            float rIn = r - thickness;
            int ir = (int)r;
            for (int y = -ir; y <= ir; y++)
            {
                float yy = y;
                float outer = r * r - yy * yy;
                if (outer < 0) continue;
                int xo = (int)MathF.Sqrt(outer);
                float innerSq = rIn * rIn - yy * yy;
                if (innerSq <= 0)
                {
                    sb.Draw(pixel, new Rectangle((int)(c.X - xo), (int)(c.Y + y), xo * 2, 1), color);
                }
                else
                {
                    int xi = (int)MathF.Sqrt(innerSq);
                    sb.Draw(pixel, new Rectangle((int)(c.X - xo), (int)(c.Y + y), xo - xi, 1), color);
                    sb.Draw(pixel, new Rectangle((int)(c.X + xi), (int)(c.Y + y), xo - xi, 1), color);
                }
            }
        }

        private static void DrawTick(SpriteBatch sb, Texture2D pixel, Vector2 c, float r)
        {
            var col = new Color(200, 200, 210) * 0.25f;
            int len = 10;
            // topo, base, esq, dir
            sb.Draw(pixel, new Rectangle((int)c.X - 1, (int)(c.Y - r + 4), 2, len), col);
            sb.Draw(pixel, new Rectangle((int)c.X - 1, (int)(c.Y + r - 4 - len), 2, len), col);
            sb.Draw(pixel, new Rectangle((int)(c.X - r + 4), (int)c.Y - 1, len, 2), col);
            sb.Draw(pixel, new Rectangle((int)(c.X + r - 4 - len), (int)c.Y - 1, len, 2), col);
        }
    }
}
