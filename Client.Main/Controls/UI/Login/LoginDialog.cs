using Client.Main.Models;
using Client.Main.Controls.UI.Common;
using Client.Main.Controllers;
using Client.Main.Controls.UI.Game.Common;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using System;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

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
        private readonly ButtonControl _registerButton;
        private readonly ButtonControl _classicOkButton;
        private readonly ButtonControl _classicCancelButton;
        private bool _registering;
        private static readonly HttpClient _registerHttp = new() { Timeout = TimeSpan.FromSeconds(10) };
        private static readonly Regex _usernameRegex = new("^[a-zA-Z0-9]{4,10}$", RegexOptions.Compiled);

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

            _passwordInput.ValueChanged += PasswordInput_EnterPressed; // Use dedicated method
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
                X = 72,
                Y = 160
            };
            _okButton.Click += OkButton_Click; // Use dedicated method
            Controls.Add(_okButton);

            _registerButton = CreateClassicButton(
                Localization.Loc.IsChinese ? "注册账号" : "Register",
                new Color(175, 128, 38, 240));
            _registerButton.X = 148;
            _registerButton.Y = 160;
            _registerButton.ViewSize = new Point(86, 26);
            _registerButton.BorderColor = new Color(241, 188, 37);
            _registerButton.Click += RegisterButton_Click;
            Controls.Add(_registerButton);

            _classicOkButton = CreateClassicButton(Localization.Loc.IsChinese ? "登录" : "OK", ModernHudTheme.Success);
            _classicOkButton.Click += OkButton_Click;
            Controls.Add(_classicOkButton);

            _classicCancelButton = CreateClassicButton(Localization.Loc.IsChinese ? "取消" : "CANCEL", ModernHudTheme.BgLight);
            _classicCancelButton.Click += CancelButton_Click;
            Controls.Add(_classicCancelButton);

            ApplyThemeLayout();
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
            ControlSize = classic
                ? new Point(LoginLayout.PanelWidth, LoginLayout.PanelHeight)
                : new Point(300, 200);

            _serverNameLabel.TextColor = classic ? ModernHudTheme.TextGold : new Color(241, 188, 37);
            _titleLabel.TextColor = classic ? ModernHudTheme.TextWhite : Color.WhiteSmoke;
            _userLabel.TextColor = classic ? ModernHudTheme.TextWhite : Color.WhiteSmoke;
            _passwordLabel.TextColor = classic ? ModernHudTheme.TextWhite : Color.WhiteSmoke;
            _userInput.TextColor = classic ? ModernHudTheme.TextWhite : Color.White;
            _passwordInput.TextColor = classic ? ModernHudTheme.TextWhite : Color.White;
            _userInput.Interactive = true;
            _passwordInput.Interactive = true;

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
            }
            else
            {
                _line1.X = 10;
                _line1.Y = 40;
                _line2.X = 10;
                _line2.Y = 150;
                _userLabel.X = 20;
                _userLabel.Y = 90;
                _passwordLabel.X = 20;
                _passwordLabel.Y = 120;
                _userInput.X = 100;
                _userInput.Y = 87;
                _passwordInput.X = 100;
                _passwordInput.Y = 117;
                _userInput.ViewSize = new Point(176, 14);
                _passwordInput.ViewSize = new Point(176, 14);
                _userInput.Skin = TextFieldSkin.NineSlice;
                _passwordInput.Skin = TextFieldSkin.NineSlice;
            }

            _okButton.Visible = !classic;
            _okButton.Interactive = !classic;
            _registerButton.Visible = !classic;
            _registerButton.Interactive = !classic;
            _classicOkButton.Visible = classic;
            _classicOkButton.Interactive = classic;
            _classicCancelButton.Visible = classic;
            _classicCancelButton.Interactive = classic;
            _line1.Visible = !classic;
            _line2.Visible = !classic;
            _line1.ViewSize = new Point(Math.Max(1, ControlSize.X - 20), 8);
            _line2.ViewSize = new Point(Math.Max(1, ControlSize.X - 20), 5);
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
            // Handle Tab key to switch focus between input fields
            if (MuGame.Instance.Keyboard.IsKeyDown(Keys.Tab) && MuGame.Instance.PrevKeyboard.IsKeyUp(Keys.Tab))
            {
                if (_userInput.IsFocused)
                {
                    _userInput.OnBlur();
                    _passwordInput.OnFocus();
                }
                else if (_passwordInput.IsFocused)
                {
                    _passwordInput.OnBlur();
                    _userInput.OnFocus();
                }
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

        private void RegisterButton_Click(object sender, EventArgs e)
        {
            if (_registering)
                return;

            _userInput.OnBlur();
            _passwordInput.OnBlur();
            if (Scene != null && (Scene.FocusControl == _userInput || Scene.FocusControl == _passwordInput))
                Scene.FocusControl = null;

            string username = (_userInput.Value ?? string.Empty).Trim();
            string password = (_passwordInput.Value ?? string.Empty).Trim();

            if (!_usernameRegex.IsMatch(username) || password.Length < 4 || password.Length > 20)
            {
                MessageWindow.Show(Localization.Loc.IsChinese
                    ? "请先在上方输入想注册的账号（4~10位字母或数字）和密码（4~20位），再点「注册账号」。"
                    : "Enter a username (4-10 letters/digits) and password (4-20 chars) first, then tap Register.");
                return;
            }

            _registering = true;
            _registerButton.Text = Localization.Loc.IsChinese ? "注册中..." : "...";
            _ = RegisterAccountAsync(username, password);
        }

        private async Task RegisterAccountAsync(string username, string password)
        {
            string resultMsg;
            bool success = false;
            try
            {
                string host = MuGame.AppSettings?.ConnectServerHost;
                if (string.IsNullOrWhiteSpace(host) || host == "127.0.0.1")
                    host = "47.107.70.67";

                string url = $"http://{host}:5018/api/register";
                string payload = JsonSerializer.Serialize(new { username, password });
                using var content = new StringContent(payload, Encoding.UTF8, "application/json");
                using var resp = await _registerHttp.PostAsync(url, content).ConfigureAwait(false);
                string body = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);

                using var doc = JsonDocument.Parse(body);
                success = doc.RootElement.TryGetProperty("ok", out var okProp) && okProp.GetBoolean();
                resultMsg = doc.RootElement.TryGetProperty("message", out var msgProp)
                    ? (msgProp.GetString() ?? (success ? "注册成功！" : "注册失败"))
                    : (success ? "注册成功！" : "注册失败");
            }
            catch
            {
                resultMsg = Localization.Loc.IsChinese
                    ? "无法连接注册服务器，请检查网络或访问 http://47.107.70.67:5018 注册。"
                    : "Could not reach registration server.";
            }

            MuGame.ScheduleOnMainThread(() =>
            {
                _registering = false;
                _registerButton.Text = Localization.Loc.IsChinese ? "注册账号" : "Register";
                if (success && (OperatingSystem.IsAndroid() || OperatingSystem.IsIOS()))
                {
                    MuGame.PersistQuickLoginCredentials(username, password);
                }
                MessageWindow.Show(resultMsg);
            });
        }

        private void CancelButton_Click(object sender, EventArgs e)
        {
            _userInput.OnBlur();
            _passwordInput.OnBlur();
            CancelAttempt?.Invoke(this, EventArgs.Empty);
        }

        // Method called after pressing Enter in the password field
        private void PasswordInput_EnterPressed(object sender, EventArgs e)
        {
            // ValueChanged is also invoked on text change,
            // so we check if Enter was just pressed.
            bool enterPressed = MuGame.Instance.Keyboard.IsKeyDown(Keys.Enter) &&
                                MuGame.Instance.PrevKeyboard.IsKeyUp(Keys.Enter);

            if (enterPressed)
            {
                AttemptLogin();
            }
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
