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
    // Authentic MU Season 6 vertical Character Info panel (304x644, 190x429 S6 ratio) built from original
    // Data/Interface newui_* textures, right-docked alongside Inventory (I) like the live S6 client, while
    // retaining mobile-friendly +1/+10/+50/+100 batch point allocation and hold-to-repeat.
    public partial class CharacterInfoWindowControl
    {
        private const int OrnateWidth = S6ClassicFrame.PanelWidth;   // 304
        private const int OrnateHeight = S6ClassicFrame.PanelHeight; // 644
        private const int OrnateMinTop = 10;
        private const int HeaderDragHeight = 52;
        private const int StatHeaderHeight = 28;
        private const float HoldInitialDelaySeconds = 0.38f;
        private const float HoldRepeatIntervalSeconds = 0.16f;

        private static readonly int[] StatAddSteps = { 1, 10, 50, 100 };

        private static readonly string[] StatNames = Localization.Loc.IsChinese
            ? new[] { "力量", "敏捷", "体力", "智力", "统率" }
            : new[] { "Strength", "Agility", "Vitality", "Energy", "Command" };

        private static readonly Color AddedColor = new(126, 238, 132);
        private static readonly Color S6Gold = new(255, 224, 130);
        private static readonly Color S6Amber = new(255, 194, 72);
        private static readonly Color S6LabelColor = new(202, 210, 222);
        private static readonly Color S6ValueColor = new(244, 246, 250);

        private sealed class OrnateStatCard
        {
            public int Index;
            public string Value = string.Empty;
            public string Added = string.Empty;
            public readonly List<(string Label, string Value)> Details = new();
            public Rectangle HeaderLocal;
            public Rectangle PlusLocal;
            public int DetailLineHeight;
            public bool CanAdd;
        }

        private readonly List<OrnateStatCard> _ornateCards = new();
        private readonly List<(string Label, string Value)> _ornateCombat = new();
        private readonly Rectangle[] _ornateStepLocals = new Rectangle[4];
        private readonly Rectangle[] _s6BottomBtnLocals = new Rectangle[4];
        private Rectangle _s6SummaryTableLocal;
        private Rectangle _ornateCombatLocal;
        private string _ornateName = string.Empty, _ornateClass = string.Empty, _ornateLevel = string.Empty, _ornateExp = string.Empty;
        private string _ornatePoints = string.Empty;
        private string _ornateFruitSummary = string.Empty;
        private bool _ornateHasLevelUpPoints;
        private float _ornateExpPct;
        private int _statAddStep = 1;
        private int _ornateHoveredStep = -1;
        private int _ornateHoveredPlus = -1;
        private int _ornatePressedPlus = -1;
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
                ? (zh ? $"等级 {s.Level} · 大师 {s.MasterLevel}" : $"Lv.{s.Level} · M.{s.MasterLevel}")
                : (zh ? $"等级 {s.Level}" : $"Level {s.Level}");

            ulong previous = s.Level > 1 ? (ulong)((s.Level - 1 + 9) * (s.Level - 1) * (s.Level - 1) * 10) : 0;
            ulong inLevel = s.Experience >= previous ? s.Experience - previous : 0;
            ulong needed = s.ExperienceForNextLevel > previous ? s.ExperienceForNextLevel - previous : 0;
            _ornateExpPct = needed > 0 ? MathHelper.Clamp((float)(inLevel / (double)needed), 0f, 1f) : 0f;
            _ornateExp = (zh ? "经验 " : "EXP ") + (_ornateExpPct * 100f).ToString("F1", System.Globalization.CultureInfo.InvariantCulture) + "%";

            _ornateHasLevelUpPoints = s.LevelUpPoints > 0;
            ushort points = s.MasterLevel > 0 && s.LevelUpPoints == 0 ? s.MasterLevelUpPoints : s.LevelUpPoints;
            _ornatePoints = s.LevelUpPoints > 0
                ? (zh ? $"剩余点数 {s.LevelUpPoints}" : $"Points: {s.LevelUpPoints}")
                : points > 0
                    ? (zh ? $"大师点数 {points}" : $"Master Pts: {points}")
                    : (zh ? "剩余点数 0" : "Points: 0");

            _ornateFruitSummary = s.Level > 9
                ? (zh
                    ? $"果实 +{s.UsedFruitPoints}/{s.MaxFruitPoints}  成功率 {GetFruitProbability(s.UsedFruitPoints, s.MaxFruitPoints)}%"
                    : $"Fruit +{s.UsedFruitPoints}/{s.MaxFruitPoints} ({GetFruitProbability(s.UsedFruitPoints, s.MaxFruitPoints)}%)")
                : (zh ? $"对怪攻击率 {s.PvMAttackRate}%  防御率 {s.PvMDefenseRate}%" : $"PvM Atk {s.PvMAttackRate}%  Def {s.PvMDefenseRate}%");

            // Top recessed S6 summary table (level, points, exp bar, batch +1/+10/+50/+100 row)
            _s6SummaryTableLocal = new Rectangle(16, 58, OrnateWidth - 32, 86);
            const int stepW = 60, stepH = 24, stepGap = 5;
            int stepStartX = (OrnateWidth - (stepW * 4 + stepGap * 3)) / 2;
            int stepY = _s6SummaryTableLocal.Bottom - stepH - 6;
            for (int i = 0; i < StatAddSteps.Length; i++)
            {
                _ornateStepLocals[i] = new Rectangle(stepStartX + i * (stepW + stepGap), stepY, stepW, stepH);
            }

            _ornateCards.Clear();
            int statCount = s.IsDarkLordFamily ? 5 : 4;
            int detailLineH = s.IsDarkLordFamily ? 17 : 19;
            int blockGap = s.IsDarkLordFamily ? 6 : 8;
            int y = _s6SummaryTableLocal.Bottom + 8;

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
                            card.Details.Add((zh ? "物理攻击力" : "Attack Damage", $"{s.PhysicalMin} ~ {s.PhysicalMax}"));
                            card.Details.Add((zh ? "攻击速度" : "Attack Speed", "+" + s.AttackSpeed));
                        }
                        else
                        {
                            card.Details.Add((zh ? "攻击速度" : "Attack Speed", "+" + s.AttackSpeed));
                        }
                        break;
                    case 1:
                        card.Details.Add((zh ? "防御力" : "Defense", s.Defense.ToString()));
                        card.Details.Add((zh ? "攻击成功率" : "Attack Rate", $"{s.PvMAttackRate}% (PVP {s.PvPAttackRate}%)"));
                        card.Details.Add((zh ? "防御成功率" : "Defense Rate", $"{s.PvMDefenseRate}% (PVP {s.PvPDefenseRate}%)"));
                        break;
                    case 2:
                        card.Details.Add((zh ? "生命值 (HP)" : "Health (HP)", $"{s.CurrentHealth} / {s.MaxHealth}"));
                        card.Details.Add((zh ? "防护值 (SD)" : "Shield (SD)", $"{s.CurrentShield} / {s.MaxShield}"));
                        break;
                    case 3:
                        if (s.HasMagicalDamage)
                            card.Details.Add((zh ? "魔法攻击力" : "Wizardry", $"{s.MagicalMin} ~ {s.MagicalMax}"));
                        card.Details.Add((zh ? "魔法值 (MP)" : "Mana (MP)", $"{s.CurrentMana} / {s.MaxMana}"));
                        card.Details.Add((zh ? "技能值 (AG)" : "Ability (AG)", $"{s.CurrentAbility} / {s.MaxAbility}"));
                        break;
                }

                card.HeaderLocal = new Rectangle(18, y, OrnateWidth - 36, StatHeaderHeight);
                int plusW = _statAddStep > 1 ? 46 : 26;
                card.PlusLocal = new Rectangle(
                    card.HeaderLocal.Right - plusW - 5,
                    card.HeaderLocal.Y + (StatHeaderHeight - 22) / 2,
                    plusW,
                    22);

                _ornateCards.Add(card);
                y += StatHeaderHeight + card.Details.Count * detailLineH + blockGap;
            }

            _ornateCombat.Clear();
            if (s.Level > 9)
            {
                _ornateCombat.Add((zh ? "果实增减" : "Fruits",
                    $"+{s.UsedFruitPoints}/{s.MaxFruitPoints}  -{s.UsedNegativeFruitPoints}/{s.MaxNegativeFruitPoints}"));
                _ornateCombat.Add((zh ? "果实成功率" : "Fruit Rate",
                    $"+{GetFruitProbability(s.UsedFruitPoints, s.MaxFruitPoints)}%  -{GetFruitProbability(s.UsedNegativeFruitPoints, s.MaxNegativeFruitPoints)}%"));
            }
            else
            {
                _ornateCombat.Add((zh ? "对怪攻击率" : "PvM Attack", s.PvMAttackRate + "%"));
                _ornateCombat.Add((zh ? "对怪防御率" : "PvM Defense", s.PvMDefenseRate + "%"));
            }

            int combatBottom = 578;
            int combatTop = Math.Min(y + 2, combatBottom - 54);
            _ornateCombatLocal = new Rectangle(16, combatTop, OrnateWidth - 32, Math.Max(46, combatBottom - combatTop));

            // 4 authentic S6 bottom square icon buttons (Exit, Quest, Pet, Master Skill Tree)
            const int bW = 58, bH = 44, bGap = 10;
            int bStartX = (OrnateWidth - (bW * 4 + bGap * 3)) / 2;
            int bY = OrnateHeight - bH - 12;
            for (int i = 0; i < 4; i++)
            {
                _s6BottomBtnLocals[i] = new Rectangle(bStartX + i * (bW + bGap), bY, bW, bH);
            }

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

        private Rectangle OrnateCloseRect => OrnateAt(new Rectangle(OrnateWidth - 38, 12, 24, 24));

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
            _closeHovered = InflateHitRect(OrnateCloseRect, 5).Contains(hit);
            if (released && _closeHovered)
            {
                HideWindow();
                SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                return;
            }

            // Drag by the S6 ornamental top header bar
            Rectangle dragArea = OrnateAt(new Rectangle(0, 0, OrnateWidth - 42, HeaderDragHeight));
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
                    if (InflateHitRect(OrnateAt(_ornateStepLocals[i]), 3).Contains(hit))
                    {
                        _ornateHoveredStep = i;
                        break;
                    }
                }

                if (pressed && _ornateHoveredStep >= 0)
                {
                    _statAddStep = StatAddSteps[_ornateHoveredStep];
                    // Refresh plus-button widths immediately when switching between +1 and +10/+50/+100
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

            // 1. Authentic S6 5-piece window frame + character name/class header
            S6ClassicFrame.DrawWindowFrame(sb, frame, _ornateName, alpha, _ornateClass);
            S6ClassicFrame.DrawTopCloseX(sb, OrnateCloseRect, _closeHovered, alpha);

            // 2. Top recessed S6 metallic summary table (Level, Points, EXP bar, +1/+10/+50/+100)
            Rectangle table = OrnateAt(_s6SummaryTableLocal);
            S6ClassicFrame.DrawTableBox(sb, table, alpha);

            var lvlRow = new Rectangle(table.X + 10, table.Y + 6, table.Width - 20, 20);
            OrnateDraw.TextLeft(sb, _ornateLevel, lvlRow, 13.5f, S6Gold, alpha, bold: true);
            Color ptsCol = _ornateHasLevelUpPoints
                ? Color.Lerp(S6Amber, Color.White, 0.25f + 0.25f * MathF.Sin((float)(MuGame.Instance.GameTime?.TotalGameTime.TotalSeconds ?? 0) * 3.5f))
                : S6LabelColor;
            OrnateDraw.TextRight(sb, _ornatePoints, lvlRow, 13.5f, ptsCol, alpha, bold: _ornateHasLevelUpPoints);

            var expRow = new Rectangle(table.X + 10, table.Y + 26, table.Width - 20, 17);
            OrnateDraw.TextLeft(sb, _ornateExp, expRow, 12f, S6LabelColor, alpha);
            if (pixel != null)
            {
                var bar = new Rectangle(table.X + 10, table.Y + 45, table.Width - 20, 6);
                sb.Draw(pixel, new Rectangle(bar.X - 1, bar.Y - 1, bar.Width + 2, bar.Height + 2), new Color(110, 90, 52) * (0.85f * alpha));
                sb.Draw(pixel, bar, new Color(10, 10, 12) * alpha);
                int fill = (int)(bar.Width * _ornateExpPct);
                if (fill > 0)
                {
                    UiDrawHelper.DrawVerticalGradient(sb, new Rectangle(bar.X, bar.Y, fill, bar.Height),
                        new Color(255, 214, 108) * alpha, new Color(148, 98, 28) * alpha, 4);
                }
            }

            if (_ornateHasLevelUpPoints)
            {
                for (int i = 0; i < StatAddSteps.Length; i++)
                {
                    S6ClassicFrame.DrawThreeFramePillButton(
                        sb,
                        OrnateAt(_ornateStepLocals[i]),
                        $"+{StatAddSteps[i]}",
                        hovered: _ornateHoveredStep == i,
                        pressed: false,
                        selected: _statAddStep == StatAddSteps[i],
                        disabled: false,
                        fontSize: 12.5f,
                        alpha: alpha);
                }
            }
            else
            {
                var subLine = new Rectangle(table.X + 10, table.Bottom - 26, table.Width - 20, 20);
                OrnateDraw.TextCentered(sb, _ornateFruitSummary, subLine, 12f, S6LabelColor, alpha);
            }

            // 3. Authentic S6 stacked stat blocks (newui_cha_textbox02.tga headers + attribute detail lines)
            for (int c = 0; c < _ornateCards.Count; c++)
                DrawS6StatBlock(sb, _ornateCards[c], alpha);

            // 4. Compact bottom combat/fruit summary strip
            Rectangle combat = OrnateAt(_ornateCombatLocal);
            S6ClassicFrame.DrawTableBox(sb, combat, alpha);
            int lineY = combat.Y + 6;
            int rowH = Math.Max(16, (combat.Height - 12) / Math.Max(1, _ornateCombat.Count));
            for (int i = 0; i < _ornateCombat.Count; i++)
            {
                var (label, value) = _ornateCombat[i];
                var row = new Rectangle(combat.X + 10, lineY + i * rowH, combat.Width - 20, rowH);
                OrnateDraw.TextLeft(sb, label, row, 12f, S6LabelColor, alpha);
                OrnateDraw.TextRight(sb, value, row, 12f, S6Gold, alpha);
            }

            // 5. Bottom authentic S6 square icon buttons (Exit, Quest, Pet, Master)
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
                S6ClassicFrame.DrawTwoFrameButton(sb, btnTex[i], r, hov, prs, disabled: false, selected: false, alpha: alpha);
                if (hov)
                    OrnateItemUi.Hint(sb, r, btnHints[i], alpha);
            }
        }

        private void DrawS6StatBlock(SpriteBatch sb, OrnateStatCard card, float alpha)
        {
            Rectangle hdr = OrnateAt(card.HeaderLocal);
            var pixel = GraphicsManager.Instance?.Pixel;

            if (S6ClassicFrame.StatHeaderBox != null && !S6ClassicFrame.StatHeaderBox.IsDisposed)
            {
                sb.Draw(S6ClassicFrame.StatHeaderBox, hdr, Color.White * alpha);
            }
            else if (pixel != null)
            {
                sb.Draw(pixel, hdr, new Color(24, 20, 16) * (0.9f * alpha));
                UiDrawHelper.DrawBorder(sb, hdr, new Color(156, 126, 68) * alpha);
            }

            var nameArea = new Rectangle(hdr.X + 12, hdr.Y, 90, hdr.Height);
            OrnateDraw.TextLeft(sb, StatNames[card.Index], nameArea, 14f, S6Gold, alpha, bold: true);

            int valueRight = card.CanAdd ? OrnateAt(card.PlusLocal).X - 8 : hdr.Right - 12;
            var valueArea = new Rectangle(hdr.X + 86, hdr.Y, Math.Max(10, valueRight - (hdr.X + 86)), hdr.Height);
            float addedW = card.Added.Length > 0 ? OrnateDraw.Measure(card.Added, 12.5f).X + 4 : 0f;
            if (card.Added.Length > 0)
                OrnateDraw.TextRight(sb, card.Added, valueArea, 12.5f, AddedColor, alpha, bold: true);

            var baseArea = new Rectangle(valueArea.X, valueArea.Y, Math.Max(10, valueArea.Width - (int)addedW), valueArea.Height);
            OrnateDraw.TextRight(sb, card.Value, baseArea, 14f, Color.White, alpha, bold: true);

            if (card.CanAdd)
            {
                Rectangle plusRect = OrnateAt(card.PlusLocal);
                bool hov = _ornateHoveredPlus == card.Index;
                bool prs = _ornatePressedPlus == card.Index;
                if (_statAddStep == 1)
                {
                    S6ClassicFrame.DrawTwoFrameButton(sb, S6ClassicFrame.BtnPlus, plusRect, hov, prs, alpha: alpha);
                }
                else
                {
                    S6ClassicFrame.DrawThreeFramePillButton(sb, plusRect, $"+{_statAddStep}", hov, prs,
                        selected: false, disabled: false, fontSize: 12f, alpha: alpha);
                }
            }

            int y = hdr.Bottom + 2;
            for (int i = 0; i < card.Details.Count; i++)
            {
                var (label, value) = card.Details[i];
                var row = new Rectangle(hdr.X + 10, y, hdr.Width - 20, card.DetailLineHeight);
                OrnateDraw.TextLeft(sb, label, row, 12.5f, S6LabelColor, alpha);
                OrnateDraw.TextRight(sb, value, row, 12.5f, S6ValueColor, alpha);
                y += card.DetailLineHeight;
            }
        }

        /// <summary>
        /// Docks the S6 vertical Character Info panel to the right edge of the screen, or immediately
        /// to the left of the Inventory panel when Inventory is open (authentic S6 NewUISystem behavior).
        /// </summary>
        internal void DockForS6Layout(bool force = false)
        {
            if (IsSeason6 || (_ornateMoved && !force))
                return;

            Point screen = UiScaler.VirtualSize;
            int w = (int)MathF.Round(ViewSize.X * Scale);
            int h = (int)MathF.Round(ViewSize.Y * Scale);
            int rightMargin = Math.Max(12, UiScaler.SafeInsetRight + 8);
            const int bottomHudReserve = 56;
            int availH = Math.Max(h, screen.Y - bottomHudReserve);
            int targetY = Math.Clamp((availH - h) / 2, OrnateMinTop, Math.Max(OrnateMinTop, screen.Y - h - bottomHudReserve));

            var inv = InventoryControl.Instance;
            if (inv != null && inv.Visible)
            {
                X = Math.Max(8, inv.X - w - 6);
                Y = inv.Y;
            }
            else
            {
                X = Math.Max(8, screen.X - w - rightMargin);
                Y = targetY;
            }
        }
    }
}
