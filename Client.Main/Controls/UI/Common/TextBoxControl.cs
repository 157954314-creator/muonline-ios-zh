using Client.Main.Controllers;
using Client.Main.Graphics;
using Client.Main.Helpers;
using Client.Main.Models;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using System;
using System.Collections.Generic;
using System.Text;

namespace Client.Main.Controls.UI.Common
{
    /// <summary>
    /// A simple text input control for entering text.
    /// </summary>
    public class TextBoxControl : GameControl
    {
        private StringBuilder _text = new StringBuilder();
        private bool _isFocused = false;
        private double _cursorBlinkTimer = 0;
        private bool _cursorVisible = true;
        private KeyboardState _previousKeyboardState;
        private string _cachedText = string.Empty;
        private bool _textCacheDirty;
        private string _placeholderText = string.Empty;
        private string _normalizedPlaceholderText = string.Empty;
#if !ANDROID && !IOS
        private readonly Queue<char> _pendingTextInputs = new();
        private readonly Queue<Keys> _pendingKeyDowns = new();
        private bool _windowEventsSubscribed;
        private bool _eventCtrlDown;
        private bool _eventShiftDown;
#endif
        
        public string Text
        {
            get => GetCachedText();
            set
            {
                _text.Clear();
                if (!string.IsNullOrEmpty(value))
                {
                    string normalized = value.Normalize(NormalizationForm.FormC);
                    _text.Append(normalized.Substring(0, Math.Min(normalized.Length, MaxLength)));
                }
                MarkTextChanged();
            }
        }

        public int MaxLength { get; set; } = 50;
        public string PlaceholderText
        {
            get => _placeholderText;
            set
            {
                _placeholderText = value;
                _normalizedPlaceholderText = value?.Normalize(NormalizationForm.FormC) ?? string.Empty;
            }
        }
        public float FontSize { get; set; } = 14f;
        public Color TextColor { get; set; } = Color.White;
        public Color PlaceholderColor { get; set; } = Color.Gray;
        public new Color BackgroundColor { get; set; } = new Color(32, 32, 42, 200);
        public new Color BorderColor { get; set; } = Color.Gray;
        public Color FocusedBorderColor { get; set; } = Color.Gold;
        public new int BorderThickness { get; set; } = 1;
        public new int Padding { get; set; } = 8;

        public TextBoxControl()
        {
            Interactive = true;
            AutoViewSize = false;
            ViewSize = new Point(200, 30);
            _previousKeyboardState = Keyboard.GetState();
        }

        public override void Update(GameTime gameTime)
        {
            base.Update(gameTime);

            if (_isFocused)
            {
                // Update cursor blink
                _cursorBlinkTimer += gameTime.ElapsedGameTime.TotalSeconds;
                if (_cursorBlinkTimer >= 0.5)
                {
                    _cursorVisible = !_cursorVisible;
                    _cursorBlinkTimer = 0;
                }

                // Handle keyboard input
                var currentKeyboardState = Keyboard.GetState();
#if !ANDROID && !IOS
                if (!_windowEventsSubscribed)
                    SubscribeWindowInput();

                if (_windowEventsSubscribed)
                {
                    DrainDesktopEvents(currentKeyboardState);
                }
                else
#endif
                {
                    Keys[] inputKeys = DesktopTextInputKeys.All;
                    for (int i = 0; i < inputKeys.Length; i++)
                    {
                        Keys key = inputKeys[i];
                        if (currentKeyboardState.IsKeyDown(key) && _previousKeyboardState.IsKeyUp(key))
                            HandleKeyPress(key, currentKeyboardState);
                    }
                }

                _previousKeyboardState = currentKeyboardState;
            }
#if !ANDROID && !IOS
            else if (_windowEventsSubscribed)
            {
                UnsubscribeWindowInput();
            }
#endif
        }

#if !ANDROID && !IOS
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
            _windowEventsSubscribed = false;
            DesktopImeHelper.EndTextInput();
        }

        private void OnWindowTextInput(object sender, TextInputEventArgs e)
        {
            if (!_isFocused || !Visible || Status == GameControlStatus.Disposed)
                return;
            _pendingTextInputs.Enqueue(e.Character);
        }

        private void OnWindowKeyDown(object sender, InputKeyEventArgs e)
        {
            if (!_isFocused || !Visible || Status == GameControlStatus.Disposed)
                return;
            if (e.Key is Keys.LeftControl or Keys.RightControl) { _eventCtrlDown = true; return; }
            if (e.Key is Keys.LeftShift or Keys.RightShift) { _eventShiftDown = true; return; }
            _pendingKeyDowns.Enqueue(e.Key);
        }

        private void OnWindowKeyUp(object sender, InputKeyEventArgs e)
        {
            if (e.Key is Keys.LeftControl or Keys.RightControl) _eventCtrlDown = false;
            else if (e.Key is Keys.LeftShift or Keys.RightShift) _eventShiftDown = false;
        }

        private void DrainDesktopEvents(KeyboardState keyboardState)
        {
            bool shift = keyboardState.IsKeyDown(Keys.LeftShift) || keyboardState.IsKeyDown(Keys.RightShift) || _eventShiftDown;
            bool ctrl = keyboardState.IsKeyDown(Keys.LeftControl) || keyboardState.IsKeyDown(Keys.RightControl) || _eventCtrlDown;
            bool receivedPrintable = false;
            int textBack = 0;
            bool handledPaste = false;

            while (_pendingTextInputs.Count > 0)
            {
                char ch = _pendingTextInputs.Dequeue();
                if (ch == '\b')
                {
                    textBack++;
                    if (_text.Length > 0) { _text.Remove(_text.Length - 1, 1); MarkTextChanged(); }
                }
                else if (ch == '\r' || ch == '\n')
                {
                    _isFocused = false;
                    UnsubscribeWindowInput();
                    return;
                }
                else if (ch == '\x16' && !handledPaste)
                {
                    handledPaste = true;
                    AppendPastedText();
                }
                else if (ch >= 0x20 && ch != '\x7f' && _text.Length < MaxLength)
                {
                    receivedPrintable = true;
                    _text.Append(ch);
                    MarkTextChanged();
                }
            }

            DesktopImeHelper.UpdateTextInputRect(DisplayRectangle);
            bool imeComposing = DesktopImeHelper.IsImeComposing();
            int keyBack = 0;
            while (_pendingKeyDowns.Count > 0)
            {
                Keys key = _pendingKeyDowns.Dequeue();
                if (imeComposing)
                    continue;
                if ((ctrl && key == Keys.V) || (shift && key == Keys.Insert))
                {
                    if (!handledPaste) { handledPaste = true; AppendPastedText(); }
                    continue;
                }
                if (key == Keys.Back)
                {
                    keyBack++;
                    if (keyBack > textBack && _text.Length > 0) { _text.Remove(_text.Length - 1, 1); MarkTextChanged(); }
                    continue;
                }
                if (key == Keys.Delete)
                {
                    _text.Clear();
                    MarkTextChanged();
                    continue;
                }
                if (key == Keys.Enter || key == Keys.Escape)
                {
                    _isFocused = false;
                    UnsubscribeWindowInput();
                    return;
                }
                // Do not convert raw KeyDown to ASCII when Chinese/CJK IME is active.
                if (!receivedPrintable && !ctrl && !DesktopImeHelper.IsNativeImeOpen() && _text.Length < MaxLength)
                {
                    char? c = KeyToChar(key, shift);
                    if (c.HasValue) { _text.Append(c.Value); MarkTextChanged(); }
                }
            }
        }

        private void AppendPastedText()
        {
            string pasted = DesktopClipboard.TryGetSingleLineText();
            if (string.IsNullOrEmpty(pasted))
                return;

            int remaining = MaxLength - _text.Length;
            if (remaining <= 0)
                return;

            _text.Append(pasted.Length > remaining ? pasted.Substring(0, remaining) : pasted);
            MarkTextChanged();
        }

        public override void Dispose()
        {
            UnsubscribeWindowInput();
            base.Dispose();
        }
#endif

        private void HandleKeyPress(Keys key, KeyboardState keyboardState)
        {
            bool shift = keyboardState.IsKeyDown(Keys.LeftShift) || keyboardState.IsKeyDown(Keys.RightShift);

            if (key == Keys.Back && _text.Length > 0)
            {
                _text.Remove(_text.Length - 1, 1);
                MarkTextChanged();
                return;
            }

            if (key == Keys.Delete)
            {
                _text.Clear();
                MarkTextChanged();
                return;
            }

            if (key == Keys.Enter || key == Keys.Escape)
            {
                _isFocused = false;
                return;
            }

            if (_text.Length >= MaxLength)
            {
                return;
            }

            // Convert key to character
            char? c = KeyToChar(key, shift);
            if (c.HasValue)
            {
                _text.Append(c.Value);
                MarkTextChanged();
            }
        }

        private void MarkTextChanged()
        {
            _textCacheDirty = true;
        }

        private string GetCachedText()
        {
            if (_textCacheDirty)
            {
                _cachedText = _text.ToString().Normalize(NormalizationForm.FormC);
                _textCacheDirty = false;
            }

            return _cachedText;
        }

        private char? KeyToChar(Keys key, bool shift)
        {
            // Letters
            if (key >= Keys.A && key <= Keys.Z)
            {
                char baseChar = (char)('a' + (key - Keys.A));
                return shift ? char.ToUpper(baseChar) : baseChar;
            }

            // Numbers
            if (key >= Keys.D0 && key <= Keys.D9)
            {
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
                        _ => null
                    };
                }
                return (char)('0' + (key - Keys.D0));
            }

            // NumPad numbers
            if (key >= Keys.NumPad0 && key <= Keys.NumPad9)
            {
                return (char)('0' + (key - Keys.NumPad0));
            }

            // Special characters
            return key switch
            {
                Keys.Space => ' ',
                Keys.OemMinus => shift ? '_' : '-',
                Keys.OemPeriod => shift ? '>' : '.',
                Keys.OemComma => shift ? '<' : ',',
                _ => null
            };
        }

        public override bool OnClick()
        {
            _isFocused = true;
            _cursorVisible = true;
            _cursorBlinkTimer = 0;
            return base.OnClick();
        }

        public override void Draw(GameTime gameTime)
        {
            var spriteBatch = GraphicsManager.Instance.Sprite;
            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null) return;

            var bounds = new Rectangle(DisplayPosition.X, DisplayPosition.Y, ViewSize.X, ViewSize.Y);

            // Background
            spriteBatch.Draw(pixel, bounds, BackgroundColor);

            // Border
            var borderColor = _isFocused ? FocusedBorderColor : BorderColor;
            DrawBorder(spriteBatch, bounds, borderColor, BorderThickness);

            // Text
            SpriteFont font = GraphicsManager.GetUiFont(FontSize, out float scale);
            if (font != null)
            {
                string currentText = GetCachedText();
                string displayText = _text.Length > 0 ? currentText : _normalizedPlaceholderText;
                var textColor = _text.Length > 0 ? TextColor : PlaceholderColor;
                var textPosition = new Vector2(
                    DisplayPosition.X + Padding,
                    MathF.Round(DisplayPosition.Y + (ViewSize.Y - font.LineSpacing * scale) / 2f)
                );

                spriteBatch.DrawString(font, displayText, textPosition, textColor, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);

                // Cursor
                if (_isFocused && _cursorVisible && _text.Length > 0)
                {
                    var textSize = font.MeasureString(currentText) * scale;
                    var cursorX = textPosition.X + textSize.X;
                    var cursorRect = new Rectangle(
                        (int)cursorX,
                        (int)textPosition.Y,
                        2,
                        (int)MathF.Ceiling(font.LineSpacing * scale)
                    );
                    spriteBatch.Draw(pixel, cursorRect, TextColor);
                }
            }

            base.Draw(gameTime);
        }

        private void DrawBorder(SpriteBatch spriteBatch, Rectangle rect, Color color, int thickness)
        {
            var pixel = GraphicsManager.Instance.Pixel;
            spriteBatch.Draw(pixel, new Rectangle(rect.X, rect.Y, rect.Width, thickness), color);
            spriteBatch.Draw(pixel, new Rectangle(rect.X, rect.Bottom - thickness, rect.Width, thickness), color);
            spriteBatch.Draw(pixel, new Rectangle(rect.X, rect.Y, thickness, rect.Height), color);
            spriteBatch.Draw(pixel, new Rectangle(rect.Right - thickness, rect.Y, thickness, rect.Height), color);
        }

        public new void Focus()
        {
            _isFocused = true;
            _cursorVisible = true;
            _cursorBlinkTimer = 0;
        }

        public void Unfocus()
        {
            _isFocused = false;
        }
    }
}
