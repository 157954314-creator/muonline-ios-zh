using System;
using System.Collections.Generic;
using Client.Main.Controllers;
using Client.Main.Controls.UI.Common;
using Client.Main.Controls.UI.Ornate;
using Client.Main.Controls.UI.SelectCharacter;
using Client.Main.Core.Utilities;
using Client.Main.Models;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace Client.Main.Controls.UI.Game.Character
{
    // Modern theme: the window is drawn with the ornate kit from the same snapshot as the Classic one. Header with the
    // class medallion, level and experience; a points banner with batch step selector (+1/+10/+50/+100) while points
    // are free; one card per stat with a large "+N" button (supports hold-to-repeat) and what the stat gives; a combat
    // section with PvM rates and fruits.
    public partial class CharacterInfoWindowControl
    {
        private const int OrnateWidth = 600;
        private const int OrnateMinTop = 48; // keeps the title plaque clear of the map name box
        private const int OrnatePad = 16;
        private const int HeaderTop = 44, HeaderHeight = 76;
        private const int BannerHeight = 40;
        private const int CardHeaderHeight = 38, DetailLineHeight = 20, CardGap = 10;
        private const int PlusButtonWidth = 62, PlusButtonHeight = 30;
        private const float HoldInitialDelaySeconds = 0.38f;
        private const float HoldRepeatIntervalSeconds = 0.16f;

        private static readonly int[] StatAddSteps = { 1, 10, 50, 100 };

        private static readonly string[] StatNames = Localization.Loc.IsChinese
            ? new[] { "力量", "敏捷", "体力", "智力", "统率" }
            : new[] { "Strength", "Agility", "Vitality", "Energy", "Command" };
        private static readonly Color AddedColor = new(130, 220, 130);

        private sealed class OrnateStatCard
        {
            public int Index;
            public string Value = string.Empty;
            public string Added = string.Empty;
            public readonly List<(string Label, string Value)> Details = new();
            public Rectangle Local;
            public Rectangle PlusLocal;
            public bool CanAdd;
        }

        private readonly List<OrnateStatCard> _ornateCards = new();
        private readonly List<(string Label, string Value)> _ornateCombat = new();
        private readonly Rectangle[] _ornateStepLocals = new Rectangle[4];
        private Rectangle _ornatePointsPillLocal;
        private string _ornateName = string.Empty, _ornateClass = string.Empty, _ornateLevel = string.Empty, _ornateExp = string.Empty;
        private string _ornateEmblem = "class_knight";
        private string _ornatePoints = string.Empty;
        private bool _ornateHasLevelUpPoints;
        private float _ornateExpPct;
        private Rectangle _ornateCombatLocal;
        private int _statAddStep = 1;
        private int _ornateHoveredStep = -1;
        private int _ornateHoveredPlus = -1;
        private int _ornatePressedPlus = -1;
        private float _ornateHoldElapsed;
        private float _ornateHoldRepeatTimer;
        private bool _ornateDragging, _ornateMoved;
        private Point _ornateDragOffset;

        /// <summary>Rebuilds the Modern layout and its texts; called when the snapshot changes.</summary>
        private void BuildOrnate(CharacterInfoSnapshot s)
        {
            bool zh = Localization.Loc.IsChinese;
            _ornateName = string.IsNullOrEmpty(s.Name) ? (zh ? "角色" : "Character") : s.Name;
            _ornateClass = CharacterClassDatabase.GetClassName(s.Class);
            _ornateEmblem = CharacterClasses.EmblemFor(s.Class);
            _ornateLevel = s.MasterLevel > 0
                ? (zh ? $"等级 {s.Level}   ·   大师 {s.MasterLevel}" : $"Level {s.Level}   ·   Master {s.MasterLevel}")
                : (zh ? $"等级 {s.Level}" : $"Level {s.Level}");

            ulong previous = s.Level > 1 ? (ulong)((s.Level - 1 + 9) * (s.Level - 1) * (s.Level - 1) * 10) : 0;
            ulong inLevel = s.Experience >= previous ? s.Experience - previous : 0;
            ulong needed = s.ExperienceForNextLevel > previous ? s.ExperienceForNextLevel - previous : 0;
            _ornateExpPct = needed > 0 ? MathHelper.Clamp((float)(inLevel / (double)needed), 0f, 1f) : 0f;
            _ornateExp = (zh ? "经验 " : "EXP ") + (_ornateExpPct * 100f).ToString("F1", System.Globalization.CultureInfo.InvariantCulture) + "%";

            _ornateHasLevelUpPoints = s.LevelUpPoints > 0;
            ushort points = s.MasterLevel > 0 && s.LevelUpPoints == 0 ? s.MasterLevelUpPoints : s.LevelUpPoints;
            _ornatePoints = s.LevelUpPoints > 0
                ? (zh ? $"剩余 {s.LevelUpPoints} 点" : (s.LevelUpPoints == 1 ? "1 pt free" : $"{s.LevelUpPoints} pts free"))
                : points > 0 ? (zh ? $"剩余 {points} 点大师点数" : $"{points} master points") : string.Empty;

            // Banner row: points badge on the left, batch step selector (+1/+10/+50/+100) on the right.
            int bannerTop = HeaderTop + HeaderHeight + 8;
            int bannerWidth = OrnateWidth - OrnatePad * 2;
            const int stepGap = 6;
            const int stepWidth = 74;
            const int stepHeight = 34;
            int stepsTotalWidth = StatAddSteps.Length * stepWidth + (StatAddSteps.Length - 1) * stepGap;
            int pillWidth = bannerWidth - stepsTotalWidth - 10;
            int stepY = bannerTop + (BannerHeight - stepHeight) / 2;
            _ornatePointsPillLocal = new Rectangle(OrnatePad, stepY, pillWidth, stepHeight);
            int stepX = _ornatePointsPillLocal.Right + 10;
            for (int i = 0; i < StatAddSteps.Length; i++)
            {
                _ornateStepLocals[i] = new Rectangle(stepX + i * (stepWidth + stepGap), stepY, stepWidth, stepHeight);
            }

            _ornateCards.Clear();
            int statCount = s.IsDarkLordFamily ? 5 : 4;
            int top = bannerTop + BannerHeight + 10;
            int columnWidth = (OrnateWidth - OrnatePad * 2 - CardGap) / 2;
            int[] columnY = { top, top };
            for (int i = 0; i < statCount; i++)
            {
                var card = new OrnateStatCard { Index = i, CanAdd = s.LevelUpPoints > 0 };
                ushort baseValue = s.GetBaseStat(i), added = s.GetAddedStat(i);
                card.Value = baseValue.ToString();
                card.Added = added > 0 ? "+" + added : string.Empty;

                switch (i)
                {
                    case 0:
                        if (s.HasPhysicalDamage)
                        {
                            card.Details.Add((zh ? "物理攻击" : "Attack damage", $"{s.PhysicalMin} ~ {s.PhysicalMax}"));
                            card.Details.Add((zh ? "攻击速度" : "Attack speed", "+" + s.AttackSpeed));
                        }
                        break;
                    case 1:
                        card.Details.Add((zh ? "防御力" : "Defense", s.Defense.ToString()));
                        card.Details.Add((zh ? "攻击率" : "Attack rate", s.PvPAttackRate + "%"));
                        card.Details.Add((zh ? "防御率" : "Defense rate", s.PvPDefenseRate + "%"));
                        break;
                    case 2:
                        card.Details.Add((zh ? "生命值" : "Health", $"{s.CurrentHealth} / {s.MaxHealth}"));
                        card.Details.Add((zh ? "护盾 (SD)" : "Shield", $"{s.CurrentShield} / {s.MaxShield}"));
                        break;
                    case 3:
                        if (s.HasMagicalDamage)
                            card.Details.Add((zh ? "魔法攻击" : "Wizardry damage", $"{s.MagicalMin} ~ {s.MagicalMax}"));
                        card.Details.Add((zh ? "魔法值" : "Mana", $"{s.CurrentMana} / {s.MaxMana}"));
                        card.Details.Add((zh ? "技能值 (AG)" : "Ability (AG)", $"{s.CurrentAbility} / {s.MaxAbility}"));
                        break;
                }

                // Offence (Strength, Agility) on the left; body and mind (Vitality, Energy, Command) on the right.
                int column = i < 2 ? 0 : 1;
                int height = CardHeaderHeight + card.Details.Count * DetailLineHeight + (card.Details.Count > 0 ? 8 : 6);
                card.Local = new Rectangle(OrnatePad + column * (columnWidth + CardGap), columnY[column], columnWidth, height);
                card.PlusLocal = new Rectangle(
                    card.Local.Right - PlusButtonWidth - 6,
                    card.Local.Y + (CardHeaderHeight - PlusButtonHeight) / 2,
                    PlusButtonWidth,
                    PlusButtonHeight);
                _ornateCards.Add(card);
                columnY[column] += height + CardGap;
            }

            _ornateCombat.Clear();
            _ornateCombat.Add((zh ? "对怪攻击成功率" : "PvM attack success", s.PvMAttackRate + "%"));
            _ornateCombat.Add((zh ? "对怪防御成功率" : "PvM defense success", s.PvMDefenseRate + "%"));
            if (s.Level > 9)
            {
                _ornateCombat.Add((zh ? "果实已使用" : "Fruits used",
                    $"+{s.UsedFruitPoints}/{s.MaxFruitPoints}   -{s.UsedNegativeFruitPoints}/{s.MaxNegativeFruitPoints}"));
                _ornateCombat.Add((zh ? "果实成功率" : "Fruit success",
                    $"+{GetFruitProbability(s.UsedFruitPoints, s.MaxFruitPoints)}%   -{GetFruitProbability(s.UsedNegativeFruitPoints, s.MaxNegativeFruitPoints)}%"));
            }

            int y = Math.Max(columnY[0], columnY[1]) + 2;
            int combatRows = (_ornateCombat.Count + 1) / 2;
            int combatHeight = 28 + combatRows * DetailLineHeight + 8;
            _ornateCombatLocal = new Rectangle(OrnatePad, y, OrnateWidth - OrnatePad * 2, combatHeight);

            var size = new Point(OrnateWidth, _ornateCombatLocal.Bottom + OrnatePad);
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

        private Rectangle OrnateCloseRect => OrnateAt(new Rectangle(OrnateWidth - 46, 10, 32, 32));

        private static Rectangle InflateHitRect(Rectangle rect, int pad)
            => new(rect.X - pad, rect.Y - pad, rect.Width + pad * 2, rect.Height + pad * 2);

        private void HandleOrnateInput(GameTime gameTime)
        {
            var mouse = MuGame.Instance.UiMouseState;
            var previous = MuGame.Instance.PrevUiMouseState;
            bool down = mouse.LeftButton == ButtonState.Pressed;
            bool pressed = down && previous.LeftButton == ButtonState.Released;
            bool released = !down && previous.LeftButton == ButtonState.Pressed;

            Point hit = OrnateToLayout(PointerForHitTest(mouse.Position)); // only when no window lies on top of this one
            _closeHovered = InflateHitRect(OrnateCloseRect, 5).Contains(hit);
            if (released && _closeHovered)
            {
                HideWindow();
                SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                return;
            }

            // Drag by the title area (above the header panel).
            Rectangle dragArea = OrnateAt(new Rectangle(0, 0, OrnateWidth, HeaderTop - 4));
            if (pressed && dragArea.Contains(hit) && !_closeHovered)
            {
                _ornateDragging = true;
                _ornateMoved = true;
                _ornateDragOffset = new Point(mouse.X - X, mouse.Y - Y);
                Align = ControlAlign.None;
            }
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
                    Y = Math.Clamp(mouse.Y - _ornateDragOffset.Y, 36, Math.Max(36, screen.Y - DisplaySize.Y));
                    return;
                }
            }

            // Batch step selector (+1 / +10 / +50 / +100)
            _ornateHoveredStep = -1;
            if (_ornateHasLevelUpPoints)
            {
                for (int i = 0; i < StatAddSteps.Length; i++)
                {
                    if (InflateHitRect(OrnateAt(_ornateStepLocals[i]), 3).Contains(hit))
                    {
                        _ornateHoveredStep = i;
                        break;
                    }
                }

                if (pressed && _ornateHoveredStep >= 0)
                {
                    _statAddStep = StatAddSteps[_ornateHoveredStep];
                    SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                    _ornatePressedPlus = -1;
                    return;
                }
            }

            // Stat "+N" buttons (with forgiving touch padding + hold-to-repeat)
            _ornateHoveredPlus = -1;
            foreach (var card in _ornateCards)
            {
                if (card.CanAdd && InflateHitRect(OrnateAt(card.PlusLocal), 5).Contains(hit))
                {
                    _ornateHoveredPlus = card.Index;
                    break;
                }
            }

            if (pressed && _ornateHoveredPlus >= 0)
            {
                _ornatePressedPlus = _ornateHoveredPlus;
                _ornateHoldElapsed = 0f;
                _ornateHoldRepeatTimer = 0f;
                OnStatButtonClicked(_ornatePressedPlus, _statAddStep);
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
                _ornateHoldElapsed = 0f;
                _ornateHoldRepeatTimer = 0f;
            }
        }

        private void DrawOrnate(SpriteBatch sb)
        {
            float alpha = Alpha;
            Rectangle frame = new(DisplayRectangle.Location, ViewSize); // layout units (drawn scaled)
            OrnateDraw.Window(sb, frame, alpha);

            DrawOrnateHeader(sb, OrnateAt(new Rectangle(OrnatePad, HeaderTop, OrnateWidth - OrnatePad * 2, HeaderHeight)), alpha);

            int bannerTop = HeaderTop + HeaderHeight + 8;
            var fullBanner = OrnateAt(new Rectangle(OrnatePad, bannerTop, OrnateWidth - OrnatePad * 2, BannerHeight));
            if (_ornateHasLevelUpPoints)
            {
                float glow = 0.88f + 0.12f * MathF.Sin((float)(MuGame.Instance.GameTime?.TotalGameTime.TotalSeconds ?? 0) * 3f);
                var pill = OrnateAt(_ornatePointsPillLocal);
                OrnateDraw.Plate(sb, OrnateAssets.ButtonPrimaryHover, OrnateStyle.ButtonPrimaryHover, pill, true, Color.White * (alpha * glow), overhang: 1f);
                OrnateDraw.TextCentered(sb, _ornatePoints, pill, 15f, Color.White, alpha, bold: true);

                for (int i = 0; i < StatAddSteps.Length; i++)
                {
                    DrawStepButton(sb, OrnateAt(_ornateStepLocals[i]), StatAddSteps[i],
                        selected: _statAddStep == StatAddSteps[i],
                        hovered: _ornateHoveredStep == i,
                        alpha);
                }
            }
            else if (_ornatePoints.Length > 0)
            {
                float glow = 0.85f + 0.15f * MathF.Sin((float)(MuGame.Instance.GameTime?.TotalGameTime.TotalSeconds ?? 0) * 3f);
                var centeredBanner = new Rectangle(fullBanner.X + 40, fullBanner.Y + 4, fullBanner.Width - 80, fullBanner.Height - 8);
                OrnateDraw.Plate(sb, OrnateAssets.ButtonPrimaryHover, OrnateStyle.ButtonPrimaryHover, centeredBanner, true, Color.White * (alpha * glow), overhang: 1f);
                OrnateDraw.TextCentered(sb, _ornatePoints, centeredBanner, 14f, Color.White, alpha, bold: true);
            }
            else
            {
                OrnateDraw.Divider(sb, new Rectangle(fullBanner.X + 24, fullBanner.Center.Y - 6, fullBanner.Width - 48, 12), alpha);
            }

            foreach (var card in _ornateCards)
                DrawOrnateCard(sb, card, alpha);

            Rectangle combat = OrnateAt(_ornateCombatLocal);
            Panel(sb, combat, alpha);
            OrnateWidgets.SectionHeader(sb, new Rectangle(combat.X + 4, combat.Y, combat.Width - 8, 28), Localization.Loc.IsChinese ? "战斗属性" : "Combat", alpha);
            // Two columns, filled row by row.
            int columnWidth = (combat.Width - 24 - 24) / 2;
            for (int i = 0; i < _ornateCombat.Count; i++)
            {
                var (label, value) = _ornateCombat[i];
                var row = new Rectangle(combat.X + 12 + i % 2 * (columnWidth + 24), combat.Y + 28 + i / 2 * DetailLineHeight, columnWidth, DetailLineHeight);
                DetailRow(sb, row, label, value, alpha);
            }

            OrnateWidgets.CloseButton(sb, OrnateCloseRect, _closeHovered, alpha);
            OrnateDraw.TitlePlaque(sb, _ornateName, frame.Center.X, frame.Y + 2, 32, alpha);
        }

        private void DrawOrnateHeader(SpriteBatch sb, Rectangle area, float alpha)
        {
            Panel(sb, area, alpha);

            var medallion = new Rectangle(area.X + 8, area.Center.Y - 30, 60, 60);
            OrnateDraw.Icon(sb, _ornateEmblem, medallion, alpha);

            int textX = medallion.Right + 12;
            int textWidth = area.Right - textX - 14;
            OrnateDraw.Text(sb, _ornateClass, new Vector2(textX, area.Y + 8), 16f, OrnateStyle.Gold, alpha, bold: true);
            OrnateDraw.Text(sb, _ornateLevel, new Vector2(textX, area.Y + 30), 13f, OrnateStyle.TextLight, alpha);

            // Experience to the next level.
            var bar = new Rectangle(textX, area.Bottom - 18, textWidth, 10);
            Texture2D pixel = GraphicsManager.Instance.Pixel;
            sb.Draw(pixel, new Rectangle(bar.X - 1, bar.Y - 1, bar.Width + 2, bar.Height + 2), OrnateItemUi.Rim * alpha);
            sb.Draw(pixel, bar, new Color(10, 9, 8) * alpha);
            int fill = (int)(bar.Width * _ornateExpPct);
            if (fill > 0)
            {
                var filled = new Rectangle(bar.X, bar.Y, fill, bar.Height);
                UiDrawHelper.DrawVerticalGradient(sb, filled, new Color(250, 214, 120) * alpha, new Color(132, 92, 30) * alpha, 8);
            }
            OrnateDraw.TextRight(sb, _ornateExp, new Rectangle(bar.X, bar.Y - 19, bar.Width, 16), 12f, OrnateStyle.TextMuted, alpha);
        }

        private void DrawOrnateCard(SpriteBatch sb, OrnateStatCard card, float alpha)
        {
            Rectangle rect = OrnateAt(card.Local);
            Panel(sb, rect, alpha);

            var header = new Rectangle(rect.X + 12, rect.Y, rect.Width - 24, CardHeaderHeight);
            OrnateDraw.TextLeft(sb, StatNames[card.Index], header, 15f, OrnateStyle.Gold, alpha, bold: true);

            // Value (and the bonus from items) right-aligned, left of the "+N" button.
            int valueRight = card.CanAdd ? OrnateAt(card.PlusLocal).X - 10 : header.Right;
            var valueArea = new Rectangle(header.X, header.Y, Math.Max(10, valueRight - header.X), header.Height);
            float addedWidth = card.Added.Length > 0 ? OrnateDraw.Measure(card.Added, 13f).X + 4 : 0f;
            if (card.Added.Length > 0)
                OrnateDraw.TextRight(sb, card.Added, valueArea, 13f, AddedColor, alpha, bold: true);
            OrnateDraw.TextRight(sb, card.Value, new Rectangle(valueArea.X, valueArea.Y, Math.Max(10, valueArea.Width - (int)addedWidth), valueArea.Height),
                15f, Color.White, alpha, bold: true);

            if (card.CanAdd)
                DrawPlus(sb, OrnateAt(card.PlusLocal), $"+{_statAddStep}", _ornateHoveredPlus == card.Index, _ornatePressedPlus == card.Index, alpha);

            if (card.Details.Count == 0)
                return;

            UiDrawHelper.DrawHorizontalGradient(sb, new Rectangle(header.X, header.Bottom, header.Width, 1),
                OrnateStyle.Bronze * (0.7f * alpha), Color.Transparent, 16);
            int y = header.Bottom + 4;
            foreach (var (label, value) in card.Details)
            {
                DetailRow(sb, new Rectangle(header.X, y, header.Width, DetailLineHeight), label, value, alpha);
                y += DetailLineHeight;
            }
        }

        private static void DrawStepButton(SpriteBatch sb, Rectangle rect, int step, bool selected, bool hovered, float alpha)
        {
            Color top = selected
                ? new Color(165, 110, 34)
                : hovered ? new Color(96, 68, 30) : new Color(46, 36, 24);
            Color bottom = selected
                ? new Color(96, 62, 18)
                : hovered ? new Color(48, 34, 16) : new Color(22, 18, 12);
            UiDrawHelper.DrawVerticalGradient(sb, new Rectangle(rect.X + 1, rect.Y + 1, rect.Width - 2, rect.Height - 2), top * alpha, bottom * alpha, 8);
            UiDrawHelper.DrawBorder(sb, rect, (selected ? OrnateStyle.Gold : hovered ? OrnateStyle.Bronze : OrnateItemUi.Rim) * alpha);
            if (selected)
                UiDrawHelper.DrawBorder(sb, new Rectangle(rect.X + 1, rect.Y + 1, rect.Width - 2, rect.Height - 2), new Color(255, 224, 140) * (0.65f * alpha));
            OrnateDraw.TextCentered(sb, $"+{step}", rect, 14f, selected ? Color.White : (hovered ? OrnateStyle.Gold : OrnateStyle.TextLight), alpha, bold: true);
        }

        private static void DrawPlus(SpriteBatch sb, Rectangle rect, string label, bool hover, bool pressed, float alpha)
        {
            if (pressed)
                rect.Y += 1;
            Color top = pressed
                ? new Color(160, 108, 36)
                : hover ? new Color(138, 92, 34) : new Color(76, 54, 26);
            Color bottom = pressed
                ? new Color(84, 52, 16)
                : hover ? new Color(56, 36, 14) : new Color(26, 18, 10);
            UiDrawHelper.DrawVerticalGradient(sb, new Rectangle(rect.X + 1, rect.Y + 1, rect.Width - 2, rect.Height - 2), top * alpha, bottom * alpha, 8);
            UiDrawHelper.DrawBorder(sb, rect, ((hover || pressed) ? OrnateStyle.Gold : OrnateStyle.Bronze) * alpha);
            OrnateDraw.TextCentered(sb, label, new Rectangle(rect.X, rect.Y - 1, rect.Width, rect.Height), 14f, (hover || pressed) ? Color.White : OrnateStyle.Gold, alpha, bold: true);
        }

        private static void DetailRow(SpriteBatch sb, Rectangle row, string label, string value, float alpha)
        {
            OrnateDraw.TextLeft(sb, label, row, 13f, OrnateStyle.TextMuted, alpha);
            OrnateDraw.TextRight(sb, value, row, 13f, OrnateStyle.TextLight, alpha);
        }

        private static void Panel(SpriteBatch sb, Rectangle rect, float alpha)
        {
            OrnateDraw.Inset(sb, rect, alpha, 0.42f);
            UiDrawHelper.DrawBorder(sb, new Rectangle(rect.X - 1, rect.Y - 1, rect.Width + 2, rect.Height + 2), OrnateItemUi.Rim * (0.85f * alpha));
        }
    }
}
