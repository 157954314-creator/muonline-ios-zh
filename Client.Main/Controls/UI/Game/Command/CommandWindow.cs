#nullable enable
using System;
using System.Collections.Generic;
using Client.Main.Controllers;
using Client.Main.Controls.UI.Common;
using Client.Main.Controls.UI.Ornate;
using Client.Main.Core.Models;
using Client.Main.Helpers;
using Client.Main.Models;
using Client.Main.Objects.Player;
using Client.Main.Scenes;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace Client.Main.Controls.UI.Game.Command
{
    /// <summary>
    /// Classic MU Online 'D' key social command window (社交指令).
    /// Supports both classic MU workflow (pick command -> right-click target player in world)
    /// and direct 1-click execution on a nearby player chosen in the target selector.
    /// </summary>
    public sealed class CommandWindow : OrnateWindowControl
    {
        public enum SocialCommand
        {
            None = 0,
            Trade,
            Buy,
            Party,
            Whisper,
            GuildJoin,
            AddFriend,
            Duel,
            Follow
        }

        private const int WindowWidth = 384;
        private const int WindowHeight = 508;
        private const int VisiblePlayerRows = 4;

        private const int HitCmdBase = FirstHitId + 0;      // +0..7
        private const int HitTargetPrev = FirstHitId + 20;
        private const int HitTargetNext = FirstHitId + 21;
        private const int HitStopFollow = FirstHitId + 22;
        private const int HitPlayerRowBase = FirstHitId + 30; // +30..33

        private static readonly (SocialCommand Cmd, string Label)[] Commands =
        {
            (SocialCommand.Trade, "交易"),
            (SocialCommand.Buy, "逛摊位"),
            (SocialCommand.Party, "邀请组队"),
            (SocialCommand.Whisper, "私聊"),
            (SocialCommand.GuildJoin, "加入战盟"),
            (SocialCommand.AddFriend, "加为好友"),
            (SocialCommand.Duel, "申请决斗"),
            (SocialCommand.Follow, "跟随玩家"),
        };

        private readonly GameScene _scene;
        private readonly Action<string> _whisperRequested;
        private readonly Action<ushort, string> _duelRequested;

        private readonly List<PlayerScopeObject> _nearbyPlayers = new();
        private int _selectedTargetIndex = -1; // -1 = manual right-click target in world
        private int _playerPage;
        private static bool IsMobileTouch => OperatingSystem.IsAndroid() || OperatingSystem.IsIOS();

        private SocialCommand _armedCommand = SocialCommand.None;
        private ushort _followTargetId;
        private string _followTargetName = string.Empty;
        private double _lastFollowMoveTime;

        public bool HasArmedCommand => _armedCommand != SocialCommand.None;

        public CommandWindow(
            GameScene scene,
            Action<string> whisperRequested,
            Action<ushort, string> duelRequested) : base(new Point(WindowWidth, WindowHeight))
        {
            _scene = scene;
            _whisperRequested = whisperRequested;
            _duelRequested = duelRequested;

            Title = "附近玩家 · 交互";
            ShowCloseButton = true;
            ModalDim = 0.15f;
            Margin = new Margin { Bottom = 58 };
            Visible = false;
            CloseRequested += (_, _) => Hide();
        }

        public void Show()
        {
            Visible = true;
            BringToFront();
            RefreshNearbyPlayers();
            SoundController.Instance?.PlayBuffer("Sound/iCreateWindow.wav");
        }

        public void Hide()
        {
            Visible = false;
            _armedCommand = SocialCommand.None;
        }

        public void Toggle()
        {
            if (Visible) Hide();
            else Show();
        }

        public void StopFollow()
        {
            if (_followTargetId != 0)
            {
                _followTargetId = 0;
                _followTargetName = string.Empty;
                _scene.ChatLog?.AddMessage("系统", "已停止跟随。", MessageType.System);
            }
        }

        public override void Update(GameTime gameTime)
        {
            UpdateFollow(gameTime);

            if (Visible)
                RefreshNearbyPlayers();

            // Classic MU flow: if a command is armed, right-clicking a player executes it immediately
            if (_armedCommand != SocialCommand.None && !_scene.IsMouseInputConsumedThisFrame)
            {
                var uiMouse = MuGame.Instance.UiMouseState;
                var prevUiMouse = MuGame.Instance.PrevUiMouseState;
                bool rightReleased = prevUiMouse.RightButton == ButtonState.Pressed
                                     && uiMouse.RightButton == ButtonState.Released;
                if (rightReleased && !IsMouseOver)
                {
                    if (_scene.MouseHoverObject is PlayerObject hovered && hovered != _scene.Hero)
                    {
                        var cmd = _armedCommand;
                        _armedCommand = SocialCommand.None;
                        ExecuteCommand(cmd, hovered.NetworkId, hovered.Name);
                        _scene.SetMouseInputConsumed();
                    }
                    else
                    {
                        _armedCommand = SocialCommand.None;
                    }
                }
            }

            base.Update(gameTime);
        }

        private void UpdateFollow(GameTime gameTime)
        {
            if (_followTargetId == 0)
                return;

            var hero = _scene.Hero;
            var scope = MuGame.Network?.GetScopeManager();
            if (hero == null || hero.IsDead || scope == null)
            {
                _followTargetId = 0;
                return;
            }

            double now = gameTime.TotalGameTime.TotalSeconds;
            if (now - _lastFollowMoveTime < 0.45)
                return;

            PlayerScopeObject? target = null;
            foreach (var obj in scope.GetScopeItems(ScopeObjectType.Player))
            {
                if (obj is PlayerScopeObject p && p.Id == _followTargetId)
                {
                    target = p;
                    break;
                }
            }

            if (target == null)
            {
                StopFollow();
                return;
            }

            var targetPos = new Vector2(target.PositionX, target.PositionY);
            if (Vector2.Distance(hero.Location, targetPos) > 2.4f && !hero.IsMoving)
            {
                _lastFollowMoveTime = now;
                hero.MoveTo(targetPos, sendToServer: true, usePathfinding: true);
            }
        }

        private void RefreshNearbyPlayers()
        {
            ushort prevId = (_selectedTargetIndex >= 0 && _selectedTargetIndex < _nearbyPlayers.Count)
                ? _nearbyPlayers[_selectedTargetIndex].Id
                : (ushort)0;

            _nearbyPlayers.Clear();
            var scope = MuGame.Network?.GetScopeManager();
            var state = MuGame.Network?.GetCharacterState();
            var heroLoc = _scene.Hero?.Location ?? Vector2.Zero;
            if (scope != null && state != null)
            {
                foreach (var obj in scope.GetScopeItems(ScopeObjectType.Player))
                {
                    if (obj is PlayerScopeObject p && p.Id != state.Id && !string.IsNullOrWhiteSpace(p.Name))
                        _nearbyPlayers.Add(p);
                }

                // Sort nearest first so the closest player/shop is always at the top
                _nearbyPlayers.Sort((a, b) =>
                {
                    float da = Vector2.DistanceSquared(heroLoc, new Vector2(a.PositionX, a.PositionY));
                    float db = Vector2.DistanceSquared(heroLoc, new Vector2(b.PositionX, b.PositionY));
                    return da.CompareTo(db);
                });
            }

            if (prevId != 0)
            {
                int found = _nearbyPlayers.FindIndex(p => p.Id == prevId);
                _selectedTargetIndex = found;
            }
            else if (_selectedTargetIndex >= _nearbyPlayers.Count)
            {
                _selectedTargetIndex = -1;
            }

            // On mobile, auto-select the nearest player so 1-tap actions work immediately without cycling arrows
            if (IsMobileTouch && _selectedTargetIndex < 0 && _nearbyPlayers.Count > 0)
            {
                _selectedTargetIndex = 0;
            }

            int maxPage = Math.Max(0, (_nearbyPlayers.Count - 1) / VisiblePlayerRows);
            _playerPage = Math.Clamp(_playerPage, 0, maxPage);
        }

        private void ExecuteCommand(SocialCommand cmd, ushort targetId, string targetName)
        {
            var svc = MuGame.Network?.GetCharacterService();
            if (svc == null)
                return;

            switch (cmd)
            {
                case SocialCommand.Trade:
                    _ = svc.SendTradeRequestAsync(targetId);
                    _scene.ChatLog?.AddMessage("系统", $"已向 {targetName} 发送交易请求。", MessageType.System);
                    break;
                case SocialCommand.Buy:
                    _scene.PlayerShop?.ExpectShop(targetId);
                    _ = svc.SendPlayerStoreListRequestAsync(targetId, targetName);
                    break;
                case SocialCommand.Party:
                    _ = svc.SendPartyInviteAsync(targetId);
                    _scene.ChatLog?.AddMessage("系统", $"已向 {targetName} 发送组队邀请。", MessageType.System);
                    break;
                case SocialCommand.Whisper:
                    _whisperRequested?.Invoke(targetName);
                    Hide();
                    break;
                case SocialCommand.GuildJoin:
                    _ = svc.SendGuildJoinRequestAsync(targetId);
                    _scene.ChatLog?.AddMessage("系统", $"已向 {targetName} 申请加入战盟。", MessageType.System);
                    break;
                case SocialCommand.AddFriend:
                    if (!string.IsNullOrEmpty(targetName))
                    {
                        _ = svc.SendFriendAddRequestAsync(targetName);
                        _scene.ChatLog?.AddMessage("系统", $"已向 {targetName} 发送好友申请。", MessageType.System);
                    }
                    break;
                case SocialCommand.Duel:
                    _duelRequested?.Invoke(targetId, targetName);
                    break;
                case SocialCommand.Follow:
                    _followTargetId = targetId;
                    _followTargetName = targetName;
                    _lastFollowMoveTime = 0;
                    _scene.ChatLog?.AddMessage("系统", $"开始跟随玩家：{targetName}。", MessageType.System);
                    break;
            }
        }

        // --- Layout ---------------------------------------------------------------------------------

        private const int PadX = 24;
        private int ContentW => WindowWidth - PadX * 2;
        private const int ListStartY = 82;
        private const int PlayerRowH = 34;
        private const int PlayerRowGap = 4;

        private Rectangle PlayerRowRect(int visIdx)
            => At(PadX, ListStartY + visIdx * (PlayerRowH + PlayerRowGap), ContentW, PlayerRowH);

        private Rectangle PagePrevBtnRect => At(PadX, ListStartY + VisiblePlayerRows * (PlayerRowH + PlayerRowGap) + 4, 96, 26);
        private Rectangle PageNextBtnRect => At(WindowWidth - PadX - 96, ListStartY + VisiblePlayerRows * (PlayerRowH + PlayerRowGap) + 4, 96, 26);

        private Rectangle CommandBtnRect(int idx)
        {
            int col = idx % 2;
            int row = idx / 2;
            int gapX = 12;
            int gapY = 10;
            int btnW = (ContentW - gapX) / 2;
            int btnH = 34;
            return At(PadX + col * (btnW + gapX), 296 + row * (btnH + gapY), btnW, btnH);
        }

        private Rectangle StopFollowBtnRect => At(WindowWidth / 2 - 86, WindowHeight - 44, 172, 30);

        protected override int HitTest(Point p)
        {
            int pageStart = _playerPage * VisiblePlayerRows;
            for (int i = 0; i < VisiblePlayerRows; i++)
            {
                if (pageStart + i < _nearbyPlayers.Count && PlayerRowRect(i).Contains(p))
                    return HitPlayerRowBase + i;
            }

            if (_nearbyPlayers.Count > VisiblePlayerRows)
            {
                if (PagePrevBtnRect.Contains(p)) return HitTargetPrev;
                if (PageNextBtnRect.Contains(p)) return HitTargetNext;
            }

            for (int i = 0; i < Commands.Length; i++)
            {
                if (CommandBtnRect(i).Contains(p))
                    return HitCmdBase + i;
            }

            if (_followTargetId != 0 && StopFollowBtnRect.Contains(p))
                return HitStopFollow;

            return HitNone;
        }

        protected override void OnActivate(int hit)
        {
            PlayClickSound();

            if (hit >= HitPlayerRowBase && hit < HitPlayerRowBase + VisiblePlayerRows)
            {
                int idx = _playerPage * VisiblePlayerRows + (hit - HitPlayerRowBase);
                if (idx >= 0 && idx < _nearbyPlayers.Count)
                    _selectedTargetIndex = idx;
                return;
            }

            if (hit == HitTargetPrev)
            {
                if (_playerPage > 0) _playerPage--;
                return;
            }

            if (hit == HitTargetNext)
            {
                int maxPage = Math.Max(0, (_nearbyPlayers.Count - 1) / VisiblePlayerRows);
                if (_playerPage < maxPage) _playerPage++;
                return;
            }

            if (hit == HitStopFollow)
            {
                StopFollow();
                return;
            }

            if (hit >= HitCmdBase && hit < HitCmdBase + Commands.Length)
            {
                var (cmd, label) = Commands[hit - HitCmdBase];
                if (_selectedTargetIndex >= 0 && _selectedTargetIndex < _nearbyPlayers.Count)
                {
                    var target = _nearbyPlayers[_selectedTargetIndex];
                    _armedCommand = SocialCommand.None;
                    ExecuteCommand(cmd, target.Id, target.Name);
                    if (cmd is SocialCommand.Buy or SocialCommand.Trade)
                        Hide();
                }
                else if (IsMobileTouch)
                {
                    _scene.ChatLog?.AddMessage("系统", "附近暂无其他玩家。", MessageType.System);
                }
                else
                {
                    _armedCommand = _armedCommand == cmd ? SocialCommand.None : cmd;
                    if (_armedCommand != SocialCommand.None)
                        _scene.ChatLog?.AddMessage("系统", $"已选择「{label}」，请右键点击目标玩家执行。", MessageType.System);
                }
            }
        }

        protected override void DrawContent(SpriteBatch sb, float alpha)
        {
            var pixel = GraphicsManager.Instance?.Pixel;
            var charState = MuGame.Network?.GetCharacterState();
            var heroLoc = _scene.Hero?.Location ?? Vector2.Zero;

            // Nearby players clickable list
            OrnateWidgets.SectionHeader(sb, At(PadX, 50, ContentW, 28), $"附近玩家 ({_nearbyPlayers.Count})", alpha);

            int pageStart = _playerPage * VisiblePlayerRows;
            if (_nearbyPlayers.Count == 0)
            {
                var emptyBox = At(PadX, ListStartY, ContentW, VisiblePlayerRows * (PlayerRowH + PlayerRowGap) - PlayerRowGap);
                if (pixel != null)
                {
                    sb.Draw(pixel, emptyBox, new Color(18, 22, 30, 175) * alpha);
                    UiDrawHelper.DrawBorder(sb, emptyBox, OrnateStyle.GoldDim * 0.45f * alpha);
                }
                OrnateDraw.TextCentered(sb, "附近暂无其他玩家", emptyBox, 13f, OrnateStyle.TextMuted, alpha);
            }
            else
            {
                for (int i = 0; i < VisiblePlayerRows; i++)
                {
                    int idx = pageStart + i;
                    var rowRect = PlayerRowRect(i);
                    if (idx >= _nearbyPlayers.Count)
                        continue;

                    var p = _nearbyPlayers[idx];
                    bool selected = idx == _selectedTargetIndex;
                    bool hovered = Clicks.IsHover(HitPlayerRowBase + i);
                    bool hasShop = charState != null && charState.PlayerShopTitles.TryGet(p.Id, out string shopTitle) && !string.IsNullOrWhiteSpace(shopTitle);
                    int dist = (int)MathF.Round(Vector2.Distance(heroLoc, new Vector2(p.PositionX, p.PositionY)));

                    if (pixel != null)
                    {
                        Color bg = selected
                            ? new Color(72, 54, 24, 230)
                            : (hovered ? new Color(40, 46, 62, 210) : new Color(20, 24, 34, 195));
                        Color rim = selected ? OrnateStyle.Gold : (hovered ? OrnateStyle.GoldDim : new Color(78, 86, 104, 160));
                        sb.Draw(pixel, rowRect, bg * alpha);
                        UiDrawHelper.DrawBorder(sb, rowRect, rim * alpha, selected ? 2 : 1);
                    }

                    string rightTag = hasShop ? $"[摆摊] {dist}格" : $"{dist}格";
                    Color rightColor = hasShop ? new Color(255, 216, 108) : OrnateStyle.TextMuted;
                    var rightRect = new Rectangle(rowRect.Right - 104, rowRect.Y, 96, rowRect.Height);
                    OrnateDraw.TextRight(sb, rightTag, rightRect, 12f, rightColor, alpha, bold: hasShop);

                    var nameRect = new Rectangle(rowRect.X + 10, rowRect.Y, Math.Max(60, rowRect.Width - 118), rowRect.Height);
                    OrnateDraw.TextLeft(sb, p.Name, nameRect, 13f, selected ? OrnateStyle.Gold : OrnateStyle.TextLight, alpha, bold: selected);
                }

                if (_nearbyPlayers.Count > VisiblePlayerRows)
                {
                    int totalPages = (_nearbyPlayers.Count + VisiblePlayerRows - 1) / VisiblePlayerRows;
                    OrnateWidgets.Button(sb, PagePrevBtnRect, "< 上页", new WidgetState(Hover: Clicks.IsHover(HitTargetPrev), Pressed: Clicks.IsPressed(HitTargetPrev), Disabled: _playerPage <= 0), alpha, overhang: 0.25f);
                    OrnateWidgets.Button(sb, PageNextBtnRect, "下页 >", new WidgetState(Hover: Clicks.IsHover(HitTargetNext), Pressed: Clicks.IsPressed(HitTargetNext), Disabled: _playerPage >= totalPages - 1), alpha, overhang: 0.25f);
                    var pageTextRect = At(PadX + 100, PagePrevBtnRect.Y - DisplayRectangle.Y, ContentW - 200, 26);
                    OrnateDraw.TextCentered(sb, $"{_playerPage + 1} / {totalPages}", pageTextRect, 12f, OrnateStyle.TextMuted, alpha);
                }
            }

            // Command buttons section
            bool selectedHasShop = _selectedTargetIndex >= 0 && _selectedTargetIndex < _nearbyPlayers.Count &&
                                   charState != null && charState.PlayerShopTitles.TryGet(_nearbyPlayers[_selectedTargetIndex].Id, out _);
            OrnateWidgets.SectionHeader(sb, At(PadX, 264, ContentW, 28), "一键交互", alpha);

            for (int i = 0; i < Commands.Length; i++)
            {
                var (cmd, label) = Commands[i];
                int hitId = HitCmdBase + i;
                bool highlightPrimary = _armedCommand == cmd || (cmd == SocialCommand.Buy && selectedHasShop);
                var rect = CommandBtnRect(i);

                if (highlightPrimary)
                {
                    OrnateWidgets.PrimaryButton(
                        sb,
                        rect,
                        label,
                        new WidgetState(Hover: Clicks.IsHover(hitId), Pressed: Clicks.IsPressed(hitId)),
                        alpha);
                }
                else
                {
                    OrnateWidgets.Button(
                        sb,
                        rect,
                        label,
                        new WidgetState(Hover: Clicks.IsHover(hitId), Pressed: Clicks.IsPressed(hitId)),
                        alpha,
                        overhang: 0.45f);
                }
            }

            // Status / Footer hint
            if (_followTargetId != 0)
            {
                OrnateWidgets.Button(
                    sb,
                    StopFollowBtnRect,
                    $"停止跟随 ({_followTargetName})",
                    new WidgetState(Hover: Clicks.IsHover(HitStopFollow), Pressed: Clicks.IsPressed(HitStopFollow)),
                    alpha,
                    overhang: 0.35f);
            }
            else
            {
                string hint = IsMobileTouch
                    ? "点选上方玩家 → 一键交易 / 逛摊 / 组队 / 私聊"
                    : (_armedCommand != SocialCommand.None
                        ? "请右键点击画面中的目标玩家执行指令"
                        : "点选上方玩家直接执行，或点指令后右键点人");
                OrnateDraw.TextCentered(sb, hint, At(PadX, WindowHeight - 40, ContentW, 24), 12f,
                    _armedCommand != SocialCommand.None ? OrnateStyle.Gold : OrnateStyle.TextMuted, alpha);
            }
        }
    }
}
