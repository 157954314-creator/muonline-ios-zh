#nullable enable
using System;
using System.Threading.Tasks;
using Client.Main.Content;
using Client.Main.Controllers;
using Client.Main.Controls.UI.Common;
using Client.Main.Controls.UI.Game.Common;
using Client.Main.Controls.UI.Game.Map;
using Client.Main.Controls.UI.Ornate;
using Client.Main.Helpers;
using Client.Main.Models;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace Client.Main.Controls.UI.Game.MuHelper
{
    /// <summary>
    /// Compact MU Helper (游戏助手) icon dock placed immediately to the right of CurrentLocationControl.
    /// Uses the official MacroUI wrench (Setup) and orange play/stop sprites, and reserves its width so
    /// ActiveBuffsPanel shifts cleanly to the right without overlapping.
    /// </summary>
    public sealed class MuHelperBarControl : UIControl
    {
        private const string SetupTexturePath = "Interface/MacroUI/MacroUI_Setup.tga";
        private const string StartTexturePath = "Interface/MacroUI/MacroUI_Start.tga";
        private const string StopTexturePath = "Interface/MacroUI/MacroUI_Stop.tga";

        private readonly MuHelperController _controller;
        private readonly CurrentLocationControl _locationBar;
        private readonly Action _openSettings;
        private readonly Action? _startOffLevel;
        private readonly Action? _openXShop;
        private readonly Action? _openMarket;
        private readonly Action? _openSpots;

        private Texture2D? _setupTex;
        private Texture2D? _startTex;
        private Texture2D? _stopTex;
        private SpriteFont? _font;

        private Rectangle _spotsBtnRect;
        private Rectangle _settingsBtnRect;
        private Rectangle _toggleBtnRect;
        private Rectangle _toggleGearBadgeRect;
        private Rectangle _offLevelBtnRect;
        private Rectangle _xShopBtnRect;
        private Rectangle _marketBtnRect;
        private Rectangle _showItemsBtnRect;
        private Rectangle _showPlayerNamesBtnRect;
        private Rectangle _commandBtnRect;
        private Rectangle _chatBtnRect;
        private Rectangle _collapseBtnRect;
        private static bool _isCollapsed;
        private bool _hoverSpots;
        private bool _hoverSettings;
        private bool _hoverToggle;
        private bool _hoverToggleGear;
        private bool _hoverOffLevel;
        private bool _hoverXShop;
        private bool _hoverMarket;
        private bool _hoverShowItems;
        private bool _hoverShowPlayerNames;
        private bool _hoverCommand;
        private bool _hoverChat;
        private bool _hoverCollapse;
        private bool _pressSpots;
        private bool _pressSettings;
        private bool _pressToggle;
        private bool _pressToggleGear;
        private bool _pressOffLevel;
        private bool _pressXShop;
        private bool _pressMarket;
        private bool _pressShowItems;
        private bool _pressShowPlayerNames;
        private bool _pressCommand;
        private bool _pressChat;
        private bool _pressCollapse;
        private bool _toggleHoldActive;
        private bool _toggleLongPressFired;
        private double _toggleHoldSeconds;
        private const double ToggleLongPressThresholdSeconds = 0.38;

        private const int GapFromLocation = -1; // Seamlessly connect to CurrentLocationControl right edge
        private const int MobileTrayHeight = 66;
        private const int MobileTrayPadding = 2;
        private const int MobileMedallionSize = 56;
        private const int MobileMedallionGap = 12;
        private const int MobileGapFromLocation = 10; // 2 (loc right pad) + 10 + 2 (bar left pad) == 14px uniform gap

        private static readonly string[] OrnatePreload =
        {
            "Controls/arrow_left",
            "Emblems/settings",
            "Hud/Dark/icon_settings",
            "Emblems/friends",
            "Emblems/hud_auto",
            "Emblems/hud_stop",
            "Emblems/hud_offline",
            "Emblems/hud_xshop",
            "Emblems/hud_market",
            "Emblems/hud_items",
            "Emblems/character",
            "Emblems/hud_chat",
            "Emblems/hud_map"
        };

        public MuHelperBarControl(
            MuHelperController controller,
            CurrentLocationControl locationBar,
            Action openSettings,
            Action? startOffLevel = null,
            Action? openXShop = null,
            Action? openMarket = null,
            Action? openSpots = null)
        {
            _controller = controller;
            _locationBar = locationBar;
            _openSettings = openSettings;
            _startOffLevel = startOffLevel;
            _openXShop = openXShop;
            _openMarket = openMarket;
            _openSpots = openSpots;

            AutoViewSize = false;
            Interactive = true;
            BackgroundColor = Color.Transparent;
            BorderColor = Color.Transparent;
            BorderThickness = 0;

            SyncLayout();
        }

        public override async Task Load()
        {
            await base.Load();
            await S6ClassicFrame.EnsureLoadedAsync();
            await OrnateAssets.PreloadAsync(OrnatePreload);
            _setupTex = await TextureLoader.Instance.PrepareAndGetTexture(SetupTexturePath);
            _startTex = await TextureLoader.Instance.PrepareAndGetTexture(StartTexturePath);
            _stopTex = await TextureLoader.Instance.PrepareAndGetTexture(StopTexturePath);
        }

        public override void Update(GameTime gameTime)
        {
            SyncLayout();
            base.Update(gameTime);

            if (Status != GameControlStatus.Ready || !Visible)
            {
                _hoverSpots = _hoverSettings = _hoverToggle = _hoverToggleGear = _hoverOffLevel = _hoverXShop = _hoverMarket = _hoverShowItems = _hoverShowPlayerNames = _hoverCommand = _hoverChat = _hoverCollapse = false;
                _pressSpots = _pressSettings = _pressToggle = _pressToggleGear = _pressOffLevel = _pressXShop = _pressMarket = _pressShowItems = _pressShowPlayerNames = _pressCommand = _pressChat = _pressCollapse = false;
                _toggleHoldActive = false;
                _toggleLongPressFired = false;
                _toggleHoldSeconds = 0;
                return;
            }

            var mouse = MuGame.Instance.UiMouseState;
            var prevMouse = MuGame.Instance.PrevUiMouseState;
            Point pos = mouse.Position;

            bool mobile = OperatingSystem.IsAndroid() || OperatingSystem.IsIOS();
            int hitPad = mobile ? 4 : 0;
            Rectangle ExpandHit(Rectangle r) => r.IsEmpty
                ? Rectangle.Empty
                : new Rectangle(r.X - hitPad, r.Y - hitPad, r.Width + hitPad * 2, r.Height + hitPad * 2);

            Rectangle collapseHit = ExpandHit(_collapseBtnRect);
            Rectangle spotsHit = !_isCollapsed && _openSpots != null ? ExpandHit(_spotsBtnRect) : Rectangle.Empty;
            Rectangle settingsHit = _isCollapsed || mobile ? Rectangle.Empty : ExpandHit(_settingsBtnRect);
            Rectangle toggleGearHit = !_isCollapsed && mobile && !_toggleGearBadgeRect.IsEmpty
                ? new Rectangle(_toggleGearBadgeRect.X - 5, _toggleGearBadgeRect.Y - 5, _toggleGearBadgeRect.Width + 10, _toggleGearBadgeRect.Height + 10)
                : Rectangle.Empty;
            Rectangle toggleHit = _isCollapsed ? Rectangle.Empty : ExpandHit(_toggleBtnRect);
            Rectangle offHit = !_isCollapsed && _startOffLevel != null ? ExpandHit(_offLevelBtnRect) : Rectangle.Empty;
            Rectangle xShopHit = !_isCollapsed && _openXShop != null ? ExpandHit(_xShopBtnRect) : Rectangle.Empty;
            Rectangle marketHit = !_isCollapsed && _openMarket != null ? ExpandHit(_marketBtnRect) : Rectangle.Empty;
            Rectangle showItemsHit = _isCollapsed ? Rectangle.Empty : ExpandHit(_showItemsBtnRect);
            Rectangle showPlayerNamesHit = _isCollapsed ? Rectangle.Empty : ExpandHit(_showPlayerNamesBtnRect);
            Rectangle commandHit = _isCollapsed ? Rectangle.Empty : ExpandHit(_commandBtnRect);
            Rectangle chatHit = !_isCollapsed ? ExpandHit(_chatBtnRect) : Rectangle.Empty;

            bool isTopmostHover = IsMouseOver && (DisplayRectangle.Contains(pos) || collapseHit.Contains(pos) || spotsHit.Contains(pos) || settingsHit.Contains(pos) || toggleGearHit.Contains(pos) || toggleHit.Contains(pos) || offHit.Contains(pos) || xShopHit.Contains(pos) || marketHit.Contains(pos) || showItemsHit.Contains(pos) || showPlayerNamesHit.Contains(pos) || commandHit.Contains(pos) || chatHit.Contains(pos));
            _hoverCollapse = isTopmostHover && !collapseHit.IsEmpty && collapseHit.Contains(pos);
            _hoverSpots = isTopmostHover && !spotsHit.IsEmpty && spotsHit.Contains(pos);
            _hoverSettings = isTopmostHover && !settingsHit.IsEmpty && settingsHit.Contains(pos);
            _hoverToggleGear = isTopmostHover && !toggleGearHit.IsEmpty && toggleGearHit.Contains(pos);
            _hoverToggle = isTopmostHover && !_hoverToggleGear && !toggleHit.IsEmpty && toggleHit.Contains(pos);
            _hoverOffLevel = isTopmostHover && !offHit.IsEmpty && offHit.Contains(pos);
            _hoverXShop = isTopmostHover && !xShopHit.IsEmpty && xShopHit.Contains(pos);
            _hoverMarket = isTopmostHover && !marketHit.IsEmpty && marketHit.Contains(pos);
            _hoverShowItems = isTopmostHover && !showItemsHit.IsEmpty && showItemsHit.Contains(pos);
            _hoverShowPlayerNames = isTopmostHover && !showPlayerNamesHit.IsEmpty && showPlayerNamesHit.Contains(pos);
            _hoverCommand = isTopmostHover && !commandHit.IsEmpty && commandHit.Contains(pos);
            _hoverChat = isTopmostHover && !chatHit.IsEmpty && chatHit.Contains(pos);
            bool down = mouse.LeftButton == ButtonState.Pressed;
            bool prevDown = prevMouse.LeftButton == ButtonState.Pressed;
            _pressCollapse = _hoverCollapse && down;
            _pressSpots = _hoverSpots && down;
            _pressSettings = _hoverSettings && down;
            _pressToggleGear = _hoverToggleGear && down;
            _pressToggle = _hoverToggle && down;
            _pressOffLevel = _hoverOffLevel && down;
            _pressXShop = _hoverXShop && down;
            _pressMarket = _hoverMarket && down;
            _pressShowItems = _hoverShowItems && down;
            _pressShowPlayerNames = _hoverShowPlayerNames && down;
            _pressCommand = _hoverCommand && down;
            _pressChat = _hoverChat && down;

            // Mobile unified AFK button: short-tap toggles AFK, long-press (0.38s) or corner gear opens Helper Settings.
            if (mobile && _toggleHoldActive)
            {
                if (down)
                {
                    if (!_hoverToggle && !_hoverToggleGear)
                    {
                        _toggleHoldActive = false;
                        _toggleHoldSeconds = 0;
                    }
                    else
                    {
                        _toggleHoldSeconds += gameTime.ElapsedGameTime.TotalSeconds;
                        Scene?.SetMouseInputConsumed();
                        if (!_toggleLongPressFired && _toggleHoldSeconds >= ToggleLongPressThresholdSeconds)
                        {
                            _toggleLongPressFired = true;
                            _toggleHoldActive = false;
                            SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                            _openSettings();
                        }
                    }
                }
                else
                {
                    bool shouldToggle = !_toggleLongPressFired && (_hoverToggle || !toggleHit.IsEmpty && toggleHit.Contains(pos));
                    _toggleHoldActive = false;
                    _toggleLongPressFired = false;
                    _toggleHoldSeconds = 0;
                    if (shouldToggle)
                    {
                        SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                        _controller.Toggle();
                        Scene?.SetMouseInputConsumed();
                    }
                }
            }

            bool freshClick = isTopmostHover && down && !prevDown;

            if (freshClick)
            {
                if (_hoverCollapse)
                {
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    _isCollapsed = !_isCollapsed;
                    SyncLayout();
                    Scene?.SetMouseInputConsumed();
                }
                else if (_hoverSpots && _openSpots != null)
                {
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    _openSpots();
                    Scene?.SetMouseInputConsumed();
                }
                else if (_hoverToggleGear)
                {
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    _openSettings();
                    Scene?.SetMouseInputConsumed();
                }
                else if (_hoverSettings)
                {
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    _openSettings();
                    Scene?.SetMouseInputConsumed();
                }
                else if (_hoverToggle)
                {
                    if (mobile)
                    {
                        _toggleHoldActive = true;
                        _toggleLongPressFired = false;
                        _toggleHoldSeconds = 0;
                        Scene?.SetMouseInputConsumed();
                    }
                    else
                    {
                        SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                        _controller.Toggle();
                        Scene?.SetMouseInputConsumed();
                    }
                }
                else if (_hoverOffLevel && _startOffLevel != null)
                {
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    _startOffLevel();
                    Scene?.SetMouseInputConsumed();
                }
                else if (_hoverXShop && _openXShop != null)
                {
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    _openXShop();
                    Scene?.SetMouseInputConsumed();
                }
                else if (_hoverMarket && _openMarket != null)
                {
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    _openMarket();
                    Scene?.SetMouseInputConsumed();
                }
                else if (_hoverShowItems)
                {
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    Objects.DroppedItemObject.ShowGroundItemNames = !Objects.DroppedItemObject.ShowGroundItemNames;
                    Scene?.SetMouseInputConsumed();
                }
                else if (_hoverShowPlayerNames)
                {
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    OverheadNameplateRenderer.ShowPlayerOverheadNames = !OverheadNameplateRenderer.ShowPlayerOverheadNames;
                    Scene?.SetMouseInputConsumed();
                }
                else if (_hoverCommand)
                {
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    (Scene as Scenes.GameScene)?.CommandWindow?.Toggle();
                    Scene?.SetMouseInputConsumed();
                }
                else if (_hoverChat)
                {
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    if (Scene is Scenes.GameScene gs && gs.ChatInput != null)
                    {
                        if (gs.ChatInput.Visible) gs.ChatInput.Hide();
                        else gs.ChatInput.Show();
                    }
                    Scene?.SetMouseInputConsumed();
                }
            }
        }

        private void SyncLayout()
        {
            Rectangle loc = _locationBar.DisplayRectangle;
            bool mobile = OperatingSystem.IsAndroid() || OperatingSystem.IsIOS();
            int baseLocHeight = loc.Height > 0 ? loc.Height : (mobile ? MobileTrayHeight : 28);
            int barHeight = mobile ? MobileTrayHeight : Math.Max(30, baseLocHeight);

            int pad = mobile ? MobileTrayPadding : 3;
            int gap = mobile ? MobileMedallionGap : 4;
            int btnH = mobile ? MobileMedallionSize : Math.Max(20, barHeight - pad * 2);
            int btnYOffset = (barHeight - btnH) / 2;
            int collapseW = mobile ? (_isCollapsed ? 48 : 40) : (_isCollapsed ? 44 : 38);

            if (_isCollapsed)
            {
                int collapsedW = pad * 2 + collapseW;
                X = (loc.Width > 0 ? loc.Right : 292) + (mobile ? MobileGapFromLocation : GapFromLocation);
                Y = mobile
                    ? (loc.Y > 0 ? loc.Y - (barHeight - baseLocHeight) / 2 : 16)
                    : (loc.Y > 0 ? loc.Y - (barHeight - baseLocHeight) / 2 : 16);
                ControlSize = new Point(collapsedW, barHeight);
                ViewSize = ControlSize;

                _locationBar.ExtraRightOffset = collapsedW + (mobile ? MobileGapFromLocation + 2 : GapFromLocation);

                Rectangle collapsedRect = DisplayRectangle;
                _collapseBtnRect = new Rectangle(collapsedRect.X + pad, collapsedRect.Y + btnYOffset, collapseW, btnH);
                _spotsBtnRect = Rectangle.Empty;
                _settingsBtnRect = Rectangle.Empty;
                _toggleBtnRect = Rectangle.Empty;
                _toggleGearBadgeRect = Rectangle.Empty;
                _offLevelBtnRect = Rectangle.Empty;
                _xShopBtnRect = Rectangle.Empty;
                _marketBtnRect = Rectangle.Empty;
                _showItemsBtnRect = Rectangle.Empty;
                _showPlayerNamesBtnRect = Rectangle.Empty;
                _commandBtnRect = Rectangle.Empty;
                _chatBtnRect = Rectangle.Empty;
                return;
            }

            int spotsW = _openSpots != null ? (mobile ? MobileMedallionSize : 42) : 0;
            // On mobile, Helper Settings is merged into the AFK button (corner gear badge + long-press) to save space.
            int settingsW = mobile ? 0 : Math.Max(34, (int)MathF.Round(btnH * (18f / 13f)));
            int toggleW = mobile ? MobileMedallionSize : settingsW;
            int offW = _startOffLevel != null ? (mobile ? MobileMedallionSize : 42) : 0;
            int xShopW = _openXShop != null ? (mobile ? MobileMedallionSize : 42) : 0;
            int marketW = _openMarket != null ? (mobile ? MobileMedallionSize : 42) : 0;
            int showItemsW = mobile ? MobileMedallionSize : 42;
            int showPlayerNamesW = mobile ? MobileMedallionSize : 42;
            int commandW = mobile ? MobileMedallionSize : 42;
            int chatW = mobile ? MobileMedallionSize : 0;

            int width = pad * 2 + toggleW + gap + showItemsW + gap + showPlayerNamesW + gap + commandW + gap + collapseW;
            if (spotsW > 0) width += gap + spotsW;
            if (settingsW > 0) width += gap + settingsW;
            if (offW > 0) width += gap + offW;
            if (xShopW > 0) width += gap + xShopW;
            if (marketW > 0) width += gap + marketW;
            if (chatW > 0) width += gap + chatW;

            X = (loc.Width > 0 ? loc.Right : 292) + (mobile ? MobileGapFromLocation : GapFromLocation);
            Y = mobile
                ? (loc.Y > 0 ? loc.Y - (barHeight - baseLocHeight) / 2 : 16)
                : (loc.Y > 0 ? loc.Y - (barHeight - baseLocHeight) / 2 : 16);
            ControlSize = new Point(width, barHeight);
            ViewSize = ControlSize;

            _locationBar.ExtraRightOffset = width + (mobile ? MobileGapFromLocation + 2 : GapFromLocation);

            Rectangle rect = DisplayRectangle;
            int btnY = rect.Y + btnYOffset;
            int startX = rect.X + pad;
            if (spotsW > 0)
            {
                _spotsBtnRect = new Rectangle(startX, btnY, spotsW, btnH);
                startX = _spotsBtnRect.Right + gap;
            }
            else
            {
                _spotsBtnRect = Rectangle.Empty;
            }
            if (settingsW > 0)
            {
                _settingsBtnRect = new Rectangle(startX, btnY, settingsW, btnH);
                startX = _settingsBtnRect.Right + gap;
            }
            else
            {
                _settingsBtnRect = Rectangle.Empty;
            }
            _toggleBtnRect = new Rectangle(startX, btnY, toggleW, btnH);
            _toggleGearBadgeRect = mobile
                ? new Rectangle(_toggleBtnRect.Right - 16, _toggleBtnRect.Y - 3, 22, 22)
                : Rectangle.Empty;
            int nextX = _toggleBtnRect.Right;
            if (offW > 0)
            {
                _offLevelBtnRect = new Rectangle(nextX + gap, btnY, offW, btnH);
                nextX = _offLevelBtnRect.Right;
            }
            else
            {
                _offLevelBtnRect = Rectangle.Empty;
            }
            if (xShopW > 0)
            {
                _xShopBtnRect = new Rectangle(nextX + gap, btnY, xShopW, btnH);
                nextX = _xShopBtnRect.Right;
            }
            else
            {
                _xShopBtnRect = Rectangle.Empty;
            }
            if (marketW > 0)
            {
                _marketBtnRect = new Rectangle(nextX + gap, btnY, marketW, btnH);
                nextX = _marketBtnRect.Right;
            }
            else
            {
                _marketBtnRect = Rectangle.Empty;
            }
            _showItemsBtnRect = new Rectangle(nextX + gap, btnY, showItemsW, btnH);
            _showPlayerNamesBtnRect = new Rectangle(_showItemsBtnRect.Right + gap, btnY, showPlayerNamesW, btnH);
            _commandBtnRect = new Rectangle(_showPlayerNamesBtnRect.Right + gap, btnY, commandW, btnH);
            nextX = _commandBtnRect.Right;
            if (chatW > 0)
            {
                _chatBtnRect = new Rectangle(nextX + gap, btnY, chatW, btnH);
                nextX = _chatBtnRect.Right;
            }
            else
            {
                _chatBtnRect = Rectangle.Empty;
            }
            _collapseBtnRect = new Rectangle(nextX + gap, btnY, collapseW, btnH);
        }

        private Texture2D? EnsureButtonTexture(ref Texture2D? field, string path)
        {
            if (field != null && !field.IsDisposed)
                return field;
            field = TextureLoader.Instance.GetTexture2D(path);
            if (field == null || field.IsDisposed)
            {
                field = null;
                _ = TextureLoader.Instance.Prepare(path);
            }
            return field;
        }

        public override void Draw(GameTime gameTime)
        {
            if (Status != GameControlStatus.Ready || !Visible)
                return;

            var spriteBatch = GraphicsManager.Instance.Sprite;
            var pixel = GraphicsManager.Instance.Pixel;
            if (spriteBatch == null || pixel == null)
                return;

            var setupTex = EnsureButtonTexture(ref _setupTex, SetupTexturePath);
            var startTex = EnsureButtonTexture(ref _startTex, StartTexturePath);
            var stopTex = EnsureButtonTexture(ref _stopTex, StopTexturePath);

            SpriteBatchScope? scope = null;
            if (!SpriteBatchScope.BatchIsBegun)
            {
                scope = new SpriteBatchScope(
                    spriteBatch,
                    SpriteSortMode.Deferred,
                    BlendState.AlphaBlend,
                    SamplerState.LinearClamp,
                    transform: UiScaler.SpriteTransform);
            }

            try
            {
                Rectangle rect = DisplayRectangle;
                bool mobile = OperatingSystem.IsAndroid() || OperatingSystem.IsIOS();

                if (!mobile)
                {
                    // Desktop keeps the translucent dark-obsidian bar with delicate antique-gold hairlines;
                    // Mobile floats the circular medallions directly over the world without a dark box.
                    spriteBatch.Draw(pixel, new Rectangle(rect.X + 2, rect.Y + 2, rect.Width, rect.Height),
                        Color.Black * (0.34f * Alpha));
                    UiDrawHelper.DrawVerticalGradient(spriteBatch, rect,
                        new Color(16, 13, 10, 186) * Alpha,
                        new Color(7, 6, 5, 212) * Alpha, 8);
                    spriteBatch.Draw(pixel, new Rectangle(rect.X, rect.Y, rect.Width, 1),
                        new Color(188, 150, 84) * (0.62f * Alpha));
                    spriteBatch.Draw(pixel, new Rectangle(rect.X, rect.Bottom - 1, rect.Width, 1),
                        new Color(122, 94, 52) * (0.52f * Alpha));
                    spriteBatch.Draw(pixel, new Rectangle(rect.X, rect.Y + 1, 1, Math.Max(1, rect.Height - 2)),
                        new Color(142, 110, 62) * (0.52f * Alpha));
                    spriteBatch.Draw(pixel, new Rectangle(rect.Right - 1, rect.Y + 1, 1, Math.Max(1, rect.Height - 2)),
                        new Color(142, 110, 62) * (0.52f * Alpha));
                }

                bool running = _controller.IsRunning;

                if (_isCollapsed)
                {
                    if (mobile)
                    {
                        DrawCollapseButton(spriteBatch, pixel, _collapseBtnRect, expanded: false, running: running,
                            hover: _hoverCollapse, pressed: _pressCollapse);
                    }
                    else
                    {
                        DrawStoneButton(
                            spriteBatch, pixel, null, _collapseBtnRect,
                            Localization.Loc.IsChinese ? "展开" : "Open",
                            _hoverCollapse, _pressCollapse,
                            stoneTint: running ? new Color(172, 240, 188) : new Color(246, 218, 156),
                            rimColor: running ? new Color(102, 228, 142) : new Color(204, 166, 90),
                            textColor: running ? Color.White : new Color(255, 238, 184),
                            indicatorDot: running ? new Color(102, 242, 146) : null,
                            scaleOverride: 0.42f);

                        if (_hoverCollapse)
                        {
                            DrawTooltip(spriteBatch, pixel, Localization.Loc.IsChinese ? "展开功能栏" : "Expand toolbar", _collapseBtnRect);
                        }
                    }
                    return;
                }

                if (mobile)
                {
                    var gs = Scene as Scenes.GameScene;
                    bool showItems = Objects.DroppedItemObject.ShowGroundItemNames;
                    bool cmdOpen = gs?.CommandWindow?.Visible == true;
                    bool chatOpen = gs?.ChatInput?.Visible == true;
                    bool spotsActive = gs?.GrindingSpotWindow?.Visible == true || gs?.AutoWalk?.IsActive == true;

                    if (_openSpots != null && !_spotsBtnRect.IsEmpty)
                    {
                        DrawMedallionButton(spriteBatch, pixel, _spotsBtnRect, "hud_map",
                            Localization.Loc.IsChinese ? "挂点" : "Spot",
                            _hoverSpots, _pressSpots, active: spotsActive,
                            activeGlowColor: new Color(110, 232, 152),
                            activeLabelColor: new Color(255, 236, 168),
                            idleLabelColor: new Color(255, 228, 158));
                    }

                    DrawMedallionButton(spriteBatch, pixel, _toggleBtnRect, running ? "hud_stop" : "hud_auto",
                        running
                            ? (Localization.Loc.IsChinese ? "停止" : "Stop")
                            : (Localization.Loc.IsChinese ? "挂机" : "Auto"),
                        _hoverToggle, _pressToggle, active: running,
                        activeGlowColor: new Color(255, 214, 118),
                        activeLabelColor: new Color(255, 232, 168),
                        showIndicatorDot: false);

                    if (!_toggleGearBadgeRect.IsEmpty)
                    {
                        DrawHelperGearCornerBadge(spriteBatch, pixel, _toggleGearBadgeRect,
                            hover: _hoverToggleGear || (_toggleHoldActive && _toggleHoldSeconds >= 0.12),
                            pressed: _pressToggleGear);
                    }

                    if (_startOffLevel != null && !_offLevelBtnRect.IsEmpty)
                    {
                        DrawMedallionButton(spriteBatch, pixel, _offLevelBtnRect, "hud_offline",
                            "离线", _hoverOffLevel, _pressOffLevel, active: false,
                            idleLabelColor: new Color(224, 236, 250));
                    }

                    if (_openXShop != null && !_xShopBtnRect.IsEmpty)
                    {
                        DrawMedallionButton(spriteBatch, pixel, _xShopBtnRect, "hud_xshop",
                            "X店", _hoverXShop, _pressXShop, active: false,
                            idleLabelColor: new Color(255, 232, 168));
                    }

                    if (_openMarket != null && !_marketBtnRect.IsEmpty)
                    {
                        bool hasMail = Market.MarketClient.MailboxCount > 0;
                        DrawMedallionButton(spriteBatch, pixel, _marketBtnRect, "hud_market",
                            "交易", _hoverMarket, _pressMarket, active: hasMail,
                            activeGlowColor: new Color(255, 188, 92),
                            activeLabelColor: new Color(255, 236, 152),
                            idleLabelColor: new Color(255, 224, 150));
                    }

                    if (!_showItemsBtnRect.IsEmpty)
                    {
                        DrawMedallionButton(spriteBatch, pixel, _showItemsBtnRect, "hud_items",
                            Localization.Loc.IsChinese ? "显物" : "Item",
                            _hoverShowItems, _pressShowItems, active: showItems);
                    }

                    if (!_showPlayerNamesBtnRect.IsEmpty)
                    {
                        bool showNames = OverheadNameplateRenderer.ShowPlayerOverheadNames;
                        DrawMedallionButton(spriteBatch, pixel, _showPlayerNamesBtnRect, "character",
                            Localization.Loc.IsChinese ? "显名" : "Name",
                            _hoverShowPlayerNames, _pressShowPlayerNames, active: showNames,
                            activeGlowColor: new Color(130, 224, 255),
                            activeLabelColor: new Color(220, 248, 255));
                    }

                    if (!_commandBtnRect.IsEmpty)
                    {
                        DrawMedallionButton(spriteBatch, pixel, _commandBtnRect, "friends",
                            Localization.Loc.IsChinese ? "交互" : "Soc",
                            _hoverCommand, _pressCommand, active: cmdOpen);
                    }

                    if (!_chatBtnRect.IsEmpty)
                    {
                        DrawMedallionButton(spriteBatch, pixel, _chatBtnRect, "hud_chat",
                            Localization.Loc.IsChinese ? "聊天" : "Chat",
                            _hoverChat, _pressChat, active: chatOpen);
                    }

                    if (!_collapseBtnRect.IsEmpty)
                    {
                        DrawCollapseButton(spriteBatch, pixel, _collapseBtnRect, expanded: true, running: running,
                            hover: _hoverCollapse, pressed: _pressCollapse);
                    }
                    return;
                }

                // Desktop layout preserved cleanly
                Color neutralStone = new(218, 214, 208);
                Color neutralRim = new(124, 116, 102);
                Color neutralText = new(234, 228, 214);
                Color goldStone = new(248, 218, 154);
                Color goldRim = new(204, 166, 90);
                Color goldText = new(255, 238, 184);
                Color activeGoldStone = new(255, 232, 174);
                Color activeGoldRim = new(246, 204, 104);
                Color activeGoldText = new(255, 246, 208);
                Color activeGoldDot = new(255, 216, 108);

                if (_openSpots != null && !_spotsBtnRect.IsEmpty)
                {
                    var gs = Scene as Scenes.GameScene;
                    bool spotsActive = gs?.GrindingSpotWindow?.Visible == true || gs?.AutoWalk?.IsActive == true;
                    DrawStoneButton(
                        spriteBatch, pixel, null, _spotsBtnRect,
                        Localization.Loc.IsChinese ? "挂点" : "Spots",
                        _hoverSpots, _pressSpots,
                        stoneTint: spotsActive ? activeGoldStone : goldStone,
                        rimColor: spotsActive ? activeGoldRim : goldRim,
                        textColor: spotsActive ? activeGoldText : goldText,
                        indicatorDot: gs?.AutoWalk?.IsActive == true ? new Color(102, 242, 146) : null,
                        scaleOverride: 0.42f);
                }

                DrawSpriteButton(spriteBatch, pixel, setupTex, _settingsBtnRect, _hoverSettings, _pressSettings, new Color(75, 75, 78));
                Texture2D? playTex = running ? stopTex : startTex;
                Color fallbackColor = running ? new Color(40, 140, 75) : new Color(185, 96, 18);
                DrawSpriteButton(spriteBatch, pixel, playTex, _toggleBtnRect, _hoverToggle, _pressToggle, fallbackColor);
                if (running)
                {
                    UiDrawHelper.DrawBorder(spriteBatch, _toggleBtnRect, new Color(90, 240, 140) * 0.9f);
                }

                if (_startOffLevel != null && !_offLevelBtnRect.IsEmpty)
                {
                    DrawStoneButton(
                        spriteBatch, pixel, null, _offLevelBtnRect,
                        "离线", _hoverOffLevel, _pressOffLevel,
                        stoneTint: new Color(204, 216, 232),
                        rimColor: new Color(148, 174, 204),
                        textColor: new Color(224, 236, 248),
                        scaleOverride: 0.42f);
                }
                if (_openXShop != null && !_xShopBtnRect.IsEmpty)
                {
                    DrawStoneButton(
                        spriteBatch, pixel, null, _xShopBtnRect,
                        "X店", _hoverXShop, _pressXShop,
                        stoneTint: goldStone,
                        rimColor: goldRim,
                        textColor: goldText,
                        scaleOverride: 0.42f);
                }
                if (_openMarket != null && !_marketBtnRect.IsEmpty)
                {
                    DrawStoneButton(
                        spriteBatch, pixel, null, _marketBtnRect,
                        "交易", _hoverMarket, _pressMarket,
                        stoneTint: goldStone,
                        rimColor: goldRim,
                        textColor: goldText,
                        indicatorDot: Market.MarketClient.MailboxCount > 0 ? activeGoldDot : null,
                        scaleOverride: 0.42f);
                }
                if (!_showItemsBtnRect.IsEmpty)
                {
                    bool showItems = Objects.DroppedItemObject.ShowGroundItemNames;
                    DrawStoneButton(
                        spriteBatch, pixel, null, _showItemsBtnRect,
                        Localization.Loc.IsChinese ? "显物" : "Items",
                        _hoverShowItems, _pressShowItems,
                        stoneTint: showItems ? activeGoldStone : neutralStone,
                        rimColor: showItems ? activeGoldRim : neutralRim,
                        textColor: showItems ? activeGoldText : neutralText,
                        indicatorDot: showItems ? activeGoldDot : null,
                        scaleOverride: 0.42f);
                }

                if (!_showPlayerNamesBtnRect.IsEmpty)
                {
                    bool showNames = OverheadNameplateRenderer.ShowPlayerOverheadNames;
                    DrawStoneButton(
                        spriteBatch, pixel, null, _showPlayerNamesBtnRect,
                        Localization.Loc.IsChinese ? "显名" : "Names",
                        _hoverShowPlayerNames, _pressShowPlayerNames,
                        stoneTint: showNames ? activeGoldStone : neutralStone,
                        rimColor: showNames ? activeGoldRim : neutralRim,
                        textColor: showNames ? activeGoldText : neutralText,
                        indicatorDot: showNames ? activeGoldDot : null,
                        scaleOverride: 0.42f);
                }

                if (!_commandBtnRect.IsEmpty)
                {
                    bool cmdOpen = (Scene as Scenes.GameScene)?.CommandWindow?.Visible == true;
                    DrawStoneButton(
                        spriteBatch, pixel, null, _commandBtnRect,
                        Localization.Loc.IsChinese ? "交互" : "Social",
                        _hoverCommand, _pressCommand,
                        stoneTint: cmdOpen ? activeGoldStone : neutralStone,
                        rimColor: cmdOpen ? activeGoldRim : neutralRim,
                        textColor: cmdOpen ? activeGoldText : neutralText,
                        indicatorDot: cmdOpen ? activeGoldDot : null,
                        scaleOverride: 0.42f);
                }

                if (!_collapseBtnRect.IsEmpty)
                {
                    DrawStoneButton(
                        spriteBatch, pixel, null, _collapseBtnRect,
                        Localization.Loc.IsChinese ? "收起" : "Hide",
                        _hoverCollapse, _pressCollapse,
                        stoneTint: new Color(196, 192, 184),
                        rimColor: new Color(112, 104, 92),
                        textColor: new Color(210, 204, 190),
                        scaleOverride: 0.40f);
                }

                // Compact hover tooltip directly below the hovered icon (desktop)
                if (!mobile && (_hoverSettings || _hoverToggle || _hoverOffLevel || _hoverXShop || _hoverShowPlayerNames || _hoverCollapse))
                {
                    string tip = _hoverSettings
                        ? "游戏助手设置 (Z)"
                        : _hoverToggle
                            ? (running ? "停止挂机 (Home)" : "开始挂机 (Home)")
                            : _hoverOffLevel
                                ? "开启服务端离线挂机（单机限3号）"
                                : _hoverXShop
                                    ? "打开 X店 · 积分商城 (X)"
                                    : _hoverShowPlayerNames
                                        ? "自动显示玩家名字与战盟"
                                        : "收起功能栏";
                    Rectangle anchor = _hoverSettings ? _settingsBtnRect
                        : _hoverToggle ? _toggleBtnRect
                        : _hoverOffLevel ? _offLevelBtnRect
                        : _hoverXShop ? _xShopBtnRect
                        : _hoverShowPlayerNames ? _showPlayerNamesBtnRect
                        : _collapseBtnRect;
                    DrawTooltip(spriteBatch, pixel, tip, anchor);
                }
            }
            finally
            {
                scope?.Dispose();
            }
        }

        private void DrawMedallionButton(
            SpriteBatch sb, Texture2D pixel, Rectangle dest, string emblemName, string microLabel,
            bool hover, bool pressed, bool active,
            Color? activeGlowColor = null, Color? activeLabelColor = null, Color? idleLabelColor = null,
            bool showIndicatorDot = true)
        {
            Rectangle drawRect = pressed ? new Rectangle(dest.X, dest.Y + 1, dest.Width, dest.Height) : dest;
            Color glowCol = activeGlowColor ?? new Color(255, 204, 102);

            Texture2D? emblem = OrnateAssets.Emblem(emblemName);
            if (emblem != null)
            {
                Color tint = pressed
                    ? new Color(205, 194, 178)
                    : active || hover
                        ? Color.White
                        : new Color(230, 222, 208);
                sb.Draw(emblem, drawRect, tint * Alpha);
            }
            else
            {
                UiDrawHelper.DrawVerticalGradient(sb, drawRect,
                    new Color(44, 34, 24, 236) * Alpha,
                    new Color(18, 14, 10, 244) * Alpha);
                UiDrawHelper.DrawBorder(sb, drawRect, new Color(172, 134, 72) * Alpha, 1);
            }

            if (active && showIndicatorDot)
            {
                var dot = new Rectangle(drawRect.Right - 6, drawRect.Y + 2, 5, 5);
                sb.Draw(pixel, new Rectangle(dot.X - 1, dot.Y - 1, 7, 7), Color.Black * (0.65f * Alpha));
                sb.Draw(pixel, dot, glowCol * Alpha);
            }

            // Soft borderless dark-shadow micro-caption along lower rim of medallion (no boxy border)
            var caption = new Rectangle(drawRect.Center.X - 25, drawRect.Bottom - 16, 50, 17);
            int halfCap = caption.Width / 2;
            Color capMid = new Color(6, 5, 4, 185) * Alpha;
            Color capEdge = new Color(6, 5, 4, 0);
            UiDrawHelper.DrawHorizontalGradient(sb, new Rectangle(caption.X, caption.Y + 1, halfCap, caption.Height - 1), capEdge, capMid, 8);
            UiDrawHelper.DrawHorizontalGradient(sb, new Rectangle(caption.X + halfCap, caption.Y + 1, halfCap, caption.Height - 1), capMid, capEdge, 8);

            Color labelColor = active
                ? (activeLabelColor ?? new Color(255, 240, 182))
                : (idleLabelColor ?? new Color(238, 226, 198));
            OrnateDraw.TextCentered(sb, microLabel, new Rectangle(caption.X, caption.Y - 1, caption.Width, caption.Height + 1),
                12.5f, labelColor, Alpha, bold: active);
        }

        private void DrawHelperGearCornerBadge(SpriteBatch sb, Texture2D pixel, Rectangle rect, bool hover, bool pressed)
        {
            Rectangle r = pressed ? new Rectangle(rect.X, rect.Y + 1, rect.Width, rect.Height) : rect;
            // Compact dark-obsidian badge with antique-gold border so players immediately see the Helper Settings corner tap
            sb.Draw(pixel, new Rectangle(r.X - 1, r.Y - 1, r.Width + 2, r.Height + 2), Color.Black * (0.72f * Alpha));
            UiDrawHelper.DrawVerticalGradient(sb, r,
                (hover ? new Color(56, 46, 30, 245) : new Color(26, 23, 28, 238)) * Alpha,
                (hover ? new Color(28, 22, 14, 248) : new Color(12, 11, 15, 245)) * Alpha, 6);
            UiDrawHelper.DrawBorder(sb, r,
                (hover ? new Color(242, 208, 128) : new Color(176, 144, 86)) * (0.95f * Alpha), 1);

            var iconRect = new Rectangle(r.X + 2, r.Y + 2, Math.Max(1, r.Width - 4), Math.Max(1, r.Height - 4));
            Texture2D? gear = OrnateAssets.Get("Hud/Dark/icon_settings") ?? OrnateAssets.Emblem("settings");
            if (gear != null && !gear.IsDisposed)
            {
                sb.Draw(gear, iconRect, (hover ? Color.White : new Color(244, 228, 192)) * Alpha);
            }
            else
            {
                OrnateDraw.TextCentered(sb, "设", r, 10f, new Color(255, 232, 168), Alpha, bold: true);
            }
        }

        private void DrawCollapseButton(
            SpriteBatch sb, Texture2D pixel, Rectangle dest, bool expanded, bool running, bool hover, bool pressed)
        {
            Rectangle drawRect = pressed
                ? new Rectangle(dest.X, dest.Y + 1, dest.Width, dest.Height)
                : dest;

            // Subtle vertical antique-bronze divider before the collapse arrow when expanded
            if (expanded)
            {
                sb.Draw(pixel, new Rectangle(drawRect.X - 2, drawRect.Y + 6, 1, Math.Max(1, drawRect.Height - 12)),
                    new Color(148, 116, 66) * (0.40f * Alpha));
            }

            // Authentic ornate bronze-ruby arrow sprite (left to collapse, flipped right to expand — zero missing font glyphs!)
            Texture2D? arrow = OrnateAssets.ArrowLeft;
            if (arrow != null && !arrow.IsDisposed)
            {
                const int arrowW = 19;
                const int arrowH = 27;
                var arrowRect = new Rectangle(
                    drawRect.Center.X - arrowW / 2,
                    drawRect.Y + 6,
                    arrowW,
                    arrowH);
                Color tint = pressed
                    ? new Color(205, 190, 168)
                    : (hover ? Color.White : new Color(238, 224, 198));
                SpriteEffects fx = expanded ? SpriteEffects.None : SpriteEffects.FlipHorizontally;
                sb.Draw(arrow, arrowRect, null, tint * Alpha, 0f, Vector2.Zero, fx, 0f);
            }
            else
            {
                OrnateDraw.TextCentered(sb, expanded ? "<" : ">", new Rectangle(drawRect.X, drawRect.Y + 3, drawRect.Width, 24),
                    14.5f, new Color(246, 224, 168), Alpha, bold: true);
            }

            string cap = expanded
                ? (Localization.Loc.IsChinese ? "收起" : "Hide")
                : (Localization.Loc.IsChinese ? "展开" : "Open");
            Color capColor = running && !expanded
                ? new Color(255, 232, 168)
                : new Color(224, 212, 184);
            OrnateDraw.TextCentered(sb, cap, new Rectangle(drawRect.X - 2, drawRect.Bottom - 16, drawRect.Width + 4, 16),
                12.5f, capColor, Alpha, bold: !expanded && running);

            if (running && !expanded)
            {
                var dot = new Rectangle(drawRect.Right - 6, drawRect.Y + 2, 5, 5);
                sb.Draw(pixel, new Rectangle(dot.X - 1, dot.Y - 1, 7, 7), Color.Black * (0.65f * Alpha));
                sb.Draw(pixel, dot, new Color(255, 214, 118) * Alpha);
            }
        }

        private void DrawStoneButton(
            SpriteBatch sb, Texture2D pixel, Texture2D? tex, Rectangle dest, string label,
            bool hover, bool pressed, Color stoneTint, Color rimColor, Color textColor,
            Color? indicatorDot = null, float scaleOverride = 0.56f)
        {
            if (pressed)
                dest.Y += 1;

            var stoneBtnTex = S6ClassicFrame.BtnSmallPill;
            if (stoneBtnTex != null && !stoneBtnTex.IsDisposed)
            {
                int frame = pressed ? 2 : (hover ? 1 : 0);
                var src = new Rectangle(0, frame * S6ClassicFrame.SmallPillH, S6ClassicFrame.SmallPillW, S6ClassicFrame.SmallPillH);
                Color tint = pressed
                    ? Color.Lerp(stoneTint, Color.Black, 0.12f)
                    : hover
                        ? Color.Lerp(stoneTint, Color.White, 0.20f)
                        : stoneTint;
                sb.Draw(stoneBtnTex, dest, src, tint * Alpha);

                float rimAlpha = indicatorDot.HasValue ? 0.90f : (hover ? 0.88f : 0.62f);
                Color rim = hover ? Color.Lerp(rimColor, new Color(255, 236, 178), 0.45f) : rimColor;
                UiDrawHelper.DrawBorder(sb, dest, rim * (rimAlpha * Alpha), 1);
            }
            else
            {
                Color top = hover ? new Color(64, 58, 48) : new Color(46, 44, 42);
                Color bot = hover ? new Color(36, 32, 26) : new Color(24, 23, 24);
                UiDrawHelper.DrawVerticalGradient(sb, dest, top * Alpha, bot * Alpha, 6);
                UiDrawHelper.DrawBorder(sb, dest, (hover ? new Color(246, 214, 134) : rimColor) * Alpha);
            }

            if (indicatorDot.HasValue)
            {
                var dotRect = new Rectangle(dest.Right - 7, dest.Y + 4, 4, 4);
                sb.Draw(pixel, new Rectangle(dotRect.X - 1, dotRect.Y - 1, 6, 6), Color.Black * (0.55f * Alpha));
                sb.Draw(pixel, dotRect, indicatorDot.Value * Alpha);
            }

            int textX = dest.X + 4;
            if (tex != null && tex.Width >= 18 && tex.Height >= 39)
            {
                int frame = pressed ? 2 : (hover ? 1 : 0);
                var src = new Rectangle(1, frame * 13 + 1, 16, 11);
                var iconRect = new Rectangle(dest.X + 6, dest.Center.Y - 9, 22, 18);
                sb.Draw(tex, iconRect, src, Color.White * Alpha);
                textX = iconRect.Right + 4;
            }

            _font ??= GraphicsManager.Instance.Font;
            if (_font != null)
            {
                float scale = scaleOverride;
                Vector2 sz = _font.MeasureString(label) * scale;
                int availW = Math.Max(10, dest.Right - textX - 4);
                var pos = new Vector2(textX + Math.Max(0, (availW - sz.X) * 0.5f), dest.Center.Y - sz.Y * 0.5f);
                sb.DrawString(_font, label, pos + Vector2.One, Color.Black * (0.88f * Alpha), 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
                sb.DrawString(_font, label, pos, textColor * Alpha, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            }
        }

        private static void DrawSpriteButton(
            SpriteBatch sb, Texture2D pixel, Texture2D? tex,
            Rectangle dest, bool hover, bool pressed, Color fallbackColor)
        {
            if (tex != null && tex.Width >= 18 && tex.Height >= 39)
            {
                // MacroUI_* OZT has 3 stacked 18x13 states; inset 1px to trim stray border artifacts
                int frame = pressed ? 2 : (hover ? 1 : 0);
                var src = new Rectangle(1, frame * 13 + 1, 16, 11);
                sb.Draw(tex, dest, src, Color.White);
            }
            else
            {
                sb.Draw(pixel, dest, hover ? Color.Lerp(fallbackColor, Color.White, 0.18f) : fallbackColor);
                UiDrawHelper.DrawBorder(sb, dest, ModernHudTheme.BorderInner);
            }
        }

        private void DrawTooltip(SpriteBatch sb, Texture2D pixel, string text, Rectangle anchor)
        {
            _font ??= GraphicsManager.Instance.Font;
            if (_font == null) return;

            const float scale = 0.44f;
            Vector2 size = _font.MeasureString(text) * scale;
            int padX = 7;
            int padY = 4;
            int w = (int)MathF.Ceiling(size.X) + padX * 2;
            int h = (int)MathF.Ceiling(size.Y) + padY * 2;
            int x = Math.Max(4, anchor.X);
            int y = DisplayRectangle.Bottom + 4;

            var bg = new Rectangle(x, y, w, h);
            sb.Draw(pixel, bg, new Color(10, 12, 18, 225));
            UiDrawHelper.DrawBorder(sb, bg, ModernHudTheme.Accent * 0.75f);

            var pos = new Vector2(x + padX, y + padY);
            sb.DrawString(_font, text, pos + new Vector2(1, 1), Color.Black * 0.8f, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            sb.DrawString(_font, text, pos, new Color(245, 232, 198), 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        }
    }
}
