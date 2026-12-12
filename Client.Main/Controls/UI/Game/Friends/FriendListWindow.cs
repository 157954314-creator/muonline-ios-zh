#nullable enable
using System;
using System.Collections.Generic;
using Client.Main.Controllers;
using Client.Main.Controls.UI.Game.Common;
using Client.Main.Controls.UI.Game.Inventory;
using Client.Main.Core.Client;
using Client.Main.Models;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Client.Main.Controls.UI.Game.Friends
{
    /// <summary>
    /// Friend window (hotkey F), modelled on the original CUIFriendListWindow / CUIMailList (UIWindows.cpp):
    /// friends with online state (add, delete, chat, write letter) and the letter box (read, write, delete).
    /// </summary>
    public sealed class FriendListWindow : MessengerWindowBase
    {
        private enum Tab { Friends, Mail }

        private const int Width = 400;
        private const int TabY = HeaderHeight + 8;
        private const int TabHeight = 32;
        private const int ListY = TabY + TabHeight + 8;
        private const int ListHeaderH = 26;
        private const int RowHeight = 34;
        private const int VisibleRows = 13;
        private const int ListHeight = ListHeaderH + RowHeight * VisibleRows + 36; // 26 + 442 + 36 = 504
        private const int InputY = ListY + ListHeight + 8;
        private const int InputHeight = 32;
        private const int ButtonY = InputY + InputHeight + 8;
        private const int ButtonHeight = 42;
        private const int Height = ButtonY + ButtonHeight + Pad; // 704

        private static readonly string[] TabNames = { "FRIENDS", "LETTERS" };
        private static readonly Rectangle ListLocal = new(Pad, ListY, Width - Pad * 2, ListHeight);
        private static readonly Rectangle OnlineLocal = new(16, 15, 64, 20);
        private static readonly Rectangle AddLocal = new(Width - Pad - 78, InputY, 78, InputHeight);

        private readonly FriendManager _friends;
        private readonly TextFieldControl _nameField;
        private Tab _tab = Tab.Friends;
        private int _scroll;
        private string? _selectedFriend;
        private int? _selectedLetter;
        private int _hoveredTab = -1, _hoveredRow = -1, _hoveredButton = -1;
        private bool _addHovered, _onlineHovered, _prevHovered, _nextHovered;

        public FriendListWindow(FriendManager friends) : base(Width, Height)
        {
            _friends = friends;
            Align = ControlAlign.Right | ControlAlign.VerticalCenter;
            Margin = new Margin { Right = 400 };
            _nameField = AddField(Pad, InputY, Width - Pad * 2 - 86, FriendManager.MaxNameLength);
            _nameField.ViewSize = new Point(Width - Pad * 2 - 86, InputHeight);
            _nameField.ControlSize = _nameField.ViewSize;
            _nameField.FontSize = 13f;
            _nameField.Label = "添加好友";
            _nameField.Placeholder = "输入角色名称";
            _nameField.EnterKeyPressed += (_, _) => MuGame.ScheduleOnMainThread(AddFriend);
        }

        protected override string Title => Localization.Loc.IsChinese ? "好友" : "FRIENDS";
        protected override string? Subtitle => _tab == Tab.Mail
            ? (Localization.Loc.IsChinese ? $"信件 {_friends.GetLetters().Count} / {_friends.MaxLetters}" : $"Letters {_friends.GetLetters().Count} / {_friends.MaxLetters}")
            : (Localization.Loc.IsChinese ? $"{CountOnline()} / {_friends.GetFriends().Count} 在线" : $"{CountOnline()} / {_friends.GetFriends().Count} online");

        private int CountOnline()
        {
            int online = 0;
            foreach (var friend in _friends.GetFriends()) if (friend.IsOnline) online++;
            return online;
        }

        public void ShowLetters()
        {
            _tab = Tab.Mail;
            _scroll = 0;
            Show();
        }

        private static Rectangle TabLocal(int index)
        {
            int width = (Width - Pad * 2 - 4) / 2;
            return new Rectangle(Pad + index * (width + 4), TabY, width, TabHeight);
        }

        private static Rectangle ButtonLocal(int index, int count)
        {
            int width = (Width - Pad * 2 - (count - 1) * 6) / count;
            return new Rectangle(Pad + index * (width + 6), ButtonY, width, ButtonHeight);
        }

        private static Rectangle RowLocal(int visibleIndex)
            => new(Pad + 1, ListY + ListHeaderH + visibleIndex * RowHeight, Width - Pad * 2 - 2, RowHeight);

        private int RowCount => _tab == Tab.Friends ? _friends.GetFriends().Count : _friends.GetLetters().Count;

        // ─────────────────────────────── Actions ───────────────────────────────

        private readonly record struct ButtonSpec(string Text, bool Enabled, Color Accent, Action OnClick);

        private List<ButtonSpec> GetButtons()
        {
            bool zh = Localization.Loc.IsChinese;
            if (_tab == Tab.Friends)
            {
                var friend = SelectedFriend;
                return new List<ButtonSpec>
                {
                    new(zh ? "互动" : "MENU", friend != null, ModernHudTheme.Success, () => OpenQuickMenu(friend!)),
                    new(zh ? "私聊" : "WHISPER", friend != null, ModernHudTheme.Accent, () => WhisperFriend(friend!)),
                    new(zh ? "写信" : "LETTER", friend != null, ModernHudTheme.Accent, () => ComposeTo(friend!.Name)),
                    new(zh ? "删除" : "DELETE", friend != null, ModernHudTheme.Danger, () => ConfirmDelete(friend!)),
                };
            }

            var letter = SelectedLetter;
            return new List<ButtonSpec>
            {
                new(zh ? "阅读" : "READ", letter != null, ModernHudTheme.Accent, () => OpenLetter(letter!)),
                new(zh ? "写信" : "WRITE", true, ModernHudTheme.Success, () => ComposeTo(string.Empty)),
                new(zh ? "删除" : "DELETE", letter != null, ModernHudTheme.Danger, () => ConfirmDeleteLetter(letter!)),
            };
        }

        private FriendEntry? SelectedFriend
        {
            get
            {
                if (_selectedFriend == null) return null;
                foreach (var friend in _friends.GetFriends())
                    if (friend.Name == _selectedFriend) return friend;
                return null;
            }
        }

        private LetterEntry? SelectedLetter
        {
            get
            {
                if (_selectedLetter == null) return null;
                foreach (var letter in _friends.GetLetters())
                    if (letter.Index == _selectedLetter) return letter;
                return null;
            }
        }

        private static Networking.Services.CharacterService? Service => MuGame.Network?.GetCharacterService();

        private void AddFriend()
        {
            string name = _nameField.Value.Trim();
            if (name.Length == 0) return;
            if (_friends.IsFriend(name))
            {
                RequestDialog.ShowInfo($"{name} 已在你的好友列表中。");
                return;
            }
            if (Service is { } service)
            {
                _ = service.SendFriendAddRequestAsync(name);
                _nameField.Value = string.Empty;
            }
        }

        private void ToggleOnline()
        {
            bool online = !_friends.IsOnline;
            if (Service is { } service)
            {
                _ = service.SendSetFriendOnlineStateAsync(online);
                _friends.SetOwnOnlineState(online);
            }
        }

        private void OpenQuickMenu(FriendEntry friend)
            => (Scene as Scenes.GameScene)?.ShowPlayerQuickMenu(friend.Name, MousePosition);

        private void WhisperFriend(FriendEntry friend)
            => (Scene as Scenes.GameScene)?.CommandWindow?.ExecuteSocialCommand(
                Command.CommandWindow.SocialCommand.Whisper, 0, friend.Name);

        private static void OpenChat(FriendEntry friend)
        {
            if (Service is { } service) _ = service.SendChatRoomCreateRequestAsync(friend.Name);
        }

        private void ComposeTo(string receiver)
            => (Scene as Scenes.GameScene)?.LetterCompose?.ShowFor(receiver, string.Empty);

        private void OpenLetter(LetterEntry letter)
            => (Scene as Scenes.GameScene)?.LetterRead?.Open(letter);

        private void ConfirmDelete(FriendEntry friend)
            => RequestDialog.Show($"确定将 {friend.Name} 从好友列表中移除吗？",
                onAccept: () => { if (Service is { } service) _ = service.SendFriendDeleteAsync(friend.Name); });

        private static void ConfirmDeleteLetter(LetterEntry letter)
            => RequestDialog.Show($"确定删除来自 {letter.Sender} 的邮件“{letter.Subject}”吗？",
                onAccept: () => { if (Service is { } service) _ = service.SendLetterDeleteRequestAsync(letter.Index); });

        // ─────────────────────────────── Update ───────────────────────────────

        protected override void UpdateContent(GameTime gameTime, bool mouseInside, int wheel)
        {
            _nameField.Visible = _tab == Tab.Friends;
            int total = RowCount;
            if (wheel != 0 && Translate(ListLocal).Contains(MousePosition)) _scroll -= Math.Sign(wheel) * 3;
            _scroll = Math.Clamp(_scroll, 0, Math.Max(0, total - VisibleRows));

            _hoveredTab = -1;
            for (int i = 0; i < TabNames.Length; i++)
                if (Translate(TabLocal(i)).Contains(MousePosition)) _hoveredTab = i;
            _hoveredRow = -1;
            for (int i = 0; i < VisibleRows && _scroll + i < total; i++)
                if (Translate(RowLocal(i)).Contains(MousePosition)) _hoveredRow = _scroll + i;
            var buttons = GetButtons();
            _hoveredButton = -1;
            for (int i = 0; i < buttons.Count; i++)
                if (Translate(ButtonLocal(i, buttons.Count)).Contains(MousePosition)) _hoveredButton = i;
            _addHovered = _tab == Tab.Friends && Translate(AddLocal).Contains(MousePosition);
            _onlineHovered = Translate(OnlineLocal).Contains(MousePosition);
            bool hasPages = total > VisibleRows;
            _prevHovered = hasPages && Translate(PagerPrevLocal(ListLocal)).Contains(MousePosition);
            _nextHovered = hasPages && Translate(PagerNextLocal(ListLocal)).Contains(MousePosition);
        }

        protected override bool HandleClick()
        {
            if (_onlineHovered) { ToggleOnline(); return true; }
            if (_prevHovered) { _scroll = Math.Max(0, _scroll - VisibleRows); return true; }
            if (_nextHovered) { _scroll = Math.Min(Math.Max(0, RowCount - VisibleRows), _scroll + VisibleRows); return true; }
            if (_hoveredTab >= 0)
            {
                _tab = (Tab)_hoveredTab;
                _scroll = 0;
                return true;
            }
            if (_addHovered) { AddFriend(); return true; }
            if (_hoveredRow >= 0)
            {
                if (_tab == Tab.Friends)
                {
                    var friend = _friends.GetFriends()[_hoveredRow];
                    bool alreadySelected = string.Equals(_selectedFriend, friend.Name, StringComparison.Ordinal);
                    _selectedFriend = friend.Name;
                    if (alreadySelected)
                        OpenQuickMenu(friend);
                }
                else
                {
                    var letter = _friends.GetLetters()[_hoveredRow];
                    // Double-click like behaviour: clicking the selected letter opens it.
                    if (_selectedLetter == letter.Index) OpenLetter(letter);
                    _selectedLetter = letter.Index;
                }
                return true;
            }
            var buttons = GetButtons();
            if (_hoveredButton >= 0 && buttons[_hoveredButton].Enabled)
            {
                buttons[_hoveredButton].OnClick();
                return true;
            }
            return false;
        }

        // ─────────────────────────────── Draw ───────────────────────────────

        protected override void DrawContent(SpriteBatch sb, GameTime gameTime)
        {
            bool zh = Localization.Loc.IsChinese;
            var pixel = GraphicsManager.Instance.Pixel;
            PlayerShopUi.DrawPill(sb, Translate(OnlineLocal), _friends.IsOnline ? (zh ? "在线" : "ONLINE") : (zh ? "离线" : "OFFLINE"),
                _friends.IsOnline ? ModernHudTheme.Success : ModernHudTheme.TextGray, Alpha);

            for (int i = 0; i < TabNames.Length; i++)
            {
                bool active = (int)_tab == i;
                string tabLabel = zh ? (i == 0 ? "好友" : "信箱") : TabNames[i];
                string caption = i == 1 && _friends.UnreadLetterCount > 0 ? $"{tabLabel} ({_friends.UnreadLetterCount})" : tabLabel;
                PlayerShopUi.DrawButton(sb, Translate(TabLocal(i)), caption, _hoveredTab == i || active, true,
                    active ? ModernHudTheme.AccentBright : ModernHudTheme.Accent, Alpha, 12f);
            }

            var list = Translate(ListLocal);
            PlayerShopUi.DrawPanel(sb, list, ModernHudTheme.BgDarkest, Alpha);
            var header = new Rectangle(list.X + 1, list.Y + 1, list.Width - 2, ListHeaderH - 1);
            sb.Draw(pixel, header, ModernHudTheme.BgMid * Alpha);

            if (_tab == Tab.Friends) DrawFriends(sb, list, header);
            else DrawLetters(sb, list, header);

            DrawPager(sb, list, _scroll, VisibleRows, RowCount, _prevHovered, _nextHovered);

            if (_tab == Tab.Friends)
                PlayerShopUi.DrawButton(sb, Translate(AddLocal), Localization.Loc.IsChinese ? "添加" : "ADD", _addHovered, _nameField.Value.Trim().Length > 0, ModernHudTheme.Success, Alpha, 12f);

            var buttons = GetButtons();
            for (int i = 0; i < buttons.Count; i++)
                PlayerShopUi.DrawButton(sb, Translate(ButtonLocal(i, buttons.Count)), buttons[i].Text, _hoveredButton == i, buttons[i].Enabled, buttons[i].Accent, Alpha, 13f);
        }

        private void DrawRowBackground(SpriteBatch sb, Rectangle row, int index, bool selected)
        {
            var pixel = GraphicsManager.Instance.Pixel;
            if (selected) sb.Draw(pixel, row, ModernHudTheme.Accent * 0.35f * Alpha);
            else if (_hoveredRow == index) sb.Draw(pixel, row, Color.White * 0.06f * Alpha);
            else if (index % 2 == 1) sb.Draw(pixel, row, Color.White * 0.025f * Alpha);
        }

        private void DrawFriends(SpriteBatch sb, Rectangle list, Rectangle header)
        {
            bool zh = Localization.Loc.IsChinese;
            int nameX = list.X + 12, stateX = list.Right - 96;
            PlayerShopUi.DrawText(sb, zh ? "角色名" : "Name", new Vector2(nameX, header.Y + 5), ModernHudTheme.TextGold, 12.5f, Alpha);
            PlayerShopUi.DrawText(sb, zh ? "线路" : "Server", new Vector2(stateX, header.Y + 5), ModernHudTheme.TextGold, 12.5f, Alpha);

            var friends = _friends.GetFriends();
            if (friends.Count == 0)
            {
                PlayerShopUi.DrawTextCentered(sb, _friends.IsInitialized ? (zh ? "好友列表为空。" : "Your friend list is empty.") : (zh ? "加载中..." : "Loading..."),
                    new Rectangle(list.X, list.Y + list.Height / 2 - 10, list.Width, 20), ModernHudTheme.TextGray, 13.5f, Alpha);
                return;
            }

            for (int i = 0; i < VisibleRows && _scroll + i < friends.Count; i++)
            {
                var friend = friends[_scroll + i];
                var row = Translate(RowLocal(i));
                DrawRowBackground(sb, row, _scroll + i, friend.Name == _selectedFriend);
                var dot = new Rectangle(row.X + 6, row.Y + RowHeight / 2 - 4, 8, 8);
                sb.Draw(GraphicsManager.Instance.Pixel, dot, (friend.IsOnline ? ModernHudTheme.Success : ModernHudTheme.TextGray * 0.5f) * Alpha);
                PlayerShopUi.DrawText(sb, friend.Name, new Vector2(nameX + 8, row.Y + 8),
                    friend.IsOnline ? ModernHudTheme.TextWhite : ModernHudTheme.TextGray * 0.8f, 13.5f, Alpha);
                PlayerShopUi.DrawText(sb, friend.IsOnline ? (zh ? $"线路 {friend.ServerId + 1}" : $"Server {friend.ServerId + 1}") : (zh ? "离线" : "Offline"), new Vector2(stateX, row.Y + 9),
                    friend.IsOnline ? ModernHudTheme.Success : ModernHudTheme.TextGray * 0.7f, 12.5f, Alpha);
            }
        }

        private void DrawLetters(SpriteBatch sb, Rectangle list, Rectangle header)
        {
            bool zh = Localization.Loc.IsChinese;
            int fromX = list.X + 12, subjectX = list.X + 128;
            PlayerShopUi.DrawText(sb, zh ? "发件人" : "From", new Vector2(fromX, header.Y + 5), ModernHudTheme.TextGold, 12.5f, Alpha);
            PlayerShopUi.DrawText(sb, zh ? "主题" : "Subject", new Vector2(subjectX, header.Y + 5), ModernHudTheme.TextGold, 12.5f, Alpha);

            var letters = _friends.GetLetters();
            if (letters.Count == 0)
            {
                PlayerShopUi.DrawTextCentered(sb, zh ? "信箱为空。" : "Your letter box is empty.", new Rectangle(list.X, list.Y + list.Height / 2 - 10, list.Width, 20),
                    ModernHudTheme.TextGray, 13.5f, Alpha);
                return;
            }

            for (int i = 0; i < VisibleRows && _scroll + i < letters.Count; i++)
            {
                var letter = letters[_scroll + i];
                var row = Translate(RowLocal(i));
                DrawRowBackground(sb, row, _scroll + i, letter.Index == _selectedLetter);
                Color color = letter.IsRead ? ModernHudTheme.TextGray : ModernHudTheme.TextWhite;
                if (!letter.IsRead)
                    sb.Draw(GraphicsManager.Instance.Pixel, new Rectangle(row.X + 6, row.Y + RowHeight / 2 - 4, 8, 8), ModernHudTheme.TextGold * Alpha);
                PlayerShopUi.DrawText(sb, PlayerShopUi.Ellipsize(letter.Sender, 13f, subjectX - fromX - 14), new Vector2(fromX + 8, row.Y + 8), color, 13f, Alpha);
                PlayerShopUi.DrawText(sb, PlayerShopUi.Ellipsize(letter.Subject, 13f, row.Right - subjectX - 10), new Vector2(subjectX, row.Y + 8), color, 13f, Alpha);
            }
        }

        protected override void DrawOverlay(SpriteBatch sb, GameTime gameTime)
            => DrawPlaceholder(sb, _nameField, Localization.Loc.IsChinese ? "输入要添加的角色名" : "Character name to add");
    }
}
