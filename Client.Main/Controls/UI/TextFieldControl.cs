using Client.Main.Content;
using Client.Main.Controllers;
using Client.Main.Helpers;
using Client.Main.Models;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using System;
using System.Text;
using System.Threading.Tasks;
using System.Collections.Generic;
using Microsoft.Extensions.Logging;

namespace Client.Main.Controls.UI
{
    public enum TextFieldSkin
    {
        Flat,
        NineSlice
    }

    public class TextFieldControl : UIControl, IUiTexturePreloadable
    {
        public static Type ControlType = typeof(TextFieldControl);

        public static TextFieldControl Create()
        {
            return (TextFieldControl)Activator.CreateInstance(ControlType, true);
        }

        protected readonly StringBuilder _inputText = new();
        private double _cursorBlinkTimer;
        private bool _showCursor;
        private float _scrollOffset;
        private string _cachedValue = string.Empty;
        private string _cachedMaskedValue = string.Empty;
        private bool _textCacheDirty;
        private bool _scrollMetricsDirty = true;
        private int _scrollMetricsWidth = -1;
        private float _scrollMetricsFontSize = float.NaN;
        private bool _scrollMetricsMaskValue;

        private const int TextMargin = 5;
        private const int CursorBlinkInterval = 500;

        private Texture2D[] _nineSlice = new Texture2D[9];
        private Task _nineSliceLoadTask;
        private static readonly string[] s_nineSliceSuffixes =
        {
            "01", "02", "03", "04", "05", "06", "07", "08", "09"
        };
        private static readonly RasterizerState s_scissorRasterizerState = new()
        {
            ScissorTestEnable = true
        };

        private static readonly ILogger _logger = MuGame.AppLoggerFactory?.CreateLogger<TextFieldControl>();

        public TextFieldSkin Skin { get; set; } = TextFieldSkin.Flat;
        public Color TextColor { get; set; } = Color.White;
        public float FontSize { get; set; } = 12f;
        public bool IsFocused { get; private set; }
        public string Label { get; set; }
        public string Placeholder { get; set; }
        public bool NumericOnly { get; set; }
        public bool ShowQuickZenButtons { get; set; }

        /// <summary>True on mobile platforms where TextFieldControl opens a native modal input dialog.</summary>
        public static bool UsesNativeModalInput => ControlType != typeof(TextFieldControl);

        public string Value
        {
            get => GetCachedValue();
            set
            {
                _inputText.Clear();
                _inputText.Append(value ?? string.Empty);
                _caret = _inputText.Length;
                MarkTextChanged();
                MoveCursorToEnd();
            }
        }

        public bool MaskValue { get; set; }

        /// <summary>
        /// When enabled, Left/Right/Home/End move a caret and typing, Backspace and Delete edit at the caret.
        /// Off by default: the field then only appends at the end, as before.
        /// </summary>
        public bool EnableCaretNavigation { get; set; }

        private int _caret;

        /// <summary>Caret position (0..Value.Length); always the end when caret navigation is off.</summary>
        public int CaretIndex
        {
            get => EnableCaretNavigation ? Math.Clamp(_caret, 0, _inputText.Length) : _inputText.Length;
            set => _caret = Math.Clamp(value, 0, _inputText.Length);
        }

        /// <summary>Inserts text at the caret (at the end when caret navigation is off).</summary>
        public void InsertAtCaret(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            int index = CaretIndex;
            _inputText.Insert(index, text);
            _caret = index + text.Length;
            MarkTextChanged();
            UpdateScrollOffset();
            ValueChanged?.Invoke(this, EventArgs.Empty);
        }
        public event EventHandler ValueChanged;
        public event EventHandler EnterKeyPressed;
        public event EventHandler TabKeyPressed;

#if !ANDROID && !IOS
        private readonly Queue<(char Character, Keys Key)> _pendingTextInputs = new();
        private readonly Queue<Keys> _pendingKeyDowns = new();
        private bool _windowEventsSubscribed;
        private bool _eventCtrlDown;
        private bool _eventShiftDown;
        private bool _eventAltDown;
#endif

        protected TextFieldControl()
        {
            AutoViewSize = false;
            ViewSize = new Point(176, 14);
            Interactive = true;
            IsFocused = false;
        }

        public IEnumerable<string> GetPreloadTexturePaths()
        {
            if (Skin != TextFieldSkin.NineSlice)
                yield break;

            for (int i = 0; i < s_nineSliceSuffixes.Length; i++)
            {
                yield return $"Interface/GFx/textbg{s_nineSliceSuffixes[i]}.ozd";
            }
        }

        public override async Task Load()
        {
            await base.Load();

            if (Skin == TextFieldSkin.NineSlice)
                await EnsureNineSliceLoadedAsync();
        }

        protected override void OnThemeChanged(UiThemeChangedEventArgs e)
        {
            base.OnThemeChanged(e);

            // A field can change from the procedural Classic skin back to the original
            // nine-slice skin while the scene is alive. Load those assets once in the
            // background so the Modern renderer does not remain on its flat fallback.
            if (e.Current.Id == UiThemeId.Modern && Status == GameControlStatus.Ready)
                _ = EnsureNineSliceLoadedAsync();
        }

        private Task EnsureNineSliceLoadedAsync()
        {
            if (_nineSlice[0] != null)
                return Task.CompletedTask;

            return _nineSliceLoadTask ??= LoadNineSliceAsync();
        }

        private async Task LoadNineSliceAsync()
        {
            for (int i = 0; i < s_nineSliceSuffixes.Length; i++)
            {
                if (_nineSlice[i] == null)
                {
                    _nineSlice[i] = await TextureLoader.Instance.PrepareAndGetTexture(
                        $"Interface/GFx/textbg{s_nineSliceSuffixes[i]}.ozd");
                }
            }
        }

        public override void OnFocus()
        {
            if (IsFocused) return;
            base.OnFocus();
            IsFocused = true;
            _showCursor = true;
            _cursorBlinkTimer = 0;
            if (Scene != null) Scene.FocusControl = this;

#if !ANDROID && !IOS
            SubscribeWindowInput();
#endif
            _logger?.LogDebug("TextFieldControl: OnFocus called.");
        }

        public override void OnBlur()
        {
            if (!IsFocused) return;
            base.OnBlur();
            IsFocused = false;
            _showCursor = false;
            _cursorBlinkTimer = 0;
            if (Scene != null && Scene.FocusControl == this)
                Scene.FocusControl = null;

#if !ANDROID && !IOS
            UnsubscribeWindowInput();
#endif
            _logger?.LogDebug("TextFieldControl: OnBlur called. Unsubscribing from TextInput.");
        }

        public override void Dispose()
        {
#if !ANDROID && !IOS
            UnsubscribeWindowInput();
#endif
            base.Dispose();
        }

        public new void Focus() => OnFocus();
        public new void Blur() => OnBlur();

        public void MoveCursorToEnd()
        {
            UpdateScrollOffset();
            if (IsFocused)
            {
                _showCursor = true;
                _cursorBlinkTimer = 0;
            }
        }

        protected void UpdateScrollOffset()
        {
            SpriteFont font = GraphicsManager.GetUiFont(FontSize, out float scaleFactor);
            if (font == null) return;

            string textToDisplay = GetDisplayText();
            var textWidth = font.MeasureString(textToDisplay).X * scaleFactor;
            float maxVisibleWidth = DisplayRectangle.Width - TextMargin * 2;

            _scrollOffset = textWidth > maxVisibleWidth ? textWidth - maxVisibleWidth : 0;
            _scrollMetricsDirty = false;
            _scrollMetricsWidth = DisplayRectangle.Width;
            _scrollMetricsFontSize = FontSize;
            _scrollMetricsMaskValue = MaskValue;
        }

        private void EnsureScrollOffsetCurrent()
        {
            if (_scrollMetricsDirty ||
                _scrollMetricsWidth != DisplayRectangle.Width ||
                _scrollMetricsFontSize != FontSize ||
                _scrollMetricsMaskValue != MaskValue)
            {
                UpdateScrollOffset();
            }
        }

        private void MarkTextChanged()
        {
            _textCacheDirty = true;
            _scrollMetricsDirty = true;
        }

        private string GetCachedValue()
        {
            RefreshTextCache();
            return _cachedValue;
        }

        private string GetDisplayText()
        {
            RefreshTextCache();
            return MaskValue ? _cachedMaskedValue : _cachedValue;
        }

        private void RefreshTextCache()
        {
            if (!_textCacheDirty)
                return;

            _cachedValue = _inputText.ToString();
            _cachedMaskedValue = _inputText.Length == 0
                ? string.Empty
                : new string('*', _inputText.Length);
            _textCacheDirty = false;
        }

        protected void OnEnterKeyPressed()
        {
            EnterKeyPressed?.Invoke(this, EventArgs.Empty);
        }

        protected void OnValueChanged()
        {
            ValueChanged?.Invoke(this, EventArgs.Empty);
        }

        public override void Update(GameTime gameTime)
        {
            base.Update(gameTime);

            if (!IsFocused || !Visible) return;

#if !ANDROID && !IOS
            // On desktop (Windows/Linux/Mac), consume OS TextInput + KeyDown events first so
            // remote-control tools (ToDesk / Sunlogin / TeamViewer / RDP / mobile virtual keyboards),
            // Unicode SendInput, sub-frame synthetic taps, IME, and Ctrl+V paste all work reliably.
            KeyboardState keyboard = MuGame.Instance.Keyboard;
            KeyboardState previousKeyboard = MuGame.Instance.PrevKeyboard;
            bool shift = keyboard.IsKeyDown(Keys.LeftShift) || keyboard.IsKeyDown(Keys.RightShift) || _eventShiftDown;
            bool ctrl = keyboard.IsKeyDown(Keys.LeftControl) || keyboard.IsKeyDown(Keys.RightControl) || _eventCtrlDown;
            bool alt = keyboard.IsKeyDown(Keys.LeftAlt) || keyboard.IsKeyDown(Keys.RightAlt) || _eventAltDown;
            bool capsLock = System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.Windows) && Console.CapsLock;

            if (!_windowEventsSubscribed)
                SubscribeWindowInput();

            if (_windowEventsSubscribed)
            {
                DrainDesktopInputEvents(shift, ctrl, alt, capsLock);
            }
            else
            {
                // Headless/no-window fallback: legacy keyboard polling
                Keys[] inputKeys = DesktopTextInputKeys.All;
                for (int i = 0; i < inputKeys.Length; i++)
                {
                    Keys key = inputKeys[i];
                    if (keyboard.IsKeyDown(key) && previousKeyboard.IsKeyUp(key))
                        ProcessKey(key, shift, capsLock);
                }

                if (EnableCaretNavigation)
                    ProcessCaretKeys(keyboard, previousKeyboard);
            }

            EnsureScrollOffsetCurrent();
#elif !ANDROID
            // Non-Android mobile fallback (iOS without window events)
            KeyboardState keyboard = MuGame.Instance.Keyboard;
            KeyboardState previousKeyboard = MuGame.Instance.PrevKeyboard;
            bool shift = keyboard.IsKeyDown(Keys.LeftShift) || keyboard.IsKeyDown(Keys.RightShift);

            Keys[] inputKeys = DesktopTextInputKeys.All;
            for (int i = 0; i < inputKeys.Length; i++)
            {
                Keys key = inputKeys[i];
                if (keyboard.IsKeyDown(key) && previousKeyboard.IsKeyUp(key))
                    ProcessKey(key, shift, false);
            }

            if (EnableCaretNavigation)
                ProcessCaretKeys(keyboard, previousKeyboard);

            EnsureScrollOffsetCurrent();
#endif

            _cursorBlinkTimer += gameTime.ElapsedGameTime.TotalMilliseconds;
            if (_cursorBlinkTimer >= CursorBlinkInterval)
            {
                _showCursor = !_showCursor;
                _cursorBlinkTimer = 0;
            }
        }

#if !ANDROID
#if !IOS
        private void SubscribeWindowInput()
        {
            if (_windowEventsSubscribed)
                return;

            var window = MuGame.Instance?.Window;
            if (window == null)
                return;

            _pendingTextInputs.Clear();
            _pendingKeyDowns.Clear();
            _eventCtrlDown = false;
            _eventShiftDown = false;
            _eventAltDown = false;

            window.TextInput += OnWindowTextInput;
            window.KeyDown += OnWindowKeyDown;
            window.KeyUp += OnWindowKeyUp;
            _windowEventsSubscribed = true;

            DesktopImeHelper.BeginTextInput(DisplayRectangle);
        }

        private void UnsubscribeWindowInput()
        {
            if (!_windowEventsSubscribed)
                return;

            var window = MuGame.Instance?.Window;
            if (window != null)
            {
                window.TextInput -= OnWindowTextInput;
                window.KeyDown -= OnWindowKeyDown;
                window.KeyUp -= OnWindowKeyUp;
            }

            _pendingTextInputs.Clear();
            _pendingKeyDowns.Clear();
            _eventCtrlDown = false;
            _eventShiftDown = false;
            _eventAltDown = false;
            _windowEventsSubscribed = false;

            DesktopImeHelper.EndTextInput();
        }

        private void OnWindowTextInput(object sender, TextInputEventArgs e)
        {
            if (!IsFocused || !Visible || Status == GameControlStatus.Disposed)
                return;

            _pendingTextInputs.Enqueue((e.Character, e.Key));
        }

        private void OnWindowKeyDown(object sender, InputKeyEventArgs e)
        {
            if (!IsFocused || !Visible || Status == GameControlStatus.Disposed)
                return;

            if (e.Key is Keys.LeftControl or Keys.RightControl)
            {
                _eventCtrlDown = true;
                return;
            }
            if (e.Key is Keys.LeftShift or Keys.RightShift)
            {
                _eventShiftDown = true;
                return;
            }
            if (e.Key is Keys.LeftAlt or Keys.RightAlt)
            {
                _eventAltDown = true;
                return;
            }

            _pendingKeyDowns.Enqueue(e.Key);
        }

        private void OnWindowKeyUp(object sender, InputKeyEventArgs e)
        {
            if (e.Key is Keys.LeftControl or Keys.RightControl)
                _eventCtrlDown = false;
            else if (e.Key is Keys.LeftShift or Keys.RightShift)
                _eventShiftDown = false;
            else if (e.Key is Keys.LeftAlt or Keys.RightAlt)
                _eventAltDown = false;
        }

        private void DrainDesktopInputEvents(bool shift, bool ctrl, bool alt, bool capsLock)
        {
            bool receivedPrintableText = false;
            int textBackCount = 0;
            int textEnterCount = 0;
            int textTabCount = 0;
            int textDeleteCount = 0;
            bool handledPaste = false;

            while (_pendingTextInputs.Count > 0)
            {
                var (ch, _) = _pendingTextInputs.Dequeue();
                if (ch == '\b')
                {
                    textBackCount++;
                    ApplyBackspace();
                }
                else if (ch == '\r' || ch == '\n')
                {
                    textEnterCount++;
                    EnterKeyPressed?.Invoke(this, EventArgs.Empty);
                    ValueChanged?.Invoke(this, EventArgs.Empty);
                    if (!IsFocused || !Visible)
                        break;
                }
                else if (ch == '\t')
                {
                    textTabCount++;
                    TabKeyPressed?.Invoke(this, EventArgs.Empty);
                    if (!IsFocused || !Visible)
                        break;
                }
                else if (ch == '\x7f')
                {
                    textDeleteCount++;
                    ApplyDeleteAtCaret();
                }
                else if (ch == '\x16')
                {
                    if (!handledPaste)
                    {
                        handledPaste = true;
                        PasteFromClipboard();
                    }
                }
                else if (ch >= 0x20)
                {
                    receivedPrintableText = true;
                    InsertCharacter(ch);
                }
            }

            if (!IsFocused || !Visible)
            {
                _pendingTextInputs.Clear();
                _pendingKeyDowns.Clear();
                return;
            }

            DesktopImeHelper.UpdateTextInputRect(DisplayRectangle);

            bool imeComposing = !MaskValue && DesktopImeHelper.IsImeComposing();
            int keyBackCount = 0;
            int keyEnterCount = 0;
            int keyTabCount = 0;
            int keyDeleteCount = 0;

            while (_pendingKeyDowns.Count > 0)
            {
                Keys key = _pendingKeyDowns.Dequeue();

                // While Windows IME is actively composing Chinese/CJK characters, let the IME
                // own Backspace/Enter/Space/Digits/Arrows so it never edits or submits early.
                if (imeComposing)
                    continue;

                if ((ctrl && key == Keys.V) || (shift && key == Keys.Insert))
                {
                    if (!handledPaste)
                    {
                        handledPaste = true;
                        PasteFromClipboard();
                    }
                    continue;
                }

                if (ctrl && key == Keys.Back)
                {
                    if (_inputText.Length > 0)
                    {
                        _inputText.Clear();
                        _caret = 0;
                        MarkTextChanged();
                        MoveCursorToEnd();
                        ValueChanged?.Invoke(this, EventArgs.Empty);
                    }
                    continue;
                }

                if (key == Keys.Back)
                {
                    keyBackCount++;
                    if (keyBackCount > textBackCount)
                        ApplyBackspace();
                    continue;
                }

                if (key == Keys.Enter)
                {
                    keyEnterCount++;
                    if (keyEnterCount > textEnterCount)
                    {
                        EnterKeyPressed?.Invoke(this, EventArgs.Empty);
                        ValueChanged?.Invoke(this, EventArgs.Empty);
                        if (!IsFocused || !Visible)
                            break;
                    }
                    continue;
                }

                if (key == Keys.Tab)
                {
                    keyTabCount++;
                    if (keyTabCount > textTabCount)
                    {
                        TabKeyPressed?.Invoke(this, EventArgs.Empty);
                        if (!IsFocused || !Visible)
                            break;
                    }
                    continue;
                }

                if (key == Keys.Delete)
                {
                    keyDeleteCount++;
                    if (keyDeleteCount > textDeleteCount)
                        ApplyDeleteAtCaret();
                    continue;
                }

                if (EnableCaretNavigation && (key == Keys.Left || key == Keys.Right || key == Keys.Home || key == Keys.End))
                {
                    int caret = CaretIndex;
                    if (key == Keys.Left) caret--;
                    else if (key == Keys.Right) caret++;
                    else if (key == Keys.Home) caret = 0;
                    else if (key == Keys.End) caret = _inputText.Length;
                    _caret = Math.Clamp(caret, 0, _inputText.Length);
                    _showCursor = true;
                    continue;
                }

                // Fallback for remote-control drivers (ToDesk/Sunlogin) that inject WM_KEYDOWN without WM_CHAR.
                // RESTRICTED to password fields (MaskValue == true) so Chinese/CJK IME Pinyin keystrokes
                // (which produce SDL KeyDown without TextInput during composition) are NEVER dumped as raw English!
                if (MaskValue && !receivedPrintableText && !ctrl && !alt)
                {
                    char character = KeyToChar(key, shift, capsLock);
                    if (character != '\0')
                        InsertCharacter(character);
                }
            }
        }

        private void InsertCharacter(char character)
        {
            if (EnableCaretNavigation)
            {
                InsertAtCaret(character.ToString());
                return;
            }

            _inputText.Append(character);
            _caret = _inputText.Length;
            MarkTextChanged();
            MoveCursorToEnd();
            ValueChanged?.Invoke(this, EventArgs.Empty);
        }

        private void PasteFromClipboard()
        {
            string pasted = DesktopClipboard.TryGetSingleLineText();
            if (string.IsNullOrEmpty(pasted))
                return;

            InsertAtCaret(pasted);
            MoveCursorToEnd();
        }

        private void ApplyBackspace()
        {
            if (EnableCaretNavigation)
            {
                int caret = CaretIndex;
                if (caret > 0)
                {
                    _inputText.Remove(caret - 1, 1);
                    _caret = caret - 1;
                    MarkTextChanged();
                    UpdateScrollOffset();
                    ValueChanged?.Invoke(this, EventArgs.Empty);
                }
                return;
            }

            if (_inputText.Length > 0)
            {
                _inputText.Remove(_inputText.Length - 1, 1);
                _caret = _inputText.Length;
                MarkTextChanged();
                MoveCursorToEnd();
                ValueChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        private void ApplyDeleteAtCaret()
        {
            if (!EnableCaretNavigation)
                return;

            int caret = CaretIndex;
            if (caret < _inputText.Length)
            {
                _inputText.Remove(caret, 1);
                _caret = Math.Clamp(caret, 0, _inputText.Length);
                MarkTextChanged();
                UpdateScrollOffset();
                ValueChanged?.Invoke(this, EventArgs.Empty);
            }
        }
#endif

        // Keyboard input processing for Windows/Desktop platforms
        private void ProcessCaretKeys(KeyboardState keyboard, KeyboardState previousKeyboard)
        {
            bool Pressed(Keys key) => keyboard.IsKeyDown(key) && previousKeyboard.IsKeyUp(key);
            int caret = CaretIndex;
            if (Pressed(Keys.Left)) caret--;
            if (Pressed(Keys.Right)) caret++;
            if (Pressed(Keys.Home)) caret = 0;
            if (Pressed(Keys.End)) caret = _inputText.Length;
            if (Pressed(Keys.Delete) && caret < _inputText.Length)
            {
                _inputText.Remove(caret, 1);
                MarkTextChanged();
                ValueChanged?.Invoke(this, EventArgs.Empty);
            }
            _caret = Math.Clamp(caret, 0, _inputText.Length);
            _showCursor = true;
        }

        private void ProcessKey(Keys key, bool shift, bool capsLock)
        {
            bool textChanged = false;
            if (EnableCaretNavigation && key == Keys.Delete)
            {
                return; // handled by ProcessCaretKeys
            }
            if (key == Keys.Back && EnableCaretNavigation)
            {
                int caret = CaretIndex;
                if (caret > 0)
                {
                    _inputText.Remove(caret - 1, 1);
                    _caret = caret - 1;
                    MarkTextChanged();
                    ValueChanged?.Invoke(this, EventArgs.Empty);
                }
                return;
            }
            if (key == Keys.Back && _inputText.Length > 0)
            {
                _inputText.Remove(_inputText.Length - 1, 1);
                MarkTextChanged();
                textChanged = true;
            }
            else if (key == Keys.Enter)
            {
                EnterKeyPressed?.Invoke(this, EventArgs.Empty);
                ValueChanged?.Invoke(this, EventArgs.Empty);
            }
            else
            {
                char character = KeyToChar(key, shift, capsLock);
                if (character != '\0' && EnableCaretNavigation)
                {
                    InsertAtCaret(character.ToString());
                    return;
                }
                if (character != '\0')
                {
                    _inputText.Append(character);
                    MarkTextChanged();
                    textChanged = true;
                }
            }

            if (textChanged)
            {
                _caret = _inputText.Length;
                MoveCursorToEnd();
                ValueChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        private char KeyToChar(Keys key, bool shift, bool capsLock)
        {
            if (key >= Keys.A && key <= Keys.Z)
            {
                bool isUpper = capsLock ^ shift;
                char letter = (char)('A' + (key - Keys.A));
                return isUpper ? letter : char.ToLower(letter);
            }
            else if (key >= Keys.D0 && key <= Keys.D9)
            {
                char digit = (char)('0' + (key - Keys.D0));
                if (shift)
                {
                    return key switch
                    {
                        Keys.D1 => '!',
                        Keys.D2 => '@',
                        Keys.D3 => '#',
                        Keys.D4 => '$',
                        Keys.D5 => '%',
                        Keys.D6 => '^',
                        Keys.D7 => '&',
                        Keys.D8 => '*',
                        Keys.D9 => '(',
                        Keys.D0 => ')',
                        _ => digit,
                    };
                }
                return digit;
            }
            else if (key >= Keys.NumPad0 && key <= Keys.NumPad9)
            {
                return (char)('0' + (key - Keys.NumPad0));
            }
            return key switch
            {
                Keys.Space => ' ',
                Keys.OemComma => shift ? '<' : ',',
                Keys.OemPeriod => shift ? '>' : '.',
                Keys.OemMinus => shift ? '_' : '-',
                Keys.OemPlus => shift ? '+' : '=',
                Keys.OemQuestion => shift ? '?' : '/',
                Keys.OemOpenBrackets => shift ? '{' : '[',
                Keys.OemCloseBrackets => shift ? '}' : ']',
                Keys.OemPipe => shift ? '|' : '\\',
                Keys.OemTilde => shift ? '~' : '`',
                Keys.OemQuotes => shift ? '"' : '\'',
                Keys.OemSemicolon => shift ? ':' : ';',
                _ => '\0'
            };
        }
#endif

        public override void Draw(GameTime gameTime)
        {
            if (Status != GameControlStatus.Ready || !Visible)
                return;

            using (new SpriteBatchScope(
                GraphicsManager.Instance.Sprite,
                SpriteSortMode.Deferred,
                BlendState.AlphaBlend,
                SamplerState.LinearClamp,
                transform: UiScaler.SpriteTransform))
            {
                var spriteBatch = GraphicsManager.Instance.Sprite;

                if (Skin == TextFieldSkin.NineSlice && _nineSlice[0] != null)
                    DrawNineSliceBackground(spriteBatch);
                else
                    DrawFlatBackground(spriteBatch);

                DrawTextAndCursor(spriteBatch);
            }

            // TextFieldControl owns its complete rendering pass. Calling base.Draw here
            // would paint BackgroundColor and BorderColor over the text and cursor.
        }

        private void DrawFlatBackground(SpriteBatch spriteBatch)
        {
            DrawBackground();
            DrawBorder();
        }

        private void DrawNineSliceBackground(SpriteBatch spriteBatch)
        {
            var r = DisplayRectangle;

            var TL = _nineSlice[0];
            var T = _nineSlice[1];
            var TR = _nineSlice[2];
            var L = _nineSlice[3];
            var C = _nineSlice[4];
            var R = _nineSlice[5];
            var BL = _nineSlice[6];
            var B = _nineSlice[7];
            var BR = _nineSlice[8];

            spriteBatch.Draw(TL, new Rectangle(r.X, r.Y, TL.Width, TL.Height), Color.White);
            spriteBatch.Draw(TR, new Rectangle(r.Right - TR.Width, r.Y, TR.Width, TR.Height), Color.White);
            spriteBatch.Draw(BL, new Rectangle(r.X, r.Bottom - BL.Height, BL.Width, BL.Height), Color.White);
            spriteBatch.Draw(BR, new Rectangle(r.Right - BR.Width, r.Bottom - BR.Height, BR.Width, BR.Height), Color.White);

            spriteBatch.Draw(T, new Rectangle(r.X + TL.Width, r.Y, r.Width - TL.Width - TR.Width, T.Height), Color.White);
            spriteBatch.Draw(B, new Rectangle(r.X + BL.Width, r.Bottom - B.Height, r.Width - BL.Width - BR.Width, B.Height), Color.White);
            spriteBatch.Draw(L, new Rectangle(r.X, r.Y + TL.Height, L.Width, r.Height - TL.Height - BL.Height), Color.White);
            spriteBatch.Draw(R, new Rectangle(r.Right - R.Width, r.Y + TR.Height, R.Width, r.Height - TR.Height - BR.Height), Color.White);

            spriteBatch.Draw(C, new Rectangle(r.X + L.Width, r.Y + T.Height, r.Width - L.Width - R.Width, r.Height - T.Height - B.Height), Color.White);
        }

        private void DrawTextAndCursor(SpriteBatch spriteBatch)
        {
            SpriteFont font = GraphicsManager.GetUiFont(FontSize, out float scale);
            if (font == null) return;

            EnsureScrollOffsetCurrent();

            var gd = GraphicsManager.Instance.GraphicsDevice;
            var originalScissorRect = gd.ScissorRectangle;
            var area = new Rectangle(
                DisplayRectangle.X + TextMargin,
                DisplayRectangle.Y,
                Math.Max(0, DisplayRectangle.Width - TextMargin * 2),
                DisplayRectangle.Height
            );
            gd.ScissorRectangle = Rectangle.Intersect(originalScissorRect, area);
            gd.RasterizerState = s_scissorRasterizerState;

            string text = GetDisplayText();
            Vector2 textPos = new Vector2(DisplayRectangle.X + TextMargin - _scrollOffset,
                                          DisplayRectangle.Y + (DisplayRectangle.Height - font.MeasureString("A").Y * scale) / 2f);

            spriteBatch.DrawString(font, text, textPos, TextColor, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);

            if (IsFocused && _showCursor)
            {
                float w = font.MeasureString(text).X * scale;
                var cursorPos = textPos + new Vector2(w, 0);
                if (cursorPos.X >= area.Left && cursorPos.X <= area.Right)
                {
                    spriteBatch.DrawString(font, "|", cursorPos, TextColor, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
                }
            }

            gd.ScissorRectangle = originalScissorRect;
            gd.RasterizerState = RasterizerState.CullNone;
        }
    }
}
