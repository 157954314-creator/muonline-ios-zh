using Client.Main.Configuration;
using Client.Main.Models;
using Client.Main.Controls.UI.Common;
using Client.Main.Controllers;
using Client.Main.Controls.UI.Game.Common;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using System;
using System.Collections.Generic;

namespace Client.Main.Controls.UI.Login
{
    public class LoginDialog : PopupFieldDialog
    {
        // Fields
        private readonly TextureControl _line1;
        private readonly TextureControl _line2;
        private readonly LabelControl _titleLabel;
        private readonly LabelControl _userLabel;
        private readonly LabelControl _passwordLabel;
        private readonly TextFieldControl _userInput;
        private readonly LabelControl _serverNameLabel;
        private readonly TextFieldControl _passwordInput;
        private readonly OkButton _okButton;
        private readonly ButtonControl _classicOkButton;
        private readonly ButtonControl _classicCancelButton;
        private readonly ButtonControl _switchAccountButton;
        private readonly LabelControl _savedAccountsHeader;
        private readonly ButtonControl[] _savedAccountButtons;
        private readonly ButtonControl[] _savedAccountDeleteButtons;
        private IReadOnlyList<SavedAccountEntry> _savedAccounts = Array.Empty<SavedAccountEntry>();

        private static readonly Color SavedSlotBg = new(24, 30, 44, 232);
        private static readonly Color SavedSlotActiveBg = new(44, 58, 84, 242);
        private static readonly Color SavedSlotDeleteBg = new(115, 36, 36, 228);

        // Properties
        public string ServerName
        {
            get => _serverNameLabel.Text;
            set => _serverNameLabel.Text = value;
        }

        /// <summary>
        /// Gets the username entered in the text field.
        /// </summary>
        public string Username => _userInput.Value;

        /// <summary>
        /// Gets the password entered in the text field.
        /// </summary>
        public string Password => _passwordInput.Value;

        // Events
        /// <summary>
        /// Invoked when the user confirms login (clicks OK or presses Enter in the password field).
        /// </summary>
        public event EventHandler LoginAttempt;
        public event EventHandler CancelAttempt;

        // Constructors
        public LoginDialog()
        {
            ControlSize = new Point(300, 200);
            Interactive = true;

            Controls.Add(_titleLabel = new LabelControl
            {
                Text = Localization.Loc.IsChinese ? "奇迹 MU" : "MU Online",
                Align = ControlAlign.HorizontalCenter,
                Y = 15,
                FontSize = 12
            });

            Controls.Add(_line1 = new TextureControl
            {
                TexturePath = "Interface/GFx/popup_line_m.ozd",
                X = 10,
                Y = 40,
                AutoViewSize = false
            });

            Controls.Add(_serverNameLabel = new LabelControl
            {
                Text = Localization.Loc.IsChinese ? "奇迹服务器 1线" : "OpenMU Server 1",
                Align = ControlAlign.HorizontalCenter,
                Y = 55,
                FontSize = 12,
                TextColor = ModernHudTheme.TextGold
            });

            Controls.Add(_userLabel = new LabelControl
            {
                Text = Localization.Loc.IsChinese ? "账号" : "User",
                Y = 90,
                X = 20,
                AutoViewSize = false,
                ViewSize = new Point(70, 20),
                TextAlign = HorizontalAlign.Right,
                FontSize = 12f
            });

            Controls.Add(_passwordLabel = new LabelControl
            {
                Text = Localization.Loc.IsChinese ? "密码" : "Password",
                Y = 120,
                X = 20,
                AutoViewSize = false,
                ViewSize = new Point(70, 20),
                TextAlign = HorizontalAlign.Right,
                FontSize = 12f
            });

            Controls.Add(_line2 = new TextureControl
            {
                TexturePath = "Interface/GFx/popup_line_m.ozd",
                X = 10,
                Y = 150,
                AutoViewSize = false,
                Alpha = 0.7f
            });

            _userInput = TextFieldControl.Create();
            _userInput.Label = Localization.Loc.IsChinese ? "请输入账号" : "Username";
            _userInput.Placeholder = Localization.Loc.IsChinese ? "输入游戏账号" : "Username";
            _userInput.X = 100;
            _userInput.Y = 87;
            _userInput.Skin = TextFieldSkin.NineSlice;

            _passwordInput = TextFieldControl.Create();
            _passwordInput.Label = Localization.Loc.IsChinese ? "请输入密码" : "Password";
            _passwordInput.Placeholder = Localization.Loc.IsChinese ? "输入游戏密码" : "Password";
            _passwordInput.X = 100;
            _passwordInput.Y = 117;
            _passwordInput.MaskValue = true;
            _passwordInput.Skin = TextFieldSkin.NineSlice;

            _userInput.EnterKeyPressed += UserInput_EnterPressed;
            _passwordInput.EnterKeyPressed += PasswordInput_EnterPressed;
            _userInput.TabKeyPressed += (s, e) => SwitchFocusToPassword();
            _passwordInput.TabKeyPressed += (s, e) => SwitchFocusToUsername();
            Controls.Add(_userInput);
            Controls.Add(_passwordInput);

            var quickLogin = MuGame.AppSettings?.QuickLogin;
            if (quickLogin is { Enabled: true } && !string.IsNullOrWhiteSpace(quickLogin.Username))
            {
                _userInput.Value = quickLogin.Username;
                _passwordInput.Value = quickLogin.Password ?? string.Empty;
            }

            _userInput.Click += (s, e) => { _userInput.OnFocus(); _passwordInput.OnBlur(); };
            _passwordInput.Click += (s, e) => { _passwordInput.OnFocus(); _userInput.OnBlur(); };

            _okButton = new OkButton
            {
                Align = ControlAlign.HorizontalCenter,
                Y = 222,
                ViewSize = new Point(96, 44)
            };
            _okButton.Click += OkButton_Click; // Use dedicated method
            Controls.Add(_okButton);

            _classicOkButton = CreateClassicButton(Localization.Loc.IsChinese ? "登录" : "OK", ModernHudTheme.Success);
            _classicOkButton.Click += OkButton_Click;
            Controls.Add(_classicOkButton);

            _classicCancelButton = CreateClassicButton(Localization.Loc.IsChinese ? "取消" : "CANCEL", ModernHudTheme.BgLight);
            _classicCancelButton.Click += CancelButton_Click;
            Controls.Add(_classicCancelButton);

            _switchAccountButton = CreateClassicButton(Localization.Loc.IsChinese ? "切换账号" : "Switch Account", ModernHudTheme.BgLight);
            _switchAccountButton.Click += SwitchAccountButton_Click;
            Controls.Add(_switchAccountButton);

            _savedAccountsHeader = new LabelControl
            {
                Text = Localization.Loc.IsChinese ? "已存账号（点击切换）" : "Saved Accounts (Tap to Switch)",
                Align = ControlAlign.HorizontalCenter,
                FontSize = 13f,
                TextColor = ModernHudTheme.TextGold,
                Visible = false
            };
            Controls.Add(_savedAccountsHeader);

            _savedAccountButtons = new ButtonControl[MuGame.MaxSavedAccounts];
            _savedAccountDeleteButtons = new ButtonControl[MuGame.MaxSavedAccounts];
            for (int i = 0; i < MuGame.MaxSavedAccounts; i++)
            {
                int slotIndex = i;

                var accountBtn = CreateClassicButton(string.Empty, SavedSlotBg);
                accountBtn.Visible = false;
                accountBtn.Interactive = false;
                accountBtn.Click += (s, e) => SelectSavedAccount(slotIndex);
                _savedAccountButtons[i] = accountBtn;
                Controls.Add(accountBtn);

                var deleteBtn = CreateClassicButton(Localization.Loc.IsChinese ? "删除" : "Del", SavedSlotDeleteBg);
                deleteBtn.Visible = false;
                deleteBtn.Interactive = false;
                deleteBtn.Click += (s, e) => DeleteSavedAccount(slotIndex);
                _savedAccountDeleteButtons[i] = deleteBtn;
                Controls.Add(deleteBtn);
            }

            RefreshSavedAccounts();
        }

        protected override void OnThemeChanged(UiThemeChangedEventArgs e)
        {
            base.OnThemeChanged(e);
            ApplyThemeLayout();
        }

        private static ButtonControl CreateClassicButton(string text, Color color) => new()
        {
            Text = text,
            AutoViewSize = false,
            FontSize = 12f,
            BackgroundColor = color,
            HoverBackgroundColor = Color.Lerp(color, Color.White, 0.15f),
            PressedBackgroundColor = Color.Lerp(color, Color.Black, 0.15f),
            TextColor = ModernHudTheme.TextWhite,
            HoverTextColor = ModernHudTheme.TextWhite,
            BorderColor = ModernHudTheme.BorderInner,
            BorderThickness = 1,
            Interactive = true
        };

        private void ApplyThemeLayout()
        {
            bool classic = !LoginUiTheme.UseModernLayout;
            int savedCount = Math.Min(_savedAccounts.Count, MuGame.MaxSavedAccounts);
            bool hasSaved = savedCount > 0;

            int modernHeight = hasSaved ? (276 + savedCount * 38 + 18) : 336;
            int classicHeight = hasSaved ? (LoginLayout.PanelHeight + 28 + savedCount * 32 + 8) : LoginLayout.PanelHeight;

            ControlSize = classic
                ? new Point(LoginLayout.PanelWidth, classicHeight)
                : new Point(hasSaved ? 440 : 420, modernHeight);
            ViewSize = ControlSize;

            _titleLabel.Y = 18;
            _titleLabel.FontSize = classic ? 14f : 16f;
            _serverNameLabel.Y = classic ? LoginLayout.ServerY : (hasSaved ? 62 : 66);
            _serverNameLabel.FontSize = classic ? 14f : 15.5f;

            _serverNameLabel.TextColor = classic ? ModernHudTheme.TextGold : new Color(241, 188, 37);
            _titleLabel.TextColor = classic ? ModernHudTheme.TextWhite : Color.WhiteSmoke;
            _userLabel.TextColor = classic ? ModernHudTheme.TextWhite : Color.WhiteSmoke;
            _passwordLabel.TextColor = classic ? ModernHudTheme.TextWhite : Color.WhiteSmoke;
            _userInput.TextColor = classic ? ModernHudTheme.TextWhite : Color.White;
            _passwordInput.TextColor = classic ? ModernHudTheme.TextWhite : Color.White;
            _userInput.Interactive = true;
            _passwordInput.Interactive = true;
            _switchAccountButton.Text = hasSaved
                ? (Localization.Loc.IsChinese ? "新增账号" : "New Account")
                : (Localization.Loc.IsChinese ? "切换账号" : "Switch Account");

            if (classic)
            {
                _line1.X = 10;
                _line1.Y = LoginLayout.LineTopY;
                _line2.X = 10;
                _line2.Y = LoginLayout.LineBottomY;
                _userLabel.X = LoginLayout.UserLabelX;
                _userLabel.Y = LoginLayout.UserLabelY;
                _passwordLabel.X = LoginLayout.PasswordLabelX;
                _passwordLabel.Y = LoginLayout.PasswordLabelY;
                _userInput.X = LoginLayout.UserInputX;
                _userInput.Y = LoginLayout.UserInputY;
                _passwordInput.X = LoginLayout.PasswordInputX;
                _passwordInput.Y = LoginLayout.PasswordInputY;
                _userInput.ViewSize = new Point(LoginLayout.InputWidth, LoginLayout.InputHeight);
                _passwordInput.ViewSize = new Point(LoginLayout.InputWidth, LoginLayout.InputHeight);
                _userInput.Skin = TextFieldSkin.Flat;
                _passwordInput.Skin = TextFieldSkin.Flat;
                _userInput.BackgroundColor = new Color(12, 12, 16, 235);
                _passwordInput.BackgroundColor = new Color(12, 12, 16, 235);
                _userInput.BorderColor = ModernHudTheme.BorderInner;
                _passwordInput.BorderColor = ModernHudTheme.BorderInner;
                _userInput.BorderThickness = 1;
                _passwordInput.BorderThickness = 1;
                _classicOkButton.X = LoginLayout.OkX;
                _classicOkButton.Y = LoginLayout.OkY;
                _classicOkButton.ViewSize = new Point(LoginLayout.OkWidth, LoginLayout.OkHeight);
                _classicCancelButton.X = LoginLayout.CancelX;
                _classicCancelButton.Y = LoginLayout.CancelY;
                _classicCancelButton.ViewSize = new Point(LoginLayout.CancelWidth, LoginLayout.CancelHeight);
                _switchAccountButton.X = LoginLayout.OkX;
                _switchAccountButton.Y = LoginLayout.OkY + LoginLayout.OkHeight + 10;
                _switchAccountButton.ViewSize = new Point((LoginLayout.CancelX + LoginLayout.CancelWidth) - LoginLayout.OkX, 34);
                _switchAccountButton.FontSize = 12f;

                _savedAccountsHeader.Y = LoginLayout.PanelHeight - 6;
                _savedAccountsHeader.FontSize = 12f;
                int rowStartY = LoginLayout.PanelHeight + 18;
                for (int i = 0; i < MuGame.MaxSavedAccounts; i++)
                {
                    int rowY = rowStartY + i * 32;
                    _savedAccountButtons[i].X = 18;
                    _savedAccountButtons[i].Y = rowY;
                    _savedAccountButtons[i].ViewSize = new Point(214, 28);
                    _savedAccountButtons[i].FontSize = 12f;

                    _savedAccountDeleteButtons[i].X = 236;
                    _savedAccountDeleteButtons[i].Y = rowY;
                    _savedAccountDeleteButtons[i].ViewSize = new Point(46, 28);
                    _savedAccountDeleteButtons[i].FontSize = 11.5f;
                }
            }
            else
            {
                _line1.X = 14;
                _line1.Y = 48;
                _line2.X = 14;
                _line2.Y = hasSaved ? 188 : 206;
                _userLabel.X = 24;
                _userLabel.Y = hasSaved ? 104 : 114;
                _userLabel.ViewSize = new Point(78, 28);
                _userLabel.FontSize = 15f;
                _passwordLabel.X = 24;
                _passwordLabel.Y = hasSaved ? 146 : 160;
                _passwordLabel.ViewSize = new Point(78, 28);
                _passwordLabel.FontSize = 15f;
                _userInput.X = 112;
                _userInput.Y = hasSaved ? 100 : 110;
                _passwordInput.X = 112;
                _passwordInput.Y = hasSaved ? 142 : 156;
                int inputW = hasSaved ? 294 : 276;
                _userInput.ViewSize = new Point(inputW, 30);
                _passwordInput.ViewSize = new Point(inputW, 30);
                _userInput.FontSize = 14.5f;
                _passwordInput.FontSize = 14.5f;
                _userInput.Skin = TextFieldSkin.NineSlice;
                _passwordInput.Skin = TextFieldSkin.NineSlice;

                if (hasSaved)
                {
                    _okButton.Align = ControlAlign.None;
                    _okButton.X = 86;
                    _okButton.Y = 198;
                    _okButton.ViewSize = new Point(96, 42);

                    _switchAccountButton.X = 204;
                    _switchAccountButton.Y = 199;
                    _switchAccountButton.ViewSize = new Point(150, 40);
                    _switchAccountButton.FontSize = 14.5f;

                    _savedAccountsHeader.Y = 250;
                    _savedAccountsHeader.FontSize = 13f;

                    for (int i = 0; i < MuGame.MaxSavedAccounts; i++)
                    {
                        int rowY = 276 + i * 38;
                        _savedAccountButtons[i].X = 28;
                        _savedAccountButtons[i].Y = rowY;
                        _savedAccountButtons[i].ViewSize = new Point(330, 34);
                        _savedAccountButtons[i].FontSize = 14f;

                        _savedAccountDeleteButtons[i].X = 364;
                        _savedAccountDeleteButtons[i].Y = rowY;
                        _savedAccountDeleteButtons[i].ViewSize = new Point(48, 34);
                        _savedAccountDeleteButtons[i].FontSize = 13f;
                    }
                }
                else
                {
                    _okButton.Align = ControlAlign.HorizontalCenter;
                    _okButton.Y = 222;
                    _okButton.ViewSize = new Point(96, 44);
                    _switchAccountButton.X = 100;
                    _switchAccountButton.Y = 278;
                    _switchAccountButton.ViewSize = new Point(220, 40);
                    _switchAccountButton.FontSize = 14.5f;
                }
            }

            _okButton.Visible = !classic;
            _okButton.Interactive = !classic;
            _classicOkButton.Visible = classic;
            _classicOkButton.Interactive = classic;
            _classicCancelButton.Visible = classic;
            _classicCancelButton.Interactive = classic;
            _switchAccountButton.Visible = true;
            _switchAccountButton.Interactive = true;
            _savedAccountsHeader.Visible = hasSaved;
            _line1.Visible = !classic;
            _line2.Visible = !classic;
            _line1.ViewSize = new Point(Math.Max(1, ControlSize.X - 28), 8);
            _line2.ViewSize = new Point(Math.Max(1, ControlSize.X - 28), 5);
        }

        public override void Draw(GameTime gameTime)
        {
            if (LoginUiTheme.UseModernLayout)
            {
                base.Draw(gameTime);
                return;
            }

            if (Status != GameControlStatus.Ready || !Visible)
                return;

            SpriteBatch sprite = GraphicsManager.Instance.Sprite;
            Rectangle rect = DisplayRectangle;
            UiDrawHelper.DrawPanel(sprite, rect, ModernHudTheme.BgDark * 0.98f,
                ModernHudTheme.BorderInner, ModernHudTheme.BorderOuter,
                ModernHudTheme.BorderHighlight, withGlow: true,
                glowColor: ModernHudTheme.AccentGlow * 0.45f);

            Rectangle header = new(rect.X + 10, rect.Y + 39, rect.Width - 20, 1);
            sprite.Draw(GraphicsManager.Instance.Pixel, header, ModernHudTheme.Accent * 0.7f);
            Rectangle separator = new(rect.X + 10, rect.Y + LoginLayout.LineBottomY, rect.Width - 20, 1);
            sprite.Draw(GraphicsManager.Instance.Pixel, separator, ModernHudTheme.BorderInner * 0.8f);

            _titleLabel.Draw(gameTime);
            _serverNameLabel.Draw(gameTime);
            _userLabel.Draw(gameTime);
            _passwordLabel.Draw(gameTime);
            _userInput.Draw(gameTime);
            _passwordInput.Draw(gameTime);
            _classicOkButton.Draw(gameTime);
            _classicCancelButton.Draw(gameTime);
            _switchAccountButton.Draw(gameTime);
            if (_savedAccountsHeader.Visible)
                _savedAccountsHeader.Draw(gameTime);
            for (int i = 0; i < MuGame.MaxSavedAccounts; i++)
            {
                if (_savedAccountButtons[i].Visible)
                    _savedAccountButtons[i].Draw(gameTime);
                if (_savedAccountDeleteButtons[i].Visible)
                    _savedAccountDeleteButtons[i].Draw(gameTime);
            }
        }

        public void RefreshSavedAccounts()
        {
            _savedAccounts = MuGame.GetSavedAccounts();
            UpdateSavedAccountButtons();
            ApplyThemeLayout();
        }

        private void UpdateSavedAccountButtons()
        {
            string currentUser = (_userInput?.Value ?? string.Empty).Trim();
            int count = Math.Min(_savedAccounts.Count, MuGame.MaxSavedAccounts);
            for (int i = 0; i < MuGame.MaxSavedAccounts; i++)
            {
                bool active = i < count;
                var accountBtn = _savedAccountButtons[i];
                var deleteBtn = _savedAccountDeleteButtons[i];
                accountBtn.Visible = active;
                accountBtn.Interactive = active;
                deleteBtn.Visible = active;
                deleteBtn.Interactive = active;

                if (!active)
                    continue;

                var entry = _savedAccounts[i];
                bool isSelected = !string.IsNullOrWhiteSpace(currentUser) &&
                                  string.Equals(currentUser, entry.Username, StringComparison.OrdinalIgnoreCase);

                accountBtn.Text = isSelected
                    ? (Localization.Loc.IsChinese
                        ? $"{i + 1}. {entry.Username}（当前）"
                        : $"{i + 1}. {entry.Username} (Selected)")
                    : $"{i + 1}. {entry.Username}";
                accountBtn.BackgroundColor = isSelected ? SavedSlotActiveBg : SavedSlotBg;
                accountBtn.HoverBackgroundColor = Color.Lerp(accountBtn.BackgroundColor, Color.White, 0.14f);
                accountBtn.PressedBackgroundColor = Color.Lerp(accountBtn.BackgroundColor, Color.Black, 0.14f);
                accountBtn.TextColor = isSelected ? ModernHudTheme.TextGold : ModernHudTheme.TextWhite;
                accountBtn.BorderColor = isSelected ? ModernHudTheme.TextGold : ModernHudTheme.BorderInner;
                accountBtn.BorderThickness = isSelected ? 2 : 1;
            }
        }

        private void SelectSavedAccount(int index)
        {
            if (index < 0 || index >= _savedAccounts.Count)
                return;

            var entry = _savedAccounts[index];
            _userInput.Value = entry.Username;
            _passwordInput.Value = entry.Password;
            _userInput.OnBlur();
            _passwordInput.OnBlur();
            if (Scene != null && (Scene.FocusControl == _userInput || Scene.FocusControl == _passwordInput))
                Scene.FocusControl = null;

            MuGame.PersistQuickLoginCredentials(entry.Username, entry.Password);
            UpdateSavedAccountButtons();
        }

        private void DeleteSavedAccount(int index)
        {
            if (index < 0 || index >= _savedAccounts.Count)
                return;

            string targetUser = _savedAccounts[index].Username;
            bool matchedCurrent = string.Equals(
                (_userInput.Value ?? string.Empty).Trim(),
                targetUser,
                StringComparison.OrdinalIgnoreCase);

            MuGame.RemoveSavedAccount(targetUser);
            if (matchedCurrent)
            {
                _userInput.Value = string.Empty;
                _passwordInput.Value = string.Empty;
            }

            RefreshSavedAccounts();
        }

        // Public Methods
        /// <summary>
        /// Sets focus on the username field (called from the scene).
        /// </summary>
        public void FocusUsername()
        {
            MuGame.ScheduleOnMainThread(() =>
            {
                // If saved credentials are already pre-filled, never auto-focus the username box
                // (avoids popping up the Android soft keyboard every time the player re-logs in).
                bool hasSavedCredentials =
                    !string.IsNullOrWhiteSpace(_userInput?.Value) &&
                    !string.IsNullOrWhiteSpace(_passwordInput?.Value);
                if (hasSavedCredentials)
                {
                    _userInput?.OnBlur();
                    _passwordInput?.OnBlur();
                    if (Scene != null && (Scene.FocusControl == _userInput || Scene.FocusControl == _passwordInput))
                        Scene.FocusControl = null;
                    return;
                }

                // On mobile, only pop up the keyboard when the player explicitly taps an input box.
                if (OperatingSystem.IsAndroid() || OperatingSystem.IsIOS())
                    return;

                Scene?.FocusControlIfInteractive(_userInput);
                _userInput?.OnFocus();
                _passwordInput?.OnBlur();
            });
        }

        public override void Update(GameTime gameTime)
        {
            // Handle Tab key when neither input box is currently focused (focused boxes handle Tab via TabKeyPressed)
            if (!_userInput.IsFocused && !_passwordInput.IsFocused &&
                MuGame.Instance.Keyboard.IsKeyDown(Keys.Tab) && MuGame.Instance.PrevKeyboard.IsKeyUp(Keys.Tab))
            {
                SwitchFocusToUsername();
            }
            // Allow pressing Enter directly when credentials are already pre-filled
            else if (Visible &&
                     !_userInput.IsFocused &&
                     !_passwordInput.IsFocused &&
                     !string.IsNullOrWhiteSpace(_userInput.Value) &&
                     !string.IsNullOrWhiteSpace(_passwordInput.Value) &&
                     MuGame.Instance.Keyboard.IsKeyDown(Keys.Enter) &&
                     MuGame.Instance.PrevKeyboard.IsKeyUp(Keys.Enter))
            {
                AttemptLogin();
            }
            base.Update(gameTime);
        }

        private void SwitchFocusToPassword()
        {
            _userInput.OnBlur();
            _passwordInput.OnFocus();
        }

        private void SwitchFocusToUsername()
        {
            _passwordInput.OnBlur();
            _userInput.OnFocus();
        }

        private void UserInput_EnterPressed(object sender, EventArgs e)
        {
            if (string.IsNullOrEmpty(_passwordInput.Value))
                SwitchFocusToPassword();
            else
                AttemptLogin();
        }

        // Protected Methods
        protected override void OnScreenSizeChanged()
        {
            ApplyThemeLayout();
            base.OnScreenSizeChanged();
        }

        // Private Methods
        // Method called after clicking the OK button
        private void OkButton_Click(object sender, EventArgs e)
        {
            AttemptLogin();
        }

        private void CancelButton_Click(object sender, EventArgs e)
        {
            _userInput.OnBlur();
            _passwordInput.OnBlur();
            CancelAttempt?.Invoke(this, EventArgs.Empty);
        }

        private void SwitchAccountButton_Click(object sender, EventArgs e)
        {
            _userInput.Value = string.Empty;
            _passwordInput.Value = string.Empty;
            MuGame.ClearQuickLoginCredentials();
            Networking.QuickLoginHelper.SuppressAutoLogin();
            MuGame.Network?.ClearAutoReconnectSession();
            UpdateSavedAccountButtons();
            SwitchFocusToUsername();
        }

        // Method called after pressing Enter in the password field
        private void PasswordInput_EnterPressed(object sender, EventArgs e)
        {
            AttemptLogin();
        }

        // Invokes the LoginAttempt event
        private void AttemptLogin()
        {
            // Blur fields to hide soft keyboard (especially on mobile) after submitting.
            _userInput.OnBlur();
            _passwordInput.OnBlur();
            if (Scene != null && (Scene.FocusControl == _userInput || Scene.FocusControl == _passwordInput))
            {
                Scene.FocusControl = null; // keep focus cleared so keyboard stays hidden
            }

            if (!string.IsNullOrWhiteSpace(_userInput.Value))
            {
                MuGame.PersistQuickLoginCredentials(_userInput.Value, _passwordInput.Value);
            }

            LoginAttempt?.Invoke(this, EventArgs.Empty);
        }
    }
}
