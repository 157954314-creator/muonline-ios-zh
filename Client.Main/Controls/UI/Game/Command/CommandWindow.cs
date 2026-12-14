#nullable enable
using System;
using System.Collections.Generic;
using Client.Main.Controllers;
using Client.Main.Controls.UI.Common;
using Client.Main.Controls.UI.Game.Common;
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
    /// Upgraded MU social interaction window ("附近玩家 · 交互").
    /// Designed for crowded towns: real-time name search, relationship filter chips
    /// (全部 / 好友 / 同盟 / 摆摊), nearest-first sorting with tile distance,
    /// 6-row swipe/wheel/paged list, and 1-tap social execution.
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

        private enum PlayerFilter
        {
            All = 0,
            Friends = 1,
            Guild = 2,
            Shop = 3
        }

        private const int WindowWidth = 520;
        private const int WindowHeight = 704;
        private const int VisiblePlayerRows = 7;

        private const int HitCmdBase = FirstHitId + 0;        // +0..7
        private const int HitTargetPrev = FirstHitId + 20;
        private const int HitTargetNext = FirstHitId + 21;
        private const int HitStopFollow = FirstHitId + 22;
        private const int HitClearSearch = FirstHitId + 23;
        private const int HitFilterBase = FirstHitId + 24;    // +24..27
        private const int HitPlayerRowBase = FirstHitId + 30; // +30..35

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
        private readonly TextFieldControl _searchField;

        private readonly List<PlayerScopeObject> _allNearbyPlayers = new();
        private readonly List<PlayerScopeObject> _filteredPlayers = new();
        private readonly HashSet<string> _friendNameSet = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _guildMemberSet = new(StringComparer.OrdinalIgnoreCase);

        private PlayerFilter _filter = PlayerFilter.All;
        private int _countAll, _countFriends, _countGuild, _countShop;
        private int _selectedTargetIndex = -1;
        private int _playerPage;
        private static bool IsMobileTouch => OperatingSystem.IsAndroid() || OperatingSystem.IsIOS();

        private SocialCommand _armedCommand = SocialCommand.None;
        private ushort _followTargetId;
        private string _followTargetName = string.Empty;
        private double _lastFollowMoveTime;

        // Touch swipe paging on player list
        private bool _swipingList;
        private Point _swipeStart;
        private bool _swipeTriggered;

        public bool HasArmedCommand => _armedCommand != SocialCommand.None;
        public bool IsFollowing => _followTargetId != 0;
        public string FollowTargetName => _followTargetName;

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
            Margin = Margin.Empty;
            Visible = false;
            CloseRequested += (_, _) => Hide();

            _searchField = TextFieldControl.Create();
            _searchField.X = PadX;
            _searchField.Y = SearchY;
            _searchField.ViewSize = new Point(ContentW - 64, SearchH);
            _searchField.ControlSize = _searchField.ViewSize;
            _searchField.FontSize = 12.5f;
            _searchField.TextColor = ModernHudTheme.TextWhite;
            _searchField.BackgroundColor = new Color(16, 18, 24, 235);
            _searchField.BorderColor = new Color(138, 114, 70, 210);
            _searchField.BorderThickness = 1;
            _searchField.Label = "搜索玩家";
            _searchField.Placeholder = "输入名字关键字秒搜附近玩家...";
            _searchField.ValueChanged += (_, _) =>
            {
                if (_searchField.Value.Length > 20)
                    _searchField.Value = _searchField.Value[..20];
                _playerPage = 0;
            };
            Controls.Add(_searchField);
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
            _swipingList = false;
            if (_searchField.IsFocused)
                _searchField.Blur();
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

        internal void ExecuteSocialCommand(SocialCommand cmd, ushort targetId, string targetName)
            => ExecuteCommand(cmd, targetId, targetName);

        public override void Update(GameTime gameTime)
        {
            UpdateFollow(gameTime);

            if (Visible)
            {
                RefreshNearbyPlayers();
                HandleListScrollAndSwipe();
            }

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

        private void HandleListScrollAndSwipe()
        {
            var uiMouse = MuGame.Instance.UiMouseState;
            var prevUiMouse = MuGame.Instance.PrevUiMouseState;
            Point pos = uiMouse.Position;
            Rectangle listArea = At(PadX, ListStartY, ContentW, VisiblePlayerRows * (PlayerRowH + PlayerRowGap));
            int maxPage = Math.Max(0, (_filteredPlayers.Count - 1) / VisiblePlayerRows);

            int wheel = uiMouse.ScrollWheelValue - prevUiMouse.ScrollWheelValue;
            if (wheel != 0 && listArea.Contains(pos) && maxPage > 0)
            {
                _playerPage = Math.Clamp(_playerPage - Math.Sign(wheel), 0, maxPage);
                _scene.SetMouseInputConsumed();
            }

            bool down = uiMouse.LeftButton == ButtonState.Pressed;
            bool prevDown = prevUiMouse.LeftButton == ButtonState.Pressed;
            if (down && !prevDown && listArea.Contains(pos))
            {
                _swipingList = true;
                _swipeStart = pos;
                _swipeTriggered = false;
            }
            else if (_swipingList && down)
            {
                int dy = pos.Y - _swipeStart.Y;
                if (!_swipeTriggered && Math.Abs(dy) >= 36 && maxPage > 0)
                {
                    _swipeTriggered = true;
                    _playerPage = Math.Clamp(_playerPage + (dy < 0 ? 1 : -1), 0, maxPage);
                }
            }
            else if (!down && _swipingList)
            {
                _swipingList = false;
                _swipeTriggered = false;
            }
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
            ushort prevId = (_selectedTargetIndex >= 0 && _selectedTargetIndex < _filteredPlayers.Count)
                ? _filteredPlayers[_selectedTargetIndex].Id
                : (ushort)0;

            _allNearbyPlayers.Clear();
            _filteredPlayers.Clear();
            _friendNameSet.Clear();
            _guildMemberSet.Clear();

            var fm = MuGame.Network?.GetFriendManager();
            if (fm != null)
            {
                foreach (var f in fm.GetFriends())
                {
                    if (!string.IsNullOrWhiteSpace(f.Name))
                        _friendNameSet.Add(f.Name);
                }
            }

            var gm = MuGame.Network?.GetGuildManager();
            if (gm != null && gm.HasGuild)
            {
                foreach (var m in gm.GetMembers())
                {
                    if (!string.IsNullOrWhiteSpace(m.Name))
                        _guildMemberSet.Add(m.Name);
                }
            }

            var scope = MuGame.Network?.GetScopeManager();
            var state = MuGame.Network?.GetCharacterState();
            var heroLoc = _scene.Hero?.Location ?? Vector2.Zero;

            _countAll = _countFriends = _countGuild = _countShop = 0;
            string query = (_searchField.Value ?? string.Empty).Trim();

            if (state != null)
            {
                var seenIds = new HashSet<ushort>();
                if (scope != null)
                {
                    foreach (var obj in scope.GetScopeItems(ScopeObjectType.Player))
                    {
                        if (obj is PlayerScopeObject p && p.Id != state.Id && !string.IsNullOrWhiteSpace(p.Name) && seenIds.Add(p.Id))
                            _allNearbyPlayers.Add(p);
                    }
                }

                // Also merge any live remote PlayerObject visible in the 3D world so players spawned
                // during map transitions (including offline-leveling and transformed characters) can
                // never be missing from "附近玩家 · 交互", and keep their coordinates/offline state live.
                if (_scene.World != null)
                {
                    var objs = _scene.World.Objects;
                    for (int i = 0; i < objs.Count; i++)
                    {
                        if (objs[i] is not PlayerObject po || po.IsMainWalker || po.Hidden)
                            continue;

                        ushort pid = (ushort)(po.NetworkId & 0x7FFF);
                        if (pid == 0 || pid == state.Id || string.IsNullOrWhiteSpace(po.Name))
                            continue;

                        byte px = (byte)Math.Clamp((int)MathF.Round(po.Location.X), 0, 255);
                        byte py = (byte)Math.Clamp((int)MathF.Round(po.Location.Y), 0, 255);

                        if (seenIds.Add(pid))
                        {
                            _allNearbyPlayers.Add(new PlayerScopeObject(
                                pid,
                                po.NetworkId,
                                px,
                                py,
                                po.Name,
                                po.CharacterClass,
                                default,
                                po.TransformationSkin,
                                po.HasWarBanner,
                                po.IsOfflineLeveling));
                        }
                        else
                        {
                            for (int j = 0; j < _allNearbyPlayers.Count; j++)
                            {
                                if (_allNearbyPlayers[j].Id == pid)
                                {
                                    _allNearbyPlayers[j].PositionX = px;
                                    _allNearbyPlayers[j].PositionY = py;
                                    if (po.IsOfflineLeveling)
                                        _allNearbyPlayers[j].IsOfflineLeveling = true;
                                    break;
                                }
                            }
                        }
                    }
                }

                // Always sort nearest first so face-to-face trade/party targets stay right at the top
                _allNearbyPlayers.Sort((a, b) =>
                {
                    float da = Vector2.DistanceSquared(heroLoc, new Vector2(a.PositionX, a.PositionY));
                    float db = Vector2.DistanceSquared(heroLoc, new Vector2(b.PositionX, b.PositionY));
                    return da.CompareTo(db);
                });

                for (int i = 0; i < _allNearbyPlayers.Count; i++)
                {
                    var p = _allNearbyPlayers[i];
                    bool isFriend = _friendNameSet.Contains(p.Name);
                    bool isGuild = _guildMemberSet.Contains(p.Name);
                    bool hasShop = state.PlayerShopTitles.TryGet(p.Id, out string shopTitle) && !string.IsNullOrWhiteSpace(shopTitle);

                    _countAll++;
                    if (isFriend) _countFriends++;
                    if (isGuild) _countGuild++;
                    if (hasShop) _countShop++;

                    bool matchesFilter = _filter switch
                    {
                        PlayerFilter.Friends => isFriend,
                        PlayerFilter.Guild => isGuild,
                        PlayerFilter.Shop => hasShop,
                        _ => true
                    };
                    if (!matchesFilter)
                        continue;

                    if (query.Length > 0 && p.Name.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0)
                        continue;

                    _filteredPlayers.Add(p);
                }
            }

            if (prevId != 0)
            {
                _selectedTargetIndex = _filteredPlayers.FindIndex(p => p.Id == prevId);
            }
            else if (_selectedTargetIndex >= _filteredPlayers.Count)
            {
                _selectedTargetIndex = -1;
            }

            if (IsMobileTouch && _selectedTargetIndex < 0 && _filteredPlayers.Count > 0)
            {
                _selectedTargetIndex = 0;
            }

            int maxPage = Math.Max(0, (_filteredPlayers.Count - 1) / VisiblePlayerRows);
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
        private const int SearchY = 56;
        private const int SearchH = 32;
        private const int FilterY = 96;
        private const int FilterH = 30;
        private const int ListStartY = 134;
        private const int PlayerRowH = 37;
        private const int PlayerRowGap = 4;

        private Rectangle ClearSearchBtnRect => At(WindowWidth - PadX - 56, SearchY, 56, SearchH);

        private Rectangle FilterChipRect(int idx)
        {
            const int gap = 6;
            int w = (ContentW - gap * 3) / 4;
            return At(PadX + idx * (w + gap), FilterY, w, FilterH);
        }

        private Rectangle PlayerRowRect(int visIdx)
            => At(PadX, ListStartY + visIdx * (PlayerRowH + PlayerRowGap), ContentW, PlayerRowH);

        private Rectangle PagePrevBtnRect => At(PadX, ListStartY + VisiblePlayerRows * (PlayerRowH + PlayerRowGap) + 4, 108, 30);
        private Rectangle PageNextBtnRect => At(WindowWidth - PadX - 108, ListStartY + VisiblePlayerRows * (PlayerRowH + PlayerRowGap) + 4, 108, 30);

        private Rectangle CommandBtnRect(int idx)
        {
            int col = idx % 2;
            int row = idx / 2;
            int gapX = 14;
            int gapY = 8;
            int btnW = (ContentW - gapX) / 2;
            int btnH = 38;
            return At(PadX + col * (btnW + gapX), 498 + row * (btnH + gapY), btnW, btnH);
        }

        private Rectangle StopFollowBtnRect => At(WindowWidth / 2 - 110, WindowHeight - 30, 220, 24);

        protected override int HitTest(Point p)
        {
            if (ClearSearchBtnRect.Contains(p))
                return HitClearSearch;

            for (int i = 0; i < 4; i++)
            {
                if (FilterChipRect(i).Contains(p))
                    return HitFilterBase + i;
            }

            int pageStart = _playerPage * VisiblePlayerRows;
            for (int i = 0; i < VisiblePlayerRows; i++)
            {
                if (pageStart + i < _filteredPlayers.Count && PlayerRowRect(i).Contains(p))
                    return HitPlayerRowBase + i;
            }

            if (_filteredPlayers.Count > VisiblePlayerRows)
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

            if (hit == HitClearSearch)
            {
                _searchField.Value = string.Empty;
                _playerPage = 0;
                return;
            }

            if (hit >= HitFilterBase && hit < HitFilterBase + 4)
            {
                _filter = (PlayerFilter)(hit - HitFilterBase);
                _playerPage = 0;
                _selectedTargetIndex = -1;
                RefreshNearbyPlayers();
                return;
            }

            if (hit >= HitPlayerRowBase && hit < HitPlayerRowBase + VisiblePlayerRows)
            {
                int idx = _playerPage * VisiblePlayerRows + (hit - HitPlayerRowBase);
                if (idx >= 0 && idx < _filteredPlayers.Count)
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
                int maxPage = Math.Max(0, (_filteredPlayers.Count - 1) / VisiblePlayerRows);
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
                if (_selectedTargetIndex >= 0 && _selectedTargetIndex < _filteredPlayers.Count)
                {
                    var target = _filteredPlayers[_selectedTargetIndex];
                    _armedCommand = SocialCommand.None;
                    ExecuteCommand(cmd, target.Id, target.Name);
                    if (cmd is SocialCommand.Buy or SocialCommand.Trade)
                        Hide();
                }
                else if (IsMobileTouch)
                {
                    _scene.ChatLog?.AddMessage("系统", "当前筛选条件下暂无附近玩家。", MessageType.System);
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

            // Search Clear button
            bool hasQuery = !string.IsNullOrWhiteSpace(_searchField.Value);
            S6ClassicFrame.DrawClassicButton(sb, ClearSearchBtnRect, hasQuery ? "清空" : "搜索",
                hovered: Clicks.IsHover(HitClearSearch), pressed: Clicks.IsPressed(HitClearSearch),
                alpha: alpha, maxFontSize: 12.5f);

            // Relationship filter chips
            string[] filterLabels =
            {
                $"全部({_countAll})",
                $"好友({_countFriends})",
                $"同盟({_countGuild})",
                $"摆摊({_countShop})"
            };
            for (int i = 0; i < 4; i++)
            {
                DrawMiniChip(sb, pixel, FilterChipRect(i), filterLabels[i],
                    selected: (int)_filter == i,
                    hover: Clicks.IsHover(HitFilterBase + i), alpha);
            }

            int pageStart = _playerPage * VisiblePlayerRows;
            if (_filteredPlayers.Count == 0)
            {
                var emptyBox = At(PadX, ListStartY, ContentW, VisiblePlayerRows * (PlayerRowH + PlayerRowGap) - PlayerRowGap);
                if (pixel != null)
                {
                    sb.Draw(pixel, emptyBox, new Color(16, 18, 24, 185) * alpha);
                    UiDrawHelper.DrawBorder(sb, emptyBox, OrnateStyle.GoldDim * 0.45f * alpha);
                }
                string emptyMsg = _countAll == 0 ? "附近暂无其他玩家" : "当前搜索/筛选条件下无匹配玩家";
                OrnateDraw.TextCentered(sb, emptyMsg, emptyBox, 13f, OrnateStyle.TextMuted, alpha);
            }
            else
            {
                for (int i = 0; i < VisiblePlayerRows; i++)
                {
                    int idx = pageStart + i;
                    var rowRect = PlayerRowRect(i);
                    if (idx >= _filteredPlayers.Count)
                        continue;

                    var p = _filteredPlayers[idx];
                    bool selected = idx == _selectedTargetIndex;
                    bool hovered = Clicks.IsHover(HitPlayerRowBase + i);
                    bool isFriend = _friendNameSet.Contains(p.Name);
                    bool isGuild = _guildMemberSet.Contains(p.Name);
                    bool hasShop = charState != null && charState.PlayerShopTitles.TryGet(p.Id, out string shopTitle) && !string.IsNullOrWhiteSpace(shopTitle);
                    int dist = (int)MathF.Round(Vector2.Distance(heroLoc, new Vector2(p.PositionX, p.PositionY)));

                    if (pixel != null)
                    {
                        Color bg = selected
                            ? new Color(68, 52, 24, 232)
                            : (hovered ? new Color(36, 40, 52, 215) : new Color(18, 20, 28, 200));
                        Color rim = selected ? OrnateStyle.Gold : (hovered ? OrnateStyle.GoldDim : new Color(72, 78, 92, 160));
                        sb.Draw(pixel, rowRect, bg * alpha);
                        UiDrawHelper.DrawBorder(sb, rowRect, rim * alpha, selected ? 2 : 1);
                    }

                    string tag = hasShop
                        ? "[摆摊] "
                        : (p.IsOfflineLeveling
                            ? "[离线] "
                            : (isFriend ? "[好友] " : (isGuild ? "[同盟] " : string.Empty)));
                    string rightTag = $"{tag}{dist}格";
                    Color rightColor = hasShop
                        ? new Color(255, 216, 108)
                        : (p.IsOfflineLeveling
                            ? new Color(118, 232, 255)
                            : (isFriend ? new Color(122, 232, 164) : (isGuild ? new Color(138, 210, 255) : OrnateStyle.TextMuted)));
                    var rightRect = new Rectangle(rowRect.Right - 118, rowRect.Y, 110, rowRect.Height);
                    OrnateDraw.TextRight(sb, rightTag, rightRect, 12f, rightColor, alpha, bold: hasShop || p.IsOfflineLeveling || isFriend || isGuild);

                    var nameRect = new Rectangle(rowRect.X + 10, rowRect.Y, Math.Max(60, rowRect.Width - 130), rowRect.Height);
                    OrnateDraw.TextLeft(sb, p.Name, nameRect, 13f, selected ? OrnateStyle.Gold : OrnateStyle.TextLight, alpha, bold: selected);
                }

                if (_filteredPlayers.Count > VisiblePlayerRows)
                {
                    int totalPages = (_filteredPlayers.Count + VisiblePlayerRows - 1) / VisiblePlayerRows;
                    OrnateWidgets.Button(sb, PagePrevBtnRect, "< 上页", new WidgetState(Hover: Clicks.IsHover(HitTargetPrev), Pressed: Clicks.IsPressed(HitTargetPrev), Disabled: _playerPage <= 0), alpha, overhang: 0.25f);
                    OrnateWidgets.Button(sb, PageNextBtnRect, "下页 >", new WidgetState(Hover: Clicks.IsHover(HitTargetNext), Pressed: Clicks.IsPressed(HitTargetNext), Disabled: _playerPage >= totalPages - 1), alpha, overhang: 0.25f);
                    var pageTextRect = At(PadX + 100, PagePrevBtnRect.Y - DisplayRectangle.Y, ContentW - 200, 26);
                    OrnateDraw.TextCentered(sb, $"{_playerPage + 1} / {totalPages}", pageTextRect, 12f, OrnateStyle.TextMuted, alpha);
                }
            }

            // Command buttons section
            bool selectedHasShop = _selectedTargetIndex >= 0 && _selectedTargetIndex < _filteredPlayers.Count &&
                                   charState != null && charState.PlayerShopTitles.TryGet(_filteredPlayers[_selectedTargetIndex].Id, out _);
            string selectedCaption = (_selectedTargetIndex >= 0 && _selectedTargetIndex < _filteredPlayers.Count)
                ? $"一键交互 · {_filteredPlayers[_selectedTargetIndex].Name}"
                : "一键交互";
            OrnateWidgets.SectionHeader(sb, At(PadX, 466, ContentW, 28), selectedCaption, alpha);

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
                    ? "支持搜名字/上下滑动；也可直接点画面角色或聊天名字互动"
                    : (_armedCommand != SocialCommand.None
                        ? "请右键点击画面中的目标玩家执行指令"
                        : "点选上方玩家执行，或点击聊天名字 / ALT+右键场景角色");
                OrnateDraw.TextCentered(sb, hint, At(PadX, WindowHeight - 28, ContentW, 20), 11.5f,
                    _armedCommand != SocialCommand.None ? OrnateStyle.Gold : OrnateStyle.TextMuted, alpha);
            }
        }

        private static void DrawMiniChip(SpriteBatch sb, Texture2D? pixel, Rectangle rect, string label, bool selected, bool hover, float alpha)
        {
            S6ClassicFrame.DrawTabButton(sb, rect, label, selected, hover, alpha);
        }
    }
}
