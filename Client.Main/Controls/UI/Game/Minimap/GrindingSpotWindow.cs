#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Client.Main.Controllers;
using Client.Main.Controls.UI;
using Client.Main.Controls.UI.Common;
using Client.Main.Controls.UI.Game.Common;
using Client.Main.Controls.UI.Ornate;
using Client.Main.Core.Utilities;
using Client.Main.Graphics;
using Client.Main.Helpers;
using Client.Main.Localization;
using Client.Main.Models;
using Client.Main.Scenes;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace Client.Main.Controls.UI.Game
{
    /// <summary>
    /// Full dark-fantasy MU Ornate window displaying all Season 6 booklet grinding spots
    /// for the current map, with monster type filter chips, Distance/Level sorting,
    /// auto-MU-Helper arrival toggle, live distance readout, and 1-tap auto-walk.
    /// </summary>
    public sealed class GrindingSpotWindow : UIControl
    {
        private const int BaseWidth = 840;
        private const int BaseHeight = 704;
        private const int PadX = 20;
        private const int ToolbarY = 54;
        private const int ToolbarH = 34;
        private const int FilterY = 96;
        private const int FilterH = 30;
        private const int TableHeaderY = 134;
        private const int TableHeaderH = 26;
        private const int ListTopY = 162;
        private const int RowHeight = 52;
        private const int RowsPerPage = 9;
        private const int FooterH = 42;
        private const int BottomPad = 16;

        private readonly GameScene _scene;
        private readonly AutoWalkController _autoWalk;

        private ushort _cachedMapId = ushort.MaxValue;
        private IReadOnlyList<GrindingSpot> _allMapSpots = Array.Empty<GrindingSpot>();
        private readonly List<(string Label, int Count)> _zoneChips = new();
        private readonly List<(string Label, int Count)> _monsterChips = new();
        private readonly List<GrindingSpot> _filteredSpots = new();

        // Reusable 256x256 terrain BFS buffers for exact walkable step distances (zero per-frame GC)
        private readonly int[] _bfsDist = new int[256 * 256];
        private readonly int[] _bfsQueue = new int[256 * 256];
        private readonly Dictionary<(byte X, byte Y), int> _spotWalkSteps = new();
        private ushort _bfsMapId = ushort.MaxValue;
        private Point _bfsOriginTile = new(-999, -999);
        private static readonly (int Dx, int Dy)[] BfsDirs =
        {
            (0, -1), (0, 1), (-1, 0), (1, 0),
            (-1, -1), (1, -1), (-1, 1), (1, 1)
        };

        private bool _filterByZone = true;
        private string? _selectedFilter; // null = 全部 (either Zone or Monster depending on _filterByZone)
        private bool _sortByDistance = true;
        private int _pageIndex;
        private int _chipStartIndex;

        private bool _hoverClose;
        private bool _hoverSortDist;
        private bool _hoverSortLevel;
        private bool _hoverFilterZone;
        private bool _hoverFilterMonster;
        private bool _hoverHelperSettings;
        private bool _pressHelperSettings;
        private bool _hoverAutoToggle;
        private bool _hoverPrevPage;
        private bool _hoverNextPage;
        private bool _hoverChipPrev;
        private bool _hoverChipNext;
        private int _hoveredChipIdx = -1; // -1 none, -2 = "全部", >=0 = active chips index
        private int _hoveredRowVisual = -1;
        private int _hoveredActionVisual = -1;

        private readonly List<(Rectangle Rect, int ChipIndex, string Label)> _visibleChipHits = new();
        private Rectangle _chipPrevRect;
        private Rectangle _chipNextRect;
        private bool _hasMoreChipsRight;

        // Touch swipe page-turn support
        private bool _swiping;
        private Point _swipeStart;
        private bool _swipeTriggered;

        public GrindingSpotWindow(GameScene scene, AutoWalkController autoWalk)
        {
            _scene = scene ?? throw new ArgumentNullException(nameof(scene));
            _autoWalk = autoWalk ?? throw new ArgumentNullException(nameof(autoWalk));

            AutoViewSize = false;
            Interactive = true;
            Visible = false;
            ControlSize = new Point(BaseWidth, BaseHeight);
            ViewSize = ControlSize;
            CenterOnScreen();
        }

        public override async Task Load()
        {
            await base.Load();
            await OrnateAssets.PreloadAsync(new[] { "Hud/Dark/icon_settings", "Emblems/settings" });
        }

        public void Show()
        {
            if (Status == GameControlStatus.NonInitialized)
                _ = Initialize();

            CenterOnScreen();
            RefreshForCurrentWorld(forceRebuild: true);
            Visible = true;
            BringToFront();
        }

        public void Hide()
        {
            Visible = false;
            _swiping = false;
            _pressHelperSettings = false;
            if (Scene?.FocusControl == this)
                Scene.FocusControl = null;
        }

        public void Toggle()
        {
            if (Visible) Hide();
            else Show();
        }

        protected override void OnScreenSizeChanged()
        {
            base.OnScreenSizeChanged();
            CenterOnScreen();
        }

        private void CenterOnScreen()
        {
            Point vs = UiScaler.VirtualSize;
            int w = Math.Min(BaseWidth, Math.Max(460, vs.X - 16));
            int h = Math.Min(BaseHeight, Math.Max(460, vs.Y - 16));
            ControlSize = new Point(w, h);
            ViewSize = ControlSize;
            X = Math.Max(8, (vs.X - w) / 2);
            Y = Math.Max(8, (vs.Y - h) / 2);
        }

        private Rectangle CloseRect => S6ClassicFrame.GetBuiltInCloseRect(DisplayRectangle);
        private Rectangle SortDistRect => new(DisplayRectangle.X + PadX, DisplayRectangle.Y + ToolbarY, 80, ToolbarH);
        private Rectangle SortLevelRect => new(DisplayRectangle.X + PadX + 86, DisplayRectangle.Y + ToolbarY, 80, ToolbarH);
        private Rectangle FilterZoneRect => new(DisplayRectangle.X + PadX + 180, DisplayRectangle.Y + ToolbarY, 80, ToolbarH);
        private Rectangle FilterMonsterRect => new(DisplayRectangle.X + PadX + 266, DisplayRectangle.Y + ToolbarY, 80, ToolbarH);
        private Rectangle HelperSettingsRect => new(AutoToggleRect.X - 116 - 10, DisplayRectangle.Y + ToolbarY, 116, ToolbarH);
        private Rectangle AutoToggleRect => new(DisplayRectangle.Right - PadX - 210, DisplayRectangle.Y + ToolbarY, 210, ToolbarH);
        private Rectangle ListWellRect => new(DisplayRectangle.X + PadX, DisplayRectangle.Y + ListTopY, DisplayRectangle.Width - PadX * 2, RowsPerPage * RowHeight);
        private Rectangle FooterRect => new(DisplayRectangle.X + PadX, DisplayRectangle.Bottom - BottomPad - FooterH, DisplayRectangle.Width - PadX * 2, FooterH);
        private Rectangle PrevPageRect => new(FooterRect.X, FooterRect.Y + 2, 118, FooterH - 4);
        private Rectangle NextPageRect => new(FooterRect.Right - 118, FooterRect.Y + 2, 118, FooterH - 4);

        private List<(string Label, int Count)> ActiveChips => _filterByZone ? _zoneChips : _monsterChips;

        private Rectangle GetRowRect(int visualIndex)
        {
            Rectangle well = ListWellRect;
            return new Rectangle(well.X + 2, well.Y + visualIndex * RowHeight, well.Width - 4, RowHeight);
        }

        private Rectangle GetActionButtonRect(Rectangle rowRect)
        {
            const int btnW = 74;
            const int btnH = 30;
            return new Rectangle(rowRect.Right - btnW - 6, rowRect.Y + (rowRect.Height - btnH) / 2, btnW, btnH);
        }

        private void RefreshForCurrentWorld(bool forceRebuild)
        {
            var world = _scene.World;
            if (world == null)
            {
                _cachedMapId = ushort.MaxValue;
                _bfsMapId = ushort.MaxValue;
                _allMapSpots = Array.Empty<GrindingSpot>();
                _zoneChips.Clear();
                _monsterChips.Clear();
                _filteredSpots.Clear();
                _spotWalkSteps.Clear();
                return;
            }

            bool mapChanged = world.MapId != _cachedMapId;
            if (mapChanged)
            {
                _cachedMapId = world.MapId;
                _allMapSpots = GrindingSpotCatalog.GetSpotsForMap(world.MapId);
                _selectedFilter = null;
                _pageIndex = 0;
                _chipStartIndex = 0;
                RebuildZoneChips();
                RebuildMonsterChips();
                _filterByZone = _zoneChips.Count >= 2;
            }

            bool bfsUpdated = EnsureWalkDistancesFresh(world, force: forceRebuild || mapChanged);
            if (mapChanged || forceRebuild || bfsUpdated)
            {
                RebuildFilteredSpots();
            }
        }

        private void RebuildZoneChips()
        {
            _zoneChips.Clear();
            var counts = new Dictionary<string, (int SpotCount, int MinLvl)>(StringComparer.Ordinal);
            for (int i = 0; i < _allMapSpots.Count; i++)
            {
                var spot = _allMapSpots[i];
                if (string.IsNullOrWhiteSpace(spot.Zone))
                    continue;

                if (counts.TryGetValue(spot.Zone, out var cur))
                    counts[spot.Zone] = (cur.SpotCount + 1, Math.Min(cur.MinLvl, spot.MinLevel));
                else
                    counts[spot.Zone] = (1, spot.MinLevel);
            }

            foreach (var kv in counts
                .OrderBy(k => ExtractZoneOrderKey(k.Key))
                .ThenBy(k => k.Value.MinLvl)
                .ThenBy(k => k.Key, StringComparer.Ordinal))
            {
                _zoneChips.Add((kv.Key, kv.Value.SpotCount));
            }
        }

        private static int ExtractZoneOrderKey(string zone)
        {
            if (string.IsNullOrEmpty(zone))
                return 9999;

            // Numbered floors/tiers such as 失落1..失落7, 地下1..地下3, 亚特1..亚特3, 废墟1..废墟3
            char last = zone[^1];
            if (last is >= '0' and <= '9')
                return last - '0';

            if (zone.Contains("入口") || zone.Contains("前段") || zone.Contains("前哨")) return 100;
            if (zone.Contains("中段") || zone.Contains("中区")) return 200;
            if (zone.Contains("后段")) return 300;
            if (zone.Contains("深处")) return 400;
            if (zone.Contains("殿")) return 500;
            return 250;
        }

        private void RebuildMonsterChips()
        {
            _monsterChips.Clear();
            var counts = new Dictionary<string, (int SpotCount, int MinLvl)>(StringComparer.Ordinal);
            for (int i = 0; i < _allMapSpots.Count; i++)
            {
                var spot = _allMapSpots[i];
                if (spot.MonsterTypes == null)
                    continue;

                for (int t = 0; t < spot.MonsterTypes.Length; t++)
                {
                    string mon = spot.MonsterTypes[t];
                    if (counts.TryGetValue(mon, out var cur))
                        counts[mon] = (cur.SpotCount + 1, Math.Min(cur.MinLvl, spot.MinLevel));
                    else
                        counts[mon] = (1, spot.MinLevel);
                }
            }

            foreach (var kv in counts.OrderBy(k => k.Value.MinLvl).ThenByDescending(k => k.Value.SpotCount).ThenBy(k => k.Key, StringComparer.Ordinal))
            {
                _monsterChips.Add((kv.Key, kv.Value.SpotCount));
            }
        }

        private bool EnsureWalkDistancesFresh(WorldControl world, bool force)
        {
            var hero = _scene.Hero;
            if (hero == null || world.Terrain == null || _allMapSpots.Count == 0)
            {
                _spotWalkSteps.Clear();
                return false;
            }

            int hx = Math.Clamp((int)MathF.Round(hero.Location.X), 0, 255);
            int hy = Math.Clamp((int)MathF.Round(hero.Location.Y), 0, 255);

            if (!force &&
                _bfsMapId == world.MapId &&
                Math.Abs(hx - _bfsOriginTile.X) <= 2 &&
                Math.Abs(hy - _bfsOriginTile.Y) <= 2)
            {
                return false;
            }

            _bfsMapId = world.MapId;
            _bfsOriginTile = new Point(hx, hy);
            Array.Fill(_bfsDist, -1);
            _spotWalkSteps.Clear();

            // Match Pathfinding.cs escape bridge when standing on a minor unwalkable border tile
            int startX = hx, startY = hy;
            if (!world.IsWalkable(new Vector2(startX, startY)))
            {
                bool foundStart = false;
                for (int r = 1; r <= 4 && !foundStart; r++)
                {
                    for (int dy = -r; dy <= r && !foundStart; dy++)
                    {
                        for (int dx = -r; dx <= r; dx++)
                        {
                            if (Math.Abs(dx) != r && Math.Abs(dy) != r)
                                continue;
                            int nx = hx + dx, ny = hy + dy;
                            if ((uint)nx < 256 && (uint)ny < 256 && world.IsWalkable(new Vector2(nx, ny)))
                            {
                                startX = nx;
                                startY = ny;
                                foundStart = true;
                                break;
                            }
                        }
                    }
                }

                if (!foundStart)
                    return true;
            }

            int head = 0, tail = 0;
            int startIdx = (startY << 8) | startX;
            _bfsDist[startIdx] = 0;
            _bfsQueue[tail++] = startIdx;

            while (head < tail)
            {
                int cur = _bfsQueue[head++];
                int cx = cur & 0xFF;
                int cy = cur >> 8;
                int nextDist = _bfsDist[cur] + 1;

                for (int d = 0; d < BfsDirs.Length; d++)
                {
                    int nx = cx + BfsDirs[d].Dx;
                    int ny = cy + BfsDirs[d].Dy;
                    if ((uint)nx >= 256 || (uint)ny >= 256)
                        continue;

                    int nIdx = (ny << 8) | nx;
                    if (_bfsDist[nIdx] >= 0)
                        continue;

                    if (!world.IsWalkable(new Vector2(nx, ny)))
                        continue;

                    _bfsDist[nIdx] = nextDist;
                    _bfsQueue[tail++] = nIdx;
                }
            }

            for (int i = 0; i < _allMapSpots.Count; i++)
            {
                var spot = _allMapSpots[i];
                int steps = ResolveSpotWalkSteps(spot.X, spot.Y);
                _spotWalkSteps[(spot.X, spot.Y)] = steps;
            }

            return true;
        }

        private int ResolveSpotWalkSteps(byte sx, byte sy)
        {
            int direct = _bfsDist[(sy << 8) | sx];
            if (direct >= 0)
                return direct;

            // Match AutoWalkController.FindNearestWalkableTile(radius = 4) when spot center sits on a pillar
            for (int r = 1; r <= 4; r++)
            {
                int best = int.MaxValue;
                for (int dy = -r; dy <= r; dy++)
                {
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (Math.Abs(dx) != r && Math.Abs(dy) != r)
                            continue;
                        int nx = sx + dx, ny = sy + dy;
                        if ((uint)nx < 256 && (uint)ny < 256)
                        {
                            int d = _bfsDist[(ny << 8) | nx];
                            if (d >= 0 && d < best)
                                best = d;
                        }
                    }
                }
                if (best < int.MaxValue)
                    return best;
            }

            return -1;
        }

        private int GetWalkSteps(GrindingSpot spot)
        {
            return _spotWalkSteps.TryGetValue((spot.X, spot.Y), out int steps) ? steps : -1;
        }

        private void RebuildFilteredSpots()
        {
            _filteredSpots.Clear();
            for (int i = 0; i < _allMapSpots.Count; i++)
            {
                var spot = _allMapSpots[i];
                if (_selectedFilter != null)
                {
                    if (_filterByZone)
                    {
                        if (!string.Equals(spot.Zone, _selectedFilter, StringComparison.Ordinal))
                            continue;
                    }
                    else
                    {
                        if (spot.MonsterTypes == null || Array.IndexOf(spot.MonsterTypes, _selectedFilter) < 0)
                            continue;
                    }
                }
                _filteredSpots.Add(spot);
            }

            Vector2 heroTile = _scene.Hero?.Location ?? Vector2.Zero;
            if (_sortByDistance)
            {
                _filteredSpots.Sort((a, b) =>
                {
                    int sa = GetWalkSteps(a);
                    int sb = GetWalkSteps(b);
                    bool ra = sa >= 0;
                    bool rb = sb >= 0;
                    if (ra != rb)
                        return ra ? -1 : 1; // Reachable on foot always first

                    if (ra)
                    {
                        int cmp = sa.CompareTo(sb);
                        if (cmp != 0) return cmp;
                    }
                    else
                    {
                        int zcmp = ExtractZoneOrderKey(a.Zone).CompareTo(ExtractZoneOrderKey(b.Zone));
                        if (zcmp != 0) return zcmp;
                        float da = Vector2.DistanceSquared(heroTile, new Vector2(a.X, a.Y));
                        float db = Vector2.DistanceSquared(heroTile, new Vector2(b.X, b.Y));
                        int dcmp = da.CompareTo(db);
                        if (dcmp != 0) return dcmp;
                    }

                    int ccmp = b.TotalCount.CompareTo(a.TotalCount);
                    return ccmp != 0 ? ccmp : a.MaxLevel.CompareTo(b.MaxLevel);
                });
            }
            else
            {
                _filteredSpots.Sort((a, b) =>
                {
                    int cmp = a.MaxLevel.CompareTo(b.MaxLevel);
                    if (cmp != 0) return cmp;
                    cmp = b.TotalCount.CompareTo(a.TotalCount);
                    if (cmp != 0) return cmp;
                    int sa = GetWalkSteps(a);
                    int sb = GetWalkSteps(b);
                    bool ra = sa >= 0;
                    bool rb = sb >= 0;
                    if (ra != rb) return ra ? -1 : 1;
                    if (ra) return sa.CompareTo(sb);
                    float da = Vector2.DistanceSquared(heroTile, new Vector2(a.X, a.Y));
                    float db = Vector2.DistanceSquared(heroTile, new Vector2(b.X, b.Y));
                    return da.CompareTo(db);
                });
            }

            int totalPages = Math.Max(1, (_filteredSpots.Count + RowsPerPage - 1) / RowsPerPage);
            _pageIndex = Math.Clamp(_pageIndex, 0, totalPages - 1);
        }

        private void LayoutFilterChips()
        {
            _visibleChipHits.Clear();
            _chipPrevRect = Rectangle.Empty;
            _chipNextRect = Rectangle.Empty;
            _hasMoreChipsRight = false;

            if (_allMapSpots.Count == 0)
                return;

            Rectangle frame = DisplayRectangle;
            int y = frame.Y + FilterY;
            int left = frame.X + PadX;
            int right = frame.Right - PadX;

            // Reserve space for "<" and ">" arrows when needed
            const int arrowW = 26;
            const int gap = 6;

            // Always show "全部(N)" pinned at the left
            string allLabel = $"全部({_allMapSpots.Count})";
            int allW = Math.Clamp((int)MathF.Ceiling(OrnateDraw.Measure(allLabel, 12.5f).X) + 18, 66, 108);
            _visibleChipHits.Add((new Rectangle(left, y, allW, FilterH), -2, allLabel));
            int curX = left + allW + gap;

            if (_chipStartIndex > 0)
            {
                _chipPrevRect = new Rectangle(curX, y, arrowW, FilterH);
                curX += arrowW + gap;
            }

            var chips = ActiveChips;
            int maxChipRight = right - arrowW - gap;
            for (int i = _chipStartIndex; i < chips.Count; i++)
            {
                var (chipText, count) = chips[i];
                string label = $"{chipText}({count})";
                int w = Math.Clamp((int)MathF.Ceiling(OrnateDraw.Measure(label, 12.5f).X) + 18, 64, 152);

                bool isLast = i == chips.Count - 1;
                int limit = isLast ? right : maxChipRight;
                if (curX + w > limit)
                {
                    _hasMoreChipsRight = true;
                    break;
                }

                _visibleChipHits.Add((new Rectangle(curX, y, w, FilterH), i, label));
                curX += w + gap;
            }

            if (_hasMoreChipsRight)
            {
                _chipNextRect = new Rectangle(right - arrowW, y, arrowW, FilterH);
            }
        }

        public override void Update(GameTime gameTime)
        {
            base.Update(gameTime);
            if (!Visible || Status != GameControlStatus.Ready)
                return;

            if (MuGame.Instance.Keyboard.IsKeyDown(Keys.Escape) &&
                MuGame.Instance.PrevKeyboard.IsKeyUp(Keys.Escape))
            {
                Hide();
                return;
            }

            RefreshForCurrentWorld(forceRebuild: false);
            LayoutFilterChips();
            HandleInput();
        }

        private void HandleInput()
        {
            OrnatePointer ptr = OrnatePointer.Capture();
            Point pos = ptr.Position;

            bool inFrame = DisplayRectangle.Contains(pos);
            if (inFrame && (ptr.Pressed || ptr.Down || ptr.Released))
            {
                Scene?.SetMouseInputConsumed();
            }

            _hoverClose = CloseRect.Contains(pos);
            _hoverSortDist = SortDistRect.Contains(pos);
            _hoverSortLevel = SortLevelRect.Contains(pos);
            _hoverFilterZone = _zoneChips.Count > 0 && FilterZoneRect.Contains(pos);
            _hoverFilterMonster = FilterMonsterRect.Contains(pos);
            _hoverHelperSettings = HelperSettingsRect.Contains(pos);
            _pressHelperSettings = _hoverHelperSettings && ptr.Down;
            _hoverAutoToggle = AutoToggleRect.Contains(pos);

            int totalPages = Math.Max(1, (_filteredSpots.Count + RowsPerPage - 1) / RowsPerPage);
            _hoverPrevPage = _pageIndex > 0 && PrevPageRect.Contains(pos);
            _hoverNextPage = _pageIndex < totalPages - 1 && NextPageRect.Contains(pos);

            _hoverChipPrev = !_chipPrevRect.IsEmpty && _chipPrevRect.Contains(pos);
            _hoverChipNext = !_chipNextRect.IsEmpty && _chipNextRect.Contains(pos);

            _hoveredChipIdx = -1;
            for (int i = 0; i < _visibleChipHits.Count; i++)
            {
                if (_visibleChipHits[i].Rect.Contains(pos))
                {
                    _hoveredChipIdx = _visibleChipHits[i].ChipIndex;
                    break;
                }
            }

            _hoveredRowVisual = -1;
            _hoveredActionVisual = -1;
            int pageStart = _pageIndex * RowsPerPage;
            int pageCount = Math.Min(RowsPerPage, Math.Max(0, _filteredSpots.Count - pageStart));
            for (int i = 0; i < pageCount; i++)
            {
                Rectangle rowRect = GetRowRect(i);
                if (!rowRect.Contains(pos))
                    continue;

                _hoveredRowVisual = i;
                if (GetActionButtonRect(rowRect).Contains(pos))
                    _hoveredActionVisual = i;
                break;
            }

            // Mouse wheel turns pages smoothly
            var mouse = MuGame.Instance.UiMouseState;
            var prev = MuGame.Instance.PrevUiMouseState;
            int wheel = mouse.ScrollWheelValue - prev.ScrollWheelValue;
            if (wheel != 0 && ListWellRect.Contains(pos))
            {
                _pageIndex = Math.Clamp(_pageIndex - Math.Sign(wheel), 0, totalPages - 1);
                Scene?.SetMouseInputConsumed();
            }

            // Touch vertical swipe inside list turns pages cleanly
            if (ptr.Pressed && ListWellRect.Contains(pos))
            {
                _swiping = true;
                _swipeStart = pos;
                _swipeTriggered = false;
            }
            else if (_swiping && ptr.Down)
            {
                int dy = pos.Y - _swipeStart.Y;
                if (!_swipeTriggered && Math.Abs(dy) >= 42)
                {
                    _swipeTriggered = true;
                    if (dy < 0 && _pageIndex < totalPages - 1)
                        _pageIndex++;
                    else if (dy > 0 && _pageIndex > 0)
                        _pageIndex--;
                }
            }

            if (!ptr.Released)
                return;

            bool consumedBySwipe = _swiping && _swipeTriggered;
            _swiping = false;
            _swipeTriggered = false;
            if (consumedBySwipe)
                return;

            if (_hoverClose)
            {
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                Hide();
                return;
            }

            if (_hoverSortDist)
            {
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                _sortByDistance = true;
                _pageIndex = 0;
                RebuildFilteredSpots();
                return;
            }

            if (_hoverSortLevel)
            {
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                _sortByDistance = false;
                _pageIndex = 0;
                RebuildFilteredSpots();
                return;
            }

            if (_hoverFilterZone)
            {
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                if (!_filterByZone)
                {
                    _filterByZone = true;
                    _selectedFilter = null;
                    _chipStartIndex = 0;
                    _pageIndex = 0;
                    RebuildFilteredSpots();
                }
                return;
            }

            if (_hoverFilterMonster)
            {
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                if (_filterByZone)
                {
                    _filterByZone = false;
                    _selectedFilter = null;
                    _chipStartIndex = 0;
                    _pageIndex = 0;
                    RebuildFilteredSpots();
                }
                return;
            }

            if (_hoverHelperSettings)
            {
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                Hide();
                _scene.OpenMuHelperSettings();
                return;
            }

            if (_hoverAutoToggle)
            {
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                _autoWalk.AutoStartHelperOnArrival = !_autoWalk.AutoStartHelperOnArrival;
                return;
            }

            if (_hoverChipPrev && _chipStartIndex > 0)
            {
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                _chipStartIndex = Math.Max(0, _chipStartIndex - 3);
                return;
            }

            var activeChips = ActiveChips;
            if (_hoverChipNext && _hasMoreChipsRight)
            {
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                _chipStartIndex = Math.Min(Math.Max(0, activeChips.Count - 1), _chipStartIndex + 3);
                return;
            }

            if (_hoveredChipIdx == -2)
            {
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                _selectedFilter = null;
                _pageIndex = 0;
                RebuildFilteredSpots();
                return;
            }

            if (_hoveredChipIdx >= 0 && _hoveredChipIdx < activeChips.Count)
            {
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                string picked = activeChips[_hoveredChipIdx].Label;
                _selectedFilter = string.Equals(_selectedFilter, picked, StringComparison.Ordinal) ? null : picked;
                _pageIndex = 0;
                RebuildFilteredSpots();
                return;
            }

            if (_hoverPrevPage && _pageIndex > 0)
            {
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                _pageIndex--;
                return;
            }

            if (_hoverNextPage && _pageIndex < totalPages - 1)
            {
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                _pageIndex++;
                return;
            }

            if (_hoveredRowVisual >= 0)
            {
                int actualIdx = pageStart + _hoveredRowVisual;
                if (actualIdx >= 0 && actualIdx < _filteredSpots.Count)
                {
                    var spot = _filteredSpots[actualIdx];
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");

                    if (IsActiveSpot(spot))
                    {
                        _autoWalk.Cancel("已手动取消自动寻路。", toast: false);
                    }
                    else
                    {
                        _autoWalk.StartToSpot(spot);
                        Hide();
                    }
                }
            }
        }

        private bool IsActiveSpot(GrindingSpot spot)
        {
            return _autoWalk.IsActive &&
                   _autoWalk.ActiveSpot.HasValue &&
                   _autoWalk.ActiveSpot.Value.X == spot.X &&
                   _autoWalk.ActiveSpot.Value.Y == spot.Y;
        }

        public override void Draw(GameTime gameTime)
        {
            if (!Visible || Status != GameControlStatus.Ready)
                return;

            SpriteBatch? sb = GraphicsManager.Instance?.Sprite;
            Texture2D? pixel = GraphicsManager.Instance?.Pixel;
            if (sb == null || pixel == null)
                return;

            SpriteBatchScope? scope = null;
            if (!SpriteBatchScope.BatchIsBegun)
            {
                scope = new SpriteBatchScope(
                    sb,
                    SpriteSortMode.Deferred,
                    BlendState.AlphaBlend,
                    GraphicsManager.GetQualityLinearSamplerState(),
                    transform: UiScaler.SpriteTransform);
            }

            try
            {
                float alpha = Alpha;
                Rectangle frame = DisplayRectangle;

                // 1. Ornate MU Window Frame
                OrnateDraw.Window(sb, frame, alpha);

                // 2. Toolbar: Sort Pills + Filter Mode Pills + Auto-Helper Toggle
                DrawFilterPill(sb, pixel, SortDistRect, "按距离", selected: _sortByDistance, hover: _hoverSortDist, alpha);
                DrawFilterPill(sb, pixel, SortLevelRect, "按等级", selected: !_sortByDistance, hover: _hoverSortLevel, alpha);
                if (_zoneChips.Count > 0)
                {
                    DrawFilterPill(sb, pixel, FilterZoneRect, "按位置", selected: _filterByZone, hover: _hoverFilterZone, alpha);
                    DrawFilterPill(sb, pixel, FilterMonsterRect, "按怪物", selected: !_filterByZone, hover: _hoverFilterMonster, alpha);
                }
                DrawHelperSettingsButton(sb, pixel, HelperSettingsRect, _hoverHelperSettings, _pressHelperSettings, alpha);
                DrawAutoHelperToggle(sb, pixel, AutoToggleRect, _autoWalk.AutoStartHelperOnArrival, _hoverAutoToggle, alpha);

                // 3. Monster Filter Chip Bar
                DrawMonsterChips(sb, pixel, alpha);

                // 4. Recessed List Table Well + Column Headers
                DrawTableHeader(sb, frame, alpha);

                Rectangle well = ListWellRect;
                Rectangle outerWell = well;
                outerWell.Inflate(3, 3);
                OrnateDraw.Inset(sb, outerWell, alpha, 0.56f);
                UiDrawHelper.DrawBorder(sb, new Rectangle(outerWell.X - 1, outerWell.Y - 1, outerWell.Width + 2, outerWell.Height + 2), OrnateItemUi.Rim * (0.9f * alpha));

                if (_filteredSpots.Count == 0)
                {
                    string emptyMsg = _allMapSpots.Count == 0
                        ? "当前地图暂无小册子刷怪点数据"
                        : "当前筛选条件下暂无挂机点";
                    OrnateDraw.TextCentered(sb, emptyMsg, well, 15f, OrnateStyle.TextMuted, alpha);
                }
                else
                {
                    DrawSpotRows(sb, pixel, gameTime, alpha);
                }

                // 5. Pager Footer
                DrawPagerFooter(sb, alpha);

                // 6. Close Button & Ornate Title Plaque (drawn last so plaque sits atop border)
                OrnateWidgets.CloseButton(sb, CloseRect, _hoverClose, alpha);

                string rawMap = _scene.World?.Name ?? string.Empty;
                string zhMap = Loc.IsChinese && !string.IsNullOrWhiteSpace(rawMap) ? Loc.MapName(rawMap) : rawMap;
                string title = string.IsNullOrWhiteSpace(zhMap) ? "挂点寻路" : $"挂点寻路 · {zhMap}";
                OrnateDraw.TitlePlaque(sb, title, frame.Center.X, frame.Y + 2, 40, alpha);
            }
            finally
            {
                scope?.Dispose();
            }
        }

        private void DrawMonsterChips(SpriteBatch sb, Texture2D pixel, float alpha)
        {
            var chips = ActiveChips;
            for (int i = 0; i < _visibleChipHits.Count; i++)
            {
                var (rect, chipIdx, label) = _visibleChipHits[i];
                bool selected = chipIdx == -2
                    ? _selectedFilter == null
                    : (chipIdx >= 0 && chipIdx < chips.Count &&
                       string.Equals(_selectedFilter, chips[chipIdx].Label, StringComparison.Ordinal));
                bool hover = _hoveredChipIdx == chipIdx;
                DrawFilterPill(sb, pixel, rect, label, selected, hover, alpha, fontSize: 12.5f);
            }

            if (!_chipPrevRect.IsEmpty)
                DrawFilterPill(sb, pixel, _chipPrevRect, "<", selected: false, hover: _hoverChipPrev, alpha, fontSize: 13f);
            if (!_chipNextRect.IsEmpty)
                DrawFilterPill(sb, pixel, _chipNextRect, ">", selected: false, hover: _hoverChipNext, alpha, fontSize: 13f);
        }

        private void DrawTableHeader(SpriteBatch sb, Rectangle frame, float alpha)
        {
            Rectangle well = ListWellRect;
            int y = frame.Y + TableHeaderY;
            var colZone = new Rectangle(well.X + 24, y, 76, TableHeaderH);
            var colMon = new Rectangle(well.X + 108, y, Math.Max(80, well.Width - 446), TableHeaderH);
            var colQty = new Rectangle(well.Right - 332, y, 46, TableHeaderH);
            var colLvl = new Rectangle(well.Right - 282, y, 68, TableHeaderH);
            var colPos = new Rectangle(well.Right - 210, y, 74, TableHeaderH);
            var colDist = new Rectangle(well.Right - 132, y, 48, TableHeaderH);
            var colAct = new Rectangle(well.Right - 82, y, 74, TableHeaderH);

            OrnateDraw.TextCentered(sb, "位置", colZone, 12.5f, OrnateStyle.GoldDim, alpha, bold: true);
            OrnateDraw.TextLeft(sb, "刷怪组合（小册子全点位）", colMon, 12.5f, OrnateStyle.GoldDim, alpha, bold: true);
            OrnateDraw.TextCentered(sb, "数量", colQty, 12.5f, OrnateStyle.GoldDim, alpha, bold: true);
            OrnateDraw.TextCentered(sb, "等级", colLvl, 12.5f, OrnateStyle.GoldDim, alpha, bold: true);
            OrnateDraw.TextCentered(sb, "坐标", colPos, 12.5f, OrnateStyle.GoldDim, alpha, bold: true);
            OrnateDraw.TextCentered(sb, "距离", colDist, 12.5f, OrnateStyle.GoldDim, alpha, bold: true);
            OrnateDraw.TextCentered(sb, "操作", colAct, 12.5f, OrnateStyle.GoldDim, alpha, bold: true);
        }

        private void DrawSpotRows(SpriteBatch sb, Texture2D pixel, GameTime gameTime, float alpha)
        {
            int pageStart = _pageIndex * RowsPerPage;
            int pageCount = Math.Min(RowsPerPage, Math.Max(0, _filteredSpots.Count - pageStart));
            float pulse = 0.55f + 0.45f * MathF.Sin((float)gameTime.TotalGameTime.TotalSeconds * 5f);

            for (int i = 0; i < pageCount; i++)
            {
                int actualIdx = pageStart + i;
                var spot = _filteredSpots[actualIdx];
                Rectangle row = GetRowRect(i);
                bool hover = i == _hoveredRowVisual;
                bool active = IsActiveSpot(spot);

                OrnateWidgets.RowBackground(sb, row, actualIdx, hover || active, alpha);
                if (active)
                {
                    sb.Draw(pixel, row, new Color(46, 92, 62, 56) * alpha);
                    UiDrawHelper.DrawBorder(sb, row, new Color(110, 232, 152) * ((0.65f + 0.35f * pulse) * alpha), 1);
                }
                else if (hover)
                {
                    UiDrawHelper.DrawBorder(sb, row, OrnateStyle.Gold * (0.65f * alpha), 1);
                }

                // Diamond marker on left
                Color dotColor = active ? new Color(102, 232, 148) : (spot.TotalCount >= 6 ? new Color(255, 206, 84) : OrnateStyle.GoldDim);
                DrawDiamond(sb, pixel, new Point(row.X + 12, row.Center.Y), 4, dotColor * alpha);

                // Column rects aligned with DrawTableHeader
                Rectangle well = ListWellRect;
                var colZone = new Rectangle(well.X + 24, row.Y + (row.Height - 26) / 2, 76, 26);
                var colMon = new Rectangle(well.X + 108, row.Y, Math.Max(80, well.Width - 446), row.Height);
                var colQty = new Rectangle(well.Right - 332, row.Y, 46, row.Height);
                var colLvl = new Rectangle(well.Right - 282, row.Y, 68, row.Height);
                var colPos = new Rectangle(well.Right - 210, row.Y, 74, row.Height);
                var colDist = new Rectangle(well.Right - 132, row.Y, 48, row.Height);

                // Sub-zone / floor badge (e.g. 失落1..失落7, 地下1..3, 亚特1..3, 废墟1..3)
                string zoneText = string.IsNullOrWhiteSpace(spot.Zone) ? "主区" : spot.Zone;
                DrawZoneBadge(sb, colZone, zoneText, active, alpha);

                float monSize = OrnateDraw.FitSize(spot.Monsters, 14f, colMon.Width, 11f);
                Color monColor = active ? new Color(160, 250, 192) : (hover ? Color.White : OrnateStyle.TextLight);
                OrnateDraw.TextLeft(sb, spot.Monsters, colMon, monSize, monColor, alpha, bold: hover || active);

                Color qtyColor = spot.TotalCount >= 6 ? new Color(255, 206, 98) : OrnateStyle.GoldDim;
                OrnateDraw.TextCentered(sb, $"{spot.TotalCount}只", colQty, 13.5f, qtyColor, alpha, bold: spot.TotalCount >= 6);

                string lvlStr = spot.MinLevel == spot.MaxLevel ? $"Lv.{spot.MinLevel}" : $"{spot.MinLevel}-{spot.MaxLevel}";
                OrnateDraw.TextCentered(sb, lvlStr, colLvl, 12.5f, OrnateStyle.TextMuted, alpha);

                OrnateDraw.TextCentered(sb, $"({spot.X},{spot.Y})", colPos, 12.5f, new Color(224, 218, 204), alpha);

                int walkSteps = active ? _autoWalk.RemainingTiles : GetWalkSteps(spot);
                if (walkSteps >= 0)
                {
                    Color distColor = walkSteps <= 55
                        ? new Color(112, 232, 168)
                        : (walkSteps <= 130 ? new Color(242, 208, 128) : OrnateStyle.TextMuted);
                    OrnateDraw.TextCentered(sb, $"{walkSteps}格", colDist, 12.5f, distColor, alpha);
                }
                else
                {
                    OrnateDraw.TextCentered(sb, "需传送", colDist, 11.5f, new Color(188, 152, 108), alpha);
                }

                // Action button
                Rectangle btnRect = GetActionButtonRect(row);
                bool btnHover = i == _hoveredActionVisual || hover;
                DrawRowActionButton(sb, pixel, btnRect, active ? "取消" : "前往", isCancel: active, hover: btnHover, alpha);
            }
        }

        private static void DrawZoneBadge(SpriteBatch sb, Rectangle rect, string zone, bool active, float alpha)
        {
            Color bgTop = active ? new Color(34, 82, 56, 236) : new Color(30, 44, 62, 230);
            Color bgBot = active ? new Color(18, 48, 32, 242) : new Color(18, 26, 38, 238);
            Color border = active ? new Color(110, 232, 152) : new Color(108, 158, 206);
            Color text = active ? new Color(180, 255, 208) : new Color(172, 222, 255);

            UiDrawHelper.DrawVerticalGradient(sb, rect, bgTop * alpha, bgBot * alpha, 4);
            UiDrawHelper.DrawBorder(sb, rect, border * (0.85f * alpha), 1);

            float fit = OrnateDraw.FitSize(zone, 12.5f, rect.Width - 6, 10f);
            OrnateDraw.TextCentered(sb, zone, rect, fit, text, alpha, bold: true);
        }

        private void DrawPagerFooter(SpriteBatch sb, float alpha)
        {
            int totalPages = Math.Max(1, (_filteredSpots.Count + RowsPerPage - 1) / RowsPerPage);
            bool canPrev = _pageIndex > 0;
            bool canNext = _pageIndex < totalPages - 1;

            OrnateWidgets.Button(sb, PrevPageRect, "< 上一页", new WidgetState(Hover: _hoverPrevPage, Disabled: !canPrev), alpha, overhang: 0.4f);
            OrnateWidgets.Button(sb, NextPageRect, "下一页 >", new WidgetState(Hover: _hoverNextPage, Disabled: !canNext), alpha, overhang: 0.4f);

            string summary = _selectedFilter == null
                ? $"第 {_pageIndex + 1} / {totalPages} 页 · 共 {_filteredSpots.Count} 个挂点"
                : $"第 {_pageIndex + 1} / {totalPages} 页 · 「{_selectedFilter}」共 {_filteredSpots.Count} 处";
            OrnateDraw.TextCentered(sb, summary, FooterRect, 13.5f, OrnateStyle.GoldDim, alpha, bold: true);
        }

        private static void DrawFilterPill(SpriteBatch sb, Texture2D pixel, Rectangle rect, string label, bool selected, bool hover, float alpha, float fontSize = 13f)
        {
            Color bgTop = selected
                ? new Color(86, 62, 28, 236)
                : hover ? new Color(56, 46, 34, 224) : new Color(26, 23, 20, 210);
            Color bgBot = selected
                ? new Color(46, 32, 14, 242)
                : hover ? new Color(32, 26, 20, 232) : new Color(14, 13, 12, 224);
            Color border = selected
                ? OrnateStyle.Gold
                : hover ? new Color(188, 152, 86) : new Color(96, 80, 54);
            Color text = selected ? Color.White : (hover ? OrnateStyle.Gold : OrnateStyle.TextLight);

            UiDrawHelper.DrawVerticalGradient(sb, rect, bgTop * alpha, bgBot * alpha, 6);
            UiDrawHelper.DrawBorder(sb, rect, border * (0.9f * alpha), 1);

            float fit = OrnateDraw.FitSize(label, fontSize, rect.Width - 10, 10.5f);
            OrnateDraw.TextCentered(sb, label, rect, fit, text, alpha, bold: selected);
        }

        private static void DrawHelperSettingsButton(SpriteBatch sb, Texture2D pixel, Rectangle rect, bool hover, bool pressed, float alpha)
        {
            // Drop shadow beneath the raised 3D button
            int shadowOffset = pressed ? 1 : 3;
            sb.Draw(pixel, new Rectangle(rect.X + 1, rect.Y + shadowOffset, rect.Width, rect.Height), Color.Black * (0.62f * alpha));
            sb.Draw(pixel, new Rectangle(rect.X + 2, rect.Y + shadowOffset + 1, Math.Max(1, rect.Width - 2), rect.Height), Color.Black * (0.34f * alpha));

            // Tactile 1px press depression
            Rectangle drawRect = pressed ? new Rectangle(rect.X, rect.Y + 1, rect.Width, rect.Height) : rect;

            // Deep dark outer well rim for strong separation against window stone
            var outer = new Rectangle(drawRect.X - 1, drawRect.Y - 1, drawRect.Width + 2, drawRect.Height + 2);
            UiDrawHelper.DrawBorder(sb, outer, Color.Black * (0.85f * alpha), 1);

            // Warm 3D bronze-gold metallic gradient body
            Color topCol = pressed
                ? new Color(76, 54, 24, 245)
                : hover
                    ? new Color(168, 122, 48, 248)
                    : new Color(132, 94, 36, 244);
            Color botCol = pressed
                ? new Color(112, 82, 34, 248)
                : hover
                    ? new Color(74, 50, 18, 250)
                    : new Color(52, 36, 14, 248);
            UiDrawHelper.DrawVerticalGradient(sb, drawRect, topCol * alpha, botCol * alpha, 8);

            // Inner 3D bevel highlights & shadows (inverted when pressed)
            int innerW = Math.Max(1, drawRect.Width - 2);
            int innerH = Math.Max(1, drawRect.Height - 2);
            if (!pressed)
            {
                // Upper specular bevel lip + subtle left rim light
                sb.Draw(pixel, new Rectangle(drawRect.X + 1, drawRect.Y + 1, innerW, 1), new Color(255, 236, 168) * ((hover ? 0.65f : 0.48f) * alpha));
                sb.Draw(pixel, new Rectangle(drawRect.X + 2, drawRect.Y + 2, Math.Max(1, innerW - 2), 1), new Color(255, 222, 138) * ((hover ? 0.28f : 0.18f) * alpha));
                sb.Draw(pixel, new Rectangle(drawRect.X + 1, drawRect.Y + 2, 1, Math.Max(1, innerH - 2)), new Color(255, 226, 148) * (0.28f * alpha));

                // Lower & right shaded bevel edges
                sb.Draw(pixel, new Rectangle(drawRect.X + 1, drawRect.Bottom - 2, innerW, 1), Color.Black * (0.62f * alpha));
                sb.Draw(pixel, new Rectangle(drawRect.X + 2, drawRect.Bottom - 3, Math.Max(1, innerW - 2), 1), new Color(24, 16, 6) * (0.45f * alpha));
                sb.Draw(pixel, new Rectangle(drawRect.Right - 2, drawRect.Y + 2, 1, Math.Max(1, innerH - 2)), Color.Black * (0.48f * alpha));
            }
            else
            {
                // Sunken pressed inner shadow on top/left, faint lip at bottom
                sb.Draw(pixel, new Rectangle(drawRect.X + 1, drawRect.Y + 1, innerW, 2), Color.Black * (0.58f * alpha));
                sb.Draw(pixel, new Rectangle(drawRect.X + 1, drawRect.Y + 1, 1, innerH), Color.Black * (0.42f * alpha));
                sb.Draw(pixel, new Rectangle(drawRect.X + 1, drawRect.Bottom - 2, innerW, 1), new Color(235, 196, 118) * (0.32f * alpha));
            }

            // Crisp antique-gold rim border + corner bronze/gold rivets
            Color rimCol = hover
                ? new Color(255, 228, 136)
                : pressed
                    ? new Color(214, 170, 82)
                    : new Color(234, 186, 92);
            UiDrawHelper.DrawBorder(sb, drawRect, rimCol * (0.96f * alpha), 1);

            Color rivetCol = (hover ? new Color(255, 242, 188) : new Color(255, 214, 124)) * (0.92f * alpha);
            sb.Draw(pixel, new Rectangle(drawRect.X + 2, drawRect.Y + 2, 2, 2), rivetCol);
            sb.Draw(pixel, new Rectangle(drawRect.Right - 4, drawRect.Y + 2, 2, 2), rivetCol);
            sb.Draw(pixel, new Rectangle(drawRect.X + 2, drawRect.Bottom - 4, 2, 2), rivetCol);
            sb.Draw(pixel, new Rectangle(drawRect.Right - 4, drawRect.Bottom - 4, 2, 2), rivetCol);

            // Gear icon on left + bold label
            const int iconSize = 18;
            var iconRect = new Rectangle(drawRect.X + 11, drawRect.Center.Y - iconSize / 2, iconSize, iconSize);
            Texture2D? gear = OrnateAssets.Get("Hud/Dark/icon_settings") ?? OrnateAssets.Emblem("settings");
            if (gear != null && !gear.IsDisposed)
            {
                sb.Draw(gear, new Rectangle(iconRect.X + 1, iconRect.Y + 1, iconSize, iconSize), Color.Black * (0.65f * alpha));
                sb.Draw(gear, iconRect, (hover ? Color.White : new Color(255, 240, 198)) * alpha);
            }

            int textX = gear != null && !gear.IsDisposed ? iconRect.Right + 5 : drawRect.X + 8;
            var textRect = new Rectangle(textX, drawRect.Y, Math.Max(20, drawRect.Right - textX - 8), drawRect.Height);
            Color textCol = hover ? Color.White : new Color(255, 242, 200);
            float fit = OrnateDraw.FitSize("助手设置", 13.5f, textRect.Width, 10.5f);
            OrnateDraw.TextCentered(sb, "助手设置", textRect, fit, textCol, alpha, bold: true);
        }

        private static void DrawAutoHelperToggle(SpriteBatch sb, Texture2D pixel, Rectangle rect, bool enabled, bool hover, float alpha)
        {
            Color bgTop = enabled ? new Color(28, 56, 38, 226) : new Color(26, 23, 20, 210);
            Color bgBot = enabled ? new Color(16, 34, 24, 236) : new Color(14, 13, 12, 224);
            Color border = enabled ? new Color(102, 214, 142) : (hover ? OrnateStyle.GoldDim : new Color(96, 80, 54));

            UiDrawHelper.DrawVerticalGradient(sb, rect, bgTop * alpha, bgBot * alpha, 6);
            UiDrawHelper.DrawBorder(sb, rect, border * (0.9f * alpha), 1);

            int box = 16;
            var checkRect = new Rectangle(rect.X + 10, rect.Center.Y - box / 2, box, box);
            sb.Draw(pixel, checkRect, new Color(12, 16, 14, 240) * alpha);
            UiDrawHelper.DrawBorder(sb, checkRect, (enabled ? new Color(110, 236, 152) : OrnateStyle.GoldDim) * alpha, 1);
            if (enabled)
            {
                sb.Draw(pixel, new Rectangle(checkRect.X + 3, checkRect.Y + 3, box - 6, box - 6), new Color(106, 234, 148) * alpha);
            }

            var textArea = new Rectangle(checkRect.Right + 8, rect.Y, rect.Right - checkRect.Right - 14, rect.Height);
            OrnateDraw.TextLeft(sb, "到达挂点后自动开挂", textArea, 13f, enabled ? Color.White : OrnateStyle.TextMuted, alpha, bold: enabled);
        }

        private static void DrawRowActionButton(SpriteBatch sb, Texture2D pixel, Rectangle rect, string label, bool isCancel, bool hover, float alpha)
        {
            Color top = isCancel
                ? (hover ? new Color(156, 48, 48, 242) : new Color(118, 36, 36, 236))
                : (hover ? new Color(56, 118, 76, 242) : new Color(36, 84, 54, 232));
            Color bot = isCancel
                ? new Color(68, 18, 18, 244)
                : new Color(20, 50, 32, 242);
            Color border = isCancel
                ? new Color(236, 112, 112)
                : (hover ? new Color(142, 246, 174) : new Color(102, 206, 138));

            UiDrawHelper.DrawVerticalGradient(sb, rect, top * alpha, bot * alpha, 6);
            UiDrawHelper.DrawBorder(sb, rect, border * (0.95f * alpha), 1);
            OrnateDraw.TextCentered(sb, label, rect, 13.5f, Color.White, alpha, bold: true);
        }

        private static void DrawDiamond(SpriteBatch sb, Texture2D pixel, Point center, int radius, Color color)
        {
            for (int y = -radius; y <= radius; y++)
            {
                int half = radius - Math.Abs(y);
                sb.Draw(pixel, new Rectangle(center.X - half, center.Y + y, half * 2 + 1, 1), color);
            }
        }
    }
}
