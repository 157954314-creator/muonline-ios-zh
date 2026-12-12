using System;
using System.Collections.Generic;
using Client.Main.Controllers;
using Client.Main.Controls.UI.Common;
using Client.Main.Controls.UI.Game.Common;
using Client.Main.Controls.UI.Game.Inventory;
using Client.Main.Controls.UI.Ornate;
using Client.Main.Core.Utilities;
using Client.Main.Models;
using Client.Main.Scenes;
using Microsoft.Extensions.Logging;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace Client.Main.Controls.UI.Game.Character
{
    // Authentic MU Season 6 vertical Character Info panel (304x644, 190x429 S6 ratio) built from POT-cropped
    // original Data/Interface newui_* textures, matching the live S6 panel 1:1 while preserving mobile-friendly
    // +1/+10/+50/+100 batch point allocation and hold-to-repeat.
    public partial class CharacterInfoWindowControl
    {
        private const int OrnateWidth = S6ClassicFrame.PanelWidth;   // 304
        private const int OrnateHeight = S6ClassicFrame.PanelHeight; // 644
        private const int OrnateMinTop = 10;
        private const int HeaderDragHeight = 56;
        private const int StatHeaderHeight = 32;
        private const float HoldInitialDelaySeconds = 0.38f;
        private const float HoldRepeatIntervalSeconds = 0.16f;

        private static readonly int[] StatAddSteps = { 1, 10, 50, 100 };

        private static readonly string[] StatNames = Localization.Loc.IsChinese
            ? new[] { "力量", "敏捷", "体力", "智力", "统率" }
            : new[] { "Strength", "Agility", "Vitality", "Energy", "Command" };

        private static readonly Color TitleNameColor = new(138, 246, 168);
        private static readonly Color LevelYellow = new(235, 224, 96);
        private static readonly Color PointsOrange = new(255, 180, 72);
        private static readonly Color FruitBlue = new(108, 190, 255);
        private static readonly Color StatNameGold = new(235, 212, 118);
        private static readonly Color StatValueColor = new(242, 232, 168);
        private static readonly Color AddedColor = new(126, 238, 132);
        private static readonly Color DetailTextColor = new(236, 238, 244);

        private sealed class OrnateStatCard
        {
            public int Index;
            public string Value = string.Empty;
            public string Added = string.Empty;
            public readonly List<(string Text, Color Color, string BonusSuffix)> Details = new();
            public Rectangle HeaderLocal;
            public Rectangle PlusLocal;
            public int DetailLineHeight;
            public bool CanAdd;
        }

        private readonly List<OrnateStatCard> _ornateCards = new();
        private readonly Rectangle[] _ornateStepLocals = new Rectangle[4];
        private readonly Rectangle[] _s6BottomBtnLocals = new Rectangle[4];
        private Rectangle _s6SummaryTableLocal;
        private Rectangle _ornateCharmBannerLocal;
        private string _ornateCharmBannerText = string.Empty;
        private string _ornateName = string.Empty, _ornateClass = string.Empty;
        private string _ornateLevel = string.Empty, _ornatePoints = string.Empty;
        private string _ornateExp = string.Empty;
        private string _ornateFruitRate = string.Empty, _ornateFruitCount = string.Empty;
        private bool _ornateHasLevelUpPoints;
        private float _ornateExpPct;
        private int _statAddStep = 1;
        private int _ornateHoveredStep = -1;
        private int _ornateHoveredPlus = -1;
        private int _ornatePressedPlus = -1;
        private bool _ornatePlusTriggeredOnPress;
        private int _s6HoveredBottomBtn = -1;
        private int _s6PressedBottomBtn = -1;
        private float _ornateHoldElapsed;
        private float _ornateHoldRepeatTimer;
        private bool _ornateDragging, _ornateMoved;
        private Point _ornateDragOffset;

        /// <summary>Rebuilds the S6 vertical character panel layout and texts from the latest snapshot.</summary>
        private void BuildOrnate(CharacterInfoSnapshot s)
        {
            bool zh = Localization.Loc.IsChinese;
            _ornateName = string.IsNullOrEmpty(s.Name) ? (zh ? "角色" : "Character") : s.Name;
            _ornateClass = CharacterClassDatabase.GetClassName(s.Class);
            _ornateLevel = s.MasterLevel > 0
                ? (zh ? $"等级: {s.Level}  大师: {s.MasterLevel}" : $"Lv.{s.Level}  M.{s.MasterLevel}")
                : (zh ? $"等级: {s.Level}" : $"Level: {s.Level}");

            ulong previous = Client.Main.Core.Client.CharacterState.CalculateExperienceForLevel(s.Level);
            ulong next = s.ExperienceForNextLevel > previous
                ? s.ExperienceForNextLevel
                : Client.Main.Core.Client.CharacterState.CalculateExperienceForLevel(s.Level + 1);
            ulong inLevel = s.Experience >= previous ? s.Experience - previous : 0;
            ulong needed = next > previous ? next - previous : 0;
            _ornateExpPct = needed > 0 ? MathHelper.Clamp((float)(inLevel / (double)needed), 0f, 1f) : 0f;
            _ornateExp = zh
                ? $"经验值: {s.Experience} / {next}"
                : $"EXP: {s.Experience} / {next}";

            _ornateHasLevelUpPoints = s.LevelUpPoints > 0;
            ushort points = s.MasterLevel > 0 && s.LevelUpPoints == 0 ? s.MasterLevelUpPoints : s.LevelUpPoints;
            _ornatePoints = s.LevelUpPoints > 0
                ? (zh ? $"点数: {s.LevelUpPoints}" : $"Points: {s.LevelUpPoints}")
                : points > 0
                    ? (zh ? $"大师点: {points}" : $"Master: {points}")
                    : (zh ? "点数: 0" : "Points: 0");

            if (s.Level > 9)
            {
                int addProb = GetFruitProbability(s.UsedFruitPoints, s.MaxFruitPoints);
                int subProb = GetFruitProbability(s.UsedNegativeFruitPoints, s.MaxNegativeFruitPoints);
                _ornateFruitRate = zh ? $"果实 +{addProb}% | -{subProb}%" : $"Fruit +{addProb}% | -{subProb}%";
                _ornateFruitCount = zh
                    ? $"生成 {s.UsedFruitPoints}/{s.MaxFruitPoints} | 减少 {s.UsedNegativeFruitPoints}/-{s.MaxNegativeFruitPoints}"
                    : $"Add {s.UsedFruitPoints}/{s.MaxFruitPoints} | Sub {s.UsedNegativeFruitPoints}/-{s.MaxNegativeFruitPoints}";
            }
            else
            {
                _ornateFruitRate = zh ? $"攻击成功率: {s.PvMAttackRate}" : $"Attack Rate: {s.PvMAttackRate}";
                _ornateFruitCount = zh ? $"防御成功率: {s.PvMDefenseRate}" : $"Defense Rate: {s.PvMDefenseRate}";
            }

            // Top recessed S6 metallic summary table (exact Image 1 structure: Level/Points, EXP, Fruit rate & count)
            _s6SummaryTableLocal = new Rectangle(16, 62, OrnateWidth - 32, 102);

            // Optional mobile-friendly batch point step row right below the summary table when LevelUpPoints > 0
            int y = _s6SummaryTableLocal.Bottom + 8;
            if (_ornateHasLevelUpPoints)
            {
                const int stepW = 62, stepH = 24, stepGap = 6;
                int stepStartX = (OrnateWidth - (stepW * 4 + stepGap * 3)) / 2;
                for (int i = 0; i < StatAddSteps.Length; i++)
                {
                    _ornateStepLocals[i] = new Rectangle(stepStartX + i * (stepW + stepGap), y, stepW, stepH);
                }
                y += stepH + 8;
            }
            else
            {
                for (int i = 0; i < _ornateStepLocals.Length; i++)
                    _ornateStepLocals[i] = Rectangle.Empty;
            }

            _ornateCards.Clear();
            bool hasCharmBanner = !string.IsNullOrEmpty(s.PassiveCharmSummaryText);
            _ornateCharmBannerText = hasCharmBanner
                ? (zh ? $"生效光环: {s.PassiveCharmSummaryText}" : $"Auras: {s.PassiveCharmSummaryText}")
                : string.Empty;

            int statCount = s.IsDarkLordFamily ? 5 : 4;
            int detailLineH = s.IsDarkLordFamily ? (hasCharmBanner ? 16 : 17) : (_ornateHasLevelUpPoints ? 18 : 20);
            int blockGap = s.IsDarkLordFamily ? (hasCharmBanner ? 3 : 5) : (_ornateHasLevelUpPoints ? 6 : 9);

            string BonusTag(int v) => v > 0 ? $" (+{v})" : string.Empty;

            for (int i = 0; i < statCount; i++)
            {
                var card = new OrnateStatCard
                {
                    Index = i,
                    CanAdd = s.LevelUpPoints > 0,
                    DetailLineHeight = detailLineH
                };
                ushort baseValue = s.GetBaseStat(i), added = s.GetAddedStat(i);
                card.Value = baseValue.ToString();
                card.Added = added > 0 ? "+" + added : string.Empty;

                switch (i)
                {
                    case 0:
                        if (s.HasPhysicalDamage)
                        {
                            card.Details.Add((
                                zh ? $"攻击力(率): {s.PhysicalMin}~{s.PhysicalMax} ({s.PvMAttackRate})" : $"Attack Damage: {s.PhysicalMin}~{s.PhysicalMax} ({s.PvMAttackRate})",
                                DetailTextColor,
                                BonusTag(s.BuffDamageBonus)));
                            card.Details.Add((zh ? $"PK攻击率: {s.PvPAttackRate}" : $"PvP Attack Rate: {s.PvPAttackRate}", DetailTextColor, string.Empty));
                        }
                        else
                        {
                            card.Details.Add((zh ? $"攻击成功率: {s.PvMAttackRate}" : $"Attack Rate: {s.PvMAttackRate}", DetailTextColor, string.Empty));
                            card.Details.Add((zh ? $"PK攻击率: {s.PvPAttackRate}" : $"PvP Attack Rate: {s.PvPAttackRate}", DetailTextColor, string.Empty));
                        }
                        break;
                    case 1:
                        card.Details.Add((
                            zh ? $"防御力: {s.Defense}" : $"Defense: {s.Defense}",
                            DetailTextColor,
                            BonusTag(s.BuffDefenseBonus)));
                        string speedLabel = s.HasMagicalDamage
                            ? (zh ? $"攻/魔速: {s.AttackSpeed} / {s.MagicSpeed}" : $"Atk/Mag Spd: {s.AttackSpeed}/{s.MagicSpeed}")
                            : (zh ? $"攻击速度: {s.AttackSpeed}" : $"Attack Speed: {s.AttackSpeed}");
                        card.Details.Add((speedLabel, new Color(216, 152, 255), BonusTag(s.BuffSpeedBonus)));
                        card.Details.Add((zh ? $"防御率: {s.PvMDefenseRate}  (PK {s.PvPDefenseRate})" : $"Defense Rate: {s.PvMDefenseRate} (PvP {s.PvPDefenseRate})", DetailTextColor, string.Empty));
                        break;
                    case 2:
                        card.Details.Add((
                            zh ? $"生命值(HP): {s.CurrentHealth} / {s.MaxHealth}" : $"Health (HP): {s.CurrentHealth} / {s.MaxHealth}",
                            DetailTextColor,
                            BonusTag(s.BuffMaxHpBonus)));
                        card.Details.Add((
                            zh ? $"防护值(SD): {s.CurrentShield} / {s.MaxShield}" : $"Shield (SD): {s.CurrentShield} / {s.MaxShield}",
                            DetailTextColor,
                            BonusTag(s.CharmMaxSdBonus)));
                        break;
                    case 3:
                        card.Details.Add((
                            zh ? $"魔法值(MP): {s.CurrentMana} / {s.MaxMana}" : $"Mana (MP): {s.CurrentMana} / {s.MaxMana}",
                            DetailTextColor,
                            BonusTag(s.BuffMaxMpBonus)));
                        if (s.HasMagicalDamage)
                        {
                            card.Details.Add((
                                zh ? $"魔法攻击力: {s.MagicalMin} ~ {s.MagicalMax}" : $"Wizardry: {s.MagicalMin} ~ {s.MagicalMax}",
                                DetailTextColor,
                                BonusTag(s.BuffMagicBonus)));
                        }
                        card.Details.Add((
                            zh ? $"技能值(AG): {s.CurrentAbility} / {s.MaxAbility}" : $"Ability (AG): {s.CurrentAbility} / {s.MaxAbility}",
                            DetailTextColor,
                            BonusTag(s.CharmMaxAgBonus)));
                        break;
                    case 4:
                        card.Details.Add((zh ? "统率加成: 宠物与团队光环" : "Command: Pet & Party Bonus", DetailTextColor, string.Empty));
                        break;
                }

                card.HeaderLocal = new Rectangle(16, y, OrnateWidth - 32, StatHeaderHeight);
                int plusW = _statAddStep > 1 ? 48 : 28;
                int plusH = 24;
                card.PlusLocal = new Rectangle(
                    card.HeaderLocal.Right - plusW - 3,
                    card.HeaderLocal.Y + (StatHeaderHeight - plusH) / 2,
                    plusW,
                    plusH);

                _ornateCards.Add(card);
                y += StatHeaderHeight + 4 + card.Details.Count * detailLineH + blockGap;
            }

            // 4 authentic S6 bottom square icon buttons (Exit, Quest, Pet, Master Skill Tree)
            const int bW = 58, bH = 44, bGap = 12;
            int bStartX = (OrnateWidth - (bW * 4 + bGap * 3)) / 2;
            int bY = OrnateHeight - bH - 12;
            for (int i = 0; i < 4; i++)
            {
                _s6BottomBtnLocals[i] = new Rectangle(bStartX + i * (bW + bGap), bY, bW, bH);
            }

            // Compact active-charm banner cleanly tucked above the 4 bottom buttons whenever passive charms are active
            _ornateCharmBannerLocal = hasCharmBanner
                ? new Rectangle(16, Math.Min(y + 2, bY - 28), OrnateWidth - 32, 22)
                : Rectangle.Empty;

            var size = new Point(OrnateWidth, OrnateHeight);
            if (ControlSize != size)
            {
                ControlSize = size;
                ViewSize = size;
            }
        }

        private Rectangle OrnateAt(Rectangle local) => new(DisplayRectangle.X + local.X, DisplayRectangle.Y + local.Y, local.Width, local.Height);

        /// <summary>A screen (virtual UI) position in layout units: the window is drawn at <see cref="GameControl.Scale"/>.</summary>
        private Point OrnateToLayout(Point screen)
        {
            Point origin = DisplayRectangle.Location;
            float scale = MathF.Max(Scale, 0.01f);
            return new Point(
                origin.X + (int)MathF.Floor((screen.X - origin.X) / scale),
                origin.Y + (int)MathF.Floor((screen.Y - origin.Y) / scale));
        }

        private Rectangle OrnateCloseRect => S6ClassicFrame.GetBuiltInCloseRect(new Rectangle(DisplayRectangle.Location, ViewSize));

        private static Rectangle InflateHitRect(Rectangle rect, int pad)
            => new(rect.X - pad, rect.Y - pad, rect.Width + pad * 2, rect.Height + pad * 2);

        private void HandleOrnateInput(GameTime gameTime)
        {
            var mouse = MuGame.Instance.UiMouseState;
            var previous = MuGame.Instance.PrevUiMouseState;
            bool down = mouse.LeftButton == ButtonState.Pressed;
            bool pressed = down && previous.LeftButton == ButtonState.Released;
            bool released = !down && previous.LeftButton == ButtonState.Pressed;

            Point hit = OrnateToLayout(PointerForHitTest(mouse.Position));
            Rectangle panelBounds = OrnateAt(new Rectangle(0, 0, OrnateWidth, OrnateHeight));
            if (pressed && panelBounds.Contains(hit))
            {
                BringToFront();
            }

            _closeHovered = InflateHitRect(OrnateCloseRect, 5).Contains(hit);
            if (released && _closeHovered)
            {
                HideWindow();
                SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                return;
            }

            // Window dragging disabled so Character Info window stays locked in place.
            _ornateDragging = false;
            if (_ornateDragging)
            {
                if (!down)
                {
                    _ornateDragging = false;
                }
                else
                {
                    Point screen = UiScaler.VirtualSize;
                    X = Math.Clamp(mouse.X - _ornateDragOffset.X, 0, Math.Max(0, screen.X - DisplaySize.X));
                    Y = Math.Clamp(mouse.Y - _ornateDragOffset.Y, OrnateMinTop, Math.Max(OrnateMinTop, screen.Y - DisplaySize.Y));
                    return;
                }
            }

            // Bottom S6 buttons: [0]=Close, [1]=Quest, [2]=Pet, [3]=Master Tree
            _s6HoveredBottomBtn = -1;
            for (int i = 0; i < _s6BottomBtnLocals.Length; i++)
            {
                if (InflateHitRect(OrnateAt(_s6BottomBtnLocals[i]), 3).Contains(hit))
                {
                    _s6HoveredBottomBtn = i;
                    break;
                }
            }

            if (pressed && _s6HoveredBottomBtn >= 0)
            {
                _s6PressedBottomBtn = _s6HoveredBottomBtn;
                return;
            }
            if (released && _s6PressedBottomBtn >= 0)
            {
                int clicked = _s6PressedBottomBtn;
                _s6PressedBottomBtn = -1;
                if (clicked == _s6HoveredBottomBtn)
                {
                    SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                    HandleS6BottomButton(clicked);
                }
                return;
            }
            if (!down)
                _s6PressedBottomBtn = -1;

            // Batch step selector (+1 / +10 / +50 / +100)
            _ornateHoveredStep = -1;
            if (_ornateHasLevelUpPoints)
            {
                for (int i = 0; i < StatAddSteps.Length; i++)
                {
                    if (!_ornateStepLocals[i].IsEmpty && InflateHitRect(OrnateAt(_ornateStepLocals[i]), 3).Contains(hit))
                    {
                        _ornateHoveredStep = i;
                        break;
                    }
                }

                if (pressed && _ornateHoveredStep >= 0)
                {
                    _statAddStep = StatAddSteps[_ornateHoveredStep];
                    if (_hasCachedSnapshot)
                        BuildOrnate(_cachedSnapshot);
                    SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                    _ornatePressedPlus = -1;
                    return;
                }
            }

            // Stat "+N" buttons (with forgiving touch padding + hold-to-repeat)
            _ornateHoveredPlus = -1;
            foreach (var card in _ornateCards)
            {
                if (card.CanAdd && InflateHitRect(OrnateAt(card.PlusLocal), 6).Contains(hit))
                {
                    _ornateHoveredPlus = card.Index;
                    break;
                }
            }

            if (pressed && _ornateHoveredPlus >= 0)
            {
                _ornatePressedPlus = _ornateHoveredPlus;
                _ornatePlusTriggeredOnPress = true;
                _ornateHoldElapsed = 0f;
                _ornateHoldRepeatTimer = 0f;
                OnStatButtonClicked(_ornatePressedPlus, _statAddStep);
                return;
            }

            if (released && !_ornatePlusTriggeredOnPress && _ornateHoveredPlus >= 0)
            {
                OnStatButtonClicked(_ornateHoveredPlus, _statAddStep);
                _ornatePressedPlus = -1;
                _ornateHoldElapsed = 0f;
                _ornateHoldRepeatTimer = 0f;
                return;
            }

            if (down && _ornatePressedPlus >= 0)
            {
                if (_ornateHoveredPlus == _ornatePressedPlus && _characterState?.LevelUpPoints > 0)
                {
                    float dt = (float)(gameTime?.ElapsedGameTime.TotalSeconds ?? 0.016);
                    _ornateHoldElapsed += dt;
                    if (_ornateHoldElapsed >= HoldInitialDelaySeconds)
                    {
                        _ornateHoldRepeatTimer += dt;
                        if (_ornateHoldRepeatTimer >= HoldRepeatIntervalSeconds)
                        {
                            _ornateHoldRepeatTimer = 0f;
                            OnStatButtonClicked(_ornatePressedPlus, _statAddStep);
                        }
                    }
                }
                else
                {
                    _ornateHoldElapsed = 0f;
                    _ornateHoldRepeatTimer = 0f;
                }
            }

            if (!down)
            {
                _ornatePressedPlus = -1;
                _ornatePlusTriggeredOnPress = false;
                _ornateHoldElapsed = 0f;
                _ornateHoldRepeatTimer = 0f;
            }
        }

        private void HandleS6BottomButton(int index)
        {
            switch (index)
            {
                case 0:
                    HideWindow();
                    break;
                case 1:
                    _logger.LogInformation("S6 CharacterInfo Quest button clicked.");
                    break;
                case 2:
                    _logger.LogInformation("S6 CharacterInfo Pet button clicked.");
                    break;
                case 3:
                    if (Scene is GameScene gs && gs.MasteryTree != null)
                    {
                        gs.MasteryTree.Visible = !gs.MasteryTree.Visible;
                        gs.MasteryTree.Interactive = gs.MasteryTree.Visible;
                        if (gs.MasteryTree.Visible)
                            gs.MasteryTree.BringToFront();
                    }
                    break;
            }
        }

        private void DrawOrnate(SpriteBatch sb)
        {
            float alpha = Alpha;
            Rectangle frame = new(DisplayRectangle.Location, ViewSize);
            var pixel = GraphicsManager.Instance?.Pixel;

            // 1. Authentic S6 5-piece window frame + built-in golden (X) close button hover glow
            S6ClassicFrame.DrawWindowFrame(sb, frame, _ornateName, alpha, _ornateClass, TitleNameColor);
            S6ClassicFrame.DrawBuiltInCloseHover(sb, frame, _closeHovered, alpha);

            // 2. Top recessed S6 metallic summary table (Level, Points, EXP, Fruit rate & count)
            Rectangle table = OrnateAt(_s6SummaryTableLocal);
            S6ClassicFrame.DrawTableBox(sb, table, alpha);

            var lvlRow = new Rectangle(table.X + 10, table.Y + 8, table.Width - 20, 20);
            OrnateDraw.TextLeft(sb, _ornateLevel, lvlRow, 13.5f, LevelYellow, alpha, bold: true);
            Color ptsCol = _ornateHasLevelUpPoints
                ? Color.Lerp(PointsOrange, Color.White, 0.22f + 0.22f * MathF.Sin((float)(MuGame.Instance.GameTime?.TotalGameTime.TotalSeconds ?? 0) * 3.5f))
                : PointsOrange;
            OrnateDraw.TextRight(sb, _ornatePoints, lvlRow, 13.5f, ptsCol, alpha, bold: _ornateHasLevelUpPoints);

            var expRow = new Rectangle(table.X + 10, table.Y + 30, table.Width - 20, 18);
            OrnateDraw.TextLeft(sb, _ornateExp, expRow, 12.2f, DetailTextColor, alpha);

            if (pixel != null)
            {
                var bar = new Rectangle(table.X + 10, table.Y + 50, table.Width - 20, 4);
                sb.Draw(pixel, bar, new Color(18, 18, 22) * alpha);
                int fill = (int)(bar.Width * _ornateExpPct);
                if (fill > 0)
                    sb.Draw(pixel, new Rectangle(bar.X, bar.Y, fill, bar.Height), new Color(235, 188, 68) * alpha);
            }

            var fruitRow1 = new Rectangle(table.X + 10, table.Y + 58, table.Width - 20, 18);
            var fruitRow2 = new Rectangle(table.X + 10, table.Y + 78, table.Width - 20, 18);
            OrnateDraw.TextLeft(sb, _ornateFruitRate, fruitRow1, 12f, FruitBlue, alpha);
            OrnateDraw.TextLeft(sb, _ornateFruitCount, fruitRow2, 12f, FruitBlue, alpha);

            // 3. Batch stat allocation selector (+1/+10/+50/+100) only when unspent points exist
            if (_ornateHasLevelUpPoints)
            {
                for (int i = 0; i < StatAddSteps.Length; i++)
                {
                    if (_ornateStepLocals[i].IsEmpty) continue;
                    DrawOrnateStepPill(
                        sb,
                        OrnateAt(_ornateStepLocals[i]),
                        $"+{StatAddSteps[i]}",
                        hovered: _ornateHoveredStep == i,
                        selected: _statAddStep == StatAddSteps[i],
                        alpha: alpha);
                }
            }

            // 4. Authentic S6 stacked stat bars (POT-cropped newui_cha_textbox02.tga + crisp left-aligned attributes)
            for (int c = 0; c < _ornateCards.Count; c++)
                DrawS6StatBlock(sb, _ornateCards[c], alpha);

            // 4b. Active passive-charm summary strip showing hidden/recovery bonuses when any charm is active in bag
            if (!_ornateCharmBannerLocal.IsEmpty && !string.IsNullOrEmpty(_ornateCharmBannerText))
            {
                Rectangle banner = OrnateAt(_ornateCharmBannerLocal);
                var px = GraphicsManager.Instance?.Pixel;
                if (px != null)
                {
                    sb.Draw(px, banner, new Color(10, 28, 18, 215) * alpha);
                    UiDrawHelper.DrawBorder(sb, banner, new Color(86, 214, 132) * (0.72f * alpha), 1);
                }
                string clipped = FitBannerText(_ornateCharmBannerText, 10.5f, banner.Width - 10);
                OrnateDraw.TextCentered(sb, clipped, banner, 10.5f, AddedColor, alpha, bold: true);
            }

            // 5. Bottom 4 authentic S6 square icon buttons (Exit, Quest, Pet, Master)
            Texture2D[] btnTex =
            {
                S6ClassicFrame.BtnExit,
                S6ClassicFrame.BtnQuest,
                S6ClassicFrame.BtnPet,
                S6ClassicFrame.BtnMaster
            };
            bool zh = Localization.Loc.IsChinese;
            string[] btnHints = zh
                ? new[] { "关闭 (C)", "任务 (T)", "宠物", "大师技能 (A)" }
                : new[] { "Close (C)", "Quest (T)", "Pet", "Master Tree (A)" };

            for (int i = 0; i < 4; i++)
            {
                Rectangle r = OrnateAt(_s6BottomBtnLocals[i]);
                bool hov = _s6HoveredBottomBtn == i;
                bool prs = _s6PressedBottomBtn == i;
                S6ClassicFrame.DrawSquareActionButton(sb, btnTex[i], r, hov, prs, disabled: false, selected: false, alpha: alpha);
                if (hov)
                    OrnateItemUi.Hint(sb, r, btnHints[i], alpha);
            }
        }

        private void DrawS6StatBlock(SpriteBatch sb, OrnateStatCard card, float alpha)
        {
            Rectangle hdr = OrnateAt(card.HeaderLocal);
            S6ClassicFrame.DrawStatHeaderBox(sb, hdr, alpha);

            // Left stone half (~42% of 170px) holds centered gold stat name; right recessed black box holds centered value
            int splitX = hdr.X + (int)MathF.Round(hdr.Width * 0.415f);
            var nameArea = new Rectangle(hdr.X + 4, hdr.Y, splitX - hdr.X - 6, hdr.Height);
            OrnateDraw.TextCentered(sb, StatNames[card.Index], nameArea, 13.5f, StatNameGold, alpha, bold: true);

            int valueRight = card.CanAdd ? OrnateAt(card.PlusLocal).X - 4 : hdr.Right - 8;
            var valueArea = new Rectangle(splitX + 4, hdr.Y, Math.Max(10, valueRight - (splitX + 4)), hdr.Height);
            string displayVal = card.Added.Length > 0 ? $"{card.Value} {card.Added}" : card.Value;
            OrnateDraw.TextCentered(sb, displayVal, valueArea, 13.5f, card.Added.Length > 0 ? AddedColor : StatValueColor, alpha, bold: true);

            if (card.CanAdd)
            {
                Rectangle plusRect = OrnateAt(card.PlusLocal);
                bool hov = _ornateHoveredPlus == card.Index;
                bool prs = _ornatePressedPlus == card.Index;
                DrawOrnateStatAddButton(sb, plusRect, _statAddStep, hov, prs, alpha);
            }

            int y = hdr.Bottom + 4;
            for (int i = 0; i < card.Details.Count; i++)
            {
                var (text, color, bonusSuffix) = card.Details[i];
                var row = new Rectangle(hdr.X + 10, y, hdr.Width - 16, card.DetailLineHeight);
                OrnateDraw.TextLeft(sb, text, row, 12.5f, color, alpha);
                if (!string.IsNullOrEmpty(bonusSuffix))
                {
                    float baseW = OrnateDraw.Measure(text, 12.5f).X;
                    int bx = row.X + (int)MathF.Ceiling(baseW);
                    int bw = Math.Max(10, row.Right - bx);
                    OrnateDraw.TextLeft(sb, bonusSuffix, new Rectangle(bx, row.Y, bw, row.Height), 12.5f, AddedColor, alpha, bold: true);
                }
                y += card.DetailLineHeight;
            }
        }

        private static string FitBannerText(string text, float fontSize, int maxWidth)
        {
            if (string.IsNullOrEmpty(text) || OrnateDraw.Measure(text, fontSize).X <= maxWidth)
                return text;

            int len = text.Length;
            while (len > 4 && OrnateDraw.Measure(text[..len] + "…", fontSize).X > maxWidth)
                len--;
            return len > 4 ? text[..len] + "…" : text;
        }

        private static void DrawOrnateStepPill(SpriteBatch sb, Rectangle rect, string label, bool hovered, bool selected, float alpha)
        {
            var pixel = GraphicsManager.Instance?.Pixel;
            if (selected && pixel != null)
            {
                Color top = new(184, 128, 38);
                Color bottom = new(112, 72, 18);
                UiDrawHelper.DrawVerticalGradient(sb, new Rectangle(rect.X + 1, rect.Y + 1, rect.Width - 2, rect.Height - 2), top * alpha, bottom * alpha, 6);
                sb.Draw(pixel, new Rectangle(rect.X + 2, rect.Y + 1, Math.Max(0, rect.Width - 4), 1), new Color(255, 232, 160) * (0.65f * alpha));
                UiDrawHelper.DrawBorder(sb, rect, new Color(255, 214, 96) * alpha, 1);
                OrnateDraw.TextCentered(sb, label, rect, 12.8f, Color.White, alpha, bold: true);
                return;
            }

            S6ClassicFrame.DrawThreeFramePillButton(
                sb,
                rect,
                label,
                hovered: hovered,
                pressed: false,
                selected: false,
                disabled: false,
                fontSize: 12.5f,
                alpha: alpha);
            if (hovered && pixel != null)
            {
                UiDrawHelper.DrawBorder(sb, rect, new Color(235, 198, 112) * (0.78f * alpha), 1);
            }
        }

        /// <summary>
        /// Draws the per-stat add-point button in high-contrast S6 bronze/gold for both +1 (authentic BtnPlus icon)
        /// and +10/+50/+100 batch pills so batch buttons never blend into the dark recessed stat bar.
        /// </summary>
        private static void DrawOrnateStatAddButton(SpriteBatch sb, Rectangle rect, int step, bool hovered, bool pressed, float alpha)
        {
            var pixel = GraphicsManager.Instance?.Pixel;
            if (step == 1)
            {
                S6ClassicFrame.DrawSmallIconButton(sb, S6ClassicFrame.BtnPlus, rect, hovered, pressed, alpha: alpha);
                if (pixel != null)
                {
                    Color rim = pressed
                        ? new Color(255, 214, 96) * (0.95f * alpha)
                        : hovered
                            ? new Color(255, 230, 140) * (0.9f * alpha)
                            : new Color(224, 174, 78) * (0.48f * alpha);
                    UiDrawHelper.DrawBorder(sb, rect, rim, 1);
                }
                return;
            }

            Rectangle drawRect = pressed ? new Rectangle(rect.X, rect.Y + 1, rect.Width, rect.Height) : rect;
            if (pixel != null)
            {
                Color top = pressed
                    ? new Color(138, 92, 26)
                    : hovered ? new Color(216, 158, 56) : new Color(182, 126, 40);
                Color bottom = pressed
                    ? new Color(86, 54, 14)
                    : hovered ? new Color(138, 92, 26) : new Color(108, 68, 20);
                UiDrawHelper.DrawVerticalGradient(
                    sb,
                    new Rectangle(drawRect.X + 1, drawRect.Y + 1, Math.Max(1, drawRect.Width - 2), Math.Max(1, drawRect.Height - 2)),
                    top * alpha,
                    bottom * alpha,
                    6);

                if (!pressed)
                {
                    sb.Draw(pixel, new Rectangle(drawRect.X + 2, drawRect.Y + 1, Math.Max(0, drawRect.Width - 4), 1),
                        new Color(255, 234, 168) * (0.58f * alpha));
                }

                Color border = pressed
                    ? new Color(245, 198, 92) * alpha
                    : hovered
                        ? new Color(255, 232, 142) * alpha
                        : new Color(238, 190, 88) * (0.95f * alpha);
                UiDrawHelper.DrawBorder(sb, drawRect, border, 1);
            }

            Color textCol = hovered ? Color.White : new Color(255, 248, 224);
            OrnateDraw.TextCentered(sb, $"+{step}", drawRect, 12.2f, textCol, alpha, bold: true);
        }

        /// <summary>
        /// Docks the S6 vertical Character Info panel to the far right edge (matching authentic S6 Image 1:
        /// Inventory on the left, Character Info on the right), and snaps Inventory cleanly to its left if both are open.
        /// </summary>
        internal void DockForS6Layout(bool force = false)
        {
            if (IsSeason6 || (_ornateMoved && !force))
                return;

            Point screen = UiScaler.VirtualSize;
            bool isMobile = OperatingSystem.IsAndroid() || OperatingSystem.IsIOS();
            if (isMobile && ViewSize.Y > 0)
            {
                float fullHScale = Math.Clamp((screen.Y - 12f) / ViewSize.Y, 0.96f, 1.35f);
                if (MathF.Abs(Scale - fullHScale) > 0.001f)
                    Scale = fullHScale;
            }

            int w = (int)MathF.Round(ViewSize.X * Scale);
            int h = (int)MathF.Round(ViewSize.Y * Scale);
            int rightMargin = Math.Max(8, UiScaler.SafeInsetRight + 6);
            int minTop = isMobile ? 6 : OrnateMinTop;
            int bottomHudReserve = isMobile ? 6 : 56;
            int availH = Math.Max(h, screen.Y - bottomHudReserve);
            int targetY = Math.Clamp((availH - h) / 2, minTop, Math.Max(minTop, screen.Y - h - bottomHudReserve));

            X = Math.Max(8, screen.X - w - rightMargin);
            Y = targetY;

            // Keep Inventory cleanly kissed to Character Info's left when both are open (exact S6 live layout)
            var inv = InventoryControl.Instance;
            if (inv != null && inv.Visible)
            {
                inv.DockForS6Layout();
            }
        }
    }
}
