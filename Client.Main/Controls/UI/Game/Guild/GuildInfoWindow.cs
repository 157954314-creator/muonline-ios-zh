#nullable enable
using System;
using System.Collections.Generic;
using Client.Main.Controllers;
using Client.Main.Controls.UI.Common;
using Client.Main.Controls.UI.Game.Common;
using Client.Main.Controls.UI.Game.Inventory;
using Client.Main.Core.Client;
using Client.Main.Graphics;
using Client.Main.Models;
using Client.Main.Helpers;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using MUnique.OpenMU.Network.Packets.ServerToClient;

namespace Client.Main.Controls.UI.Game.Guild
{
    /// <summary>
    /// Guild window (hotkey G), modelled on NewUIGuildInfoWindow.cpp: tabs Guild / Members / Union,
    /// leave or disband on the Guild tab, kick on the Members tab. Drawn with the personal shop window chrome.
    /// </summary>
    public sealed class GuildInfoWindow : UIControl
    {
        private enum Tab { Guild, Members, Union }

        private const int Pad = 14;
        private const int HeaderHeight = 48;
        private const int WindowWidth = 380;
        private const int TabY = HeaderHeight + 8;
        private const int TabHeight = 32;
        private const int BodyY = TabY + TabHeight + 8;
        private const int RowHeight = 34;
        private const int VisibleRows = 15;
        private const int MemberVisibleRows = 14;
        private const int ListHeaderHeight = 26;
        private const int ListHeight = ListHeaderHeight + RowHeight * VisibleRows; // 26 + 510 = 536
        private const int ButtonY = BodyY + ListHeight + 12; // 644
        private const int ButtonHeight = 44;
        private const int WindowHeight = ButtonY + ButtonHeight + 16; // 704
        private const int BodyWidth = WindowWidth - Pad * 2;

        private static readonly Rectangle CloseLocal = S6ClassicFrame.GetBuiltInCloseRect(new Rectangle(0, 0, WindowWidth, WindowHeight));
        private static readonly Rectangle BodyLocal = new(Pad, BodyY, BodyWidth, ListHeight);
        private static readonly string[] TabNames = Localization.Loc.IsChinese
            ? new[] { "战盟", "成员", "同盟" }
            : new[] { "GUILD", "MEMBERS", "UNION" };

        private readonly GuildManager _guilds;
        private readonly CharacterState _state;
        private Tab _tab = Tab.Guild;
        private int _scroll;
        private string? _selectedMember;
        private int _hoveredTab = -1;
        private int _hoveredRow = -1;
        private int _hoveredButton = -1;
        private bool _closeHovered;
        private bool _prevHovered;
        private bool _nextHovered;
        private bool _isDragging;
        private Point _dragOffset;

        public GuildInfoWindow(GuildManager guilds, CharacterState state)
        {
            _guilds = guilds;
            _state = state;
            AutoViewSize = false;
            Interactive = true;
            ControlSize = ViewSize = new Point(WindowWidth, WindowHeight);
            Align = ControlAlign.Right | ControlAlign.VerticalCenter;
            Margin = new Margin { Right = 10 };
            Visible = false;
            _guilds.GuildInfoChanged += OnGuildChanged;
        }

        public override void Dispose()
        {
            _guilds.GuildInfoChanged -= OnGuildChanged;
            base.Dispose();
        }

        private void OnGuildChanged()
        {
            // Joined, left or the guild was disbanded while the window is open: refresh the member list.
            MuGame.ScheduleOnMainThread(() =>
            {
                if (Visible && _guilds.HasGuild)
                    RequestData();
            });
        }

        // ─────────────────────────────── Visibility ───────────────────────────────

        public void Show()
        {
            _scroll = 0;
            _selectedMember = null;
            Visible = true;
            BringToFront();
            RequestData();
        }

        public void Hide()
        {
            _isDragging = false;
            Visible = false;
        }

        public void Toggle()
        {
            if (Visible) Hide();
            else Show();
        }

        private void RequestData()
        {
            if (!_guilds.HasGuild) return;
            var service = MuGame.Network?.GetCharacterService();
            if (service == null) return;
            _ = service.SendGuildListRequestAsync();
            if (_guilds.ShouldRequestGuild(_guilds.OwnGuildId))
                _ = service.SendGuildInfoRequestAsync(_guilds.OwnGuildId);
        }

        private Rectangle Translate(Rectangle local)
            => new(DisplayRectangle.X + local.X, DisplayRectangle.Y + local.Y, local.Width, local.Height);

        private static Rectangle TabLocal(int index)
        {
            int width = (BodyWidth - 8) / 3;
            return new Rectangle(Pad + index * (width + 4), TabY, width, TabHeight);
        }

        private static Rectangle ButtonLocal(int index, int count)
        {
            int width = (BodyWidth - (count - 1) * 6) / count;
            return new Rectangle(Pad + index * (width + 6), ButtonY, width, ButtonHeight);
        }

        private static Rectangle RowLocal(int visibleIndex)
            => new(Pad + 1, BodyY + ListHeaderHeight + visibleIndex * RowHeight, BodyWidth - 2, RowHeight);

        private static Rectangle PrevPageLocal
            => new(Pad + 8, BodyY + ListHeaderHeight + MemberVisibleRows * RowHeight + 6, 86, 28);

        private static Rectangle NextPageLocal
            => new(Pad + BodyWidth - 94, BodyY + ListHeaderHeight + MemberVisibleRows * RowHeight + 6, 86, 28);

        private static Rectangle PageLabelLocal
            => new(Pad + 98, BodyY + ListHeaderHeight + MemberVisibleRows * RowHeight + 6, BodyWidth - 196, 28);

        // ─────────────────────────────── Buttons ───────────────────────────────

        private readonly record struct ButtonSpec(string Text, bool Enabled, Color Accent, Action OnClick);

        private List<ButtonSpec> GetButtons()
        {
            var buttons = new List<ButtonSpec>(3);
            if (!_guilds.HasGuild) return buttons;

            bool zh = Localization.Loc.IsChinese;
            switch (_tab)
            {
                case Tab.Guild:
                    buttons.Add(_guilds.IsGuildMaster
                        ? new ButtonSpec(zh ? "解散战盟" : "DISBAND GUILD", true, ModernHudTheme.Danger, ConfirmDisband)
                        : new ButtonSpec(zh ? "退出战盟" : "LEAVE GUILD", true, ModernHudTheme.Danger, ConfirmLeave));
                    break;
                case Tab.Members:
                    var selected = GetSelectedMember();
                    bool isOther = selected != null && !string.Equals(selected.Name, OwnName, StringComparison.OrdinalIgnoreCase);
                    bool canKick = _guilds.IsGuildMaster && selected != null && selected.Role != GuildMemberRole.GuildMaster;
                    buttons.Add(new ButtonSpec(zh ? "互动" : "ACTION", isOther, ModernHudTheme.Success, () => OpenMemberMenu(selected!)));
                    buttons.Add(new ButtonSpec(zh ? "私聊" : "WHISPER", isOther, ModernHudTheme.Accent, () => WhisperMember(selected!)));
                    buttons.Add(new ButtonSpec(zh ? "移出" : "KICK", canKick, ModernHudTheme.Danger, ConfirmKick));
                    break;
            }

            return buttons;
        }

        private GuildMemberInfo? GetSelectedMember()
        {
            if (_selectedMember == null) return null;
            foreach (var member in _guilds.GetMembers())
                if (member.Name == _selectedMember) return member;
            return null;
        }

        private string OwnName => _state.Name ?? string.Empty;

        private void OpenMemberMenu(GuildMemberInfo member)
            => (Scene as Scenes.GameScene)?.ShowPlayerQuickMenu(member.Name, MuGame.Instance.UiMouseState.Position);

        private void WhisperMember(GuildMemberInfo member)
            => (Scene as Scenes.GameScene)?.CommandWindow?.ExecuteSocialCommand(
                Command.CommandWindow.SocialCommand.Whisper, 0, member.Name);

        private void ConfirmLeave()
        {
            string guild = _guilds.OwnGuild?.Name ?? "当前战盟";
            RequestDialog.Show($"确定要退出战盟 {guild} 吗？",
                onAccept: () => SendKick(OwnName));
        }

        private void ConfirmDisband()
        {
            string guild = _guilds.OwnGuild?.Name ?? "你的战盟";
            RequestDialog.Show($"确定要解散战盟 {guild} 吗？所有成员将被移除。",
                onAccept: () => SendKick(OwnName));
        }

        private void ConfirmKick()
        {
            if (GetSelectedMember() is not { } member) return;
            RequestDialog.Show($"确定将 {member.Name} 移出战盟吗？",
                onAccept: () => SendKick(member.Name));
        }

        private static void SendKick(string name)
        {
            if (string.IsNullOrEmpty(name)) return;
            var service = MuGame.Network?.GetCharacterService();
            if (service != null) _ = service.SendGuildKickPlayerAsync(name, string.Empty);
        }

        // ─────────────────────────────── Update ───────────────────────────────

        public override void Update(GameTime gameTime)
        {
            base.Update(gameTime);
            if (!Visible) return;

            if (MuGame.Instance.Keyboard.IsKeyDown(Keys.Escape) && MuGame.Instance.PrevKeyboard.IsKeyUp(Keys.Escape))
            {
                Scene?.ConsumeKeyboardEscape();
                Hide();
                return;
            }

            var mouse = MuGame.Instance.UiMouseState;
            var previous = MuGame.Instance.PrevUiMouseState;
            Point position = mouse.Position;
            bool leftDown = mouse.LeftButton == ButtonState.Pressed;
            bool leftPressed = leftDown && previous.LeftButton == ButtonState.Released;

            if (_isDragging)
            {
                if (leftDown) { X = position.X - _dragOffset.X; Y = position.Y - _dragOffset.Y; }
                else _isDragging = false;
                return;
            }

            var members = _guilds.GetMembers();
            int maxScroll = Math.Max(0, members.Count - MemberVisibleRows);
            if (_tab == Tab.Members && Translate(BodyLocal).Contains(position) && mouse.ScrollWheelValue != previous.ScrollWheelValue)
                _scroll -= Math.Sign(mouse.ScrollWheelValue - previous.ScrollWheelValue) * 3;
            _scroll = Math.Clamp(_scroll, 0, maxScroll);

            _closeHovered = Translate(CloseLocal).Contains(position);
            bool hasMemberPages = _tab == Tab.Members && _guilds.HasGuild && members.Count > MemberVisibleRows;
            _prevHovered = hasMemberPages && Translate(PrevPageLocal).Contains(position);
            _nextHovered = hasMemberPages && Translate(NextPageLocal).Contains(position);
            _hoveredTab = -1;
            for (int i = 0; i < TabNames.Length; i++)
                if (Translate(TabLocal(i)).Contains(position)) _hoveredTab = i;

            _hoveredRow = -1;
            if (_tab == Tab.Members)
            {
                for (int i = 0; i < MemberVisibleRows && _scroll + i < members.Count; i++)
                    if (Translate(RowLocal(i)).Contains(position)) _hoveredRow = _scroll + i;
            }

            var buttons = GetButtons();
            _hoveredButton = -1;
            for (int i = 0; i < buttons.Count; i++)
                if (Translate(ButtonLocal(i, buttons.Count)).Contains(position)) _hoveredButton = i;

            if (!DisplayRectangle.Contains(position) || !leftPressed) return;
            Scene?.SetMouseInputConsumed();

            if (_closeHovered) { Hide(); return; }
            if (_hoveredTab >= 0)
            {
                var tab = (Tab)_hoveredTab;
                if (tab != _tab)
                {
                    _tab = tab;
                    _scroll = 0;
                    if (tab == Tab.Members) RequestData();
                }
                return;
            }
            if (_hoveredRow >= 0)
            {
                var clickedMember = members[_hoveredRow];
                bool alreadySelected = string.Equals(_selectedMember, clickedMember.Name, StringComparison.Ordinal);
                _selectedMember = clickedMember.Name;
                if (alreadySelected && !string.Equals(clickedMember.Name, OwnName, StringComparison.OrdinalIgnoreCase))
                    OpenMemberMenu(clickedMember);
                return;
            }
            if (_prevHovered)
            {
                _scroll = Math.Max(0, _scroll - MemberVisibleRows);
                return;
            }
            if (_nextHovered)
            {
                _scroll = Math.Min(maxScroll, _scroll + MemberVisibleRows);
                return;
            }
            if (_hoveredButton >= 0 && buttons[_hoveredButton].Enabled)
            {
                buttons[_hoveredButton].OnClick();
                return;
            }
            if (Translate(new Rectangle(0, 0, WindowWidth, HeaderHeight)).Contains(position))
            {
                // Window dragging disabled so Guild Info window stays locked in place.
                _isDragging = false;
            }
        }

        // ─────────────────────────────── Draw ───────────────────────────────

        public override void Draw(GameTime gameTime)
        {
            if (!Visible || Status != GameControlStatus.Ready) return;
            var sb = GraphicsManager.Instance.Sprite;
            if (sb == null || GraphicsManager.Instance.Pixel == null) return;

            var guild = _guilds.OwnGuild;
            var scope = PlayerShopUi.BeginUiBatch();
            bool zh = Localization.Loc.IsChinese;
            try
            {
                PlayerShopUi.DrawWindow(sb, DisplayRectangle, Alpha);
                string? subtitle = _guilds.HasGuild ? guild?.Name ?? (zh ? "加载中..." : "Loading...") : null;
                PlayerShopUi.DrawHeader(sb, Translate(new Rectangle(0, 0, WindowWidth, HeaderHeight)), zh ? "战盟" : "GUILD", subtitle, Alpha);
                PlayerShopUi.DrawCloseButton(sb, Translate(CloseLocal), _closeHovered, Alpha);

                for (int i = 0; i < TabNames.Length; i++)
                {
                    bool active = (int)_tab == i;
                    S6ClassicFrame.DrawTabButton(sb, Translate(TabLocal(i)), TabNames[i], active, _hoveredTab == i, Alpha);
                }

                var body = Translate(BodyLocal);
                PlayerShopUi.DrawPanel(sb, body, ModernHudTheme.BgDarkest, Alpha);

                if (!_guilds.HasGuild)
                    DrawNoGuild(sb, body);
                else if (_tab == Tab.Guild)
                    DrawGuildTab(sb, body, guild);
                else if (_tab == Tab.Members)
                    DrawMembersTab(sb, body);
                else
                    DrawUnionTab(sb, body, guild);

                var buttons = GetButtons();
                for (int i = 0; i < buttons.Count; i++)
                {
                    var spec = buttons[i];
                    PlayerShopUi.DrawButton(sb, Translate(ButtonLocal(i, buttons.Count)), spec.Text, _hoveredButton == i, spec.Enabled, spec.Accent, Alpha, 13f);
                }
            }
            finally
            {
                scope?.Dispose();
            }

            // The 8x8 mark is upscaled: draw it with point sampling.
            if (_guilds.HasGuild && _tab == Tab.Guild && guild != null)
            {
                using var markScope = new SpriteBatchScope(sb, SpriteSortMode.Deferred, BlendState.NonPremultiplied, SamplerState.PointClamp,
                    DepthStencilState.None, RasterizerState.CullNone, null, UiScaler.SpriteTransform);
                GuildMarkTextureCache.Draw(sb, GuildMarkTextureCache.Get(guild), MarkRect(Translate(BodyLocal)), Alpha);
            }

            base.Draw(gameTime);
        }

        private static Rectangle MarkRect(Rectangle body) => new(body.X + 12, body.Y + 14, 64, 64);

        private void DrawNoGuild(SpriteBatch sb, Rectangle body)
        {
            bool zh = Localization.Loc.IsChinese;
            PlayerShopUi.DrawTextCentered(sb, zh ? "你尚未加入任何战盟。" : "You are not a member of a guild.", new Rectangle(body.X, body.Y + body.Height / 2 - 30, body.Width, 18),
                ModernHudTheme.TextWhite, 13f, Alpha);
            PlayerShopUi.DrawTextCentered(sb, zh ? "可前往战盟管理员 NPC 处创建战盟，" : "Talk to the Guild Master NPC to create one,", new Rectangle(body.X, body.Y + body.Height / 2 - 4, body.Width, 16),
                ModernHudTheme.TextGray, 11f, Alpha);
            PlayerShopUi.DrawTextCentered(sb, zh ? "或申请加入其他玩家的战盟。" : "or ask a guild master to accept you.", new Rectangle(body.X, body.Y + body.Height / 2 + 12, body.Width, 16),
                ModernHudTheme.TextGray, 11f, Alpha);
        }

        private void DrawGuildTab(SpriteBatch sb, Rectangle body, GuildInfo? guild)
        {
            bool zh = Localization.Loc.IsChinese;
            var mark = MarkRect(body);
            float x = mark.Right + 14;
            float maxWidth = body.Right - x - 8;
            PlayerShopUi.DrawText(sb, PlayerShopUi.Ellipsize(guild?.Name ?? (zh ? "加载中..." : "Loading..."), 16f, maxWidth), new Vector2(x, mark.Y), ModernHudTheme.TextGold, 16f, Alpha);
            PlayerShopUi.DrawText(sb, GuildManager.GetRoleName(_guilds.OwnRole), new Vector2(x, mark.Y + 24), new Color(200, 255, 100), 12f, Alpha);

            var members = _guilds.GetMembers();
            string master = "-";
            int online = 0;
            foreach (var member in members)
            {
                if (member.Role == GuildMemberRole.GuildMaster) master = member.Name;
                if (member.IsOnline) online++;
            }

            float y = mark.Bottom + 22;
            DrawInfoLine(sb, body, ref y, zh ? "盟主" : "Guild Master", master, ModernHudTheme.TextWhite);
            DrawInfoLine(sb, body, ref y, zh ? "成员" : "Members", members.Count > 0 ? (zh ? $"{members.Count} 人（{online} 在线）" : $"{members.Count} ({online} online)") : "-", ModernHudTheme.TextWhite);
            DrawInfoLine(sb, body, ref y, zh ? "战盟积分" : "Score", _guilds.TotalScore.ToString(), ModernHudTheme.TextWhite);
            string rival = string.IsNullOrEmpty(_guilds.RivalGuildName) ? (zh ? "无" : "None") : _guilds.RivalGuildName;
            DrawInfoLine(sb, body, ref y, zh ? "敌对战盟" : "Rival guild", rival, string.IsNullOrEmpty(_guilds.RivalGuildName) ? ModernHudTheme.TextGray : new Color(255, 30, 0));
            string alliance = string.IsNullOrEmpty(guild?.AllianceName) ? (zh ? "无" : "None") : guild!.AllianceName;
            DrawInfoLine(sb, body, ref y, zh ? "同盟" : "Alliance", alliance, string.IsNullOrEmpty(guild?.AllianceName) ? ModernHudTheme.TextGray : ModernHudTheme.TextWhite);
        }

        private void DrawInfoLine(SpriteBatch sb, Rectangle body, ref float y, string label, string value, Color valueColor)
        {
            var pixel = GraphicsManager.Instance.Pixel;
            sb.Draw(pixel, new Rectangle(body.X + 10, (int)y + 20, body.Width - 20, 1), ModernHudTheme.BorderInner * 0.35f * Alpha);
            PlayerShopUi.DrawText(sb, label, new Vector2(body.X + 12, y), ModernHudTheme.TextGray, 12f, Alpha);
            string shown = PlayerShopUi.Ellipsize(value, 12f, body.Width - 130);
            var size = PlayerShopUi.Measure(shown, 12f);
            PlayerShopUi.DrawText(sb, shown, new Vector2(body.Right - 12 - size.X, y), valueColor, 12f, Alpha);
            y += 26;
        }

        private void DrawMembersTab(SpriteBatch sb, Rectangle body)
        {
            bool zh = Localization.Loc.IsChinese;
            var pixel = GraphicsManager.Instance.Pixel;
            int nameX = body.X + 12, roleX = body.X + 168, serverX = body.Right - 66;
            var header = new Rectangle(body.X + 1, body.Y + 1, body.Width - 2, ListHeaderHeight - 1);
            sb.Draw(pixel, header, ModernHudTheme.BgMid * Alpha);
            PlayerShopUi.DrawText(sb, zh ? "角色名" : "Name", new Vector2(nameX, header.Y + 5), ModernHudTheme.TextGold, 12.5f, Alpha);
            PlayerShopUi.DrawText(sb, zh ? "职位" : "Position", new Vector2(roleX, header.Y + 5), ModernHudTheme.TextGold, 12.5f, Alpha);
            PlayerShopUi.DrawText(sb, zh ? "线路" : "Server", new Vector2(serverX, header.Y + 5), ModernHudTheme.TextGold, 12.5f, Alpha);

            var members = _guilds.GetMembers();
            if (members.Count == 0)
            {
                PlayerShopUi.DrawTextCentered(sb, zh ? "正在加载成员列表..." : "Loading member list...", new Rectangle(body.X, body.Y + body.Height / 2 - 10, body.Width, 20),
                    ModernHudTheme.TextGray, 13.5f, Alpha);
                return;
            }

            for (int i = 0; i < MemberVisibleRows && _scroll + i < members.Count; i++)
            {
                var member = members[_scroll + i];
                var row = Translate(RowLocal(i));
                bool selected = member.Name == _selectedMember;
                if (selected) sb.Draw(pixel, row, ModernHudTheme.Accent * 0.35f * Alpha);
                else if (_hoveredRow == _scroll + i) sb.Draw(pixel, row, Color.White * 0.06f * Alpha);
                else if (i % 2 == 1) sb.Draw(pixel, row, Color.White * 0.025f * Alpha);

                Color nameColor = member.IsOnline ? (member.Name == OwnName ? new Color(200, 255, 0) : ModernHudTheme.TextWhite) : ModernHudTheme.TextGray * 0.8f;
                PlayerShopUi.DrawText(sb, PlayerShopUi.Ellipsize(member.Name, 13.5f, roleX - nameX - 8), new Vector2(nameX, row.Y + 8), nameColor, 13.5f, Alpha);
                Color roleColor = member.Role == GuildMemberRole.GuildMaster ? ModernHudTheme.TextGold
                                : member.Role == GuildMemberRole.BattleMaster ? new Color(255, 160, 70)
                                : ModernHudTheme.TextGray;
                PlayerShopUi.DrawText(sb, GuildManager.GetRoleName(member.Role), new Vector2(roleX, row.Y + 9), roleColor, 12.5f, Alpha);
                string server = member.IsOnline ? $"GS {member.ServerId + 1}" : (zh ? "离线" : "Offline");
                PlayerShopUi.DrawText(sb, server, new Vector2(serverX, row.Y + 9), member.IsOnline ? ModernHudTheme.Success : ModernHudTheme.TextGray * 0.7f, 12f, Alpha);
            }

            if (members.Count > MemberVisibleRows)
            {
                int maxScroll = members.Count - MemberVisibleRows;
                int totalPages = Math.Max(1, (members.Count + MemberVisibleRows - 1) / MemberVisibleRows);
                int currentPage = Math.Clamp(_scroll / MemberVisibleRows + 1, 1, totalPages);
                if (_scroll >= maxScroll) currentPage = totalPages;

                bool canPrev = _scroll > 0;
                bool canNext = _scroll < maxScroll;
                PlayerShopUi.DrawButton(sb, Translate(PrevPageLocal), zh ? "< 上页" : "< Prev", _prevHovered, canPrev, ModernHudTheme.Accent, Alpha, 11f);
                PlayerShopUi.DrawTextCentered(sb, $"{currentPage}/{totalPages}", Translate(PageLabelLocal), ModernHudTheme.TextGold, 11f, Alpha);
                PlayerShopUi.DrawButton(sb, Translate(NextPageLocal), zh ? "下页 >" : "Next >", _nextHovered, canNext, ModernHudTheme.Accent, Alpha, 11f);
            }
        }

        private void DrawUnionTab(SpriteBatch sb, Rectangle body, GuildInfo? guild)
        {
            bool zh = Localization.Loc.IsChinese;
            string alliance = string.IsNullOrEmpty(guild?.AllianceName)
                ? (zh ? "当前战盟尚未加入同盟。" : "Your guild is not part of an alliance.")
                : (zh ? $"同盟：{guild!.AllianceName}" : $"Alliance: {guild!.AllianceName}");
            PlayerShopUi.DrawTextCentered(sb, alliance, new Rectangle(body.X, body.Y + body.Height / 2 - 20, body.Width, 18), ModernHudTheme.TextWhite, 12f, Alpha);
            PlayerShopUi.DrawTextCentered(sb, zh ? "攻城战同盟功能由盟主在城战期间管理。" : "Alliances are managed by guild masters.", new Rectangle(body.X, body.Y + body.Height / 2 + 4, body.Width, 16),
                ModernHudTheme.TextGray, 11f, Alpha);
        }
    }
}
