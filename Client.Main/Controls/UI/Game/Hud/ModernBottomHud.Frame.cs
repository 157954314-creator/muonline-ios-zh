#nullable enable
using System;
using Client.Main.Controllers;
using Client.Main.Controls.UI.Common;
using Client.Main.Controls.UI.Ornate;
using Client.Main.Core.Utilities;
using Client.Main.Graphics;
using Client.Main.Models;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Client.Main.Controls.UI.Game.Hud
{
    // Ornate frame of the Modern HUD:
    //
    //   [PARTY][GUILD][FRIENDS]  (HP orb)=[ SD gauge | AG gauge ]=(MP orb)  [MENU][CHAR][INV]
    //                                    [Q][W][E]  [1] ... [0]
    //                                    [========= EXP =========]
    //
    // The orbs sit in winged rings at both ends of the slot bar; everything is centred at the bottom of the screen.
    public sealed partial class ModernBottomHud
    {
        // Minimalist Dark-Fantasy HUD (Style A: Obsidian & Brushed Antique Gold)
        private const int SlotSize = 46, SlotGap = 3, PotionGroupGap = 10;
        private const int OrbDiameter = 104;
        private const float DarkRingHoleRatio = 0.820f; // Exact measured inner/outer ratio of Hud/Dark/orb_ring.webp
        private const int BarBandHeight = 76;
        private const int ExpHeight = 16, BottomMargin = 3;
        private const int MenuButtonSize = 52, MenuButtonGap = 6, TrayPadding = 10, TrayBandHeight = 68;

        // Clean obsidian & brushed antique-gold palette matching Diablo IV minimalist dark-fantasy aesthetic
        private static readonly Color ObsidianTop = new(24, 23, 28);
        private static readonly Color ObsidianBot = new(11, 10, 14);
        private static readonly Color ObsidianTileTop = new(28, 26, 32);
        private static readonly Color ObsidianTileBot = new(13, 12, 16);
        private static readonly Color GoldTrim = new(146, 120, 74);
        private static readonly Color GoldTrimDim = new(82, 68, 44);
        private static readonly Color GoldTrimBright = new(226, 194, 122);
        private static readonly Color SlotWellTop = new(18, 17, 22);
        private static readonly Color SlotWellBot = new(8, 8, 11);

        private static readonly string[] MenuDarkIcons =
        {
            "Hud/Dark/icon_settings",
            "Hud/Dark/icon_character",
            "Hud/Dark/icon_inventory",
            "Hud/Dark/icon_party",
            "Hud/Dark/icon_guild",
            "Hud/Dark/icon_friends"
        };
        private static readonly string[] MenuIcons = { "settings", "character", "inventory", "party", "guild", "friends" };
        private static readonly string[] MenuHints = Localization.Loc.IsChinese
            ? new[] { "菜单 (Esc)", "角色属性 (C)", "背包 (I)", "组队 (P)", "战盟 (G)", "好友 (F)" }
            : new[] { "Menu (Esc)", "Character (C)", "Inventory (I)", "Party", "Guild (G)", "Friends (F)" };

        private static readonly Color SdFill = new(236, 204, 96), SdFillDark = new(120, 92, 30);
        private static readonly Color AgFill = new(176, 120, 236), AgFillDark = new(70, 36, 112);

        private Rectangle _leftTrayRect, _rightTrayRect;
        private Rectangle _bandRect, _hpOrbRect, _mpOrbRect, _hpRingRect, _mpRingRect;
        private float _trailHpPct, _trailMpPct;
        private double _hpLostAt, _mpLostAt;

        private static readonly string[] FramePreload =
        {
            "Hud/Dark/orb_ring",
            "Hud/Dark/icon_settings", "Hud/Dark/icon_character", "Hud/Dark/icon_inventory",
            "Hud/Dark/icon_party", "Hud/Dark/icon_guild", "Hud/Dark/icon_friends",
            HudOrb.NoiseTexture,
        };

        private void RefreshLayout()
        {
            Point virtualSize = UiScaler.VirtualSize;
            if (virtualSize == _lastVirtualSize)
                return;

            _lastVirtualSize = virtualSize;
            _ = OrnateAssets.PreloadAsync(FramePreload);

            int vw = virtualSize.X;
            int vh = virtualSize.Y;
            _slotFontScale = 0.42f;

            // Adaptive slot & button sizing so even ultra-narrow viewports stay clean with zero overlap.
            int slotSize = SlotSize;
            int slotGap = SlotGap;
            int potionGap = PotionGroupGap;
            int orbDiam = OrbDiameter;
            int ringSize = (int)MathF.Round(orbDiam / DarkRingHoleRatio); // ~127px compact circular ring
            int menuSize = MenuButtonSize;
            int menuGap = MenuButtonGap;

            int slotsWidth = SlotCount * slotSize + (SlotCount - 1) * slotGap + potionGap;
            int trayInnerW = menuSize * 3 + menuGap * 2;
            int neededTotalW = slotsWidth + ringSize * 2 + trayInnerW * 2 + 56;
            if (neededTotalW > vw - 12 && neededTotalW > 0)
            {
                float shrink = (vw - 12f) / neededTotalW;
                slotSize = Math.Max(34, (int)MathF.Floor(slotSize * shrink));
                orbDiam = Math.Max(84, (int)MathF.Floor(orbDiam * shrink));
                ringSize = (int)MathF.Round(orbDiam / DarkRingHoleRatio);
                menuSize = Math.Max(40, (int)MathF.Floor(menuSize * shrink));
                slotsWidth = SlotCount * slotSize + (SlotCount - 1) * slotGap + potionGap;
                trayInnerW = menuSize * 3 + menuGap * 2;
            }

            int slotsLeft = (vw - slotsWidth) / 2;
            int slotsRight = slotsLeft + slotsWidth;

            // Circular HP & MP orbs sitting cleanly on either side of the center console (no bulky dragon wings).
            int ringTop = vh - ringSize - 2;
            int orbCenterY = ringTop + ringSize / 2;
            int orbOffset = ringSize / 2 + 4;
            int hpCenterX = slotsLeft - orbOffset;
            int mpCenterX = slotsRight + orbOffset;

            _hpOrbRect = new Rectangle(hpCenterX - orbDiam / 2, orbCenterY - orbDiam / 2, orbDiam, orbDiam);
            _mpOrbRect = new Rectangle(mpCenterX - orbDiam / 2, orbCenterY - orbDiam / 2, orbDiam, orbDiam);
            _hpRingRect = new Rectangle(hpCenterX - ringSize / 2, ringTop, ringSize, ringSize);
            _mpRingRect = new Rectangle(mpCenterX - ringSize / 2, ringTop, ringSize, ringSize);
            _hpBarRect = _hpOrbRect;
            _mpBarRect = _mpOrbRect;

            // Sleek horizontal obsidian console bar spanning cleanly between the two orb centers (tucked behind the rings).
            int expTop = vh - BottomMargin - ExpHeight;
            int bandTop = expTop - 2 - BarBandHeight;
            _bandRect = new Rectangle(hpCenterX, bandTop, mpCenterX - hpCenterX, BarBandHeight);
            _panelRect = _bandRect;

            // Thin SD (gold) & AG (violet) gauges along the top of the console, quick slots right below.
            const int gaugeHeight = 7;
            int gaugeY = bandTop + 8;
            int half = slotsWidth / 2;
            _sdBarRect = new Rectangle(slotsLeft + 1, gaugeY, half - 7, gaugeHeight);
            _agBarRect = new Rectangle(slotsLeft + half + 6, gaugeY, half - 7, gaugeHeight);

            int slotY = gaugeY + gaugeHeight + 6;
            _slotRects = new Rectangle[SlotCount];
            int sx = slotsLeft;
            for (int i = 0; i < SlotCount; i++)
            {
                _slotRects[i] = new Rectangle(sx, slotY, slotSize, slotSize);
                sx += slotSize + slotGap;
                if (i == PotionSlotCount - 1)
                    sx += potionGap;
            }

            _expBarRect = new Rectangle(_hpRingRect.Right - 6, expTop, _mpRingRect.Left - _hpRingRect.Right + 12, ExpHeight);

            // Compact dark-obsidian side docks flowing seamlessly out from the orb rings with generous button clearance.
            _btnRects = new Rectangle[ButtonLabels.Length];
            int trayH = Math.Max(TrayBandHeight, menuSize + 14);
            int trayTop = vh - BottomMargin - trayH - 6;
            int ringTuck = 14;
            int buttonClearance = 8;
            int trayW = TrayPadding + trayInnerW + buttonClearance + ringTuck;

            int leftDockX = Math.Max(2, _hpRingRect.X + ringTuck - trayW);
            int rightDockX = Math.Min(vw - 2 - trayW, _mpRingRect.Right - ringTuck);
            _leftTrayRect = new Rectangle(leftDockX, trayTop, trayW, trayH);
            _rightTrayRect = new Rectangle(rightDockX, trayTop, trayW, trayH);

            int buttonsY = trayTop + (trayH - menuSize) / 2;
            int leftBtnsStartX = _leftTrayRect.X + TrayPadding;
            int rightBtnsStartX = _rightTrayRect.Right - TrayPadding - trayInnerW;
            for (int i = 0; i < 3; i++)
            {
                int offset = i * (menuSize + menuGap);
                _btnRects[3 + i] = new Rectangle(leftBtnsStartX + offset, buttonsY, menuSize, menuSize);
                _btnRects[i] = new Rectangle(rightBtnsStartX + offset, buttonsY, menuSize, menuSize);
            }

            int top = Math.Min(_hpRingRect.Y, bandTop - 16);
            X = 0;
            Y = top;
            ControlSize = new Point(vw, vh - top);
            ViewSize = ControlSize;
        }

        /// <summary>True where the HUD art covers the point (clicks there do not reach the world).</summary>
        private bool IsOverFrame(Point p) =>
            _bandRect.Contains(p) || _expBarRect.Contains(p) || _leftTrayRect.Contains(p) || _rightTrayRect.Contains(p) ||
            InCircle(_hpOrbRect, p) || InCircle(_mpOrbRect, p);

        internal bool IsPointOverHudArt(Point p) => Visible && IsModernRenderer && IsOverFrame(p);

        private static bool InCircle(Rectangle r, Point p)
        {
            float dx = p.X - r.Center.X, dy = p.Y - r.Center.Y, radius = r.Width / 2f;
            return dx * dx + dy * dy <= radius * radius;
        }

        /// <summary>Recently lost HP/MP stays visible as a pale band that drains after a short delay.</summary>
        private void UpdateOrbTrails(float dt)
        {
            static float Step(float trail, float target, ref double lostAt, double now, float dt)
            {
                if (target >= trail)
                    return target;
                if (lostAt <= 0)
                    lostAt = now;
                if (now - lostAt < 0.6)
                    return trail;
                float next = trail - Math.Max(0.18f, (trail - target) * 1.4f) * dt;
                if (next <= target)
                {
                    lostAt = 0;
                    return target;
                }
                return next;
            }

            if (_displayHpPct > _trailHpPct - 0.001f)
                _hpLostAt = 0;
            if (_displayMpPct > _trailMpPct - 0.001f)
                _mpLostAt = 0;
            _trailHpPct = Step(_trailHpPct, _displayHpPct, ref _hpLostAt, _totalTime, dt);
            _trailMpPct = Step(_trailMpPct, _displayMpPct, ref _mpLostAt, _totalTime, dt);
        }

        private void DrawFrame(SpriteBatch sb)
        {
            float alpha = Alpha;
            float time = (float)_totalTime;
            Texture2D pixel = GraphicsManager.Instance.Pixel;

            DrawShade(sb, alpha);

            // 1. Sleek matte-obsidian console bar & side docks (drawn behind the circular orb bezels so they join seamlessly).
            DrawObsidianConsoleBar(sb, pixel, alpha);
            DrawMenuButtons(sb, pixel, alpha);

            // 2. Slim SD/AG gauges, crisp dark-glass quick slots, and refined EXP bar.
            DrawGauge(sb, _sdBarRect, _displaySdPct, SdFillDark, SdFill, time, alpha);
            DrawGauge(sb, _agBarRect, _displayAgPct, AgFillDark, AgFill, time, alpha);
            DrawQuickSlots(sb, pixel);
            DrawExp(sb, time, alpha);

            // 3. Orbs + compact forged dark-iron & brushed-gold circular bezels on top.
            float hpPulse = _targetHpPct < 0.25f && _state.MaximumHealth > 0 ? 0.22f * (0.5f + 0.5f * MathF.Sin(time * 6.5f)) : 0f;
            float mpPulse = _targetMpPct < 0.15f && _state.MaximumMana > 0 ? 0.15f * (0.5f + 0.5f * MathF.Sin(time * 5f)) : 0f;
            HudOrb.Draw(sb, _hpOrbRect, _displayHpPct, _trailHpPct, HudOrb.Health, hpPulse, time, alpha);
            HudOrb.Draw(sb, _mpOrbRect, _displayMpPct, _trailMpPct, HudOrb.Mana, mpPulse, time + 17f, alpha);
            DrawRing(sb, _hpRingRect, false, hpPulse, alpha);
            DrawRing(sb, _mpRingRect, true, 0f, alpha);

            if (_state.MaximumHealth > 0)
                DrawOrbText(sb, _hpOrbRect, _healthText, _healthMaxText, alpha);
            if (_state.MaximumMana > 0)
                DrawOrbText(sb, _mpOrbRect, _manaText, _manaMaxText, alpha);

            DrawHoverHint(sb, alpha);
        }

        private void DrawObsidianConsoleBar(SpriteBatch sb, Texture2D pixel, float alpha)
        {
            Rectangle r = _bandRect;
            // Subtle outer drop shadow for depth over dungeon terrain
            sb.Draw(pixel, new Rectangle(r.X, r.Y - 2, r.Width, r.Height + 5), Color.Black * (0.45f * alpha));
            // Deep matte obsidian vertical gradient fill
            UiDrawHelper.DrawVerticalGradient(sb, r, ObsidianTop * (0.96f * alpha), ObsidianBot * (0.98f * alpha), 12);
            // Subtle top specular sheen & hairline brushed antique-gold rails
            sb.Draw(pixel, new Rectangle(r.X, r.Y, r.Width, 1), GoldTrim * (0.92f * alpha));
            sb.Draw(pixel, new Rectangle(r.X, r.Y + 1, r.Width, 1), Color.Black * (0.75f * alpha));
            sb.Draw(pixel, new Rectangle(r.X, r.Y + 2, r.Width, 1), GoldTrimDim * (0.45f * alpha));
            sb.Draw(pixel, new Rectangle(r.X, r.Bottom - 2, r.Width, 1), Color.Black * (0.75f * alpha));
            sb.Draw(pixel, new Rectangle(r.X, r.Bottom - 1, r.Width, 1), GoldTrim * (0.85f * alpha));

            // Minimalist centered top diamond finial (matches Style A's sleek top-center notch between SD & AG)
            int cx = r.Center.X;
            int peakY = r.Y - 5;
            for (int dy = 0; dy <= 5; dy++)
            {
                int half = dy;
                sb.Draw(pixel, new Rectangle(cx - half, peakY + dy, half * 2 + 1, 1), ObsidianTop * alpha);
                sb.Draw(pixel, new Rectangle(cx - half, peakY + dy, 1, 1), GoldTrimBright * (0.9f * alpha));
                sb.Draw(pixel, new Rectangle(cx + half, peakY + dy, 1, 1), GoldTrimBright * (0.9f * alpha));
            }
            sb.Draw(pixel, new Rectangle(cx - 1, r.Y - 1, 3, 3), GoldTrimBright * alpha);

            // Subtle vertical brushed-gold divider separating Q/W/E potions from 1-0 skills
            if (_slotRects.Length >= PotionSlotCount + 1)
            {
                int divX = (_slotRects[PotionSlotCount - 1].Right + _slotRects[PotionSlotCount].X) / 2;
                int divY = _slotRects[0].Y + 4;
                int divH = _slotRects[0].Height - 8;
                sb.Draw(pixel, new Rectangle(divX, divY, 1, divH), GoldTrimDim * (0.8f * alpha));
                sb.Draw(pixel, new Rectangle(divX - 1, divY + divH / 2 - 1, 3, 3), GoldTrim * (0.9f * alpha));
            }
        }

        /// <summary>
        /// Soft shade under the whole HUD so it reads over bright ground: darker toward the bottom edge and fading out
        /// sideways past the trays, so it has no visible edge.
        /// </summary>
        private void DrawShade(SpriteBatch sb, float alpha)
        {
            const int fade = 90, strips = 18;
            int vw = UiScaler.VirtualSize.X, vh = UiScaler.VirtualSize.Y;
            int top = _bandRect.Y - 16;
            int left = _leftTrayRect.X + 30, right = _rightTrayRect.Right - 30;
            Color dark = Color.Black * (0.5f * alpha);

            UiDrawHelper.DrawVerticalGradient(sb, new Rectangle(left, top, right - left, vh - top), Color.Transparent, dark, 16);
            int stripWidth = (int)MathF.Ceiling(fade / (float)strips);
            for (int i = 0; i < strips; i++)
            {
                float t = 1f - (i + 0.5f) / strips;      // 1 next to the centre part, 0 at the outer end
                Color c = dark * (t * t);
                int offset = i * stripWidth;
                var l = new Rectangle(left - offset - stripWidth, top, stripWidth, vh - top);
                var r = new Rectangle(right + offset, top, stripWidth, vh - top);
                if (l.Right > 0)
                    UiDrawHelper.DrawVerticalGradient(sb, l, Color.Transparent, c, 8);
                if (r.X < vw)
                    UiDrawHelper.DrawVerticalGradient(sb, r, Color.Transparent, c, 8);
            }
        }

        private static void DrawRing(SpriteBatch sb, Rectangle rect, bool mirrored, float warning, float alpha)
        {
            Texture2D? ring = OrnateAssets.Get("Hud/Dark/orb_ring") ?? OrnateAssets.Get("Hud/orb_ring");
            if (ring == null)
                return;

            Color tint = Color.Lerp(Color.White, new Color(255, 145, 130), Math.Min(1f, warning * 3f));
            sb.Draw(ring, rect, null, tint * alpha, 0f, Vector2.Zero, mirrored ? SpriteEffects.FlipHorizontally : SpriteEffects.None, 0f);
        }

        private static void DrawOrbText(SpriteBatch sb, Rectangle orb, string value, string max, float alpha)
        {
            Vector2 valueSize = OrnateDraw.Measure(value, 16f);
            Vector2 maxSize = OrnateDraw.Measure(max, 11f);
            float y = orb.Center.Y - (valueSize.Y + maxSize.Y - 4f) / 2f + 4f;
            OrnateDraw.Text(sb, value, new Vector2(orb.Center.X - valueSize.X / 2f, y), 16f, Color.White, alpha, bold: true);
            OrnateDraw.Text(sb, max, new Vector2(orb.Center.X - maxSize.X / 2f, y + valueSize.Y - 4f), 11f, new Color(225, 215, 200), alpha);
        }

        /// <summary>Slim gauge (SD, AG): dark track with a bronze rim, gradient fill and a slow sheen.</summary>
        private static void DrawGauge(SpriteBatch sb, Rectangle rect, float pct, Color dark, Color bright, float time, float alpha)
        {
            Texture2D pixel = GraphicsManager.Instance.Pixel;
            sb.Draw(pixel, new Rectangle(rect.X - 1, rect.Y - 1, rect.Width + 2, rect.Height + 2), new Color(110, 84, 46) * (0.9f * alpha));
            sb.Draw(pixel, rect, new Color(8, 7, 6) * alpha);

            int fill = (int)MathF.Round(rect.Width * MathHelper.Clamp(pct, 0f, 1f));
            if (fill <= 0)
                return;

            var filled = new Rectangle(rect.X, rect.Y, fill, rect.Height);
            UiDrawHelper.DrawVerticalGradient(sb, filled, bright * alpha, dark * alpha, 8);
            sb.Draw(pixel, new Rectangle(filled.X, filled.Y, filled.Width, 1), Color.White * (0.35f * alpha));

            // Sheen sweeping along the filled part.
            float phase = time * 0.35f % 1.6f - 0.3f;
            int sheenX = rect.X + (int)(phase * rect.Width);
            var sheen = Rectangle.Intersect(new Rectangle(sheenX, rect.Y, 24, rect.Height), filled);
            if (sheen.Width > 0)
                UiDrawHelper.DrawHorizontalGradient(sb, sheen, Color.Transparent, Color.White * (0.35f * alpha), 8);
        }

        private double ExperiencePercent()
        {
            if (_state.ExperienceForNextLevel == 0 && _state.Experience == 0)
                return 0;

            int level = _state.Level;
            ulong previous = Client.Main.Core.Client.CharacterState.CalculateExperienceForLevel(level);
            ulong next = _state.ExperienceForNextLevel > previous
                ? _state.ExperienceForNextLevel
                : Client.Main.Core.Client.CharacterState.CalculateExperienceForLevel(level + 1);
            ulong needed = next > previous ? next - previous : 1UL;
            ulong inLevel = _state.Experience >= previous ? _state.Experience - previous : 0UL;
            return Math.Clamp(inLevel / (double)needed * 100.0, 0.0, 100.0);
        }

        private void DrawExp(SpriteBatch sb, float time, float alpha)
        {
            Texture2D pixel = GraphicsManager.Instance.Pixel;
            Rectangle rect = _expBarRect;
            sb.Draw(pixel, new Rectangle(rect.X - 1, rect.Y - 1, rect.Width + 2, rect.Height + 2), Color.Black * (0.85f * alpha));
            UiDrawHelper.DrawBorder(sb, rect, new Color(110, 84, 46) * alpha);
            Rectangle track = new(rect.X + 1, rect.Y + 1, rect.Width - 2, rect.Height - 2);
            sb.Draw(pixel, track, new Color(10, 9, 8) * alpha);

            double percent = ExperiencePercent();
            int fill = (int)(track.Width * MathHelper.Clamp((float)(percent / 100.0), 0f, 1f));
            if (fill > 0)
            {
                var filled = new Rectangle(track.X, track.Y, fill, track.Height);
                UiDrawHelper.DrawVerticalGradient(sb, filled, new Color(250, 214, 120) * alpha, new Color(132, 92, 30) * alpha, 8);
                sb.Draw(pixel, new Rectangle(filled.Right - 2, filled.Y, 2, filled.Height), new Color(255, 240, 190) * (0.8f * alpha));
                float phase = time * 0.18f % 1.4f - 0.2f;
                var sheen = Rectangle.Intersect(new Rectangle(track.X + (int)(phase * track.Width), track.Y, 40, track.Height), filled);
                if (sheen.Width > 0)
                    UiDrawHelper.DrawHorizontalGradient(sb, sheen, Color.Transparent, Color.White * (0.3f * alpha), 8);
            }

            for (int i = 1; i < 10; i++)
            {
                int x = track.X + track.Width * i / 10;
                sb.Draw(pixel, new Rectangle(x, track.Y, 1, track.Height), Color.Black * (0.45f * alpha));
            }

            string text = Localization.Loc.IsChinese
                ? $"等级 {_state.Level}   {percent:F1}%"
                : $"Lv. {_state.Level}   {percent:F1}%";
            OrnateDraw.TextCentered(sb, text, new Rectangle(rect.X, rect.Y, rect.Width, rect.Height + 1), 12f, new Color(255, 236, 190), alpha, bold: true);

            DrawFloatingExpPopups(sb, time, alpha);
        }

        private bool TryGetHeroOverheadVirtualPos(out Vector2 virtualPos)
        {
            virtualPos = new Vector2(UiScaler.VirtualSize.X * 0.5f, UiScaler.VirtualSize.Y * 0.36f);
            var hero = (Scene as Scenes.GameScene)?.Hero;
            var gd = GraphicsDevice ?? MuGame.Instance?.GraphicsDevice;
            if (hero == null || hero.Hidden || hero.Status != GameControlStatus.Ready || gd == null || Camera.Instance == null)
                return false;

            BoundingBox bounds = hero.BoundingBoxWorld;
            Vector3 anchor;
            if (bounds.Max.Z > bounds.Min.Z + 10f)
            {
                anchor = new Vector3(
                    (bounds.Min.X + bounds.Max.X) * 0.5f,
                    (bounds.Min.Y + bounds.Max.Y) * 0.5f,
                    bounds.Max.Z + 34f);
            }
            else
            {
                anchor = hero.WorldPosition.Translation + new Vector3(0f, 0f, 185f);
            }

            Vector3 projected = gd.Viewport.Project(
                anchor,
                Camera.Instance.Projection,
                Camera.Instance.View,
                Matrix.Identity);

            if (projected.Z < 0f || projected.Z > 1f)
                return false;

            Vector2 v = UiScaler.ToVirtual(new Vector2(projected.X, projected.Y));
            // Sit slightly above any hero nameplate / self-hit text, clamped safely inside screen bounds.
            virtualPos = new Vector2(
                Math.Clamp(v.X, 90f, Math.Max(90f, UiScaler.VirtualSize.X - 90f)),
                Math.Clamp(v.Y - 12f, 74f, Math.Max(74f, UiScaler.VirtualSize.Y - 140f)));
            return true;
        }

        private bool TryGetPetOverheadVirtualPos(out Vector2 virtualPos)
        {
            virtualPos = default;
            var pet = (Scene as Scenes.GameScene)?.Hero?.EquippedHelper;
            var gd = GraphicsDevice ?? MuGame.Instance?.GraphicsDevice;
            if (pet == null || pet.Hidden || pet.Kind == Objects.Pets.FlyingHelperKind.None ||
                pet.Status != GameControlStatus.Ready || gd == null || Camera.Instance == null)
            {
                return false;
            }

            BoundingBox bounds = pet.BoundingBoxWorld;
            Vector3 anchor;
            if (bounds.Max.Z > bounds.Min.Z + 5f)
            {
                anchor = new Vector3(
                    (bounds.Min.X + bounds.Max.X) * 0.5f,
                    (bounds.Min.Y + bounds.Max.Y) * 0.5f,
                    bounds.Max.Z + 18f);
            }
            else
            {
                anchor = pet.WorldPosition.Translation + new Vector3(0f, 0f, 75f);
            }

            Vector3 projected = gd.Viewport.Project(
                anchor,
                Camera.Instance.Projection,
                Camera.Instance.View,
                Matrix.Identity);

            if (projected.Z < 0f || projected.Z > 1f)
                return false;

            Vector2 v = UiScaler.ToVirtual(new Vector2(projected.X, projected.Y));
            virtualPos = new Vector2(
                Math.Clamp(v.X, 80f, Math.Max(80f, UiScaler.VirtualSize.X - 80f)),
                Math.Clamp(v.Y - 8f, 68f, Math.Max(68f, UiScaler.VirtualSize.Y - 140f)));
            return true;
        }

        private void DrawFloatingExpPopups(SpriteBatch sb, float time, float alpha)
        {
            s_lastHudTimeSec = time;
            const double lifeSec = 1.35;

            lock (s_expFloatLock)
            {
                for (int i = s_expFloats.Count - 1; i >= 0; i--)
                {
                    if (time - s_expFloats[i].CreatedSec >= lifeSec)
                        s_expFloats.RemoveAt(i);
                }

                for (int i = s_zenFloats.Count - 1; i >= 0; i--)
                {
                    if (time - s_zenFloats[i].CreatedSec >= lifeSec)
                        s_zenFloats.RemoveAt(i);
                }

                if (s_expFloats.Count == 0 && s_zenFloats.Count == 0)
                    return;

                TryGetHeroOverheadVirtualPos(out Vector2 headPos);

                for (int i = 0; i < s_expFloats.Count; i++)
                {
                    var item = s_expFloats[i];
                    float p = Math.Clamp((float)((time - item.CreatedSec) / lifeSec), 0f, 1f);
                    // Smooth ease-out rise above the hero's head with crisp early pop and late fade.
                    float rise = (1f - (1f - p) * (1f - p)) * 36f;
                    float fade = p < 0.10f
                        ? (p / 0.10f)
                        : (p > 0.68f ? Math.Clamp(1f - (p - 0.68f) / 0.32f, 0f, 1f) : 1f);

                    string expLabel = $"+{item.Amount:N0} EXP";
                    int drawX = (int)MathF.Round(headPos.X + item.HorizontalJitter) - 74;
                    int drawY = (int)MathF.Round(headPos.Y - rise);
                    OrnateDraw.TextCentered(
                        sb,
                        expLabel,
                        new Rectangle(drawX, drawY, 148, 16),
                        11.5f,
                        new Color(255, 232, 126),
                        alpha * fade,
                        bold: true);
                }

                if (s_zenFloats.Count == 0)
                    return;

                bool hasPetAnchor = TryGetPetOverheadVirtualPos(out Vector2 zenAnchor);
                if (!hasPetAnchor)
                    zenAnchor = new Vector2(headPos.X, headPos.Y - 18f);

                for (int i = 0; i < s_zenFloats.Count; i++)
                {
                    var item = s_zenFloats[i];
                    float p = Math.Clamp((float)((time - item.CreatedSec) / lifeSec), 0f, 1f);
                    float rise = (1f - (1f - p) * (1f - p)) * 36f;
                    float fade = p < 0.10f
                        ? (p / 0.10f)
                        : (p > 0.68f ? Math.Clamp(1f - (p - 0.68f) / 0.32f, 0f, 1f) : 1f);

                    string zenLabel = Localization.Loc.IsChinese
                        ? $"+{item.Amount:N0} 金币"
                        : $"+{item.Amount:N0} Zen";
                    int drawX = (int)MathF.Round(zenAnchor.X + item.HorizontalJitter) - 80;
                    int drawY = (int)MathF.Round(zenAnchor.Y - rise);
                    OrnateDraw.TextCentered(
                        sb,
                        zenLabel,
                        new Rectangle(drawX, drawY, 160, 16),
                        11.5f,
                        new Color(255, 204, 68),
                        alpha * fade,
                        bold: true);
                }
            }
        }

        private void DrawQuickSlots(SpriteBatch sb, Texture2D pixel)
        {
            float alpha = Alpha;

            for (int i = 0; i < _slotRects.Length; i++)
            {
                Rectangle rect = _slotRects[i];
                bool active = i == _activeSkillSlot;
                bool hover = i == _hoveredSlot;
                var inner = new Rectangle(rect.X + 2, rect.Y + 2, rect.Width - 4, rect.Height - 4);

                // Clean recessed obsidian glass slot well (Style A)
                UiDrawHelper.DrawVerticalGradient(sb, inner, SlotWellTop * alpha, SlotWellBot * alpha, 8);
                sb.Draw(pixel, new Rectangle(inner.X, inner.Y, inner.Width, 1), Color.Black * (0.75f * alpha));

                if (hover)
                    sb.Draw(pixel, inner, new Color(255, 220, 140) * (0.10f * alpha));

                if (i >= PotionSlotCount && _slotSkills[i] != null)
                    DrawSkillIcon(sb, inner, _slotSkills[i]!);
                if (i < PotionSlotCount)
                {
                    DrawPotionSlotContent(sb, pixel, inner, i);
                    if (_totalTime < _potionFlashUntil[i])
                    {
                        float t = (float)((_potionFlashUntil[i] - _totalTime) / 0.22);
                        Color flashColor = i == 0 ? new Color(255, 110, 100) : i == 1 ? new Color(110, 175, 255) : new Color(255, 224, 130);
                        sb.Draw(pixel, inner, flashColor * (0.42f * t * alpha));
                        UiDrawHelper.DrawBorder(sb, inner, flashColor * (0.95f * t * alpha));
                    }
                }

                // Hairline brushed antique-gold frame; crisp bright-gold highlight when active or hovered
                Color outerBorder = active
                    ? GoldTrimBright
                    : hover ? GoldTrim : GoldTrimDim;
                UiDrawHelper.DrawBorder(sb, rect, outerBorder * (0.95f * alpha), 1);

                // Subtle 2px gold corner ticks on active slot
                if (active)
                {
                    float pulse = 0.72f + 0.28f * MathF.Sin((float)_totalTime * 3.5f);
                    Color glow = GoldTrimBright * (pulse * alpha);
                    UiDrawHelper.DrawBorder(sb, new Rectangle(rect.X + 1, rect.Y + 1, rect.Width - 2, rect.Height - 2), glow, 1);
                }

                Color keyColor = active ? GoldTrimBright : hover ? Color.White : new Color(196, 184, 162);
                OrnateDraw.Text(sb, SlotKeyLabels[i], new Vector2(rect.X + 4, rect.Y + 2), 11f, keyColor, alpha, bold: true);
            }
        }

        private void DrawMenuButtons(SpriteBatch sb, Texture2D pixel, float alpha)
        {
            // Sleek obsidian side docks with razor-thin antique-gold border (matches Style A)
            foreach (Rectangle tray in new[] { _leftTrayRect, _rightTrayRect })
            {
                sb.Draw(pixel, new Rectangle(tray.X - 2, tray.Y - 2, tray.Width + 4, tray.Height + 4), Color.Black * (0.45f * alpha));
                UiDrawHelper.DrawVerticalGradient(sb, tray, ObsidianTop * (0.95f * alpha), ObsidianBot * (0.98f * alpha), 10);
                UiDrawHelper.DrawBorder(sb, tray, GoldTrim * (0.88f * alpha), 1);
                UiDrawHelper.DrawBorder(sb, new Rectangle(tray.X + 2, tray.Y + 2, tray.Width - 4, tray.Height - 4), GoldTrimDim * (0.45f * alpha), 1);
            }

            for (int i = 0; i < _btnRects.Length; i++)
            {
                Rectangle rect = _btnRects[i];
                bool hover = i == _hoveredButton;

                // Individual beveled obsidian icon tile
                Color tileTop = hover ? new Color(46, 40, 32) : ObsidianTileTop;
                Color tileBot = hover ? new Color(22, 18, 14) : ObsidianTileBot;
                UiDrawHelper.DrawVerticalGradient(sb, rect, tileTop * alpha, tileBot * alpha, 8);
                UiDrawHelper.DrawBorder(sb, rect, (hover ? GoldTrimBright : GoldTrim) * (0.92f * alpha), 1);
                UiDrawHelper.DrawBorder(sb, new Rectangle(rect.X + 2, rect.Y + 2, rect.Width - 4, rect.Height - 4), Color.Black * (0.7f * alpha), 1);

                // Crisp Nano Banana brushed antique-gold icon filling ~84% of the button cleanly
                int pad = hover ? 3 : 4;
                var iconRect = new Rectangle(rect.X + pad, rect.Y + pad, rect.Width - pad * 2, rect.Height - pad * 2);
                Texture2D? darkIcon = OrnateAssets.Get(MenuDarkIcons[i]);
                if (darkIcon != null)
                {
                    sb.Draw(darkIcon, iconRect, (hover ? Color.White : new Color(238, 230, 214)) * alpha);
                }
                else
                {
                    Texture2D? emblem = OrnateAssets.Emblem(MenuIcons[i]);
                    if (emblem != null)
                        sb.Draw(emblem, iconRect, (hover ? Color.White : new Color(230, 222, 206)) * alpha);
                    else
                        OrnateDraw.Icon(sb, MenuIcons[i], iconRect, alpha);
                }
            }
        }

        private void DrawHoverHint(SpriteBatch sb, float alpha)
        {
            Point mouse = PointerForHitTest(MuGame.Instance.UiMouseState.Position);
            if (_hoveredButton >= 0)
            {
                OrnateItemUi.Hint(sb, _btnRects[_hoveredButton], MenuHints[_hoveredButton], alpha);
                return;
            }

            if (!_potionPickerOpen && _hoveredSlot >= 0 && _hoveredSlot < PotionSlotCount && _hoveredSlot < _slotRects.Length)
            {
                string keyLabel = SlotKeyLabels[_hoveredSlot];
                var assign = _potionAssignments[_hoveredSlot];
                string itemTitle = assign.HasValue
                    ? (ItemDatabase.GetItemDefinition(assign.Value.Group, (short)assign.Value.Id)?.Name ?? keyLabel)
                    : (Localization.Loc.IsChinese ? "空药水格" : "Empty Potion Slot");
                string hint = Localization.Loc.IsChinese
                    ? $"{itemTitle} ({keyLabel})  点击/按{keyLabel}使用 · 右键/长按更换"
                    : $"{itemTitle} ({keyLabel})  Click/{keyLabel}: Use · Right-click/Hold: Change";
                OrnateItemUi.Hint(sb, _slotRects[_hoveredSlot], hint, alpha);
                return;
            }

            if (_sdBarRect.Contains(mouse) && _state.MaximumShield > 0)
                OrnateItemUi.Hint(sb, _sdBarRect, Localization.Loc.IsChinese ? $"防护值 (SD)  {_state.CurrentShield} / {_state.MaximumShield}" : $"Shield (SD)  {_state.CurrentShield} / {_state.MaximumShield}", alpha, SdFill);
            else if (_agBarRect.Contains(mouse) && _state.MaximumAbility > 0)
                OrnateItemUi.Hint(sb, _agBarRect, Localization.Loc.IsChinese ? $"技能值 (AG)  {_state.CurrentAbility} / {_state.MaximumAbility}" : $"Ability (AG)  {_state.CurrentAbility} / {_state.MaximumAbility}", alpha, AgFill);
            else if (InCircle(_hpOrbRect, mouse))
                OrnateItemUi.Hint(sb, _hpOrbRect, Localization.Loc.IsChinese ? $"生命值  {_state.CurrentHealth} / {_state.MaximumHealth}" : $"Health  {_state.CurrentHealth} / {_state.MaximumHealth}", alpha, new Color(255, 150, 130));
            else if (InCircle(_mpOrbRect, mouse))
                OrnateItemUi.Hint(sb, _mpOrbRect, Localization.Loc.IsChinese ? $"魔法值  {_state.CurrentMana} / {_state.MaximumMana}" : $"Mana  {_state.CurrentMana} / {_state.MaximumMana}", alpha, new Color(150, 190, 255));
            else if (_expBarRect.Contains(mouse))
                OrnateItemUi.Hint(sb, _expBarRect, Localization.Loc.IsChinese ? $"经验值  {ExperiencePercent():F2}%  (等级 {_state.Level})" : $"Experience  {ExperiencePercent():F2}%  (Level {_state.Level})", alpha, OrnateStyle.Gold);
        }
    }
}
