using Client.Main.Controllers;
using Client.Main.Controls.UI.Common;
using Client.Main.Controls.UI.Game.Common;
using Client.Main.Controls.UI.Ornate;
using Client.Main.Helpers;
using Microsoft.Xna.Framework.Graphics;
using Client.Main.Data;
using Client.Main.Models;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Client.Main.Core.Client;
using Client.Main.Networking;
using MUnique.OpenMU.Network.Packets;
using Client.Main.Scenes;

namespace Client.Main.Controls.UI.Game
{
    public class MoveCommandWindow : UIControl
    {
        private const int WINDOW_TARGET_WIDTH = 250;
        private const int WINDOW_TARGET_HEIGHT = 550;
        private const int WINDOW_X_OFFSET = 10;
        private const int WINDOW_Y_OFFSET_FROM_TOP = 20;

        private const int TITLE_AREA_HEIGHT = 30;
        private const int CLOSE_BUTTON_AREA_HEIGHT = 30;
        private const int ITEM_HEIGHT = 16;
        private const int SCROLLBAR_WIDTH = 17;

        private const int PADDING_GENERAL = 5;
        private const int PADDING_TITLE_TOP = 6;
        private const int PADDING_LIST_TOP_FROM_TITLE = 2;
        private const int PADDING_LIST_BOTTOM_TO_CLOSE = 5;
        private const int PADDING_SCROLLBAR_RIGHT = 5;
        private const int SCROLLBAR_VISUAL_WIDTH = 7;
        private const int SCROLLBAR_THUMB_WIDTH = 15;

        private const int COL_MAP_NAME_X = 0;
        private const int COL_LEVEL_X = 105;
        private const int COL_ZEN_X = 145;

        // Modern theme: ornate window drawn immediate-mode (no child controls), layout relative to the window.
        private const int ORNATE_WIDTH = 480;
        private const int ORNATE_HEIGHT = 708;
        private const int ORNATE_PAD = 18;
        private const int ORNATE_HEADER_Y = 54;
        private const int ORNATE_LIST_Y = 76;
        private const int ORNATE_ROW_HEIGHT = 38;
        private const int ORNATE_PAGER_HEIGHT = 38;
        private const int ORNATE_FOOTER_HEIGHT = 40;
        private const int ORNATE_SECTION_GAP = 10;
        private const int ORNATE_BOTTOM_PAD = 16;
        private const int ORNATE_SCROLL_WIDTH = 0;
        private const int ORNATE_SCROLL_HIT_WIDTH = 0;
        private const int ORNATE_LEVEL_COLUMN = 72;
        private const int DRAG_THRESHOLD_PX = 10;

        private static bool IsModern => UiThemeManager.CurrentId == UiThemeId.Modern;
        private bool? _appliedModern;
        private bool _ornateCloseHovered;
        private bool _ornatePrevHovered;
        private bool _ornateNextHovered;
        private bool _ornateWarpHovered;
        private int _ornateHoveredRow = -1;
        private int _ornateSelectedIndex = -1;

        // Touch / mouse drag-to-scroll state (shared cleanly across Modern & Classic themes)
        private bool _isDraggingList;
        private bool _isDraggingScrollbar;
        private bool _dragMoved;
        private int _dragStartY;
        private int _dragStartOffset;
        private int _classicPressedRow = -1;


        private LabelControl _titleLabel;
        private List<LabelControl> _mapNameLabels;
        private List<LabelControl> _mapLevelLabels;
        private List<LabelControl> _mapZenLabels;
        private List<Rectangle> _mapClickAreas;
        private int _hoveredMapIndex = -1;

        private ScrollBarControl _scrollBar;
        private ButtonControl _closeButton;
        private ButtonControl _classicPrevButton;
        private ButtonControl _classicNextButton;

        private List<MoveCommandInfo> _availableMapsFullList;
        private List<MoveCommandInfo> _currentlyDisplayableMaps;

        private int _currentScrollOffset = 0;
        private int _maxVisibleItems;

        private readonly ILogger<MoveCommandWindow> _logger;
        private readonly NetworkManager _networkManager;

        /// <summary>
        /// Raised when the player selects a map to warp to.
        /// Provides the target map index and its display name.
        /// </summary>
        public event Action<int, string> MapWarpRequested;

        public MoveCommandWindow(ILoggerFactory loggerFactory, NetworkManager networkManager)
        {
            _logger = loggerFactory.CreateLogger<MoveCommandWindow>();
            _networkManager = networkManager ?? throw new ArgumentNullException(nameof(networkManager));

            _mapNameLabels = new List<LabelControl>();
            _mapLevelLabels = new List<LabelControl>();
            _mapZenLabels = new List<LabelControl>();
            _mapClickAreas = new List<Rectangle>();

            _availableMapsFullList = new List<MoveCommandInfo>();
            _currentlyDisplayableMaps = new List<MoveCommandInfo>();

            Visible = false;
            Interactive = true;
            AutoViewSize = false;

            ControlSize = new Point(WINDOW_TARGET_WIDTH, WINDOW_TARGET_HEIGHT);
            ViewSize = ControlSize;
            X = WINDOW_X_OFFSET;
            Y = WINDOW_Y_OFFSET_FROM_TOP;
            BackgroundColor = new Color(15, 15, 25, 220);
        }

        public override async Task Load()
        {

            _titleLabel = new LabelControl
            {
                Text = "地图传送",
                Align = ControlAlign.Top | ControlAlign.HorizontalCenter,
                X = 0,
                Y = PADDING_TITLE_TOP,
                FontSize = 13f,
                TextColor = new Color(255, 230, 190),
                ControlSize = new Point(ControlSize.X - (PADDING_GENERAL * 2), TITLE_AREA_HEIGHT - PADDING_TITLE_TOP)
            };
            Controls.Add(_titleLabel);

            int listAreaY = PADDING_TITLE_TOP + (TITLE_AREA_HEIGHT - PADDING_TITLE_TOP) + PADDING_LIST_TOP_FROM_TITLE;
            int listAvailableHeight = ControlSize.Y - listAreaY - CLOSE_BUTTON_AREA_HEIGHT - PADDING_BOTTOM;
            _maxVisibleItems = Math.Max(1, listAvailableHeight / ITEM_HEIGHT);

            _scrollBar = new ScrollBarControl
            {
                X = ControlSize.X - SCROLLBAR_THUMB_WIDTH - PADDING_SCROLLBAR_RIGHT, // Użyj SCROLLBAR_THUMB_WIDTH dla X
                Y = listAreaY,
                Height = listAvailableHeight,
                Width = SCROLLBAR_THUMB_WIDTH,
                Visible = false,
                ThumbHeightAdjustmentFactor = 0.2f
            };
            _scrollBar.ValueChanged += (s, e) => OnScrollChanged();
            Controls.Add(_scrollBar);

            int btnY = ControlSize.Y - PADDING_BOTTOM - (ITEM_HEIGHT + 6);
            int btnH = ITEM_HEIGHT + 6;
            _classicPrevButton = new ButtonControl
            {
                Text = Localization.Loc.IsChinese ? "< 上页" : "< Prev",
                X = 14,
                Y = btnY,
                ViewSize = new Point(66, btnH),
                ControlSize = new Point(66, btnH),
                FontSize = 9.5f,
                TextColor = Color.Gold,
                BackgroundColor = new Color(0.14f, 0.12f, 0.18f, 0.9f),
                HoverBackgroundColor = new Color(0.24f, 0.20f, 0.30f, 0.95f),
                PressedBackgroundColor = new Color(0.08f, 0.07f, 0.12f, 0.95f),
                BorderColor = new Color(165, 130, 62),
                BorderThickness = 1,
            };
            _classicPrevButton.Click += (s, e) => ScrollClassicBy(-Math.Max(1, _maxVisibleItems - 2));
            Controls.Add(_classicPrevButton);

            _closeButton = new ButtonControl
            {
                Text = "关闭",
                X = (ControlSize.X - 60) / 2,
                Y = btnY,
                ViewSize = new Point(60, btnH),
                ControlSize = new Point(60, btnH),
                FontSize = 9.5f,
                TextColor = Color.WhiteSmoke,
                BackgroundColor = new Color(0.1f, 0.1f, 0.2f, 0.8f), // Ciemne tło
                HoverBackgroundColor = new Color(0.2f, 0.2f, 0.35f, 0.9f),
                PressedBackgroundColor = new Color(0.05f, 0.05f, 0.15f, 0.9f),
                BorderColor = new Color(100, 100, 120),
                BorderThickness = 1,
            };
            _closeButton.Click += (s, e) => ToggleVisibility();
            Controls.Add(_closeButton);

            _classicNextButton = new ButtonControl
            {
                Text = Localization.Loc.IsChinese ? "下页 >" : "Next >",
                X = ControlSize.X - 66 - 14,
                Y = btnY,
                ViewSize = new Point(66, btnH),
                ControlSize = new Point(66, btnH),
                FontSize = 9.5f,
                TextColor = Color.Gold,
                BackgroundColor = new Color(0.14f, 0.12f, 0.18f, 0.9f),
                HoverBackgroundColor = new Color(0.24f, 0.20f, 0.30f, 0.95f),
                PressedBackgroundColor = new Color(0.08f, 0.07f, 0.12f, 0.95f),
                BorderColor = new Color(165, 130, 62),
                BorderThickness = 1,
            };
            _classicNextButton.Click += (s, e) => ScrollClassicBy(Math.Max(1, _maxVisibleItems - 2));
            Controls.Add(_classicNextButton);

            await base.Load();
            ApplyTheme();
            LoadMapData();
            _ = OrnateAssets.PreloadAsync(OrnateItemUi.PreloadPaths);
        }

        private static int ComputeOrnateHeight()
        {
            int vh = UiScaler.VirtualSize.Y > 0 ? UiScaler.VirtualSize.Y : Constants.BASE_UI_HEIGHT;
            int chrome = ORNATE_LIST_Y + ORNATE_SECTION_GAP + ORNATE_PAGER_HEIGHT + ORNATE_SECTION_GAP + ORNATE_FOOTER_HEIGHT + ORNATE_BOTTOM_PAD;
            int maxWindowH = Math.Clamp(vh - 12, 460, ORNATE_HEIGHT);
            int rows = Math.Max(6, (maxWindowH - chrome) / ORNATE_ROW_HEIGHT);
            return chrome + rows * ORNATE_ROW_HEIGHT;
        }

        /// <summary>Modern: ornate window without the child controls; Classic: the original labels and scrollbar.</summary>
        private void ApplyTheme()
        {
            bool modern = IsModern;
            int targetOrnateH = modern ? ComputeOrnateHeight() : WINDOW_TARGET_HEIGHT;
            if (_appliedModern == modern && (!modern || ControlSize.Y == targetOrnateH))
                return;

            _appliedModern = modern;
            ControlSize = modern ? new Point(ORNATE_WIDTH, targetOrnateH) : new Point(WINDOW_TARGET_WIDTH, WINDOW_TARGET_HEIGHT);
            ViewSize = ControlSize;
            int vh = UiScaler.VirtualSize.Y > 0 ? UiScaler.VirtualSize.Y : Constants.BASE_UI_HEIGHT;
            Y = modern ? Math.Max(6, (vh - targetOrnateH) / 2) : WINDOW_Y_OFFSET_FROM_TOP;
            BackgroundColor = modern ? Color.Transparent : new Color(15, 15, 25, 220);
            if (_titleLabel != null) _titleLabel.Visible = !modern;
            if (_closeButton != null) _closeButton.Visible = !modern;
            if (_classicPrevButton != null) _classicPrevButton.Visible = !modern;
            if (_classicNextButton != null) _classicNextButton.Visible = !modern;
            if (modern && _scrollBar != null) _scrollBar.Visible = false;
            int chrome = ORNATE_LIST_Y + ORNATE_SECTION_GAP + ORNATE_PAGER_HEIGHT + ORNATE_SECTION_GAP + ORNATE_FOOTER_HEIGHT + ORNATE_BOTTOM_PAD;
            _maxVisibleItems = modern
                ? Math.Max(1, (targetOrnateH - chrome) / ORNATE_ROW_HEIGHT)
                : Math.Max(1, (WINDOW_TARGET_HEIGHT - (PADDING_TITLE_TOP + (TITLE_AREA_HEIGHT - PADDING_TITLE_TOP) + PADDING_LIST_TOP_FROM_TITLE)
                    - CLOSE_BUTTON_AREA_HEIGHT - PADDING_BOTTOM) / ITEM_HEIGHT);
            _currentScrollOffset = 0;
        }

        private void ScrollClassicBy(int delta)
        {
            int max = Math.Max(0, _currentlyDisplayableMaps.Count - _maxVisibleItems);
            int target = Math.Clamp(_currentScrollOffset + delta, 0, max);
            if (_scrollBar != null && _scrollBar.Visible)
                _scrollBar.Value = target;
            else if (_currentScrollOffset != target)
            {
                _currentScrollOffset = target;
                RefreshMapListUI();
            }
        }

        private void LoadMapData()
        {
            _logger.LogDebug("Loading map data...");
            _availableMapsFullList = MoveCommandDataManager.Instance.GetMoveCommandDataList();
            _logger.LogDebug($"Loaded {_availableMapsFullList.Count} maps from data manager.");
            FilterAndSortMaps();
            RefreshMapListUI();
            UpdateScrollbarState();
        }

        private static int GetWarpSortGroup(MoveCommandInfo mapInfo)
        {
            if (string.Equals(mapInfo.ServerMapName, "Vulcanus", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(mapInfo.DisplayName, "火山", StringComparison.Ordinal))
                return 1;
            if (string.Equals(mapInfo.ServerMapName, "Arena", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(mapInfo.DisplayName, "古战场", StringComparison.Ordinal))
                return 2;
            return 0;
        }

        private static int GetSameLevelSortOrder(MoveCommandInfo mapInfo)
        {
            // Keep Atlans 1 directly above Atlans 2/3 instead of splitting LostTower 5 and LostTower 6/7 at level 70.
            if (string.Equals(mapInfo.ServerMapName, "Atlans", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(mapInfo.DisplayName, "亚特兰蒂斯", StringComparison.Ordinal))
                return 1;
            return 0;
        }

        private void FilterAndSortMaps()
        {
            var playerState = _networkManager.GetCharacterState();
            _currentlyDisplayableMaps = _availableMapsFullList.Select(map =>
            {
                map.CanMove = CanPlayerMoveTo(map, playerState);
                return map;
            })
            .OrderBy(GetWarpSortGroup)
            .ThenBy(m => GetEffectiveRequiredLevel(m, playerState))
            .ThenBy(GetSameLevelSortOrder)
            .ThenBy(m => m.RequiredZen)
            .ThenBy(m => m.Index)
            .ToList();
        }

        private static int GetEffectiveRequiredLevel(MoveCommandInfo mapInfo, CharacterState playerState)
        {
            int requiredLevel = mapInfo.RequiredLevel;
            if (playerState != null &&
                (playerState.Class == CharacterClassNumber.MagicGladiator || playerState.Class == CharacterClassNumber.DuelMaster ||
                 playerState.Class == CharacterClassNumber.DarkLord || playerState.Class == CharacterClassNumber.LordEmperor ||
                 playerState.Class == CharacterClassNumber.RageFighter || playerState.Class == CharacterClassNumber.FistMaster))
            {
                if (mapInfo.RequiredLevel != 400)
                {
                    requiredLevel = (int)(mapInfo.RequiredLevel * 2.0f / 3.0f);
                }
            }
            return requiredLevel;
        }

        private bool CanPlayerMoveTo(MoveCommandInfo mapInfo, CharacterState playerState)
        {
            if (playerState == null) return false;
            int playerLevel = playerState.Level;
            uint playerZen = playerState.InventoryZen;
            int requiredLevel = GetEffectiveRequiredLevel(mapInfo, playerState);
            if (playerLevel < requiredLevel) return false;
            if (playerZen < mapInfo.RequiredZen) return false;
            if (playerState.HeroState == CharacterHeroState.PlayerKiller1stStage || playerState.HeroState == CharacterHeroState.PlayerKiller2ndStage)
                return false;

            return true;
        }

        private void ClearMapListUI()
        {
            foreach (var lbl in _mapNameLabels) { Controls.Remove(lbl); lbl.Dispose(); }
            foreach (var lbl in _mapLevelLabels) { Controls.Remove(lbl); lbl.Dispose(); }
            foreach (var lbl in _mapZenLabels) { Controls.Remove(lbl); lbl.Dispose(); }
            _mapNameLabels.Clear();
            _mapLevelLabels.Clear();
            _mapZenLabels.Clear();
            _mapClickAreas.Clear();
        }

        private void RefreshMapListUI()
        {
            // _logger.LogDebug($"Refreshing map list UI. ScrollOffset: {_currentScrollOffset}, MaxVisible: {_maxVisibleItems}, DisplayableMaps: {_currentlyDisplayableMaps.Count}");
            ClearMapListUI();
            if (IsModern)
                return;

            int listAreaY = PADDING_TOP_CONTENT;
            int mapContentWidth = ControlSize.X - PADDING_LEFT - PADDING_RIGHT - (_scrollBar.Visible ? SCROLLBAR_THUMB_WIDTH + PADDING_SCROLLBAR_RIGHT : 0);


            for (int i = 0; i < _maxVisibleItems; i++)
            {
                int currentMapDataIndex = _currentScrollOffset + i;
                if (currentMapDataIndex >= _currentlyDisplayableMaps.Count) break;

                var mapInfo = _currentlyDisplayableMaps[currentMapDataIndex];

                int currentY = listAreaY + (i * ITEM_HEIGHT);
                var clickArea = new Rectangle(
                    DisplayPosition.X + PADDING_LEFT,
                    DisplayPosition.Y + currentY,
                    mapContentWidth,
                    ITEM_HEIGHT - 1);
                _mapClickAreas.Add(clickArea);

                int effectiveRequiredLevel = mapInfo.RequiredLevel;
                if (playerState != null &&
                    (playerState.Class == CharacterClassNumber.MagicGladiator || playerState.Class == CharacterClassNumber.DuelMaster ||
                     playerState.Class == CharacterClassNumber.DarkLord || playerState.Class == CharacterClassNumber.LordEmperor ||
                     playerState.Class == CharacterClassNumber.RageFighter || playerState.Class == CharacterClassNumber.FistMaster))
                {
                    if (mapInfo.RequiredLevel != 400)
                    {
                        effectiveRequiredLevel = (int)(mapInfo.RequiredLevel * 2.0f / 3.0f);
                    }
                }

                Color nameColor = mapInfo.CanMove ? (mapInfo.IsSelected ? Color.Gold : Color.WhiteSmoke) : new Color(100, 100, 100);
                Color levelColor = (playerState != null && playerState.Level >= effectiveRequiredLevel) ? (mapInfo.CanMove ? new Color(180, 220, 255) : new Color(90, 90, 90)) : Color.Red;
                Color zenColor = (playerState != null && playerState.InventoryZen >= mapInfo.RequiredZen) ? (mapInfo.CanMove ? new Color(180, 255, 180) : new Color(90, 90, 90)) : Color.Red;
                if (mapInfo.IsStrifeMap && !mapInfo.CanMove) nameColor = new Color(120, 60, 60);


                var nameLabel = new LabelControl
                {
                    X = PADDING_LEFT + COL_MAP_NAME_X,
                    Y = currentY,
                    Text = mapInfo.DisplayName,
                    FontSize = 9.5f,
                    TextColor = nameColor,
                    ControlSize = new Point(COL_LEVEL_X - COL_MAP_NAME_X - 5, ITEM_HEIGHT - 1)
                };
                Controls.Add(nameLabel); _mapNameLabels.Add(nameLabel);

                // Wymagany Poziom
                var levelLabel = new LabelControl
                {
                    X = PADDING_LEFT + COL_LEVEL_X,
                    Y = currentY,
                    Text = effectiveRequiredLevel.ToString(),
                    FontSize = 9.5f,
                    TextColor = levelColor,
                    ControlSize = new Point(COL_ZEN_X - COL_LEVEL_X - 5, ITEM_HEIGHT - 1)
                };
                Controls.Add(levelLabel); _mapLevelLabels.Add(levelLabel);

                var zenLabel = new LabelControl
                {
                    X = PADDING_LEFT + COL_ZEN_X,
                    Y = currentY,
                    Text = mapInfo.RequiredZen.ToString(),
                    FontSize = 9.5f,
                    TextColor = zenColor,
                    ControlSize = new Point(mapContentWidth - COL_ZEN_X, ITEM_HEIGHT - 1)
                };
                Controls.Add(zenLabel); _mapZenLabels.Add(zenLabel);
            }
        }

        private void OnMapClicked(int visualIndex)
        {
            int actualMapIndexInList = _currentScrollOffset + visualIndex;
            if (actualMapIndexInList < _currentlyDisplayableMaps.Count)
            {
                var mapInfo = _currentlyDisplayableMaps[actualMapIndexInList];
                if (mapInfo.CanMove)
                {
                    _logger.LogInformation($"Warp to map index: {mapInfo.Index} ({mapInfo.DisplayName}) requested by player.");
                    // Pass both index and display name so listeners know the exact map
                    MapWarpRequested?.Invoke(mapInfo.Index, mapInfo.DisplayName);
                    Visible = false;
                    if (Scene?.FocusControl == this) Scene.FocusControl = null;
                }
                else
                {
                    _logger.LogInformation($"Cannot warp to {mapInfo.DisplayName}, requirements not met.");
                    // error sound?
                }
            }
        }


        private void UpdateScrollbarState()
        {
            bool needsScrollbar = _currentlyDisplayableMaps.Count > _maxVisibleItems;
            if (IsModern)
            {
                _scrollBar.Visible = false;
                _currentScrollOffset = Math.Clamp(_currentScrollOffset, 0, Math.Max(0, _currentlyDisplayableMaps.Count - _maxVisibleItems));
                return;
            }

            if (_scrollBar.Visible != needsScrollbar)
            {
                _scrollBar.Visible = needsScrollbar;
                RefreshMapListUI();
            }

            if (needsScrollbar)
            {
                _scrollBar.Min = 0;
                _scrollBar.Max = Math.Max(0, _currentlyDisplayableMaps.Count - _maxVisibleItems);
                _scrollBar.Value = _currentScrollOffset;
                _scrollBar.SetListMetrics(_maxVisibleItems, _currentlyDisplayableMaps.Count); // Przekaż aktualne metryki
                                                                                              // _logger.LogDebug($"Scrollbar updated: Min: {_scrollBar.Min}, Max: {_scrollBar.Max}, Value: {_scrollBar.Value}");
            }
        }

        private void OnScrollChanged()
        {
            if (_currentScrollOffset != _scrollBar.Value)
            {
                _currentScrollOffset = _scrollBar.Value;
                RefreshMapListUI();
            }
        }

        public void ToggleVisibility()
        {
            Visible = !Visible;
            _isDraggingList = false;
            _isDraggingScrollbar = false;
            _dragMoved = false;
            _classicPressedRow = -1;
            if (Visible)
            {
                _logger.LogDebug("MoveCommandWindow toggled ON. Refreshing map data.");
                ApplyTheme();
                _currentScrollOffset = 0;
                if (_scrollBar != null) _scrollBar.Value = 0;
                LoadMapData();
                BringToFront();
                Scene.FocusControl = this;
            }
            else
            {
                if (Scene?.FocusControl == this) Scene.FocusControl = null;
            }
        }

        private CharacterState playerState => _networkManager.GetCharacterState();

        public int PADDING_BOTTOM = 30;
        public int PADDING_LEFT = 30;
        public int PADDING_RIGHT = 30;
        public int PADDING_TOP_CONTENT = 30;

        public override void Update(GameTime gameTime)
        {
            if (!Visible) return;
            ApplyTheme();
            base.Update(gameTime);

            var mouse = MuGame.Instance.UiMouseState;
            if (IsMouseOver && (mouse.LeftButton == ButtonState.Pressed || mouse.RightButton == ButtonState.Pressed))
            {
                Scene?.SetMouseInputConsumed();
            }

            var playerState = _networkManager.GetCharacterState();
            if (IsModern)
            {
                UpdateOrnate(mouse, playerState);
                return;
            }

            bool listNeedsVisualRefresh = false;
            for (int i = 0; i < _currentlyDisplayableMaps.Count; ++i)
            {
                var map = _currentlyDisplayableMaps[i];
                bool canMoveNow = CanPlayerMoveTo(map, playerState);
                if (map.CanMove != canMoveNow)
                {
                    map.CanMove = canMoveNow;
                    _currentlyDisplayableMaps[i] = map;
                    listNeedsVisualRefresh = true;
                }
            }

            int oldHoveredMapIndex = _hoveredMapIndex;
            _hoveredMapIndex = -1;

            var prevMouse = MuGame.Instance.PrevUiMouseState;
            bool leftDown = mouse.LeftButton == ButtonState.Pressed;
            bool leftJustPressed = leftDown && prevMouse.LeftButton == ButtonState.Released;
            bool leftJustReleased = !leftDown && prevMouse.LeftButton == ButtonState.Pressed;

            int listAreaY = PADDING_TOP_CONTENT;
            int listAreaH = _maxVisibleItems * ITEM_HEIGHT;
            var classicListBounds = new Rectangle(
                DisplayPosition.X + PADDING_LEFT,
                DisplayPosition.Y + listAreaY,
                ControlSize.X - PADDING_LEFT - PADDING_RIGHT - (_scrollBar.Visible ? SCROLLBAR_THUMB_WIDTH + PADDING_SCROLLBAR_RIGHT : 0),
                listAreaH);

            if (leftJustPressed && classicListBounds.Contains(mouse.Position))
            {
                _isDraggingList = true;
                _dragMoved = false;
                _dragStartY = mouse.Position.Y;
                _dragStartOffset = _currentScrollOffset;
                _classicPressedRow = -1;
                for (int i = 0; i < _mapClickAreas.Count; i++)
                {
                    if (_mapClickAreas[i].Contains(mouse.Position))
                    {
                        _classicPressedRow = i;
                        break;
                    }
                }
                Scene?.SetMouseInputConsumed();
            }
            else if (_isDraggingList && leftDown)
            {
                int dy = _dragStartY - mouse.Position.Y;
                if (Math.Abs(dy) >= DRAG_THRESHOLD_PX)
                    _dragMoved = true;

                if (_dragMoved)
                {
                    int maxScroll = Math.Max(0, _currentlyDisplayableMaps.Count - _maxVisibleItems);
                    int target = Math.Clamp(_dragStartOffset + (int)MathF.Round(dy / (float)ITEM_HEIGHT), 0, maxScroll);
                    if (target != _currentScrollOffset)
                    {
                        if (_scrollBar != null && _scrollBar.Visible)
                            _scrollBar.Value = target;
                        else
                        {
                            _currentScrollOffset = target;
                            RefreshMapListUI();
                        }
                    }
                }
                Scene?.SetMouseInputConsumed();
            }
            else if (_isDraggingList && leftJustReleased)
            {
                bool wasDrag = _dragMoved;
                int pressedRow = _classicPressedRow;
                _isDraggingList = false;
                _dragMoved = false;
                _classicPressedRow = -1;
                Scene?.SetMouseInputConsumed();

                if (!wasDrag && pressedRow >= 0 && pressedRow < _mapClickAreas.Count && _mapClickAreas[pressedRow].Contains(mouse.Position))
                {
                    OnMapClicked(pressedRow);
                    return;
                }
            }

            for (int i = 0; i < _mapClickAreas.Count; i++)
            {
                if (_mapClickAreas[i].Contains(mouse.Position))
                {
                    _hoveredMapIndex = _currentScrollOffset + i;
                    break;
                }
            }

            if (oldHoveredMapIndex != _hoveredMapIndex || listNeedsVisualRefresh)
            {
                if (oldHoveredMapIndex != -1 && oldHoveredMapIndex >= _currentScrollOffset && (oldHoveredMapIndex - _currentScrollOffset) < _mapNameLabels.Count)
                {
                    int visualIdx = oldHoveredMapIndex - _currentScrollOffset;
                    if (visualIdx >= 0 && visualIdx < _currentlyDisplayableMaps.Count)
                    {
                        var mapInfo = _currentlyDisplayableMaps[oldHoveredMapIndex];
                        mapInfo.IsSelected = false;
                        _currentlyDisplayableMaps[oldHoveredMapIndex] = mapInfo;
                        _mapNameLabels[visualIdx].TextColor = mapInfo.CanMove ? Color.WhiteSmoke : (mapInfo.IsStrifeMap ? new Color(120, 60, 60) : new Color(100, 100, 100));

                    }
                }
                if (_hoveredMapIndex != -1 && _hoveredMapIndex >= _currentScrollOffset && (_hoveredMapIndex - _currentScrollOffset) < _mapNameLabels.Count)
                {
                    int visualIdx = _hoveredMapIndex - _currentScrollOffset;
                    if (visualIdx >= 0 && visualIdx < _currentlyDisplayableMaps.Count)
                    {
                        var mapInfo = _currentlyDisplayableMaps[_hoveredMapIndex];
                        mapInfo.IsSelected = true;
                        _currentlyDisplayableMaps[_hoveredMapIndex] = mapInfo;
                        _mapNameLabels[visualIdx].TextColor = mapInfo.CanMove ? Color.Gold : _mapNameLabels[visualIdx].TextColor; // Podświetl na złoto jeśli można
                    }
                }
                else if (listNeedsVisualRefresh)
                {
                    RefreshMapListUI();
                }
            }
        }

        public override bool ProcessMouseScroll(int scrollDelta)
        {
            if (!Visible || !IsMouseOver) // only process if visible and mouse is over this control
                return false;

            int scrollDirection = scrollDelta > 0 ? 1 : -1;
            if (IsModern)
            {
                ScrollOrnate(-scrollDirection * 3);
                Scene?.SetMouseInputConsumed();
                return true;
            }

            if (_scrollBar != null && _scrollBar.Visible && _scrollBar.IsMouseOver)
            {
                // if the scrollbar handles it, then the MoveCommandWindow also considers it handled.
                if (_scrollBar.ProcessMouseScroll(scrollDirection))
                {
                    Scene?.SetMouseInputConsumed();
                    return true;
                }
            }
            // scrollbar didn't handle (or wasn't applicable), the MoveCommandWindow itself doesn't have other scrollable content here.
            // However, if it had its own direct scrollable list without a scrollbar, logic would go here.
            // For now, if mouse is over the window but not its scrollbar, and scroll happens,
            // we could argue it's still "consuming" it for this window context even if no direct action.
            // But return false if no action taken by the window itself.
            // For simplicity and to prevent pass-through if the window is clearly the focus:
            if (_scrollBar != null && _scrollBar.Visible)  // a scrollbar exists, assume scroll should be for it
            {
                _scrollBar.Value -= scrollDirection; // scrollDelta: positive for up, negative for down
                Scene?.SetMouseInputConsumed();
                return true;
            }

            return false; // window didn't use the scroll (e.g., no scrollbar visible)
        }

        public override void Draw(GameTime gameTime)
        {
            if (!Visible) return;
            if (IsModern)
            {
                DrawOrnate();
                return;
            }
            base.Draw(gameTime);
        }

        // --- Modern (ornate) ---------------------------------------------------------------------------

        private Rectangle OrnateAt(int x, int y, int width, int height) =>
            new(DisplayRectangle.X + x, DisplayRectangle.Y + y, width, height);

        private Rectangle OrnateCloseRect => S6ClassicFrame.GetBuiltInCloseRect(DisplayRectangle);

        private Rectangle OrnateListRect =>
            OrnateAt(ORNATE_PAD, ORNATE_LIST_Y, ORNATE_WIDTH - ORNATE_PAD * 2, _maxVisibleItems * ORNATE_ROW_HEIGHT);

        private Rectangle OrnateRowsRect => OrnateListRect;

        private Rectangle OrnateScrollTrackRect
        {
            get
            {
                Rectangle list = OrnateListRect;
                return new Rectangle(list.Right - ORNATE_SCROLL_WIDTH, list.Y, ORNATE_SCROLL_WIDTH, list.Height);
            }
        }

        private Rectangle OrnateScrollHitRect
        {
            get
            {
                Rectangle list = OrnateListRect;
                return new Rectangle(list.Right - ORNATE_SCROLL_HIT_WIDTH, list.Y - 4, ORNATE_SCROLL_HIT_WIDTH + 6, list.Height + 8);
            }
        }

        private Rectangle OrnatePagerRect
        {
            get
            {
                Rectangle list = OrnateListRect;
                return new Rectangle(list.X, list.Bottom + ORNATE_SECTION_GAP, list.Width, ORNATE_PAGER_HEIGHT);
            }
        }

        private Rectangle OrnatePrevPageRect
        {
            get
            {
                Rectangle pager = OrnatePagerRect;
                return new Rectangle(pager.X, pager.Y, 136, pager.Height);
            }
        }

        private Rectangle OrnateNextPageRect
        {
            get
            {
                Rectangle pager = OrnatePagerRect;
                return new Rectangle(pager.Right - 136, pager.Y, 136, pager.Height);
            }
        }

        private Rectangle OrnateWarpButtonRect
            => OrnateAt(ORNATE_PAD, ViewSize.Y - ORNATE_BOTTOM_PAD - ORNATE_FOOTER_HEIGHT, ORNATE_WIDTH - ORNATE_PAD * 2, ORNATE_FOOTER_HEIGHT);

        private Rectangle OrnateRow(int visualIndex)
        {
            Rectangle rows = OrnateRowsRect;
            return new Rectangle(rows.X, rows.Y + visualIndex * ORNATE_ROW_HEIGHT, rows.Width, ORNATE_ROW_HEIGHT);
        }

        private void ScrollOrnate(int delta)
        {
            int max = Math.Max(0, _currentlyDisplayableMaps.Count - _maxVisibleItems);
            _currentScrollOffset = Math.Clamp(_currentScrollOffset + delta, 0, max);
        }

        private void ScrollOrnateToTrackY(int pointerY)
        {
            int max = Math.Max(0, _currentlyDisplayableMaps.Count - _maxVisibleItems);
            if (max <= 0)
            {
                _currentScrollOffset = 0;
                return;
            }

            Rectangle track = OrnateScrollTrackRect;
            float t = track.Height > 1
                ? MathHelper.Clamp((pointerY - track.Y) / (float)track.Height, 0f, 1f)
                : 0f;
            _currentScrollOffset = Math.Clamp((int)MathF.Round(t * max), 0, max);
        }

        private void UpdateOrnate(MouseState mouse, CharacterState playerState)
        {
            for (int i = 0; i < _currentlyDisplayableMaps.Count; i++)
            {
                var map = _currentlyDisplayableMaps[i];
                map.CanMove = CanPlayerMoveTo(map, playerState);
                _currentlyDisplayableMaps[i] = map;
            }

            OrnatePointer ornatePointer = OrnatePointer.Capture();
            Point pointer = PointerForHitTest(ornatePointer.Position);
            bool hasScroll = _currentlyDisplayableMaps.Count > _maxVisibleItems;
            int maxScroll = Math.Max(0, _currentlyDisplayableMaps.Count - _maxVisibleItems);

            _isDraggingList = false;
            _isDraggingScrollbar = false;
            _dragMoved = false;

            bool clicked = ornatePointer.Released;

            _ornateCloseHovered = OrnateCloseRect.Contains(pointer);
            if (_ornateCloseHovered && clicked)
            {
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                _ornateSelectedIndex = -1;
                ToggleVisibility();
                Scene?.SetMouseInputConsumed();
                return;
            }

            _ornatePrevHovered = hasScroll && OrnatePrevPageRect.Contains(pointer);
            _ornateNextHovered = hasScroll && OrnateNextPageRect.Contains(pointer);
            if (clicked && _ornatePrevHovered && _currentScrollOffset > 0)
            {
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                ScrollOrnate(-Math.Max(1, _maxVisibleItems));
                _ornateSelectedIndex = -1;
                Scene?.SetMouseInputConsumed();
                return;
            }
            if (clicked && _ornateNextHovered && _currentScrollOffset < maxScroll)
            {
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                ScrollOrnate(Math.Max(1, _maxVisibleItems));
                _ornateSelectedIndex = -1;
                Scene?.SetMouseInputConsumed();
                return;
            }

            bool hasValidSelection = _ornateSelectedIndex >= 0 &&
                                     _ornateSelectedIndex < _currentlyDisplayableMaps.Count &&
                                     _currentlyDisplayableMaps[_ornateSelectedIndex].CanMove;
            _ornateWarpHovered = hasValidSelection && OrnateWarpButtonRect.Contains(pointer);
            if (clicked && _ornateWarpHovered && hasValidSelection)
            {
                var selectedMap = _currentlyDisplayableMaps[_ornateSelectedIndex];
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                _ornateSelectedIndex = -1;
                MapWarpRequested?.Invoke(selectedMap.Index, selectedMap.DisplayName);
                Visible = false;
                if (Scene?.FocusControl == this) Scene.FocusControl = null;
                Scene?.SetMouseInputConsumed();
                return;
            }

            _ornateHoveredRow = -1;
            int visible = Math.Min(_maxVisibleItems, _currentlyDisplayableMaps.Count - _currentScrollOffset);
            for (int i = 0; i < visible; i++)
            {
                if (!OrnateRow(i).Contains(pointer))
                    continue;

                _ornateHoveredRow = i;
                if (clicked)
                {
                    int actualIdx = _currentScrollOffset + i;
                    var clickedMap = _currentlyDisplayableMaps[actualIdx];
                    if (clickedMap.CanMove)
                    {
                        if (_ornateSelectedIndex == actualIdx)
                        {
                            // Second tap on selected row warps immediately
                            _ornateSelectedIndex = -1;
                            OnMapClicked(i);
                        }
                        else
                        {
                            // First tap selects clearly to prevent mis-warping
                            SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                            _ornateSelectedIndex = actualIdx;
                        }
                    }
                    else
                    {
                        OnMapClicked(i);
                    }
                    Scene?.SetMouseInputConsumed();
                }
                break;
            }
        }

        private int EffectiveRequiredLevel(MoveCommandInfo mapInfo, CharacterState state)
        {
            var c = state?.Class;
            bool reduced = c == CharacterClassNumber.MagicGladiator || c == CharacterClassNumber.DuelMaster ||
                           c == CharacterClassNumber.DarkLord || c == CharacterClassNumber.LordEmperor ||
                           c == CharacterClassNumber.RageFighter || c == CharacterClassNumber.FistMaster;
            return reduced && mapInfo.RequiredLevel != 400 ? (int)(mapInfo.RequiredLevel * 2.0f / 3.0f) : mapInfo.RequiredLevel;
        }

        private void DrawOrnate()
        {
            SpriteBatch sb = GraphicsManager.Instance.Sprite;
            if (sb == null)
                return;

            using var scope = new SpriteBatchScope(sb, SpriteSortMode.Deferred, BlendState.AlphaBlend,
                GraphicsManager.GetQualityLinearSamplerState(), transform: UiScaler.SpriteTransform);

            float alpha = Alpha;
            Rectangle frame = DisplayRectangle;
            var state = _networkManager.GetCharacterState();
            OrnateDraw.Window(sb, frame, alpha);

            // Column captions over the list (Map name + Required Level; Zen hidden for clean mobile layout).
            Rectangle rows = OrnateRowsRect;
            var header = new Rectangle(rows.X + 12, frame.Y + ORNATE_HEADER_Y, rows.Width - 24, 20);
            OrnateDraw.TextLeft(sb, "地图", header, 13f, OrnateStyle.GoldDim, alpha, bold: true);
            OrnateDraw.TextRight(sb, "等级", header, 13f, OrnateStyle.GoldDim, alpha, bold: true);

            Rectangle list = OrnateListRect;
            Rectangle well = list;
            well.Inflate(4, 4);
            OrnateDraw.Inset(sb, well, alpha, 0.5f);
            UiDrawHelper.DrawBorder(sb, new Rectangle(well.X - 1, well.Y - 1, well.Width + 2, well.Height + 2), OrnateItemUi.Rim * (0.9f * alpha));

            int visible = Math.Min(_maxVisibleItems, _currentlyDisplayableMaps.Count - _currentScrollOffset);
            for (int i = 0; i < visible; i++)
            {
                int actualIdx = _currentScrollOffset + i;
                var map = _currentlyDisplayableMaps[actualIdx];
                Rectangle row = OrnateRow(i);
                bool hover = i == _ornateHoveredRow;
                bool selected = actualIdx == _ornateSelectedIndex;
                OrnateWidgets.RowBackground(sb, row, actualIdx, (hover || selected) && map.CanMove, alpha);
                if (selected)
                    UiDrawHelper.DrawBorder(sb, row, OrnateStyle.Gold * alpha, 1);

                int level = EffectiveRequiredLevel(map, state);
                bool levelOk = state != null && state.Level >= level;
                Color name = !map.CanMove ? (map.IsStrifeMap ? new Color(150, 80, 70) : OrnateStyle.TextDisabled)
                    : (hover || selected) ? Color.White : OrnateStyle.TextLight;

                var text = new Rectangle(row.X + 12, row.Y, row.Width - 24, row.Height);
                OrnateDraw.TextLeft(sb, map.DisplayName, new Rectangle(text.X, text.Y, Math.Max(40, text.Width - ORNATE_LEVEL_COLUMN), text.Height),
                    14.5f, name, alpha, bold: (hover || selected) && map.CanMove);
                OrnateDraw.TextRight(sb, level.ToString(), text, 14f, levelOk ? OrnateStyle.TextMuted : OrnateStyle.Danger, alpha);
            }

            if (_currentlyDisplayableMaps.Count > _maxVisibleItems)
            {
                // Touch-friendly page buttons + range indicator directly below the map list
                int maxScroll = Math.Max(0, _currentlyDisplayableMaps.Count - _maxVisibleItems);
                bool canPrev = _currentScrollOffset > 0;
                bool canNext = _currentScrollOffset < maxScroll;
                Rectangle prevRect = OrnatePrevPageRect;
                Rectangle nextRect = OrnateNextPageRect;
                Rectangle pager = OrnatePagerRect;

                DrawOrnatePagerButton(sb, prevRect, Localization.Loc.IsChinese ? "< 上一页" : "< Prev", _ornatePrevHovered, !canPrev, alpha);
                DrawOrnatePagerButton(sb, nextRect, Localization.Loc.IsChinese ? "下一页 >" : "Next >", _ornateNextHovered, !canNext, alpha);

                int from = _currentScrollOffset + 1;
                int to = Math.Min(_currentlyDisplayableMaps.Count, _currentScrollOffset + _maxVisibleItems);
                string rangeText = $"{from}-{to} / {_currentlyDisplayableMaps.Count}";
                OrnateDraw.TextCentered(sb, rangeText, pager, 13f, OrnateStyle.GoldDim, alpha, bold: true);
            }

            // Full-width Confirm Warp button at the bottom (no Zen balance bar, zero dead space).
            bool hasSelection = _ornateSelectedIndex >= 0 &&
                                _ornateSelectedIndex < _currentlyDisplayableMaps.Count &&
                                _currentlyDisplayableMaps[_ornateSelectedIndex].CanMove;
            string warpLabel = hasSelection
                ? (Localization.Loc.IsChinese ? $"传送至：{_currentlyDisplayableMaps[_ornateSelectedIndex].DisplayName}" : $"Warp: {_currentlyDisplayableMaps[_ornateSelectedIndex].DisplayName}")
                : (Localization.Loc.IsChinese ? "点击上方地图选择" : "Select a map");
            DrawOrnatePagerButton(sb, OrnateWarpButtonRect, warpLabel, _ornateWarpHovered && hasSelection, !hasSelection, alpha);

            OrnateWidgets.CloseButton(sb, OrnateCloseRect, _ornateCloseHovered, alpha);
            OrnateDraw.TitlePlaque(sb, Localization.Loc.IsChinese ? "地图传送" : "Warp", frame.Center.X, frame.Y + 2, 40, alpha);
        }

        private static void DrawOrnatePagerButton(SpriteBatch sb, Rectangle rect, string label, bool hover, bool disabled, float alpha)
        {
            Texture2D pixel = GraphicsManager.Instance?.Pixel;
            if (pixel != null)
            {
                Color top = disabled
                    ? new Color(24, 22, 20, 170) * alpha
                    : hover
                        ? new Color(110, 78, 28, 235) * alpha
                        : new Color(64, 46, 20, 225) * alpha;
                Color bot = disabled
                    ? new Color(14, 13, 12, 170) * alpha
                    : hover
                        ? new Color(72, 48, 16, 235) * alpha
                        : new Color(36, 26, 12, 225) * alpha;
                Color border = disabled
                    ? new Color(70, 62, 50, 150) * alpha
                    : hover
                        ? new Color(255, 226, 124) * alpha
                        : new Color(196, 154, 72) * alpha;

                UiDrawHelper.DrawVerticalGradient(sb, rect, top, bot);
                UiDrawHelper.DrawBorder(sb, rect, border, 1);
            }

            Color textColor = disabled
                ? OrnateStyle.TextDisabled
                : hover
                    ? Color.White
                    : OrnateStyle.Gold;
            OrnateDraw.TextCentered(sb, label, rect, 12f, textColor, alpha, bold: !disabled);
        }

        public void ProcessKeyInput(Keys key, bool isRepeated)
        {
            if (!Visible) return;

            if (key == Keys.Escape)
            {
                Visible = false;
                if (Scene?.FocusControl == this) Scene.FocusControl = null;
            }
            else if (IsModern)
            {
                if (key == Keys.Up) ScrollOrnate(-1);
                else if (key == Keys.Down) ScrollOrnate(1);
                else if (key == Keys.PageUp) ScrollOrnate(-_maxVisibleItems);
                else if (key == Keys.PageDown) ScrollOrnate(_maxVisibleItems);
            }
            else if (_scrollBar.Visible)
            {
                if (key == Keys.Up) _scrollBar.Value--;
                else if (key == Keys.Down) _scrollBar.Value++;
                else if (key == Keys.PageUp) _scrollBar.Value -= _maxVisibleItems;
                else if (key == Keys.PageDown) _scrollBar.Value += _maxVisibleItems;
            }
        }
    }
}
