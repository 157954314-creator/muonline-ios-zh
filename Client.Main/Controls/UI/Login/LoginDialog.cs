using Client.Main.Configuration;
using Client.Main.Content;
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
        private Texture2D _dragonFrameTexture;
        private Texture2D _stoneBtnTexture;
        private Texture2D _stoneSmallBtnTexture;

        private const int DragonSrcW = 329;
        private const int DragonSrcTopH = 108;
        private const int DragonSrcMidY = 108;
        private const int DragonSrcMidH = 58;
        private const int DragonSrcBotY = 166;
        private const int DragonSrcBotH = 79;
        private const int StoneBtnSrcW = 108;
        private const int StoneSmallBtnSrcW = 64;
        private const int StoneBtnFrameH = 29;
        private const int DragonPanelWidth = 434;
        private const int DragonDstTopH = 142;
        private const int DragonDstBotH = 104;

        private static readonly Color SavedSlotBg = new(24, 30, 44, 232);
        private static readonly Color SavedSlotActiveBg = new(44, 58, 84, 242);
        private static readonly Color SavedSlotDeleteBg = new(115, 36, 36, 228);

        // Refined dark-obsidian & brushed-gold palette for Modern login dialog
        private static readonly Color PanelBgTop = new(18, 24, 38, 240);
        private static readonly Color PanelBgBottom = new(9, 13, 22, 248);
        private static readonly Color HeaderBgTop = new(29, 39, 60, 236);
        private static readonly Color HeaderBgBottom = new(17, 23, 38, 236);
        private static readonly Color GoldAccent = new(220, 180, 94, 245);
        private static readonly Color GoldBorder = new(196, 156, 76, 220);
        private static readonly Color PanelBorderOuter = new(6, 9, 16, 250);
        private static readonly Color PanelBorderInner = new(82, 98, 128, 200);
        private static readonly Color InputBg = new(10, 14, 23, 246);
        private static readonly Color InputBorder = new(70, 88, 118, 225);
        private static readonly Color InputBorderFocused = new(226, 186, 98, 245);
        private static readonly Color LoginBtnTop = new(202, 148, 46, 248);
        private static readonly Color LoginBtnBottom = new(144, 96, 22, 248);
        private static readonly Color LoginBtnBorder = new(245, 210, 128, 245);
        private static readonly Color SecondaryBtnTop = new(48, 60, 84, 240);
        private static readonly Color SecondaryBtnBottom = new(30, 38, 56, 246);
        private static readonly Color SecondaryBtnBorder = new(96, 118, 154, 220);
        private static readonly Color SlotTop = new(26, 33, 50, 234);
        private static readonly Color SlotBottom = new(17, 22, 35, 240);
        private static readonly Color SlotBorder = new(66, 82, 110, 205);
        private static readonly Color SlotActiveTop = new(45, 60, 90, 244);
        private static readonly Color SlotActiveBottom = new(28, 39, 62, 246);
        private static readonly Color DeleteBtnTop = new(118, 40, 46, 230);
        private static readonly Color DeleteBtnBottom = new(82, 24, 30, 238);
        private static readonly Color DeleteBtnBorder = new(176, 78, 84, 215);

        // Properties
        public string ServerName
        {
            get => _serverNameLabel.Text;
            set
            {
                string raw = (value ?? string.Empty).Trim();
                if (!string.IsNullOrEmpty(raw) && !raw.StartsWith("[", StringComparison.Ordinal))
                    _serverNameLabel.Text = $"[{raw}]";
                else
                    _serverNameLabel.Text = raw;
            }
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
                Text = Localization.Loc.IsChinese ? "[奇迹服务器 1线]" : "[OpenMU Server 1]",
                Align = ControlAlign.HorizontalCenter,
                Y = 55,
                FontSize = 12,
                TextColor = Color.White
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
                Text = Localization.Loc.IsChinese ? "已存账号 · 点击切换" : "Saved Accounts · Tap to Switch",
                Align = ControlAlign.HorizontalCenter,
                FontSize = 12.5f,
                TextColor = new Color(204, 178, 122),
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

        public override async System.Threading.Tasks.Task Load()
        {
            await base.Load();
            _dragonFrameTexture = await TryLoadTextureAsync("Interface/login_back.tga");
            _stoneBtnTexture = await TryLoadTextureAsync("Interface/newui_btn_empty.tga");
            _stoneSmallBtnTexture = await TryLoadTextureAsync("Interface/newui_btn_empty_small.tga");
            ApplyThemeLayout();
        }

        private static async System.Threading.Tasks.Task<Texture2D> TryLoadTextureAsync(string path)
        {
            try
            {
                return await TextureLoader.Instance.PrepareAndGetTexture(path);
            }
            catch
            {
                return null;
            }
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
            bool useDragonFrame = !classic && _dragonFrameTexture != null;
            int savedCount = Math.Min(_savedAccounts.Count, MuGame.MaxSavedAccounts);
            bool hasSaved = savedCount > 0;

            int modernHeight = useDragonFrame
                ? (hasSaved ? (368 + savedCount * 38) : 324)
                : (hasSaved ? (282 + savedCount * 42 - 8 + 24) : 258);
            int classicHeight = hasSaved ? (LoginLayout.PanelHeight + 28 + savedCount * 32 + 8) : LoginLayout.PanelHeight;

            ControlSize = classic
                ? new Point(LoginLayout.PanelWidth, classicHeight)
                : new Point(useDragonFrame ? DragonPanelWidth : 420, modernHeight);
            ViewSize = ControlSize;

            _titleLabel.Visible = !useDragonFrame;
            _titleLabel.Y = classic ? 18 : 14;
            _titleLabel.FontSize = classic ? 14f : 17f;
            _serverNameLabel.Y = classic ? LoginLayout.ServerY : (useDragonFrame ? 80 : 60);
            _serverNameLabel.FontSize = classic ? 14f : (useDragonFrame ? 14.5f : 13.5f);

            _serverNameLabel.TextColor = classic
                ? ModernHudTheme.TextGold
                : (useDragonFrame ? new Color(242, 242, 242) : new Color(244, 198, 78));
            _titleLabel.TextColor = classic ? ModernHudTheme.TextWhite : new Color(248, 236, 206);
            _userLabel.TextColor = classic ? ModernHudTheme.TextWhite : (useDragonFrame ? new Color(235, 235, 235) : new Color(216, 222, 234));
            _passwordLabel.TextColor = classic ? ModernHudTheme.TextWhite : (useDragonFrame ? new Color(235, 235, 235) : new Color(216, 222, 234));
            _userInput.TextColor = Color.White;
            _passwordInput.TextColor = Color.White;
            _userInput.Interactive = true;
            _passwordInput.Interactive = true;
            _switchAccountButton.Text = hasSaved
                ? (Localization.Loc.IsChinese ? "新增账号" : "New Account")
                : (Localization.Loc.IsChinese ? "切换账号" : "Switch Account");

            if (classic)
            {
                _serverNameLabel.Align = ControlAlign.HorizontalCenter;
                _savedAccountsHeader.Align = ControlAlign.HorizontalCenter;
                _classicOkButton.Text = Localization.Loc.IsChinese ? "登录" : "OK";
                _classicOkButton.BackgroundColor = ModernHudTheme.Success;
                _classicOkButton.HoverBackgroundColor = Color.Lerp(ModernHudTheme.Success, Color.White, 0.15f);
                _classicOkButton.PressedBackgroundColor = Color.Lerp(ModernHudTheme.Success, Color.Black, 0.15f);
                _switchAccountButton.BackgroundColor = ModernHudTheme.BgLight;
                _switchAccountButton.HoverBackgroundColor = Color.Lerp(ModernHudTheme.BgLight, Color.White, 0.15f);
                _switchAccountButton.PressedBackgroundColor = Color.Lerp(ModernHudTheme.BgLight, Color.Black, 0.15f);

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
                _classicOkButton.FontSize = 12f;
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
            else if (useDragonFrame)
            {
                // Authentic S6 dragon-frame stone layout (login_back.OZT 329x245 scaled 1.32x -> 434px wide)
                _serverNameLabel.Align = ControlAlign.None;
                _serverNameLabel.AutoViewSize = false;
                _serverNameLabel.TextAlign = HorizontalAlign.Center;
                _serverNameLabel.X = 48;
                _serverNameLabel.ViewSize = new Point(326, 24);

                _userLabel.X = 46;
                _userLabel.Y = 124;
                _userLabel.ViewSize = new Point(54, 24);
                _userLabel.FontSize = 14.5f;

                _passwordLabel.X = 46;
                _passwordLabel.Y = 166;
                _passwordLabel.ViewSize = new Point(54, 24);
                _passwordLabel.FontSize = 14.5f;

                const int inputX = 110;
                const int inputW = 266;
                const int inputH = 34;

                _userInput.X = inputX;
                _userInput.Y = 117;
                _userInput.ViewSize = new Point(inputW, inputH);
                _userInput.FontSize = 14.5f;
                _userInput.Skin = TextFieldSkin.Flat;
                _userInput.BackgroundColor = new Color(14, 14, 16, 244);
                _userInput.BorderColor = new Color(172, 174, 178, 235);
                _userInput.BorderThickness = 1;

                _passwordInput.X = inputX;
                _passwordInput.Y = 159;
                _passwordInput.ViewSize = new Point(inputW, inputH);
                _passwordInput.FontSize = 14.5f;
                _passwordInput.Skin = TextFieldSkin.Flat;
                _passwordInput.BackgroundColor = new Color(14, 14, 16, 244);
                _passwordInput.BorderColor = new Color(172, 174, 178, 235);
                _passwordInput.BorderThickness = 1;

                // S6 silver-beveled stone buttons aligned under inputs (clears bottom-left dragon head)
                const int btnY = 205;
                const int btnH = 36;
                const int btnW = 114;
                const int btnGap = 12;

                _classicOkButton.Text = Localization.Loc.IsChinese ? "登  录" : "OK";
                _classicOkButton.X = 136;
                _classicOkButton.Y = btnY;
                _classicOkButton.ViewSize = new Point(btnW, btnH);
                _classicOkButton.FontSize = 14.5f;
                _classicOkButton.TextColor = new Color(248, 210, 102);
                _classicOkButton.HoverTextColor = new Color(255, 232, 142);
                SetTransparentBackground(_classicOkButton);

                _switchAccountButton.X = 136 + btnW + btnGap;
                _switchAccountButton.Y = btnY;
                _switchAccountButton.ViewSize = new Point(btnW, btnH);
                _switchAccountButton.FontSize = 13.5f;
                _switchAccountButton.TextColor = new Color(236, 238, 242);
                _switchAccountButton.HoverTextColor = Color.White;
                SetTransparentBackground(_switchAccountButton);

                _savedAccountsHeader.Align = ControlAlign.None;
                _savedAccountsHeader.AutoViewSize = false;
                _savedAccountsHeader.TextAlign = HorizontalAlign.Center;
                _savedAccountsHeader.X = 48;
                _savedAccountsHeader.Y = 256;
                _savedAccountsHeader.ViewSize = new Point(328, 20);
                _savedAccountsHeader.FontSize = 12.5f;
                _savedAccountsHeader.TextColor = new Color(224, 194, 124);

                const int slotX = 48;
                const int delW = 54;
                const int rowGapX = 6;
                const int slotW = 328 - delW - rowGapX; // 268
                for (int i = 0; i < MuGame.MaxSavedAccounts; i++)
                {
                    int rowY = 280 + i * 38;
                    _savedAccountButtons[i].X = slotX;
                    _savedAccountButtons[i].Y = rowY;
                    _savedAccountButtons[i].ViewSize = new Point(slotW, 32);
                    _savedAccountButtons[i].FontSize = 13.5f;
                    SetTransparentBackground(_savedAccountButtons[i]);

                    _savedAccountDeleteButtons[i].X = slotX + slotW + rowGapX;
                    _savedAccountDeleteButtons[i].Y = rowY;
                    _savedAccountDeleteButtons[i].ViewSize = new Point(delW, 32);
                    _savedAccountDeleteButtons[i].FontSize = 12.5f;
                    _savedAccountDeleteButtons[i].TextColor = new Color(246, 224, 224);
                    _savedAccountDeleteButtons[i].HoverTextColor = Color.White;
                    SetTransparentBackground(_savedAccountDeleteButtons[i]);
                }
            }
            else
            {
                _serverNameLabel.Align = ControlAlign.HorizontalCenter;
                _serverNameLabel.AutoViewSize = true;
                _savedAccountsHeader.Align = ControlAlign.HorizontalCenter;
                _savedAccountsHeader.AutoViewSize = true;

                const int padX = 28;
                const int labelW = 48;
                const int labelGap = 10;
                const int inputX = padX + labelW + labelGap; // 86
                int inputW = ControlSize.X - inputX - padX;  // 306
                const int inputH = 36;

                _userLabel.X = padX;
                _userLabel.Y = 102;
                _userLabel.ViewSize = new Point(labelW, 24);
                _userLabel.FontSize = 14.5f;

                _passwordLabel.X = padX;
                _passwordLabel.Y = 148;
                _passwordLabel.ViewSize = new Point(labelW, 24);
                _passwordLabel.FontSize = 14.5f;

                _userInput.X = inputX;
                _userInput.Y = 95;
                _userInput.ViewSize = new Point(inputW, inputH);
                _userInput.FontSize = 14.5f;
                _userInput.Skin = TextFieldSkin.Flat;
                _userInput.BackgroundColor = InputBg;
                _userInput.BorderColor = InputBorder;
                _userInput.BorderThickness = 1;

                _passwordInput.X = inputX;
                _passwordInput.Y = 141;
                _passwordInput.ViewSize = new Point(inputW, inputH);
                _passwordInput.FontSize = 14.5f;
                _passwordInput.Skin = TextFieldSkin.Flat;
                _passwordInput.BackgroundColor = InputBg;
                _passwordInput.BorderColor = InputBorder;
                _passwordInput.BorderThickness = 1;

                // Action row: primary gold "登录" + secondary slate "新增账号" / "切换账号", flush with padX
                int contentW = ControlSize.X - padX * 2; // 364
                const int btnGap = 12;
                int loginW = 212;
                int switchW = contentW - loginW - btnGap; // 140
                const int btnY = 192;
                const int btnH = 40;

                _classicOkButton.Text = Localization.Loc.IsChinese ? "登  录" : "Login";
                _classicOkButton.X = padX;
                _classicOkButton.Y = btnY;
                _classicOkButton.ViewSize = new Point(loginW, btnH);
                _classicOkButton.FontSize = 15.5f;
                _classicOkButton.TextColor = new Color(255, 250, 236);
                _classicOkButton.HoverTextColor = Color.White;
                SetTransparentBackground(_classicOkButton);

                _switchAccountButton.X = padX + loginW + btnGap;
                _switchAccountButton.Y = btnY;
                _switchAccountButton.ViewSize = new Point(switchW, btnH);
                _switchAccountButton.FontSize = 14f;
                _switchAccountButton.TextColor = new Color(224, 230, 242);
                _switchAccountButton.HoverTextColor = Color.White;
                SetTransparentBackground(_switchAccountButton);

                _savedAccountsHeader.Y = 256;
                _savedAccountsHeader.FontSize = 12.5f;

                const int delW = 56;
                const int rowGapX = 8;
                int slotW = contentW - delW - rowGapX; // 300
                for (int i = 0; i < MuGame.MaxSavedAccounts; i++)
                {
                    int rowY = 282 + i * 42;
                    _savedAccountButtons[i].X = padX;
                    _savedAccountButtons[i].Y = rowY;
                    _savedAccountButtons[i].ViewSize = new Point(slotW, 34);
                    _savedAccountButtons[i].FontSize = 13.5f;
                    SetTransparentBackground(_savedAccountButtons[i]);

                    _savedAccountDeleteButtons[i].X = padX + slotW + rowGapX;
                    _savedAccountDeleteButtons[i].Y = rowY;
                    _savedAccountDeleteButtons[i].ViewSize = new Point(delW, 34);
                    _savedAccountDeleteButtons[i].FontSize = 12.5f;
                    _savedAccountDeleteButtons[i].TextColor = new Color(246, 224, 224);
                    _savedAccountDeleteButtons[i].HoverTextColor = Color.White;
                    SetTransparentBackground(_savedAccountDeleteButtons[i]);
                }
            }

            _okButton.Visible = false;
            _okButton.Interactive = false;
            _classicOkButton.Visible = true;
            _classicOkButton.Interactive = true;
            _classicCancelButton.Visible = classic;
            _classicCancelButton.Interactive = classic;
            _switchAccountButton.Visible = true;
            _switchAccountButton.Interactive = true;
            _savedAccountsHeader.Visible = hasSaved;
            _line1.Visible = false;
            _line2.Visible = false;
        }

        private static void DrawDragonFrame3Slice(SpriteBatch sprite, Texture2D tex, Rectangle rect)
        {
            // OZTReader pads non-POT textures (login_back.OZT 329x245 -> 512x256 GPU texture);
            // crop strictly to the real 329x245 artwork bounds so the frame spans 100% of rect.Width.
            int srcW = Math.Min(DragonSrcW, tex.Width);
            int dstMidH = Math.Max(1, rect.Height - DragonDstTopH - DragonDstBotH);

            // Top slice (MU ONLINE header + top-right dragon head + top-left claw)
            sprite.Draw(
                tex,
                new Rectangle(rect.X, rect.Y, rect.Width, DragonDstTopH),
                new Rectangle(0, 0, srcW, DragonSrcTopH),
                Color.White);
            // Middle slice (pure carved stone + straight vertical borders)
            sprite.Draw(
                tex,
                new Rectangle(rect.X, rect.Y + DragonDstTopH, rect.Width, dstMidH),
                new Rectangle(0, DragonSrcMidY, srcW, DragonSrcMidH),
                Color.White);
            // Bottom slice (bottom-left dragon head + bottom corners)
            sprite.Draw(
                tex,
                new Rectangle(rect.X, rect.Y + DragonDstTopH + dstMidH, rect.Width, DragonDstBotH),
                new Rectangle(0, DragonSrcBotY, srcW, DragonSrcBotH),
                Color.White);
        }

        private static void DrawStoneButton(SpriteBatch sprite, Texture2D tex, int artWidth, int frameHeight, ButtonControl button, Color tint)
        {
            if (tex == null)
                return;

            // Use exact unpadded art dimensions (108x29 or 64x29 per state) because OZTReader POT-pads GPU textures.
            int srcW = Math.Min(artWidth, tex.Width);
            int srcH = Math.Min(frameHeight, tex.Height);
            int frameIdx = button.IsMousePressed ? 2 : (button.IsMouseOver ? 1 : 0);
            int srcY = Math.Min(frameIdx * srcH, Math.Max(0, tex.Height - srcH));
            Rectangle src = new(0, srcY, srcW, srcH);
            sprite.Draw(tex, button.DisplayRectangle, src, tint);
        }

        private static void SetTransparentBackground(ButtonControl button)
        {
            button.BackgroundColor = Color.Transparent;
            button.HoverBackgroundColor = Color.Transparent;
            button.PressedBackgroundColor = Color.Transparent;
        }

        private static void DrawStyledButton(
            SpriteBatch sprite,
            ButtonControl button,
            Color topColor,
            Color bottomColor,
            Color borderColor,
            Color topHighlight,
            bool showGoldAccentBar = false)
        {
            Rectangle rect = button.DisplayRectangle;
            Color top = topColor;
            Color bottom = bottomColor;
            Color border = borderColor;

            if (button.IsMousePressed)
            {
                top = Color.Lerp(top, Color.Black, 0.18f);
                bottom = Color.Lerp(bottom, Color.Black, 0.22f);
            }
            else if (button.IsMouseOver)
            {
                top = Color.Lerp(top, Color.White, 0.12f);
                bottom = Color.Lerp(bottom, Color.White, 0.08f);
                border = Color.Lerp(border, Color.White, 0.2f);
            }

            UiDrawHelper.DrawVerticalGradient(sprite, rect, top, bottom, maxSteps: 16);
            UiDrawHelper.DrawBorder(sprite, rect, border, thickness: 1);

            if (rect.Width > 4 && rect.Height > 4)
            {
                sprite.Draw(GraphicsManager.Instance.Pixel, new Rectangle(rect.X + 1, rect.Y + 1, rect.Width - 2, 1), topHighlight);
            }

            if (showGoldAccentBar && rect.Height > 6)
            {
                sprite.Draw(GraphicsManager.Instance.Pixel, new Rectangle(rect.X + 1, rect.Y + 2, 3, rect.Height - 4), GoldAccent);
            }
        }

        private static void DrawTaperedDivider(SpriteBatch sprite, int x, int y, int width, Color centerColor)
        {
            int half = width / 2;
            Color transparent = new(centerColor.R, centerColor.G, centerColor.B, (byte)0);
            UiDrawHelper.DrawHorizontalGradient(sprite, new Rectangle(x, y, half, 1), transparent, centerColor, maxSteps: 24);
            UiDrawHelper.DrawHorizontalGradient(sprite, new Rectangle(x + half, y, width - half, 1), centerColor, transparent, maxSteps: 24);
        }

        public override void Draw(GameTime gameTime)
        {
            if (Status != GameControlStatus.Ready || !Visible)
                return;

            SpriteBatch sprite = GraphicsManager.Instance.Sprite;
            Rectangle rect = DisplayRectangle;

            if (LoginUiTheme.UseModernLayout)
            {
                if (_dragonFrameTexture != null)
                {
                    DrawDragonFrame3Slice(sprite, _dragonFrameTexture, rect);

                    // Crisp S6 silver/gold focus-aware borders on inputs
                    Color silverBorder = new(172, 174, 178, 235);
                    _userInput.BorderColor = _userInput.IsFocused ? InputBorderFocused : silverBorder;
                    _passwordInput.BorderColor = _passwordInput.IsFocused ? InputBorderFocused : silverBorder;

                    // Authentic S6 silver-beveled stone buttons
                    if (_stoneBtnTexture != null)
                    {
                        DrawStoneButton(sprite, _stoneBtnTexture, StoneBtnSrcW, StoneBtnFrameH, _classicOkButton, Color.White);
                        DrawStoneButton(sprite, _stoneBtnTexture, StoneBtnSrcW, StoneBtnFrameH, _switchAccountButton, Color.White);
                    }
                    else
                    {
                        DrawStyledButton(sprite, _classicOkButton, LoginBtnTop, LoginBtnBottom, LoginBtnBorder, new Color(255, 236, 178, 130));
                        DrawStyledButton(sprite, _switchAccountButton, SecondaryBtnTop, SecondaryBtnBottom, SecondaryBtnBorder, new Color(255, 255, 255, 36));
                    }

                    if (_savedAccountsHeader.Visible)
                    {
                        DrawTaperedDivider(sprite, rect.X + 48, rect.Y + 250, 328, new Color(188, 184, 172, 140));
                    }

                    string curUser = (_userInput?.Value ?? string.Empty).Trim();
                    for (int i = 0; i < MuGame.MaxSavedAccounts; i++)
                    {
                        if (_savedAccountButtons[i].Visible)
                        {
                            bool isSelected = i < _savedAccounts.Count
                                && !string.IsNullOrWhiteSpace(curUser)
                                && string.Equals(curUser, _savedAccounts[i].Username, StringComparison.OrdinalIgnoreCase);

                            DrawStyledButton(
                                sprite,
                                _savedAccountButtons[i],
                                isSelected ? new Color(46, 42, 32, 232) : new Color(18, 18, 20, 220),
                                isSelected ? new Color(28, 25, 18, 238) : new Color(10, 10, 12, 232),
                                isSelected ? GoldBorder : new Color(132, 134, 140, 205),
                                isSelected ? new Color(255, 224, 148, 80) : new Color(255, 255, 255, 28),
                                showGoldAccentBar: isSelected);
                        }

                        if (_savedAccountDeleteButtons[i].Visible)
                        {
                            if (_stoneSmallBtnTexture != null)
                            {
                                DrawStoneButton(sprite, _stoneSmallBtnTexture, StoneSmallBtnSrcW, StoneBtnFrameH, _savedAccountDeleteButtons[i], new Color(235, 152, 152));
                            }
                            else
                            {
                                DrawStyledButton(sprite, _savedAccountDeleteButtons[i], DeleteBtnTop, DeleteBtnBottom, DeleteBtnBorder, new Color(255, 196, 196, 48));
                            }
                        }
                    }

                    _serverNameLabel.Draw(gameTime);
                    _userLabel.Draw(gameTime);
                    _passwordLabel.Draw(gameTime);
                    _userInput.Draw(gameTime);
                    _passwordInput.Draw(gameTime);
                    _classicOkButton.Draw(gameTime);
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

                    return;
                }

                // Fallback dark-obsidian & gold panel if login_back.tga is unavailable
                sprite.Draw(
                    GraphicsManager.Instance.Pixel,
                    new Rectangle(rect.X - 4, rect.Y - 2, rect.Width + 8, rect.Height + 10),
                    new Color(0, 0, 0, 115));

                // Main obsidian gradient panel + crisp outer/inner frame + brushed gold corner accents
                UiDrawHelper.DrawVerticalGradient(sprite, rect, PanelBgTop, PanelBgBottom, maxSteps: 32);
                UiDrawHelper.DrawBorder(sprite, rect, PanelBorderOuter, thickness: 1);
                if (rect.Width > 4 && rect.Height > 4)
                {
                    UiDrawHelper.DrawBorder(
                        sprite,
                        new Rectangle(rect.X + 1, rect.Y + 1, rect.Width - 2, rect.Height - 2),
                        PanelBorderInner,
                        thickness: 1);
                }

                // Subtle header strip
                Rectangle headerRect = new(rect.X + 2, rect.Y + 2, rect.Width - 4, 46);
                UiDrawHelper.DrawVerticalGradient(sprite, headerRect, HeaderBgTop, HeaderBgBottom, maxSteps: 16);
                DrawTaperedDivider(sprite, rect.X + 20, rect.Y + 48, rect.Width - 40, GoldAccent);
                UiDrawHelper.DrawCornerAccents(sprite, rect, GoldAccent, size: 11, thickness: 2);

                // Subtle pill badge behind server name (dynamically fits server title)
                int pillW = Math.Clamp(_serverNameLabel.ControlSize.X + 34, 176, rect.Width - 64);
                const int pillH = 26;
                Rectangle pillRect = new(rect.X + (rect.Width - pillW) / 2, rect.Y + 55, pillW, pillH);
                sprite.Draw(GraphicsManager.Instance.Pixel, pillRect, new Color(28, 34, 52, 185));
                UiDrawHelper.DrawBorder(sprite, pillRect, new Color(188, 152, 74, 145), thickness: 1);

                // Focus-aware input borders
                _userInput.BorderColor = _userInput.IsFocused ? InputBorderFocused : InputBorder;
                _passwordInput.BorderColor = _passwordInput.IsFocused ? InputBorderFocused : InputBorder;

                // Styled buttons (chrome drawn here, text drawn by ButtonControl.Draw)
                DrawStyledButton(
                    sprite,
                    _classicOkButton,
                    LoginBtnTop,
                    LoginBtnBottom,
                    LoginBtnBorder,
                    new Color(255, 236, 178, 130));

                DrawStyledButton(
                    sprite,
                    _switchAccountButton,
                    SecondaryBtnTop,
                    SecondaryBtnBottom,
                    SecondaryBtnBorder,
                    new Color(255, 255, 255, 36));

                if (_savedAccountsHeader.Visible)
                {
                    DrawTaperedDivider(sprite, rect.X + 28, rect.Y + 246, rect.Width - 56, new Color(196, 162, 92, 150));
                }

                string currentUser = (_userInput?.Value ?? string.Empty).Trim();
                for (int i = 0; i < MuGame.MaxSavedAccounts; i++)
                {
                    if (_savedAccountButtons[i].Visible)
                    {
                        bool isSelected = i < _savedAccounts.Count
                            && !string.IsNullOrWhiteSpace(currentUser)
                            && string.Equals(currentUser, _savedAccounts[i].Username, StringComparison.OrdinalIgnoreCase);

                        DrawStyledButton(
                            sprite,
                            _savedAccountButtons[i],
                            isSelected ? SlotActiveTop : SlotTop,
                            isSelected ? SlotActiveBottom : SlotBottom,
                            isSelected ? GoldBorder : SlotBorder,
                            isSelected ? new Color(255, 230, 158, 70) : new Color(255, 255, 255, 24),
                            showGoldAccentBar: isSelected);
                    }

                    if (_savedAccountDeleteButtons[i].Visible)
                    {
                        DrawStyledButton(
                            sprite,
                            _savedAccountDeleteButtons[i],
                            DeleteBtnTop,
                            DeleteBtnBottom,
                            DeleteBtnBorder,
                            new Color(255, 196, 196, 48));
                    }
                }

                _titleLabel.Draw(gameTime);
                _serverNameLabel.Draw(gameTime);
                _userLabel.Draw(gameTime);
                _passwordLabel.Draw(gameTime);
                _userInput.Draw(gameTime);
                _passwordInput.Draw(gameTime);
                _classicOkButton.Draw(gameTime);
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

                return;
            }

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
                if (LoginUiTheme.UseModernLayout)
                {
                    SetTransparentBackground(accountBtn);
                    accountBtn.TextColor = isSelected ? new Color(246, 206, 98) : new Color(224, 230, 240);
                    accountBtn.HoverTextColor = isSelected ? new Color(255, 224, 128) : Color.White;
                }
                else
                {
                    accountBtn.BackgroundColor = isSelected ? SavedSlotActiveBg : SavedSlotBg;
                    accountBtn.HoverBackgroundColor = Color.Lerp(accountBtn.BackgroundColor, Color.White, 0.14f);
                    accountBtn.PressedBackgroundColor = Color.Lerp(accountBtn.BackgroundColor, Color.Black, 0.14f);
                    accountBtn.TextColor = isSelected ? ModernHudTheme.TextGold : ModernHudTheme.TextWhite;
                    accountBtn.BorderColor = isSelected ? ModernHudTheme.TextGold : ModernHudTheme.BorderInner;
                    accountBtn.BorderThickness = isSelected ? 2 : 1;
                }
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
