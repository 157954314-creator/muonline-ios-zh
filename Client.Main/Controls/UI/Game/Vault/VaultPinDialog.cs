#nullable enable
using System;
using System.Linq;
using Client.Main.Controllers;
using Client.Main.Controls.UI.Common;
using Client.Main.Controls.UI.Ornate;
using Client.Main.Graphics;
using Client.Main.Helpers;
using Client.Main.Models;
using Client.Main.Networking.Services;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace Client.Main.Controls.UI.Game
{
    /// <summary>
    /// S6 Vault password dialog: unlock vault, set a 4-digit PIN, or remove PIN using account password.
    /// </summary>
    public sealed class VaultPinDialog : DialogControl
    {
        public enum PinMode { Unlock, SetPin, RemovePin }

        private const int W = 340;
        private readonly PinMode _mode;
        private readonly CharacterService _service;
        private readonly TextFieldControl? _pinField;
        private readonly TextFieldControl? _passwordField;
        private readonly ButtonControl _okButton;
        private readonly ButtonControl _cancelButton;
        private readonly LabelControl _errorLabel;

        private VaultPinDialog(PinMode mode, CharacterService service)
        {
            _mode = mode;
            _service = service;

            int h = mode == PinMode.SetPin ? 248 : 196;
            ControlSize = ViewSize = new Point(W, h);
            Align = ControlAlign.HorizontalCenter | ControlAlign.VerticalCenter;
            Interactive = true;
            AutoViewSize = false;

            bool zh = Localization.Loc.IsChinese;
            int y = 52;

            if (mode == PinMode.Unlock || mode == PinMode.SetPin)
            {
                Controls.Add(new LabelControl
                {
                    Text = zh ? "仓库密码 (1-4位数字):" : "Vault PIN (1-4 digits):",
                    X = 24,
                    Y = y,
                    FontSize = 12f,
                    TextColor = OrnateStyle.TextLight
                });
                y += 22;
                _pinField = TextFieldControl.Create();
                _pinField.X = 24;
                _pinField.Y = y;
                _pinField.ViewSize = new Point(W - 48, 28);
                _pinField.ControlSize = _pinField.ViewSize;
                _pinField.MaskValue = true;
                _pinField.NumericOnly = true;
                _pinField.Label = zh ? "仓库数字密码" : "Vault PIN";
                _pinField.Placeholder = zh ? "输入 1-4 位数字密码" : "Enter numeric PIN";
                _pinField.FontSize = 13f;
                _pinField.EnterKeyPressed += (_, _) => Submit();
                Controls.Add(_pinField);
                y += 38;
            }

            if (mode == PinMode.SetPin || mode == PinMode.RemovePin)
            {
                Controls.Add(new LabelControl
                {
                    Text = zh ? "账号登录密码:" : "Account Password:",
                    X = 24,
                    Y = y,
                    FontSize = 12f,
                    TextColor = OrnateStyle.TextLight
                });
                y += 22;
                _passwordField = TextFieldControl.Create();
                _passwordField.X = 24;
                _passwordField.Y = y;
                _passwordField.ViewSize = new Point(W - 48, 28);
                _passwordField.ControlSize = _passwordField.ViewSize;
                _passwordField.MaskValue = true;
                _passwordField.Label = zh ? "账号登录密码" : "Account Password";
                _passwordField.Placeholder = zh ? "输入账号登录密码" : "Enter account password";
                _passwordField.FontSize = 13f;
                _passwordField.EnterKeyPressed += (_, _) => Submit();
                Controls.Add(_passwordField);
                y += 34;
            }

            _errorLabel = new LabelControl
            {
                Text = string.Empty,
                X = 24,
                Y = h - 66,
                FontSize = 11.5f,
                TextColor = new Color(255, 110, 110)
            };
            Controls.Add(_errorLabel);

            _okButton = new ButtonControl
            {
                Text = zh ? "确认" : "Confirm",
                X = 38,
                Y = h - 44,
                ViewSize = new Point(116, 32),
                ControlSize = new Point(116, 32),
                AutoViewSize = false,
                FontSize = 13f,
                BackgroundColor = new Color(46, 86, 56, 230),
                HoverBackgroundColor = new Color(62, 114, 74, 240),
                PressedBackgroundColor = new Color(36, 68, 44, 245),
                BorderColor = new Color(110, 180, 125, 220),
                BorderThickness = 1,
                TextColor = Color.White
            };
            _okButton.Click += (_, _) => Submit();
            Controls.Add(_okButton);

            _cancelButton = new ButtonControl
            {
                Text = zh ? "取消" : "Cancel",
                X = W - 154,
                Y = h - 44,
                ViewSize = new Point(116, 32),
                ControlSize = new Point(116, 32),
                AutoViewSize = false,
                FontSize = 13f,
                BackgroundColor = new Color(56, 48, 44, 230),
                HoverBackgroundColor = new Color(78, 66, 60, 240),
                PressedBackgroundColor = new Color(40, 34, 32, 245),
                BorderColor = new Color(150, 130, 100, 200),
                BorderThickness = 1,
                TextColor = OrnateStyle.TextLight
            };
            _cancelButton.Click += (_, _) => Close();
            Controls.Add(_cancelButton);
        }

        public static void Show(PinMode mode, CharacterService service)
        {
            var scene = MuGame.Instance?.ActiveScene;
            if (scene == null || service == null) return;

            foreach (var existing in scene.Controls.OfType<VaultPinDialog>().ToList())
                existing.Close();

            var dlg = new VaultPinDialog(mode, service);
            dlg.ShowDialog();
            dlg.BringToFront();
            if (!TextFieldControl.UsesNativeModalInput)
            {
                if (dlg._pinField != null) dlg._pinField.Focus();
                else dlg._passwordField?.Focus();
            }
        }

        private void Submit()
        {
            bool zh = Localization.Loc.IsChinese;
            ushort pin = 0;
            if (_pinField != null)
            {
                string rawPin = _pinField.Value.Trim();
                if (rawPin.Length == 0 || !ushort.TryParse(rawPin, out pin))
                {
                    _errorLabel.Text = zh ? "请输入有效的数字密码 (0-65535)" : "Enter a valid numeric PIN";
                    return;
                }
            }

            string pwd = _passwordField?.Value ?? string.Empty;
            if (_passwordField != null && string.IsNullOrEmpty(pwd))
            {
                _errorLabel.Text = zh ? "请输入账号登录密码" : "Enter your account password";
                return;
            }

            SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
            switch (_mode)
            {
                case PinMode.Unlock:
                    _ = _service.SendUnlockVaultAsync(pin);
                    break;
                case PinMode.SetPin:
                    _ = _service.SendSetVaultPinAsync(pin, pwd);
                    break;
                case PinMode.RemovePin:
                    _ = _service.SendRemoveVaultPinAsync(pwd);
                    break;
            }
            Close();
        }

        public override void Update(GameTime gameTime)
        {
            base.Update(gameTime);
            if (!Visible) return;
            if (MuGame.Instance.Keyboard.IsKeyDown(Keys.Escape) && MuGame.Instance.PrevKeyboard.IsKeyUp(Keys.Escape))
            {
                Scene?.ConsumeKeyboardEscape();
                Close();
            }
        }

        public override void Draw(GameTime gameTime)
        {
            if (!Visible) return;
            var sb = GraphicsManager.Instance.Sprite;
            if (sb != null)
            {
                using var scope = new SpriteBatchScope(sb, SpriteSortMode.Deferred, BlendState.AlphaBlend,
                    SamplerState.LinearClamp, transform: UiScaler.SpriteTransform);
                Rectangle rect = DisplayRectangle;
                OrnateDraw.Window(sb, rect, Alpha);
                bool zh = Localization.Loc.IsChinese;
                string title = _mode switch
                {
                    PinMode.Unlock => zh ? "解锁仓库" : "Unlock Vault",
                    PinMode.SetPin => zh ? "设置仓库密码" : "Set Vault PIN",
                    PinMode.RemovePin => zh ? "移除仓库密码" : "Remove Vault PIN",
                    _ => "Vault"
                };
                OrnateDraw.TitlePlaque(sb, title, rect.Center.X, rect.Y + 2, 34, Alpha);
            }
            base.Draw(gameTime);
        }
    }
}
