#nullable enable
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Client.Main.Controllers;
using Client.Main.Controls.UI.Common;
using Client.Main.Controls.UI.Game.Common;
using Client.Main.Controls.UI.Game.Hud;
using Client.Main.Controls.UI.Game.Skills;
using Client.Main.Controls.UI.Ornate;
using Client.Main.Core.Utilities;
using Client.Main.Models;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace Client.Main.Controls.UI.Game.MuHelper
{
    /// <summary>
    /// 1:1 S6-parity MU Helper (游戏助手) window with refined dark-gold HD styling:
    /// - 3 S6 tabs: 狩猎 (Hunting), 拾取 (Obtaining), 其他 (Other)
    /// - 6 real MU skill icon slots (Basic, Activation 1/2, Buff 1/2/3) + click-to-pick Skill Picker popup
    /// - S6 Potion Settings popup with Red HP & Blue MP threshold bars (+ Elf AutoHeal / Summoner DrainLife)
    /// - S6 Party Settings popup for Fairy Elf & Dark Wizard
    /// - S6 Custom Extra Item TextFieldControl + Add/Delete + framed list box
    /// - Reset / Save (257-byte 0xAE server sync) / Start-Stop actions
    /// </summary>
    public sealed class MuHelperWindow : OrnateWindowControl
    {
        private const int WindowWidth = 704;
        private const int WindowHeight = 704;
        private const int MaxVisibleExtraRows = 10;

        private enum SubPanel
        {
            None = 0,
            SkillPicker = 1,
            PotionConfig = 2,
            PartyConfig = 3,
            SkillCondition = 4
        }

        // Tabs
        private const int HitTabHunt = FirstHitId + 1;
        private const int HitTabPickup = FirstHitId + 2;
        private const int HitTabOther = FirstHitId + 3;

        // Tab 0: Hunting
        private const int HitHuntRangeDec = FirstHitId + 10;
        private const int HitHuntRangeInc = FirstHitId + 11;
        private const int HitPotionCheck = FirstHitId + 12;
        private const int HitPotionConfigBtn = FirstHitId + 13;
        private const int HitAutoHealSkill = FirstHitId + 14;
        private const int HitAutoDrainLife = FirstHitId + 15;
        private const int HitLongRange = FirstHitId + 16;
        private const int HitReturnOrigin = FirstHitId + 17;
        private const int HitMaxAwayDec = FirstHitId + 18;
        private const int HitMaxAwayInc = FirstHitId + 19;

        // Skill icon slots (0=Basic, 1=Sec, 2=Ter, 3=Buff0, 4=Buff1, 5=Buff2)
        private const int HitSkillSlotBase = FirstHitId + 20; // 20..25
        private const int HitSecIntervalDec = FirstHitId + 26;
        private const int HitSecIntervalInc = FirstHitId + 27;
        private const int HitTerIntervalDec = FirstHitId + 28;
        private const int HitTerIntervalInc = FirstHitId + 29;
        private const int HitUseCombo = FirstHitId + 30;
        private const int HitPartyCheck = FirstHitId + 31;
        private const int HitPartyConfigBtn = FirstHitId + 32;
        private const int HitUseDarkRaven = FirstHitId + 33;
        private const int HitDrAuto = FirstHitId + 34;
        private const int HitDrCease = FirstHitId + 35;
        private const int HitDrTogether = FirstHitId + 36;
        private const int HitFallbackAttack = FirstHitId + 37;
        private const int HitAutoBuff = FirstHitId + 38;
        private const int HitBuffIntervalDec = FirstHitId + 39;
        private const int HitBuffIntervalInc = FirstHitId + 40;

        private const int HitSecDelayCheck = FirstHitId + 41;
        private const int HitSecConCheck = FirstHitId + 42;
        private const int HitSecConConfigBtn = FirstHitId + 43;
        private const int HitTerDelayCheck = FirstHitId + 44;
        private const int HitTerConCheck = FirstHitId + 45;
        private const int HitTerConConfigBtn = FirstHitId + 46;

        // Tab 1: Obtaining (Pickup)
        private const int HitPickupRangeDec = FirstHitId + 50;
        private const int HitPickupRangeInc = FirstHitId + 51;
        private const int HitAutoRepair = FirstHitId + 52;
        private const int HitPickupAll = FirstHitId + 53;
        private const int HitPickupSelected = FirstHitId + 54;
        private const int HitPickupJewels = FirstHitId + 55;
        private const int HitPickupAncient = FirstHitId + 56;
        private const int HitPickupZen = FirstHitId + 57;
        private const int HitPickupExcellent = FirstHitId + 58;
        private const int HitPickupExtra = FirstHitId + 59;
        private const int HitAddExtraItem = FirstHitId + 60;
        private const int HitDeleteExtraItem = FirstHitId + 61;
        private const int HitExtraInputField = FirstHitId + 69;
        private const int HitPresetBase = FirstHitId + 62;      // 62..67 (6 presets)
        private const int HitExtraRowBase = FirstHitId + 180;   // 180..191 (up to 12 rows)
        private const int HitExtraDelBase = FirstHitId + 195;   // 195..206 (row X buttons)

        // Tab 2: Other
        private const int HitAutoFriend = FirstHitId + 85;
        private const int HitAutoGuild = FirstHitId + 86;
        private const int HitPvpCounterAttack = FirstHitId + 87;
        private const int HitDeathScreenshot = FirstHitId + 88;

        // Footer
        private const int HitFooterExit = FirstHitId + 89;
        private const int HitReset = FirstHitId + 90;
        private const int HitSave = FirstHitId + 91;

        // Sub-panel hits
        private const int HitSubClose = FirstHitId + 100;
        private const int HitSubClearSkill = FirstHitId + 101;
        private const int HitSubSkillBase = FirstHitId + 110;   // 110..139 (up to 30 skills)
        private const int HitSubHpCheck = FirstHitId + 150;
        private const int HitSubHpDec = FirstHitId + 151;
        private const int HitSubHpInc = FirstHitId + 152;
        private const int HitSubHpBar = FirstHitId + 153;
        private const int HitSubMpCheck = FirstHitId + 154;
        private const int HitSubMpDec = FirstHitId + 155;
        private const int HitSubMpInc = FirstHitId + 156;
        private const int HitSubMpBar = FirstHitId + 157;
        private const int HitSubClassPctDec = FirstHitId + 158;
        private const int HitSubClassPctInc = FirstHitId + 159;
        private const int HitSubClassBar = FirstHitId + 160;
        private const int HitSubPartyHealCheck = FirstHitId + 161;
        private const int HitSubPartyHealDec = FirstHitId + 162;
        private const int HitSubPartyHealInc = FirstHitId + 163;
        private const int HitSubPartyHealBar = FirstHitId + 164;
        private const int HitSubPartyBuffCheck = FirstHitId + 165;
        private const int HitSubConPreNearby = FirstHitId + 170;
        private const int HitSubConPreAttacking = FirstHitId + 171;
        private const int HitSubConSub2 = FirstHitId + 172;
        private const int HitSubConSub3 = FirstHitId + 173;
        private const int HitSubConSub4 = FirstHitId + 174;
        private const int HitSubConSub5 = FirstHitId + 175;
        private const int HitSubBackdrop = FirstHitId + 169;

        private static readonly string[] QuickPresets = { "祝福", "灵魂", "生命", "玛雅", "创造", "羽毛" };

        // Refined dark-obsidian & gold palette
        private static readonly Color CardBg = new(10, 12, 17);
        private static readonly Color CardHeaderTop = new(42, 32, 20);
        private static readonly Color CardHeaderBot = new(20, 16, 12);
        private static readonly Color CardBorder = new(118, 92, 52);
        private static readonly Color CardHighlight = new(228, 192, 120);
        private static readonly Color WellBg = new(14, 15, 20);
        private static readonly Color WellHover = new(34, 28, 20);
        private static readonly Color StatusGreen = new(110, 226, 138);
        private static readonly Color HpBarTop = new(218, 48, 42);
        private static readonly Color HpBarBot = new(134, 22, 22);
        private static readonly Color MpBarTop = new(56, 126, 232);
        private static readonly Color MpBarBot = new(26, 66, 148);
        private static readonly Color ElfBarTop = new(76, 196, 118);
        private static readonly Color ElfBarBot = new(36, 116, 66);
        private static readonly Color SumBarTop = new(176, 78, 224);
        private static readonly Color SumBarBot = new(96, 36, 138);

        private readonly MuHelperController _controller;
        private readonly TextFieldControl _extraItemField;
        private int _activeTab; // 0=狩猎, 1=拾取, 2=其他
        private SubPanel _subPanel = SubPanel.None;
        private int _editingSkillSlot = -1; // 0..5
        private int _editingConditionSkill = 1; // 1=激活技能1, 2=激活技能2
        private int _selectedExtraIndex = -1;
        private List<ushort> _pickerSkills = new();
        private ButtonState _prevRightButton = ButtonState.Released;

        public MuHelperWindow(MuHelperController controller) : base(new Point(WindowWidth, WindowHeight))
        {
            _controller = controller;
            Title = "奇迹助手";
            ShowCloseButton = true;
            ModalDim = 0.28f;
            Margin = Margin.Empty;
            Visible = false;
            CloseRequested += (_, _) => Hide();

            _extraItemField = TextFieldControl.Create();
            OrnateWidgets.StyleTextField(_extraItemField, 13f);
            _extraItemField.Label = "拾取指定物品";
            _extraItemField.Placeholder = "输入中文或英文关键词（如：祝福、灵魂、玛雅）";
            _extraItemField.AutoViewSize = false;
            _extraItemField.X = RightColX + 14;
            _extraItemField.Y = BodyY + 42;
            _extraItemField.ViewSize = new Point(176, 32);
            _extraItemField.ControlSize = _extraItemField.ViewSize;
            _extraItemField.Visible = false;
            _extraItemField.EnterKeyPressed += (_, _) => AddExtraItemFromField();
            Controls.Add(_extraItemField);
        }

        protected override Rectangle CloseButtonBounds => S6ClassicFrame.GetBuiltInCloseRect(Frame);

        public override async Task Load()
        {
            await base.Load();
            await S6ClassicFrame.EnsureLoadedAsync();
        }

        protected override void DrawFrame(SpriteBatch sb, Rectangle frame, float alpha)
        {
            S6ClassicFrame.DrawWindowFrame(sb, frame, Title, alpha);
        }

        protected override void DrawChrome(SpriteBatch sb, Rectangle frame, float alpha)
        {
            if (ShowCloseButton)
                S6ClassicFrame.DrawBuiltInCloseHover(sb, frame, Clicks.IsHover(HitClose), alpha);
        }

        public void Show()
        {
            _controller.EnsureConfigMatchesCurrentCharacter();
            _ = S6ClassicFrame.EnsureLoadedAsync();
            Title = "奇迹助手";
            _subPanel = SubPanel.None;
            _editingSkillSlot = -1;
            _selectedExtraIndex = -1;
            _extraItemField.Value = string.Empty;
            Visible = true;
            UpdateFieldVisibility();
            BringToFront();
            SoundController.Instance?.PlayBuffer("Sound/iCreateWindow.wav");
        }

        public void Hide()
        {
            _subPanel = SubPanel.None;
            _editingSkillSlot = -1;
            _extraItemField.Visible = false;
            Visible = false;
        }

        public void Toggle()
        {
            if (Visible) Hide();
            else Show();
        }

        private void UpdateFieldVisibility()
        {
            _extraItemField.Visible = Visible && _activeTab == 1 && _subPanel == SubPanel.None;
        }

        public override void Update(GameTime gameTime)
        {
            UpdateFieldVisibility();

            // Support right-click on skill slots to clear immediately (classic S6 QoL)
            var mouse = MuGame.Instance.Mouse;
            if (Status == GameControlStatus.Ready && Visible && _activeTab == 0 && _subPanel == SubPanel.None)
            {
                if (mouse.RightButton == ButtonState.Pressed && _prevRightButton == ButtonState.Released)
                {
                    Point p = UiScaler.ToVirtual(mouse.Position);
                    for (int slot = 0; slot < 6; slot++)
                    {
                        if (slot == 2 && _controller.ClassFamily == MuHelperClassFamily.DarkLord) continue;
                        if (SkillSlotRect(slot).Contains(p))
                        {
                            SetSkillForSlot(slot, 0);
                            PlayClickSound();
                            _controller.SaveConfig(syncToServer: false);
                            break;
                        }
                    }
                }
            }
            _prevRightButton = mouse.RightButton;

            base.Update(gameTime);
        }

        // --- Layout Metrics (704 x 648 tall mobile-friendly layout) ---------------------------------

        private const int PadX = 22;
        private const int ColGap = 14;
        private const int ContentW = WindowWidth - PadX * 2;  // 660
        private const int ColW = (ContentW - ColGap) / 2;     // 323
        private const int RightColX = PadX + ColW + ColGap;   // 359
        private const int NavY = 56;
        private const int NavH = 40;
        private const int BodyY = 106;
        private const int BodyH = 524;                        // 106..630

        private Rectangle NavBarRect => At(PadX, NavY, ContentW, NavH);

        private Rectangle TabRect(int idx)
        {
            const int tabW = 130;
            const int gap = 8;
            return At(PadX + idx * (tabW + gap), NavY + 2, tabW, NavH - 2);
        }

        private Rectangle StatusPillRect => At(WindowWidth - PadX - 106, NavY + 6, 106, NavH - 10);

        // Tab 0 cards (Left: Range/Potion + Movement + Buffs = 144 + 12 + 128 + 12 + 228 = 524; Right: Skills = 524)
        private Rectangle HuntTopCard => At(PadX, BodyY, ColW, 144);
        private Rectangle HuntMoveCard => At(PadX, BodyY + 156, ColW, 128);
        private Rectangle HuntBuffCard => At(PadX, BodyY + 296, ColW, 228);
        private Rectangle HuntSkillCard => At(RightColX, BodyY, ColW, BodyH);

        // Tab 0 controls (Left column)
        private Rectangle HuntRangeDecRect => At(PadX + 14, BodyY + 102, 30, 30);
        private Rectangle HuntRangeIncRect => At(PadX + 116, BodyY + 102, 30, 30);
        private Rectangle PotionCheckRect => At(PadX + 166, BodyY + 46, 92, 30);
        private Rectangle PotionConfigBtnRect => At(PadX + 258, BodyY + 46, 54, 30);
        private Rectangle ClassSelfSkillCheckRect => At(PadX + 166, BodyY + 96, 148, 30);

        private Rectangle LongRangeCheckRect => At(PadX + 14, BodyY + 196, 220, 32);
        private Rectangle ReturnOriginCheckRect => At(PadX + 14, BodyY + 238, 118, 32);
        private Rectangle MaxAwayDecRect => At(PadX + 174, BodyY + 239, 30, 30);
        private Rectangle MaxAwayIncRect => At(PadX + 276, BodyY + 239, 30, 30);

        private Rectangle AutoBuffCheckRect => At(PadX + 14, BodyY + 334, 118, 32);
        private Rectangle BuffIntDecRect => At(PadX + 174, BodyY + 335, 30, 30);
        private Rectangle BuffIntIncRect => At(PadX + 276, BodyY + 335, 30, 30);

        private Rectangle SkillSlotRect(int slot) => slot switch
        {
            0 => At(RightColX + 14, BodyY + 62, 52, 56),    // Basic
            1 => At(RightColX + 14, BodyY + 178, 52, 56),   // Activation 1
            2 => At(RightColX + 14, BodyY + 306, 52, 56),   // Activation 2
            3 => At(PadX + 18, BodyY + 378, 54, 58),        // Buff 1
            4 => At(PadX + 86, BodyY + 378, 54, 58),        // Buff 2
            _ => At(PadX + 154, BodyY + 378, 54, 58),       // Buff 3
        };

        // Tab 0 controls (Right column: Skill slots + Delay/Condition + Class options)
        private Rectangle FallbackCheckRect => At(RightColX + 78, BodyY + 74, 232, 32);

        private Rectangle SecDelayCheckRect => At(RightColX + 76, BodyY + 174, 68, 30);
        private Rectangle SecIntDecRect => At(RightColX + 150, BodyY + 174, 30, 30);
        private Rectangle SecIntIncRect => At(RightColX + 252, BodyY + 174, 30, 30);
        private Rectangle SecConCheckRect => At(RightColX + 76, BodyY + 212, 68, 30);
        private Rectangle SecConBtnRect => At(RightColX + 150, BodyY + 212, 60, 30);

        private Rectangle TerDelayCheckRect => At(RightColX + 76, BodyY + 302, 68, 30);
        private Rectangle TerIntDecRect => At(RightColX + 150, BodyY + 302, 30, 30);
        private Rectangle TerIntIncRect => At(RightColX + 252, BodyY + 302, 30, 30);
        private Rectangle TerConCheckRect => At(RightColX + 76, BodyY + 340, 68, 30);
        private Rectangle TerConBtnRect => At(RightColX + 150, BodyY + 340, 60, 30);

        private Rectangle ComboCheckRect => At(RightColX + 14, BodyY + 422, 92, 30);
        private Rectangle PartyCheckRect => At(RightColX + 14, BodyY + 422, 74, 30);
        private Rectangle PartyConfigBtnRect => At(RightColX + 92, BodyY + 422, 60, 30);
        private Rectangle DarkRavenCheckRect => At(RightColX + 14, BodyY + 306, 130, 30);
        private Rectangle DrAutoRect => At(RightColX + 14, BodyY + 346, 98, 30);
        private Rectangle DrCeaseRect => At(RightColX + 114, BodyY + 346, 98, 30);
        private Rectangle DrTogetherRect => At(RightColX + 214, BodyY + 346, 102, 30);

        // Tab 1 controls (Left: Range/Repair 126 + Filters 266 + Expansion 108; Right: Extra Items 524)
        private Rectangle PickupTopCard => At(PadX, BodyY, ColW, 126);
        private Rectangle PickupFilterCard => At(PadX, BodyY + 138, ColW, 266);
        private Rectangle ExpansionCard => At(PadX, BodyY + 416, ColW, 108);
        private Rectangle PickupExtraCard => At(RightColX, BodyY, ColW, BodyH);

        private Rectangle PickupRangeDecRect => At(PadX + 14, BodyY + 86, 30, 30);
        private Rectangle PickupRangeIncRect => At(PadX + 116, BodyY + 86, 30, 30);
        private Rectangle RepairCheckRect => At(PadX + 168, BodyY + 44, 142, 32);

        private Rectangle PickAllCheckRect => At(PadX + 14, BodyY + 178, 260, 34);
        private Rectangle PickSelCheckRect => At(PadX + 14, BodyY + 216, 260, 34);
        private Rectangle PickJewelCheckRect => At(PadX + 28, BodyY + 258, 136, 34);
        private Rectangle PickAncientCheckRect => At(PadX + 172, BodyY + 258, 136, 34);
        private Rectangle PickZenCheckRect => At(PadX + 28, BodyY + 298, 136, 34);
        private Rectangle PickExcCheckRect => At(PadX + 172, BodyY + 298, 136, 34);
        private Rectangle PickExtraCheckRect => At(PadX + 28, BodyY + 338, 220, 34);

        private Rectangle ExtraInputFrameRect => At(RightColX + 14, BodyY + 42, 176, 32);
        private Rectangle AddExtraBtnRect => At(RightColX + 196, BodyY + 42, 54, 32);
        private Rectangle DelExtraBtnRect => At(RightColX + 256, BodyY + 42, 54, 32);

        private Rectangle QuickPresetRect(int idx)
        {
            const int w = 45;
            const int gap = 5;
            return At(RightColX + 14 + idx * (w + gap), BodyY + 84, w, 30);
        }

        private Rectangle ExtraListBoxRect => At(RightColX + 14, BodyY + 124, ColW - 28, 386);
        private Rectangle ExtraRowRect(int idx) => At(RightColX + 18, BodyY + 130 + idx * 37, ColW - 36, 33);
        private Rectangle ExtraRowDelRect(int idx) => At(RightColX + ColW - 44, BodyY + 134 + idx * 37, 24, 24);

        // Tab 2 controls (Two generous cards + bottom Expansion card)
        private Rectangle OtherTopCard => At(PadX, BodyY, ColW, 438);
        private Rectangle OtherPvpCard => At(RightColX, BodyY, ColW, 438);
        private Rectangle OtherExpansionCard => At(PadX, BodyY + 450, ContentW, 74);

        private Rectangle AutoFriendCheckRect => At(PadX + 16, BodyY + 52, 290, 34);
        private Rectangle AutoGuildCheckRect => At(PadX + 16, BodyY + 126, 290, 34);
        private Rectangle PvpCounterCheckRect => At(RightColX + 16, BodyY + 52, 290, 34);
        private Rectangle DeathScreenshotCheckRect => At(RightColX + 16, BodyY + 126, 290, 34);

        // Footer bar (Y = 638..688, cleanly clear of the bottom scroll frame with balanced left/center/right layout)
        private Rectangle FooterBarRect => At(PadX, WindowHeight - 66, ContentW, 50);
        private Rectangle ResetButtonRect => At(PadX + 10, WindowHeight - 60, 126, 38);
        private Rectangle FooterInfoRect => At(PadX + 144, WindowHeight - 60, ContentW - 422, 38);
        private Rectangle FooterExitButtonRect => At(WindowWidth - PadX - 270, WindowHeight - 60, 106, 38);
        private Rectangle SaveButtonRect => At(WindowWidth - PadX - 154, WindowHeight - 60, 144, 38);

        // Sub-panel overlay bounds (roomier & touch-friendly, centered within 704x648)
        private Rectangle SubBoxRect => _subPanel switch
        {
            SubPanel.SkillPicker => At((WindowWidth - 432) / 2, (WindowHeight - 368) / 2, 432, 368),
            SubPanel.PotionConfig => At((WindowWidth - 420) / 2, (WindowHeight - 318) / 2, 420, 318),
            SubPanel.PartyConfig => At((WindowWidth - 420) / 2, (WindowHeight - 266) / 2, 420, 266),
            SubPanel.SkillCondition => At((WindowWidth - 420) / 2, (WindowHeight - 320) / 2, 420, 320),
            _ => Rectangle.Empty
        };

        // Skill condition sub-panel rects
        private Rectangle SubConPreNearbyRect => new(SubBoxRect.X + 24, SubBoxRect.Y + 68, 280, 30);
        private Rectangle SubConPreAttackingRect => new(SubBoxRect.X + 24, SubBoxRect.Y + 104, 280, 30);
        private Rectangle SubConSub2Rect => new(SubBoxRect.X + 24, SubBoxRect.Y + 168, 170, 30);
        private Rectangle SubConSub3Rect => new(SubBoxRect.X + 210, SubBoxRect.Y + 168, 170, 30);
        private Rectangle SubConSub4Rect => new(SubBoxRect.X + 24, SubBoxRect.Y + 204, 170, 30);
        private Rectangle SubConSub5Rect => new(SubBoxRect.X + 210, SubBoxRect.Y + 204, 170, 30);

        private Rectangle SubSkillCellRect(int idx)
        {
            var box = SubBoxRect;
            int col = idx % 6;
            int row = idx / 6;
            return new Rectangle(box.X + 22 + col * 66, box.Y + 48 + row * 66, 56, 58);
        }

        private Rectangle SubClearSkillRect => new(SubBoxRect.X + 20, SubBoxRect.Bottom - 46, 122, 34);
        private Rectangle SubCloseBtnRect => new(SubBoxRect.Right - 122, SubBoxRect.Bottom - 46, 102, 34);

        // Potion sub-panel rects
        private Rectangle SubHpCheckRect => new(SubBoxRect.X + 20, SubBoxRect.Y + 46, 180, 28);
        private Rectangle SubHpDecRect => new(SubBoxRect.X + 20, SubBoxRect.Y + 78, 30, 30);
        private Rectangle SubHpBarRect => new(SubBoxRect.X + 58, SubBoxRect.Y + 82, 246, 22);
        private Rectangle SubHpIncRect => new(SubBoxRect.X + 312, SubBoxRect.Y + 78, 30, 30);

        private Rectangle SubMpCheckRect => new(SubBoxRect.X + 20, SubBoxRect.Y + 122, 180, 28);
        private Rectangle SubMpDecRect => new(SubBoxRect.X + 20, SubBoxRect.Y + 154, 30, 30);
        private Rectangle SubMpBarRect => new(SubBoxRect.X + 58, SubBoxRect.Y + 158, 246, 22);
        private Rectangle SubMpIncRect => new(SubBoxRect.X + 312, SubBoxRect.Y + 154, 30, 30);

        private Rectangle SubClassDecRect => new(SubBoxRect.X + 20, SubBoxRect.Y + 224, 30, 30);
        private Rectangle SubClassBarRect => new(SubBoxRect.X + 58, SubBoxRect.Y + 228, 246, 22);
        private Rectangle SubClassIncRect => new(SubBoxRect.X + 312, SubBoxRect.Y + 224, 30, 30);

        // Party sub-panel rects
        private Rectangle SubPartyHealCheckRect => new(SubBoxRect.X + 20, SubBoxRect.Y + 50, 200, 28);
        private Rectangle SubPartyHealDecRect => new(SubBoxRect.X + 20, SubBoxRect.Y + 84, 30, 30);
        private Rectangle SubPartyHealBarRect => new(SubBoxRect.X + 58, SubBoxRect.Y + 88, 246, 22);
        private Rectangle SubPartyHealIncRect => new(SubBoxRect.X + 312, SubBoxRect.Y + 84, 30, 30);
        private Rectangle SubPartyBuffCheckRect => new(SubBoxRect.X + 20, SubBoxRect.Y + 134, 260, 30);

        // --- Skill Helpers --------------------------------------------------------------------------

        private ushort GetSkillForSlot(int slot) => slot switch
        {
            0 => _controller.Config.BasicSkillId,
            1 => _controller.Config.SecondarySkillId,
            2 => _controller.Config.TertiarySkillId,
            3 => _controller.Config.BuffSkill0Id,
            4 => _controller.Config.BuffSkill1Id,
            5 => _controller.Config.BuffSkill2Id,
            _ => 0
        };

        private void SetSkillForSlot(int slot, ushort skillId)
        {
            var cfg = _controller.Config;
            switch (slot)
            {
                case 0: cfg.BasicSkillId = skillId; break;
                case 1: cfg.SecondarySkillId = skillId; break;
                case 2: cfg.TertiarySkillId = skillId; break;
                case 3: cfg.BuffSkill0Id = skillId; break;
                case 4: cfg.BuffSkill1Id = skillId; break;
                case 5: cfg.BuffSkill2Id = skillId; break;
            }
        }

        private void OpenSkillPicker(int slot)
        {
            _editingSkillSlot = slot;
            _pickerSkills = new List<ushort>();
            bool wantBuff = slot >= 3;
            var skills = MuGame.Network?.GetCharacterState()?.GetSkills();
            if (skills != null)
            {
                foreach (var s in skills)
                {
                    if (s == null) continue;
                    bool isBuff = MuHelperController.IsBuffOrSupportSkill(s.SkillId);
                    if (!wantBuff && MuHelperController.IsNonAttackUtilitySkill(s.SkillId))
                        continue;
                    if (isBuff == wantBuff && !_pickerSkills.Contains(s.SkillId))
                        _pickerSkills.Add(s.SkillId);
                }
            }
            _subPanel = SubPanel.SkillPicker;
        }

        private void AddExtraItemFromField()
        {
            string kw = (_extraItemField.Value ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(kw)) return;
            var cfg = _controller.Config;
            if (!cfg.ExtraPickupKeywords.Contains(kw) && cfg.ExtraPickupKeywords.Count < 12)
            {
                cfg.ExtraPickupKeywords.Add(kw);
                cfg.PickupExtraEnabled = true;
                cfg.PickupAll = false;
                _controller.SaveConfig(syncToServer: false);
            }
            _extraItemField.Value = string.Empty;
        }

        // --- Hit Testing ----------------------------------------------------------------------------

        protected override int HitTest(Point p)
        {
            if (_subPanel != SubPanel.None)
                return HitTestSubPanel(p);

            if (TabRect(0).Contains(p)) return HitTabHunt;
            if (TabRect(1).Contains(p)) return HitTabPickup;
            if (TabRect(2).Contains(p)) return HitTabOther;

            if (FooterExitButtonRect.Contains(p)) return HitFooterExit;
            if (ResetButtonRect.Contains(p)) return HitReset;
            if (SaveButtonRect.Contains(p)) return HitSave;

            if (_activeTab == 0) return HitTestHuntTab(p);
            if (_activeTab == 1) return HitTestPickupTab(p);
            return HitTestOtherTab(p);
        }

        private int HitTestSubPanel(Point p)
        {
            if (!SubBoxRect.Contains(p)) return HitSubBackdrop;
            if (SubCloseBtnRect.Contains(p)) return HitSubClose;

            if (_subPanel == SubPanel.SkillPicker)
            {
                if (SubClearSkillRect.Contains(p)) return HitSubClearSkill;
                int count = Math.Min(18, _pickerSkills.Count);
                for (int i = 0; i < count; i++)
                {
                    if (SubSkillCellRect(i).Contains(p)) return HitSubSkillBase + i;
                }
                return HitNone;
            }

            if (_subPanel == SubPanel.PotionConfig)
            {
                if (SubHpCheckRect.Contains(p)) return HitSubHpCheck;
                if (SubHpDecRect.Contains(p)) return HitSubHpDec;
                if (SubHpIncRect.Contains(p)) return HitSubHpInc;
                if (SubHpBarRect.Contains(p)) return HitSubHpBar;
                if (SubMpCheckRect.Contains(p)) return HitSubMpCheck;
                if (SubMpDecRect.Contains(p)) return HitSubMpDec;
                if (SubMpIncRect.Contains(p)) return HitSubMpInc;
                if (SubMpBarRect.Contains(p)) return HitSubMpBar;
                var fam = _controller.ClassFamily;
                if (fam == MuHelperClassFamily.FairyElf || fam == MuHelperClassFamily.Summoner)
                {
                    if (SubClassDecRect.Contains(p)) return HitSubClassPctDec;
                    if (SubClassIncRect.Contains(p)) return HitSubClassPctInc;
                    if (SubClassBarRect.Contains(p)) return HitSubClassBar;
                }
                return HitNone;
            }

            if (_subPanel == SubPanel.PartyConfig)
            {
                if (_controller.ClassFamily == MuHelperClassFamily.FairyElf)
                {
                    if (SubPartyHealCheckRect.Contains(p)) return HitSubPartyHealCheck;
                    if (SubPartyHealDecRect.Contains(p)) return HitSubPartyHealDec;
                    if (SubPartyHealIncRect.Contains(p)) return HitSubPartyHealInc;
                    if (SubPartyHealBarRect.Contains(p)) return HitSubPartyHealBar;
                }
                if (SubPartyBuffCheckRect.Contains(p)) return HitSubPartyBuffCheck;
                return HitNone;
            }

            if (_subPanel == SubPanel.SkillCondition)
            {
                if (SubConPreNearbyRect.Contains(p)) return HitSubConPreNearby;
                if (SubConPreAttackingRect.Contains(p)) return HitSubConPreAttacking;
                if (SubConSub2Rect.Contains(p)) return HitSubConSub2;
                if (SubConSub3Rect.Contains(p)) return HitSubConSub3;
                if (SubConSub4Rect.Contains(p)) return HitSubConSub4;
                if (SubConSub5Rect.Contains(p)) return HitSubConSub5;
                return HitNone;
            }

            return HitNone;
        }

        private int HitTestHuntTab(Point p)
        {
            var family = _controller.ClassFamily;

            if (HuntRangeDecRect.Contains(p)) return HitHuntRangeDec;
            if (HuntRangeIncRect.Contains(p)) return HitHuntRangeInc;
            if (PotionCheckRect.Contains(p)) return HitPotionCheck;
            if (PotionConfigBtnRect.Contains(p)) return HitPotionConfigBtn;

            if (family == MuHelperClassFamily.FairyElf && ClassSelfSkillCheckRect.Contains(p)) return HitAutoHealSkill;
            if (family == MuHelperClassFamily.Summoner && ClassSelfSkillCheckRect.Contains(p)) return HitAutoDrainLife;

            if (LongRangeCheckRect.Contains(p)) return HitLongRange;
            if (ReturnOriginCheckRect.Contains(p)) return HitReturnOrigin;
            if (MaxAwayDecRect.Contains(p)) return HitMaxAwayDec;
            if (MaxAwayIncRect.Contains(p)) return HitMaxAwayInc;

            for (int slot = 0; slot < 6; slot++)
            {
                if (slot == 2 && family == MuHelperClassFamily.DarkLord) continue;
                if (SkillSlotRect(slot).Contains(p)) return HitSkillSlotBase + slot;
            }

            if (SecDelayCheckRect.Contains(p)) return HitSecDelayCheck;
            if (SecIntDecRect.Contains(p)) return HitSecIntervalDec;
            if (SecIntIncRect.Contains(p)) return HitSecIntervalInc;
            if (SecConCheckRect.Contains(p)) return HitSecConCheck;
            if (SecConBtnRect.Contains(p)) return HitSecConConfigBtn;

            if (family != MuHelperClassFamily.DarkLord)
            {
                if (TerDelayCheckRect.Contains(p)) return HitTerDelayCheck;
                if (TerIntDecRect.Contains(p)) return HitTerIntervalDec;
                if (TerIntIncRect.Contains(p)) return HitTerIntervalInc;
                if (TerConCheckRect.Contains(p)) return HitTerConCheck;
                if (TerConBtnRect.Contains(p)) return HitTerConConfigBtn;
            }

            if (family == MuHelperClassFamily.DarkKnight && ComboCheckRect.Contains(p)) return HitUseCombo;
            if ((family == MuHelperClassFamily.FairyElf || family == MuHelperClassFamily.DarkWizard))
            {
                if (PartyCheckRect.Contains(p)) return HitPartyCheck;
                if (PartyConfigBtnRect.Contains(p)) return HitPartyConfigBtn;
            }
            if (family == MuHelperClassFamily.DarkLord)
            {
                if (DarkRavenCheckRect.Contains(p)) return HitUseDarkRaven;
                if (DrAutoRect.Contains(p)) return HitDrAuto;
                if (DrCeaseRect.Contains(p)) return HitDrCease;
                if (DrTogetherRect.Contains(p)) return HitDrTogether;
            }

            if (FallbackCheckRect.Contains(p)) return HitFallbackAttack;

            if (AutoBuffCheckRect.Contains(p)) return HitAutoBuff;
            if (BuffIntDecRect.Contains(p)) return HitBuffIntervalDec;
            if (BuffIntIncRect.Contains(p)) return HitBuffIntervalInc;

            return HitNone;
        }

        private int HitTestPickupTab(Point p)
        {
            if (PickupRangeDecRect.Contains(p)) return HitPickupRangeDec;
            if (PickupRangeIncRect.Contains(p)) return HitPickupRangeInc;
            if (RepairCheckRect.Contains(p)) return HitAutoRepair;

            if (PickAllCheckRect.Contains(p)) return HitPickupAll;
            if (PickSelCheckRect.Contains(p)) return HitPickupSelected;
            if (PickJewelCheckRect.Contains(p)) return HitPickupJewels;
            if (PickAncientCheckRect.Contains(p)) return HitPickupAncient;
            if (PickZenCheckRect.Contains(p)) return HitPickupZen;
            if (PickExcCheckRect.Contains(p)) return HitPickupExcellent;
            if (PickExtraCheckRect.Contains(p)) return HitPickupExtra;

            if (ExtraInputFrameRect.Contains(p)) return HitExtraInputField;
            if (AddExtraBtnRect.Contains(p)) return HitAddExtraItem;
            if (DelExtraBtnRect.Contains(p)) return HitDeleteExtraItem;

            for (int i = 0; i < QuickPresets.Length; i++)
            {
                if (QuickPresetRect(i).Contains(p)) return HitPresetBase + i;
            }

            int show = Math.Min(MaxVisibleExtraRows, _controller.Config.ExtraPickupKeywords.Count);
            for (int i = 0; i < show; i++)
            {
                if (ExtraRowDelRect(i).Contains(p)) return HitExtraDelBase + i;
                if (ExtraRowRect(i).Contains(p)) return HitExtraRowBase + i;
            }

            return HitNone;
        }

        private int HitTestOtherTab(Point p)
        {
            if (AutoFriendCheckRect.Contains(p)) return HitAutoFriend;
            if (AutoGuildCheckRect.Contains(p)) return HitAutoGuild;
            if (PvpCounterCheckRect.Contains(p)) return HitPvpCounterAttack;
            if (DeathScreenshotCheckRect.Contains(p)) return HitDeathScreenshot;
            return HitNone;
        }

        // --- Activation -----------------------------------------------------------------------------

        private static int PercentFromBarClick(Rectangle bar)
        {
            Point mp = UiScaler.ToVirtual(MuGame.Instance.Mouse.Position);
            float t = MathHelper.Clamp((mp.X - bar.X) / (float)Math.Max(1, bar.Width), 0f, 1f);
            int step = (int)MathF.Round(t * 8f); // 0..8 -> 10%..90%
            return Math.Clamp(10 + step * 10, 10, 90);
        }

        protected override void OnActivate(int hit)
        {
            var cfg = _controller.Config;
            PlayClickSound();

            // Sub-panel interactions
            if (hit == HitSubClose || hit == HitSubBackdrop)
            {
                _subPanel = SubPanel.None;
                _editingSkillSlot = -1;
                return;
            }
            if (hit == HitSubClearSkill && _editingSkillSlot >= 0)
            {
                SetSkillForSlot(_editingSkillSlot, 0);
                _subPanel = SubPanel.None;
                _editingSkillSlot = -1;
                _controller.SaveConfig(syncToServer: false);
                return;
            }
            if (hit >= HitSubSkillBase && hit < HitSubSkillBase + _pickerSkills.Count && _editingSkillSlot >= 0)
            {
                SetSkillForSlot(_editingSkillSlot, _pickerSkills[hit - HitSubSkillBase]);
                _subPanel = SubPanel.None;
                _editingSkillSlot = -1;
                _controller.SaveConfig(syncToServer: false);
                return;
            }

            // Tabs
            if (hit == HitTabHunt) { _activeTab = 0; UpdateFieldVisibility(); return; }
            if (hit == HitTabPickup) { _activeTab = 1; UpdateFieldVisibility(); return; }
            if (hit == HitTabOther) { _activeTab = 2; UpdateFieldVisibility(); return; }

            // Skill slots
            if (hit >= HitSkillSlotBase && hit < HitSkillSlotBase + 6)
            {
                OpenSkillPicker(hit - HitSkillSlotBase);
                return;
            }

            // Quick presets
            if (hit >= HitPresetBase && hit < HitPresetBase + QuickPresets.Length)
            {
                string kw = QuickPresets[hit - HitPresetBase];
                if (!cfg.ExtraPickupKeywords.Contains(kw) && cfg.ExtraPickupKeywords.Count < 12)
                {
                    cfg.ExtraPickupKeywords.Add(kw);
                    cfg.PickupExtraEnabled = true;
                    cfg.PickupAll = false;
                }
                else
                {
                    cfg.ExtraPickupKeywords.Remove(kw);
                }
                _controller.SaveConfig(syncToServer: false);
                return;
            }

            // Extra item list row select / delete
            if (hit >= HitExtraRowBase && hit < HitExtraRowBase + cfg.ExtraPickupKeywords.Count)
            {
                _selectedExtraIndex = hit - HitExtraRowBase;
                return;
            }
            if (hit >= HitExtraDelBase && hit < HitExtraDelBase + cfg.ExtraPickupKeywords.Count)
            {
                int idx = hit - HitExtraDelBase;
                cfg.ExtraPickupKeywords.RemoveAt(idx);
                if (_selectedExtraIndex >= cfg.ExtraPickupKeywords.Count) _selectedExtraIndex = -1;
                _controller.SaveConfig(syncToServer: false);
                return;
            }

            switch (hit)
            {
                case HitHuntRangeDec: cfg.HuntingRange = Math.Max(1, cfg.HuntingRange - 1); break;
                case HitHuntRangeInc: cfg.HuntingRange = Math.Min(8, cfg.HuntingRange + 1); break;
                case HitPotionCheck: cfg.AutoHealEnabled = !cfg.AutoHealEnabled; break;
                case HitPotionConfigBtn: _subPanel = SubPanel.PotionConfig; return;
                case HitAutoHealSkill: cfg.AutoHealSkillEnabled = !cfg.AutoHealSkillEnabled; break;
                case HitAutoDrainLife: cfg.AutoDrainLifeEnabled = !cfg.AutoDrainLifeEnabled; break;
                case HitLongRange: cfg.LongRangeCounterAttack = !cfg.LongRangeCounterAttack; break;
                case HitReturnOrigin: cfg.ReturnToOrigin = !cfg.ReturnToOrigin; break;
                case HitMaxAwayDec: cfg.MaxSecondsAway = Math.Max(0, cfg.MaxSecondsAway - 5); break;
                case HitMaxAwayInc: cfg.MaxSecondsAway = Math.Min(60, cfg.MaxSecondsAway + 5); break;

                case HitSecDelayCheck:
                    cfg.SecondarySkillUseDelay = !cfg.SecondarySkillUseDelay;
                    if (cfg.SecondarySkillUseDelay) cfg.SecondarySkillUseCondition = false;
                    break;
                case HitSecConCheck:
                    cfg.SecondarySkillUseCondition = !cfg.SecondarySkillUseCondition;
                    if (cfg.SecondarySkillUseCondition) cfg.SecondarySkillUseDelay = false;
                    break;
                case HitSecConConfigBtn:
                    cfg.SecondarySkillUseCondition = true;
                    cfg.SecondarySkillUseDelay = false;
                    _editingConditionSkill = 1;
                    _subPanel = SubPanel.SkillCondition;
                    return;
                case HitSecIntervalDec: cfg.SecondarySkillIntervalSec = Math.Max(0, cfg.SecondarySkillIntervalSec - 1); break;
                case HitSecIntervalInc: cfg.SecondarySkillIntervalSec = Math.Min(60, cfg.SecondarySkillIntervalSec + 1); break;

                case HitTerDelayCheck:
                    cfg.TertiarySkillUseDelay = !cfg.TertiarySkillUseDelay;
                    if (cfg.TertiarySkillUseDelay) cfg.TertiarySkillUseCondition = false;
                    break;
                case HitTerConCheck:
                    cfg.TertiarySkillUseCondition = !cfg.TertiarySkillUseCondition;
                    if (cfg.TertiarySkillUseCondition) cfg.TertiarySkillUseDelay = false;
                    break;
                case HitTerConConfigBtn:
                    cfg.TertiarySkillUseCondition = true;
                    cfg.TertiarySkillUseDelay = false;
                    _editingConditionSkill = 2;
                    _subPanel = SubPanel.SkillCondition;
                    return;
                case HitTerIntervalDec: cfg.TertiarySkillIntervalSec = Math.Max(0, cfg.TertiarySkillIntervalSec - 1); break;
                case HitTerIntervalInc: cfg.TertiarySkillIntervalSec = Math.Min(60, cfg.TertiarySkillIntervalSec + 1); break;
                case HitUseCombo: cfg.UseCombo = !cfg.UseCombo; break;
                case HitPartyCheck:
                    cfg.PartySupportEnabled = !cfg.PartySupportEnabled;
                    if (cfg.PartySupportEnabled && !cfg.PartyBuffEnabled && !cfg.PartyAutoHealEnabled)
                    {
                        cfg.PartyBuffEnabled = true;
                        if (_controller.ClassFamily == MuHelperClassFamily.FairyElf)
                            cfg.PartyAutoHealEnabled = true;
                    }
                    break;
                case HitPartyConfigBtn: _subPanel = SubPanel.PartyConfig; return;
                case HitUseDarkRaven: cfg.UseDarkRaven = !cfg.UseDarkRaven; break;
                case HitDrCease: cfg.DarkRavenMode = 0; break;
                case HitDrAuto: cfg.DarkRavenMode = 1; break;
                case HitDrTogether: cfg.DarkRavenMode = 2; break;
                case HitFallbackAttack: cfg.FallbackBasicAttack = !cfg.FallbackBasicAttack; break;
                case HitAutoBuff: cfg.AutoBuffEnabled = !cfg.AutoBuffEnabled; break;
                case HitBuffIntervalDec: cfg.BuffIntervalSec = Math.Max(5, cfg.BuffIntervalSec - 5); break;
                case HitBuffIntervalInc: cfg.BuffIntervalSec = Math.Min(300, cfg.BuffIntervalSec + 5); break;

                case HitPickupRangeDec: cfg.PickupRange = Math.Max(1, cfg.PickupRange - 1); break;
                case HitPickupRangeInc: cfg.PickupRange = Math.Min(8, cfg.PickupRange + 1); break;
                case HitAutoRepair: cfg.AutoRepairEnabled = !cfg.AutoRepairEnabled; break;
                case HitPickupAll:
                    cfg.PickupAll = !cfg.PickupAll;
                    if (cfg.PickupAll) cfg.AutoPickupEnabled = true;
                    break;
                case HitPickupSelected:
                    cfg.AutoPickupEnabled = true;
                    cfg.PickupAll = false;
                    break;
                case HitPickupJewels: cfg.PickupJewels = !cfg.PickupJewels; cfg.PickupAll = false; if (cfg.PickupJewels) cfg.AutoPickupEnabled = true; break;
                case HitPickupAncient: cfg.PickupAncient = !cfg.PickupAncient; cfg.PickupAll = false; if (cfg.PickupAncient) cfg.AutoPickupEnabled = true; break;
                case HitPickupZen: cfg.PickupZen = !cfg.PickupZen; cfg.PickupAll = false; if (cfg.PickupZen) cfg.AutoPickupEnabled = true; break;
                case HitPickupExcellent: cfg.PickupExcellent = !cfg.PickupExcellent; cfg.PickupAll = false; if (cfg.PickupExcellent) cfg.AutoPickupEnabled = true; break;
                case HitPickupExtra: cfg.PickupExtraEnabled = !cfg.PickupExtraEnabled; cfg.PickupAll = false; if (cfg.PickupExtraEnabled) cfg.AutoPickupEnabled = true; break;
                case HitExtraInputField: _extraItemField.Focus(); return;
                case HitAddExtraItem: AddExtraItemFromField(); return;
                case HitDeleteExtraItem:
                    if (_selectedExtraIndex >= 0 && _selectedExtraIndex < cfg.ExtraPickupKeywords.Count)
                    {
                        cfg.ExtraPickupKeywords.RemoveAt(_selectedExtraIndex);
                        _selectedExtraIndex = -1;
                    }
                    else if (cfg.ExtraPickupKeywords.Count > 0)
                    {
                        cfg.ExtraPickupKeywords.RemoveAt(cfg.ExtraPickupKeywords.Count - 1);
                    }
                    break;

                case HitAutoFriend: cfg.AutoAcceptFriend = !cfg.AutoAcceptFriend; break;
                case HitAutoGuild: cfg.AutoAcceptGuild = !cfg.AutoAcceptGuild; break;
                case HitPvpCounterAttack: cfg.PvpCounterAttack = !cfg.PvpCounterAttack; break;
                case HitDeathScreenshot: cfg.DeathScreenshot = !cfg.DeathScreenshot; break;

                // Sub-panel Potion / Party
                case HitSubHpCheck: cfg.AutoHealEnabled = !cfg.AutoHealEnabled; break;
                case HitSubHpDec: cfg.AutoHealPercent = Math.Max(10, cfg.AutoHealPercent - 10); break;
                case HitSubHpInc: cfg.AutoHealPercent = Math.Min(90, cfg.AutoHealPercent + 10); break;
                case HitSubHpBar: cfg.AutoHealPercent = PercentFromBarClick(SubHpBarRect); break;
                case HitSubMpCheck: cfg.AutoManaEnabled = !cfg.AutoManaEnabled; break;
                case HitSubMpDec: cfg.AutoManaPercent = Math.Max(10, cfg.AutoManaPercent - 10); break;
                case HitSubMpInc: cfg.AutoManaPercent = Math.Min(90, cfg.AutoManaPercent + 10); break;
                case HitSubMpBar: cfg.AutoManaPercent = PercentFromBarClick(SubMpBarRect); break;
                case HitSubClassPctDec:
                    if (_controller.ClassFamily == MuHelperClassFamily.FairyElf)
                        cfg.AutoHealSkillPercent = Math.Max(10, cfg.AutoHealSkillPercent - 10);
                    else
                        cfg.AutoDrainLifePercent = Math.Max(10, cfg.AutoDrainLifePercent - 10);
                    break;
                case HitSubClassPctInc:
                    if (_controller.ClassFamily == MuHelperClassFamily.FairyElf)
                        cfg.AutoHealSkillPercent = Math.Min(90, cfg.AutoHealSkillPercent + 10);
                    else
                        cfg.AutoDrainLifePercent = Math.Min(90, cfg.AutoDrainLifePercent + 10);
                    break;
                case HitSubClassBar:
                    int pct = PercentFromBarClick(SubClassBarRect);
                    if (_controller.ClassFamily == MuHelperClassFamily.FairyElf) cfg.AutoHealSkillPercent = pct;
                    else cfg.AutoDrainLifePercent = pct;
                    break;
                case HitSubPartyHealCheck: cfg.PartyAutoHealEnabled = !cfg.PartyAutoHealEnabled; break;
                case HitSubPartyHealDec: cfg.PartyHealPercent = Math.Max(10, cfg.PartyHealPercent - 10); break;
                case HitSubPartyHealInc: cfg.PartyHealPercent = Math.Min(90, cfg.PartyHealPercent + 10); break;
                case HitSubPartyHealBar: cfg.PartyHealPercent = PercentFromBarClick(SubPartyHealBarRect); break;
                case HitSubPartyBuffCheck: cfg.PartyBuffEnabled = !cfg.PartyBuffEnabled; break;

                // Sub-panel Skill Condition
                case HitSubConPreNearby:
                    if (_editingConditionSkill == 1) cfg.SecondarySkillPreCon = 0;
                    else cfg.TertiarySkillPreCon = 0;
                    break;
                case HitSubConPreAttacking:
                    if (_editingConditionSkill == 1) cfg.SecondarySkillPreCon = 1;
                    else cfg.TertiarySkillPreCon = 1;
                    break;
                case HitSubConSub2:
                    if (_editingConditionSkill == 1) cfg.SecondarySkillSubCon = 0;
                    else cfg.TertiarySkillSubCon = 0;
                    break;
                case HitSubConSub3:
                    if (_editingConditionSkill == 1) cfg.SecondarySkillSubCon = 1;
                    else cfg.TertiarySkillSubCon = 1;
                    break;
                case HitSubConSub4:
                    if (_editingConditionSkill == 1) cfg.SecondarySkillSubCon = 2;
                    else cfg.TertiarySkillSubCon = 2;
                    break;
                case HitSubConSub5:
                    if (_editingConditionSkill == 1) cfg.SecondarySkillSubCon = 3;
                    else cfg.TertiarySkillSubCon = 3;
                    break;

                case HitFooterExit:
                    Hide();
                    return;

                case HitReset:
                    ResetToDefaults(cfg);
                    _selectedExtraIndex = -1;
                    break;

                case HitSave:
                    _controller.SaveConfig(syncToServer: true);
                    Hide();
                    return;
            }

            _controller.SaveConfig(syncToServer: false);
        }

        private static void ResetToDefaults(MuHelperConfig cfg)
        {
            var fresh = new MuHelperConfig();
            cfg.HuntingRange = fresh.HuntingRange;
            cfg.UseActiveSkill = fresh.UseActiveSkill;
            cfg.BasicSkillId = 0;
            cfg.SecondarySkillId = 0;
            cfg.SecondarySkillUseDelay = fresh.SecondarySkillUseDelay;
            cfg.SecondarySkillUseCondition = fresh.SecondarySkillUseCondition;
            cfg.SecondarySkillPreCon = 0;
            cfg.SecondarySkillSubCon = 0;
            cfg.SecondarySkillIntervalSec = fresh.SecondarySkillIntervalSec;
            cfg.TertiarySkillId = 0;
            cfg.TertiarySkillUseDelay = fresh.TertiarySkillUseDelay;
            cfg.TertiarySkillUseCondition = fresh.TertiarySkillUseCondition;
            cfg.TertiarySkillPreCon = 0;
            cfg.TertiarySkillSubCon = 0;
            cfg.TertiarySkillIntervalSec = fresh.TertiarySkillIntervalSec;
            cfg.ReturnToOrigin = fresh.ReturnToOrigin;
            cfg.MaxSecondsAway = fresh.MaxSecondsAway;
            cfg.LongRangeCounterAttack = fresh.LongRangeCounterAttack;
            cfg.FallbackBasicAttack = fresh.FallbackBasicAttack;
            cfg.UseCombo = false;
            cfg.AutoHealSkillEnabled = false;
            cfg.AutoHealSkillPercent = 60;
            cfg.PartySupportEnabled = false;
            cfg.PartyAutoHealEnabled = false;
            cfg.PartyHealPercent = 60;
            cfg.PartyBuffEnabled = false;
            cfg.AutoDrainLifeEnabled = false;
            cfg.AutoDrainLifePercent = 60;
            cfg.UseDarkRaven = false;
            cfg.DarkRavenMode = 1;
            cfg.AutoBuffEnabled = fresh.AutoBuffEnabled;
            cfg.BuffIntervalSec = fresh.BuffIntervalSec;
            cfg.BuffSkill0Id = 0;
            cfg.BuffSkill1Id = 0;
            cfg.BuffSkill2Id = 0;
            cfg.AutoHealEnabled = fresh.AutoHealEnabled;
            cfg.AutoHealPercent = fresh.AutoHealPercent;
            cfg.AutoManaEnabled = fresh.AutoManaEnabled;
            cfg.AutoManaPercent = fresh.AutoManaPercent;
            cfg.AutoRepairEnabled = fresh.AutoRepairEnabled;
            cfg.AutoPickupEnabled = fresh.AutoPickupEnabled;
            cfg.PickupRange = fresh.PickupRange;
            cfg.PickupZen = fresh.PickupZen;
            cfg.PickupJewels = fresh.PickupJewels;
            cfg.PickupExcellent = fresh.PickupExcellent;
            cfg.PickupAncient = fresh.PickupAncient;
            cfg.PickupAll = fresh.PickupAll;
            cfg.PickupExtraEnabled = fresh.PickupExtraEnabled;
            cfg.ExtraPickupKeywords.Clear();
            cfg.AutoAcceptFriend = fresh.AutoAcceptFriend;
            cfg.AutoAcceptGuild = fresh.AutoAcceptGuild;
            cfg.PvpCounterAttack = fresh.PvpCounterAttack;
            cfg.DeathScreenshot = fresh.DeathScreenshot;
        }

        // --- Drawing --------------------------------------------------------------------------------

        protected override void DrawContent(SpriteBatch sb, float alpha)
        {
            DrawTopTabs(sb, alpha);

            if (_activeTab == 0) DrawHuntTab(sb, alpha);
            else if (_activeTab == 1) DrawPickupTab(sb, alpha);
            else DrawOtherTab(sb, alpha);

            DrawFooter(sb, alpha);

            if (_subPanel != SubPanel.None)
                DrawSubPanelOverlay(sb, alpha);
        }

        private void DrawTopTabs(SpriteBatch sb, float alpha)
        {
            var pixel = GraphicsManager.Instance.Pixel;
            string[] titles = { "杀怪设置", "拾取设置", "其他设置" };
            int[] hits = { HitTabHunt, HitTabPickup, HitTabOther };
            for (int i = 0; i < 3; i++)
            {
                var r = TabRect(i);
                bool active = _activeTab == i;
                bool hover = _subPanel == SubPanel.None && Clicks.IsHover(hits[i]);
                S6ClassicFrame.DrawTabButton(sb, r, titles[i], active, hover, alpha);
            }

            // Compact live status badge aligned beside the S6 tabs
            var pill = StatusPillRect;
            bool running = _controller.IsRunning;
            if (pixel != null)
            {
                sb.Draw(pixel, pill, (running ? new Color(18, 46, 28) : new Color(16, 18, 22)) * (0.88f * alpha));
                UiDrawHelper.DrawBorder(sb, pill, (running ? StatusGreen : new Color(128, 124, 116)) * (0.65f * alpha));
                sb.Draw(pixel, new Rectangle(pill.X + 9, pill.Center.Y - 3, 6, 6),
                    (running ? StatusGreen : OrnateStyle.TextMuted) * alpha);
            }
            OrnateDraw.TextLeft(sb, running ? "挂机中" : "待机中",
                new Rectangle(pill.X + 20, pill.Y, pill.Width - 22, pill.Height),
                11.5f, running ? StatusGreen : OrnateStyle.TextMuted, alpha, bold: running);
        }

        private void DrawHuntTab(SpriteBatch sb, float alpha)
        {
            var cfg = _controller.Config;
            var family = _controller.ClassFamily;
            var pixel = GraphicsManager.Instance.Pixel;

            // Left Card 1: Range & Potion
            DrawCardWithHeader(sb, HuntTopCard, "杀怪范围与回复", alpha, bgOpacity: 0.72f);
            OrnateDraw.TextLeft(sb, "范围", At(PadX + 14, BodyY + 42, 46, 22), 13f, Color.White, alpha, bold: true);
            OrnateDraw.TextCentered(sb, $"{cfg.HuntingRange} 格", At(PadX + 64, BodyY + 38, 60, 28), 16f, OrnateStyle.Gold, alpha, bold: true);
            DrawRangeSegments(sb, At(PadX + 14, BodyY + 72, 132, 20), cfg.HuntingRange, 8, alpha);
            DrawMiniBtn(sb, HuntRangeDecRect, "-", Clicks.IsHover(HitHuntRangeDec), cfg.HuntingRange > 1, alpha);
            OrnateDraw.TextCentered(sb, "调整范围", At(PadX + 46, BodyY + 102, 68, 30), 11.5f, OrnateStyle.TextMuted, alpha);
            DrawMiniBtn(sb, HuntRangeIncRect, "+", Clicks.IsHover(HitHuntRangeInc), cfg.HuntingRange < 8, alpha);

            if (pixel != null)
                sb.Draw(pixel, At(PadX + 156, BodyY + 38, 1, 96), CardBorder * (0.45f * alpha));

            DrawCheckBox(sb, PotionCheckRect, "自动喝药", cfg.AutoHealEnabled, Clicks.IsHover(HitPotionCheck), alpha);
            DrawCompactBtn(sb, PotionConfigBtnRect, "设置", Clicks.IsHover(HitPotionConfigBtn), alpha);

            if (family == MuHelperClassFamily.FairyElf)
                DrawCheckBox(sb, ClassSelfSkillCheckRect, $"自动治疗 ({cfg.AutoHealSkillPercent}%)", cfg.AutoHealSkillEnabled, Clicks.IsHover(HitAutoHealSkill), alpha);
            else if (family == MuHelperClassFamily.Summoner)
                DrawCheckBox(sb, ClassSelfSkillCheckRect, $"吸血术 ({cfg.AutoDrainLifePercent}%)", cfg.AutoDrainLifeEnabled, Clicks.IsHover(HitAutoDrainLife), alpha);
            else
                OrnateDraw.TextLeft(sb, $"红 {cfg.AutoHealPercent}% · 蓝 {cfg.AutoManaPercent}%",
                    At(PadX + 166, BodyY + 98, 148, 24), 12.5f, OrnateStyle.GoldDim, alpha);

            // Left Card 2: Movement
            DrawCardWithHeader(sb, HuntMoveCard, "走位与返程", alpha, bgOpacity: 0.72f);
            DrawCheckBox(sb, LongRangeCheckRect, "远距离反击（遇远程怪主动迎击）", cfg.LongRangeCounterAttack, Clicks.IsHover(HitLongRange), alpha);
            DrawCheckBox(sb, ReturnOriginCheckRect, "返回原位", cfg.ReturnToOrigin, Clicks.IsHover(HitReturnOrigin), alpha);
            OrnateDraw.TextRight(sb, "间隔", At(PadX + 132, BodyY + 239, 36, 30), 12f, OrnateStyle.TextLight, alpha);
            DrawMiniBtn(sb, MaxAwayDecRect, "-", Clicks.IsHover(HitMaxAwayDec), cfg.MaxSecondsAway > 0, alpha);
            DrawValueWell(sb, At(PadX + 208, BodyY + 239, 64, 30), cfg.MaxSecondsAway == 0 ? "0 s" : $"{cfg.MaxSecondsAway} s", alpha);
            DrawMiniBtn(sb, MaxAwayIncRect, "+", Clicks.IsHover(HitMaxAwayInc), cfg.MaxSecondsAway < 60, alpha);

            // Left Card 3: Buffs (3 visual Buff Skill Icon Slots)
            DrawCardWithHeader(sb, HuntBuffCard, "定时增益 Buff", alpha, bgOpacity: 0.72f);
            DrawCheckBox(sb, AutoBuffCheckRect, "维持Buff", cfg.AutoBuffEnabled, Clicks.IsHover(HitAutoBuff), alpha);
            OrnateDraw.TextRight(sb, "间隔", At(PadX + 132, BodyY + 335, 36, 30), 12f, OrnateStyle.TextLight, alpha);
            DrawMiniBtn(sb, BuffIntDecRect, "-", Clicks.IsHover(HitBuffIntervalDec), cfg.BuffIntervalSec > 5, alpha);
            DrawValueWell(sb, At(PadX + 208, BodyY + 335, 64, 30), $"{cfg.BuffIntervalSec} s", alpha);
            DrawMiniBtn(sb, BuffIntIncRect, "+", Clicks.IsHover(HitBuffIntervalInc), cfg.BuffIntervalSec < 300, alpha);

            DrawSkillSlot(sb, SkillSlotRect(3), cfg.BuffSkill0Id, Clicks.IsHover(HitSkillSlotBase + 3), "增益1", alpha);
            DrawSkillSlot(sb, SkillSlotRect(4), cfg.BuffSkill1Id, Clicks.IsHover(HitSkillSlotBase + 4), "增益2", alpha);
            DrawSkillSlot(sb, SkillSlotRect(5), cfg.BuffSkill2Id, Clicks.IsHover(HitSkillSlotBase + 5), "增益3", alpha);

            string hoverSkillTip = GetHoveredSlotName();
            OrnateDraw.TextLeft(sb, hoverSkillTip, At(PadX + 18, BodyY + 441, ColW - 36, 22), 11.5f, OrnateStyle.GoldDim, alpha);

            // Right Card: Skill Slots (Basic + Activation 1 + Activation 2 + Class options)
            DrawCardWithHeader(sb, HuntSkillCard, "攻击技能与释放策略", alpha, bgOpacity: 0.72f);
            OrnateDraw.TextLeft(sb, "基本技能", At(RightColX + 14, BodyY + 40, 120, 20), 12.5f, OrnateStyle.Gold, alpha, bold: true);
            DrawSkillSlot(sb, SkillSlotRect(0), cfg.BasicSkillId, Clicks.IsHover(HitSkillSlotBase + 0), "自动", alpha);
            DrawCheckBox(sb, FallbackCheckRect, "技能不可用时普通攻击", cfg.FallbackBasicAttack, Clicks.IsHover(HitFallbackAttack), alpha);
            string basicName = cfg.BasicSkillId > 0 ? SkillDatabase.GetSkillName(cfg.BasicSkillId) : "默认使用当前主技能";
            OrnateDraw.TextLeft(sb, basicName, At(RightColX + 78, BodyY + 108, 226, 20), 11.5f, OrnateStyle.TextMuted, alpha);

            if (pixel != null)
                sb.Draw(pixel, At(RightColX + 14, BodyY + 142, ColW - 28, 1), CardBorder * (0.42f * alpha));

            OrnateDraw.TextLeft(sb, "发动技能 1", At(RightColX + 14, BodyY + 154, 120, 20), 12.5f, OrnateStyle.Gold, alpha, bold: true);
            DrawSkillSlot(sb, SkillSlotRect(1), cfg.SecondarySkillId, Clicks.IsHover(HitSkillSlotBase + 1), "空", alpha);

            DrawCheckBox(sb, SecDelayCheckRect, "延迟", cfg.SecondarySkillUseDelay, Clicks.IsHover(HitSecDelayCheck), alpha);
            DrawMiniBtn(sb, SecIntDecRect, "-", Clicks.IsHover(HitSecIntervalDec), cfg.SecondarySkillIntervalSec > 0, alpha);
            DrawValueWell(sb, At(RightColX + 184, BodyY + 174, 64, 30), $"{cfg.SecondarySkillIntervalSec} s", alpha);
            DrawMiniBtn(sb, SecIntIncRect, "+", Clicks.IsHover(HitSecIntervalInc), cfg.SecondarySkillIntervalSec < 60, alpha);

            DrawCheckBox(sb, SecConCheckRect, "条件", cfg.SecondarySkillUseCondition, Clicks.IsHover(HitSecConCheck), alpha);
            DrawCompactBtn(sb, SecConBtnRect, "设置", Clicks.IsHover(HitSecConConfigBtn), alpha);
            if (cfg.SecondarySkillUseCondition)
                OrnateDraw.TextLeft(sb, FormatConditionSummary(cfg.SecondarySkillPreCon, cfg.SecondarySkillSubCon),
                    At(RightColX + 216, BodyY + 216, 98, 22), 11.5f, OrnateStyle.GoldDim, alpha);
            string secName = cfg.SecondarySkillId > 0 ? SkillDatabase.GetSkillName(cfg.SecondarySkillId) : "点击左侧槽位选择技能";
            OrnateDraw.TextLeft(sb, secName, At(RightColX + 14, BodyY + 244, ColW - 28, 20), 11f, OrnateStyle.TextMuted, alpha);

            if (pixel != null)
                sb.Draw(pixel, At(RightColX + 14, BodyY + 272, ColW - 28, 1), CardBorder * (0.42f * alpha));

            if (family == MuHelperClassFamily.DarkLord)
            {
                DrawCheckBox(sb, DarkRavenCheckRect, "使用天鹰", cfg.UseDarkRaven, Clicks.IsHover(HitUseDarkRaven), alpha);
                DrawRadio(sb, DrAutoRect, "自动攻击", cfg.DarkRavenMode == 1, Clicks.IsHover(HitDrAuto), alpha);
                DrawRadio(sb, DrCeaseRect, "停止攻击", cfg.DarkRavenMode == 0, Clicks.IsHover(HitDrCease), alpha);
                DrawRadio(sb, DrTogetherRect, "与主人同攻", cfg.DarkRavenMode == 2, Clicks.IsHover(HitDrTogether), alpha);
            }
            else
            {
                OrnateDraw.TextLeft(sb, "发动技能 2", At(RightColX + 14, BodyY + 282, 120, 20), 12.5f, OrnateStyle.Gold, alpha, bold: true);
                DrawSkillSlot(sb, SkillSlotRect(2), cfg.TertiarySkillId, Clicks.IsHover(HitSkillSlotBase + 2), "空", alpha);

                DrawCheckBox(sb, TerDelayCheckRect, "延迟", cfg.TertiarySkillUseDelay, Clicks.IsHover(HitTerDelayCheck), alpha);
                DrawMiniBtn(sb, TerIntDecRect, "-", Clicks.IsHover(HitTerIntervalDec), cfg.TertiarySkillIntervalSec > 0, alpha);
                DrawValueWell(sb, At(RightColX + 184, BodyY + 302, 64, 30), $"{cfg.TertiarySkillIntervalSec} s", alpha);
                DrawMiniBtn(sb, TerIntIncRect, "+", Clicks.IsHover(HitTerIntervalInc), cfg.TertiarySkillIntervalSec < 60, alpha);

                DrawCheckBox(sb, TerConCheckRect, "条件", cfg.TertiarySkillUseCondition, Clicks.IsHover(HitTerConCheck), alpha);
                DrawCompactBtn(sb, TerConBtnRect, "设置", Clicks.IsHover(HitTerConConfigBtn), alpha);
                if (cfg.TertiarySkillUseCondition)
                    OrnateDraw.TextLeft(sb, FormatConditionSummary(cfg.TertiarySkillPreCon, cfg.TertiarySkillSubCon),
                        At(RightColX + 216, BodyY + 344, 98, 22), 11.5f, OrnateStyle.GoldDim, alpha);
                string terName = cfg.TertiarySkillId > 0 ? SkillDatabase.GetSkillName(cfg.TertiarySkillId) : "点击左侧槽位选择技能";
                OrnateDraw.TextLeft(sb, terName, At(RightColX + 14, BodyY + 372, ColW - 28, 20), 11f, OrnateStyle.TextMuted, alpha);

                if (pixel != null)
                    sb.Draw(pixel, At(RightColX + 14, BodyY + 406, ColW - 28, 1), CardBorder * (0.42f * alpha));

                if (family == MuHelperClassFamily.DarkKnight)
                {
                    DrawCheckBox(sb, ComboCheckRect, "连击", cfg.UseCombo, Clicks.IsHover(HitUseCombo), alpha);
                }
                else if (family == MuHelperClassFamily.FairyElf || family == MuHelperClassFamily.DarkWizard)
                {
                    DrawCheckBox(sb, PartyCheckRect, "组队", cfg.PartySupportEnabled, Clicks.IsHover(HitPartyCheck), alpha);
                    DrawCompactBtn(sb, PartyConfigBtnRect, "设置", Clicks.IsHover(HitPartyConfigBtn), alpha);
                }
            }

            OrnateDraw.TextRight(sb, "点击选技能 · 右键清空", At(RightColX + 154, BodyY + 427, 156, 22), 11.5f, OrnateStyle.TextMuted, alpha);
        }

        private static string FormatConditionSummary(int preCon, int subCon)
        {
            int count = Math.Clamp(subCon, 0, 3) + 2;
            return preCon == 1 ? $"攻击我 {count}+ 怪" : $"范围内 {count}+ 怪";
        }

        private string GetHoveredSlotName()
        {
            for (int i = 0; i < 6; i++)
            {
                if (Clicks.IsHover(HitSkillSlotBase + i))
                {
                    ushort id = GetSkillForSlot(i);
                    return id == 0 ? "点击选择技能图标" : $"当前：{SkillDatabase.GetSkillName(id)}";
                }
            }
            return "最多可配置 3 个定时增益技能";
        }

        private void DrawPickupTab(SpriteBatch sb, float alpha)
        {
            var cfg = _controller.Config;
            var pixel = GraphicsManager.Instance.Pixel;

            // Left Card 1: Pickup Range & Repair
            DrawCardWithHeader(sb, PickupTopCard, "拾取范围与自修", alpha, bgOpacity: 0.72f);
            OrnateDraw.TextLeft(sb, "范围", At(PadX + 14, BodyY + 38, 46, 22), 13f, Color.White, alpha, bold: true);
            OrnateDraw.TextCentered(sb, $"{cfg.PickupRange} 格", At(PadX + 64, BodyY + 34, 60, 28), 16f, OrnateStyle.Gold, alpha, bold: true);
            DrawRangeSegments(sb, At(PadX + 14, BodyY + 62, 132, 18), cfg.PickupRange, 8, alpha);
            DrawMiniBtn(sb, PickupRangeDecRect, "-", Clicks.IsHover(HitPickupRangeDec), cfg.PickupRange > 1, alpha);
            OrnateDraw.TextCentered(sb, "调整范围", At(PadX + 46, BodyY + 86, 68, 30), 11.5f, OrnateStyle.TextMuted, alpha);
            DrawMiniBtn(sb, PickupRangeIncRect, "+", Clicks.IsHover(HitPickupRangeInc), cfg.PickupRange < 8, alpha);

            if (pixel != null)
                sb.Draw(pixel, At(PadX + 156, BodyY + 38, 1, 80), CardBorder * (0.45f * alpha));

            DrawCheckBox(sb, RepairCheckRect, "自动修理", cfg.AutoRepairEnabled, Clicks.IsHover(HitAutoRepair), alpha);
            OrnateDraw.TextLeft(sb, "耐久低于 35% 自动修理", At(PadX + 168, BodyY + 84, 148, 22), 11.5f, OrnateStyle.TextMuted, alpha);

            // Left Card 2: Pickup Filter Checkboxes
            DrawCardWithHeader(sb, PickupFilterCard, "拾取道具筛选", alpha, bgOpacity: 0.72f);
            DrawCheckBox(sb, PickAllCheckRect, "拾取所有道具", cfg.PickupAll, Clicks.IsHover(HitPickupAll), alpha);
            DrawCheckBox(sb, PickSelCheckRect, "拾取指定道具", !cfg.PickupAll && cfg.AutoPickupEnabled, Clicks.IsHover(HitPickupSelected), alpha);
            DrawCheckBox(sb, PickJewelCheckRect, "宝石/原石", cfg.PickupJewels, Clicks.IsHover(HitPickupJewels), alpha);
            DrawCheckBox(sb, PickAncientCheckRect, "套装道具", cfg.PickupAncient, Clicks.IsHover(HitPickupAncient), alpha);
            DrawCheckBox(sb, PickZenCheckRect, "金币", cfg.PickupZen, Clicks.IsHover(HitPickupZen), alpha);
            DrawCheckBox(sb, PickExcCheckRect, "卓越道具", cfg.PickupExcellent, Clicks.IsHover(HitPickupExcellent), alpha);
            DrawCheckBox(sb, PickExtraCheckRect, "添加指定道具关键词", cfg.PickupExtraEnabled, Clicks.IsHover(HitPickupExtra), alpha);

            // Left Card 3: Expansion status
            var expCard = ExpansionCard;
            DrawCardFrame(sb, expCard, alpha);
            OrnateDraw.TextLeft(sb, "扩张功能：当前没有使用中的扩张功能。",
                new Rectangle(expCard.X + 14, expCard.Y, expCard.Width - 28, expCard.Height),
                12f, OrnateStyle.GoldDim, alpha);

            // Right Card: Extra Item Input + Quick Presets + List Box
            DrawCardWithHeader(sb, PickupExtraCard, "自定义关键词拾取", alpha, bgOpacity: 0.72f);
            OrnateWidgets.InputFrame(sb, ExtraInputFrameRect, _extraItemField.IsFocused, false, alpha);
            if (string.IsNullOrEmpty(_extraItemField.Value))
                OrnateDraw.TextLeft(sb, "输入关键词后点添加...",
                    new Rectangle(ExtraInputFrameRect.X + 8, ExtraInputFrameRect.Y, ExtraInputFrameRect.Width - 12, ExtraInputFrameRect.Height),
                    12f, OrnateStyle.TextDisabled, alpha);

            DrawCompactBtn(sb, AddExtraBtnRect, "添加", Clicks.IsHover(HitAddExtraItem), alpha);
            DrawCompactBtn(sb, DelExtraBtnRect, "删除", Clicks.IsHover(HitDeleteExtraItem), alpha);

            for (int i = 0; i < QuickPresets.Length; i++)
            {
                bool has = cfg.ExtraPickupKeywords.Contains(QuickPresets[i]);
                DrawPresetChip(sb, QuickPresetRect(i), QuickPresets[i], has, Clicks.IsHover(HitPresetBase + i), alpha);
            }

            // Framed list box
            var listBox = ExtraListBoxRect;
            OrnateDraw.Inset(sb, listBox, alpha, 0.65f);
            UiDrawHelper.DrawBorder(sb, listBox, CardBorder * (0.6f * alpha));

            int show = Math.Min(MaxVisibleExtraRows, cfg.ExtraPickupKeywords.Count);
            if (show == 0)
            {
                OrnateDraw.TextCentered(sb, "暂无自定义拾取关键词（最多 12 项）", listBox, 12.5f, OrnateStyle.TextMuted, alpha);
            }
            else
            {
                for (int i = 0; i < show; i++)
                {
                    var row = ExtraRowRect(i);
                    bool sel = i == _selectedExtraIndex;
                    bool hov = Clicks.IsHover(HitExtraRowBase + i);
                    if ((sel || hov) && pixel != null)
                        sb.Draw(pixel, row, (sel ? new Color(150, 108, 42) : new Color(180, 140, 72)) * ((sel ? 0.35f : 0.14f) * alpha));

                    OrnateDraw.TextLeft(sb, $"{i + 1}. {cfg.ExtraPickupKeywords[i]}",
                        new Rectangle(row.X + 10, row.Y, row.Width - 38, row.Height),
                        12.5f, sel ? OrnateStyle.Gold : OrnateStyle.TextLight, alpha);

                    var delR = ExtraRowDelRect(i);
                    bool delHov = Clicks.IsHover(HitExtraDelBase + i);
                    OrnateDraw.TextCentered(sb, "×", delR, 14f, delHov ? OrnateStyle.DangerHover : OrnateStyle.TextMuted, alpha, bold: delHov);
                }
            }
        }

        private void DrawOtherTab(SpriteBatch sb, float alpha)
        {
            var cfg = _controller.Config;

            DrawCardWithHeader(sb, OtherTopCard, "社交互动", alpha, bgOpacity: 0.72f);
            DrawCheckBox(sb, AutoFriendCheckRect, "自动接受好友组队", cfg.AutoAcceptFriend, Clicks.IsHover(HitAutoFriend), alpha);
            OrnateDraw.TextLeft(sb, "挂机期间收到好友组队邀请时自动同意", At(PadX + 40, BodyY + 86, ColW - 56, 22), 11.5f, OrnateStyle.TextMuted, alpha);
            DrawCheckBox(sb, AutoGuildCheckRect, "自动接受战盟成员组队", cfg.AutoAcceptGuild, Clicks.IsHover(HitAutoGuild), alpha);
            OrnateDraw.TextLeft(sb, "挂机期间收到同战盟成员组队邀请时自动同意", At(PadX + 40, BodyY + 160, ColW - 56, 22), 11.5f, OrnateStyle.TextMuted, alpha);

            DrawCardWithHeader(sb, OtherPvpCard, "战斗保护", alpha, bgOpacity: 0.72f);
            DrawCheckBox(sb, PvpCounterCheckRect, "PVP 自动反击", cfg.PvpCounterAttack, Clicks.IsHover(HitPvpCounterAttack), alpha);
            OrnateDraw.TextLeft(sb, "挂机遭受其他玩家攻击时自动切换反击", At(RightColX + 40, BodyY + 86, ColW - 56, 22), 11.5f, OrnateStyle.TextMuted, alpha);
            DrawCheckBox(sb, DeathScreenshotCheckRect, "死亡自动记录", cfg.DeathScreenshot, Clicks.IsHover(HitDeathScreenshot), alpha);
            OrnateDraw.TextLeft(sb, "角色在挂机中阵亡时记录时间与击杀者", At(RightColX + 40, BodyY + 160, ColW - 56, 22), 11.5f, OrnateStyle.TextMuted, alpha);

            var otherExpCard = OtherExpansionCard;
            DrawCardFrame(sb, otherExpCard, alpha);
            OrnateDraw.TextLeft(sb, "扩张功能：当前没有使用中的扩张功能。",
                new Rectangle(otherExpCard.X + 16, otherExpCard.Y, otherExpCard.Width - 32, otherExpCard.Height),
                12.5f, OrnateStyle.GoldDim, alpha);
        }

        private void DrawFooter(SpriteBatch sb, float alpha)
        {
            var pixel = GraphicsManager.Instance.Pixel;
            Rectangle bar = FooterBarRect;
            if (pixel != null)
            {
                // Sleek recessed dark-obsidian footer bar with subtle gold hairline accent
                UiDrawHelper.DrawVerticalGradient(sb, bar, new Color(18, 17, 22, 232) * alpha, new Color(10, 11, 16, 242) * alpha, 6);
                UiDrawHelper.DrawBorder(sb, bar, CardBorder * (0.65f * alpha));
                sb.Draw(pixel, new Rectangle(bar.X + 1, bar.Y + 1, Math.Max(0, bar.Width - 2), 1), OrnateStyle.GoldDim * (0.35f * alpha));
            }

            DrawActionBtn(sb, ResetButtonRect, "恢复默认", ButtonKind.Subtle,
                new WidgetState(Clicks.IsHover(HitReset), Clicks.IsPressed(HitReset)), alpha);

            string charName = MuGame.Network?.GetCharacterState()?.Name ?? string.Empty;
            string classLabel = MuHelperConfig.GetClassFamilyDisplayName(_controller.ClassFamily);
            string ownerText = string.IsNullOrWhiteSpace(charName)
                ? $"当前方案 · {classLabel}"
                : $"{charName} · {classLabel}";
            OrnateDraw.TextCentered(sb, ownerText, FooterInfoRect, 12f, OrnateStyle.GoldDim, alpha);

            DrawActionBtn(sb, FooterExitButtonRect, "关闭", ButtonKind.Subtle,
                new WidgetState(Clicks.IsHover(HitFooterExit), Clicks.IsPressed(HitFooterExit)), alpha);

            DrawActionBtn(sb, SaveButtonRect, "保存设置", ButtonKind.Gold,
                new WidgetState(Clicks.IsHover(HitSave), Clicks.IsPressed(HitSave)), alpha);
        }

        // --- Sub-Panel Overlays (Skill Picker, Potion Settings, Party Settings) ---------------------

        private void DrawSubPanelOverlay(SpriteBatch sb, float alpha)
        {
            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel != null)
                sb.Draw(pixel, Frame, Color.Black * (0.62f * alpha));

            var box = SubBoxRect;
            string header = _subPanel switch
            {
                SubPanel.SkillPicker => _editingSkillSlot >= 3 ? "选择增益技能" : "选择攻击技能",
                SubPanel.PotionConfig => "药水设置",
                SubPanel.PartyConfig => "组队辅助设置",
                SubPanel.SkillCondition => _editingConditionSkill == 1 ? "激活技能 1 · 触发条件" : "激活技能 2 · 触发条件",
                _ => string.Empty
            };

            DrawCardWithHeader(sb, box, header, alpha, bgOpacity: 0.96f);

            if (_subPanel == SubPanel.SkillPicker)
                DrawSkillPickerBody(sb, box, alpha);
            else if (_subPanel == SubPanel.PotionConfig)
                DrawPotionSubBody(sb, box, alpha);
            else if (_subPanel == SubPanel.PartyConfig)
                DrawPartySubBody(sb, box, alpha);
            else if (_subPanel == SubPanel.SkillCondition)
                DrawSkillConditionSubBody(sb, box, alpha);

            DrawCompactBtn(sb, SubCloseBtnRect, _subPanel == SubPanel.SkillPicker ? "关闭" : "确定",
                Clicks.IsHover(HitSubClose), alpha);
        }

        private void DrawSkillPickerBody(SpriteBatch sb, Rectangle box, float alpha)
        {
            ushort currentId = _editingSkillSlot >= 0 ? GetSkillForSlot(_editingSkillSlot) : (ushort)0;
            int count = Math.Min(18, _pickerSkills.Count);
            string hoverName = currentId > 0 ? $"当前已选：{SkillDatabase.GetSkillName(currentId)}" : "点击下方图标分配技能";

            ushort previewId = currentId;
            if (count == 0)
            {
                OrnateDraw.TextCentered(sb, "当前角色暂无可用的已学技能",
                    new Rectangle(box.X + 16, box.Y + 60, box.Width - 32, 160), 12.5f, OrnateStyle.TextMuted, alpha);
            }
            else
            {
                for (int i = 0; i < count; i++)
                {
                    ushort id = _pickerSkills[i];
                    var cell = SubSkillCellRect(i);
                    bool hov = Clicks.IsHover(HitSubSkillBase + i);
                    bool sel = id == currentId;
                    DrawSkillSlot(sb, cell, id, hov || sel, "", alpha, highlightGold: sel);
                    if (hov)
                    {
                        previewId = id;
                        hoverName = SkillDatabase.GetSkillName(id);
                    }
                }
            }

            string desc = previewId > 0 ? Localization.Loc.SkillDescription(previewId) : string.Empty;
            OrnateDraw.TextLeft(sb, hoverName, new Rectangle(box.X + 18, box.Bottom - 84, box.Width - 36, 20), 12f, OrnateStyle.Gold, alpha, bold: true);
            if (!string.IsNullOrEmpty(desc))
            {
                if (desc.Length > 26) desc = desc[..26] + "...";
                OrnateDraw.TextLeft(sb, desc, new Rectangle(box.X + 18, box.Bottom - 64, box.Width - 36, 20), 11f, OrnateStyle.TextLight, alpha);
            }
            DrawCompactBtn(sb, SubClearSkillRect, "清空此槽位", Clicks.IsHover(HitSubClearSkill), alpha);
        }

        private void DrawPotionSubBody(SpriteBatch sb, Rectangle box, float alpha)
        {
            var cfg = _controller.Config;
            DrawCheckBox(sb, SubHpCheckRect, $"自动喝红药 ({cfg.AutoHealPercent}%)", cfg.AutoHealEnabled, Clicks.IsHover(HitSubHpCheck), alpha);
            DrawMiniBtn(sb, SubHpDecRect, "-", Clicks.IsHover(HitSubHpDec), cfg.AutoHealPercent > 10, alpha);
            DrawLevelBar(sb, SubHpBarRect, cfg.AutoHealPercent, HpBarTop, HpBarBot, alpha);
            DrawMiniBtn(sb, SubHpIncRect, "+", Clicks.IsHover(HitSubHpInc), cfg.AutoHealPercent < 90, alpha);
            OrnateDraw.TextRight(sb, $"{cfg.AutoHealPercent}%", new Rectangle(SubHpIncRect.Right + 6, SubHpIncRect.Y, 48, 30), 12.5f, OrnateStyle.Gold, alpha, bold: true);

            DrawCheckBox(sb, SubMpCheckRect, $"自动喝蓝药 ({cfg.AutoManaPercent}%)", cfg.AutoManaEnabled, Clicks.IsHover(HitSubMpCheck), alpha);
            DrawMiniBtn(sb, SubMpDecRect, "-", Clicks.IsHover(HitSubMpDec), cfg.AutoManaPercent > 10, alpha);
            DrawLevelBar(sb, SubMpBarRect, cfg.AutoManaPercent, MpBarTop, MpBarBot, alpha);
            DrawMiniBtn(sb, SubMpIncRect, "+", Clicks.IsHover(HitSubMpInc), cfg.AutoManaPercent < 90, alpha);
            OrnateDraw.TextRight(sb, $"{cfg.AutoManaPercent}%", new Rectangle(SubMpIncRect.Right + 6, SubMpIncRect.Y, 48, 30), 12.5f, OrnateStyle.Gold, alpha, bold: true);

            var fam = _controller.ClassFamily;
            if (fam == MuHelperClassFamily.FairyElf || fam == MuHelperClassFamily.Summoner)
            {
                bool isElf = fam == MuHelperClassFamily.FairyElf;
                int pct = isElf ? cfg.AutoHealSkillPercent : cfg.AutoDrainLifePercent;
                OrnateDraw.TextLeft(sb, isElf ? $"自动治疗术触发血线 ({pct}%)" : $"吸血术触发血线 ({pct}%)",
                    new Rectangle(box.X + 20, box.Y + 194, 280, 22), 12.5f, OrnateStyle.TextLight, alpha);
                DrawMiniBtn(sb, SubClassDecRect, "-", Clicks.IsHover(HitSubClassPctDec), pct > 10, alpha);
                DrawLevelBar(sb, SubClassBarRect, pct, isElf ? ElfBarTop : SumBarTop, isElf ? ElfBarBot : SumBarBot, alpha);
                DrawMiniBtn(sb, SubClassIncRect, "+", Clicks.IsHover(HitSubClassPctInc), pct < 90, alpha);
                OrnateDraw.TextRight(sb, $"{pct}%", new Rectangle(SubClassIncRect.Right + 6, SubClassIncRect.Y, 48, 30), 12.5f, OrnateStyle.Gold, alpha, bold: true);
            }
            else
            {
                OrnateDraw.TextLeft(sb, "点击彩色进度条或 +/- 调节触发阈值（10% ~ 90%）",
                    new Rectangle(box.X + 20, box.Y + 210, box.Width - 40, 24), 12f, OrnateStyle.TextMuted, alpha);
            }
        }

        private void DrawPartySubBody(SpriteBatch sb, Rectangle box, float alpha)
        {
            var cfg = _controller.Config;
            if (_controller.ClassFamily == MuHelperClassFamily.FairyElf)
            {
                DrawCheckBox(sb, SubPartyHealCheckRect, $"队友自动治疗 ({cfg.PartyHealPercent}%)", cfg.PartyAutoHealEnabled, Clicks.IsHover(HitSubPartyHealCheck), alpha);
                DrawMiniBtn(sb, SubPartyHealDecRect, "-", Clicks.IsHover(HitSubPartyHealDec), cfg.PartyHealPercent > 10, alpha);
                DrawLevelBar(sb, SubPartyHealBarRect, cfg.PartyHealPercent, HpBarTop, HpBarBot, alpha);
                DrawMiniBtn(sb, SubPartyHealIncRect, "+", Clicks.IsHover(HitSubPartyHealInc), cfg.PartyHealPercent < 90, alpha);
                OrnateDraw.TextRight(sb, $"{cfg.PartyHealPercent}%", new Rectangle(SubPartyHealIncRect.Right + 4, SubPartyHealIncRect.Y, 44, 22), 12f, OrnateStyle.Gold, alpha, bold: true);
            }
            DrawCheckBox(sb, SubPartyBuffCheckRect, "定时为队友施放增益 Buff", cfg.PartyBuffEnabled, Clicks.IsHover(HitSubPartyBuffCheck), alpha);
            OrnateDraw.TextLeft(sb, "将下方「增益技能」槽中的辅助技能定时施放给附近队友。",
                new Rectangle(box.X + 20, box.Y + 174, box.Width - 40, 24), 11.5f, OrnateStyle.TextMuted, alpha);
        }

        private void DrawSkillConditionSubBody(SpriteBatch sb, Rectangle box, float alpha)
        {
            var cfg = _controller.Config;
            int preCon = _editingConditionSkill == 1 ? cfg.SecondarySkillPreCon : cfg.TertiarySkillPreCon;
            int subCon = _editingConditionSkill == 1 ? cfg.SecondarySkillSubCon : cfg.TertiarySkillSubCon;

            OrnateDraw.TextLeft(sb, "触发目标类型（前置条件）", new Rectangle(box.X + 22, box.Y + 42, box.Width - 44, 22), 12.5f, OrnateStyle.GoldDim, alpha, bold: true);
            DrawRadio(sb, SubConPreNearbyRect, "攻击范围内的怪物", preCon == 0, Clicks.IsHover(HitSubConPreNearby), alpha);
            DrawRadio(sb, SubConPreAttackingRect, "正在攻击我的怪物", preCon == 1, Clicks.IsHover(HitSubConPreAttacking), alpha);

            OrnateDraw.TextLeft(sb, "怪物数量阈值（触发条件）", new Rectangle(box.X + 22, box.Y + 142, box.Width - 44, 22), 12.5f, OrnateStyle.GoldDim, alpha, bold: true);
            DrawRadio(sb, SubConSub2Rect, "2 只以上怪物", subCon == 0, Clicks.IsHover(HitSubConSub2), alpha);
            DrawRadio(sb, SubConSub3Rect, "3 只以上怪物", subCon == 1, Clicks.IsHover(HitSubConSub3), alpha);
            DrawRadio(sb, SubConSub4Rect, "4 只以上怪物", subCon == 2, Clicks.IsHover(HitSubConSub4), alpha);
            DrawRadio(sb, SubConSub5Rect, "5 只以上怪物", subCon == 3, Clicks.IsHover(HitSubConSub5), alpha);

            OrnateDraw.TextLeft(sb, "满足条件时自动优先施放该激活技能（与延迟互斥）。",
                new Rectangle(box.X + 18, box.Bottom - 70, box.Width - 36, 20), 11f, OrnateStyle.TextMuted, alpha);
        }

        // --- Authentic S6 Primitives (POT-cropped newui_* / MacroUI_*) ------------------------------

        private static void DrawCardFrame(SpriteBatch sb, Rectangle rect, float alpha, float bgOpacity = 0.68f)
        {
            S6ClassicFrame.DrawTableBox(sb, rect, alpha, fillDarkness: bgOpacity);
        }

        private static void DrawCardWithHeader(SpriteBatch sb, Rectangle rect, string title, float alpha, float bgOpacity = 0.88f)
        {
            S6ClassicFrame.DrawTableBox(sb, rect, alpha, fillDarkness: bgOpacity);
            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel != null)
            {
                var header = new Rectangle(rect.X + 4, rect.Y + 4, Math.Max(1, rect.Width - 8), 24);
                UiDrawHelper.DrawVerticalGradient(sb, header, new Color(46, 48, 54) * (0.92f * alpha), new Color(20, 22, 26) * (0.94f * alpha), 6);
                sb.Draw(pixel, new Rectangle(rect.X + 4, rect.Y + 28, Math.Max(1, rect.Width - 8), 1), new Color(138, 134, 126) * (0.65f * alpha));
            }
            OrnateDraw.TextCentered(sb, title, new Rectangle(rect.X + 8, rect.Y + 3, rect.Width - 16, 25), 12f, Color.White, alpha, bold: true);
        }

        private static void DrawSkillSlot(SpriteBatch sb, Rectangle rect, ushort skillId, bool hover, string emptyLabel, float alpha, bool highlightGold = false)
        {
            S6ClassicFrame.DrawTableBox(sb, rect, alpha, fillDarkness: 0.86f);
            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel != null && (highlightGold || hover))
            {
                Color border = highlightGold ? OrnateStyle.Gold : CardHighlight;
                UiDrawHelper.DrawBorder(sb, rect, border * alpha, highlightGold ? 2 : 1);
            }

            bool drewIcon = false;
            if (skillId > 0)
            {
                var def = SkillDatabase.GetSkillDefinition(skillId);
                if (SkillIconAtlas.TryResolve(skillId, def, out var frame))
                {
                    var tex = SkillIconRenderer.GetIconTexture(frame.TexturePath, false, out Color tint);
                    if (tex != null)
                    {
                        var inner = new Rectangle(rect.X + 4, rect.Y + 4, Math.Max(1, rect.Width - 8), Math.Max(1, rect.Height - 8));
                        sb.Draw(tex, inner, frame.SourceRectangle, tint * alpha);
                        drewIcon = true;
                    }
                }
            }

            if (!drewIcon && !string.IsNullOrEmpty(emptyLabel))
            {
                OrnateDraw.TextCentered(sb, emptyLabel, rect, 10.5f, OrnateStyle.TextMuted, alpha);
            }
        }

        private static void DrawCheckBox(SpriteBatch sb, Rectangle rect, string label, bool isChecked, bool hover, float alpha)
        {
            var box = new Rectangle(rect.X, rect.Center.Y - 9, 18, 18);
            S6ClassicFrame.DrawCheckBoxIcon(sb, box, isChecked, hover, alpha);
            OrnateDraw.TextLeft(sb, label, new Rectangle(box.Right + 7, rect.Y, Math.Max(10, rect.Width - 25), rect.Height),
                12.5f, hover ? OrnateStyle.Gold : Color.White, alpha);
        }

        private static void DrawRadio(SpriteBatch sb, Rectangle rect, string label, bool selected, bool hover, float alpha)
        {
            var pixel = GraphicsManager.Instance.Pixel;
            var box = new Rectangle(rect.X, rect.Center.Y - 7, 14, 14);
            if (pixel != null)
            {
                sb.Draw(pixel, box, WellBg * alpha);
                UiDrawHelper.DrawBorder(sb, box, (selected || hover ? OrnateStyle.Gold : CardBorder) * alpha);
                if (selected)
                    sb.Draw(pixel, new Rectangle(box.X + 3, box.Y + 3, 8, 8), StatusGreen * alpha);
            }
            OrnateDraw.TextLeft(sb, label, new Rectangle(box.Right + 7, rect.Y, rect.Width - 21, rect.Height),
                12.5f, selected ? OrnateStyle.Gold : hover ? Color.White : OrnateStyle.TextMuted, alpha);
        }

        private static void DrawRangeSegments(SpriteBatch sb, Rectangle rect, int value, int max, float alpha)
        {
            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null) return;
            int gap = 2;
            int segW = (rect.Width - gap * (max - 1)) / max;
            for (int i = 0; i < max; i++)
            {
                var seg = new Rectangle(rect.X + i * (segW + gap), rect.Y, segW, rect.Height);
                bool lit = i < value;
                if (lit)
                    UiDrawHelper.DrawVerticalGradient(sb, seg, new Color(238, 192, 92) * alpha, new Color(148, 96, 28) * alpha, 4);
                else
                    sb.Draw(pixel, seg, new Color(22, 24, 30) * alpha);
                UiDrawHelper.DrawBorder(sb, seg, (lit ? OrnateStyle.GoldDim : CardBorder * 0.45f) * alpha);
            }
        }

        private static void DrawLevelBar(SpriteBatch sb, Rectangle rect, int percent, Color top, Color bot, float alpha)
        {
            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null) return;
            sb.Draw(pixel, rect, new Color(14, 14, 18) * alpha);
            int fillW = (int)MathF.Round((rect.Width - 2) * MathHelper.Clamp(percent / 100f, 0f, 1f));
            if (fillW > 0)
            {
                var fill = new Rectangle(rect.X + 1, rect.Y + 1, fillW, rect.Height - 2);
                UiDrawHelper.DrawVerticalGradient(sb, fill, top * alpha, bot * alpha, 6);
                sb.Draw(pixel, new Rectangle(fill.X, fill.Y, fill.Width, 1), Color.White * (0.28f * alpha));
            }
            UiDrawHelper.DrawBorder(sb, rect, CardBorder * (0.85f * alpha));
        }

        private static void DrawValueWell(SpriteBatch sb, Rectangle rect, string text, float alpha)
        {
            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel != null)
            {
                sb.Draw(pixel, rect, new Color(11, 12, 16, 232) * alpha);
                sb.Draw(pixel, new Rectangle(rect.X + 1, rect.Y + 1, Math.Max(0, rect.Width - 2), 2), Color.Black * (0.35f * alpha));
                UiDrawHelper.DrawBorder(sb, rect, new Color(138, 112, 66) * (0.85f * alpha));
            }
            OrnateDraw.TextCentered(sb, text, rect, 12.5f, OrnateStyle.Gold, alpha, bold: true);
        }

        private static void DrawMiniBtn(SpriteBatch sb, Rectangle rect, string glyph, bool hover, bool enabled, float alpha)
        {
            Texture2D tex = glyph == "+" ? S6ClassicFrame.BtnPlus : S6ClassicFrame.BtnMinus;
            if (tex != null && !tex.IsDisposed)
            {
                S6ClassicFrame.DrawSmallIconButton(sb, tex, rect, hover, false, disabled: !enabled, alpha: alpha);
                return;
            }

            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel != null)
            {
                sb.Draw(pixel, rect, (hover && enabled ? WellHover : new Color(24, 24, 30)) * alpha);
                UiDrawHelper.DrawBorder(sb, rect, (hover && enabled ? OrnateStyle.Gold : CardBorder * 0.7f) * alpha);
            }
            OrnateDraw.TextCentered(sb, glyph, rect, 13f, !enabled ? OrnateStyle.TextDisabled : hover ? Color.White : OrnateStyle.Gold, alpha, bold: true);
        }

        private static void DrawCompactBtn(SpriteBatch sb, Rectangle rect, string label, bool hover, float alpha)
        {
            S6ClassicFrame.DrawThreeFramePillButton(sb, rect, label, hovered: hover, pressed: false,
                selected: false, disabled: false, fontSize: 11.5f, alpha: alpha, useSmall: true);
        }

        private static void DrawPresetChip(SpriteBatch sb, Rectangle rect, string label, bool selected, bool hover, float alpha)
        {
            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel != null)
            {
                if (selected)
                    UiDrawHelper.DrawVerticalGradient(sb, rect, new Color(116, 78, 28) * alpha, new Color(64, 42, 16) * alpha, 6);
                else
                    sb.Draw(pixel, rect, (hover ? WellHover : WellBg) * alpha);
                UiDrawHelper.DrawBorder(sb, rect, (selected || hover ? OrnateStyle.Gold : CardBorder * 0.65f) * alpha);
            }
            OrnateDraw.TextCentered(sb, label, rect, 11f, selected ? OrnateStyle.Gold : hover ? Color.White : OrnateStyle.TextLight, alpha, bold: selected);
        }

        private enum ButtonKind { Subtle, Gold, Emerald, Crimson }

        private static void DrawActionBtn(SpriteBatch sb, Rectangle rect, string label, ButtonKind kind, WidgetState state, float alpha)
        {
            if (state.Pressed) rect.Y += 1;
            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel != null)
            {
                Color top, bot, border;
                switch (kind)
                {
                    case ButtonKind.Emerald:
                        top = state.Hover ? new Color(54, 142, 88) : new Color(38, 112, 68);
                        bot = state.Hover ? new Color(28, 84, 52) : new Color(20, 64, 40);
                        border = state.Hover ? StatusGreen : new Color(82, 174, 114);
                        break;
                    case ButtonKind.Crimson:
                        top = state.Hover ? new Color(172, 46, 40) : new Color(138, 34, 30);
                        bot = state.Hover ? new Color(108, 24, 22) : new Color(82, 18, 18);
                        border = state.Hover ? OrnateStyle.Gold : new Color(196, 98, 72);
                        break;
                    case ButtonKind.Gold:
                        top = state.Hover ? new Color(172, 124, 46) : new Color(134, 94, 34);
                        bot = state.Hover ? new Color(102, 68, 22) : new Color(76, 50, 18);
                        border = state.Hover ? new Color(255, 224, 142) : OrnateStyle.Gold;
                        break;
                    default:
                        top = state.Hover ? new Color(56, 48, 38) : new Color(36, 32, 28);
                        bot = state.Hover ? new Color(34, 28, 22) : new Color(22, 20, 18);
                        border = state.Hover ? OrnateStyle.GoldDim : CardBorder * 0.8f;
                        break;
                }
                sb.Draw(pixel, new Rectangle(rect.X + 1, rect.Y + 2, rect.Width, rect.Height), Color.Black * (0.4f * alpha));
                UiDrawHelper.DrawVerticalGradient(sb, rect, top * alpha, bot * alpha, 8);
                UiDrawHelper.DrawBorder(sb, rect, border * alpha);
                sb.Draw(pixel, new Rectangle(rect.X + 1, rect.Y + 1, rect.Width - 2, 1), Color.White * (0.2f * alpha));
            }
            OrnateDraw.TextCentered(sb, label, rect, 12.5f, state.Hover ? Color.White : OrnateStyle.Gold, alpha, bold: true);
        }
    }
}
