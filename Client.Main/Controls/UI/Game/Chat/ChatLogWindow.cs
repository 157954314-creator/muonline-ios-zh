using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Client.Main.Content;
using Client.Main.Controllers;
using Client.Main.Controls.UI.Common;
using Client.Main.Controls.UI.Game.Common;
using Client.Main.Models;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace Client.Main.Controls.UI
{
    public class ChatLogWindow : UIControl, IUiTexturePreloadable
    {
        public const int CHATLOG_WIDTH = 281;
        private const int MAX_TOTAL_MESSAGES = 200;
        private const int MAX_MESSAGES_PER_TYPE = 200;
        private const int DEFAULT_SHOWING_LINES = 6;
        private const int MIN_SHOWING_LINES = 3;
        private const int MAX_SHOWING_LINES = 15;
        private const int FONT_LEADING = 4;
        private const int WND_TOP_BOTTOM_EDGE = 2;
        private const int WND_LEFT_RIGHT_EDGE = 4;
        private const int RESIZING_BTN_HEIGHT = 10;
        private const int SCROLL_BAR_WIDTH = 7;
        private const int SCROLL_BTN_WIDTH = 15;
        private const int SCROLL_BTN_HEIGHT = 30;
        private const float DEFAULT_BACK_ALPHA = 0.6f;
        private const int SCROLL_WHEEL_STEP = 120; // standard mouse wheel delta
        private const float LINE_HEIGHT_FALLBACK = 15f;
        private readonly int _classicWidth;

        private bool IsSeason6 => !ChatUiTheme.UseModernLayout;

        // --- UI Textures ---
        private Texture2D _texScrollTop;
        private Texture2D _texScrollMiddle;
        private Texture2D _texScrollBottom;
        private Texture2D _texScrollThumb; // SCROLLBAR_ON
        private Texture2D _texResizeHandle; // DRAG_BTN
        private static readonly string[] s_chatLogTexturePaths =
        {
            "Interface/newui_scrollbar_up.tga",
            "Interface/newui_scrollbar_m.tga",
            "Interface/newui_scrollbar_down.tga",
            "Interface/newui_scroll_on.tga",
            "Interface/newui_scrollbar_stretch.jpg"
        };

        // --- State ---
        private readonly Dictionary<MessageType, List<ChatMessage>> _messages;
        // private readonly List<string> _filters; // Omitted filters for now
        private SpriteFont _font;
        private SpriteFont _fontBold;
        private float _fontScale = 0.72f; // Crisp scale using 14pt SmallFont

        private int _showingLines;
        private int _scrollOffset; // Number of lines scrolled UP from the bottom (0 = at bottom)
        private MessageType _currentViewType;
        private float _backgroundAlpha;
        private int _hoveredMessageGlobalIndex = -1; // Index in _messages[_currentViewType]
        private bool _isDraggingScrollbar = false;
        private bool _isDraggingResize = false;
        private bool _isDraggingContent = false;
        private float _dragStartOffsetY;
        private float _contentDragLastY;
        private float _contentDragAccumY;
        private int _mobileExpandedLines = 10;

        private Rectangle _scrollBarArea;
        private Rectangle _scrollThumbArea;
        private Rectangle _resizeHandleArea;
        private Rectangle _pageUpArea;
        private Rectangle _pageDownArea;
        private bool _pageUpHovered;
        private bool _pageDownHovered;
        private float _lineHeight; // Calculated line height from the font

        // --- Public Properties ---
        public int Width { get; private set; }
        public MessageType CurrentViewType => _currentViewType;
        public int NumberOfShowingLines => _showingLines;
        private bool _showFrame; // Internal state for frame visibility
        private bool _isSysMsgVisible = true; // Internal state for system messages
        private bool _isChatLogVisible = true; // Internal state for chat log messages
        private double _elapsedSeconds;
        private double _lastActivitySeconds = -100;
        private static bool IsMobile => OperatingSystem.IsAndroid() || OperatingSystem.IsIOS();
        public bool IsFrameVisible => _showFrame; // Read-only public accessor
        public bool IsSysMsgVisible => _isSysMsgVisible; // Read-only public accessor
        public bool IsChatLogVisible => _isChatLogVisible; // Read-only public accessor

        // --- Constructor ---
        public ChatLogWindow(int width = CHATLOG_WIDTH)
        {
            _classicWidth = width;
            Width = width;
            _messages = new Dictionary<MessageType, List<ChatMessage>>();
            // _filters = new List<string>(); // Omitted filters

            // Initialize lists for all message types
            foreach (MessageType type in Enum.GetValues(typeof(MessageType)))
            {
                if (type != MessageType.Unknown)
                {
                    _messages[type] = new List<ChatMessage>();
                }
            }

            _showingLines = IsMobile ? 3 : DEFAULT_SHOWING_LINES;
            _scrollOffset = 0;
            _currentViewType = MessageType.All;
            _showFrame = false;
            _backgroundAlpha = IsMobile ? 0.40f : DEFAULT_BACK_ALPHA;
            // Classic (and mobile overlay) is click-through until its frame is explicitly opened.
            Interactive = !IsSeason6 && !IsMobile;

            UpdateLayout(); // Initial layout calculation
        }

        protected override void OnThemeChanged(UiThemeChangedEventArgs e)
        {
            base.OnThemeChanged(e);
            UpdateLayout();
            Interactive = _showFrame || (!IsSeason6 && !IsMobile);
        }

        protected override void OnScreenSizeChanged()
        {
            base.OnScreenSizeChanged();
            UpdateLayout();
        }

        public void RefreshMobileLayout()
        {
            UpdateLayout();
        }

        public IEnumerable<string> GetPreloadTexturePaths() => s_chatLogTexturePaths;

        // --- Loading Resources ---
        public override async Task Load()
        {
            _font = GraphicsManager.Instance.SmallFont ?? GraphicsManager.Instance.Font;
            _fontBold = _font;

            CalculateLineHeight();

            try
            {
                TextureLoader tl = TextureLoader.Instance;

                _texScrollTop = await tl.PrepareAndGetTexture("Interface/newui_scrollbar_up.tga") ?? GraphicsManager.Instance.Pixel;
                _texScrollMiddle = await tl.PrepareAndGetTexture("Interface/newui_scrollbar_m.tga") ?? GraphicsManager.Instance.Pixel;
                _texScrollBottom = await tl.PrepareAndGetTexture("Interface/newui_scrollbar_down.tga") ?? GraphicsManager.Instance.Pixel;
                _texScrollThumb = await tl.PrepareAndGetTexture("Interface/newui_scroll_on.tga") ?? GraphicsManager.Instance.Pixel;
                _texResizeHandle = await tl.PrepareAndGetTexture("Interface/newui_scrollbar_stretch.jpg") ?? GraphicsManager.Instance.Pixel;
            }
            catch
            {
                _texScrollTop = _texScrollMiddle = _texScrollBottom = _texScrollThumb = _texResizeHandle = GraphicsManager.Instance.Pixel;
            }

            UpdateLayout();
            await base.Load();
        }

        // --- Public Control Methods ---

        /// <summary>
        /// Adds a message to the appropriate lists. Future network data will come here.
        /// </summary>
        public void AddMessage(string senderId, string text, MessageType type)
        {
            if (string.IsNullOrEmpty(text) && string.IsNullOrEmpty(senderId)) return;
            if (!_messages.ContainsKey(type)) return; // Ignore unknown types

            if (Localization.Loc.IsChinese)
            {
                if (string.Equals(senderId, "System", StringComparison.OrdinalIgnoreCase))
                {
                    senderId = "系统";
                }

                if (type == MessageType.System || type == MessageType.Info || type == MessageType.Error ||
                    senderId == "系统")
                {
                    text = Localization.ServerMessageTranslator.Translate(text);
                }
            }

            if (type == MessageType.Whisper)
            {
                SoundController.Instance.PlayBuffer("Sound/iWhisper.wav");
            }


            // Split text into lines if too long
            List<ChatMessage> splitLines = SplitText(senderId, text, type);
            if (splitLines.Count == 0) return; // Nothing to add

            // Add to specific list (if not 'All')
            if (type != MessageType.All)
            {
                AddSplitLinesInternal(_messages[type], splitLines, MAX_MESSAGES_PER_TYPE);
                // Update scroll only if this type is active
                if (_currentViewType == type)
                {
                    if (_scrollOffset == 0) ScrollToBottom(); // Auto-scroll if at bottom
                    UpdateScrollbar();
                }
            }

            // Always add to 'All'
            AddSplitLinesInternal(_messages[MessageType.All], splitLines, MAX_TOTAL_MESSAGES);
            // Update scroll if 'All' is active
            if (_currentViewType == MessageType.All)
            {
                if (_scrollOffset == 0) ScrollToBottom();
                UpdateScrollbar();
            }

            _lastActivitySeconds = _elapsedSeconds;
        }

        // Add methods to control visibility state if needed (called by ChatInputBoxControl)
        public void ShowSystemMessages(bool show)
        {
            if (_isSysMsgVisible != show)
            {
                _isSysMsgVisible = show;
            }
        }

        public void ShowChatLogMessages(bool show)
        {
            if (_isChatLogVisible != show)
            {
                _isChatLogVisible = show;
            }
        }

        /// <summary>
        /// Changes the currently displayed message type.
        /// </summary>
        public void ChangeViewType(MessageType newType)
        {
            if (_messages.ContainsKey(newType) && _currentViewType != newType)
            {
                _currentViewType = newType;
                ScrollToBottom(); // Reset scroll when changing type
                UpdateScrollbar();
            }
        }

        /// <summary>
        /// Cycles the number of displayed lines (like C++ F4/button).
        /// </summary>
        public void CycleSize()
        {
            int newLines = _showingLines + 3;
            if (newLines > MAX_SHOWING_LINES)
            {
                newLines = MIN_SHOWING_LINES;
            }
            SetShowingLines(newLines);
        }

        /// <summary>
        /// Sets a specific number of displayed lines.
        /// </summary>
        public void SetShowingLines(int lines)
        {
            int newLinesClamped = Math.Clamp(lines, MIN_SHOWING_LINES, MAX_SHOWING_LINES);
            if (IsMobile && _showFrame)
            {
                _mobileExpandedLines = newLinesClamped;
            }
            if (_showingLines != newLinesClamped)
            {
                _showingLines = newLinesClamped;
                ClampScrollOffset();
                UpdateLayout();
                UpdateScrollbar();
            }
        }

        /// <summary>
        /// Shows or hides the frame (scrollbar, handle).
        /// </summary>
        public void ShowFrame(bool show)
        {
            Interactive = show || (!IsSeason6 && !IsMobile);
            if (show)
            {
                _lastActivitySeconds = _elapsedSeconds;
            }

            if (_showFrame != show)
            {
                _showFrame = show;
                if (IsMobile)
                {
                    _showingLines = show ? _mobileExpandedLines : 3;
                    ClampScrollOffset();
                }
                UpdateLayout();
                if (!show)
                {
                    _isDraggingContent = false;
                    _isDraggingScrollbar = false;
                    ScrollToBottom(); // Auto-scroll to bottom when hiding frame
                }
                UpdateScrollbar();
            }
        }

        /// <summary>
        /// Toggles frame visibility.
        /// </summary>
        public void ToggleFrame() => ShowFrame(!_showFrame);

        /// <summary>
        /// Cycles background transparency (like C++ button).
        /// </summary>
        public void CycleBackgroundAlpha()
        {
            _backgroundAlpha += 0.2f;
            if (_backgroundAlpha > 0.91f) // Safely more than 0.9f
            {
                _backgroundAlpha = 0.2f;
            }
        }

        /// <summary>
        /// Sets a specific background transparency.
        /// </summary>
        public void SetBackgroundAlpha(float alpha)
        {
            _backgroundAlpha = Math.Clamp(alpha, 0f, 1f);
        }

        /// <summary>
        /// Scrolls the view by a specified number of lines (e.g., for PageUp/Down).
        /// </summary>
        public void ScrollLines(int lineDelta)
        {
            if (!_showFrame) return; // Only when frame is visible

            _scrollOffset += lineDelta;
            ClampScrollOffset();
            UpdateScrollbar();
        }

        /// <summary>
        /// Clears messages of a given type.
        /// </summary>
        public void Clear(MessageType type)
        {
            if (_messages.ContainsKey(type))
            {
                _messages[type].Clear();
                if (type == _currentViewType)
                {
                    _scrollOffset = 0;
                    UpdateScrollbar();
                }
            }
        }

        /// <summary>
        /// Clears all messages from all lists.
        /// </summary>
        public void ClearAll()
        {
            foreach (var list in _messages.Values)
            {
                list.Clear();
            }
            _scrollOffset = 0;
            UpdateScrollbar();
        }

        // --- Update and Draw ---

        public override void Update(GameTime gameTime)
        {
            if (gameTime != null)
            {
                _elapsedSeconds = gameTime.TotalGameTime.TotalSeconds;
            }

            if (Status != GameControlStatus.Ready || !Visible || _font == null) return;

            base.Update(gameTime); // Updates IsMouseOver among other things

            if (IsMobile)
            {
                PositionMobileTopLeft();
            }

            var mouse = MuGame.Instance.UiMouseState;
            var prevMouse = MuGame.Instance.PrevUiMouseState;

            _hoveredMessageGlobalIndex = -1; // Reset hover state

            bool mouseInInteractableArea =
                (!IsSeason6 && DisplayRectangle.Contains(mouse.Position)) ||
                (_showFrame && (DisplayRectangle.Contains(mouse.Position) || _resizeHandleArea.Contains(mouse.Position)));

            // --- Mouse Input Handling ---
            if (mouseInInteractableArea || _isDraggingScrollbar || _isDraggingResize || _isDraggingContent)
            {
                // Mouse wheel (only in main window)
                if (DisplayRectangle.Contains(mouse.Position) && mouse.ScrollWheelValue != prevMouse.ScrollWheelValue)
                {
                    int wheelDelta = mouse.ScrollWheelValue - prevMouse.ScrollWheelValue; // positive when wheel up
                    int lines = wheelDelta / SCROLL_WHEEL_STEP;
                    if (lines == 0)
                        lines = Math.Sign(wheelDelta); // at least one line

                    _scrollOffset += lines; // positive -> scroll up (older messages)
                    ClampScrollOffset();
                    UpdateScrollbar();
                    Scene?.SetMouseInputConsumed(); // prevent world zoom while scrolling chat
                }

                // Frame interactions (only when visible)
                if (_showFrame)
                {
                    HandleScrollbarInteraction(mouse, prevMouse);
                    HandleContentTouchDrag(mouse, prevMouse);
                    HandleResizeInteraction(mouse, prevMouse);
                }

                // Hover over message and tap/click on player name to open quick social menu (when not dragging UI)
                if (DisplayRectangle.Contains(mouse.Position) && !_isDraggingScrollbar && !_isDraggingResize && !_isDraggingContent)
                {
                    DetectHoveredMessage(mouse.Position);
                    HandleChatNameClick(mouse, prevMouse);
                }
            }
            else
            {
                // Stop dragging if the mouse leaves the area
                if (_isDraggingScrollbar && mouse.LeftButton == ButtonState.Released) _isDraggingScrollbar = false;
                if (_isDraggingResize && mouse.LeftButton == ButtonState.Released) _isDraggingResize = false;
                if (_isDraggingContent && mouse.LeftButton == ButtonState.Released) _isDraggingContent = false;
            }
        }

        private Point _chatTapStart;
        private bool _chatTapCandidate;

        private void HandleChatNameClick(MouseState mouse, MouseState prevMouse)
        {
            if (IsMobile && !_showFrame && GetMobileIdleFade() < 0.25f)
            {
                _chatTapCandidate = false;
                return;
            }

            bool leftJustPressed = mouse.LeftButton == ButtonState.Pressed && prevMouse.LeftButton == ButtonState.Released;
            bool leftJustReleased = mouse.LeftButton == ButtonState.Released && prevMouse.LeftButton == ButtonState.Pressed;

            if (leftJustPressed)
            {
                _chatTapStart = mouse.Position;
                _chatTapCandidate = _hoveredMessageGlobalIndex >= 0;
                return;
            }

            if (leftJustReleased && _chatTapCandidate)
            {
                _chatTapCandidate = false;
                if (Vector2.Distance(_chatTapStart.ToVector2(), mouse.Position.ToVector2()) > 10f)
                    return;

                var list = _messages[_currentViewType];
                if (_hoveredMessageGlobalIndex < 0 || _hoveredMessageGlobalIndex >= list.Count)
                    return;

                // Walk backward up to 3 wrapped lines to recover SenderID on multi-line messages
                int idx = _hoveredMessageGlobalIndex;
                string sender = list[idx].SenderID;
                MessageType msgType = list[idx].Type;
                for (int back = 1; string.IsNullOrWhiteSpace(sender) && back <= 3 && idx - back >= 0; back++)
                {
                    if (list[idx - back].Type == msgType && !string.IsNullOrWhiteSpace(list[idx - back].SenderID))
                    {
                        sender = list[idx - back].SenderID;
                        break;
                    }
                }

                if (TryExtractPlayerSender(sender, msgType, out string playerName) &&
                    Scene is Scenes.GameScene gs)
                {
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    gs.ShowPlayerQuickMenu(playerName, mouse.Position);
                    Scene?.SetMouseInputConsumed();
                }
            }
        }

        private bool TryExtractPlayerSender(string? rawSender, MessageType type, out string playerName)
        {
            playerName = string.Empty;
            if (string.IsNullOrWhiteSpace(rawSender))
                return false;

            if (type is MessageType.System or MessageType.Error or MessageType.Info)
                return false;

            string s = rawSender.Trim();
            // Strip optional channel/prefix brackets like "[世界] Name" or "[私聊] Name"
            while (s.StartsWith("[", StringComparison.Ordinal))
            {
                int close = s.IndexOf(']');
                if (close < 0)
                    break;
                s = s[(close + 1)..].Trim();
            }

            if (string.IsNullOrWhiteSpace(s) ||
                string.Equals(s, "系统", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(s, "System", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(s, "公告", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            string? selfName = (Scene as Scenes.GameScene)?.Hero?.Name;
            if (!string.IsNullOrWhiteSpace(selfName) && string.Equals(s, selfName, StringComparison.OrdinalIgnoreCase))
                return false;

            playerName = s;
            return true;
        }

        private float GetMobileIdleFade()
        {
            if (!IsMobile || _showFrame)
                return 1f;

            double age = _elapsedSeconds - _lastActivitySeconds;
            if (age <= 5.5)
                return 1f;
            if (age >= 8.0)
                return 0f;

            return 1f - (float)((age - 5.5) / 2.5);
        }

        private void PositionMobileTopLeft()
        {
            Point virtualSize = UiScaler.VirtualSize;
            int prevX = X;
            int prevY = Y;
            if (_showFrame && Scene is Scenes.GameScene openGs && openGs.ChatInput?.Visible == true)
            {
                // When user explicitly opens the chat history/input box, dock cleanly centered above the input bar.
                int centerX = Math.Max(12, (virtualSize.X - Width) / 2);
                int bottomAnchor = openGs.ChatInput.Y - 6;
                int openY = Math.Max(70, bottomAnchor - ViewSize.Y);
                if (X != centerX) X = centerX;
                if (Y != openY) Y = openY;
                if (X != prevX || Y != prevY)
                    UpdateFrameAreas();
                return;
            }

            // Frameless live feed: return to Top-Left flush with Coordinate Bar / Pet Bar / Party Panel,
            // strictly stacked below the top-left mobile icon medallions and whichever of Pet Bar / Party Panel is visible.
            int targetX = UiScaler.SafeInsetLeft + 18;
            int topBarBottom = Math.Max(74, Client.Main.Controls.UI.Game.Map.CurrentLocationControl.MobileTopBarBottomY);
            int baseTopY = topBarBottom + 10;
            int targetY = baseTopY;

            int petBottom = Client.Main.Controls.UI.Game.Hud.ModernBottomHud.MobileCompanionBottomY;
            if (petBottom > 0)
                targetY = Math.Max(targetY, petBottom + 6);

            if (Scene is Scenes.GameScene gs)
            {
                int partyBottom = gs.PartyPanel?.MobileBottomY ?? 0;
                if (partyBottom > 0)
                    targetY = Math.Max(targetY, partyBottom + 6);
            }

            // Keep well above the lower-left virtual joystick even with a full 5-player party,
            // while never pushing back up over the top-left icon row.
            int maxY = Math.Max(baseTopY, virtualSize.Y - 220 - Math.Max(48, ViewSize.Y));
            targetY = Math.Min(targetY, maxY);

            if (X != targetX) X = targetX;
            if (Y != targetY) Y = targetY;
            if (_showFrame && (X != prevX || Y != prevY))
                UpdateFrameAreas();
        }

        public override void Draw(GameTime gameTime)
        {
            if (Status != GameControlStatus.Ready || !Visible || _font == null)
                return;

            // On mobile, hide the frameless bottom-center feed whenever full-height warp modal is open.
            if (IsMobile && !_showFrame &&
                Scene is Scenes.GameScene gs &&
                gs.MoveCommandWindow?.Visible == true)
            {
                return;
            }

            float mobileFade = GetMobileIdleFade();
            if (mobileFade <= 0.01f)
                return;

            if (IsSeason6)
            {
                DrawSeason6(gameTime, mobileFade);
                return;
            }

            var spriteBatch = GraphicsManager.Instance.Sprite;
            var pixel = GraphicsManager.Instance.Pixel;
            var currentMsgList = _messages[_currentViewType];
            int totalLinesInView = currentMsgList.Count;

            const int padX = 8;
            const int padY = 5;
            float startY = DisplayRectangle.Y + WND_TOP_BOTTOM_EDGE;
            float startX = DisplayRectangle.X + WND_LEFT_RIGHT_EDGE + padX;
            float clientWidth = Math.Max(20f, CalculateClientWidth() - padX);

            // 1. Draw unified refined backdrop
            if (_showFrame && pixel != null)
            {
                var frameRect = DisplayRectangle;
                UiDrawHelper.DrawVerticalGradient(spriteBatch, frameRect,
                    new Color(12, 15, 22, 208), new Color(8, 10, 15, 226), 6);
                UiDrawHelper.DrawBorder(spriteBatch, frameRect, new Color(156, 126, 70, 125));
                spriteBatch.Draw(pixel, new Rectangle(frameRect.X, frameRect.Y, 2, frameRect.Height), new Color(198, 160, 88, 185));
            }

            // 2. Draw messages
            if (totalLinesInView > 0 && _lineHeight > 0)
            {
                int first = Math.Max(0, totalLinesInView - _showingLines - _scrollOffset);
                int last = Math.Min(totalLinesInView - 1, first + _showingLines - 1);
                float y = startY;

                // Top-align when docked top-left on mobile (so lines sit right under Pet/Party without floating gap)
                int drawCount = last - first + 1;
                if ((!IsMobile || _showFrame) && drawCount < _showingLines)
                    y += (_showingLines - drawCount) * _lineHeight;

                // Soft translucent obsidian backdrop behind active lines (auto-fades on mobile when idle)
                // so system/chat text remains crisp even over bright snow terrain (Devias).
                if (!_showFrame && pixel != null && drawCount > 0)
                {
                    float maxLineW = 0f;
                    for (int i = first; i <= last; i++)
                    {
                        var m = currentMsgList[i];
                        var f = m.Type == MessageType.GM ? _fontBold : _font;
                        float w = f.MeasureString(m.DisplayText).X * _fontScale;
                        if (w > maxLineW) maxLineW = w;
                    }
                    int boxW = Math.Min(DisplayRectangle.Width, (int)MathF.Ceiling(maxLineW) + padX * 2 + 12);
                    int boxH = (int)MathF.Ceiling(drawCount * _lineHeight) + padY * 2;
                    int boxX = DisplayRectangle.X + 2;
                    var boxRect = new Rectangle(boxX, (int)MathF.Floor(y) - padY, Math.Max(40, boxW), boxH);

                    if (IsMobile)
                    {
                        // Left-anchored obsidian strip fading smoothly out to the right, with a subtle 2px gold hairline on the left
                        int fadeW = Math.Min(36, boxRect.Width / 3);
                        int solidW = Math.Max(0, boxRect.Width - fadeW);
                        Color solidCol = new Color(8, 10, 14, 118) * mobileFade;
                        Color edgeCol = new Color(8, 10, 14, 0);
                        if (solidW > 0)
                            spriteBatch.Draw(pixel, new Rectangle(boxRect.X, boxRect.Y, solidW, boxRect.Height), solidCol);
                        if (fadeW > 0)
                            UiDrawHelper.DrawHorizontalGradient(spriteBatch, new Rectangle(boxRect.X + solidW, boxRect.Y, fadeW, boxRect.Height), solidCol, edgeCol, 6);
                        spriteBatch.Draw(pixel, new Rectangle(boxRect.X, boxRect.Y + 2, 2, Math.Max(1, boxRect.Height - 4)), new Color(204, 166, 92, 145) * mobileFade);
                    }
                    else
                    {
                        UiDrawHelper.DrawVerticalGradient(spriteBatch, boxRect,
                            new Color(10, 13, 20, 118), new Color(7, 9, 14, 156), 6);
                        UiDrawHelper.DrawBorder(spriteBatch, boxRect, new Color(152, 124, 72, 58));
                        spriteBatch.Draw(pixel, new Rectangle(boxRect.X, boxRect.Y + 2, 2, Math.Max(1, boxRect.Height - 4)), new Color(204, 166, 92, 140));
                    }
                }

                for (int i = first; i <= last; i++)
                {
                    var msg = currentMsgList[i];
                    var font = msg.Type == MessageType.GM ? _fontBold : _font;
                    var text = msg.DisplayText;
                    var textPos = UiScaler.SnapToPixel(new Vector2(startX, y));
                    var txtCol = GetMessageColor(msg.Type) * mobileFade;

                    // Colored pill only for special channels (Party / Guild / Whisper / Union)
                    if (msg.Type is MessageType.Whisper or MessageType.Party or MessageType.Guild or MessageType.Union or MessageType.Gens)
                    {
                        var bgCol = GetMessageBackgroundColor(msg.Type, _showFrame) * mobileFade;
                        if (bgCol.A > 0 && pixel != null)
                        {
                            float textWidth = font.MeasureString(text).X * _fontScale;
                            float bgWidth = Math.Min(clientWidth, textWidth + 6);
                            spriteBatch.Draw(pixel,
                                new Rectangle((int)textPos.X - 3, (int)textPos.Y, (int)bgWidth, (int)_lineHeight),
                                bgCol);
                        }
                    }

                    // Hover effect (only when frame is visible)
                    if (_showFrame && i == _hoveredMessageGlobalIndex && pixel != null)
                    {
                        var hoverRect = new Rectangle(
                            (int)startX - 4, (int)y,
                            (int)clientWidth + 4, (int)_lineHeight);
                        spriteBatch.Draw(pixel, hoverRect, new Color(46, 38, 24, 165));
                        txtCol = new Color(255, 224, 142);
                    }

                    // Crisp 1px shadow + foreground text
                    spriteBatch.DrawString(font, text, textPos + Vector2.One, Color.Black * (0.85f * mobileFade), 0f, Vector2.Zero, _fontScale, SpriteEffects.None, 0f);
                    spriteBatch.DrawString(font, text, textPos, txtCol, 0f, Vector2.Zero, _fontScale, SpriteEffects.None, 0f);

                    y += _lineHeight;
                }
            }

            // 3. Draw frame (if visible)
            if (_showFrame)
            {
                DrawPageButtons(spriteBatch);
                DrawResizeHandle(spriteBatch);
            }
        }

        // --- Private Helper Methods ---

        private void CalculateLineHeight()
        {
            if (_font != null)
            {
                _lineHeight = (_font.LineSpacing + FONT_LEADING) * _fontScale;
            }
            else
            {
                _lineHeight = LINE_HEIGHT_FALLBACK;
            }
        }

        private float CalculateClientWidth()
        {
            float clientWidth = Width - (WND_LEFT_RIGHT_EDGE * 2);
            if (_showFrame)
            {
                clientWidth -= IsMobile ? 42 : 32;
            }
            return Math.Max(10, clientWidth); // Minimum width
        }

        private void HandleContentTouchDrag(MouseState mouse, MouseState prevMouse)
        {
            if (!_showFrame || _isDraggingScrollbar || _isDraggingResize)
            {
                _isDraggingContent = false;
                return;
            }

            bool justPressed = mouse.LeftButton == ButtonState.Pressed && prevMouse.LeftButton == ButtonState.Released;
            if (justPressed && DisplayRectangle.Contains(mouse.Position))
            {
                bool onButtons =
                    (!_pageUpArea.IsEmpty && _pageUpArea.Contains(mouse.Position)) ||
                    (!_pageDownArea.IsEmpty && _pageDownArea.Contains(mouse.Position)) ||
                    (!_scrollBarArea.IsEmpty && _scrollBarArea.Contains(mouse.Position));
                if (!onButtons)
                {
                    _isDraggingContent = true;
                    _contentDragLastY = mouse.Y;
                    _contentDragAccumY = 0f;
                    Scene?.SetMouseInputConsumed();
                }
            }
            else if (_isDraggingContent && mouse.LeftButton == ButtonState.Pressed)
            {
                float dy = mouse.Y - _contentDragLastY;
                _contentDragLastY = mouse.Y;
                _contentDragAccumY += dy;

                float step = Math.Max(14f, _lineHeight > 0 ? _lineHeight : 18f);
                int lines = (int)(_contentDragAccumY / step);
                if (lines != 0)
                {
                    // Dragging finger DOWN reveals older messages above (+scrollOffset).
                    _scrollOffset += lines;
                    _contentDragAccumY -= lines * step;
                    ClampScrollOffset();
                    UpdateScrollbar();
                }
                Scene?.SetMouseInputConsumed();
            }
            else if (_isDraggingContent && mouse.LeftButton == ButtonState.Released)
            {
                _isDraggingContent = false;
                _contentDragAccumY = 0f;
            }
        }

        private void HandleScrollbarInteraction(MouseState mouse, MouseState prevMouse)
        {
            if (!_showFrame) return;

            _pageUpHovered = !_pageUpArea.IsEmpty && _pageUpArea.Contains(mouse.Position);
            _pageDownHovered = !_pageDownArea.IsEmpty && _pageDownArea.Contains(mouse.Position);

            if (mouse.LeftButton == ButtonState.Pressed && prevMouse.LeftButton == ButtonState.Released)
            {
                int pageStep = Math.Max(1, _showingLines - 1);
                if (_pageUpHovered)
                {
                    _scrollOffset += pageStep;
                    ClampScrollOffset();
                    UpdateScrollbar();
                    Scene?.SetMouseInputConsumed();
                    return;
                }
                if (_pageDownHovered)
                {
                    _scrollOffset -= pageStep;
                    ClampScrollOffset();
                    UpdateScrollbar();
                    Scene?.SetMouseInputConsumed();
                    return;
                }
            }

            if (_scrollBarArea.IsEmpty) return;

            bool hoverScrollTrack = _scrollBarArea.Contains(mouse.Position);
            bool hoverThumb = !_scrollThumbArea.IsEmpty && _scrollThumbArea.Contains(mouse.Position);

            if (mouse.LeftButton == ButtonState.Pressed && prevMouse.LeftButton == ButtonState.Released && hoverThumb)
            {
                _isDraggingScrollbar = true;
                _dragStartOffsetY = mouse.Y - _scrollThumbArea.Y;
            }
            else if (_isDraggingScrollbar && mouse.LeftButton == ButtonState.Pressed)
            {
                float trackHeight = _scrollBarArea.Height - SCROLL_BTN_HEIGHT;
                if (trackHeight <= 0) { _isDraggingScrollbar = false; return; }

                float newThumbTopY = mouse.Y - _dragStartOffsetY;
                float clampedThumbTopY = Math.Clamp(newThumbTopY, _scrollBarArea.Y, _scrollBarArea.Y + trackHeight);

                // Change here: calculate scrollRatio based on position and then invert it
                float visualScrollRatio = (clampedThumbTopY - _scrollBarArea.Y) / trackHeight;
                float logicalScrollRatio = 1.0f - visualScrollRatio; // Invert ratio

                int maxScrollOffset = Math.Max(0, _messages[_currentViewType].Count - _showingLines);
                _scrollOffset = (int)Math.Round(maxScrollOffset * logicalScrollRatio); // Use inverted ratio

                ClampScrollOffset();
                UpdateScrollbar(); // Update the visual thumb position
            }
            else if (_isDraggingScrollbar && mouse.LeftButton == ButtonState.Released)
            {
                _isDraggingScrollbar = false;
            }
            else if (hoverScrollTrack && !hoverThumb && mouse.LeftButton == ButtonState.Pressed && prevMouse.LeftButton == ButtonState.Released)
            {
                int lineDelta = _showingLines;
                // Click above thumb (visually lower) -> scroll up
                // Click below thumb (visually higher) -> scroll down
                _scrollOffset += (mouse.Y > _scrollThumbArea.Center.Y) ? lineDelta : -lineDelta; // Corrected Y check relative to thumb
                ClampScrollOffset();
                UpdateScrollbar();
            }
        }

        private void HandleResizeInteraction(MouseState mouse, MouseState prevMouse)
        {
            if (_resizeHandleArea.IsEmpty) return;
            bool hoverResize = _resizeHandleArea.Contains(mouse.Position);

            // For now, clicking the handle = resize (like F4)
            if (hoverResize && mouse.LeftButton == ButtonState.Pressed && prevMouse.LeftButton == ButtonState.Released)
            {
                CycleSize();
                // Sound is played by ChatInputBoxControl when F4 is pressed or button is clicked
            }
            // Dragging logic can be added here if needed
            else if (_isDraggingResize && mouse.LeftButton == ButtonState.Pressed) { }
            else if (_isDraggingResize && mouse.LeftButton == ButtonState.Released) { _isDraggingResize = false; }
            else if (hoverResize && mouse.LeftButton == ButtonState.Pressed && prevMouse.LeftButton != ButtonState.Pressed)
            {
                _isDraggingResize = true; // Start dragging if clicked
            }
        }

        private void DetectHoveredMessage(Point mousePos)
        {
            if (_lineHeight <= 0) return;

            float clientWidth = CalculateClientWidth();
            float areaStartY = DisplayRectangle.Y + WND_TOP_BOTTOM_EDGE;
            float lineStartX = DisplayRectangle.X + WND_LEFT_RIGHT_EDGE;

            var currentMsgList = _messages[_currentViewType];
            int totalLinesInView = currentMsgList.Count;
            int firstVisibleLineGlobalIndex = Math.Max(0, totalLinesInView - _showingLines - _scrollOffset);
            int actualMessagesToDraw = Math.Max(0, Math.Min(_showingLines, totalLinesInView - firstVisibleLineGlobalIndex));

            float drawingStartY = areaStartY;
            if (actualMessagesToDraw < _showingLines)
            {
                drawingStartY += (_showingLines - actualMessagesToDraw) * _lineHeight;
            }
            float drawingEndY = drawingStartY + actualMessagesToDraw * _lineHeight;

            if (mousePos.Y >= drawingStartY && mousePos.Y < drawingEndY && mousePos.X >= lineStartX && mousePos.X < lineStartX + clientWidth)
            {
                int relativeIndex = (int)((mousePos.Y - drawingStartY) / _lineHeight);
                int globalIndex = firstVisibleLineGlobalIndex + relativeIndex;
                if (globalIndex >= 0 && globalIndex < totalLinesInView)
                {
                    _hoveredMessageGlobalIndex = globalIndex;
                    return; // Found
                }
            }
            // Not found or mouse outside X range
            _hoveredMessageGlobalIndex = -1;
        }

        // Adds lines and trims the list
        private void AddSplitLinesInternal(List<ChatMessage> list, List<ChatMessage> linesToAdd, int maxSize)
        {
            list.AddRange(linesToAdd);
            int removeCount = list.Count - maxSize;
            if (removeCount > 0)
            {
                list.RemoveRange(0, removeCount);
                // Adjust offset if current view list was trimmed
                if (list == _messages[_currentViewType])
                {
                    _scrollOffset -= removeCount;
                }
            }
            // Clamp after trimming because offset could have become negative
            if (list == _messages[_currentViewType])
            {
                ClampScrollOffset();
            }
        }


        private void ScrollToBottom()
        {
            _scrollOffset = 0;
            // No need to call UpdateScrollbar here, as it will be called after AddMessage
        }

        private void ClampScrollOffset()
        {
            if (!_messages.ContainsKey(_currentViewType)) return;
            int maxScrollOffset = Math.Max(0, _messages[_currentViewType].Count - _showingLines);
            _scrollOffset = Math.Clamp(_scrollOffset, 0, maxScrollOffset);
        }

        private void UpdateLayout()
        {
            if (IsMobile)
            {
                int avail = Math.Max(240, UiScaler.VirtualSize.X - (_showFrame ? 24 : 360));
                Width = Math.Min(_showFrame ? 480 : 430, avail);
                _fontScale = IsSeason6 ? 0.72f : 0.66f;
            }
            else if (IsSeason6)
            {
                Width = UiThemeManager.Current.Metrics.ChatLogSize.X;
                _fontScale = 0.78f;
            }
            else
            {
                // Keep chat box narrow enough to never overlap the Modern HUD red HP orb.
                Width = Math.Min(_classicWidth, 232);
                _fontScale = 0.68f;
            }

            CalculateLineHeight();
            if (_lineHeight <= 0) return;

            int oldHeight = ViewSize.Y;

            int newHeight = (int)(_lineHeight * _showingLines) + WND_TOP_BOTTOM_EDGE * 2;
            ViewSize = new Point(Width, newHeight);
            ControlSize = ViewSize;

            int deltaHeight = newHeight - oldHeight;

            if (IsMobile)
            {
                PositionMobileTopLeft();
            }
            else
            {
                // Subtract delta so the bottom edge stays fixed as height grows/shrinks.
                Y -= deltaHeight;
            }
            UpdateFrameAreas();
        }

        private void UpdateFrameAreas()
        {
            if (_showFrame)
            {
                int btnW = IsMobile ? 32 : 26;
                int btnH = IsMobile
                    ? Math.Clamp((DisplayRectangle.Height - 16) / 3, 22, 34)
                    : Math.Clamp((DisplayRectangle.Height - 10) / 2, 16, 28);
                int btnX = DisplayRectangle.Right - btnW - 4;
                _pageUpArea = new Rectangle(btnX, DisplayRectangle.Y + 4, btnW, btnH);
                _pageDownArea = new Rectangle(btnX, DisplayRectangle.Bottom - 4 - btnH, btnW, btnH);

                int scrollX = IsMobile
                    ? btnX + (btnW - SCROLL_BAR_WIDTH) / 2
                    : DisplayRectangle.X + Width - WND_LEFT_RIGHT_EDGE - SCROLL_BAR_WIDTH;
                int scrollY = IsMobile ? _pageUpArea.Bottom + 4 : DisplayRectangle.Y + WND_TOP_BOTTOM_EDGE;
                int scrollHeight = IsMobile
                    ? Math.Max(0, _pageDownArea.Y - 4 - scrollY)
                    : DisplayRectangle.Height - WND_TOP_BOTTOM_EDGE * 2;
                _scrollBarArea = scrollHeight > 12
                    ? new Rectangle(scrollX, scrollY, SCROLL_BAR_WIDTH, scrollHeight)
                    : Rectangle.Empty;

                int resizeX = DisplayRectangle.X;
                // The resize handle is always ABOVE the top edge of the window
                int resizeY = DisplayRectangle.Y - RESIZING_BTN_HEIGHT;
                _resizeHandleArea = new Rectangle(resizeX, resizeY, Width, RESIZING_BTN_HEIGHT);

                UpdateScrollbar(); // Update thumb position based on new layout
            }
            else
            {
                _scrollBarArea = Rectangle.Empty;
                _scrollThumbArea = Rectangle.Empty;
                _resizeHandleArea = Rectangle.Empty;
                _pageUpArea = Rectangle.Empty;
                _pageDownArea = Rectangle.Empty;
            }
        }

        private void DrawSeason6(GameTime gameTime, float fade = 1f)
        {
            SpriteBatch spriteBatch = GraphicsManager.Instance.Sprite;
            Texture2D pixel = GraphicsManager.Instance.Pixel;
            if (spriteBatch == null || pixel == null || _font == null)
                return;

            float effectiveAlpha = Alpha * fade;
            Rectangle panel = DisplayRectangle;
            if (_showFrame)
            {
                Color panelColor = ModernHudTheme.BgDark * 0.94f * effectiveAlpha;
                spriteBatch.Draw(pixel, panel, ModernHudTheme.BorderOuter * effectiveAlpha);
                Rectangle inner = new(panel.X + 1, panel.Y + 1,
                    Math.Max(1, panel.Width - 2), Math.Max(1, panel.Height - 2));
                UiDrawHelper.DrawVerticalGradient(spriteBatch, inner,
                    panelColor, ModernHudTheme.BgDarkest * 0.92f * effectiveAlpha);
                spriteBatch.Draw(pixel,
                    new Rectangle(inner.X + 2, inner.Y, Math.Max(1, inner.Width - 4), 2),
                    ModernHudTheme.Accent * 0.8f * effectiveAlpha);
            }

            var messages = _messages[_currentViewType];
            int first = Math.Max(0, messages.Count - _showingLines - _scrollOffset);
            int last = Math.Min(messages.Count - 1, first + _showingLines - 1);
            int drawCount = Math.Max(0, last - first + 1);
            float lineHeight = Math.Max(12f, _lineHeight);
            float y = panel.Y + 9f;

            if (IsMobile && !_showFrame && drawCount > 0)
            {
                float maxW = 0f;
                for (int i = first; i <= last; i++)
                {
                    float w = _font.MeasureString(messages[i].DisplayText).X * _fontScale;
                    if (w > maxW) maxW = w;
                }
                int boxW = Math.Min(panel.Width, (int)MathF.Ceiling(maxW) + 24);
                int boxH = (int)MathF.Ceiling(drawCount * lineHeight) + 8;
                var boxRect = new Rectangle(panel.X + 2, (int)MathF.Floor(y) - 4, Math.Max(40, boxW), boxH);
                int fadeW = Math.Min(36, boxRect.Width / 3);
                int solidW = Math.Max(0, boxRect.Width - fadeW);
                Color solidCol = new Color(8, 10, 14, 118) * effectiveAlpha;
                Color edgeCol = new Color(8, 10, 14, 0);
                if (solidW > 0)
                    spriteBatch.Draw(pixel, new Rectangle(boxRect.X, boxRect.Y, solidW, boxRect.Height), solidCol);
                if (fadeW > 0)
                    UiDrawHelper.DrawHorizontalGradient(spriteBatch, new Rectangle(boxRect.X + solidW, boxRect.Y, fadeW, boxRect.Height), solidCol, edgeCol, 6);
                spriteBatch.Draw(pixel, new Rectangle(boxRect.X, boxRect.Y + 2, 2, Math.Max(1, boxRect.Height - 4)), new Color(204, 166, 92, 145) * effectiveAlpha);
            }

            for (int i = first; i <= last; i++)
            {
                ChatMessage message = messages[i];
                Color textColor = GetSeason6MessageColor(message.Type);
                string text = message.DisplayText;
                float drawX = panel.X + 10f;
                Vector2 textPosition = UiScaler.SnapToPixel(new Vector2(drawX, y));
                spriteBatch.DrawString(_font, text, textPosition + Vector2.One,
                    Color.Black * 0.80f * effectiveAlpha, 0f, Vector2.Zero, _fontScale,
                    SpriteEffects.None, 0f);
                spriteBatch.DrawString(_font, text, textPosition, textColor * effectiveAlpha,
                    0f, Vector2.Zero, _fontScale, SpriteEffects.None, 0f);
                y += lineHeight;
            }

            if (_showFrame)
            {
                DrawPageButtons(spriteBatch);
            }
        }

        private static Color GetSeason6MessageColor(MessageType type)
        {
            return type switch
            {
                MessageType.Error => ModernHudTheme.Danger,
                MessageType.System => ModernHudTheme.AccentBright,
                MessageType.GM => ModernHudTheme.TextGold,
                MessageType.Party => ModernHudTheme.Success,
                MessageType.Guild or MessageType.Union or MessageType.Gens => ModernHudTheme.SecondaryBright,
                MessageType.Whisper => ModernHudTheme.Warning,
                MessageType.Info => ModernHudTheme.TextGold,
                _ => ModernHudTheme.TextWhite
            };
        }

        private void UpdateScrollbar()
        {
            if (!_showFrame || _scrollBarArea.Height <= 0)
            {
                _scrollThumbArea = Rectangle.Empty;
                return;
            }

            int totalLines = _messages[_currentViewType].Count;
            int maxScrollOffset = Math.Max(0, totalLines - _showingLines);
            float scrollRatio = (maxScrollOffset == 0) ? 0 : (float)_scrollOffset / maxScrollOffset;

            int trackHeight = _scrollBarArea.Height - SCROLL_BTN_HEIGHT;

            if (trackHeight <= 0)
            {
                _scrollThumbArea = Rectangle.Empty;
                return;
            }

            int thumbTopY = _scrollBarArea.Y + (int)(trackHeight * (1.0f - scrollRatio)); // Inverted ratio

            int thumbX = _scrollBarArea.X - 4; // Adjust to C++ positions

            _scrollThumbArea = new Rectangle(thumbX, thumbTopY, SCROLL_BTN_WIDTH, SCROLL_BTN_HEIGHT);
        }

        private Color GetMessageColor(MessageType type)
        {
            // Text colors as in C++
            switch (type)
            {
                case MessageType.Whisper: return Color.Black;
                case MessageType.System: return new Color(152, 208, 255);
                case MessageType.Error: return new Color(255, 92, 82);
                case MessageType.Chat: return new Color(230, 236, 245);
                case MessageType.Party: return Color.Black;
                case MessageType.Guild: return Color.Black;
                case MessageType.Union: return Color.Black;
                case MessageType.Gens: return Color.Black;
                case MessageType.GM: return new Color(250, 200, 50);
                case MessageType.Info: return Color.Goldenrod; // For GoldenCenter etc.
                default: return Color.White;
            }
        }

        private Color GetMessageBackgroundColor(MessageType type, bool frameVisible)
        {
            // Message background colors as in C++
            byte chatAlpha = (byte)(frameVisible ? 100 : 150);
            switch (type)
            {
                case MessageType.Whisper: return new Color(255, 200, 50, 150);
                case MessageType.System: return new Color(0, 0, 0, 150);
                case MessageType.Error: return new Color(0, 0, 0, 150);
                case MessageType.Chat: return new Color(0, 0, 0, (int)chatAlpha);
                case MessageType.Party: return new Color(0, 200, 255, 150);
                case MessageType.Guild: return new Color(0, 255, 150, 200);
                case MessageType.Union: return new Color(200, 200, 0, 200);
                case MessageType.Gens: return new Color(150, 200, 100, 200);
                case MessageType.GM: return new Color(30, 30, 30, 200);
                case MessageType.Info: return Color.Transparent; // Info usually has no background
                default: return Color.Transparent;
            }
        }

        private List<ChatMessage> SplitText(string senderId, string text, MessageType type)
        {
            var lines = new List<ChatMessage>();
            string originalText = text ?? string.Empty; // Preserve the original text
            string currentSenderId = senderId;

            if (_font == null) // If font not loaded
            {
                if (!string.IsNullOrEmpty(currentSenderId) || !string.IsNullOrEmpty(originalText))
                    lines.Add(new ChatMessage(currentSenderId, originalText, type));
                return lines;
            }

            float maxLineWidth = CalculateClientWidth();
            string remainingText = originalText;

            while (true)
            {
                string prefix = "";
                float prefixWidth = 0f;
                if (!string.IsNullOrEmpty(currentSenderId))
                {
                    prefix = $"{currentSenderId} : ";
                    prefixWidth = _font.MeasureString(prefix).X * _fontScale;
                }

                float availableWidth = maxLineWidth - prefixWidth;
                string lineContent;

                // If no text remains but there's a sender, add an empty line with sender
                if (string.IsNullOrEmpty(remainingText))
                {
                    if (!string.IsNullOrEmpty(currentSenderId))
                    {
                        lines.Add(new ChatMessage(currentSenderId, string.Empty, type));
                    }
                    break;
                }

                Vector2 measuredSize = _font.MeasureString(remainingText) * _fontScale;

                if (measuredSize.X <= availableWidth)
                {
                    // Whole text fits
                    lineContent = remainingText;
                    remainingText = string.Empty;
                }
                else
                {
                    // Need to split
                    int splitIndex = -1;
                    for (int i = remainingText.Length - 1; i >= 0; i--)
                    {
                        string sub = remainingText.Substring(0, i + 1);
                        if (_font.MeasureString(sub).X * _fontScale <= availableWidth)
                        {
                            int lastSpace = sub.LastIndexOf(' ');
                            // Prefer splitting at space if it's not too far back
                            splitIndex = (lastSpace > 0 && (i - lastSpace < 15)) ? lastSpace : i + 1;
                            break;
                        }
                    }

                    if (splitIndex <= 0)
                    {
                        // Find last character that fits
                        for (int k = 1; k < remainingText.Length; k++)
                        {
                            if (_font.MeasureString(remainingText.Substring(0, k)).X * _fontScale > availableWidth)
                            {
                                splitIndex = k - 1;
                                break;
                            }
                        }
                        if (splitIndex <= 0) splitIndex = 1; // At least one character
                    }

                    lineContent = remainingText.Substring(0, splitIndex);
                    remainingText = remainingText.Substring(splitIndex).TrimStart();
                }

                lines.Add(new ChatMessage(currentSenderId, lineContent.TrimEnd(), type));
                currentSenderId = string.Empty; // Subsequent lines have no sender

                if (string.IsNullOrEmpty(remainingText)) break;
            }

            return lines;
        }

        private void DrawPageButtons(SpriteBatch spriteBatch)
        {
            if (_pageUpArea.IsEmpty || _pageDownArea.IsEmpty) return;
            int total = _messages.TryGetValue(_currentViewType, out var list) ? list.Count : 0;
            int maxOffset = Math.Max(0, total - _showingLines);
            if (maxOffset <= 0) return;

            bool canUp = _scrollOffset < maxOffset;
            bool canDown = _scrollOffset > 0;
            DrawChatPagerButton(spriteBatch, _pageUpArea, "^", _pageUpHovered, canUp);
            DrawChatPagerButton(spriteBatch, _pageDownArea, "v", _pageDownHovered, canDown);

            // Draw sleek slim track & gold thumb between up/down buttons so history scroll position is obvious
            if (!_scrollBarArea.IsEmpty && GraphicsManager.Instance.Pixel is { } px)
            {
                spriteBatch.Draw(px, _scrollBarArea, new Color(26, 30, 40, 170) * Alpha);
                float ratio = maxOffset > 0 ? (float)_scrollOffset / maxOffset : 0f;
                int thumbH = Math.Clamp((int)(_scrollBarArea.Height * ((float)_showingLines / Math.Max(1, total))), 14, _scrollBarArea.Height);
                int travel = Math.Max(0, _scrollBarArea.Height - thumbH);
                int thumbY = _scrollBarArea.Y + (int)MathF.Round(travel * (1f - ratio));
                var thumbRect = new Rectangle(_scrollBarArea.X, thumbY, _scrollBarArea.Width, thumbH);
                spriteBatch.Draw(px, thumbRect, ModernHudTheme.Accent * (0.85f * Alpha));
            }
        }

        private void DrawChatPagerButton(SpriteBatch spriteBatch, Rectangle rect, string label, bool hover, bool enabled)
        {
            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null) return;
            float a = enabled ? Alpha : Alpha * 0.4f;
            Color bg = enabled && hover ? ModernHudTheme.Accent * 0.85f : ModernHudTheme.BgMid * 0.9f;
            Color border = enabled && hover ? ModernHudTheme.AccentBright : ModernHudTheme.BorderInner;
            spriteBatch.Draw(pixel, rect, bg * a);
            spriteBatch.Draw(pixel, new Rectangle(rect.X, rect.Y, rect.Width, 1), border * a);
            spriteBatch.Draw(pixel, new Rectangle(rect.X, rect.Bottom - 1, rect.Width, 1), border * a);
            spriteBatch.Draw(pixel, new Rectangle(rect.X, rect.Y, 1, rect.Height), border * a);
            spriteBatch.Draw(pixel, new Rectangle(rect.Right - 1, rect.Y, 1, rect.Height), border * a);
            if (_font != null)
            {
                float scale = 0.85f;
                Vector2 sz = _font.MeasureString(label) * scale;
                Vector2 pos = new(rect.X + (rect.Width - sz.X) * 0.5f, rect.Y + (rect.Height - sz.Y) * 0.5f);
                spriteBatch.DrawString(_font, label, pos, (enabled ? ModernHudTheme.TextGold : ModernHudTheme.TextGray) * a,
                    0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            }
        }

        // Draw scrollbar and resize handle
        private void DrawScrollbar(SpriteBatch spriteBatch)
        {
            if (_scrollBarArea.IsEmpty) return;

            Color barColor = Color.White; // Use textures, so white tint
            Color thumbColor = _isDraggingScrollbar ? new Color(0.7f, 0.7f, 0.7f) : Color.White;

            int scrollX = _scrollBarArea.X;
            int scrollY = _scrollBarArea.Y;
            int scrollW = _scrollBarArea.Width;
            int scrollH = _scrollBarArea.Height;

            int topH = _texScrollTop?.Height ?? 3;
            int botH = _texScrollBottom?.Height ?? 3;
            int midScrollPartH = _texScrollMiddle?.Height ?? 15;
            int midAreaH = Math.Max(0, scrollH - topH - botH);

            // Top
            if (_texScrollTop != null)
                spriteBatch.Draw(_texScrollTop, new Rectangle(scrollX, scrollY, scrollW, topH), barColor);

            // Middle (tiled)
            if (_texScrollMiddle != null && midAreaH > 0 && midScrollPartH > 0)
            {
                Rectangle middleSourceRect = new Rectangle(0, 0, _texScrollMiddle.Width, _texScrollMiddle.Height);
                for (int yOffset = 0; yOffset < midAreaH; yOffset += midScrollPartH)
                {
                    int currentPartH = Math.Min(midScrollPartH, midAreaH - yOffset);
                    Rectangle destRect = new Rectangle(scrollX, scrollY + topH + yOffset, scrollW, currentPartH);
                    Rectangle sourceRect = new Rectangle(middleSourceRect.X, middleSourceRect.Y, middleSourceRect.Width, (int)(middleSourceRect.Height * ((float)currentPartH / midScrollPartH)));
                    spriteBatch.Draw(_texScrollMiddle, destRect, sourceRect, barColor);
                }
            }

            // Bottom
            if (_texScrollBottom != null)
                spriteBatch.Draw(_texScrollBottom, new Rectangle(scrollX, scrollY + topH + midAreaH, scrollW, botH), barColor);

            // Thumb
            if (!_scrollThumbArea.IsEmpty && _texScrollThumb != null)
            {
                spriteBatch.Draw(_texScrollThumb, _scrollThumbArea, thumbColor);
            }
        }

        private void DrawResizeHandle(SpriteBatch spriteBatch)
        {
            if (_resizeHandleArea.IsEmpty || _texResizeHandle == null) return;
            Color handleColor = _isDraggingResize ? new Color(0.7f, 0.7f, 0.7f) : Color.White;
            spriteBatch.Draw(_texResizeHandle, _resizeHandleArea, handleColor);
        }

        public override bool ProcessMouseScroll(int scrollDelta)
        {
            if (!Visible || !IsMouseOver) return false; // not handled if not visible or mouse not over

            // Check if mouse is over the scrollbar area (not a separate _scrollBar control, but the area/logic is internal)
            if (_showFrame && !_scrollBarArea.IsEmpty && _scrollBarArea.Contains(MuGame.Instance.UiMouseState.Position))
            {
                int lines = scrollDelta / SCROLL_WHEEL_STEP;
                if (lines == 0)
                    lines = Math.Sign(scrollDelta);
                // If the thumb is hovered, treat as handled (simulate scrollbar logic)
                if (!_scrollThumbArea.IsEmpty && _scrollThumbArea.Contains(MuGame.Instance.UiMouseState.Position))
                {
                    // Simulate thumb scroll: scroll by one line per wheel event
                    _scrollOffset += lines; // one line per wheel step
                    ClampScrollOffset();
                    UpdateScrollbar();
                    return true;
                }
                // If over the scrollbar but not the thumb, still treat as handled
                _scrollOffset += lines; // one line per wheel step
                ClampScrollOffset();
                UpdateScrollbar();
                return true;
            }
            // Not over scrollbar, process for main content
            int linesOutside = scrollDelta / SCROLL_WHEEL_STEP;
            if (linesOutside == 0)
                linesOutside = Math.Sign(scrollDelta);
            _scrollOffset += linesOutside; // Wheel delta positive = scroll up (older messages)
            ClampScrollOffset();
            UpdateScrollbar();
            return true; // scroll handled
        }
    }
}
