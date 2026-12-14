using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Client.Main.Controllers;
using Client.Main.Controls.UI.Common;
using Client.Main.Controls.UI.Game.Common;
using Client.Main.Controls.UI.Ornate;
using Client.Main.Core.Client;
using Client.Main.Core.Models;
using Client.Main.Models;
using Client.Main.Objects.Player;
using Client.Main.Scenes;
using Microsoft.Extensions.Logging;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace Client.Main.Controls.UI.Game.Party
{
    /// <summary>
    /// Compact top-left collapsible dark-obsidian & brushed-gold Party HUD panel.
    /// Collapse toggle sits on the far left beside the party count; "退队" sits on the far right
    /// with generous separation to prevent accidental clicks on mobile.
    /// </summary>
    public class PartyPanelControl : UIControl
    {
        private const int HeaderHeight = 25;
        private const int BodyPadX = 5;
        private const int BodyPadTop = 4;
        private const int BodyPadBottom = 5;
        private const int RowGap = 3;
        private const int DefaultTopMargin = 78;
        private const int ChatLogClearance = 12;
        private const double ServerRefreshIntervalSeconds = 5.0;
        private const double OfflineProbeIntervalSeconds = 0.5;

        private static readonly Color PanelBg = new(10, 14, 22);
        private static readonly Color HeaderTop = new(24, 30, 44);
        private static readonly Color HeaderBottom = new(13, 17, 26);
        private static readonly Color GoldBorder = new(188, 150, 78);
        private static readonly Color GoldAccent = new(238, 198, 102);
        private static readonly Color GoldTitle = new(248, 226, 164);

        private PartyManager _partyManager;
        private readonly ILogger<PartyPanelControl> _logger;
        private CharacterState _characterState;

        private readonly List<PartyMemberControl> _memberControls = new(5);
        private double _timeSinceServerRefresh;
        private double _timeSinceOfflineProbe;
        private int _contentHeight;
        private int _contentWidth;
        private int _memberCount;
        private byte? _selfPartyIndex;
        private bool _collapsed;

        private Rectangle _togglePillRect;
        private Rectangle _leavePillRect;
        private bool _hoverLeave;
        private bool _hoverToggle;
        private bool _pressedLeave;
        private bool _pressedToggle;

        public int MobileBottomY => Visible && _contentHeight > 0 ? Margin.Top + _contentHeight : 0;

        private bool IsSeason6 => UiThemeManager.CurrentId == UiThemeId.Season6;
        private static bool IsMobile => OperatingSystem.IsAndroid() || OperatingSystem.IsIOS();
        private int TargetPanelWidth => IsMobile ? 196 : 186;

        public PartyPanelControl()
        {
            _logger = MuGame.AppLoggerFactory.CreateLogger<PartyPanelControl>();
            Align = ControlAlign.Top | ControlAlign.Left;
            Margin = new Margin { Top = DefaultTopMargin, Left = 14 };
            AutoViewSize = false;
            Interactive = true;
            Visible = false;
            BackgroundColor = Color.Transparent;
            BorderColor = Color.Transparent;
            BorderThickness = 0;
            ApplyThemeLayout();
        }

        protected override void OnThemeChanged(UiThemeChangedEventArgs e)
        {
            base.OnThemeChanged(e);
            ReflowMembers();
            ApplyThemeLayout();
        }

        protected override void OnScreenSizeChanged()
        {
            base.OnScreenSizeChanged();
            ApplyThemeLayout();
        }

        private void ApplyThemeLayout()
        {
            int left = UiScaler.SafeInsetLeft + (IsMobile ? 16 : (IsSeason6 ? 16 : 14));
            int top = DefaultTopMargin;

            if (IsMobile)
            {
                int topBarBottom = Math.Max(74, Client.Main.Controls.UI.Game.Map.CurrentLocationControl.MobileTopBarBottomY);
                int baseTop = topBarBottom + 8;
                int petBottom = Client.Main.Controls.UI.Game.Hud.ModernBottomHud.MobileCompanionBottomY;
                top = petBottom > 0 ? Math.Max(baseTop, petBottom + 6) : baseTop;
            }
            else
            {
                var chatLog = (Scene as GameScene)?.ChatLog;
                if (chatLog != null && chatLog.Visible && chatLog.Y < 220)
                {
                    int chatHeight = Math.Max(chatLog.ViewSize.Y, chatLog.ControlSize.Y);
                    if (chatHeight <= 0)
                        chatHeight = 96;

                    top = Math.Max(DefaultTopMargin, chatLog.Y + chatHeight + ChatLogClearance);
                }
            }

            if (Margin.Top != top || Margin.Left != left)
            {
                Margin = new Margin { Top = top, Left = left };
            }
        }

        private void ReflowMembers()
        {
            int panelW = TargetPanelWidth;
            int rowW = panelW - BodyPadX * 2;
            int currentY = HeaderHeight + BodyPadTop;

            for (int i = 0; i < _memberControls.Count; i++)
            {
                var row = _memberControls[i];
                row.Visible = !_collapsed;
                row.Interactive = !_collapsed;
                row.X = BodyPadX;
                row.Y = currentY;
                row.SetRowWidth(rowW);
                currentY += PartyMemberControl.RowHeight + RowGap;
            }

            _contentWidth = panelW;
            if (_memberControls.Count == 0)
            {
                _contentHeight = 0;
            }
            else if (_collapsed)
            {
                _contentHeight = HeaderHeight;
            }
            else
            {
                _contentHeight = currentY - RowGap + BodyPadBottom;
            }

            if (_contentWidth > 0 && _contentHeight > 0)
            {
                ViewSize = new Point(_contentWidth, _contentHeight);
                ControlSize = ViewSize;
            }
        }

        public override async Task Load()
        {
            _partyManager = MuGame.Network.GetPartyManager();
            _characterState = MuGame.Network.GetCharacterState();

            if (_partyManager != null)
            {
                _partyManager.PartyUpdated += OnPartyUpdated;
            }
            await base.Load();

            // Hydrate immediately in case the server's PartyAutoRejoin 0x42 packet arrived
            // before GameScene finished constructing and loading PartyPanelControl.
            OnPartyUpdated();
            ApplyThemeLayout();

            // Proactively sync once with the server upon entering the world so reconnected
            // party state is never missed even if 0x42 raced with scene transition.
            var characterService = MuGame.Network?.GetCharacterService();
            if (characterService != null)
            {
                _ = characterService.RequestPartyListAsync();
            }
        }

        private void OnPartyUpdated()
        {
            var members = _partyManager?.GetPartyMembers();
            if (members == null || members.Count <= 1)
            {
                ClearMemberControls();
                _memberCount = 0;
                _selfPartyIndex = null;
                _contentHeight = 0;
                _contentWidth = 0;
                Visible = false;
                return;
            }

            Visible = true;
            _memberCount = members.Count;

            _selfPartyIndex = null;
            foreach (var member in members)
            {
                if (IsCurrentPlayer(member))
                {
                    _selfPartyIndex = member.Index;
                    break;
                }
            }

            if (!_selfPartyIndex.HasValue && !string.IsNullOrEmpty(_characterState?.Name))
            {
                // Ignore stale party list belonging to a previously logged-in character.
                ClearMemberControls();
                _memberCount = 0;
                _contentHeight = 0;
                _contentWidth = 0;
                Visible = false;
                return;
            }

            bool localIsLeader = _selfPartyIndex.HasValue && _selfPartyIndex.Value == 0;
            int rowW = TargetPanelWidth - BodyPadX * 2;

            while (_memberControls.Count > members.Count)
            {
                int last = _memberControls.Count - 1;
                var ctrl = _memberControls[last];
                _memberControls.RemoveAt(last);
                Controls.Remove(ctrl);
                ctrl.Dispose();
            }

            while (_memberControls.Count < members.Count)
            {
                var ctrl = new PartyMemberControl(rowW);
                _memberControls.Add(ctrl);
                Controls.Add(ctrl);
                _ = ctrl.Initialize();
            }

            int idx = 0;
            foreach (var member in members)
            {
                bool isSelf = IsCurrentPlayer(member);
                bool isOffline = !isSelf && DetectMemberOffline(member);
                _memberControls[idx].UpdateData(member, isSelf, isOffline, canKick: localIsLeader && !isSelf);
                idx++;
            }

            ReflowMembers();
            ApplyThemeLayout();
        }

        private void ClearMemberControls()
        {
            for (int i = 0; i < _memberControls.Count; i++)
            {
                var ctrl = _memberControls[i];
                Controls.Remove(ctrl);
                ctrl.Dispose();
            }
            _memberControls.Clear();
        }

        private bool IsCurrentPlayer(PartyMemberInfo member)
        {
            if (_characterState == null || member == null)
                return false;

            if (!string.IsNullOrEmpty(member.Name) && !string.IsNullOrEmpty(_characterState.Name))
            {
                return string.Equals(member.Name, _characterState.Name, StringComparison.OrdinalIgnoreCase);
            }

            if (member.Id != 0 && _characterState.Id != 0)
            {
                return member.Id == _characterState.Id;
            }

            return false;
        }

        private bool DetectMemberOffline(PartyMemberInfo member)
        {
            if (member == null)
                return false;

            ushort memberMaskedId = (ushort)(member.Id & 0x7FFF);

            if (Scene is GameScene gs && gs.World != null)
            {
                var objs = gs.World.Objects;
                for (int i = 0; i < objs.Count; i++)
                {
                    if (objs[i] is not PlayerObject po || po.IsMainWalker)
                        continue;

                    bool nameMatch = !string.IsNullOrWhiteSpace(member.Name)
                        && !string.IsNullOrWhiteSpace(po.Name)
                        && string.Equals(po.Name, member.Name, StringComparison.OrdinalIgnoreCase);
                    bool idMatch = memberMaskedId != 0 && (ushort)(po.NetworkId & 0x7FFF) == memberMaskedId;

                    if (nameMatch || idMatch)
                        return po.IsOfflineLeveling;
                }
            }

            var scope = MuGame.Network?.GetScopeManager();
            if (scope != null)
            {
                foreach (var obj in scope.GetScopeItems(ScopeObjectType.Player))
                {
                    if (obj is not PlayerScopeObject p)
                        continue;

                    bool nameMatch = !string.IsNullOrWhiteSpace(member.Name)
                        && !string.IsNullOrWhiteSpace(p.Name)
                        && string.Equals(p.Name, member.Name, StringComparison.OrdinalIgnoreCase);
                    bool idMatch = memberMaskedId != 0 && (ushort)(p.Id & 0x7FFF) == memberMaskedId;

                    if (nameMatch || idMatch)
                        return p.IsOfflineLeveling;
                }
            }

            return false;
        }

        private void RefreshMemberOfflineStates()
        {
            for (int i = 0; i < _memberControls.Count; i++)
            {
                var row = _memberControls[i];
                if (row.MemberInfo == null || row.IsCurrentPlayer)
                    continue;
                row.UpdateOfflineState(DetectMemberOffline(row.MemberInfo));
            }
        }

        private void UpdateHeaderButtons()
        {
            Rectangle rect = DisplayRectangle;
            const int btnH = 17;
            int btnY = rect.Y + (HeaderHeight - btnH) / 2;

            // Left: collapse toggle pill; Right: "退队" pill — cleanly separated across the full header width
            _togglePillRect = new Rectangle(rect.X + 5, btnY, 19, btnH);
            const int leaveW = 34;
            _leavePillRect = _selfPartyIndex.HasValue
                ? new Rectangle(rect.Right - 5 - leaveW, btnY, leaveW, btnH)
                : Rectangle.Empty;

            // Generous safe zone before "退队" so tapping the middle/left header collapses without risking leaving
            int safeToggleRight = _leavePillRect.IsEmpty ? rect.Right : (_leavePillRect.X - 10);
            Rectangle toggleZone = new(rect.X, rect.Y, Math.Max(24, safeToggleRight - rect.X), HeaderHeight);

            var mouse = MuGame.Instance.UiMouseState;
            var prev = MuGame.Instance.PrevUiMouseState;
            Point pos = mouse.Position;
            bool down = mouse.LeftButton == ButtonState.Pressed;
            bool prevDown = prev.LeftButton == ButtonState.Pressed;

            bool inLeave = !_leavePillRect.IsEmpty && _leavePillRect.Contains(pos);
            bool inToggle = !inLeave && toggleZone.Contains(pos);

            _hoverLeave = inLeave;
            _hoverToggle = inToggle;

            if (down && !prevDown)
            {
                _pressedLeave = inLeave;
                _pressedToggle = inToggle;
            }
            else if (!down && prevDown)
            {
                if (_pressedLeave && inLeave && _selfPartyIndex.HasValue)
                {
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    var cs = MuGame.Network?.GetCharacterService();
                    _ = cs?.SendPartyKickRequestAsync(_selfPartyIndex.Value);
                }
                else if (_pressedToggle && inToggle)
                {
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    _collapsed = !_collapsed;
                    ReflowMembers();
                    ApplyThemeLayout();
                }

                _pressedLeave = false;
                _pressedToggle = false;
            }
            else if (!down)
            {
                _pressedLeave = false;
                _pressedToggle = false;
            }
        }

        public override void Update(GameTime gameTime)
        {
            if (Visible)
            {
                ApplyThemeLayout();
                UpdateHeaderButtons();
            }
            else
            {
                _hoverLeave = _hoverToggle = _pressedLeave = _pressedToggle = false;
            }

            base.Update(gameTime);

            if (!Visible)
            {
                _timeSinceServerRefresh = 0;
                _timeSinceOfflineProbe = 0;
                return;
            }

            double dt = gameTime.ElapsedGameTime.TotalSeconds;
            _timeSinceOfflineProbe += dt;
            if (_timeSinceOfflineProbe >= OfflineProbeIntervalSeconds)
            {
                _timeSinceOfflineProbe = 0;
                RefreshMemberOfflineStates();
            }

            _timeSinceServerRefresh += dt;
            if (_timeSinceServerRefresh >= ServerRefreshIntervalSeconds)
            {
                _timeSinceServerRefresh = 0;
                _logger.LogTrace("PartyPanel timer elapsed. Requesting party list update.");

                var characterService = MuGame.Network?.GetCharacterService();
                if (characterService != null)
                {
                    _ = characterService.RequestPartyListAsync();
                }
            }
        }

        public override void Draw(GameTime gameTime)
        {
            if (!Visible || Status != GameControlStatus.Ready || _contentHeight <= 0)
                return;

            var sb = GraphicsManager.Instance.Sprite;
            var pixel = GraphicsManager.Instance.Pixel;
            if (sb == null || pixel == null)
                return;

            Rectangle rect = DisplayRectangle;

            // 1. Sleek dark obsidian backdrop + brushed-gold rim + fine corner accents
            sb.Draw(pixel, new Rectangle(rect.X + 2, rect.Y + 2, rect.Width, rect.Height), Color.Black * (0.45f * Alpha));
            sb.Draw(pixel, rect, PanelBg * (0.90f * Alpha));

            // 2. Compact header bar gradient
            Rectangle headerRect = new(rect.X + 1, rect.Y + 1, Math.Max(1, rect.Width - 2), HeaderHeight - 1);
            UiDrawHelper.DrawVerticalGradient(sb, headerRect, HeaderTop * (0.96f * Alpha), HeaderBottom * (0.96f * Alpha), maxSteps: 8);
            sb.Draw(pixel, new Rectangle(headerRect.X + 2, headerRect.Y, Math.Max(1, headerRect.Width - 4), 1), new Color(255, 224, 148) * (0.25f * Alpha));

            if (!_collapsed)
            {
                sb.Draw(pixel, new Rectangle(rect.X + 4, rect.Y + HeaderHeight, Math.Max(1, rect.Width - 8), 1), GoldBorder * (0.48f * Alpha));
            }

            UiDrawHelper.DrawBorder(sb, rect, GoldBorder * (0.85f * Alpha), 1);
            UiDrawHelper.DrawCornerAccents(sb, rect, GoldAccent * (0.92f * Alpha), size: 5, thickness: 1);

            // 3. Far-left gold-rimmed collapse/expand toggle pill
            if (!_togglePillRect.IsEmpty)
            {
                Color toggleBg = _pressedToggle
                    ? new Color(46, 54, 72)
                    : (_hoverToggle ? new Color(36, 44, 62) : new Color(22, 28, 42));
                Color toggleBorder = _hoverToggle ? GoldAccent : new Color(142, 114, 62);
                sb.Draw(pixel, _togglePillRect, toggleBg * (0.94f * Alpha));
                UiDrawHelper.DrawBorder(sb, _togglePillRect, toggleBorder * (0.86f * Alpha), 1);
                DrawToggleChevron(sb, pixel, _togglePillRect, collapsed: _collapsed, GoldTitle * Alpha);
            }

            // 4. Title next to collapse button ("队伍 X/5")
            string title = Localization.Loc.IsChinese
                ? $"队伍 {_memberCount}/5"
                : $"Party {_memberCount}/5";
            int titleLeft = _togglePillRect.Right + 6;
            int titleW = Math.Max(40, (_leavePillRect.IsEmpty ? rect.Right - 6 : _leavePillRect.X - 8) - titleLeft);
            Rectangle titleArea = new(titleLeft, rect.Y + 1, titleW, HeaderHeight - 2);
            OrnateDraw.TextLeft(sb, title, titleArea, 11.0f, GoldTitle, Alpha, bold: true);

            // 5. Far-right crimson-rimmed "退队" pill (generously separated from collapse toggle)
            if (!_leavePillRect.IsEmpty)
            {
                Color leaveBg = _pressedLeave
                    ? new Color(118, 28, 34)
                    : (_hoverLeave ? new Color(92, 26, 32) : new Color(56, 20, 26));
                Color leaveBorder = _hoverLeave ? new Color(224, 96, 96) : new Color(168, 72, 76);
                sb.Draw(pixel, _leavePillRect, leaveBg * (0.94f * Alpha));
                UiDrawHelper.DrawBorder(sb, _leavePillRect, leaveBorder * (0.86f * Alpha), 1);
                string leaveText = Localization.Loc.IsChinese ? "退队" : "Leave";
                OrnateDraw.TextCentered(sb, leaveText, _leavePillRect, 9.8f, new Color(252, 224, 224), Alpha, bold: true);
            }

            base.Draw(gameTime);
        }

        private static void DrawToggleChevron(SpriteBatch sb, Texture2D pixel, Rectangle pill, bool collapsed, Color color)
        {
            int cx = pill.X + pill.Width / 2;
            int cy = pill.Y + pill.Height / 2;

            if (collapsed)
            {
                for (int dx = -2; dx <= 2; dx++)
                {
                    int halfH = 2 - dx;
                    sb.Draw(pixel, new Rectangle(cx + dx, cy - halfH, 1, halfH * 2 + 1), color);
                }
            }
            else
            {
                for (int dy = -2; dy <= 2; dy++)
                {
                    int halfW = 2 - dy;
                    sb.Draw(pixel, new Rectangle(cx - halfW, cy + dy, halfW * 2 + 1, 1), color);
                }
            }
        }

        public override void Dispose()
        {
            if (_partyManager != null)
            {
                _partyManager.PartyUpdated -= OnPartyUpdated;
            }
            ClearMemberControls();
            base.Dispose();
        }
    }
}
