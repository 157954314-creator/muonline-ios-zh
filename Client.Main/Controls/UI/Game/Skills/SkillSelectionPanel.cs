#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Client.Data.BMD;
using Client.Main.Content;
using Client.Main.Controllers;
using Client.Main.Controls.UI.Common;
using Client.Main.Controls.UI.Game.Common;
using Client.Main.Controls.UI.Ornate;
using Client.Main.Core.Client;
using Client.Main.Core.Utilities;
using Client.Main.Models;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace Client.Main.Controls.UI.Game.Skills
{
    /// <summary>
    /// Ornate skill picker shared by both HUDs: the character's skills in a grid of HUD slot frames and a detail panel
    /// (costs, range, cooldown, requirements with unmet ones in red, hotbar key). A click picks the skill; Esc or a
    /// click outside closes it.
    /// </summary>
    public class SkillSelectionPanel : UIControl, IUiTexturePreloadable
    {
        private const int Columns = 6;
        private const int Padding = 22;
        private const int HeaderHeight = 58;
        private const int FooterHeight = 30;
        private const int SlotGap = 8;
        private const int MaxSlotSize = 62, MinSlotSize = 44;
        private const int GridInset = 14;
        private const int DetailWidth = 356;
        private const int ContentGap = 16;
        private const int MinContentHeight = 588;
        private const float OpenDuration = 0.18f;
        private const int OpenOffsetY = 18;

        private static readonly Color ManaColor = new(130, 180, 255);
        private static readonly Color AgColor = new(196, 150, 245);
        private static readonly Color UnmetColor = new(240, 110, 100);
        private static readonly Color SiegeWarnColor = new(255, 166, 78);

        private readonly List<SkillEntryState> _skills = new();
        private readonly List<Rectangle> _slotRects = new();
        private CharacterState? _state;
        private ushort? _selectedSkillId;
        private int _hovered = -1;
        private int _inspected = -1;
        private bool _closeHovered;
        private bool _equipBtnHovered;
        private bool _secondaryBtnHovered;
        private int _slotSize = MaxSlotSize;
        private Rectangle _gridLocal, _detailLocal, _footerLocal, _equipBtnLocal, _secondaryBtnLocal;
        private bool _opening;
        private float _openElapsed;

        private static bool IsTouchFirstPlatform => OperatingSystem.IsAndroid() || OperatingSystem.IsIOS();

        /// <summary>Fired when a skill is picked.</summary>
        public event Action<SkillEntryState>? SkillSelected;

        /// <summary>Fired when the user assigns the inspected skill to the mobile Primary Attack button.</summary>
        public event Action<SkillEntryState>? PrimaryAttackSelected;

        /// <summary>Fired when the user resets the mobile Primary Attack button back to Basic Attack.</summary>
        public event Action? PrimaryAttackCleared;

        /// <summary>Key label of the hotbar slot a skill is on (null when it is not), shown on its slot.</summary>
        public Func<ushort, string?>? HotbarKeyOf { get; set; }

        /// <summary>Key label of the slot being assigned, shown in the footer.</summary>
        public string? TargetSlotLabel { get; set; }

        /// <summary>Skill ID currently bound to the mobile Primary Attack button (null = Basic Attack).</summary>
        public ushort? PrimaryAttackSkillId { get; set; }

        /// <summary>True when this panel was opened specifically to customize the mobile Primary Attack button.</summary>
        public bool IsPrimaryAttackTarget { get; set; }

        public SkillSelectionPanel()
        {
            Interactive = true;
            AutoViewSize = false;
            BackgroundColor = Color.Transparent;
            BorderColor = Color.Transparent;
            BorderThickness = 0;
            Visible = false;
            Align = ControlAlign.HorizontalCenter | ControlAlign.VerticalCenter;
        }

        /// <summary>Opens the panel with the character's skills.</summary>
        public void Open(CharacterState characterState)
        {
            if (characterState == null)
                return;

            _state = characterState;
            _skills.Clear();
            _skills.AddRange(characterState.GetSkills()
                .OrderBy(s => SkillDatabase.GetSkillName(s.SkillId))
                .ThenBy(s => s.SkillId));

            int rows = Math.Max(1, (int)Math.Ceiling(_skills.Count / (float)Columns));
            int availH = Math.Max(340, UiScaler.VirtualSize.Y - 16 - HeaderHeight - FooterHeight - Padding / 2);
            int maxGridHeight = availH;
            _slotSize = MaxSlotSize;
            while (_slotSize > MinSlotSize && rows * (_slotSize + SlotGap) - SlotGap + GridInset * 2 > maxGridHeight)
                _slotSize -= 2;

            int gridWidth = Columns * (_slotSize + SlotGap) - SlotGap + GridInset * 2;
            int gridHeight = rows * (_slotSize + SlotGap) - SlotGap + GridInset * 2;
            int contentHeight = Math.Min(availH, Math.Max(MinContentHeight, gridHeight));
            int width = Padding * 2 + gridWidth + ContentGap + DetailWidth;
            int height = HeaderHeight + contentHeight + FooterHeight + Padding / 2;

            ControlSize = ViewSize = new Point(width, height);
            _gridLocal = new Rectangle(Padding, HeaderHeight, gridWidth, contentHeight);
            _detailLocal = new Rectangle(_gridLocal.Right + ContentGap, HeaderHeight, DetailWidth, contentHeight);
            int btnTotalW = _detailLocal.Width - 32;
            const int btnGap = 10;
            bool showSecondary = !IsPrimaryAttackTarget || PrimaryAttackSkillId.HasValue;
            if (showSecondary)
            {
                int secondaryW = 112;
                int primaryW = btnTotalW - secondaryW - btnGap;
                _equipBtnLocal = new Rectangle(_detailLocal.X + 16, _detailLocal.Bottom - 44, primaryW, 32);
                _secondaryBtnLocal = new Rectangle(_equipBtnLocal.Right + btnGap, _detailLocal.Bottom - 44, secondaryW, 32);
            }
            else
            {
                _equipBtnLocal = new Rectangle(_detailLocal.X + 16, _detailLocal.Bottom - 44, btnTotalW, 32);
                _secondaryBtnLocal = Rectangle.Empty;
            }
            _footerLocal = new Rectangle(Padding, HeaderHeight + contentHeight + 4, width - Padding * 2, FooterHeight - 4);

            _slotRects.Clear();
            for (int i = 0; i < _skills.Count; i++)
            {
                _slotRects.Add(new Rectangle(
                    _gridLocal.X + GridInset + i % Columns * (_slotSize + SlotGap),
                    _gridLocal.Y + GridInset + i / Columns * (_slotSize + SlotGap),
                    _slotSize, _slotSize));
            }

            _hovered = -1;
            _inspected = _selectedSkillId.HasValue
                ? _skills.FindIndex(s => s.SkillId == _selectedSkillId.Value)
                : -1;
            if (_inspected < 0 && _skills.Count > 0)
                _inspected = 0;
            _ = OrnateAssets.PreloadAsync(new[] { "Hud/slot", "Hud/slot_active" });
            Visible = true;
            BringToFront();
            _opening = true;
            _openElapsed = 0f;
            Alpha = 0f;
            Offset = new Point(0, OpenOffsetY);
        }

        /// <summary>Closes the panel.</summary>
        public void Close()
        {
            _opening = false;
            Alpha = 1f;
            Offset = Point.Zero;
            Visible = false;
            TargetSlotLabel = null;
            IsPrimaryAttackTarget = false;
        }

        public void HighlightSkill(ushort skillId) => _selectedSkillId = skillId;

        public IEnumerable<string> GetPreloadTexturePaths() => SkillIconAtlas.AllTexturePaths;

        private Rectangle At(Rectangle local) => new(DisplayRectangle.X + local.X, DisplayRectangle.Y + local.Y, local.Width, local.Height);

        private Rectangle CloseRect => S6ClassicFrame.GetBuiltInCloseRect(DisplayRectangle);

        public override void Update(GameTime gameTime)
        {
            base.Update(gameTime);
            if (!Visible)
                return;

            if (_opening)
            {
                _openElapsed += (float)gameTime.ElapsedGameTime.TotalSeconds;
                float t = MathHelper.Clamp(_openElapsed / OpenDuration, 0f, 1f);
                float eased = 1f - MathF.Pow(1f - t, 3f);
                Alpha = eased;
                Offset = new Point(0, (int)MathF.Round((1f - eased) * OpenOffsetY));
                _opening = t < 1f;
            }

            Point mouse = MuGame.Instance.UiMouseState.Position;
            Point hit = PointerForHitTest(mouse);
            _closeHovered = CloseRect.Contains(hit);
            _equipBtnHovered = At(_equipBtnLocal).Contains(hit);
            _secondaryBtnHovered = _secondaryBtnLocal != Rectangle.Empty && At(_secondaryBtnLocal).Contains(hit);
            _hovered = -1;
            for (int i = 0; i < _slotRects.Count; i++)
            {
                if (At(_slotRects[i]).Contains(hit))
                {
                    _hovered = i;
                    break;
                }
            }

            if (MuGame.Instance.Keyboard.IsKeyDown(Keys.Escape) && MuGame.Instance.PrevKeyboard.IsKeyUp(Keys.Escape))
            {
                Close();
                Scene?.ConsumeKeyboardEscape();
                return;
            }

            bool clicked = MuGame.Instance.UiMouseState.LeftButton == ButtonState.Pressed &&
                           MuGame.Instance.PrevUiMouseState.LeftButton == ButtonState.Released;
            if (!clicked)
                return;

            if (_closeHovered || !DisplayRectangle.Contains(mouse))
            {
                Close();
                Scene?.SetMouseInputConsumed();
                return;
            }

            if (_equipBtnHovered && _inspected >= 0 && _inspected < _skills.Count)
            {
                ConfirmSkillSelection(_skills[_inspected]);
                return;
            }

            if (_secondaryBtnHovered && _inspected >= 0 && _inspected < _skills.Count)
            {
                var inspectedSkill = _skills[_inspected];
                SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                if (IsPrimaryAttackTarget || PrimaryAttackSkillId == inspectedSkill.SkillId)
                    PrimaryAttackCleared?.Invoke();
                else
                    PrimaryAttackSelected?.Invoke(inspectedSkill);
                Close();
                Scene?.SetMouseInputConsumed();
                return;
            }

            if (_hovered >= 0)
            {
                if (IsTouchFirstPlatform && _inspected != _hovered)
                {
                    // Mobile: first tap previews full Chinese description & stats; second tap (or button) equips.
                    _inspected = _hovered;
                    SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                    Scene?.SetMouseInputConsumed();
                    return;
                }

                ConfirmSkillSelection(_skills[_hovered]);
            }
        }

        private void ConfirmSkillSelection(SkillEntryState skill)
        {
            _selectedSkillId = skill.SkillId;
            SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
            SkillSelected?.Invoke(skill);
            Close();
            Scene?.SetMouseInputConsumed();
        }

        public override void Draw(GameTime gameTime)
        {
            if (Status != GameControlStatus.Ready || !Visible)
                return;

            SpriteBatch sb = GraphicsManager.Instance.Sprite;
            if (sb == null)
                return;

            float alpha = Alpha;
            Rectangle frame = DisplayRectangle;
            OrnateDraw.Window(sb, frame, alpha);

            // Grid of skills.
            Rectangle grid = At(_gridLocal);
            OrnateDraw.Inset(sb, grid, alpha, 0.5f);
            UiDrawHelper.DrawBorder(sb, new Rectangle(grid.X - 1, grid.Y - 1, grid.Width + 2, grid.Height + 2), OrnateItemUi.Rim * (0.9f * alpha));
            int activeDetailIndex = (!IsTouchFirstPlatform && _hovered >= 0) ? _hovered : _inspected;
            for (int i = 0; i < _skills.Count; i++)
                DrawSlot(sb, At(_slotRects[i]), _skills[i], i == _hovered || i == activeDetailIndex, alpha);
            if (_skills.Count == 0)
                OrnateDraw.TextCentered(sb, Localization.Loc.IsChinese ? "暂未学习任何技能" : "No skills learned yet", grid, 14f, OrnateStyle.TextMuted, alpha);

            SkillEntryState? detailSkill = activeDetailIndex >= 0 && activeDetailIndex < _skills.Count ? _skills[activeDetailIndex] : null;
            DrawDetail(sb, At(_detailLocal), detailSkill, alpha);
            DrawFooter(sb, At(_footerLocal), alpha);

            OrnateWidgets.CloseButton(sb, CloseRect, _closeHovered, alpha);
            OrnateDraw.TitlePlaque(sb, Localization.Loc.IsChinese ? "技能列表" : "Skills", frame.Center.X, frame.Y + 2, 38, alpha);
            string count = Localization.Loc.IsChinese
                ? $"共 {_skills.Count} 个技能"
                : (_skills.Count == 1 ? "1 skill" : $"{_skills.Count} skills");
            OrnateDraw.TextCentered(sb, count, new Rectangle(frame.X, frame.Y + 30, frame.Width, 20), 12f, OrnateStyle.TextMuted, alpha);
        }

        private void DrawSlot(SpriteBatch sb, Rectangle rect, SkillEntryState skill, bool hover, float alpha)
        {
            bool selected = _selectedSkillId == skill.SkillId;
            var inner = new Rectangle(rect.X + 3, rect.Y + 3, rect.Width - 6, rect.Height - 6);
            UiDrawHelper.DrawVerticalGradient(sb, inner, new Color(34, 29, 24) * alpha, new Color(12, 10, 9) * alpha, 12);
            DrawSkillIcon(sb, inner, skill.SkillId, alpha);
            if (hover)
                sb.Draw(GraphicsManager.Instance.Pixel, inner, new Color(255, 214, 128) * (0.12f * alpha));

            Texture2D? frameTexture = OrnateAssets.Get(selected || hover ? "Hud/slot_active" : "Hud/slot");
            if (frameTexture != null)
            {
                Color tint = selected || hover ? Color.White : new Color(205, 195, 180);
                sb.Draw(frameTexture, new Rectangle(rect.X - 2, rect.Y - 2, rect.Width + 4, rect.Height + 4), tint * alpha);
            }
            else
            {
                UiDrawHelper.DrawBorder(sb, rect, (selected || hover ? OrnateStyle.Gold : OrnateStyle.Bronze) * alpha);
            }

            // Hotbar key badge, bottom-right.
            string? key = HotbarKeyOf?.Invoke(skill.SkillId);
            if (!string.IsNullOrEmpty(key))
            {
                Vector2 size = OrnateDraw.Measure(key, 11f);
                var badge = new Rectangle(rect.Right - (int)size.X - 9, rect.Bottom - (int)size.Y - 5, (int)size.X + 6, (int)size.Y + 1);
                sb.Draw(GraphicsManager.Instance.Pixel, badge, Color.Black * (0.75f * alpha));
                UiDrawHelper.DrawBorder(sb, badge, OrnateStyle.Bronze * alpha);
                OrnateDraw.TextCentered(sb, key, badge, 11f, OrnateStyle.Gold, alpha, bold: true);
            }
        }

        private static void DrawSkillIcon(SpriteBatch sb, Rectangle dest, ushort skillId, float alpha)
        {
            var definition = SkillDatabase.GetSkillDefinition(skillId);
            if (!SkillIconAtlas.TryResolve(skillId, definition, out var frame))
                return;

            bool unusable = !Core.Client.SkillManager.MeetsDemandConditions(skillId);
            Texture2D? texture = SkillIconRenderer.GetIconTexture(frame.TexturePath, unusable, out Color tint);
            if (texture == null)
                return;

            const int pad = 3;
            float scale = MathF.Min((dest.Width - pad * 2) / (float)SkillIconAtlas.IconWidth, (dest.Height - pad * 2) / (float)SkillIconAtlas.IconHeight);
            int w = Math.Max(1, (int)MathF.Round(SkillIconAtlas.IconWidth * scale));
            int h = Math.Max(1, (int)MathF.Round(SkillIconAtlas.IconHeight * scale));
            sb.Draw(texture, new Rectangle(dest.Center.X - w / 2, dest.Center.Y - h / 2, w, h), frame.SourceRectangle, tint * alpha);
        }

        private void DrawDetail(SpriteBatch sb, Rectangle area, SkillEntryState? skill, float alpha)
        {
            OrnateDraw.Inset(sb, area, alpha, 0.45f);
            UiDrawHelper.DrawBorder(sb, new Rectangle(area.X - 1, area.Y - 1, area.Width + 2, area.Height + 2), OrnateItemUi.Rim * (0.9f * alpha));

            bool zh = Localization.Loc.IsChinese;
            if (skill == null)
            {
                OrnateDraw.TextCentered(sb, zh ? "悬停或点选技能查看详情" : "Hover a skill to see its details", area, 13f, OrnateStyle.TextMuted, alpha);
                return;
            }

            // Header: big icon in a gold frame, name and type.
            var icon = new Rectangle(area.X + 14, area.Y + 14, 58, 58);
            UiDrawHelper.DrawVerticalGradient(sb, icon, new Color(40, 34, 27) * alpha, new Color(12, 10, 9) * alpha, 12);
            DrawSkillIcon(sb, new Rectangle(icon.X + 3, icon.Y + 3, icon.Width - 6, icon.Height - 6), skill.SkillId, alpha);
            Texture2D? frame = OrnateAssets.Get("Hud/slot_active");
            if (frame != null)
                sb.Draw(frame, new Rectangle(icon.X - 3, icon.Y - 3, icon.Width + 6, icon.Height + 6), Color.White * alpha);

            var definition = SkillDatabase.GetSkillDefinition(skill.SkillId);
            string type = SkillDatabase.GetSkillType(skill.SkillId) switch
            {
                SkillType.Area => zh ? "范围技能" : "Area skill",
                SkillType.Self => zh ? "自身技能" : "Self skill",
                _ => zh ? "目标技能" : "Target skill",
            };
            int textX = icon.Right + 12;
            int textWidth = area.Right - textX - 10;
            string name = Ellipsize(SkillDatabase.GetSkillName(skill.SkillId), 17f, textWidth);
            OrnateDraw.Text(sb, name, new Vector2(textX, icon.Y + 4), 17f, OrnateStyle.Gold, alpha, bold: true);
            string subtitle = skill.SkillLevel > 0
                ? (zh ? $"{type}  ·  等级 {skill.SkillLevel}" : $"{type}  ·  Level {skill.SkillLevel}")
                : type;
            bool isSiegeOnly = Game.MuHelper.MuHelperController.IsCastleSiegeOnlySkill(skill.SkillId);
            if (isSiegeOnly && zh)
                subtitle = "攻城战限定  ·  普通图不可用";
            OrnateDraw.Text(sb, subtitle, new Vector2(textX, icon.Y + 28), 12f, isSiegeOnly ? SiegeWarnColor : OrnateStyle.TextMuted, alpha);
            string? key = HotbarKeyOf?.Invoke(skill.SkillId);
            if (!string.IsNullOrEmpty(key))
                OrnateDraw.Text(sb, zh ? $"已绑定快捷槽：{key}" : $"On hotbar: {key}", new Vector2(textX, icon.Y + 45), 11.5f, OrnateStyle.GoldDim, alpha);

            OrnateDraw.Divider(sb, new Rectangle(area.X + 12, icon.Bottom + 8, area.Width - 24, 10), alpha);

            int y = icon.Bottom + 22;
            string desc = Localization.Loc.SkillDescription(skill.SkillId);
            if (!string.IsNullOrEmpty(desc))
            {
                var descLines = WrapText(desc, 12.5f, area.Width - 32, maxLines: 4);
                Color descColor = isSiegeOnly ? SiegeWarnColor : OrnateStyle.TextLight;
                for (int i = 0; i < descLines.Count; i++)
                {
                    OrnateDraw.Text(sb, descLines[i], new Vector2(area.X + 16, y), 12.5f, descColor, alpha);
                    y += 18;
                }
                y += 6;
                OrnateDraw.Divider(sb, new Rectangle(area.X + 12, y - 3, area.Width - 24, 8), alpha * 0.65f);
                y += 8;
            }

            void Row(string label, string value, Color color)
            {
                if (y + 20 > At(_equipBtnLocal).Y - 6)
                    return;
                var row = new Rectangle(area.X + 16, y, area.Width - 32, 19);
                OrnateDraw.TextLeft(sb, label, row, 12.5f, OrnateStyle.TextMuted, alpha);
                OrnateDraw.TextRight(sb, value, row, 12.5f, color, alpha, bold: true);
                y += 20;
            }

            if (definition != null)
            {
                if (definition.ManaCost > 0)
                    Row(zh ? "魔法消耗" : "Mana cost", definition.ManaCost.ToString(CultureInfo.InvariantCulture), ManaColor);
                if (definition.AbilityGaugeCost > 0)
                    Row(zh ? "AG 消耗" : "AG cost", definition.AbilityGaugeCost.ToString(CultureInfo.InvariantCulture), AgColor);
                if (definition.Damage > 0)
                    Row(zh ? "基础伤害" : "Base damage", definition.Damage.ToString(CultureInfo.InvariantCulture), OrnateStyle.TextLight);
                if (definition.Distance > 0)
                    Row(zh ? "施法距离" : "Range", $"{definition.Distance} " + (zh ? "格" : "tiles"), OrnateStyle.TextLight);
                if (definition.Delay > 0)
                    Row(zh ? "冷却时间" : "Cooldown", (definition.Delay / 1000f).ToString("0.##", CultureInfo.InvariantCulture) + (zh ? " 秒" : " s"), OrnateStyle.TextLight);
            }

            // Action buttons at bottom of detail panel (vital on touch screens so players can read then equip).
            string btnLabel = IsPrimaryAttackTarget
                ? (zh ? "设为主攻技能" : "Set Main Skill")
                : (string.IsNullOrEmpty(TargetSlotLabel)
                    ? (zh ? "设为当前技能" : "Use Skill")
                    : (zh ? $"装配到快捷槽 {TargetSlotLabel}" : $"Assign to Slot {TargetSlotLabel}"));
            OrnateWidgets.Button(
                sb,
                At(_equipBtnLocal),
                btnLabel,
                new WidgetState(_equipBtnHovered, false),
                alpha,
                overhang: 0.5f);

            if (_secondaryBtnLocal != Rectangle.Empty)
            {
                bool isClearAction = IsPrimaryAttackTarget || PrimaryAttackSkillId == skill.SkillId;
                string secLabel = isClearAction
                    ? (zh ? "恢复普攻" : "Basic Atk")
                    : (zh ? "设为主攻" : "Set Main");
                OrnateWidgets.Button(
                    sb,
                    At(_secondaryBtnLocal),
                    secLabel,
                    new WidgetState(_secondaryBtnHovered, false),
                    alpha,
                    overhang: 0.5f);
            }
        }

        private void DrawFooter(SpriteBatch sb, Rectangle area, float alpha)
        {
            bool zh = Localization.Loc.IsChinese;
            string text;
            if (IsPrimaryAttackTarget)
            {
                text = IsTouchFirstPlatform
                    ? (zh ? "单击查看说明   ·   再点一次设为主攻技能" : "Tap to inspect   ·   Tap again to set Main Attack")
                    : (zh ? "悬停查看说明   ·   点击设为主攻技能" : "Hover to inspect   ·   Click to set Main Attack");
            }
            else if (IsTouchFirstPlatform)
            {
                text = string.IsNullOrEmpty(TargetSlotLabel)
                    ? (zh ? "单击查看技能说明   ·   再次点击或点按钮装配" : "Tap to inspect   ·   Tap again to equip")
                    : (zh ? $"单击查看说明   ·   再点一次装配到槽 {TargetSlotLabel}" : $"Tap to inspect   ·   Tap again for slot {TargetSlotLabel}");
            }
            else
            {
                text = string.IsNullOrEmpty(TargetSlotLabel)
                    ? (zh ? "悬停查看技能说明   ·   点击设为当前技能" : "Hover to inspect   ·   Click to choose")
                    : (zh ? $"悬停查看技能说明   ·   点击装配到快捷槽 {TargetSlotLabel}" : $"Hover to inspect   ·   Click for slot {TargetSlotLabel}");
            }
            OrnateDraw.TextCentered(sb, text, area, 12f, OrnateStyle.TextMuted, alpha);
        }

        private static List<string> WrapText(string text, float size, float maxWidth, int maxLines)
        {
            var lines = new List<string>(maxLines);
            if (string.IsNullOrEmpty(text))
                return lines;

            int start = 0;
            while (start < text.Length && lines.Count < maxLines)
            {
                int end = start;
                while (end < text.Length)
                {
                    int next = end + 1;
                    if (OrnateDraw.Measure(text[start..next], size).X > maxWidth)
                        break;
                    end = next;
                }
                if (end == start)
                    end = start + 1;

                if (lines.Count == maxLines - 1 && end < text.Length)
                {
                    lines.Add(Ellipsize(text[start..], size, maxWidth));
                    break;
                }

                lines.Add(text[start..end]);
                start = end;
            }
            return lines;
        }

        private static string Ellipsize(string text, float size, float maxWidth)
        {
            if (OrnateDraw.Measure(text, size).X <= maxWidth)
                return text;
            for (int length = text.Length - 1; length > 0; length--)
            {
                string candidate = text[..length].TrimEnd() + "...";
                if (OrnateDraw.Measure(candidate, size).X <= maxWidth)
                    return candidate;
            }
            return "...";
        }
    }
}
