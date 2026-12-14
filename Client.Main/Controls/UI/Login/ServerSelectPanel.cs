#nullable enable
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Client.Main.Controllers;
using Client.Main.Controls.UI.Common;
using Client.Main.Controls.UI.Game.Common;
using Client.Main.Controls.UI.Ornate;
using Client.Main.Core.Models;
using Client.Main.Graphics;
using Client.Main.Models;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace Client.Main.Controls.UI.Login
{
    /// <summary>
    /// Enlarged gothic dark-gold dual-pane server selection panel (Plan 2):
    /// Left column = Partition groups (公网服 / 活动区), Right column = Wide interactive channel cards
    /// with status gem, load tag, 10-segment load gauge, and gold Enter pill.
    /// </summary>
    public sealed class ServerSelectPanel : UIControl
    {
        private const int PanelWidth = 640;
        private const int MinPanelHeight = 330;
        private const int MaxPanelHeight = 468;
        private const int SidePad = 20;
        private const int HeaderBottomY = 62;
        private const int BottomPad = 20;
        private const int LeftColW = 168;
        private const int ColGap = 14;
        private const int GroupBtnH = 52;
        private const int GroupBtnGap = 12;
        private const int ChannelRowH = 62;
        private const int ChannelRowGap = 10;
        private const int RightFooterH = 26;

        private readonly List<ServerInfo> _servers = new();
        private int _activeGroupIndex; // 0 = 公网服, 1 = 活动区
        private int _hoveredGroupIndex = -1;
        private int _pressedGroupIndex = -1;
        private int _hoveredChannelIndex = -1;
        private int _pressedChannelIndex = -1;
        private ButtonState _prevLeftButton = ButtonState.Released;

        public event EventHandler<ServerSelectEventArgs>? ServerSelected;

        public int ServerCount => _servers.Count;

        public ServerSelectPanel()
        {
            AutoViewSize = false;
            Interactive = true;
            Align = ControlAlign.HorizontalCenter | ControlAlign.VerticalCenter;
            Visible = false;
            UpdatePanelDimensions();
        }

        public override async Task Load()
        {
            await base.Load();
            await S6ClassicFrame.EnsureLoadedAsync();
        }

        public void SetServers(IReadOnlyList<ServerInfo>? servers)
        {
            _servers.Clear();
            if (servers != null)
            {
                for (int i = 0; i < servers.Count; i++)
                {
                    if (servers[i] != null)
                        _servers.Add(servers[i]);
                }
            }

            UpdatePanelDimensions();
        }

        public void ClearServers()
        {
            _servers.Clear();
            _hoveredChannelIndex = -1;
            _pressedChannelIndex = -1;
            UpdatePanelDimensions();
        }

        public void RefreshLayout() => UpdatePanelDimensions();

        private void UpdatePanelDimensions()
        {
            int visibleChannels = Math.Clamp(_servers.Count, 2, 5);
            int rightContentH = 12 + visibleChannels * ChannelRowH + Math.Max(0, visibleChannels - 1) * ChannelRowGap + 12 + RightFooterH;
            int panelH = Math.Clamp(HeaderBottomY + rightContentH + BottomPad, MinPanelHeight, MaxPanelHeight);
            ViewSize = new Point(PanelWidth, panelH);
            ControlSize = ViewSize;
            MarkLayoutDirty();
        }

        private Rectangle GetLeftColumnRect(Rectangle frame) =>
            new(frame.X + SidePad, frame.Y + HeaderBottomY, LeftColW, frame.Height - HeaderBottomY - BottomPad);

        private Rectangle GetRightColumnRect(Rectangle frame)
        {
            int x = frame.X + SidePad + LeftColW + ColGap;
            return new Rectangle(x, frame.Y + HeaderBottomY, frame.Right - SidePad - x, frame.Height - HeaderBottomY - BottomPad);
        }

        private Rectangle GetGroupButtonRect(Rectangle leftCol, int idx) =>
            new(leftCol.X + 10, leftCol.Y + 12 + idx * (GroupBtnH + GroupBtnGap), leftCol.Width - 20, GroupBtnH);

        private Rectangle GetChannelRowRect(Rectangle rightCol, int idx) =>
            new(rightCol.X + 12, rightCol.Y + 12 + idx * (ChannelRowH + ChannelRowGap), rightCol.Width - 24, ChannelRowH);

        private int MaxRenderableChannels(Rectangle rightCol)
        {
            int usable = Math.Max(ChannelRowH, rightCol.Height - 24 - RightFooterH);
            return Math.Max(1, (usable + ChannelRowGap) / (ChannelRowH + ChannelRowGap));
        }

        public override void Update(GameTime gameTime)
        {
            base.Update(gameTime);

            if (Status != GameControlStatus.Ready || !Visible)
            {
                _hoveredGroupIndex = -1;
                _pressedGroupIndex = -1;
                _hoveredChannelIndex = -1;
                _pressedChannelIndex = -1;
                _prevLeftButton = ButtonState.Released;
                return;
            }

            if (S6ClassicFrame.Back == null)
                _ = S6ClassicFrame.EnsureLoadedAsync();

            var mouse = MuGame.Instance.UiMouseState;
            Point pos = mouse.Position;
            bool leftDown = mouse.LeftButton == ButtonState.Pressed;
            bool leftJustPressed = leftDown && _prevLeftButton == ButtonState.Released;
            bool leftJustReleased = !leftDown && _prevLeftButton == ButtonState.Pressed;

            Rectangle frame = DisplayRectangle;
            Rectangle leftCol = GetLeftColumnRect(frame);
            Rectangle rightCol = GetRightColumnRect(frame);

            _hoveredGroupIndex = -1;
            for (int i = 0; i < 2; i++)
            {
                if (GetGroupButtonRect(leftCol, i).Contains(pos))
                {
                    _hoveredGroupIndex = i;
                    break;
                }
            }

            _hoveredChannelIndex = -1;
            int maxRows = Math.Min(_servers.Count, MaxRenderableChannels(rightCol));
            for (int i = 0; i < maxRows; i++)
            {
                if (GetChannelRowRect(rightCol, i).Contains(pos))
                {
                    _hoveredChannelIndex = i;
                    break;
                }
            }

            if (leftJustPressed)
            {
                _pressedGroupIndex = _hoveredGroupIndex;
                _pressedChannelIndex = _hoveredChannelIndex;
            }
            else if (leftJustReleased)
            {
                if (_pressedGroupIndex >= 0 && _pressedGroupIndex == _hoveredGroupIndex)
                {
                    if (_activeGroupIndex != _pressedGroupIndex)
                    {
                        _activeGroupIndex = _pressedGroupIndex;
                        SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    }
                }
                else if (_pressedChannelIndex >= 0 && _pressedChannelIndex == _hoveredChannelIndex && _pressedChannelIndex < _servers.Count)
                {
                    var srv = _servers[_pressedChannelIndex];
                    if (srv.LoadPercentage < 100)
                    {
                        SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                        string displayName = GetChannelDisplayName(srv);
                        ServerSelected?.Invoke(this, new ServerSelectEventArgs
                        {
                            Index = (byte)srv.ServerId,
                            Name = displayName
                        });
                    }
                }

                _pressedGroupIndex = -1;
                _pressedChannelIndex = -1;
            }
            else if (!leftDown)
            {
                _pressedGroupIndex = -1;
                _pressedChannelIndex = -1;
            }

            _prevLeftButton = mouse.LeftButton;
        }

        private string GetChannelDisplayName(ServerInfo server)
        {
            bool zh = Localization.Loc.IsChinese;
            if (_activeGroupIndex == 1)
                return zh ? $"活动线 {server.ServerId + 1}" : $"Event Srv {server.ServerId + 1}";

            return zh ? $"线路 {server.ServerId + 1}" : $"Server {server.ServerId + 1}";
        }

        public override void Draw(GameTime gameTime)
        {
            if (Status != GameControlStatus.Ready || !Visible)
                return;

            var sb = GraphicsManager.Instance.Sprite;
            var pixel = GraphicsManager.Instance.Pixel;
            if (sb == null || pixel == null)
                return;

            float alpha = Alpha;
            Rectangle frame = DisplayRectangle;
            bool zh = Localization.Loc.IsChinese;
            string title = zh ? "选择大区与线路" : "Select Server";

            // Outer drop shadow + classic gothic S6 window frame
            sb.Draw(pixel, new Rectangle(frame.X + 4, frame.Y + 6, frame.Width, frame.Height), Color.Black * (0.48f * alpha));
            if (S6ClassicFrame.Back != null)
            {
                S6ClassicFrame.DrawWindowFrame(sb, frame, title, alpha, titleColor: new Color(255, 226, 146));
            }
            else
            {
                UiDrawHelper.DrawVerticalGradient(sb, frame, new Color(20, 24, 36, 236) * alpha, new Color(10, 13, 22, 244) * alpha, 10);
                UiDrawHelper.DrawBorder(sb, frame, new Color(196, 158, 82, 235) * alpha, 2);
                OrnateDraw.TextCentered(sb, title, new Rectangle(frame.X, frame.Y + 10, frame.Width, 38), 16f, new Color(255, 226, 146), alpha, bold: true);
            }

            Rectangle leftCol = GetLeftColumnRect(frame);
            Rectangle rightCol = GetRightColumnRect(frame);

            // Recessed dark-obsidian column wells
            DrawColumnWell(sb, pixel, leftCol, alpha);
            DrawColumnWell(sb, pixel, rightCol, alpha);

            // Left column: Partition tabs
            string[] groupLabels = zh ? new[] { "公网服", "活动区" } : new[] { "Public", "Events" };
            for (int i = 0; i < groupLabels.Length; i++)
            {
                Rectangle btnRect = GetGroupButtonRect(leftCol, i);
                bool selected = _activeGroupIndex == i;
                bool hovered = _hoveredGroupIndex == i;
                bool pressed = _pressedGroupIndex == i && hovered;
                DrawGroupTabButton(sb, pixel, btnRect, groupLabels[i], selected, hovered, pressed, alpha);
            }

            // Right column: Channel rows
            int maxRows = Math.Min(_servers.Count, MaxRenderableChannels(rightCol));
            if (maxRows == 0)
            {
                string loading = zh ? "正在获取服务器列表..." : "Loading server list...";
                OrnateDraw.TextCentered(sb, loading, rightCol, 14f, new Color(188, 184, 174), alpha);
            }
            else
            {
                for (int i = 0; i < maxRows; i++)
                {
                    Rectangle rowRect = GetChannelRowRect(rightCol, i);
                    bool hovered = _hoveredChannelIndex == i;
                    bool pressed = _pressedChannelIndex == i && hovered;
                    bool primaryHighlight = hovered || (_hoveredChannelIndex < 0 && i == 0);
                    DrawChannelCard(sb, pixel, rowRect, _servers[i], primaryHighlight, hovered, pressed, zh, alpha);
                }
            }

            // Subtle status footer inside right column
            Rectangle footerRect = new(rightCol.X + 14, rightCol.Bottom - RightFooterH, rightCol.Width - 28, RightFooterH - 4);
            string statusHint = _servers.Count > 0
                ? (zh ? "● 在线正常  ·  点击任意线路进入登录" : "● Online  ·  Tap a channel to login")
                : (zh ? "● 正在连接登录服务器..." : "● Connecting to Connect Server...");
            Color statusCol = _servers.Count > 0 ? new Color(166, 206, 174) : new Color(216, 194, 134);
            OrnateDraw.TextLeft(sb, statusHint, footerRect, 11.5f, statusCol, alpha * 0.9f);
        }

        private static void DrawColumnWell(SpriteBatch sb, Texture2D pixel, Rectangle rect, float alpha)
        {
            sb.Draw(pixel, rect, new Color(9, 11, 17, 188) * alpha);
            UiDrawHelper.DrawBorder(sb, rect, new Color(104, 88, 56, 170) * alpha, 1);
            if (rect.Width > 4)
                sb.Draw(pixel, new Rectangle(rect.X + 2, rect.Y + 1, rect.Width - 4, 1), new Color(212, 178, 102, 48) * alpha);
        }

        private static void DrawGroupTabButton(
            SpriteBatch sb, Texture2D pixel, Rectangle rect, string label,
            bool selected, bool hovered, bool pressed, float alpha)
        {
            if (pressed)
                rect.Y += 1;

            Color top, bot, border, textCol;
            if (selected)
            {
                top = hovered ? new Color(178, 52, 48, 248) : new Color(154, 42, 40, 245);
                bot = new Color(88, 20, 20, 248);
                border = new Color(245, 206, 120, 245);
                textCol = new Color(255, 242, 198);
            }
            else if (hovered)
            {
                top = new Color(50, 56, 76, 238);
                bot = new Color(28, 32, 46, 244);
                border = new Color(196, 162, 92, 220);
                textCol = Color.White;
            }
            else
            {
                top = new Color(32, 36, 50, 226);
                bot = new Color(18, 21, 32, 236);
                border = new Color(96, 86, 66, 185);
                textCol = new Color(196, 192, 182);
            }

            sb.Draw(pixel, new Rectangle(rect.X + 1, rect.Y + 2, rect.Width, rect.Height), Color.Black * (0.4f * alpha));
            UiDrawHelper.DrawVerticalGradient(sb, rect, top * alpha, bot * alpha, 8);
            UiDrawHelper.DrawBorder(sb, rect, border * alpha, selected ? 2 : 1);
            if (rect.Width > 6)
                sb.Draw(pixel, new Rectangle(rect.X + 3, rect.Y + 2, rect.Width - 6, 1), Color.White * ((selected ? 0.24f : 0.10f) * alpha));

            OrnateDraw.TextCentered(sb, label, rect, 14.5f, textCol, alpha, bold: selected || hovered);
        }

        private void DrawChannelCard(
            SpriteBatch sb, Texture2D pixel, Rectangle rect, ServerInfo server,
            bool highlighted, bool hovered, bool pressed, bool zh, float alpha)
        {
            if (pressed)
                rect.Y += 1;

            byte load = server.LoadPercentage;
            bool full = load >= 100;
            bool busy = load >= 60 && !full;

            Color bgTop = hovered
                ? new Color(52, 60, 82, 242)
                : highlighted
                    ? new Color(40, 46, 64, 236)
                    : new Color(24, 28, 42, 224);
            Color bgBot = hovered
                ? new Color(30, 36, 54, 246)
                : highlighted
                    ? new Color(22, 26, 40, 242)
                    : new Color(14, 17, 27, 234);
            Color borderCol = full
                ? new Color(148, 66, 66, 200)
                : hovered
                    ? new Color(252, 216, 132, 250)
                    : highlighted
                        ? new Color(216, 178, 96, 220)
                        : new Color(104, 92, 68, 185);

            sb.Draw(pixel, new Rectangle(rect.X + 1, rect.Y + 2, rect.Width, rect.Height), Color.Black * (0.42f * alpha));
            UiDrawHelper.DrawVerticalGradient(sb, rect, bgTop * alpha, bgBot * alpha, 8);
            UiDrawHelper.DrawBorder(sb, rect, borderCol * alpha, hovered || highlighted ? 2 : 1);
            if (rect.Width > 6)
                sb.Draw(pixel, new Rectangle(rect.X + 3, rect.Y + 2, rect.Width - 6, 1), Color.White * ((hovered ? 0.22f : 0.10f) * alpha));

            // Glowing status gem (left)
            Color gemColor = full
                ? new Color(236, 72, 72)
                : busy
                    ? new Color(246, 192, 64)
                    : new Color(72, 232, 134);
            int gemCx = rect.X + 20;
            int gemCy = rect.Y + rect.Height / 2;
            sb.Draw(pixel, new Rectangle(gemCx - 7, gemCy - 7, 14, 14), gemColor * (0.24f * alpha));
            sb.Draw(pixel, new Rectangle(gemCx - 4, gemCy - 4, 8, 8), gemColor * alpha);
            UiDrawHelper.DrawBorder(sb, new Rectangle(gemCx - 4, gemCy - 4, 8, 8), Color.White * (0.55f * alpha), 1);

            // Channel title
            string chName = GetChannelDisplayName(server);
            Rectangle nameRect = new(rect.X + 34, rect.Y, 96, rect.Height);
            OrnateDraw.TextLeft(sb, chName, nameRect, 15f, full ? new Color(172, 166, 160) : new Color(255, 244, 214), alpha, bold: true);

            // Status pill (流畅 / 拥挤 / 爆满)
            string tagText = full
                ? (zh ? "爆满" : "Full")
                : busy
                    ? (zh ? "拥挤" : "Busy")
                    : (zh ? "流畅" : "Good");
            Color tagBg = full
                ? new Color(136, 36, 36, 215)
                : busy
                    ? new Color(148, 98, 28, 215)
                    : new Color(36, 118, 74, 215);
            Color tagBorder = full
                ? new Color(236, 128, 122, 200)
                : busy
                    ? new Color(246, 204, 112, 200)
                    : new Color(122, 224, 164, 195);
            Rectangle tagRect = new(rect.X + 114, gemCy - 11, 46, 22);
            sb.Draw(pixel, tagRect, tagBg * alpha);
            UiDrawHelper.DrawBorder(sb, tagRect, tagBorder * alpha, 1);
            OrnateDraw.TextCentered(sb, tagText, tagRect, 11f, new Color(240, 255, 244), alpha, bold: true);

            // 10-segment metallic load gauge bar
            const int segCount = 10;
            const int segW = 8;
            const int segH = 11;
            const int segGap = 3;
            int barTotalW = segCount * segW + (segCount - 1) * segGap;
            int enterW = 62;
            int barX = rect.Right - enterW - 22 - barTotalW;
            int barY = gemCy - segH / 2;
            int filledSegs = full ? segCount : Math.Clamp((int)MathF.Ceiling(Math.Max(10, (int)load) / 10f), 1, segCount);
            for (int s = 0; s < segCount; s++)
            {
                Rectangle seg = new(barX + s * (segW + segGap), barY, segW, segH);
                if (s < filledSegs)
                {
                    Color segCol = s >= 8
                        ? new Color(236, 82, 72)
                        : s >= 6
                            ? new Color(246, 192, 64)
                            : new Color(72, 226, 132);
                    sb.Draw(pixel, seg, segCol * alpha);
                }
                else
                {
                    sb.Draw(pixel, seg, new Color(46, 52, 68, 195) * alpha);
                }
            }

            // Right brushed-gold Enter pill
            Rectangle enterRect = new(rect.Right - enterW - 12, gemCy - 15, enterW, 30);
            Color eTop = full
                ? new Color(56, 54, 58, 210)
                : hovered
                    ? new Color(214, 160, 56, 250)
                    : highlighted
                        ? new Color(176, 128, 42, 246)
                        : new Color(72, 62, 46, 226);
            Color eBot = full
                ? new Color(36, 34, 38, 220)
                : hovered
                    ? new Color(148, 100, 24, 250)
                    : highlighted
                        ? new Color(118, 78, 20, 248)
                        : new Color(44, 38, 30, 236);
            Color eBorder = full
                ? new Color(110, 106, 102, 165)
                : new Color(242, 208, 128, hovered ? 250 : 225);
            UiDrawHelper.DrawVerticalGradient(sb, enterRect, eTop * alpha, eBot * alpha, 6);
            UiDrawHelper.DrawBorder(sb, enterRect, eBorder * alpha, 1);
            string enterLabel = full ? (zh ? "爆满" : "Full") : (zh ? "进入" : "Join");
            OrnateDraw.TextCentered(sb, enterLabel, enterRect, 12f, full ? new Color(162, 158, 152) : new Color(255, 248, 226), alpha, bold: true);
        }
    }
}
