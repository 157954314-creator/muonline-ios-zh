using System;
using System.Threading.Tasks;
using Client.Main.Controllers;
using Client.Main.Core.Client;
using Client.Main.Core.Utilities;
using Client.Main.Controls.UI;
using Client.Main.Controls.UI.Common;
using Client.Main.Controls.UI.Game.Inventory;
using Client.Main.Controls.UI.Game.Common;
using Client.Main.Controls.UI.Ornate;
using Client.Main.Helpers;
using Client.Main.Models;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using MUnique.OpenMU.Network.Packets;

namespace Client.Main.Controls.UI.Game
{
    /// <summary>
    /// Devil Square entry window ("恶魔广场").
    /// Authentic Season 6 5-piece carved granite frame + 6-line greeting + live opening countdown +
    /// 7 wide stone level buttons + bottom-left stone close button.
    /// </summary>
    public sealed class DevilSquareEnterControl : UIControl
    {
        private const int ENTRY_COUNT = 7;
        private const int WINDOW_WIDTH = 288;
        private const int WINDOW_HEIGHT = 552;
        private const int HEADER_DRAG_HEIGHT = 48;
        private const int BUTTON_X = 16;
        private const int BUTTON_WIDTH = WINDOW_WIDTH - BUTTON_X * 2; // 256
        private const int BUTTON_HEIGHT = 36;
        private const int BUTTON_GAP = 5;
        private const int BUTTON_LIST_TOP = 198;

        private static readonly (int Min, int Max)[] NormalLevelRanges =
        {
            (15, 130),
            (131, 180),
            (181, 230),
            (231, 280),
            (281, 330),
            (331, 400),
            (0, 0)
        };

        private static readonly (int Min, int Max)[] SpecialLevelRanges =
        {
            (10, 110),
            (111, 160),
            (161, 210),
            (211, 260),
            (261, 310),
            (311, 400),
            (0, 0)
        };

        private static readonly string[] GreetingLinesZh =
        {
            "您获得证实自身力量的机会。",
            "到现在为止，",
            "还没有人类进入这个地方。",
            "最好不要相信你所看到的，",
            "因为只有自身的力量，",
            "才可以拯救自己..."
        };

        private static readonly string[] GreetingLinesEn =
        {
            "You have earned the chance to prove",
            "your own strength. Until now,",
            "no human has entered this place.",
            "Do not trust what you see here,",
            "for only your own power",
            "can save you..."
        };

        private static DevilSquareEnterControl _instance;

        private Rectangle _headerRect;
        private Rectangle _topCloseButtonRect;
        private Rectangle _bottomCloseButtonRect;
        private readonly Rectangle[] _entryRowRects = new Rectangle[ENTRY_COUNT];
        private readonly string[] _entryButtonTexts = new string[ENTRY_COUNT];

        private int _activeIndex;
        private int _hoveredIndex = -1;
        private int _pressedIndex = -1;
        private bool _topCloseHovered;
        private bool _topClosePressed;
        private bool _bottomCloseHovered;
        private bool _bottomClosePressed;
        private bool _mouseCaptured;
        private bool _isDragging;
        private Point _dragOffset;

        private CharacterState _characterState;
        private bool _hasMatchingInvitation;
        private bool _hasAnyInvitation;
        private byte _matchingInvitationSlot = 0xFF;
        private byte _expectedInvitationLevel;
        private byte _foundInvitationLevel;
        private bool _useSpecialLevels;
        private int _remainingMinutes = -1; // -1 = pending/unknown, 0 = open now, >0 = minutes left, -2 = unscheduled

        private DevilSquareEnterControl()
        {
            ControlSize = new Point(WINDOW_WIDTH, WINDOW_HEIGHT);
            ViewSize = ControlSize;
            AutoViewSize = false;
            Interactive = true;
            Visible = false;
            Align = ControlAlign.HorizontalCenter | ControlAlign.VerticalCenter;
            Margin = new Margin { Bottom = 48 };

            BuildLayoutMetrics();
            EnsureCharacterState();
        }

        public override bool NonDisposable => true;

        public static DevilSquareEnterControl Instance => _instance ??= new DevilSquareEnterControl();

        public override async Task Load()
        {
            await base.Load();
            await S6ClassicFrame.EnsureLoadedAsync();
        }

        public override void Update(GameTime gameTime)
        {
            if (!Visible) return;
            base.Update(gameTime);

            if (MuGame.Instance.Keyboard.IsKeyDown(Keys.Escape) &&
                MuGame.Instance.PrevKeyboard.IsKeyUp(Keys.Escape))
            {
                CloseWindow();
                return;
            }

            Point mousePos = MuGame.Instance.UiMouseState.Position;
            UpdateHoverStates(mousePos);
            HandleWindowDrag(mousePos);
            HandleInput(mousePos);

            if (DisplayRectangle.Contains(mousePos) &&
                (MuGame.Instance.UiMouseState.LeftButton == ButtonState.Pressed ||
                 MuGame.Instance.PrevUiMouseState.LeftButton == ButtonState.Pressed))
            {
                Scene?.SetMouseInputConsumed();
            }
            else if (_mouseCaptured && MuGame.Instance.UiMouseState.LeftButton == ButtonState.Pressed)
            {
                Scene?.SetMouseInputConsumed();
            }
        }

        public override void Draw(GameTime gameTime)
        {
            if (!Visible || Status != GameControlStatus.Ready) return;

            var sb = GraphicsManager.Instance.Sprite;
            using var scope = new SpriteBatchScope(
                sb,
                SpriteSortMode.Deferred,
                BlendState.AlphaBlend,
                GraphicsManager.GetQualityLinearSamplerState(),
                transform: UiScaler.SpriteTransform);

            Rectangle windowRect = DisplayRectangle;
            string title = Localization.Loc.IsChinese ? "恶魔广场" : "Devil Square";
            S6ClassicFrame.DrawWindowFrame(sb, windowRect, title, Alpha, titleFontSize: 14.5f);
            S6ClassicFrame.DrawBuiltInCloseHover(sb, windowRect, _topCloseHovered, Alpha);

            DrawGreetingAndCountdown(sb, windowRect);
            DrawEntryButtons(sb);
            DrawBottomBar(sb, windowRect);
        }

        public override void Dispose()
        {
            base.Dispose();
            if (_characterState != null)
            {
                _characterState.InventoryChanged -= OnInventoryChanged;
                _characterState.MiniGameOpeningStateReceived -= OnMiniGameOpeningStateReceived;
            }
        }

        public void ShowWindow()
        {
            EnsureCharacterState();
            RefreshEntryOptions();
            _remainingMinutes = -1;
            Visible = true;
            BringToFront();
            SendCloseNpcRequest();

            // Request live remaining minutes until Devil Square opens (0x91, type=1)
            var svc = MuGame.Network?.GetCharacterService();
            if (svc != null)
            {
                _ = svc.SendMiniGameOpeningStateRequestAsync(1, (byte)(_activeIndex + 1));
            }
        }

        public void CloseWindow()
        {
            Visible = false;
            _mouseCaptured = false;
            _isDragging = false;
            _pressedIndex = -1;
            _topClosePressed = false;
            _bottomClosePressed = false;
            SendCloseNpcRequest();
        }

        // ───────────────────────── Layout & Rendering ─────────────────────────

        private void BuildLayoutMetrics()
        {
            var localFrame = new Rectangle(0, 0, ControlSize.X, ControlSize.Y);
            _headerRect = new Rectangle(0, 0, ControlSize.X, HEADER_DRAG_HEIGHT);
            _topCloseButtonRect = S6ClassicFrame.GetBuiltInCloseRect(localFrame);
            _bottomCloseButtonRect = new Rectangle(20, ControlSize.Y - 58, 44, 36);

            for (int i = 0; i < ENTRY_COUNT; i++)
            {
                int rowY = BUTTON_LIST_TOP + i * (BUTTON_HEIGHT + BUTTON_GAP);
                _entryRowRects[i] = new Rectangle(BUTTON_X, rowY, BUTTON_WIDTH, BUTTON_HEIGHT);
            }
        }

        private void DrawGreetingAndCountdown(SpriteBatch sb, Rectangle windowRect)
        {
            string[] lines = Localization.Loc.IsChinese ? GreetingLinesZh : GreetingLinesEn;
            Color greetingCol = new Color(238, 240, 244);

            const int startY = 56;
            const int lineStep = 18;
            for (int i = 0; i < lines.Length; i++)
            {
                var lineRect = new Rectangle(windowRect.X + 14, windowRect.Y + startY + i * lineStep, windowRect.Width - 28, 18);
                OrnateDraw.TextCentered(sb, lines[i], lineRect, 12.2f, greetingCol, Alpha);
            }

            string countdownText;
            Color countdownColor;
            if (_remainingMinutes > 0)
            {
                countdownText = Localization.Loc.IsChinese
                    ? $"距离入场开放还有 {_remainingMinutes} 分钟"
                    : $"Opens in {_remainingMinutes} min";
                countdownColor = new Color(255, 198, 56);
            }
            else if (_remainingMinutes == 0)
            {
                countdownText = Localization.Loc.IsChinese
                    ? "恶魔广场入场开放中！"
                    : "Devil Square is open now!";
                countdownColor = new Color(132, 238, 122);
            }
            else if (_remainingMinutes == -2)
            {
                countdownText = Localization.Loc.IsChinese
                    ? "当前暂无开放计划"
                    : "Not scheduled";
                countdownColor = new Color(180, 182, 188);
            }
            else
            {
                countdownText = _hasMatchingInvitation
                    ? (Localization.Loc.IsChinese ? $"恶魔广场通行证 +{_expectedInvitationLevel} 已就绪" : $"Invitation +{_expectedInvitationLevel} Ready")
                    : (Localization.Loc.IsChinese ? $"需要恶魔广场通行证 +{_expectedInvitationLevel}" : $"Requires Invitation +{_expectedInvitationLevel}");
                countdownColor = new Color(255, 198, 56);
            }

            var countdownRect = new Rectangle(windowRect.X + 16, windowRect.Y + 168, windowRect.Width - 32, 24);
            OrnateDraw.TextCentered(sb, countdownText, countdownRect, 13.5f, countdownColor, Alpha, bold: true);
        }

        private void DrawEntryButtons(SpriteBatch sb)
        {
            for (int i = 0; i < ENTRY_COUNT; i++)
            {
                bool isActive = i == _activeIndex;
                bool isHovered = isActive && i == _hoveredIndex;
                bool isPressed = isActive && i == _pressedIndex;
                Rectangle rowRect = Translate(_entryRowRects[i]);

                // Draw S6 authentic wide carved stone button (newui_btn_empty_big.tga)
                S6ClassicFrame.DrawBigPillButton(
                    sb,
                    rowRect,
                    text: null,
                    hovered: isHovered,
                    pressed: isPressed,
                    disabled: !isActive,
                    fontSize: 13.5f,
                    alpha: Alpha);

                // Match original S6 typography: eligible tier is bright pure white bold; ineligible tiers are muted gray
                string label = _entryButtonTexts[i] ?? string.Empty;
                Color textColor = isActive
                    ? (isHovered ? new Color(255, 244, 192) : Color.White)
                    : new Color(162, 165, 172);
                Rectangle textRect = isPressed
                    ? new Rectangle(rowRect.X, rowRect.Y + 1, rowRect.Width, rowRect.Height)
                    : rowRect;

                OrnateDraw.TextCentered(sb, label, textRect, 13.5f, textColor, Alpha, bold: isActive);
            }
        }

        private void DrawBottomBar(SpriteBatch sb, Rectangle windowRect)
        {
            Rectangle exitRect = Translate(_bottomCloseButtonRect);
            S6ClassicFrame.DrawSquareActionButton(
                sb,
                S6ClassicFrame.BtnExit,
                exitRect,
                _bottomCloseHovered,
                _bottomClosePressed,
                disabled: false,
                alpha: Alpha);

            // Subtle invitation status indicator on the bottom-right so players know ticket status at a glance
            string ticketHint;
            Color hintColor;
            if (_hasMatchingInvitation)
            {
                ticketHint = Localization.Loc.IsChinese
                    ? $"通行证 +{_expectedInvitationLevel} 已就绪"
                    : $"Invitation +{_expectedInvitationLevel} Ready";
                hintColor = new Color(138, 224, 132);
            }
            else if (_hasAnyInvitation)
            {
                ticketHint = Localization.Loc.IsChinese
                    ? $"需 +{_expectedInvitationLevel} 通行证 (现有 +{_foundInvitationLevel})"
                    : $"Need +{_expectedInvitationLevel} (Have +{_foundInvitationLevel})";
                hintColor = new Color(246, 192, 92);
            }
            else
            {
                ticketHint = Localization.Loc.IsChinese
                    ? $"需携带通行证 +{_expectedInvitationLevel}"
                    : $"Need Invitation +{_expectedInvitationLevel}";
                hintColor = new Color(196, 162, 136);
            }

            var hintRect = new Rectangle(exitRect.Right + 10, exitRect.Y, windowRect.Right - exitRect.Right - 28, exitRect.Height);
            OrnateDraw.TextCentered(sb, ticketHint, hintRect, 12f, hintColor, Alpha);
        }

        // ───────────────────────── Interaction ─────────────────────────

        private void UpdateHoverStates(Point mousePos)
        {
            _topCloseHovered = Translate(_topCloseButtonRect).Contains(mousePos);
            _bottomCloseHovered = Translate(_bottomCloseButtonRect).Contains(mousePos);
            _hoveredIndex = -1;

            for (int i = 0; i < ENTRY_COUNT; i++)
            {
                if (Translate(_entryRowRects[i]).Contains(mousePos))
                {
                    _hoveredIndex = i;
                    break;
                }
            }
        }

        private void HandleInput(Point mousePos)
        {
            bool leftJustPressed = MuGame.Instance.UiMouseState.LeftButton == ButtonState.Pressed &&
                                   MuGame.Instance.PrevUiMouseState.LeftButton == ButtonState.Released;
            bool leftJustReleased = MuGame.Instance.UiMouseState.LeftButton == ButtonState.Released &&
                                    MuGame.Instance.PrevUiMouseState.LeftButton == ButtonState.Pressed;

            if (leftJustPressed)
            {
                if (_topCloseHovered)
                {
                    _topClosePressed = true;
                    _mouseCaptured = true;
                    return;
                }

                if (_bottomCloseHovered)
                {
                    _bottomClosePressed = true;
                    _mouseCaptured = true;
                    return;
                }

                if (_hoveredIndex != -1)
                {
                    _pressedIndex = _hoveredIndex;
                    _mouseCaptured = true;
                    return;
                }
            }

            if (leftJustReleased)
            {
                if (_topClosePressed)
                {
                    _topClosePressed = false;
                    if (_topCloseHovered)
                    {
                        CloseWindow();
                    }
                    _mouseCaptured = false;
                    return;
                }

                if (_bottomClosePressed)
                {
                    _bottomClosePressed = false;
                    if (_bottomCloseHovered)
                    {
                        CloseWindow();
                    }
                    _mouseCaptured = false;
                    return;
                }

                if (_pressedIndex != -1)
                {
                    int clickedIndex = _pressedIndex;
                    _pressedIndex = -1;
                    if (clickedIndex == _hoveredIndex)
                    {
                        HandleEntryClick(clickedIndex);
                    }
                    _mouseCaptured = false;
                }
            }
        }

        private void HandleWindowDrag(Point mousePos)
        {
            bool leftJustPressed = MuGame.Instance.UiMouseState.LeftButton == ButtonState.Pressed &&
                                   MuGame.Instance.PrevUiMouseState.LeftButton == ButtonState.Released;

            if (leftJustPressed && Translate(_headerRect).Contains(mousePos) && !_topCloseHovered)
            {
                _isDragging = true;
                _dragOffset = new Point(mousePos.X - X, mousePos.Y - Y);
                _mouseCaptured = true;
            }

            if (_isDragging)
            {
                if (MuGame.Instance.UiMouseState.LeftButton == ButtonState.Pressed)
                {
                    X = mousePos.X - _dragOffset.X;
                    Y = mousePos.Y - _dragOffset.Y;
                }
                else
                {
                    _isDragging = false;
                    _mouseCaptured = false;
                }
            }
        }

        private void HandleEntryClick(int index)
        {
            if (index != _activeIndex)
            {
                return;
            }

            var svc = MuGame.Network?.GetCharacterService();
            if (svc != null)
            {
                _ = svc.SendDevilSquareEnterRequestAsync((byte)_activeIndex, _hasMatchingInvitation ? _matchingInvitationSlot : (byte)0xFF);
            }

            CloseWindow();
        }

        // ───────────────────────── Data/State ─────────────────────────

        private void EnsureCharacterState()
        {
            if (_characterState != null) return;

            _characterState = MuGame.Network?.GetCharacterState();
            if (_characterState == null) return;

            _characterState.InventoryChanged += OnInventoryChanged;
            _characterState.MiniGameOpeningStateReceived += OnMiniGameOpeningStateReceived;
        }

        private void OnInventoryChanged()
        {
            MuGame.ScheduleOnMainThread(RefreshEntryOptions);
        }

        private void OnMiniGameOpeningStateReceived(byte type, int minutes, byte users)
        {
            if (type != 1) // 1 = Devil Square
                return;

            _remainingMinutes = (minutes == 0xFFFF || minutes == 0xFF) ? -2 : minutes;
        }

        private void RefreshEntryOptions()
        {
            if (_characterState == null)
            {
                _activeIndex = 0;
                return;
            }

            _useSpecialLevels = IsSpecialClass(_characterState.Class);
            _activeIndex = ComputeActiveIndex();
            _expectedInvitationLevel = (byte)(_activeIndex + 1);

            var ranges = _useSpecialLevels ? SpecialLevelRanges : NormalLevelRanges;
            for (int i = 0; i < ENTRY_COUNT; i++)
            {
                if (i == ENTRY_COUNT - 1)
                {
                    _entryButtonTexts[i] = Localization.Loc.IsChinese
                        ? $"第 {i + 1}广场(大师等级)"
                        : $"Devil Square {i + 1} (Master)";
                }
                else
                {
                    _entryButtonTexts[i] = Localization.Loc.IsChinese
                        ? $"第 {i + 1}广场({ranges[i].Min}-{ranges[i].Max}等级)"
                        : $"Devil Square {i + 1} ({ranges[i].Min}-{ranges[i].Max})";
                }
            }

            RefreshInvitationStatus();
        }

        private void RefreshInvitationStatus()
        {
            _hasMatchingInvitation = false;
            _hasAnyInvitation = false;
            _matchingInvitationSlot = 0xFF;
            _foundInvitationLevel = 0;

            if (_characterState == null) return;

            foreach (var item in _characterState.GetInventoryItems())
            {
                if (item.Key < InventoryControl.InventorySlotOffsetConstant)
                    continue;

                var data = item.Value;
                if (data == null || data.Length == 0)
                    continue;

                // Devil's Invitation (14, 19)
                if (ItemDatabase.GetItemDefinition(data) is not { Group: 14, Id: 19 })
                    continue;

                _hasAnyInvitation = true;
                var details = ItemDatabase.ParseItemDetails(data);
                _foundInvitationLevel = (byte)details.Level;

                if (details.Level == _expectedInvitationLevel || details.Level == 0)
                {
                    _hasMatchingInvitation = true;
                    _matchingInvitationSlot = item.Key;
                    break;
                }
            }
        }

        private static bool IsSpecialClass(CharacterClassNumber characterClass) => characterClass switch
        {
            CharacterClassNumber.MagicGladiator => true,
            CharacterClassNumber.DuelMaster => true,
            CharacterClassNumber.DarkLord => true,
            CharacterClassNumber.LordEmperor => true,
            CharacterClassNumber.RageFighter => true,
            CharacterClassNumber.FistMaster => true,
            _ => false
        };

        private static bool IsMasterClass(CharacterClassNumber characterClass) => characterClass switch
        {
            CharacterClassNumber.GrandMaster => true,
            CharacterClassNumber.BladeMaster => true,
            CharacterClassNumber.HighElf => true,
            CharacterClassNumber.DuelMaster => true,
            CharacterClassNumber.LordEmperor => true,
            CharacterClassNumber.DimensionMaster => true,
            CharacterClassNumber.FistMaster => true,
            _ => false
        };

        private int ComputeActiveIndex()
        {
            if (_characterState == null)
                return 0;

            if (_characterState.MasterLevel > 0 || IsMasterClass(_characterState.Class))
                return ENTRY_COUNT - 1;

            int level = _characterState.Level;
            var ranges = _useSpecialLevels ? SpecialLevelRanges : NormalLevelRanges;

            for (int i = 0; i < ENTRY_COUNT - 1; i++)
            {
                if (level >= ranges[i].Min && level <= ranges[i].Max)
                    return i;
            }

            return 0;
        }

        private void SendCloseNpcRequest()
        {
            var svc = MuGame.Network?.GetCharacterService();
            if (svc != null)
            {
                _ = svc.SendCloseNpcRequestAsync();
            }
        }

        private Rectangle Translate(Rectangle rect)
            => new(DisplayRectangle.X + rect.X, DisplayRectangle.Y + rect.Y, rect.Width, rect.Height);
    }
}
