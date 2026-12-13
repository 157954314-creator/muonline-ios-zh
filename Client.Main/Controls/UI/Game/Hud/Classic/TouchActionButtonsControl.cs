using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Client.Data.ATT;
using Client.Main.Content;
using Client.Main.Controllers;
using Client.Main.Controls.UI;
using Client.Main.Core.Client;
using Client.Main.Core.Models;
using Client.Main.Core.Utilities;
using Client.Main.Objects;
using Client.Main.Objects.Player;
using Client.Main.Scenes;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Microsoft.Xna.Framework.Input.Touch;

namespace Client.Main.Controls.UI.Game.Hud
{
    /// <summary>
    /// Customizable mobile right-hand combat &amp; skill cluster inspired by Honor of Kings (王者荣耀).
    /// Supports:
    /// - Layout presets: 0 = 王者四键 (4-skill MOBA arc), 1 = 王者三键 (3-skill large MOBA arc), 2 = 经典七键 (7-skill double arc)
    /// - Dual target micro-buttons hugging Basic Attack: [补刀] (monster-only) + [锁敌] (PvP target cycle/lock)
    /// - Directional skill aiming wheel on press-and-drag + [松手取消施法] cancel zone
    /// - Full position, scale, and opacity customization via Settings or MobileHudLayoutEditorControl
    /// </summary>
    public sealed class TouchActionButtonsControl : UIControl
    {
        private const string AttackTexPath = "Interface/DH/mi_attack.OZP";
        private const string SkillFrameTexPath = "Interface/DH/mi_skill_frame.OZP";
        private const string SkillGlowTexPath = "Interface/DH/mi_skill_glow.OZP";
        private const string SocketRingTexPath = "Interface/SkillWin/socket_ring.OZP";
        private const string HoleBaseTexPath = "Interface/SkillWin/hole_base.OZP";
        private const string HoleGlowTexPath = "Interface/SkillWin/hole_glow.OZP";
        private const string AttackRingTexPath = "Interface/SkillWin/attack_ring.OZP";
        private const string AttackIconTexPath = "Interface/SkillWin/attack_icon.OZP";

        private const int ResetSize = 54;
        private const float PrefabScale = 0.80f;
        private static readonly int ClassicAttackSize = (int)(142f * PrefabScale);
        private static readonly int ClassicSkillSize = (int)(77f * PrefabScale);
        private static readonly Vector2 ClassicResetCenter = new(-320f, 58f);
        private static readonly Vector2 ClassicAttackCenter = new(-104.0f * PrefabScale, 131.0f * PrefabScale);

        private const int SkillCount = 7;
        private static readonly Vector2[] SkillArcRaw =
        {
            new(-46.0f,   278.0f),
            new(-140.0f,  244.8f),
            new(-213.8f,  174.8f),
            new(-260.0f,  81.4f),
            new(-134.9f,  343.6f),
            new(-236.2f,  272.0f),
            new(-307.0f,  170.9f),
        };

        // Honor of Kings concentric skill angles (degrees in screen space: 180° = left, 270° = up)
        private static readonly float[] HokFourSkillAnglesDeg = { 179f, 209f, 239f, 269f };
        private static readonly float[] HokThreeSkillAnglesDeg = { 180f, 222f, 264f };

        private Texture2D _texAttack;
        private Texture2D _texSkillFrame;
        private Texture2D _texSkillGlow;
        private Texture2D _texSocketRing;
        private Texture2D _texHoleBase;
        private Texture2D _texHoleGlow;
        private Texture2D _texAttackRing;
        private Texture2D _texAttackIcon;
        private Texture2D _medallionGold;
        private Texture2D _medallionSafe;
        private Texture2D _medallionPk;
        private Texture2D _medallionCyan;
        private UiThemeId _loadedTheme = (UiThemeId)(-1);

        private Rectangle _attackRect;
        private Rectangle _minionAttackRect; // [补刀] Monster-only attack (lower-left of Basic Attack)
        private Rectangle _resetRect;        // [锁敌] PvP target cycle/lock (upper-right of Basic Attack) or Classic Reset
        private Rectangle _pkModeRect;       // [和平/PK] toggle
        private Rectangle _pickupRect;       // [拾取] manual loot
        private Rectangle _rebindRect;       // [换技] quick skill slot rebind toggle
        private Rectangle _cancelSkillRect;  // [松手取消施法] drag-to-cancel zone
        private Rectangle _clusterBounds;
        private readonly Rectangle[] _skillRects = new Rectangle[SkillCount];

        private bool _attackPressed;
        private bool _minionPressed;
        private double _lastBasicAttackSec;
        private double _attackPressStartSec;
        private bool _attackEngagedAction;
        private bool _attackLongPressHandled;
        private bool _pkPressed;
        private bool _lockPressed;
        private bool _pickupPressed;
        private bool _rebindPressed;
        private bool _rebindMode;

        private bool _prevAttackPressed;
        private bool _prevMinionPressed;
        private bool _prevPkPressed;
        private bool _prevLockPressed;
        private bool _prevPickupPressed;
        private bool _prevRebindPressed;

        // Honor of Kings skill press / hold / directional drag-aim state
        private int _pressedSkill = -1;
        private int _aimingSlot = -1;
        private int _skillTouchId = -1; // >=0 touch id, -2 mouse fallback, -1 idle
        private Vector2 _aimStartPos;
        private Vector2 _aimDragOffset;
        private double _pressStartSec;
        private bool _isDraggingAim;
        private bool _isOverCancelZone;
        private bool _holdCastStarted;

        private ushort _pendingManualPickupRawId;
        private Vector2 _pendingManualPickupTile;
        private double _pendingManualPickupExpireSec;

        public float MasterAlpha { get; set; } = 1f;

        private static int EffectiveLayoutMode => Math.Clamp(Constants.MOBILE_SKILL_LAYOUT_MODE, 0, 2);
        private static float EffectiveScale => MathHelper.Clamp(Constants.MOBILE_SKILL_SCALE, 0.70f, 1.50f);
        private static float EffectiveOffsetX => MathHelper.Clamp(Constants.MOBILE_SKILL_OFFSET_X, -64f, 260f);
        private static float EffectiveOffsetY => MathHelper.Clamp(Constants.MOBILE_SKILL_OFFSET_Y, -80f, 240f);
        private static float EffectiveOpacity => MathHelper.Clamp(Constants.MOBILE_CONTROLS_OPACITY, 0.40f, 1.00f);

        private static bool IsHokMode => EffectiveLayoutMode != 2;

        public TouchActionButtonsControl()
        {
            Interactive = true;
            AutoViewSize = false;
            int w = 420;
            int h = 380;
            ControlSize = new Point(w, h);
            ViewSize = new Point(w, h);
            X = UiScaler.VirtualSize.X - w;
            Y = UiScaler.VirtualSize.Y - h;
        }

        public override async Task Load()
        {
            await base.Load();
            if (_loadedTheme == UiThemeManager.CurrentId)
                return;
            try { _texAttack = await UiThemeManager.LoadThemeTextureAsync(AttackTexPath); } catch { _texAttack = null; }
            try { _texSkillFrame = await UiThemeManager.LoadThemeTextureAsync(SkillFrameTexPath); } catch { _texSkillFrame = null; }
            try { _texSkillGlow = await UiThemeManager.LoadThemeTextureAsync(SkillGlowTexPath); } catch { _texSkillGlow = null; }
            try { _texSocketRing = await UiThemeManager.LoadThemeTextureAsync(SocketRingTexPath); } catch { _texSocketRing = null; }
            try { _texHoleBase = await UiThemeManager.LoadThemeTextureAsync(HoleBaseTexPath); } catch { _texHoleBase = null; }
            try { _texHoleGlow = await UiThemeManager.LoadThemeTextureAsync(HoleGlowTexPath); } catch { _texHoleGlow = null; }
            try { _texAttackRing = await UiThemeManager.LoadThemeTextureAsync(AttackRingTexPath); } catch { _texAttackRing = null; }
            try { _texAttackIcon = await UiThemeManager.LoadThemeTextureAsync(AttackIconTexPath); } catch { _texAttackIcon = null; }
            _loadedTheme = UiThemeManager.CurrentId;
        }

        private bool IsModernOverlay => UiThemeManager.CurrentId == UiThemeId.Modern;

        protected override void OnScreenSizeChanged()
        {
            base.OnScreenSizeChanged();
            LayoutButtons();
        }

        internal Rectangle GetClusterBoundsForLayoutEditor()
        {
            LayoutButtons();
            return _clusterBounds;
        }

        private void LayoutButtons()
        {
            bool modernOverlay = IsModernOverlay;
            int mode = EffectiveLayoutMode;
            float s = EffectiveScale;
            float offX = EffectiveOffsetX;
            float offY = EffectiveOffsetY;

            // Aspect-ratio-adaptive ergonomic right-thumb anchor:
            // clears the bottom HUD dock cleanly (+22~25px breathing room), clears the MP orb on 16:9 & 4:3,
            // and pulls naturally inward away from curved bezels/Android back-swipe zones on 19.5:9~21:9 phones.
            int vw = UiScaler.VirtualSize.X > 0 ? UiScaler.VirtualSize.X : Constants.BASE_UI_WIDTH;
            int vh = UiScaler.VirtualSize.Y > 0 ? UiScaler.VirtualSize.Y : Constants.BASE_UI_HEIGHT;
            int extraW = Math.Max(0, vw - 1280);
            int adaptiveRightPad = (modernOverlay ? 12 : 10) + Math.Clamp((int)MathF.Round(extraW * 0.13f), 0, 48);
            int baseLift = modernOverlay ? 92 : 78;
            int safeRight = UiScaler.SafeInsetRight;

            float clusterSpanW = (mode == 2 ? 350f : 292f) * s;
            float clusterSpanH = (mode == 2 ? 355f : 382f) * s;

            float cornerX = Math.Clamp(
                vw - safeRight - adaptiveRightPad - offX,
                clusterSpanW + 8f,
                vw - 4f);
            float cornerY = Math.Clamp(
                vh - baseLift - offY,
                clusterSpanH + 16f,
                vh - 6f);

            int ctrlW = (int)MathF.Ceiling(clusterSpanW + 24f);
            int ctrlH = (int)MathF.Ceiling(clusterSpanH + 24f);
            ControlSize = new Point(ctrlW, ctrlH);
            ViewSize = new Point(ctrlW, ctrlH);
            X = (int)MathF.Round(cornerX - ctrlW);
            Y = (int)MathF.Round(cornerY - ctrlH);

            for (int i = 0; i < _skillRects.Length; i++)
                _skillRects[i] = Rectangle.Empty;

            if (mode != 2)
            {
                // ── PK-Focused Ergonomic Right-Thumb Combat Cluster ──────────────────────
                // Large Basic Attack + oversized 1-4 PK skill fan; infrequent [和平/PK] and [拾取]
                // sit on an isolated upper-right shelf well above Skill 4 so they never interfere with 1-4.
                var ac = new Vector2(cornerX - 64f * s, cornerY - 54f * s);
                _attackRect = CenteredRect(ac, 46f * s);

                // [补刀] and [换技] removed to eliminate clutter; tap bottom skill bar or long-press an idle/safe-zone skill slot to rebind.
                _minionAttackRect = Rectangle.Empty;
                _rebindRect = Rectangle.Empty;

                // Oversized PK skill fan (74px for 4-skill, 80px for 3-skill) with crisp ~9px spacing
                if (mode == 0)
                {
                    float arcR = 160f * s;
                    float skillHalf = 37f * s;
                    for (int i = 0; i < 4; i++)
                    {
                        float rad = MathHelper.ToRadians(HokFourSkillAnglesDeg[i]);
                        var sc = ac + new Vector2(MathF.Cos(rad), MathF.Sin(rad)) * arcR;
                        _skillRects[i] = CenteredRect(sc, skillHalf);
                    }
                }
                else
                {
                    float arcR = 158f * s;
                    float skillHalf = 40f * s;
                    for (int i = 0; i < 3; i++)
                    {
                        float rad = MathHelper.ToRadians(HokThreeSkillAnglesDeg[i]);
                        var sc = ac + new Vector2(MathF.Cos(rad), MathF.Sin(rad)) * arcR;
                        _skillRects[i] = CenteredRect(sc, skillHalf);
                    }
                }

                // PK-only [锁敌] tucked cleanly on the right pocket between Basic Attack and Skill 4
                _resetRect = CenteredRect(new Vector2(cornerX - 28f * s, cornerY - 138f * s), 26f * s);

                // Infrequent [和平/PK] and [拾取] parked on an isolated upper-right shelf well above Skill 4
                // so frantic thumb sweeps across 1-2-3-4 never accidentally clip them.
                _pkModeRect = CenteredRect(new Vector2(cornerX - 30f * s, cornerY - 294f * s), 25f * s);
                _pickupRect = CenteredRect(new Vector2(cornerX - 30f * s, cornerY - 356f * s), 25f * s);
            }
            else
            {
                // ── Classic 7-Skill Double-Arc Layout (with custom scale & offset) ─────
                _minionAttackRect = Rectangle.Empty;
                _rebindRect = Rectangle.Empty;

                var classicAc = new Vector2(cornerX + ClassicAttackCenter.X * s, cornerY - ClassicAttackCenter.Y * s);
                _attackRect = CenteredRect(classicAc, ClassicAttackSize * s * 0.5f);

                var resetCenter = new Vector2(cornerX + ClassicResetCenter.X * s, cornerY - ClassicResetCenter.Y * s);
                _resetRect = CenteredRect(resetCenter, ResetSize * s * 0.5f);
                _pickupRect = CenteredRect(new Vector2(cornerX + ClassicResetCenter.X * s, cornerY - (ClassicResetCenter.Y + 64f) * s), ResetSize * s * 0.5f);
                _pkModeRect = CenteredRect(new Vector2(cornerX + ClassicResetCenter.X * s, cornerY - (ClassicResetCenter.Y + 128f) * s), ResetSize * s * 0.5f);

                for (int i = 0; i < SkillArcRaw.Length; i++)
                {
                    Vector2 raw = SkillArcRaw[i] * PrefabScale * s;
                    var c = new Vector2(cornerX + raw.X, cornerY - raw.Y);
                    _skillRects[i] = CenteredRect(c, ClassicSkillSize * s * 0.5f);
                }
            }

            // [松手取消施法] zone positioned comfortably above the skill arc (left of the upper-right [和平/拾取] shelf)
            int cancelW = 148;
            int cancelH = 44;
            int cancelX = Math.Clamp((int)MathF.Round(cornerX - 215f * s - cancelW * 0.5f), 160, Math.Max(160, UiScaler.VirtualSize.X - cancelW - 24));
            int cancelY = Math.Max(56, (int)MathF.Round(cornerY - (mode == 2 ? 360f : 308f) * s));
            _cancelSkillRect = new Rectangle(cancelX, cancelY, cancelW, cancelH);

            ComputeClusterBounds();
        }

        private void ComputeClusterBounds()
        {
            Rectangle union = _attackRect;
            int visible = VisibleCount;
            for (int i = 0; i < visible && i < _skillRects.Length; i++)
            {
                if (_skillRects[i] != Rectangle.Empty)
                    union = UnionRect(union, _skillRects[i]);
            }
            if (_minionAttackRect != Rectangle.Empty) union = UnionRect(union, _minionAttackRect);
            if (_resetRect != Rectangle.Empty) union = UnionRect(union, _resetRect);
            if (_pickupRect != Rectangle.Empty) union = UnionRect(union, _pickupRect);
            if (_pkModeRect != Rectangle.Empty) union = UnionRect(union, _pkModeRect);
            if (_rebindRect != Rectangle.Empty) union = UnionRect(union, _rebindRect);
            _clusterBounds = Expand(union, 8);
        }

        private static Rectangle UnionRect(Rectangle a, Rectangle b)
        {
            if (a == Rectangle.Empty) return b;
            if (b == Rectangle.Empty) return a;
            int left = Math.Min(a.Left, b.Left);
            int top = Math.Min(a.Top, b.Top);
            int right = Math.Max(a.Right, b.Right);
            int bottom = Math.Max(a.Bottom, b.Bottom);
            return new Rectangle(left, top, right - left, bottom - top);
        }

        private IReadOnlyList<SkillEntryState> Skills =>
            (Scene as GameScene)?.ModernHud?.HotbarSkills ?? Array.Empty<SkillEntryState>();

        private int VisibleCount
        {
            get
            {
                int mode = EffectiveLayoutMode;
                if (mode == 0) return 4;
                if (mode == 1) return 3;
                return Math.Min(SkillCount, (Scene as GameScene)?.ModernHud?.VisibleSkillCount ?? SkillCount);
            }
        }

        private void ResetInputStates()
        {
            _attackPressed = false;
            _attackEngagedAction = false;
            _attackLongPressHandled = false;
            _minionPressed = false;
            _pkPressed = false;
            _lockPressed = false;
            _pickupPressed = false;
            _rebindPressed = false;
            _pressedSkill = -1;
            _aimingSlot = -1;
            _skillTouchId = -1;
            _isDraggingAim = false;
            _isOverCancelZone = false;
            _holdCastStarted = false;
        }

        private static bool HasBlockingPanelOpen(GameScene gs)
        {
            if (gs.GuildInfo?.Visible == true || gs.GuildCreate?.Visible == true ||
                gs.InventoryControl?.Visible == true || gs.CharacterInfoWindow?.Visible == true ||
                gs.OwnPlayerShop?.Visible == true || gs.PlayerShop?.Visible == true ||
                gs.ChatInput?.Visible == true ||
                VaultControl.Instance?.Visible == true ||
                NpcShopControl.IsOpen || ChaosMixControl.Instance?.Visible == true ||
                Trade.TradeControl.Instance?.Visible == true ||
                BloodCastleEnterControl.Instance?.Visible == true ||
                DevilSquareEnterControl.Instance?.Visible == true)
            {
                return true;
            }

            var controls = gs.Controls.GetSnapshotArray();
            for (int i = controls.Length - 1; i >= 0; i--)
            {
                if (!controls[i].Visible)
                    continue;
                if (controls[i] is DialogControl ||
                    controls[i] is Client.Main.Controls.UI.Ornate.OrnateWindowControl ||
                    controls[i] is Friends.MessengerWindowBase ||
                    controls[i] is MoveCommandWindow ||
                    controls[i] is Skills.SkillSelectionPanel ||
                    controls[i] is XShop.XShopWindow ||
                    controls[i] is Market.MarketWindow)
                    return true;
            }

            return false;
        }

        public override void Update(GameTime gameTime)
        {
            base.Update(gameTime);
            if (!Visible || Scene is not GameScene gs)
                return;

            LayoutButtons();

            if (gs.IsMobileHudLayoutEditorOpen || gs.PauseMenu?.IsSettingsOpen == true || HasBlockingPanelOpen(gs))
            {
                ResetInputStates();
                return;
            }

            double nowSec = gameTime.TotalGameTime.TotalSeconds;
            UpdatePendingManualPickup(gs, nowSec);

            if (MasterAlpha < 0.95f)
            {
                ResetInputStates();
                return;
            }

            var skills = Skills;
            var touches = MuGame.Instance.Touch;
            int visible = VisibleCount;
            bool hokMode = IsHokMode;

            // 1. Update active Honor-of-Kings skill aiming / hold finger first so sliding outside
            //    the skill button keeps aiming smoothly without triggering neighboring buttons!
            if (_aimingSlot >= 0)
            {
                UpdateActiveSkillAim(gs, skills, touches, nowSec);
            }

            // 2. Scan remaining touches (ignoring the left joystick finger and active skill-aim finger)
            bool down = false;
            int newSkillPress = -1;
            int newSkillTouchId = -1;
            Vector2 newSkillTouchPos = Vector2.Zero;

            bool hitAttack = false;
            bool hitMinion = false;
            bool hitPk = false;
            bool hitLock = false;
            bool hitPickup = false;
            bool hitRebind = false;

            bool canLockPvp = !hokMode || IsPvpLockAvailable(gs);
            const int AuxHitPad = 6;

            if (touches.Count > 0)
            {
                for (int tIdx = 0; tIdx < touches.Count; tIdx++)
                {
                    var t = touches[tIdx];
                    if (t.Id == VirtualJoystickControl.ActiveTouchId || t.Id == _skillTouchId)
                        continue;
                    if (t.State != TouchLocationState.Pressed && t.State != TouchLocationState.Moved)
                        continue;

                    Point tp = MuGame.Instance.ConvertTouchToVirtual(t.Position);

                    if (_aimingSlot < 0 && t.State == TouchLocationState.Pressed)
                    {
                        for (int i = 0; i < visible && i < _skillRects.Length; i++)
                        {
                            if (_skillRects[i] != Rectangle.Empty && _skillRects[i].Contains(tp))
                            {
                                newSkillPress = i;
                                newSkillTouchId = t.Id;
                                newSkillTouchPos = tp.ToVector2();
                                break;
                            }
                        }
                        if (newSkillPress >= 0)
                        {
                            down = true;
                            continue;
                        }
                    }

                    if (_rebindRect != Rectangle.Empty && _rebindRect.Contains(tp)) { hitRebind = true; down = true; continue; }
                    if (_pickupRect != Rectangle.Empty && Expand(_pickupRect, AuxHitPad).Contains(tp)) { hitPickup = true; down = true; continue; }
                    if (_pkModeRect != Rectangle.Empty && Expand(_pkModeRect, AuxHitPad).Contains(tp)) { hitPk = true; down = true; continue; }
                    if (canLockPvp && _resetRect != Rectangle.Empty && Expand(_resetRect, AuxHitPad).Contains(tp)) { hitLock = true; down = true; continue; }
                    if (_minionAttackRect != Rectangle.Empty && _minionAttackRect.Contains(tp)) { hitMinion = true; down = true; continue; }
                    if (_attackRect.Contains(tp)) { hitAttack = true; down = true; }
                }
            }
            else if (_aimingSlot < 0)
            {
                var mouse = MuGame.Instance.UiMouseState;
                var prevMouse = MuGame.Instance.PrevUiMouseState;
                down = mouse.LeftButton == ButtonState.Pressed;
                bool justDown = down && prevMouse.LeftButton == ButtonState.Released;
                var p = mouse.Position;

                if (down)
                {
                    if (justDown)
                    {
                        for (int i = 0; i < visible && i < _skillRects.Length; i++)
                        {
                            if (_skillRects[i] != Rectangle.Empty && _skillRects[i].Contains(p))
                            {
                                newSkillPress = i;
                                newSkillTouchId = -2;
                                newSkillTouchPos = p.ToVector2();
                                break;
                            }
                        }
                    }

                    if (newSkillPress < 0)
                    {
                        hitRebind = _rebindRect != Rectangle.Empty && _rebindRect.Contains(p);
                        hitPickup = !hitRebind && _pickupRect != Rectangle.Empty && Expand(_pickupRect, AuxHitPad).Contains(p);
                        hitPk = !hitRebind && !hitPickup && _pkModeRect != Rectangle.Empty && Expand(_pkModeRect, AuxHitPad).Contains(p);
                        hitLock = !hitRebind && !hitPickup && !hitPk && canLockPvp && _resetRect != Rectangle.Empty && Expand(_resetRect, AuxHitPad).Contains(p);
                        hitMinion = !hitRebind && !hitPickup && !hitPk && !hitLock && _minionAttackRect != Rectangle.Empty && _minionAttackRect.Contains(p);
                        hitAttack = !hitRebind && !hitPickup && !hitPk && !hitLock && !hitMinion && _attackRect.Contains(p);
                    }
                }
            }

            if (newSkillPress >= 0)
            {
                Scene.SetMouseInputConsumed();
                _pendingManualPickupRawId = 0;
                SkillEntryState skill = newSkillPress < skills.Count ? skills[newSkillPress] : null;
                if (_rebindMode || skill == null)
                {
                    _rebindMode = false;
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    gs.ModernHud?.BeginSkillAssignment(newSkillPress);
                }
                else
                {
                    BeginSkillAim(newSkillPress, newSkillTouchId, newSkillTouchPos, nowSec);
                }
            }

            bool attackJustPressed = hitAttack && !_prevAttackPressed;
            bool minionJustPressed = hitMinion && !_prevMinionPressed;
            bool pkJustPressed = hitPk && !_prevPkPressed;
            bool lockJustPressed = hitLock && !_prevLockPressed;
            bool pickupJustPressed = hitPickup && !_prevPickupPressed;
            bool rebindJustPressed = hitRebind && !_prevRebindPressed;

            _attackPressed = hitAttack;
            _minionPressed = hitMinion;
            _pkPressed = hitPk;
            _lockPressed = hitLock;
            _pickupPressed = hitPickup;
            _rebindPressed = hitRebind;
            _pressedSkill = _aimingSlot;

            _prevAttackPressed = hitAttack;
            _prevMinionPressed = hitMinion;
            _prevPkPressed = hitPk;
            _prevLockPressed = hitLock;
            _prevPickupPressed = hitPickup;
            _prevRebindPressed = hitRebind;

            if (!hitAttack)
            {
                _attackEngagedAction = false;
                _attackLongPressHandled = false;
            }

            if (rebindJustPressed)
            {
                Scene.SetMouseInputConsumed();
                _rebindMode = !_rebindMode;
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
            }
            else if (pickupJustPressed)
            {
                Scene.SetMouseInputConsumed();
                _rebindMode = false;
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                DoManualPickup(gs, nowSec);
            }
            else if (pkJustPressed)
            {
                Scene.SetMouseInputConsumed();
                _rebindMode = false;
                gs.TogglePkMode();
            }
            else if (lockJustPressed)
            {
                Scene.SetMouseInputConsumed();
                _rebindMode = false;
                if (hokMode || IsModernOverlay)
                    gs.CyclePvpTarget();
                else
                    gs.ModernHud?.ResetActiveSkillSet();
            }
            else if (hitMinion && down)
            {
                Scene.SetMouseInputConsumed();
                _rebindMode = false;
                _pendingManualPickupRawId = 0;
                if (minionJustPressed || (nowSec - _lastBasicAttackSec >= 0.25))
                {
                    _lastBasicAttackSec = nowSec;
                    DoMonsterOnlyAttack(gs);
                }
            }
            else if (hitAttack && down)
            {
                Scene.SetMouseInputConsumed();
                _rebindMode = false;
                _pendingManualPickupRawId = 0;

                if (attackJustPressed)
                {
                    _attackPressStartSec = nowSec;
                    _attackEngagedAction = false;
                    _attackLongPressHandled = false;
                }

                if (!_attackLongPressHandled)
                {
                    bool inSafeZone = IsHeroInSafeZone(gs);
                    if ((inSafeZone || !_attackEngagedAction) && (nowSec - _attackPressStartSec) >= 0.55)
                    {
                        _attackLongPressHandled = true;
                        SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                        gs.ModernHud?.BeginPrimaryAttackSkillAssignment();
                    }
                    else if (!inSafeZone)
                    {
                        SkillEntryState primarySkill = gs.ModernHud?.PrimaryAttackSkill;
                        if (primarySkill != null)
                        {
                            if (attackJustPressed || (nowSec - _attackPressStartSec) >= 0.12)
                            {
                                bool castOk = gs.SkillController?.CastSkillFromTouch(
                                    primarySkill,
                                    gs.JoystickWorldDirection,
                                    attackJustPressed || !_attackEngagedAction,
                                    null) == true;
                                if (castOk)
                                    _attackEngagedAction = true;
                            }
                        }
                        else if (attackJustPressed || (nowSec - _lastBasicAttackSec >= 0.25))
                        {
                            _lastBasicAttackSec = nowSec;
                            if (DoPrimaryAttack(gs))
                                _attackEngagedAction = true;
                        }
                    }
                }
            }
            else if (down && (hitRebind || hitPk || hitLock || hitPickup))
            {
                Scene.SetMouseInputConsumed();
            }
        }

        private void BeginSkillAim(int slotIndex, int touchId, Vector2 touchVirtualPos, double nowSec)
        {
            _aimingSlot = slotIndex;
            _pressedSkill = slotIndex;
            _skillTouchId = touchId;
            _aimStartPos = Mid(_skillRects[slotIndex]);
            _aimDragOffset = Vector2.Zero;
            _pressStartSec = nowSec;
            _isDraggingAim = false;
            _isOverCancelZone = false;
            _holdCastStarted = false;
        }

        private void UpdateActiveSkillAim(GameScene gs, IReadOnlyList<SkillEntryState> skills, TouchCollection touches, double nowSec)
        {
            Scene.SetMouseInputConsumed();
            SkillEntryState skill = (_aimingSlot >= 0 && _aimingSlot < skills.Count) ? skills[_aimingSlot] : null;
            if (skill == null)
            {
                ResetSkillAim();
                return;
            }

            bool stillDown = false;
            Vector2 curPos = _aimStartPos + _aimDragOffset;

            if (_skillTouchId >= 0)
            {
                for (int i = 0; i < touches.Count; i++)
                {
                    var t = touches[i];
                    if (t.Id != _skillTouchId)
                        continue;
                    curPos = MuGame.Instance.ConvertTouchToVirtual(t.Position).ToVector2();
                    stillDown = t.State == TouchLocationState.Pressed || t.State == TouchLocationState.Moved;
                    break;
                }
            }
            else if (_skillTouchId == -2)
            {
                var mouse = MuGame.Instance.UiMouseState;
                curPos = mouse.Position.ToVector2();
                stillDown = mouse.LeftButton == ButtonState.Pressed;
            }

            float s = EffectiveScale;
            float aimWheelR = 68f * s;
            float dragThreshold = 18f * s;

            Vector2 delta = curPos - _aimStartPos;
            float dist = delta.Length();
            if (dist > dragThreshold)
                _isDraggingAim = true;

            _aimDragOffset = dist > aimWheelR && dist > 0.001f
                ? (delta / dist) * aimWheelR
                : delta;

            _isOverCancelZone = _isDraggingAim && Expand(_cancelSkillRect, 14).Contains(curPos.ToPoint());

            if (stillDown)
            {
                // Long-press (0.55s) without dragging when not actively casting (e.g., in safe zone) opens skill picker.
                if (!_isDraggingAim && !_holdCastStarted && (nowSec - _pressStartSec) >= 0.55)
                {
                    int slotToRebind = _aimingSlot;
                    ResetSkillAim();
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    gs.ModernHud?.BeginSkillAssignment(slotToRebind);
                    return;
                }

                // Stationary press-and-hold engages continuous MU skill casting (Evil Spirit, Twisting Slash, etc.)
                if (!_isDraggingAim && (nowSec - _pressStartSec) >= 0.12)
                {
                    bool castOk = gs.SkillController?.CastSkillFromTouch(skill, gs.JoystickWorldDirection, !_holdCastStarted, null) == true;
                    if (castOk)
                        _holdCastStarted = true;
                }
                return;
            }

            // Finger / mouse button released!
            if (_isOverCancelZone)
            {
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
            }
            else if (_isDraggingAim && _aimDragOffset.LengthSquared() > 4f)
            {
                Vector2 isoDir = new(_aimDragOffset.X + _aimDragOffset.Y, _aimDragOffset.X - _aimDragOffset.Y);
                if (isoDir.LengthSquared() > 0.0001f)
                    isoDir.Normalize();
                gs.SkillController?.CastSkillFromTouch(skill, gs.JoystickWorldDirection, justPressed: true, explicitAimWorldDirection: isoDir);
            }
            else if (!_holdCastStarted)
            {
                gs.SkillController?.CastSkillFromTouch(skill, gs.JoystickWorldDirection, justPressed: true, explicitAimWorldDirection: null);
            }

            ResetSkillAim();
        }

        private void ResetSkillAim()
        {
            _aimingSlot = -1;
            _pressedSkill = -1;
            _skillTouchId = -1;
            _aimDragOffset = Vector2.Zero;
            _isDraggingAim = false;
            _isOverCancelZone = false;
            _holdCastStarted = false;
        }

        private void DoManualPickup(GameScene gs, double nowSec)
        {
            var hero = gs.Hero;
            var scope = MuGame.Network?.GetScopeManager();
            if (hero == null || hero.IsDead || scope == null)
            {
                gs.PickupNearestItem();
                return;
            }

            Vector2 heroVisualTile = ItemPickupHelper.GetVisualTile(hero);
            ScopeObject nearest = FindNearestGroundDrop(heroVisualTile, scope, maxDistTiles: 9f, out _, out _);
            if (nearest == null)
            {
                _pendingManualPickupRawId = 0;
                gs.PickupNearestItem();
                return;
            }

            var walkable = gs.World as WalkableWorldControl;
            var itemTile = new Vector2(nearest.PositionX, nearest.PositionY);

            if (ItemPickupHelper.HasArrivedAtPickupTile(walkable, hero, itemTile))
            {
                _pendingManualPickupRawId = 0;
                ItemPickupHelper.TrySendPickup(nearest);
                return;
            }

            _pendingManualPickupRawId = nearest.RawId;
            _pendingManualPickupTile = itemTile;
            _pendingManualPickupExpireSec = nowSec + 6.5;
            Vector2 walkGoal = ItemPickupHelper.ResolveWalkGoal(walkable, hero.Location, itemTile);
            hero.MoveTo(walkGoal, sendToServer: true, usePathfinding: true);
        }

        private void UpdatePendingManualPickup(GameScene gs, double nowSec)
        {
            if (_pendingManualPickupRawId == 0)
                return;

            var hero = gs.Hero;
            var scope = MuGame.Network?.GetScopeManager();
            if (hero == null || hero.IsDead || scope == null || gs.IsJoystickActive || nowSec > _pendingManualPickupExpireSec)
            {
                _pendingManualPickupRawId = 0;
                return;
            }

            ushort maskedId = (ushort)(_pendingManualPickupRawId & 0x7FFF);
            var scopeObj = scope.GetScopeObjectByMaskedId(maskedId);
            if (scopeObj == null)
            {
                _pendingManualPickupRawId = 0;
                return;
            }

            var walkable = gs.World as WalkableWorldControl;
            if (ItemPickupHelper.HasArrivedAtPickupTile(walkable, hero, _pendingManualPickupTile))
            {
                _pendingManualPickupRawId = 0;
                ItemPickupHelper.TrySendPickup(scopeObj);
            }
        }

        private static ScopeObject FindNearestGroundDrop(Vector2 heroLoc, ScopeManager scope, float maxDistTiles, out float bestDistSq, out int nearbyCount)
        {
            float maxDistSq = maxDistTiles * maxDistTiles;
            float best = maxDistSq;
            int count = 0;
            ScopeObject nearest = null;

            void Scan(IEnumerable<ScopeObject> list)
            {
                foreach (var obj in list)
                {
                    if (obj == null || (obj.PositionX == 0 && obj.PositionY == 0))
                        continue;
                    float dx = obj.PositionX - heroLoc.X;
                    float dy = obj.PositionY - heroLoc.Y;
                    float dSq = dx * dx + dy * dy;
                    if (dSq <= maxDistSq)
                    {
                        count++;
                        if (dSq < best)
                        {
                            best = dSq;
                            nearest = obj;
                        }
                    }
                }
            }

            Scan(scope.GetScopeItems(ScopeObjectType.Item));
            Scan(scope.GetScopeItems(ScopeObjectType.Money));
            bestDistSq = best;
            nearbyCount = count;
            return nearest;
        }

        private static bool IsPvpLockAvailable(GameScene gs)
        {
            if (gs.IsPkModeEnabled)
                return true;
            return MuGame.Network?.GetCharacterState()?.IsDuelActive == true;
        }

        private static bool HasNearbyGroundDrop(GameScene gs)
        {
            if (gs.Hero == null)
                return false;
            var scope = MuGame.Network?.GetScopeManager();
            if (scope == null)
                return false;
            FindNearestGroundDrop(gs.Hero.Location, scope, maxDistTiles: 9f, out _, out int nearbyDrops);
            return nearbyDrops > 0;
        }

        private static bool IsHeroInSafeZone(GameScene gs)
        {
            var hero = gs.Hero;
            if (hero == null || gs.World is not WalkableWorldControl ww || ww.Terrain == null)
                return false;
            return ww.Terrain.RequestTerrainFlag((int)hero.Location.X, (int)hero.Location.Y).HasFlag(TWFlags.SafeZone);
        }

        private static bool DoPrimaryAttack(GameScene gs)
        {
            if (gs.Hero == null || gs.Hero.IsDead)
                return false;

            var state = MuGame.Network?.GetCharacterState();
            bool preferPlayer = gs.IsPkModeEnabled || gs.LockedPvpTargetId != 0 || state?.IsDuelActive == true;
            if (preferPlayer)
            {
                PlayerObject pvp = gs.GetLockedOrNearestPvpTarget(11f);
                if (pvp != null && gs.CanAttackPlayer(pvp))
                {
                    gs.Hero.Attack(pvp);
                    return true;
                }
            }

            var monster = FindNearestMonster(gs);
            if (monster != null)
            {
                gs.StartOrExecuteBasicAttack(monster);
                return true;
            }
            return false;
        }

        private static void DoMonsterOnlyAttack(GameScene gs)
        {
            if (gs.Hero == null || gs.Hero.IsDead)
                return;

            var monster = FindNearestMonster(gs);
            if (monster != null)
                gs.StartOrExecuteBasicAttack(monster);
        }

        private static MonsterObject FindNearestMonster(GameScene gs)
        {
            var world = gs.World;
            var hero = gs.Hero;
            if (world?.Monsters == null || hero == null)
                return null;
            MonsterObject nearest = null;
            float best = 12f * 12f;
            var hloc = hero.Location;
            var monsters = world.Monsters;
            for (int i = 0; i < monsters.Count; i++)
            {
                var m = monsters[i];
                if (m == null || !m.Interactive || m.IsDead || m.IsSummoned || m.World != world) continue;
                float d = Vector2.DistanceSquared(hloc, m.Location);
                if (d < best) { best = d; nearest = m; }
            }
            return nearest;
        }

        public override void Draw(GameTime gameTime)
        {
            if (!Visible || Scene is not GameScene gs) return;

            bool layoutPreview = gs.IsMobileHudLayoutEditorOpen || gs.PauseMenu?.IsSettingsOpen == true;
            if (!layoutPreview && HasBlockingPanelOpen(gs))
            {
                return;
            }

            var sb = GraphicsManager.Instance?.Sprite;
            if (sb == null) return;

            LayoutButtons();
            bool hokMode = IsHokMode;
            bool modernStyle = hokMode || IsModernOverlay;
            var skills = Skills;

            var pixel = GraphicsManager.Instance?.Pixel;
            var font = GraphicsManager.Instance?.SmallFont ?? GraphicsManager.Instance?.Font;

            float baseAlpha = MasterAlpha * EffectiveOpacity;
            if (baseAlpha <= 0.01f)
            {
                base.Draw(gameTime);
                return;
            }

            EnsureOrnateMedallions();

            sb.End();
            sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, null, null, null, UiScaler.SpriteTransform);

            double nowSec = gameTime.TotalGameTime.TotalSeconds;
            float pulse = 0.65f + 0.35f * MathF.Sin((float)(nowSec * 6.0));

            // 1. Skill Arc Slots
            int visibleDraw = VisibleCount;
            for (int i = 0; i < visibleDraw && i < _skillRects.Length; i++)
            {
                if (_skillRects[i] == Rectangle.Empty)
                    continue;

                var skill = (i < skills.Count) ? skills[i] : null;
                bool isPressed = _pressedSkill == i;
                float a = (isPressed ? 0.85f : 1f) * baseAlpha;
                var rect = isPressed ? Shrink(_skillRects[i], 2) : _skillRects[i];

                if (modernStyle && Tex(_medallionGold))
                {
                    sb.Draw(_medallionGold, ScaledRect(rect, 1.06f), Color.White * a);
                    bool drewIconModern = skill != null && DrawSkillIcon(sb, ScaledRect(rect, 0.76f), skill, a);

                    if (_rebindMode && pixel != null)
                    {
                        DrawRing(sb, pixel, Mid(rect), rect.Width * 0.5f + 2f, 2.6f, new Color(255, 220, 95) * (pulse * a));
                    }

                    // Show pure magic icon when bound; only draw "+" for empty slots, "换/SET" in rebind mode,
                    // or a slot number fallback while the skill atlas is still loading.
                    if (font != null && (_rebindMode || skill == null || !drewIconModern))
                    {
                        string label = _rebindMode
                            ? (Localization.Loc.IsChinese ? "换" : "SET")
                            : (skill == null ? "+" : ((i + 1) % 10).ToString());
                        const float badgeScale = 0.78f;
                        var bsz = font.MeasureString(label) * badgeScale;
                        var bpos = new Vector2(rect.X + (rect.Width - bsz.X) / 2f, rect.Y + (rect.Height - bsz.Y) / 2f);
                        Color numCol = _rebindMode
                            ? new Color(255, 238, 120)
                            : new Color(225, 198, 132);
                        sb.DrawString(font, label, bpos + Vector2.One, Color.Black * (0.92f * a), 0f, Vector2.Zero, badgeScale, SpriteEffects.None, 0f);
                        sb.DrawString(font, label, bpos, numCol * a, 0f, Vector2.Zero, badgeScale, SpriteEffects.None, 0f);
                    }
                    continue;
                }

                var inner = ScaledRect(rect, 0.855f);
                bool drewIcon = skill != null && DrawSkillIcon(sb, rect, skill, a);
                if (drewIcon)
                {
                    if (Tex(_texHoleGlow))
                        sb.Draw(_texHoleGlow, ScaledRect(rect, 0.90f), Color.White * a);
                }
                else
                {
                    if (Tex(_texSocketRing))
                        sb.Draw(_texSocketRing, ScaledRect(rect, 88f / 75f), Color.White * a);
                    if (Tex(_texHoleBase))
                        sb.Draw(_texHoleBase, inner, Color.White * a);
                }

                if (_texSocketRing == null && Tex(_texSkillFrame))
                    sb.Draw(_texSkillFrame, rect, Color.White * (skill != null ? a : a * 0.9f));
                else if (!drewIcon && _texSocketRing == null && pixel != null)
                {
                    DrawDisc(sb, pixel, Mid(rect), rect.Width / 2f - 1f, new Color(16, 18, 24) * (0.72f * a));
                    DrawRing(sb, pixel, Mid(rect), rect.Width / 2f, 2.5f, new Color(195, 160, 95) * (0.90f * a));
                }
            }

            // 2. [补刀] Monster-Only Attack Micro-Button (Honor of Kings lower-left of Basic Attack)
            if (_minionAttackRect != Rectangle.Empty)
            {
                float a = (_minionPressed ? 0.74f : 1f) * baseAlpha;
                var rect = _minionPressed ? Shrink(_minionAttackRect, 2) : _minionAttackRect;
                if (Tex(_medallionCyan))
                    sb.Draw(_medallionCyan, ScaledRect(rect, 1.08f), Color.White * a);
                else if (pixel != null)
                {
                    DrawDisc(sb, pixel, Mid(rect), rect.Width * 0.5f - 1f, new Color(12, 28, 36) * (0.86f * a));
                    DrawRing(sb, pixel, Mid(rect), rect.Width * 0.5f, 2.2f, new Color(110, 215, 245) * (0.95f * a));
                }

                if (font != null)
                {
                    string text = Localization.Loc.IsChinese ? "补刀" : "MOB";
                    float ts = Math.Clamp(0.46f * EffectiveScale, 0.38f, 0.58f);
                    DrawCenteredShadowText(sb, font, text, rect, ts, new Color(185, 242, 255) * a, a);
                }
            }

            // 3. [锁敌] PvP Target Lock/Cycle Button (shown only when PK/Duel active or in HUD layout preview, or Classic Reset)
            if (_resetRect != Rectangle.Empty && (!hokMode || layoutPreview || IsPvpLockAvailable(gs)))
            {
                float a = (_lockPressed ? 0.75f : 1f) * baseAlpha;
                var rect = _lockPressed ? Shrink(_resetRect, 2) : _resetRect;
                bool isPvpBtn = hokMode || IsModernOverlay;
                bool hasLock = isPvpBtn && gs.LockedPvpTargetId != 0;

                if (modernStyle && Tex(hasLock ? _medallionPk : _medallionGold))
                {
                    sb.Draw(hasLock ? _medallionPk : _medallionGold, ScaledRect(rect, 1.08f), Color.White * a);
                    if (hasLock && pixel != null)
                        DrawRing(sb, pixel, Mid(rect), rect.Width * 0.5f + 1.5f, 2.0f, new Color(255, 95, 85) * (pulse * a));
                }
                else if (pixel != null)
                {
                    Color ringTint = hasLock ? new Color(255, 85, 85) : new Color(210, 172, 100);
                    DrawDisc(sb, pixel, Mid(rect), rect.Width / 2f - 1f, new Color(18, 20, 26) * (0.84f * a));
                    DrawRing(sb, pixel, Mid(rect), rect.Width / 2f, 2.4f, ringTint * (0.95f * a));
                }

                if (font != null)
                {
                    string text = isPvpBtn
                        ? (Localization.Loc.IsChinese ? "锁敌" : "PVP")
                        : "R";
                    float ts = Math.Clamp(0.54f * EffectiveScale, 0.44f, 0.66f);
                    Color textCol = hasLock ? new Color(255, 175, 160) : new Color(245, 214, 138);
                    DrawCenteredShadowText(sb, font, text, rect, ts, textCol * a, a);
                }
            }

            // 4. [换技] Quick Skill Slot Rebind Toggle Micro-Button
            if (_rebindRect != Rectangle.Empty)
            {
                float a = (_rebindPressed ? 0.75f : 1f) * baseAlpha;
                var rect = _rebindPressed ? Shrink(_rebindRect, 2) : _rebindRect;
                if (Tex(_medallionGold))
                    sb.Draw(_medallionGold, ScaledRect(rect, 1.06f), (_rebindMode ? new Color(255, 245, 180) : new Color(205, 205, 205)) * a);
                else if (pixel != null)
                {
                    DrawDisc(sb, pixel, Mid(rect), rect.Width * 0.5f - 1f, new Color(22, 20, 28) * (0.84f * a));
                    DrawRing(sb, pixel, Mid(rect), rect.Width * 0.5f, 2.0f, new Color(220, 190, 118) * (0.92f * a));
                }
                if (_rebindMode && pixel != null)
                    DrawRing(sb, pixel, Mid(rect), rect.Width * 0.5f + 1.5f, 2.2f, new Color(255, 226, 102) * (pulse * a));

                if (font != null)
                {
                    string text = Localization.Loc.IsChinese ? "换技" : "SET";
                    float ts = Math.Clamp(0.42f * EffectiveScale, 0.36f, 0.52f);
                    Color col = _rebindMode ? new Color(255, 240, 130) : new Color(218, 204, 172);
                    DrawCenteredShadowText(sb, font, text, rect, ts, col * a, a);
                }
            }

            // 5. [拾取] Dedicated Manual Pickup Button + Loot Count Badge (parked on isolated upper-right shelf above [和平/PK])
            if (_pickupRect != Rectangle.Empty)
            {
                int nearbyDrops = 0;
                var scope = MuGame.Network?.GetScopeManager();
                if (gs.Hero != null && scope != null)
                    FindNearestGroundDrop(gs.Hero.Location, scope, maxDistTiles: 9f, out _, out nearbyDrops);

                bool hasLoot = nearbyDrops > 0;
                float a = (_pickupPressed ? 0.74f : (hasLoot ? 1f : 0.78f)) * baseAlpha;
                var rect = _pickupPressed ? Shrink(_pickupRect, 2) : _pickupRect;

                if (modernStyle && Tex(_medallionGold))
                {
                    sb.Draw(_medallionGold, ScaledRect(rect, 1.08f), (hasLoot ? Color.White : new Color(215, 215, 215)) * a);
                    if (hasLoot && pixel != null)
                        DrawRing(sb, pixel, Mid(rect), rect.Width / 2f + 1.5f, 2.2f, new Color(255, 224, 112) * (0.95f * a));
                }
                else if (pixel != null)
                {
                    Color ringTint = hasLoot ? new Color(255, 216, 102) : new Color(185, 158, 108);
                    Color fill = hasLoot ? new Color(62, 44, 16) : new Color(18, 20, 26);
                    DrawDisc(sb, pixel, Mid(rect), rect.Width / 2f - 1f, fill * (0.86f * a));
                    DrawRing(sb, pixel, Mid(rect), rect.Width / 2f, hasLoot ? 3.0f : 2.2f, ringTint * (0.95f * a));
                }

                if (font != null)
                {
                    float ts = Math.Clamp(0.52f * EffectiveScale, 0.42f, 0.64f);
                    string text = Localization.Loc.IsChinese ? "拾取" : "LOOT";
                    Color textCol = hasLoot ? new Color(255, 236, 148) : new Color(220, 204, 165);
                    DrawCenteredShadowText(sb, font, text, rect, ts, textCol * a, a);

                    if (hasLoot && pixel != null)
                    {
                        string badge = nearbyDrops > 9 ? "9+" : nearbyDrops.ToString();
                        const float bScale = 0.46f;
                        var bsz = font.MeasureString(badge) * bScale;
                        var badgeCenter = new Vector2(rect.Right - 5f, rect.Y + 5f);
                        DrawDisc(sb, pixel, badgeCenter, 10f, new Color(195, 118, 22) * (0.95f * a));
                        DrawRing(sb, pixel, badgeCenter, 10.5f, 1.5f, new Color(255, 236, 160) * a);
                        var bpos = new Vector2(badgeCenter.X - bsz.X / 2f, badgeCenter.Y - bsz.Y / 2f);
                        sb.DrawString(font, badge, bpos, Color.White * a, 0f, Vector2.Zero, bScale, SpriteEffects.None, 0f);
                    }
                }
            }

            // 6. [和平 / 个人 / 组队 / 战盟] PK Mode Toggle Button
            if (_pkModeRect != Rectangle.Empty)
            {
                PkMode pkMode = gs.CurrentPkMode;
                float a = (_pkPressed ? 0.75f : 1f) * baseAlpha;
                var rect = _pkPressed ? Shrink(_pkModeRect, 2) : _pkModeRect;

                if (pkMode == PkMode.Party)
                {
                    if (pixel != null)
                    {
                        DrawDisc(sb, pixel, Mid(rect), rect.Width / 2f - 1f, new Color(14, 38, 66) * (0.88f * a));
                        DrawRing(sb, pixel, Mid(rect), rect.Width / 2f, 2.5f, new Color(92, 196, 255) * (0.95f * a));
                    }
                }
                else
                {
                    var medTex = pkMode switch
                    {
                        PkMode.Personal => _medallionPk,
                        PkMode.Guild => _medallionGold,
                        _ => _medallionSafe
                    };
                    if (Tex(medTex))
                    {
                        sb.Draw(medTex, ScaledRect(rect, 1.08f), Color.White * a);
                    }
                    else if (pixel != null)
                    {
                        Color ringTint = pkMode switch
                        {
                            PkMode.Personal => new Color(245, 75, 75),
                            PkMode.Guild => new Color(245, 192, 86),
                            _ => new Color(95, 215, 140)
                        };
                        Color fill = pkMode switch
                        {
                            PkMode.Personal => new Color(75, 16, 18),
                            PkMode.Guild => new Color(58, 40, 12),
                            _ => new Color(14, 42, 26)
                        };
                        DrawDisc(sb, pixel, Mid(rect), rect.Width / 2f - 1f, fill * (0.86f * a));
                        DrawRing(sb, pixel, Mid(rect), rect.Width / 2f, 2.5f, ringTint * (0.95f * a));
                    }
                }

                if (font != null)
                {
                    bool zh = Localization.Loc.IsChinese;
                    float ts = Math.Clamp(0.54f * EffectiveScale, 0.44f, 0.66f);
                    string text = pkMode switch
                    {
                        PkMode.Personal => zh ? "个人" : "ALL",
                        PkMode.Party => zh ? "组队" : "TEAM",
                        PkMode.Guild => zh ? "战盟" : "GULD",
                        _ => zh ? "和平" : "SAFE"
                    };
                    Color textCol = pkMode switch
                    {
                        PkMode.Personal => new Color(255, 175, 160),
                        PkMode.Party => new Color(166, 232, 255),
                        PkMode.Guild => new Color(255, 228, 148),
                        _ => new Color(165, 250, 195)
                    };
                    DrawCenteredShadowText(sb, font, text, rect, ts, textCol * a, a);
                }
            }

            // 7. Main Corner [普攻] / Custom Primary Skill Disc
            {
                float a = (_attackPressed ? 0.74f : 1f) * baseAlpha;
                var rect = _attackPressed ? Shrink(_attackRect, 4) : _attackRect;
                var primarySkill = gs.ModernHud?.PrimaryAttackSkill;
                if (modernStyle && Tex(gs.IsPkModeEnabled ? _medallionPk : _medallionGold))
                {
                    sb.Draw(gs.IsPkModeEnabled ? _medallionPk : _medallionGold, ScaledRect(rect, 1.06f), Color.White * a);
                }
                else
                {
                    if (pixel != null && !Tex(_texAttackRing))
                    {
                        Color mainRing = gs.IsPkModeEnabled ? new Color(245, 85, 80) : new Color(220, 180, 105);
                        DrawDisc(sb, pixel, Mid(rect), rect.Width / 2f - 2f, new Color(18, 16, 20) * (0.84f * a));
                        DrawRing(sb, pixel, Mid(rect), rect.Width / 2f, 3.5f, mainRing * (0.95f * a));
                    }
                    if (Tex(_texAttackRing))
                    {
                        var mid = Mid(rect);
                        int rw = rect.Width;
                        int rh = (int)MathF.Round(rw * 133f / 142f);
                        sb.Draw(_texAttackRing, new Rectangle((int)(mid.X - rw / 2f), (int)(mid.Y - rh / 2f), rw, rh), Color.White * a);
                    }
                }

                bool drewCustomPrimarySkill = primarySkill != null && DrawSkillIcon(sb, ScaledRect(rect, 0.76f), primarySkill, a);
                bool drewAttackIcon = drewCustomPrimarySkill;
                if (!drewCustomPrimarySkill)
                {
                    if (Tex(_texAttackIcon))
                    {
                        var mid2 = Mid(rect);
                        const float IconScale = 0.78f;
                        int iw = (int)MathF.Round(rect.Width * 84f / 142f * IconScale);
                        int ih = (int)MathF.Round(rect.Height * 94f / 133f * IconScale);
                        sb.Draw(_texAttackIcon, new Rectangle((int)(mid2.X - iw / 2f), (int)(mid2.Y - ih / 2f) - 4, iw, ih), Color.White * a);
                        drewAttackIcon = true;
                    }
                    else if (Tex(_texAttack))
                    {
                        sb.Draw(_texAttack, rect, Color.White * a);
                        drewAttackIcon = true;
                    }
                }

                if (font != null && !drewCustomPrimarySkill)
                {
                    string mainTag = Localization.Loc.IsChinese ? "普攻" : "ATK";
                    float tagScale = (drewAttackIcon ? 0.50f : 0.74f) * Math.Clamp(EffectiveScale, 0.85f, 1.25f);
                    var tsz = font.MeasureString(mainTag) * tagScale;
                    var tpos = drewAttackIcon
                        ? new Vector2(rect.X + (rect.Width - tsz.X) / 2f, rect.Bottom - tsz.Y - 8f * EffectiveScale)
                        : new Vector2(rect.X + (rect.Width - tsz.X) / 2f, rect.Y + (rect.Height - tsz.Y) / 2f);
                    Color tagCol = gs.IsPkModeEnabled ? new Color(255, 195, 170) : new Color(248, 218, 140);
                    sb.DrawString(font, mainTag, tpos + Vector2.One, Color.Black * (0.92f * a), 0f, Vector2.Zero, tagScale, SpriteEffects.None, 0f);
                    sb.DrawString(font, mainTag, tpos, tagCol * a, 0f, Vector2.Zero, tagScale, SpriteEffects.None, 0f);
                }
            }

            // 8. Honor of Kings Directional Skill Aiming Wheel + [松手取消施法] Overlay
            if (_aimingSlot >= 0 && pixel != null && (_isDraggingAim || (nowSec - _pressStartSec) >= 0.10))
            {
                DrawSkillAimOverlay(sb, pixel, font);
            }

            sb.End();
            sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp, null, null, null, UiScaler.SpriteTransform);

            base.Draw(gameTime);
        }

        private void DrawSkillAimOverlay(SpriteBatch sb, Texture2D pixel, SpriteFont font)
        {
            float s = EffectiveScale;
            float wheelR = 68f * s;
            bool cancel = _isOverCancelZone;

            // 1. [松手取消施法] Capsule above the cluster
            Rectangle cRect = cancel ? Expand(_cancelSkillRect, 4) : _cancelSkillRect;
            Color cBg = cancel ? new Color(185, 28, 32, 238) : new Color(46, 18, 22, 205);
            Color cBorder = cancel ? new Color(255, 130, 120) : new Color(215, 78, 78);
            sb.Draw(pixel, cRect, cBg);
            DrawRectBorder(sb, pixel, cRect, cancel ? 2 : 1, cBorder);
            if (font != null)
            {
                string cancelText = cancel
                    ? (Localization.Loc.IsChinese ? "× 松手立即取消" : "× RELEASE TO CANCEL")
                    : (Localization.Loc.IsChinese ? "× 拖至此处取消" : "× DRAG HERE TO CANCEL");
                DrawCenteredShadowText(sb, font, cancelText, cRect, 0.50f, cancel ? Color.White : new Color(255, 198, 192), 1f);
            }

            // 2. Directional Aiming Wheel around the pressed skill button
            if (_isDraggingAim)
            {
                Color wheelTint = cancel ? new Color(245, 78, 78) : new Color(96, 218, 255);
                DrawDisc(sb, pixel, _aimStartPos, wheelR, new Color(10, 18, 28) * 0.42f);
                DrawRing(sb, pixel, _aimStartPos, wheelR, 2.4f, wheelTint * 0.88f);

                Vector2 puckPos = _aimStartPos + _aimDragOffset;
                if (_aimDragOffset.LengthSquared() > 9f)
                {
                    DrawLine(sb, pixel, _aimStartPos, puckPos, 3.2f, wheelTint * 0.85f);

                    // Arrowhead on the outer rim pointing in aimed direction
                    Vector2 dir = Vector2.Normalize(_aimDragOffset);
                    Vector2 perp = new(-dir.Y, dir.X);
                    Vector2 tip = _aimStartPos + dir * (wheelR + 12f * s);
                    Vector2 wingL = _aimStartPos + dir * (wheelR - 2f * s) + perp * (9f * s);
                    Vector2 wingR = _aimStartPos + dir * (wheelR - 2f * s) - perp * (9f * s);
                    DrawLine(sb, pixel, wingL, tip, 3.0f, wheelTint);
                    DrawLine(sb, pixel, wingR, tip, 3.0f, wheelTint);
                }

                DrawDisc(sb, pixel, puckPos, 15f * s, wheelTint * 0.92f);
                DrawRing(sb, pixel, puckPos, 16f * s, 2.0f, Color.White * 0.95f);
            }
        }

        private static void DrawCenteredShadowText(SpriteBatch sb, SpriteFont font, string text, Rectangle rect, float scale, Color color, float alpha)
        {
            var sz = font.MeasureString(text) * scale;
            var pos = new Vector2(rect.X + (rect.Width - sz.X) * 0.5f, rect.Y + (rect.Height - sz.Y) * 0.5f);
            sb.DrawString(font, text, pos + Vector2.One, Color.Black * (0.92f * alpha), 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            sb.DrawString(font, text, pos, color, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        }

        private static void DrawRectBorder(SpriteBatch sb, Texture2D pixel, Rectangle r, int t, Color color)
        {
            sb.Draw(pixel, new Rectangle(r.X, r.Y, r.Width, t), color);
            sb.Draw(pixel, new Rectangle(r.X, r.Bottom - t, r.Width, t), color);
            sb.Draw(pixel, new Rectangle(r.X, r.Y, t, r.Height), color);
            sb.Draw(pixel, new Rectangle(r.Right - t, r.Y, t, r.Height), color);
        }

        private static void DrawLine(SpriteBatch sb, Texture2D pixel, Vector2 a, Vector2 b, float thickness, Color color)
        {
            Vector2 d = b - a;
            float len = d.Length();
            if (len < 0.5f) return;
            float angle = MathF.Atan2(d.Y, d.X);
            sb.Draw(pixel, a, null, color, angle, new Vector2(0f, 0.5f), new Vector2(len, thickness), SpriteEffects.None, 0f);
        }

        private bool DrawSkillIcon(SpriteBatch sb, Rectangle frameRect, SkillEntryState skill, float alpha)
        {
            bool unusable = !global::Client.Main.Core.Client.SkillManager.MeetsDemandConditions(skill.SkillId);
            var cut = global::Client.Main.Controls.UI.Game.Skills.SkillIconRenderer.GetCircleIconTexture(skill.SkillId, disabled: unusable);
            if (cut != null)
            {
                Color tint = unusable ? global::Client.Main.Controls.UI.Game.Skills.SkillIconAtlas.UnusableTint : Color.White;
                sb.Draw(cut, frameRect, tint * alpha);
                return true;
            }
            return global::Client.Main.Controls.UI.Game.Skills.SkillIconRenderer.DrawSkillCircle(
                sb, skill.SkillId, frameRect, Color.White * alpha, inset: 1f, disabled: unusable);
        }

        private static Vector2 Mid(Rectangle r) => new(r.X + r.Width / 2f, r.Y + r.Height / 2f);

        private static void DrawDisc(SpriteBatch sb, Texture2D pixel, Vector2 c, float r, Color color)
        {
            int ir = (int)r;
            for (int y = -ir; y <= ir; y++)
            {
                int half = (int)MathF.Sqrt(MathF.Max(0f, r * r - y * y));
                sb.Draw(pixel, new Rectangle((int)(c.X - half), (int)(c.Y + y), half * 2, 1), color);
            }
        }

        private static void DrawRing(SpriteBatch sb, Texture2D pixel, Vector2 c, float r, float thickness, Color color)
        {
            float rIn = MathF.Max(0f, r - thickness);
            int ir = (int)r;
            for (int y = -ir; y <= ir; y++)
            {
                float outer = r * r - y * y;
                if (outer <= 0f) continue;
                int xo = (int)MathF.Sqrt(outer);
                float inner = rIn * rIn - y * y;
                if (inner <= 0f)
                {
                    sb.Draw(pixel, new Rectangle((int)(c.X - xo), (int)(c.Y + y), xo * 2, 1), color);
                }
                else
                {
                    int xi = (int)MathF.Sqrt(inner);
                    int seg = xo - xi;
                    if (seg > 0)
                    {
                        sb.Draw(pixel, new Rectangle((int)(c.X - xo), (int)(c.Y + y), seg, 1), color);
                        sb.Draw(pixel, new Rectangle((int)(c.X + xi), (int)(c.Y + y), seg, 1), color);
                    }
                }
            }
        }

        private static bool Tex(Texture2D t) => t != null && !t.IsDisposed;

        private static Rectangle ScaledRect(Rectangle r, float factor)
        {
            float cx = r.X + r.Width / 2f;
            float cy = r.Y + r.Height / 2f;
            float halfW = r.Width * factor / 2f;
            float halfH = r.Height * factor / 2f;
            int left = (int)MathF.Round(cx - halfW);
            int top = (int)MathF.Round(cy - halfH);
            int right = (int)MathF.Round(cx + halfW);
            int bottom = (int)MathF.Round(cy + halfH);
            return new Rectangle(left, top, right - left, bottom - top);
        }

        private static Rectangle CenteredRect(Vector2 c, float r)
            => new((int)MathF.Round(c.X - r), (int)MathF.Round(c.Y - r), (int)MathF.Round(r * 2f), (int)MathF.Round(r * 2f));
        private static Rectangle Shrink(Rectangle r, int by)
            => new(r.X + by, r.Y + by, r.Width - by * 2, r.Height - by * 2);
        private static Rectangle Expand(Rectangle r, int by)
            => new(r.X - by, r.Y - by, r.Width + by * 2, r.Height + by * 2);

        private void EnsureOrnateMedallions()
        {
            var gd = GraphicsManager.Instance?.GraphicsDevice;
            if (gd == null || gd.IsDisposed)
                return;

            if (!Tex(_medallionGold))
            {
                _medallionGold = CreateOrnateMedallionTexture(
                    gd,
                    rimLight: new Vector3(246, 206, 126),
                    rimDark: new Vector3(112, 76, 34),
                    coreCenter: new Vector3(14, 15, 22),
                    coreEdge: new Vector3(34, 28, 20),
                    gemColor: new Vector3(220, 48, 42));
            }
            if (!Tex(_medallionSafe))
            {
                _medallionSafe = CreateOrnateMedallionTexture(
                    gd,
                    rimLight: new Vector3(120, 238, 175),
                    rimDark: new Vector3(34, 110, 68),
                    coreCenter: new Vector3(10, 26, 20),
                    coreEdge: new Vector3(20, 62, 42),
                    gemColor: new Vector3(135, 255, 190));
            }
            if (!Tex(_medallionPk))
            {
                _medallionPk = CreateOrnateMedallionTexture(
                    gd,
                    rimLight: new Vector3(255, 118, 92),
                    rimDark: new Vector3(128, 26, 22),
                    coreCenter: new Vector3(32, 10, 12),
                    coreEdge: new Vector3(88, 20, 22),
                    gemColor: new Vector3(255, 76, 56));
            }
            if (!Tex(_medallionCyan))
            {
                _medallionCyan = CreateOrnateMedallionTexture(
                    gd,
                    rimLight: new Vector3(130, 228, 255),
                    rimDark: new Vector3(28, 86, 118),
                    coreCenter: new Vector3(10, 22, 32),
                    coreEdge: new Vector3(18, 48, 68),
                    gemColor: new Vector3(95, 235, 255));
            }
        }

        private static Texture2D CreateOrnateMedallionTexture(
            GraphicsDevice gd,
            Vector3 rimLight,
            Vector3 rimDark,
            Vector3 coreCenter,
            Vector3 coreEdge,
            Vector3 gemColor)
        {
            const int size = 128;
            var data = new Color[size * size];
            float half = (size - 1) * 0.5f;
            float invHalf = 1f / half;

            for (int y = 0; y < size; y++)
            {
                float ny = (y - half) * invHalf;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) * invHalf;
                    float dist = MathF.Sqrt(nx * nx + ny * ny);
                    if (dist >= 1.0f)
                    {
                        data[y * size + x] = Color.Transparent;
                        continue;
                    }

                    float light = Math.Clamp((-nx * 0.65f - ny * 0.76f) * 0.5f + 0.5f, 0f, 1f);
                    Vector3 rgb;
                    float alpha;

                    if (dist > 0.90f)
                    {
                        float t = 1f - (dist - 0.90f) / 0.10f;
                        rgb = Vector3.Zero;
                        alpha = t * t * 0.55f;
                    }
                    else if (dist > 0.77f)
                    {
                        float ringT = (dist - 0.77f) / 0.13f;
                        float crest = MathF.Sin(ringT * MathF.PI);
                        float shade = Math.Clamp(light * 0.75f + crest * 0.35f, 0f, 1f);
                        rgb = Vector3.Lerp(rimDark, rimLight, shade);
                        if (dist > 0.885f)
                            rgb *= 0.45f;
                        alpha = 0.98f;
                    }
                    else if (dist > 0.735f)
                    {
                        rgb = rimDark * 0.42f;
                        alpha = 0.96f;
                    }
                    else if (dist > 0.715f)
                    {
                        rgb = Vector3.Lerp(rimDark, rimLight, 0.7f * light + 0.25f);
                        alpha = 0.95f;
                    }
                    else
                    {
                        float coreT = dist / 0.715f;
                        rgb = Vector3.Lerp(coreCenter, coreEdge, coreT * coreT);
                        if (ny < 0.05f)
                        {
                            float spec = Math.Clamp((0.05f - ny) * 1.4f, 0f, 1f) * (1f - coreT * 0.65f);
                            rgb += new Vector3(42f, 44f, 52f) * (spec * spec * 0.55f);
                        }
                        alpha = 0.86f;
                    }

                    const float gemR = 0.835f;
                    const float gemSize = 0.048f;
                    float dN = MathF.Sqrt(nx * nx + (ny + gemR) * (ny + gemR));
                    float dS = MathF.Sqrt(nx * nx + (ny - gemR) * (ny - gemR));
                    float dW = MathF.Sqrt((nx + gemR) * (nx + gemR) + ny * ny);
                    float dE = MathF.Sqrt((nx - gemR) * (nx - gemR) + ny * ny);
                    float dGem = MathF.Min(MathF.Min(dN, dS), MathF.Min(dW, dE));
                    if (dGem < gemSize)
                    {
                        float gt = 1f - dGem / gemSize;
                        rgb = Vector3.Lerp(rimDark * 0.5f, gemColor + new Vector3(60f, 60f, 60f) * gt, Math.Clamp(gt * 1.6f, 0f, 1f));
                        alpha = 1f;
                    }

                    if (dist > 0.96f)
                        alpha *= Math.Clamp((1.0f - dist) / 0.04f, 0f, 1f);

                    byte rByte = (byte)Math.Clamp(rgb.X * alpha, 0f, 255f);
                    byte gByte = (byte)Math.Clamp(rgb.Y * alpha, 0f, 255f);
                    byte bByte = (byte)Math.Clamp(rgb.Z * alpha, 0f, 255f);
                    byte aByte = (byte)Math.Clamp(alpha * 255f, 0f, 255f);
                    data[y * size + x] = new Color(rByte, gByte, bByte, aByte);
                }
            }

            var tex = new Texture2D(gd, size, size);
            tex.SetData(data);
            return tex;
        }

        public override void Dispose()
        {
            _medallionGold?.Dispose();
            _medallionGold = null;
            _medallionSafe?.Dispose();
            _medallionSafe = null;
            _medallionPk?.Dispose();
            _medallionPk = null;
            _medallionCyan?.Dispose();
            _medallionCyan = null;
            base.Dispose();
        }
    }
}
