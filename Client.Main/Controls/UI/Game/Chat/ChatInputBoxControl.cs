using Client.Main.Controllers;
using Client.Main.Controls.UI.Common;
using Client.Main.Controls.UI.Game.Common;
using Client.Main.Core.Client;
using Client.Main.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Client.Main.Controls.UI
{
    public class ChatInputBoxControl : UIControl, IUiTexturePreloadable
    {
        // Fields
        private const int CHATBOX_WIDTH = 281;
        public const int CHATBOX_HEIGHT = 47;
        private const int BUTTON_WIDTH = 27;
        private const int BUTTON_HEIGHT = 26;
        private const int GROUP_SEPARATING_WIDTH = 6;
        private const int INPUT_MESSAGE_TYPE_COUNT = 4;

        // Button X positions
        private const int INPUT_TYPE_START_X = 0;
        private const int BLOCK_WHISPER_START_X = INPUT_MESSAGE_TYPE_COUNT * BUTTON_WIDTH + GROUP_SEPARATING_WIDTH; // 4 * 27 + 6 = 114
        private const int SYSTEM_ON_START_X = BLOCK_WHISPER_START_X + BUTTON_WIDTH; // 114 + 27 = 141
        private const int CHATLOG_ON_START_X = SYSTEM_ON_START_X + BUTTON_WIDTH; // 141 + 27 = 168
        private const int FRAME_ON_START_X = CHATLOG_ON_START_X + BUTTON_WIDTH + GROUP_SEPARATING_WIDTH; // 168 + 27 + 6 = 201
        private const int FRAME_RESIZE_START_X = FRAME_ON_START_X + BUTTON_WIDTH; // 201 + 27 = 228
        private const int TRANSPARENCY_START_X = FRAME_RESIZE_START_X + BUTTON_WIDTH; // 228 + 27 = 255

        private const int MAX_CHAT_HISTORY = 12;
        private const int MAX_WHISPER_HISTORY = 5;

        private static readonly string[] s_typeButtonTextures =
        {
            "Interface/newui_chat_normal_on.jpg",
            "Interface/newui_chat_party_on.jpg",
            "Interface/newui_chat_guild_on.jpg",
            "Interface/newui_chat_gens_on.jpg"
        };

        private static readonly string[] s_toggleButtonTextures =
        {
            "Interface/newui_chat_whisper_on.jpg",
            "Interface/newui_chat_system_on.jpg",
            "Interface/newui_chat_chat_on.jpg",
            "Interface/newui_chat_frame_on.jpg",
            "Interface/newui_chat_btn_size.jpg",
            "Interface/newui_chat_btn_alpha.jpg"
        };

        private static readonly string[] s_baseChatTextures =
        {
            "Interface/newui_chat_back.jpg"
        };

        // Child Controls
        private TextureControl _background;
        private TextFieldControl _chatInput;
        private TextFieldControl _whisperIdInput;
        private SpriteControl[] _typeButtons = new SpriteControl[4]; // Normal, Party, Guild, Gens
        private SpriteControl _whisperToggleButton;
        private SpriteControl _systemToggleButton;
        private SpriteControl _chatLogToggleButton;
        private SpriteControl _frameToggleButton;
        private SpriteControl _sizeButton;
        private SpriteControl _transparencyButton;
        private ButtonControl _mobileSendButton;
        private ButtonControl _mobileCloseButton;
        private ButtonControl[] _mobileQuickPhraseButtons;
        private static readonly string[] s_mobileQuickPhrases =
        {
            "求组队", "来打手", "收宝石", "卖装备", "+1", "谢谢"
        };
        private static bool IsMobileTouch => OperatingSystem.IsAndroid() || OperatingSystem.IsIOS();

        // State
        private InputMessageType _currentInputType = InputMessageType.Chat;
        private bool _isWhisperLocked = false; // Corresponds to m_bBlockWhisper
        private bool _isWhisperSendMode = true; // Corresponds to m_bWhisperSend (true = show ID box)
        private bool _suppressNextEnter;
        private readonly ChatLogWindow _chatLogWindowRef; // Reference to the chat log

        // History
        private List<string> _chatHistory = new List<string>();
        private List<string> _whisperIdHistory = new List<string>();
        private int _currentChatHistoryIndex = 0;
        private int _currentWhisperHistoryIndex = 0;
        private MessageType finalType;

        // Cooldown for chat messages
        private const long ChatCooldownMs = 1000; // 1 Second
        private long _lastChatTime = 0;

        private readonly ILogger<ChatInputBoxControl> _logger;

        private bool IsSeason6 => !ChatUiTheme.UseModernLayout;

        // Properties
        public InputMessageType CurrentInputType => _currentInputType;
        public bool IsWhisperLocked => _isWhisperLocked;

        // Event for sending messages
        public event EventHandler<ChatMessageEventArgs> MessageSendRequested;

        // Constructors
        public ChatInputBoxControl(ChatLogWindow chatLogWindow, ILoggerFactory loggerFactory)
        {
            if (loggerFactory == null) throw new ArgumentNullException(nameof(loggerFactory));
            _logger = loggerFactory.CreateLogger<ChatInputBoxControl>();

            _chatLogWindowRef = chatLogWindow ?? throw new ArgumentNullException(nameof(chatLogWindow));
            AutoViewSize = false;
            ViewSize = new Point(CHATBOX_WIDTH, CHATBOX_HEIGHT);
            ControlSize = ViewSize;
            Visible = false; // Start hidden.
            Interactive = true; // Needs mouse interaction.
        }

        protected override void OnThemeChanged(UiThemeChangedEventArgs e)
        {
            base.OnThemeChanged(e);
            ApplyThemeLayout();
        }

        // Methods
        public IEnumerable<string> GetPreloadTexturePaths()
        {
            foreach (var texture in s_baseChatTextures)
            {
                yield return texture;
            }

            foreach (var texture in s_typeButtonTextures)
            {
                yield return texture;
            }

            foreach (var texture in s_toggleButtonTextures)
            {
                yield return texture;
            }
        }

        public override async Task Load()
        {
            ApplyThemeLayout();
            // 1. Background
            _background = new TextureControl
            {
                TexturePath = "Interface/newui_chat_back.jpg",
                BlendState = BlendState.AlphaBlend, // Assuming JPG might need alpha blend if it has a transparency layer, otherwise Opaque.
                ViewSize = ViewSize,
                AutoViewSize = false
            };
            Controls.Add(_background);

            // 2. Text Input Fields
            _chatInput = TextFieldControl.Create();
            _chatInput.X = 72;
            _chatInput.Y = 30;
            _chatInput.ViewSize = new Point(176, 14);
            _chatInput.FontSize = 10f;
            _chatInput.BackgroundColor = Color.Black * 0.1f;
            _chatInput.TextColor = new Color(230, 210, 255);
            _chatInput.Label = Localization.Loc.IsChinese ? "发送聊天消息" : "Chat Message";
            _chatInput.Placeholder = Localization.Loc.IsChinese ? "点击输入聊天内容..." : "Tap to type message...";

            _whisperIdInput = TextFieldControl.Create();
            _whisperIdInput.X = 5;
            _whisperIdInput.Y = 30;
            _whisperIdInput.ViewSize = new Point(60, 14);
            _whisperIdInput.FontSize = 10f;
            _whisperIdInput.BackgroundColor = Color.Black * 0.1f;
            _whisperIdInput.TextColor = new Color(200, 200, 200, 255);
            _whisperIdInput.Label = Localization.Loc.IsChinese ? "私聊对象" : "Whisper Target";
            _whisperIdInput.Placeholder = Localization.Loc.IsChinese ? "输入角色名" : "Player name";
            _whisperIdInput.Visible = false;

            Controls.Add(_chatInput);
            Controls.Add(_whisperIdInput);

            if (IsMobileTouch)
            {
                _mobileSendButton = new ButtonControl
                {
                    Text = Localization.Loc.IsChinese ? "发送" : "Send",
                    AutoViewSize = false,
                    FontSize = 13f,
                    BackgroundColor = new Color(40, 108, 72, 235),
                    HoverBackgroundColor = new Color(56, 136, 92, 245),
                    PressedBackgroundColor = new Color(28, 82, 54, 245),
                    BorderColor = new Color(118, 224, 152, 230),
                    BorderThickness = 1,
                    TextColor = Color.White,
                    Visible = false
                };
                _mobileSendButton.Click += (_, _) =>
                {
                    _suppressNextEnter = false;
                    ProcessEnterKey();
                };
                Controls.Add(_mobileSendButton);

                _mobileCloseButton = new ButtonControl
                {
                    Text = "×",
                    AutoViewSize = false,
                    FontSize = 16f,
                    BackgroundColor = new Color(108, 42, 42, 235),
                    HoverBackgroundColor = new Color(142, 56, 56, 245),
                    PressedBackgroundColor = new Color(82, 28, 28, 245),
                    BorderColor = new Color(224, 132, 132, 220),
                    BorderThickness = 1,
                    TextColor = Color.White,
                    Visible = false
                };
                _mobileCloseButton.Click += (_, _) => Hide();
                Controls.Add(_mobileCloseButton);

                _mobileQuickPhraseButtons = new ButtonControl[s_mobileQuickPhrases.Length];
                for (int i = 0; i < s_mobileQuickPhrases.Length; i++)
                {
                    string phrase = s_mobileQuickPhrases[i];
                    var qBtn = new ButtonControl
                    {
                        Text = phrase,
                        AutoViewSize = false,
                        FontSize = 11.5f,
                        BackgroundColor = new Color(34, 42, 58, 230),
                        HoverBackgroundColor = new Color(52, 66, 90, 240),
                        PressedBackgroundColor = new Color(24, 30, 42, 245),
                        BorderColor = new Color(108, 126, 158, 200),
                        BorderThickness = 1,
                        TextColor = new Color(235, 224, 194),
                        Visible = false
                    };
                    qBtn.Click += (_, _) =>
                    {
                        _chatInput.Value = phrase;
                        _suppressNextEnter = false;
                        ProcessEnterKey();
                    };
                    _mobileQuickPhraseButtons[i] = qBtn;
                    Controls.Add(qBtn);
                }
            }

            // --- Buttons --------------------------------------------------------------

            // Type Buttons (Normal, Party, Guild, Gens)
            for (int i = 0; i < _typeButtons.Length; i++)
            {
                _typeButtons[i] = CreateButton(INPUT_TYPE_START_X + i * BUTTON_WIDTH, 0,
                                               s_typeButtonTextures[i], $"TypeBtn_{i}");
                int typeIdx = i;
                _typeButtons[i].Click += (s, e) =>
                {
                    SetInputType((InputMessageType)typeIdx);
                    SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav"); // Play sound on click.
                };
                Controls.Add(_typeButtons[i]);
            }

            // Whisper-Lock
            _whisperToggleButton = CreateButton(BLOCK_WHISPER_START_X, 0,
                                                s_toggleButtonTextures[0], "WhisperToggle");
            _whisperToggleButton.Click += (s, e) =>
            {
                ToggleWhisperLock();
                SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav"); // Play sound on click.
            };
            Controls.Add(_whisperToggleButton);

            // System-Messages ON/OFF
            _systemToggleButton = CreateButton(SYSTEM_ON_START_X, 0,
                                               s_toggleButtonTextures[1], "SystemToggle");
            _systemToggleButton.Click += (s, e) =>
            {
                ToggleSystemMessages();
                SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav"); // Play sound on click.
            };
            Controls.Add(_systemToggleButton);

            // Chat-Log ON/OFF
            _chatLogToggleButton = CreateButton(CHATLOG_ON_START_X, 0,
                                                s_toggleButtonTextures[2], "ChatLogToggle");
            _chatLogToggleButton.Click += (s, e) =>
            {
                ToggleChatLogVisibility();
                SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav"); // Play sound on click.
            };
            Controls.Add(_chatLogToggleButton);

            // Show / hide frame (scrollbar, resize etc.)
            _frameToggleButton = CreateButton(FRAME_ON_START_X, 0,
                                              s_toggleButtonTextures[3], "FrameToggle");
            _frameToggleButton.Click += (s, e) =>
            {
                _chatLogWindowRef.ToggleFrame();
                SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav"); // Play sound on click.
            };
            Controls.Add(_frameToggleButton);

            // Size-cycle (F4)
            _sizeButton = CreateButton(FRAME_RESIZE_START_X, 0,
                                       s_toggleButtonTextures[4], "SizeButton");
            _sizeButton.Click += (s, e) =>
            {
                _chatLogWindowRef.CycleSize();
                SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav"); // Play sound on click.
            };
            Controls.Add(_sizeButton);

            // Transparency-cycle
            _transparencyButton = CreateButton(TRANSPARENCY_START_X, 0,
                                               s_toggleButtonTextures[5], "AlphaButton");
            _transparencyButton.Click += (s, e) =>
            {
                _chatLogWindowRef.CycleBackgroundAlpha();
                SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav"); // Play sound on click.
            };
            Controls.Add(_transparencyButton);

            // Subscribe to EnterKeyPressed event
            _chatInput.EnterKeyPressed += (s, e) =>
            {
                if (_suppressNextEnter)
                {
                    _suppressNextEnter = false; // consume the suppression flag first

                    // If after consuming suppression, the input field is truly empty (and whisper not active or empty)
                    // then this Enter press (which was originally to open the chat) should now close it.
                    if (string.IsNullOrEmpty(_chatInput.Value.Trim()) &&
                        (!_isWhisperSendMode || string.IsNullOrEmpty(_whisperIdInput.Value.Trim())))
                    {
                        Hide();
                        if (Scene != null) Scene.ConsumeKeyboardEnter(); // explicitly consume
                    }
                    // If text was entered after opening and before this Enter, do nothing; suppression worked.
                }
                else
                {
                    // Normal Enter press, not suppressed. Let ProcessEnterKey decide to send or hide.
                    ProcessEnterKey();
                }
            };

            // Load textures for all children.
            await base.Load(); // This initializes children, including loading their textures.

            // Initial visual state update.
            UpdateVisualStates();
            ApplyThemeLayout();
        }

        private void ApplyThemeLayout()
        {
            if (IsMobileTouch)
            {
                Point mobileSize = new Point(480, 118);
                ViewSize = mobileSize;
                ControlSize = mobileSize;

                if (_background == null || _chatInput == null)
                    return;

                _background.ViewSize = mobileSize;
                _background.Visible = false;

                int btnH = 30;
                int btnW = 48;
                int gap = 4;
                for (int i = 0; i < _typeButtons.Length; i++)
                {
                    _typeButtons[i].X = 8 + i * (btnW + gap);
                    _typeButtons[i].Y = 6;
                    _typeButtons[i].ViewSize = new Point(btnW, btnH);
                    _typeButtons[i].TileWidth = btnW;
                    _typeButtons[i].TileHeight = btnH;
                }

                SpriteControl[] mBtns =
                {
                    _whisperToggleButton, _systemToggleButton, _chatLogToggleButton,
                    _frameToggleButton, _sizeButton, _transparencyButton
                };
                int extraStartX = 8 + _typeButtons.Length * (btnW + gap) + 4;
                for (int i = 0; i < mBtns.Length; i++)
                {
                    mBtns[i].X = extraStartX + i * (34 + 3);
                    mBtns[i].Y = 6;
                    mBtns[i].ViewSize = new Point(34, btnH);
                    mBtns[i].TileWidth = 34;
                    mBtns[i].TileHeight = btnH;
                }

                if (_mobileCloseButton != null)
                {
                    _mobileCloseButton.X = mobileSize.X - 42;
                    _mobileCloseButton.Y = 6;
                    _mobileCloseButton.ViewSize = new Point(34, btnH);
                    _mobileCloseButton.ControlSize = _mobileCloseButton.ViewSize;
                }

                // Row 2: 1-tap quick chat phrases
                if (_mobileQuickPhraseButtons != null && _mobileQuickPhraseButtons.Length > 0)
                {
                    int qGap = 6;
                    int qCount = _mobileQuickPhraseButtons.Length;
                    int qW = (mobileSize.X - 16 - qGap * (qCount - 1)) / qCount;
                    for (int i = 0; i < qCount; i++)
                    {
                        var qBtn = _mobileQuickPhraseButtons[i];
                        qBtn.X = 8 + i * (qW + qGap);
                        qBtn.Y = 42;
                        qBtn.ViewSize = new Point(qW, 28);
                        qBtn.ControlSize = qBtn.ViewSize;
                    }
                }

                if (_mobileSendButton != null)
                {
                    _mobileSendButton.X = mobileSize.X - 76;
                    _mobileSendButton.Y = 76;
                    _mobileSendButton.ViewSize = new Point(68, 34);
                    _mobileSendButton.ControlSize = _mobileSendButton.ViewSize;
                }

                _whisperIdInput.X = 8;
                _whisperIdInput.Y = 76;
                _whisperIdInput.ViewSize = new Point(108, 34);
                _whisperIdInput.ControlSize = _whisperIdInput.ViewSize;
                _whisperIdInput.FontSize = 13f;
                _whisperIdInput.BackgroundColor = new Color(22, 26, 36, 235);
                _whisperIdInput.TextColor = new Color(255, 224, 144);

                int chatX = _isWhisperSendMode ? 122 : 8;
                int chatW = (mobileSize.X - 82) - chatX;
                _chatInput.X = chatX;
                _chatInput.Y = 76;
                _chatInput.ViewSize = new Point(Math.Max(120, chatW), 34);
                _chatInput.ControlSize = _chatInput.ViewSize;
                _chatInput.FontSize = 13f;
                _chatInput.BackgroundColor = new Color(22, 26, 36, 235);
                _chatInput.TextColor = Color.White;
                return;
            }

            Point size = IsSeason6
                ? UiThemeManager.Current.Metrics.ChatInputSize
                : new Point(CHATBOX_WIDTH, CHATBOX_HEIGHT);
            ViewSize = size;
            ControlSize = size;

            if (_background == null || _chatInput == null)
                return;

            _background.ViewSize = size;
            _background.Visible = !IsSeason6;

            if (!IsSeason6)
            {
                _chatInput.X = 72;
                _chatInput.Y = 30;
                _chatInput.ViewSize = new Point(176, 14);
                _chatInput.FontSize = 10f;
                _whisperIdInput.X = 5;
                _whisperIdInput.Y = 30;
                _whisperIdInput.ViewSize = new Point(60, 14);
                for (int i = 0; i < _typeButtons.Length; i++)
                {
                    _typeButtons[i].X = INPUT_TYPE_START_X + i * BUTTON_WIDTH;
                    _typeButtons[i].Y = 0;
                    _typeButtons[i].ViewSize = new Point(BUTTON_WIDTH, BUTTON_HEIGHT);
                }
                _whisperToggleButton.X = BLOCK_WHISPER_START_X;
                _systemToggleButton.X = SYSTEM_ON_START_X;
                _chatLogToggleButton.X = CHATLOG_ON_START_X;
                _frameToggleButton.X = FRAME_ON_START_X;
                _sizeButton.X = FRAME_RESIZE_START_X;
                _transparencyButton.X = TRANSPARENCY_START_X;
                return;
            }

            _chatInput.X = 10;
            _chatInput.Y = 34;
            _chatInput.ViewSize = new Point(size.X - 20, 18);
            _chatInput.FontSize = 11f;
            _chatInput.BackgroundColor = Color.Transparent;
            _chatInput.TextColor = ModernHudTheme.TextWhite;
            _whisperIdInput.X = 10;
            _whisperIdInput.Y = 34;
            _whisperIdInput.ViewSize = new Point(105, 18);
            _whisperIdInput.FontSize = 11f;
            _whisperIdInput.BackgroundColor = Color.Transparent;
            _whisperIdInput.TextColor = ModernHudTheme.TextGray;

            int buttonWidth = 39;
            int buttonHeight = 24;
            int buttonGap = 2;
            for (int i = 0; i < _typeButtons.Length; i++)
            {
                _typeButtons[i].X = 6 + i * (buttonWidth + buttonGap);
                _typeButtons[i].Y = 5;
                _typeButtons[i].ViewSize = new Point(buttonWidth, buttonHeight);
                _typeButtons[i].TileWidth = buttonWidth;
                _typeButtons[i].TileHeight = buttonHeight;
            }

            SpriteControl[] buttons =
            {
                _whisperToggleButton, _systemToggleButton, _chatLogToggleButton,
                _frameToggleButton, _sizeButton, _transparencyButton
            };
            for (int i = 0; i < buttons.Length; i++)
            {
                buttons[i].X = 6 + (_typeButtons.Length + i) * (buttonWidth + buttonGap);
                buttons[i].Y = 5;
                buttons[i].ViewSize = new Point(buttonWidth, buttonHeight);
                buttons[i].TileWidth = buttonWidth;
                buttons[i].TileHeight = buttonHeight;
            }
        }

        private SpriteControl CreateButton(int x, int y, string texturePath, string name)
        {
            return new SpriteControl
            {
                X = x,
                Y = y,
                TexturePath = texturePath,
                TileWidth = BUTTON_WIDTH,
                TileHeight = BUTTON_HEIGHT,
                ViewSize = new Point(BUTTON_WIDTH, BUTTON_HEIGHT),
                BlendState = BlendState.AlphaBlend, // Use AlphaBlend for JPG/TGA with potential transparency.
                Interactive = true,
                Name = name,
                Visible = false // Start hidden, shown based on parent's state.
            };
        }

        public void Show()
        {
            Visible = true;
            BringToFront();
            if (IsMobileTouch)
            {
                ApplyThemeLayout();
                X = Math.Max(UiScaler.SafeInsetLeft + 12, (UiScaler.VirtualSize.X - ViewSize.X) / 2);
                Y = Math.Max(80, UiScaler.VirtualSize.Y - ViewSize.Y - 122);
                // Auto-expand scrollable chat history panel right above the input bar on mobile.
                _chatLogWindowRef.ShowFrame(true);
                _chatLogWindowRef.BringToFront();
                BringToFront();
            }
            _chatInput.Visible = true;
            _whisperIdInput.Visible = _isWhisperSendMode;
            if (_mobileSendButton != null) _mobileSendButton.Visible = true;
            if (_mobileCloseButton != null) _mobileCloseButton.Visible = true;
            if (_mobileQuickPhraseButtons != null)
                foreach (var qb in _mobileQuickPhraseButtons) qb.Visible = true;

            _suppressNextEnter = !TextFieldControl.UsesNativeModalInput;
            foreach (var btn in GetAllButtons()) btn.Visible = true;

            _chatInput.Value = string.Empty; // Clear text on show.
            if (!TextFieldControl.UsesNativeModalInput)
            {
                _chatInput.Focus();
                Scene.FocusControl = _chatInput;
            }
            _chatInput.MoveCursorToEnd();

            // Reset history navigation.
            _currentChatHistoryIndex = _chatHistory.Count;
            _currentWhisperHistoryIndex = _whisperIdHistory.Count;

            UpdateVisualStates();

            // Play sound on opening.
            SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
        }

        public void StartWhisperTo(string targetName)
        {
            if (string.IsNullOrWhiteSpace(targetName))
            {
                return;
            }

            if (!Visible)
            {
                Show();
            }

            _isWhisperSendMode = true;
            _whisperIdInput.Visible = true;
            _whisperIdInput.Value = targetName;
            UpdateVisualStates();

            _whisperIdInput.Blur();
            if (!TextFieldControl.UsesNativeModalInput)
            {
                _chatInput.Focus();
                if (Scene != null)
                {
                    Scene.FocusControl = _chatInput;
                }
            }
            _chatInput.MoveCursorToEnd();
        }

        public void Hide()
        {
            Visible = false;
            if (IsMobileTouch && _chatLogWindowRef.IsFrameVisible)
            {
                _chatLogWindowRef.ShowFrame(false);
            }
            _chatInput.Visible = false;
            _whisperIdInput.Visible = false;
            if (_mobileSendButton != null) _mobileSendButton.Visible = false;
            if (_mobileCloseButton != null) _mobileCloseButton.Visible = false;
            if (_mobileQuickPhraseButtons != null)
                foreach (var qb in _mobileQuickPhraseButtons) qb.Visible = false;
            foreach (var btn in GetAllButtons()) btn.Visible = false;

            if (Scene.FocusControl == _chatInput || Scene.FocusControl == _whisperIdInput)
            {
                Scene.FocusControl = null; // Remove focus.
            }

            // Play sound on closing.
            SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
        }

        public override void Update(GameTime gameTime)
        {
            if (!Visible) return;

            base.Update(gameTime); // Update children (buttons, text fields).
            HandleKeyboardInput();
            UpdateVisualStates(); // Keep visual state consistent.
        }

        private void HandleKeyboardInput()
        {
            if (!Visible) return;

            var keyboard = MuGame.Instance.Keyboard;
            var prevKeyboard = MuGame.Instance.PrevKeyboard;

            // Handle Enter key FIRST (with suppression of the first Enter after Show) ---
            // This allows Enter to close an empty chat even if the container has focus.
            if (keyboard.IsKeyDown(Keys.Enter) && prevKeyboard.IsKeyUp(Keys.Enter))
            {
                if (_suppressNextEnter)
                {
                    _suppressNextEnter = false;
                }
                else
                {
                    ProcessEnterKey();
                    // After Enter, usually focus is lost or window closes, so further key processing might not be needed.
                    // However, if ProcessEnterKey decided not to close, other keys might still be relevant.
                    // For safety, we can return here if Enter was the action.
                    return;
                }
            }

            // --- Handle Escape key to hide the chat box ---
            if (keyboard.IsKeyDown(Keys.Escape) && prevKeyboard.IsKeyUp(Keys.Escape))
            {
                Hide();
                return;
            }

            // proceed with other inputs only if input fields have focus.
            bool chatFocus = Scene.FocusControl == _chatInput;
            bool whisperFocus = Scene.FocusControl == _whisperIdInput && _whisperIdInput.Visible;

            if (!chatFocus && !whisperFocus) // only proceed if one of the text fields has focus
                return; // neither text field has focus, don't process Tab, Up, Down, F-keys related to chat functionality

            // --- Tab key to switch focus between input fields ---
            if (keyboard.IsKeyDown(Keys.Tab) && prevKeyboard.IsKeyUp(Keys.Tab))
            {
                if (_isWhisperSendMode)
                {
                    if (chatFocus)
                    {
                        _chatInput.Blur();
                        _whisperIdInput.Focus();
                        Scene.FocusControl = _whisperIdInput;
                        _whisperIdInput.MoveCursorToEnd();
                    }
                    else if (whisperFocus)
                    {
                        _whisperIdInput.Blur();
                        _chatInput.Focus();
                        Scene.FocusControl = _chatInput;
                        _chatInput.MoveCursorToEnd();
                    }
                }
            }
            // --- Navigate message history ---
            else if (keyboard.IsKeyDown(Keys.Up) && prevKeyboard.IsKeyUp(Keys.Up))
            {
                NavigateHistory(-1);
            }
            else if (keyboard.IsKeyDown(Keys.Down) && prevKeyboard.IsKeyUp(Keys.Down))
            {
                NavigateHistory(1);
            }
            // --- Toggle whisper mode ---
            else if (keyboard.IsKeyDown(Keys.F3) && prevKeyboard.IsKeyUp(Keys.F3))
            {
                ToggleWhisperSendMode();
                SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
            }
            // --- Cycle chat size ---
            else if (keyboard.IsKeyDown(Keys.F4) && prevKeyboard.IsKeyUp(Keys.F4))
            {
                if (_chatLogWindowRef.IsFrameVisible)
                {
                    _chatLogWindowRef.CycleSize();
                    SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                }
            }
            // --- Toggle chat frame ---
            else if (keyboard.IsKeyDown(Keys.F5) && prevKeyboard.IsKeyUp(Keys.F5))
            {
                _chatLogWindowRef.ToggleFrame();
                SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
            }
        }

        private void ProcessEnterKey()
        {
            long currentTime = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            if (currentTime - _lastChatTime < ChatCooldownMs)
            {
                // Optional: Show a message "Please wait before sending another message."
                // For now, just prevent sending and potentially re-show the input if hidden.
                if (!Visible)
                {
                    Show();
                }
                _logger.LogDebug("Chat cooldown active, message blocked.");
                return;
            }

            string messageText = _chatInput.Value.Trim();
            string whisperTarget = _whisperIdInput.Value.Trim();

            // If both inputs are empty, just hide/show the box.
            if (string.IsNullOrEmpty(messageText) && (string.IsNullOrEmpty(whisperTarget) || !_isWhisperSendMode))
            {
                if (!Visible)
                {
                    Show();
                }
                else
                {
                    Hide();
                    if (Scene != null) Scene.ConsumeKeyboardEnter();
                }
                return;
            }

            // --- Remove direct NetworkManager usage, use event instead ---
            if (_isWhisperSendMode && !string.IsNullOrEmpty(whisperTarget))
            {
                if (string.IsNullOrEmpty(messageText))
                {
                    Hide();
                    if (Scene != null) Scene.ConsumeKeyboardEnter();
                    return;
                }
                finalType = MessageType.Whisper;
                AddWhisperIdHistory(whisperTarget);
                MessageSendRequested?.Invoke(this, new ChatMessageEventArgs(messageText, finalType, whisperTarget));
            }
            else
            {
                if (string.IsNullOrEmpty(messageText))
                {
                    Hide();
                    if (Scene != null) Scene.ConsumeKeyboardEnter();
                    return;
                }
                string messageToSend = messageText;
                // Check for explicit prefixes FIRST.
                if (messageText.StartsWith("~"))
                {
                    finalType = MessageType.Chat;
                    messageToSend = messageText.Substring(1);
                }
                else if (messageText.StartsWith("@"))
                {
                    finalType = MessageType.Guild;
                    messageToSend = messageText.Substring(1);
                }
                else if (messageText.StartsWith("$"))
                {
                    finalType = MessageType.Gens;
                    messageToSend = messageText.Substring(1);
                }
                else
                {
                    finalType = (MessageType)_currentInputType;
                    if (finalType == MessageType.Party) messageToSend = "~" + messageText;
                    else if (finalType == MessageType.Guild) messageToSend = "@" + messageText;
                    else if (finalType == MessageType.Gens) messageToSend = "$" + messageText;
                }
                MessageSendRequested?.Invoke(this, new ChatMessageEventArgs(messageToSend, finalType));
            }

            // Add to chat history (only the message text, not the prefix).
            AddChatHistory(messageText); // Add original text without prefix.

            // Clear input and hide AFTER ensuring the send task is initiated.
            _chatInput.Value = "";
            Hide();
            if (Scene != null) Scene.ConsumeKeyboardEnter();

            // Update cooldown timer AFTER successful send attempt initiation.
            _lastChatTime = currentTime;

            // Optional: Await the send task if you need confirmation, but usually UI shouldn't block.
        }

        private void NavigateHistory(int direction)
        {
            bool chatFocus = Scene.FocusControl == _chatInput;
            bool whisperFocus = Scene.FocusControl == _whisperIdInput && _whisperIdInput.Visible;

            if (chatFocus && _chatHistory.Count > 0)
            {
                _currentChatHistoryIndex = Math.Clamp(_currentChatHistoryIndex + direction, 0, _chatHistory.Count);
                _chatInput.Value = (_currentChatHistoryIndex < _chatHistory.Count) ? _chatHistory[_currentChatHistoryIndex] : "";
                _chatInput.MoveCursorToEnd();
            }
            else if (whisperFocus && _whisperIdHistory.Count > 0)
            {
                _currentWhisperHistoryIndex = Math.Clamp(_currentWhisperHistoryIndex + direction, 0, _whisperIdHistory.Count);
                _whisperIdInput.Value = (_currentWhisperHistoryIndex < _whisperIdHistory.Count) ? _whisperIdHistory[_currentWhisperHistoryIndex] : "";
                _whisperIdInput.MoveCursorToEnd();
            }
        }

        private void AddChatHistory(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            _chatHistory.Remove(text); // Remove duplicates.
            _chatHistory.Add(text);
            if (_chatHistory.Count > MAX_CHAT_HISTORY)
            {
                _chatHistory.RemoveAt(0);
            }
            _currentChatHistoryIndex = _chatHistory.Count; // Reset index to bottom.
        }

        private void AddWhisperIdHistory(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return;
            _whisperIdHistory.Remove(id); // Remove duplicates.
            _whisperIdHistory.Add(id);
            if (_whisperIdHistory.Count > MAX_WHISPER_HISTORY)
            {
                _whisperIdHistory.RemoveAt(0);
            }
            _currentWhisperHistoryIndex = _whisperIdHistory.Count; // Reset index to bottom.
        }

        private void SetInputType(InputMessageType type)
        {
            if (_currentInputType != type)
            {
                _currentInputType = type;
                UpdateVisualStates();
            }
        }

        private void ToggleWhisperLock()
        {
            _isWhisperLocked = !_isWhisperLocked;
            UpdateVisualStates();
        }

        private void ToggleWhisperSendMode()
        {
            _isWhisperSendMode = !_isWhisperSendMode;
            _whisperIdInput.Visible = _isWhisperSendMode;

            if (_isWhisperSendMode && Visible)
            {
                _chatInput.Blur();
                _whisperIdInput.Focus();
                Scene.FocusControl = _whisperIdInput;
                _whisperIdInput.MoveCursorToEnd();
            }
            else if (!_isWhisperSendMode && Visible)
            {
                _whisperIdInput.Blur();
                _chatInput.Focus();
                Scene.FocusControl = _chatInput;
                _chatInput.MoveCursorToEnd();
            }
        }

        private void ToggleSystemMessages()
        {
            // This state is managed by ChatLogWindow, but we keep the button visual update.
            bool newState = !_chatLogWindowRef.IsSysMsgVisible;
            _chatLogWindowRef.ShowSystemMessages(newState);
            UpdateVisualStates();
        }

        private void ToggleChatLogVisibility()
        {
            // This state is managed by ChatLogWindow.
            bool newState = !_chatLogWindowRef.IsChatLogVisible;
            _chatLogWindowRef.ShowChatLogMessages(newState);
            UpdateVisualStates();
        }

        private void UpdateVisualStates()
        {
            if (!Visible) return;

            for (int i = 0; i < _typeButtons.Length; i++)
                _typeButtons[i].Visible = true;

            _whisperToggleButton.Visible = true;
            _systemToggleButton.Visible = true;
            _chatLogToggleButton.Visible = true;
            _frameToggleButton.Visible = true;

            bool showFrameButtons = _chatLogWindowRef.IsFrameVisible;
            _sizeButton.Visible = showFrameButtons;
            _transparencyButton.Visible = showFrameButtons;

            _whisperIdInput.Visible = _isWhisperSendMode;
        }

        // Helper to get all buttons for visibility toggling.
        private IEnumerable<SpriteControl> GetAllButtons()
        {
            foreach (var btn in _typeButtons) yield return btn;
            yield return _whisperToggleButton;
            yield return _systemToggleButton;
            yield return _chatLogToggleButton;
            yield return _frameToggleButton;
            yield return _sizeButton;
            yield return _transparencyButton;
        }

        private static void DrawDisabledOverlay(SpriteControl btn)
        {
            var sb = GraphicsManager.Instance.Sprite;
            sb.Draw(GraphicsManager.Instance.Pixel, btn.DisplayRectangle, Color.Black * 0.55f);
        }

        public override void Draw(GameTime gameTime)
        {
            if (!Visible)
                return;

            if (IsSeason6 || IsMobileTouch)
            {
                DrawSeason6();
                if (IsMobileTouch)
                {
                    if (_mobileQuickPhraseButtons != null)
                        foreach (var qb in _mobileQuickPhraseButtons) qb.Draw(gameTime);
                    _mobileSendButton?.Draw(gameTime);
                    _mobileCloseButton?.Draw(gameTime);
                }
                return;
            }

            base.Draw(gameTime);

            var sb = GraphicsManager.Instance.Sprite;

            for (int i = 0; i < _typeButtons.Length; i++)
            {
                if (i != (int)_currentInputType)
                    DrawDisabledOverlay(_typeButtons[i]);
            }

            if (!_isWhisperLocked) DrawDisabledOverlay(_whisperToggleButton);
            if (!_chatLogWindowRef.IsSysMsgVisible) DrawDisabledOverlay(_systemToggleButton);
            if (!_chatLogWindowRef.IsChatLogVisible) DrawDisabledOverlay(_chatLogToggleButton);
            if (!_chatLogWindowRef.IsFrameVisible) DrawDisabledOverlay(_frameToggleButton);

            if (!_isWhisperSendMode && _whisperIdInput != null)
            {
                sb.Draw(
                    GraphicsManager.Instance.Pixel,
                    _whisperIdInput.DisplayRectangle,
                    Color.Black * 0.5f);
            }
        }

        private void DrawSeason6()
        {
            SpriteBatch spriteBatch = GraphicsManager.Instance.Sprite;
            Texture2D pixel = GraphicsManager.Instance.Pixel;
            SpriteFont font = GraphicsManager.Instance.Font;
            if (spriteBatch == null || pixel == null || font == null)
                return;

            Rectangle panel = DisplayRectangle;
            spriteBatch.Draw(pixel, panel, ModernHudTheme.BorderOuter * Alpha);
            Rectangle inner = new(panel.X + 1, panel.Y + 1,
                Math.Max(1, panel.Width - 2), Math.Max(1, panel.Height - 2));
            UiDrawHelper.DrawVerticalGradient(spriteBatch, inner,
                ModernHudTheme.BgDark * Alpha, ModernHudTheme.BgDarkest * Alpha);
            spriteBatch.Draw(pixel, new Rectangle(inner.X + 2, inner.Y + 2,
                Math.Max(1, inner.Width - 4), 1), ModernHudTheme.Accent * 0.8f * Alpha);

            SpriteControl[] buttons =
            {
                _typeButtons[0], _typeButtons[1], _typeButtons[2], _typeButtons[3],
                _whisperToggleButton, _systemToggleButton, _chatLogToggleButton,
                _frameToggleButton, _sizeButton, _transparencyButton
            };
            string[] labels = Localization.Loc.IsChinese && IsMobileTouch
                ? new[] { "综合", "组队", "战盟", "家族", "密", "系", "聊", "框", "高", "透" }
                : new[] { "ALL", "PT", "G", "GEN", "W", "SYS", "LOG", "FR", "SZ", "A" };
            for (int i = 0; i < buttons.Length; i++)
            {
                if (!buttons[i].Visible)
                    continue;
                Rectangle rect = buttons[i].DisplayRectangle;
                bool selected = i switch
                {
                    0 or 1 or 2 or 3 => i == (int)_currentInputType,
                    4 => _isWhisperLocked,
                    5 => _chatLogWindowRef.IsSysMsgVisible,
                    6 => _chatLogWindowRef.IsChatLogVisible,
                    7 => _chatLogWindowRef.IsFrameVisible,
                    _ => false
                };
                Color fill = selected ? ModernHudTheme.AccentDim : ModernHudTheme.SlotBg;
                UiDrawHelper.DrawPanel(spriteBatch, rect, fill,
                    selected ? ModernHudTheme.Accent : ModernHudTheme.BorderInner,
                    ModernHudTheme.BorderOuter);
                Vector2 labelSize = font.MeasureString(labels[i]) * 0.34f;
                spriteBatch.DrawString(font, labels[i],
                    new Vector2(rect.Center.X - labelSize.X / 2f, rect.Center.Y - labelSize.Y / 2f),
                    ModernHudTheme.TextWhite * Alpha, 0f, Vector2.Zero, 0.34f,
                    SpriteEffects.None, 0f);
            }

            DrawSeason6Field(spriteBatch, font, _whisperIdInput, _whisperIdInput.Value,
                !_isWhisperSendMode, ModernHudTheme.TextGray);
            DrawSeason6Field(spriteBatch, font, _chatInput, _chatInput.Value,
                false, ModernHudTheme.TextWhite);
        }

        private static void DrawSeason6Field(SpriteBatch spriteBatch, SpriteFont font,
            TextFieldControl field, string text, bool hidden, Color color)
        {
            if (hidden || field == null || !field.Visible)
                return;
            Rectangle rect = field.DisplayRectangle;
            spriteBatch.Draw(GraphicsManager.Instance.Pixel, rect, ModernHudTheme.SlotBg * 0.9f);
            spriteBatch.Draw(GraphicsManager.Instance.Pixel,
                new Rectangle(rect.X, rect.Y, rect.Width, 1), ModernHudTheme.BorderInner);
            string value = string.IsNullOrEmpty(text) ? (field.Placeholder ?? "") : text;
            Color drawColor = string.IsNullOrEmpty(text) ? new Color(155, 165, 182) : color;
            if (!string.IsNullOrEmpty(text) && field.MaskValue)
                value = new string('•', value.Length);
            float fontScale = IsMobileTouch ? 0.56f : 0.42f;
            float textY = IsMobileTouch ? rect.Y + (rect.Height - font.LineSpacing * fontScale) * 0.5f : rect.Y + 2;
            spriteBatch.DrawString(font, value, new Vector2(rect.X + 8, textY),
                drawColor, 0f, Vector2.Zero, fontScale, SpriteEffects.None, 0f);
        }

        public override bool OnClick()
        {
            // If the main chat input box area is clicked (not a button within it),
            // and it's visible, set focus to the chat input field.
            if (Visible && _chatInput != null && _chatInput.Visible)
            {
                _chatInput.Focus(); // this will also set Scene.FocusControl
            }
            return base.OnClick(); // allow base to fire Click event if any subscribers
        }
    }
}
