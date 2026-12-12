using System;
using System.Linq;
using System.Threading.Tasks;
using Client.Main.Controllers;
using Client.Main.Core.Client;
using Client.Main.Controls.UI.Game.Common;
using Client.Main.Models;
using Client.Main.Scenes;
using Microsoft.Extensions.Logging;
using Microsoft.Xna.Framework;

namespace Client.Main.Controls.UI.Game.Party
{
    public class PartyPanelControl : UIControl
    {
        private const int VerticalSpacing = 2;
        private const int DefaultTopMargin = 78;
        private const int ChatLogClearance = 12;
        private const double UpdateIntervalSeconds = 5.0;

        private PartyManager _partyManager;
        private readonly ILogger<PartyPanelControl> _logger;
        private CharacterState _characterState;

        private double _timeSinceLastUpdate = 0; // Timer
        private int _contentHeight;
        private int _contentWidth;

        public int MobileBottomY => Visible && _contentHeight > 0 ? Margin.Top + _contentHeight : 0;

        private bool IsSeason6 => UiThemeManager.CurrentId == UiThemeId.Season6;
        private static bool IsMobile => OperatingSystem.IsAndroid() || OperatingSystem.IsIOS();

        public PartyPanelControl()
        {
            _logger = MuGame.AppLoggerFactory.CreateLogger<PartyPanelControl>();
            Align = ControlAlign.Top | ControlAlign.Left;
            Margin = new Margin { Top = DefaultTopMargin, Left = 14 };
            Visible = false;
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
            int left = UiScaler.SafeInsetLeft + (IsMobile ? 18 : (IsSeason6 ? 16 : 14));
            int top = DefaultTopMargin;

            if (IsMobile)
            {
                // On mobile, strictly stack Top-Left below the top medallion bar -> Pet bar -> Party panel -> Chat/System log.
                int topBarBottom = Math.Max(74, Client.Main.Controls.UI.Game.Map.CurrentLocationControl.MobileTopBarBottomY);
                int baseTop = topBarBottom + 8;
                int petBottom = Client.Main.Controls.UI.Game.Hud.ModernBottomHud.MobileCompanionBottomY;
                top = petBottom > 0 ? Math.Max(baseTop, petBottom + 6) : baseTop;
            }
            else
            {
                // Desktop: place the party list cleanly below the top-left system/chat log whenever the log is docked top-left.
                var chatLog = (Scene as GameScene)?.ChatLog;
                if (chatLog != null && chatLog.Visible && chatLog.Y < 220)
                {
                    int chatHeight = Math.Max(chatLog.ViewSize.Y, chatLog.ControlSize.Y);
                    if (chatHeight <= 0)
                    {
                        chatHeight = 96;
                    }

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
            int currentY = 0;
            int maxWidth = 0;
            for (int i = 0; i < Controls.Count; i++)
            {
                if (Controls[i] is PartyMemberControl memberControl)
                {
                    memberControl.Y = currentY;
                    currentY += memberControl.ViewSize.Y + VerticalSpacing;
                    if (memberControl.ViewSize.X > maxWidth)
                        maxWidth = memberControl.ViewSize.X;
                }
            }

            _contentWidth = maxWidth;
            _contentHeight = currentY > 0 ? currentY - VerticalSpacing : 0;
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
            ApplyThemeLayout();
        }

        private void OnPartyUpdated()
        {
            _logger.LogDebug("PartyPanelControl.OnPartyUpdated fired.");
            // Clear previous controls to rebuild the list
            foreach (var control in Controls)
            {
                control.Dispose();
            }
            Controls.Clear();

            var members = _partyManager.GetPartyMembers();
            _logger.LogDebug("Party contains {Count} members.", members.Count);

            if (members.Count <= 1)
            {
                Visible = false;
                _contentHeight = 0;
                _contentWidth = 0;
                _logger.LogDebug("Party empty, hiding panel.");
                return;
            }

            Visible = true;
            _logger.LogDebug("Party not empty, showing panel.");
            int currentY = 0;
            foreach (var member in members)
            {
                var memberControl = new PartyMemberControl
                {
                    Y = currentY
                };

                bool isCurrentPlayer = IsCurrentPlayer(member);

                memberControl.UpdateData(member, isCurrentPlayer);
                Controls.Add(memberControl);
                // Initialize is needed so child controls (labels, etc.) can load their resources.
                _ = memberControl.Initialize();
                currentY += memberControl.ViewSize.Y + VerticalSpacing;
            }

            ReflowMembers();
            ApplyThemeLayout();
        }

        private bool IsCurrentPlayer(PartyMemberInfo member)
        {
            if (_characterState == null)
                return false;

            if (!string.IsNullOrEmpty(member.Name) && !string.IsNullOrEmpty(_characterState.Name))
            {
                return string.Equals(member.Name, _characterState.Name, System.StringComparison.OrdinalIgnoreCase);
            }

            if (member.Id != 0 && _characterState.Id != 0)
            {
                return member.Id == _characterState.Id;
            }

            return false;
        }

        public override void Update(GameTime gameTime)
        {
            if (Visible)
            {
                ApplyThemeLayout();
            }

            base.Update(gameTime);

            if (!Visible)
            {
                _timeSinceLastUpdate = 0;
                return;
            }

            _timeSinceLastUpdate += gameTime.ElapsedGameTime.TotalSeconds;

            if (_timeSinceLastUpdate >= UpdateIntervalSeconds)
            {
                _timeSinceLastUpdate = 0;
                _logger.LogTrace("PartyPanel timer elapsed. Requesting party list update.");

                var characterService = MuGame.Network?.GetCharacterService();
                if (characterService != null)
                {
                    _ = characterService.RequestPartyListAsync();
                }
            }
        }

        public override void Dispose()
        {
            if (_partyManager != null)
            {
                _partyManager.PartyUpdated -= OnPartyUpdated;
            }
            base.Dispose();
        }
    }
}
