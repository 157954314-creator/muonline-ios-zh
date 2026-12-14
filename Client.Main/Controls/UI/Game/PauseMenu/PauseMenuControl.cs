using System;
using Client.Main.Controllers;
using Client.Main.Controls.UI.Common;
using Client.Main.Controls.UI.Game.PauseMenu.Settings;
using Client.Main.Controls.UI.Ornate;
using Client.Main.Models;
using Microsoft.Xna.Framework;

namespace Client.Main.Controls.UI.Game.PauseMenu
{
    /// <summary>
    /// ESC overlay: dims the world and hosts the game menu (<see cref="OrnateMenuWindow"/>) and the
    /// <see cref="SettingsWindow"/>. Session flows (logout, exit) live in PauseMenuControl.Session.cs.
    /// </summary>
    public partial class PauseMenuControl : UIControl
    {
        private const float FadeSeconds = 0.18f;

        private readonly OrnateMenuWindow _menu;
        private readonly SettingsWindow _settings;
        private bool _wasVisible;
        private float _openSeconds;

        public event EventHandler ResumeClicked;
        public event EventHandler CharacterSelectClicked;
        public event EventHandler ServerSelectClicked;
        public event EventHandler OptionsClicked;
        public event EventHandler ExitClicked;

        public PauseMenuControl()
        {
            Visible = false;
            Interactive = true;
            AutoViewSize = false;
            ViewSize = new Point(UiScaler.VirtualSize.X, UiScaler.VirtualSize.Y);
            ControlSize = ViewSize;
            BackgroundColor = Color.Transparent;

            bool zh = Localization.Loc.IsChinese;
            bool isMobile = OperatingSystem.IsAndroid() || OperatingSystem.IsIOS();
            var entries = new System.Collections.Generic.List<OrnateMenuEntry>
            {
                new OrnateMenuEntry(
                    zh ? "继续游戏" : "Resume Game",
                    "resume",
                    ResumeGame,
                    Slot: OrnateMenuSlot.Primary),
                new OrnateMenuEntry(
                    zh ? "系统设置" : "Settings",
                    "settings",
                    OpenSettings,
                    Subtitle: zh ? "画质 · 帧率 · 省电与音效" : "Graphics, FPS & Audio",
                    Slot: OrnateMenuSlot.Grid),
            };
            if (isMobile)
            {
                entries.Add(new OrnateMenuEntry(
                    zh ? "自定义按键" : "Customize HUD",
                    "settings",
                    () =>
                    {
                        ResumeGame();
                        if (Scene is Scenes.GameScene gs)
                            gs.OpenMobileHudLayoutEditor();
                    },
                    Subtitle: zh ? "拖拽调整摇杆与技能布局" : "Adjust joystick & skill layout",
                    Slot: OrnateMenuSlot.Grid));
            }
            entries.Add(new OrnateMenuEntry(
                zh ? "返回选人" : "Character Select",
                "character",
                () => _ = ReturnToCharacterSelectAsync(),
                Subtitle: zh ? "切换当前账号其他角色" : "Switch character on account",
                Slot: OrnateMenuSlot.Grid));
            entries.Add(new OrnateMenuEntry(
                zh ? "切换线路" : "Server Select",
                "server",
                () =>
                {
                    ServerSelectClicked?.Invoke(this, EventArgs.Empty);
                    _ = HandleReturnToServerSelectAsync();
                },
                Subtitle: zh ? "重新选择服务器与分线" : "Change game server / channel",
                Slot: OrnateMenuSlot.Grid));
            entries.Add(new OrnateMenuEntry(
                zh ? "上传诊断日志" : "Upload Logs",
                "settings",
                () => Client.Main.Diagnostics.ClientLogUploader.UploadManualFromUi("pause-menu"),
                Slot: OrnateMenuSlot.FooterUtility));
            entries.Add(new OrnateMenuEntry(
                zh ? "退出游戏" : "Exit Game",
                "exit",
                () => _ = ExitAsync(),
                Danger: true,
                Slot: OrnateMenuSlot.FooterDanger));

            _menu = new OrnateMenuWindow(zh ? "游戏菜单" : "GAME MENU", entries)
            {
                InfoLine = CharacterInfoLine,
                Footer = isMobile
                    ? (zh ? "点击空白处或右上角 × 返回游戏" : "Tap outside or × to resume")
                    : (zh ? "按 ESC 键快速返回游戏" : "Press ESC to resume")
            };
            _menu.CloseRequested += (_, _) => ResumeGame();
            Controls.Add(_menu);

            _settings = new SettingsWindow { Visible = false };
            _settings.BackRequested += (_, _) => CloseSettings();
            _settings.ResumeRequested += (_, _) => ResumeGame();
            _settings.CloseRequested += (_, _) => ResumeGame();
            Controls.Add(_settings);
        }

        public bool IsSettingsOpen => _settings.Visible;

        internal int SettingsCategoryCount => _settings.CategoryCount;

        private float Opacity => MathHelper.Clamp(_openSeconds / FadeSeconds, 0f, 1f);

        /// <summary>ESC inside the menu: leave the settings window first, then close the menu.</summary>
        public void HandleEscape()
        {
            if (_settings.Visible)
                CloseSettings();
            else
                ResumeGame();
        }

        public void ResumeGame()
        {
            ResumeClicked?.Invoke(this, EventArgs.Empty);
            CloseSettings();
            Visible = false;
        }

        public void OpenSettings()
        {
            OptionsClicked?.Invoke(this, EventArgs.Empty);
            _settings.Reopen();
            _settings.Visible = true;
            _menu.Visible = false;
        }

        public void CloseSettings()
        {
            _settings.Visible = false;
            _menu.Visible = true;
        }

        /// <summary>Diagnostics: show the settings window on the given category.</summary>
        internal void ShowSettingsCategory(int index)
        {
            if (!_settings.Visible)
                OpenSettings();
            _settings.SelectCategory(index);
        }

        private static string CharacterInfoLine()
        {
            var state = MuGame.Network?.GetCharacterState();
            if (state == null || string.IsNullOrEmpty(state.Name) || state.Name == "???")
                return null;
            string mapName = Core.Utilities.MapDatabase.GetMapName(state.MapId);
            if (Localization.Loc.IsChinese)
            {
                string zhMap = !string.IsNullOrEmpty(mapName) ? Localization.Loc.MapName(mapName) : string.Empty;
                return string.IsNullOrEmpty(zhMap)
                    ? $"{state.Name}   ·   {state.Level} 级"
                    : $"{state.Name}   ·   {state.Level} 级   ·   {zhMap}";
            }
            return string.IsNullOrEmpty(mapName)
                ? $"{state.Name}   ·   Level {state.Level}"
                : $"{state.Name}   ·   Level {state.Level}   ·   {mapName}";
        }

        protected override void OnScreenSizeChanged()
        {
            base.OnScreenSizeChanged();
            ViewSize = new Point(UiScaler.VirtualSize.X, UiScaler.VirtualSize.Y);
            ControlSize = ViewSize;
        }

        public override void Update(GameTime gameTime)
        {
            if (Visible && !_wasVisible)
            {
                // Freshly opened: always start on the game menu, fade in, and sit on the topmost UI layer
                // above HUD bars, inventory/character panels, and system notifications.
                _openSeconds = 0f;
                CloseSettings();
                ViewSize = new Point(UiScaler.VirtualSize.X, UiScaler.VirtualSize.Y);
                ControlSize = ViewSize;
                BringToFront();
            }
            _wasVisible = Visible;

            if (Visible)
                _openSeconds += (float)gameTime.ElapsedGameTime.TotalSeconds;

            _menu.Opacity = _settings.Opacity = Opacity;
            _menu.Busy = IsBusy;

            // Tap dimmed backdrop outside the menu/settings card to dismiss cleanly (avoid instant dismiss on opening frame).
            if (Visible && _openSeconds > 0.22f && !IsBusy)
            {
                var mouse = MuGame.Instance.UiMouseState;
                var prev = MuGame.Instance.PrevUiMouseState;
                if (mouse.LeftButton == Microsoft.Xna.Framework.Input.ButtonState.Pressed &&
                    prev.LeftButton == Microsoft.Xna.Framework.Input.ButtonState.Released)
                {
                    bool outsideMenu = _menu.Visible && !_menu.ContainsPoint(mouse.Position);
                    bool outsideSettings = _settings.Visible && !_settings.DisplayRectangle.Contains(mouse.Position);
                    if (outsideMenu || outsideSettings)
                    {
                        ResumeGame();
                        Scene?.SetMouseInputConsumed();
                        return;
                    }
                }
            }

            base.Update(gameTime);
        }

        public override void Draw(GameTime gameTime)
        {
            if (Status != GameControlStatus.Ready || !Visible)
                return;

            float a = Opacity;
            UiDrawHelper.DrawVerticalGradient(GraphicsManager.Instance.Sprite, DisplayRectangle,
                new Color(4, 5, 8) * (0.66f * a), Color.Black * (0.88f * a), 20);

            base.Draw(gameTime);
        }
    }
}
