#nullable enable
using System;
using System.Collections.Generic;
using Client.Main.Controls.UI.Game.Common;
using Client.Main.Controls.UI.Game.Inventory;
using Client.Main.Core.Client;
using Client.Main.Models;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Client.Main.Controls.UI.Game.Friends
{
    /// <summary>
    /// Letter reader, modelled on the original CUIReadLetterWindow (UIWindows.cpp): sender, subject, date and text,
    /// with Reply and Delete. The text is requested with LetterReadRequest (0xC7) when it is not cached yet.
    /// </summary>
    public sealed class LetterReadWindow : MessengerWindowBase
    {
        private const int Width = 480;
        private const int InfoY = HeaderHeight + 8;
        private const int BodyY = InfoY + 66;
        private const int BodyHeight = 514;
        private const int ButtonY = BodyY + BodyHeight + 12;
        private const int ButtonHeight = 42;
        private const int Height = ButtonY + ButtonHeight + Pad; // 704
        private const float TextSize = 14f;
        private const int LineHeight = 22;

        private static readonly Rectangle BodyLocal = new(Pad, BodyY, Width - Pad * 2, BodyHeight);

        private readonly FriendManager _friends;
        private LetterEntry? _letter;
        private List<string> _lines = new();
        private int _scroll;
        private int _hoveredButton = -1;
        private bool _prevHovered, _nextHovered;

        public LetterReadWindow(FriendManager friends) : base(Width, Height)
        {
            _friends = friends;
            Align = ControlAlign.HorizontalCenter | ControlAlign.VerticalCenter;
            _friends.LetterOpened += OnLetterOpened;
            _friends.LettersChanged += OnLettersChanged;
        }

        public override void Dispose()
        {
            _friends.LetterOpened -= OnLetterOpened;
            _friends.LettersChanged -= OnLettersChanged;
            base.Dispose();
        }

        protected override string Title => "LETTER";
        protected override string? Subtitle => _letter?.Subject;

        public void Open(LetterEntry letter)
        {
            _letter = letter;
            _scroll = 0;
            _lines = letter.Message != null ? WrapText(letter.Message, TextSize, BodyLocal.Width - 20) : new List<string>();
            // The server marks the letter as read and sends the text; ask again so the state is synced.
            if (MuGame.Network?.GetCharacterService() is { } service)
                _ = service.SendLetterReadRequestAsync(letter.Index);
            Show();
        }

        private void OnLetterOpened(LetterEntry letter)
        {
            MuGame.ScheduleOnMainThread(() =>
            {
                if (_letter == null || letter.Index != _letter.Index) return;
                _letter = letter;
                _lines = WrapText(letter.Message ?? string.Empty, TextSize, BodyLocal.Width - 20);
            });
        }

        private void OnLettersChanged()
        {
            MuGame.ScheduleOnMainThread(() =>
            {
                if (_letter == null || !Visible) return;
                foreach (var letter in _friends.GetLetters())
                    if (letter.Index == _letter.Index) return;
                Hide(); // deleted
            });
        }

        private static Rectangle ButtonLocal(int index)
        {
            int width = (Width - Pad * 2 - 12) / 3;
            return new Rectangle(Pad + index * (width + 6), ButtonY, width, ButtonHeight);
        }

        private void Reply()
        {
            if (_letter == null) return;
            string subject = _letter.Subject.StartsWith("Re:", StringComparison.OrdinalIgnoreCase) ? _letter.Subject : "Re: " + _letter.Subject;
            (Scene as Scenes.GameScene)?.LetterCompose?.ShowFor(_letter.Sender, subject);
        }

        private void Delete()
        {
            if (_letter is not { } letter) return;
            RequestDialog.Show($"确定删除邮件“{letter.Subject}”吗？", onAccept: () =>
            {
                if (MuGame.Network?.GetCharacterService() is { } service) _ = service.SendLetterDeleteRequestAsync(letter.Index);
            });
        }

        private int VisibleLines => _lines.Count > (BodyHeight / LineHeight - 1)
            ? Math.Max(1, (BodyHeight - PagerHeight - 10) / LineHeight)
            : (BodyHeight / LineHeight - 1);

        protected override void UpdateContent(GameTime gameTime, bool mouseInside, int wheel)
        {
            int visible = VisibleLines;
            if (wheel != 0) _scroll -= Math.Sign(wheel) * 2;
            _scroll = Math.Clamp(_scroll, 0, Math.Max(0, _lines.Count - visible));
            _hoveredButton = -1;
            for (int i = 0; i < 3; i++)
                if (Translate(ButtonLocal(i)).Contains(MousePosition)) _hoveredButton = i;
            bool hasPages = _letter?.Message != null && _lines.Count > visible;
            _prevHovered = hasPages && Translate(PagerPrevLocal(BodyLocal)).Contains(MousePosition);
            _nextHovered = hasPages && Translate(PagerNextLocal(BodyLocal)).Contains(MousePosition);
        }

        protected override bool HandleClick()
        {
            int visible = VisibleLines;
            if (_prevHovered) { _scroll = Math.Max(0, _scroll - visible); return true; }
            if (_nextHovered) { _scroll = Math.Min(Math.Max(0, _lines.Count - visible), _scroll + visible); return true; }
            switch (_hoveredButton)
            {
                case 0: Reply(); return true;
                case 1: Delete(); return true;
                case 2: Hide(); return true;
                default: return false;
            }
        }

        protected override void DrawContent(SpriteBatch sb, GameTime gameTime)
        {
            if (_letter == null) return;
            var info = Translate(new Rectangle(Pad, InfoY, Width - Pad * 2, 50));
            PlayerShopUi.DrawPanel(sb, info, ModernHudTheme.BgDarkest, Alpha);
            PlayerShopUi.DrawText(sb, "From", new Vector2(info.X + 10, info.Y + 6), ModernHudTheme.TextGray, 11f, Alpha);
            PlayerShopUi.DrawText(sb, _letter.Sender, new Vector2(info.X + 70, info.Y + 5), ModernHudTheme.TextGold, 12f, Alpha);
            PlayerShopUi.DrawText(sb, "Date", new Vector2(info.X + 10, info.Y + 27), ModernHudTheme.TextGray, 11f, Alpha);
            PlayerShopUi.DrawText(sb, PlayerShopUi.Ellipsize(_letter.Timestamp, 11f, info.Width - 80), new Vector2(info.X + 70, info.Y + 27), ModernHudTheme.TextWhite, 11f, Alpha);

            var body = Translate(BodyLocal);
            PlayerShopUi.DrawPanel(sb, body, ModernHudTheme.BgDarkest, Alpha);
            if (_letter.Message == null)
            {
                PlayerShopUi.DrawTextCentered(sb, "Loading letter...", body, ModernHudTheme.TextGray, 12f, Alpha);
            }
            else
            {
                int visible = VisibleLines;
                for (int i = 0; i < visible && _scroll + i < _lines.Count; i++)
                    PlayerShopUi.DrawText(sb, _lines[_scroll + i], new Vector2(body.X + 10, body.Y + 8 + i * LineHeight), ModernHudTheme.TextWhite, TextSize, Alpha);
                DrawPager(sb, body, _scroll, visible, _lines.Count, _prevHovered, _nextHovered);
            }

            string[] captions = { "REPLY", "DELETE", "CLOSE" };
            Color[] accents = { ModernHudTheme.Success, ModernHudTheme.Danger, ModernHudTheme.Accent };
            for (int i = 0; i < 3; i++)
                PlayerShopUi.DrawButton(sb, Translate(ButtonLocal(i)), captions[i], _hoveredButton == i, true, accents[i], Alpha, 13f);
        }
    }
}
