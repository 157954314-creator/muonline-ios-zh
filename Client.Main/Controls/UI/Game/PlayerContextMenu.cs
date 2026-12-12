#nullable enable
using System;
using Client.Main;
using Client.Main.Controllers;
using Client.Main.Controls.UI.Common;
using Client.Main.Controls.UI.Game.Command;
using Client.Main.Controls.UI.Ornate;
using Client.Main.Core.Models;
using Client.Main.Graphics;
using Client.Main.Helpers;
using Client.Main.Scenes;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Client.Main.Controls.UI.Game
{
    /// <summary>
    /// Unified minimalist dark-obsidian social quick-action popup for any player
    /// (summoned from Chat names, Friend list, Guild member list, or ALT+RMB).
    /// Automatically detects whether the player is currently in nearby scope so
    /// remote players still allow Whisper & Add Friend cleanly.
    /// </summary>
    public class PlayerContextMenu : UIControl
    {
        private readonly ButtonControl _whisperButton;
        private readonly ButtonControl _partyButton;
        private readonly ButtonControl _tradeButton;
        private readonly ButtonControl _storeButton;
        private readonly ButtonControl _friendButton;
        private readonly ButtonControl _followButton;
        private readonly ButtonControl _guildButton;
        private readonly ButtonControl _duelButton;

        private ushort _targetPlayerId;
        private string _targetPlayerName = string.Empty;

        public event Action<string>? WhisperRequested;
        public event Action<ushort, string>? DuelRequested;

        public ushort TargetPlayerId => _targetPlayerId;
        public string TargetPlayerName => _targetPlayerName;

        public PlayerContextMenu()
        {
            AutoViewSize = false;
            ControlSize = new Point(176, 266);
            ViewSize = ControlSize;
            BackgroundColor = new Color(14, 14, 19, 244);
            BorderColor = new Color(166, 136, 84, 240);
            BorderThickness = 1;
            Interactive = true;
            Visible = false;

            const int x = 6;
            const int startY = 32;
            const int w = 164;
            const int h = 28;
            bool zh = Localization.Loc.IsChinese;

            ButtonControl Make(string text, int row)
            {
                var b = new ButtonControl
                {
                    Text = text,
                    X = x,
                    Y = startY + row * (h + 1),
                    ControlSize = new Point(w, h),
                    ViewSize = new Point(w, h),
                    AutoViewSize = false,
                    BackgroundColor = new Color(24, 24, 32, 232),
                    HoverBackgroundColor = new Color(76, 58, 28, 242),
                    PressedBackgroundColor = new Color(46, 36, 18, 246),
                    FontSize = 12f,
                    TextColor = new Color(238, 230, 212)
                };
                Controls.Add(b);
                return b;
            }

            _whisperButton = Make(zh ? "私聊" : "Whisper", 0);
            _partyButton = Make(zh ? "邀请组队" : "Party Invite", 1);
            _tradeButton = Make(zh ? "交易请求" : "Trade Request", 2);
            _storeButton = Make(zh ? "逛摊位" : "View Store", 3);
            _friendButton = Make(zh ? "加为好友" : "Add Friend", 4);
            _followButton = Make(zh ? "跟随玩家" : "Follow", 5);
            _guildButton = Make(zh ? "加入战盟" : "Join Guild", 6);
            _duelButton = Make(zh ? "申请决斗" : "Duel Request", 7);

            _whisperButton.Click += (_, _) => Execute(CommandWindow.SocialCommand.Whisper);
            _partyButton.Click += (_, _) => Execute(CommandWindow.SocialCommand.Party);
            _tradeButton.Click += (_, _) => Execute(CommandWindow.SocialCommand.Trade);
            _storeButton.Click += (_, _) => Execute(CommandWindow.SocialCommand.Buy);
            _friendButton.Click += (_, _) => Execute(CommandWindow.SocialCommand.AddFriend);
            _followButton.Click += (_, _) => Execute(CommandWindow.SocialCommand.Follow);
            _guildButton.Click += (_, _) => Execute(CommandWindow.SocialCommand.GuildJoin);
            _duelButton.Click += (_, _) => Execute(CommandWindow.SocialCommand.Duel);
        }

        public void SetTarget(ushort playerId, string playerName)
        {
            _targetPlayerName = (playerName ?? string.Empty).Trim();
            _targetPlayerId = playerId != 0 ? playerId : ResolveNearbyPlayerId(_targetPlayerName);
            RefreshButtonStates();
        }

        public void SetDuelButtonEnabled(bool enabled)
        {
            _duelButton.Enabled = enabled && _targetPlayerId != 0;
        }

        private static ushort ResolveNearbyPlayerId(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return 0;

            var scope = MuGame.Network?.GetScopeManager();
            if (scope != null)
            {
                foreach (var obj in scope.GetScopeItems(ScopeObjectType.Player))
                {
                    if (obj is PlayerScopeObject p &&
                        string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))
                    {
                        return p.Id;
                    }
                }
            }
            return 0;
        }

        private void RefreshButtonStates()
        {
            bool hasName = !string.IsNullOrWhiteSpace(_targetPlayerName);
            bool nearby = _targetPlayerId != 0;
            bool zh = Localization.Loc.IsChinese;

            _whisperButton.Enabled = hasName;
            _friendButton.Enabled = hasName;
            _partyButton.Enabled = nearby;
            _tradeButton.Enabled = nearby;
            _storeButton.Enabled = nearby;
            _followButton.Enabled = nearby;
            _guildButton.Enabled = nearby;
            _duelButton.Enabled = nearby;

            _partyButton.Text = nearby ? (zh ? "邀请组队" : "Party Invite") : (zh ? "邀请组队 (不在附近)" : "Party (Far)");
            _tradeButton.Text = nearby ? (zh ? "交易请求" : "Trade Request") : (zh ? "交易请求 (不在附近)" : "Trade (Far)");
            _storeButton.Text = nearby ? (zh ? "逛摊位" : "View Store") : (zh ? "逛摊位 (不在附近)" : "Store (Far)");
            _followButton.Text = nearby ? (zh ? "跟随玩家" : "Follow") : (zh ? "跟随玩家 (不在附近)" : "Follow (Far)");
            _guildButton.Text = nearby ? (zh ? "加入战盟" : "Join Guild") : (zh ? "加入战盟 (不在附近)" : "Guild (Far)");
            _duelButton.Text = nearby ? (zh ? "申请决斗" : "Duel Request") : (zh ? "申请决斗 (不在附近)" : "Duel (Far)");

            Color activeText = new(238, 230, 212);
            Color mutedText = new(118, 116, 122);
            _partyButton.TextColor = nearby ? activeText : mutedText;
            _tradeButton.TextColor = nearby ? activeText : mutedText;
            _storeButton.TextColor = nearby ? activeText : mutedText;
            _followButton.TextColor = nearby ? activeText : mutedText;
            _guildButton.TextColor = nearby ? activeText : mutedText;
            _duelButton.TextColor = nearby ? activeText : mutedText;
        }

        public void ShowAt(int x, int y)
        {
            X = x;
            Y = y;

            bool mobile = OperatingSystem.IsAndroid() || OperatingSystem.IsIOS();
            int minX = mobile ? Math.Max(8, UiScaler.SafeInsetLeft + 6) : 0;
            int minY = mobile ? 56 : 0;
            int maxX = Math.Max(minX, UiScaler.VirtualSize.X - ViewSize.X - 8);
            int maxY = Math.Max(minY, UiScaler.VirtualSize.Y - ViewSize.Y - (mobile ? 80 : 12));
            X = Math.Clamp(X, minX, maxX);
            Y = Math.Clamp(Y, minY, maxY);

            Visible = true;
            BringToFront();
        }

        private void Execute(CommandWindow.SocialCommand cmd)
        {
            SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");

            if (cmd == CommandWindow.SocialCommand.Whisper)
            {
                if (!string.IsNullOrWhiteSpace(_targetPlayerName))
                    WhisperRequested?.Invoke(_targetPlayerName);
                Visible = false;
                return;
            }

            if (cmd == CommandWindow.SocialCommand.Duel)
            {
                if (_targetPlayerId != 0)
                    DuelRequested?.Invoke(_targetPlayerId, _targetPlayerName);
                Visible = false;
                return;
            }

            if (MuGame.Instance?.ActiveScene is GameScene gs && gs.CommandWindow != null)
            {
                if (cmd == CommandWindow.SocialCommand.AddFriend || _targetPlayerId != 0)
                    gs.CommandWindow.ExecuteSocialCommand(cmd, _targetPlayerId, _targetPlayerName);
            }
            Visible = false;
        }

        public override void Draw(GameTime gameTime)
        {
            base.Draw(gameTime);
            if (!Visible)
                return;

            var sb = GraphicsManager.Instance?.Sprite;
            var pixel = GraphicsManager.Instance?.Pixel;
            if (sb == null || pixel == null)
                return;

            SpriteBatchScope? scope = null;
            if (!SpriteBatchScope.BatchIsBegun)
            {
                scope = new SpriteBatchScope(
                    sb,
                    SpriteSortMode.Deferred,
                    BlendState.AlphaBlend,
                    GraphicsManager.GetQualityLinearSamplerState(),
                    transform: UiScaler.SpriteTransform);
            }

            try
            {
                Rectangle r = DisplayRectangle;
                var hdrRect = new Rectangle(r.X + 8, r.Y + 4, r.Width - 16, 22);
                string title = string.IsNullOrWhiteSpace(_targetPlayerName) ? "玩家互动" : _targetPlayerName;
                float fit = OrnateDraw.FitSize(title, 13f, hdrRect.Width, 10f);
                OrnateDraw.TextCentered(sb, title, hdrRect, fit, new Color(238, 206, 132), Alpha, bold: true);
                sb.Draw(pixel, new Rectangle(r.X + 6, r.Y + 28, r.Width - 12, 1), new Color(110, 92, 58) * (0.85f * Alpha));
            }
            finally
            {
                scope?.Dispose();
            }
        }

        public override bool OnClick()
        {
            base.OnClick();
            return true;
        }
    }
}
