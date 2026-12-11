using System;
using System.Collections.Generic;
using System.Linq;
using Client.Main.Controllers;
using Client.Main.Controls.UI.Common;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Client.Main.Controls.UI.Ornate
{
    public enum OrnateMenuSlot
    {
        Primary,
        Grid,
        FooterUtility,
        FooterDanger
    }

    /// <summary>One action entry of an <see cref="OrnateMenuWindow"/>.</summary>
    public sealed record OrnateMenuEntry(
        string Label,
        string Icon,
        Action OnClick,
        bool Danger = false,
        string Subtitle = null,
        OrnateMenuSlot Slot = OrnateMenuSlot.Grid);

    /// <summary>
    /// Balanced landscape dark-fantasy game menu:
    /// - Compact header bar with character info &amp; top-right close button
    /// - Full-width primary Resume CTA
    /// - Clean 2-column touch tile grid for main actions (icon + title + subtitle)
    /// - Quiet bottom utility strip (diagnostics + danger exit)
    /// </summary>
    public sealed class OrnateMenuWindow : OrnateWindowControl
    {
        private const int PanelWidth = 540;
        private const int PadX = 28;
        private const int InfoBandTop = 44;
        private const int InfoBandHeight = 32;
        private const int PrimaryTop = 86;
        private const int PrimaryHeight = 46;
        private const int GridTop = 146;
        private const int TileHeight = 62;
        private const int TileGapX = 14;
        private const int TileGapY = 12;
        private const int FooterStripHeight = 38;
        private const int FooterStripGap = 14;
        private const int BottomHintHeight = 26;

        private readonly IReadOnlyList<OrnateMenuEntry> _entries;
        private readonly List<int> _primaryIndices = new();
        private readonly List<int> _gridIndices = new();
        private readonly List<int> _footerIndices = new();

        public OrnateMenuWindow(string title, IReadOnlyList<OrnateMenuEntry> entries)
            : base(ComputeWindowSize(entries))
        {
            Title = title;
            _entries = entries;
            ShowCloseButton = true;
            SlideDistance = 12;

            for (int i = 0; i < entries.Count; i++)
            {
                switch (entries[i].Slot)
                {
                    case OrnateMenuSlot.Primary:
                        _primaryIndices.Add(i);
                        break;
                    case OrnateMenuSlot.FooterUtility:
                    case OrnateMenuSlot.FooterDanger:
                        _footerIndices.Add(i);
                        break;
                    default:
                        _gridIndices.Add(i);
                        break;
                }
            }
        }

        private static Point ComputeWindowSize(IReadOnlyList<OrnateMenuEntry> entries)
        {
            int gridCount = entries.Count(e => e.Slot == OrnateMenuSlot.Grid);
            int primaryCount = entries.Count(e => e.Slot == OrnateMenuSlot.Primary);
            int footerCount = entries.Count(e => e.Slot is OrnateMenuSlot.FooterUtility or OrnateMenuSlot.FooterDanger);

            int y = InfoBandTop + InfoBandHeight + 10;
            if (primaryCount > 0)
                y += primaryCount * (PrimaryHeight + 12) + 2;

            int gridRows = (gridCount + 1) / 2;
            if (gridRows > 0)
                y += gridRows * TileHeight + Math.Max(0, gridRows - 1) * TileGapY + 14;

            if (footerCount > 0)
                y += FooterStripHeight + 12;

            y += BottomHintHeight + 10;
            return new Point(PanelWidth, y);
        }

        /// <summary>Line under the title (e.g. character name &amp; level); null or empty hides it.</summary>
        public Func<string> InfoLine { get; set; }

        public string Footer { get; set; }

        /// <summary>While busy the buttons are dimmed, ignore input and the footer shows <see cref="BusyFooter"/>.</summary>
        public bool Busy { get; set; }
        public string BusyFooter { get; set; } = "请稍候...";

        protected override IEnumerable<string> PreloadPaths => _entries.Select(e => "Icons/" + e.Icon).Distinct();
        protected override bool InputEnabled => !Busy;
        protected override Rectangle CloseButtonBounds => At(Frame.Width - 46, 12, 30, 30);

        private int InnerWidth => Frame.Width - PadX * 2;

        private Rectangle EntryBounds(int index)
        {
            var entry = _entries[index];
            int y = InfoBandTop + InfoBandHeight + 10;

            if (entry.Slot == OrnateMenuSlot.Primary)
            {
                int slotIdx = _primaryIndices.IndexOf(index);
                return At(PadX, y + slotIdx * (PrimaryHeight + 12), InnerWidth, PrimaryHeight);
            }

            if (_primaryIndices.Count > 0)
                y += _primaryIndices.Count * (PrimaryHeight + 12) + 2;

            if (entry.Slot == OrnateMenuSlot.Grid)
            {
                int gridIdx = _gridIndices.IndexOf(index);
                int col = gridIdx % 2;
                int row = gridIdx / 2;
                int tileW = (InnerWidth - TileGapX) / 2;
                bool isLoneLast = (gridIdx == _gridIndices.Count - 1) && (_gridIndices.Count % 2 == 1);
                int w = isLoneLast ? InnerWidth : tileW;
                int x = PadX + (isLoneLast ? 0 : col * (tileW + TileGapX));
                return At(x, y + row * (TileHeight + TileGapY), w, TileHeight);
            }

            int gridRows = (_gridIndices.Count + 1) / 2;
            if (gridRows > 0)
                y += gridRows * TileHeight + Math.Max(0, gridRows - 1) * TileGapY + 14;

            int footerIdx = _footerIndices.IndexOf(index);
            int footerCount = Math.Max(1, _footerIndices.Count);
            int footW = (InnerWidth - FooterStripGap * (footerCount - 1)) / footerCount;
            return At(PadX + footerIdx * (footW + FooterStripGap), y, footW, FooterStripHeight);
        }

        /// <summary>True when a point lies inside the menu's outer frame.</summary>
        public bool ContainsPoint(Point position) => Frame.Contains(position);

        protected override int HitTest(Point position)
        {
            for (int i = 0; i < _entries.Count; i++)
            {
                if (EntryBounds(i).Contains(position))
                    return FirstHitId + i;
            }
            return HitNone;
        }

        protected override void OnActivate(int hit)
        {
            PlayClickSound();
            _entries[hit - FirstHitId].OnClick?.Invoke();
        }

        protected override void DrawContent(SpriteBatch sb, float alpha)
        {
            Texture2D pixel = GraphicsManager.Instance.Pixel;
            Rectangle frame = Frame;

            // Character status badge strip under title
            string info = InfoLine?.Invoke();
            if (!string.IsNullOrEmpty(info))
            {
                Rectangle badge = At(PadX, InfoBandTop, InnerWidth, InfoBandHeight);
                if (pixel != null)
                {
                    int fadeW = Math.Min(48, badge.Width / 4);
                    int midW = Math.Max(0, badge.Width - fadeW * 2);
                    Color midBg = new Color(18, 15, 11, 165) * alpha;
                    Color edgeBg = new Color(18, 15, 11, 0);
                    UiDrawHelper.DrawHorizontalGradient(sb, new Rectangle(badge.X, badge.Y, fadeW, badge.Height), edgeBg, midBg, 8);
                    UiDrawHelper.DrawHorizontalGradient(sb, new Rectangle(badge.Right - fadeW, badge.Y, fadeW, badge.Height), midBg, edgeBg, 8);
                    if (midW > 0)
                        sb.Draw(pixel, new Rectangle(badge.X + fadeW, badge.Y, midW, badge.Height), midBg);

                    Color lineCol = new Color(196, 158, 90, 88) * alpha;
                    sb.Draw(pixel, new Rectangle(badge.X + 24, badge.Bottom - 1, Math.Max(1, badge.Width - 48), 1), lineCol);
                }

                OrnateDraw.TextCentered(sb, info, badge, 12.5f, new Color(236, 214, 162), alpha);
            }

            // Draw all action buttons with distinct visual hierarchy
            for (int i = 0; i < _entries.Count; i++)
            {
                DrawEntry(sb, pixel, i, alpha);
            }

            // Quiet bottom hint line
            int hintY = frame.Height - BottomHintHeight - 8;
            string hint = Busy ? BusyFooter : Footer;
            if (!string.IsNullOrEmpty(hint))
            {
                OrnateDraw.TextCentered(sb, hint, At(PadX, hintY, InnerWidth, BottomHintHeight), 11f,
                    new Color(166, 156, 138), alpha * 0.9f);
            }
        }

        private void DrawEntry(SpriteBatch sb, Texture2D pixel, int index, float alpha)
        {
            OrnateMenuEntry entry = _entries[index];
            int id = FirstHitId + index;
            bool hover = !Busy && Clicks.IsHover(id);
            bool pressed = !Busy && Clicks.IsPressed(id);
            float a = (Busy ? 0.55f : 1f) * alpha;

            Rectangle rect = EntryBounds(index);
            if (pressed)
                rect.Y += 1;

            switch (entry.Slot)
            {
                case OrnateMenuSlot.Primary:
                    DrawPrimaryHeroButton(sb, pixel, rect, entry, hover, pressed, a);
                    break;
                case OrnateMenuSlot.FooterUtility:
                case OrnateMenuSlot.FooterDanger:
                    DrawFooterPill(sb, pixel, rect, entry, hover, pressed, a);
                    break;
                default:
                    DrawGridTile(sb, pixel, rect, entry, hover, pressed, a);
                    break;
            }
        }

        private static void DrawPrimaryHeroButton(SpriteBatch sb, Texture2D pixel, Rectangle rect,
            OrnateMenuEntry entry, bool hover, bool pressed, float a)
        {
            if (pixel != null)
            {
                // Soft drop shadow
                sb.Draw(pixel, new Rectangle(rect.X + 2, rect.Y + 3, rect.Width, rect.Height), Color.Black * (0.45f * a));

                // Royal crimson-bronze obsidian fill
                Color top = pressed
                    ? new Color(76, 30, 20, 242)
                    : (hover ? new Color(128, 50, 30, 246) : new Color(98, 38, 24, 240));
                Color bot = pressed
                    ? new Color(46, 16, 12, 246)
                    : (hover ? new Color(72, 26, 16, 248) : new Color(54, 19, 13, 244));
                UiDrawHelper.DrawVerticalGradient(sb, rect, top * a, bot * a, 12);

                // Subtle top inner sheen
                sb.Draw(pixel, new Rectangle(rect.X + 2, rect.Y + 1, rect.Width - 4, 1), new Color(255, 220, 148, hover ? 145 : 95) * a);

                // Double antique-gold frame
                Color outerBorder = (hover ? new Color(246, 206, 122) : new Color(204, 164, 92)) * a;
                UiDrawHelper.DrawBorder(sb, rect, outerBorder, 1);
                var innerFrame = new Rectangle(rect.X + 3, rect.Y + 3, rect.Width - 6, rect.Height - 6);
                UiDrawHelper.DrawBorder(sb, innerFrame, new Color(156, 118, 60, 120) * a, 1);

                // Corner gold rivets
                DrawCornerRivets(sb, pixel, rect, outerBorder);
            }

            // Centered icon + label pair
            const int iconSize = 24;
            int centerX = rect.Center.X;
            var iconRect = new Rectangle(centerX - 56, rect.Center.Y - iconSize / 2, iconSize, iconSize);
            OrnateDraw.Icon(sb, entry.Icon, iconRect, a);

            Color txt = hover ? Color.White : new Color(255, 236, 186);
            OrnateDraw.TextLeft(sb, entry.Label, new Rectangle(iconRect.Right + 8, rect.Y, rect.Right - iconRect.Right - 16, rect.Height),
                16.5f, txt, a, bold: true);
        }

        private static void DrawGridTile(SpriteBatch sb, Texture2D pixel, Rectangle rect,
            OrnateMenuEntry entry, bool hover, bool pressed, float a)
        {
            if (pixel != null)
            {
                sb.Draw(pixel, new Rectangle(rect.X + 2, rect.Y + 2, rect.Width, rect.Height), Color.Black * (0.36f * a));

                Color top = pressed
                    ? new Color(18, 16, 14, 236)
                    : (hover ? new Color(42, 34, 24, 238) : new Color(25, 21, 17, 228));
                Color bot = pressed
                    ? new Color(12, 10, 9, 242)
                    : (hover ? new Color(24, 19, 14, 244) : new Color(14, 12, 10, 238));
                UiDrawHelper.DrawVerticalGradient(sb, rect, top * a, bot * a, 10);

                Color border = (hover ? new Color(224, 186, 108, 225) : new Color(138, 108, 62, 155)) * a;
                UiDrawHelper.DrawBorder(sb, rect, border, 1);

                // Delicate top highlight edge
                sb.Draw(pixel, new Rectangle(rect.X + 2, rect.Y + 1, rect.Width - 4, 1),
                    new Color(236, 200, 124, hover ? 105 : 48) * a);

                // Left accent bar on hover
                if (hover)
                    sb.Draw(pixel, new Rectangle(rect.X + 1, rect.Y + 6, 2, Math.Max(1, rect.Height - 12)), new Color(242, 200, 108) * a);
            }

            // Left recessed icon socket
            const int socketSize = 38;
            var socket = new Rectangle(rect.X + 12, rect.Center.Y - socketSize / 2, socketSize, socketSize);
            if (pixel != null)
            {
                sb.Draw(pixel, socket, new Color(9, 8, 7, 220) * a);
                UiDrawHelper.DrawBorder(sb, socket, (hover ? new Color(208, 168, 94, 195) : new Color(124, 96, 54, 145)) * a, 1);
            }
            var icoRect = new Rectangle(socket.X + 4, socket.Y + 4, socket.Width - 8, socket.Height - 8);
            OrnateDraw.Icon(sb, entry.Icon, icoRect, a);

            // Title + subtle subtitle on the right
            int textX = socket.Right + 11;
            int textW = Math.Max(40, rect.Right - textX - 10);
            Color titleColor = hover ? Color.White : new Color(244, 224, 174);
            if (!string.IsNullOrEmpty(entry.Subtitle))
            {
                OrnateDraw.TextLeft(sb, entry.Label, new Rectangle(textX, rect.Y + 10, textW, 22), 14.5f, titleColor, a, bold: true);
                OrnateDraw.TextLeft(sb, entry.Subtitle, new Rectangle(textX, rect.Y + 34, textW, 18), 10.5f,
                    (hover ? new Color(208, 196, 170) : new Color(156, 146, 128)), a);
            }
            else
            {
                OrnateDraw.TextLeft(sb, entry.Label, new Rectangle(textX, rect.Y, textW, rect.Height), 15f, titleColor, a, bold: true);
            }
        }

        private static void DrawFooterPill(SpriteBatch sb, Texture2D pixel, Rectangle rect,
            OrnateMenuEntry entry, bool hover, bool pressed, float a)
        {
            bool danger = entry.Danger || entry.Slot == OrnateMenuSlot.FooterDanger;

            if (pixel != null)
            {
                Color top, bot, border;
                if (danger)
                {
                    top = pressed ? new Color(52, 16, 16, 224) : (hover ? new Color(92, 26, 24, 232) : new Color(52, 18, 18, 210));
                    bot = pressed ? new Color(34, 10, 10, 232) : (hover ? new Color(58, 14, 14, 236) : new Color(32, 11, 11, 220));
                    border = (hover ? new Color(232, 106, 92, 220) : new Color(162, 68, 60, 155)) * a;
                }
                else
                {
                    top = pressed ? new Color(18, 19, 22, 220) : (hover ? new Color(36, 34, 30, 228) : new Color(22, 20, 18, 206));
                    bot = pressed ? new Color(12, 12, 14, 228) : (hover ? new Color(22, 20, 18, 234) : new Color(14, 13, 12, 218));
                    border = (hover ? new Color(196, 164, 100, 195) : new Color(112, 92, 58, 130)) * a;
                }

                UiDrawHelper.DrawVerticalGradient(sb, rect, top * a, bot * a, 8);
                UiDrawHelper.DrawBorder(sb, rect, border, 1);
            }

            Color textCol = danger
                ? (hover ? new Color(255, 196, 186) : new Color(230, 132, 120))
                : (hover ? Color.White : new Color(206, 194, 168));

            const int iconSize = 18;
            var iconRect = new Rectangle(rect.X + 14, rect.Center.Y - iconSize / 2, iconSize, iconSize);
            OrnateDraw.Icon(sb, entry.Icon, iconRect, a * 0.92f);

            OrnateDraw.TextCentered(sb, entry.Label,
                new Rectangle(iconRect.Right + 2, rect.Y, Math.Max(40, rect.Right - iconRect.Right - 14), rect.Height),
                12.5f, textCol, a, bold: danger);
        }

        private static void DrawCornerRivets(SpriteBatch sb, Texture2D pixel, Rectangle rect, Color color)
        {
            const int s = 3;
            sb.Draw(pixel, new Rectangle(rect.X + 2, rect.Y + 2, s, s), color);
            sb.Draw(pixel, new Rectangle(rect.Right - 2 - s, rect.Y + 2, s, s), color);
            sb.Draw(pixel, new Rectangle(rect.X + 2, rect.Bottom - 2 - s, s, s), color);
            sb.Draw(pixel, new Rectangle(rect.Right - 2 - s, rect.Bottom - 2 - s, s, s), color);
        }
    }
}
