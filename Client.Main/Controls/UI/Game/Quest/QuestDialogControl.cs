using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Client.Main.Controllers;
using Client.Main.Core.Client;
using Client.Main.Core.Utilities;
using Client.Main.Controls.UI.Common;
using Client.Main.Controls.UI.Game.Common;
using Client.Main.Helpers;
using Client.Main.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using MUnique.OpenMU.Network.Packets;

namespace Client.Main.Controls.UI.Game.Quest
{
    /// <summary>
    /// Authentic MU Season 6 classic quest / class-change dialog control using S6ClassicFrame assets.
    /// </summary>
    public class QuestDialogControl : UIControl
    {
        // ═══════════════════════════════════════════════════════════════
        // WINDOW DIMENSIONS (S6 Classic Frame)
        // ═══════════════════════════════════════════════════════════════
        private const int WINDOW_WIDTH = 360;
        private const int MIN_WINDOW_HEIGHT = 420;
        private const int MAX_WINDOW_HEIGHT = 644;
        private const int HEADER_HEIGHT = 62;
        private const int SECTION_SPACING = 8;
        private const int PANEL_PADDING = 14;
        private const int BUTTON_HEIGHT = 32;
        private const int BUTTON_WIDTH = 96;
        private const int BUTTON_GAP = 16;

        // Font scales
        private const float FONT_SCALE_BODY = 0.36f;
        private const float FONT_SCALE_HEADER = 0.36f;

        // ═══════════════════════════════════════════════════════════════
        // MODERN DARK THEME (muonline-ui-design skill)
        // ═══════════════════════════════════════════════════════════════
        private static class Theme
        {
            // Background layers (5 levels for depth)
            public static Color BgDarkest => ModernHudTheme.BgDarkest;
            public static Color BgDark => ModernHudTheme.BgDark;
            public static Color BgMid => ModernHudTheme.BgMid;
            public static Color BgLight => ModernHudTheme.BgLight;
            public static Color BgLighter => ModernHudTheme.BgLighter;

            // Primary Accent - Warm Gold (MU signature color)
            public static Color Accent => ModernHudTheme.Accent;
            public static Color AccentBright => ModernHudTheme.AccentBright;
            public static Color AccentDim => ModernHudTheme.AccentDim;
            public static Color AccentGlow => ModernHudTheme.AccentGlow;

            // Secondary accent - Cool Blue
            public static Color Secondary => ModernHudTheme.Secondary;
            public static Color SecondaryBright => ModernHudTheme.SecondaryBright;
            public static Color SecondaryDim => ModernHudTheme.SecondaryDim;

            // Borders (3 levels)
            public static Color BorderOuter => ModernHudTheme.BorderOuter;
            public static Color BorderInner => ModernHudTheme.BorderInner;
            public static Color BorderHighlight => ModernHudTheme.BorderHighlight;

            // Interactive Elements
            public static Color SlotBg => ModernHudTheme.SlotBg;
            public static Color SlotBorder => ModernHudTheme.SlotBorder;
            public static Color SlotHover => ModernHudTheme.SlotHover;
            public static Color SlotSelected => ModernHudTheme.SlotSelected;

            // Text (4 levels)
            public static Color TextWhite => ModernHudTheme.TextWhite;
            public static Color TextGold => ModernHudTheme.TextGold;
            public static Color TextGray => ModernHudTheme.TextGray;
            public static Color TextDark => ModernHudTheme.TextDark;

            // Status colors
            public static Color Success => ModernHudTheme.Success;
            public static Color Warning => ModernHudTheme.Warning;
            public static Color Danger => ModernHudTheme.Danger;
        }

        // ═══════════════════════════════════════════════════════════════
        // QUEST DATA STRUCTURES
        // ═══════════════════════════════════════════════════════════════

        public sealed class QuestRequirement
        {
            public string Label { get; init; }
            public string CurrentValue { get; init; }
            public string RequiredValue { get; init; }
            public bool IsMet { get; init; }
        }

        public sealed class QuestItem
        {
            public string Name { get; init; }
            public byte Group { get; init; }
            public short Id { get; init; }
            public int RequiredLevel { get; init; } = -1;
            public int RequiredCount { get; init; } = 1;
            public int CurrentCount { get; set; }
            public bool IsMet => CurrentCount >= RequiredCount;
        }

        public sealed class QuestData
        {
            public byte QuestIndex { get; init; }
            public string Title { get; init; }
            public string NpcName { get; init; }
            public string Description { get; init; }
            public string StateText { get; init; }
            public LegacyQuestState State { get; init; }
            public List<QuestRequirement> Requirements { get; init; } = new();
            public List<QuestItem> RequiredItems { get; init; } = new();
            public bool CanProceed { get; init; }
            public string BlockReason { get; init; }
        }

        // ═══════════════════════════════════════════════════════════════
        // FIELDS
        // ═══════════════════════════════════════════════════════════════

        private static QuestDialogControl _instance;
        private static readonly ILogger _logger = MuGame.AppLoggerFactory?.CreateLogger<QuestDialogControl>();

        private RenderTarget2D _staticSurface;
        private bool _staticSurfaceDirty = true;
        private SpriteFont _font;

        private Rectangle _headerRect;
        private Rectangle _closeButtonRect;
        private Rectangle _contentRect;
        private Rectangle _requirementsRect;
        private Rectangle _itemsRect;
        private Rectangle _footerRect;
        private Rectangle _acceptButtonRect;
        private Rectangle _rejectButtonRect;

        private bool _closeHovered;
        private bool _acceptHovered;
        private bool _rejectHovered;
        private bool _acceptPressed;
        private bool _rejectPressed;
        private int _contentHeight = 100;
        private bool _mouseCaptured;
        private bool _isDragging;
        private Point _dragOffset;
        private DateTime _lastClickTime = DateTime.MinValue;

        private QuestData _questData;
        private int _calculatedHeight;
        private bool _infoOnly;

        public event Action Accepted;
        public event Action Rejected;
        public event Action DialogClosed;

        // ═══════════════════════════════════════════════════════════════
        // CONSTRUCTOR
        // ═══════════════════════════════════════════════════════════════

        private QuestDialogControl()
        {
            Interactive = true;
            Visible = false;
            Align = ControlAlign.HorizontalCenter | ControlAlign.VerticalCenter;
            AutoViewSize = false;

            _calculatedHeight = MIN_WINDOW_HEIGHT;
            ControlSize = new Point(WINDOW_WIDTH, _calculatedHeight);
            ViewSize = ControlSize;

            BuildLayoutMetrics();
        }

        public override bool NonDisposable => true;
        public static QuestDialogControl Instance => _instance ??= new QuestDialogControl();

        // ═══════════════════════════════════════════════════════════════
        // LIFECYCLE
        // ═══════════════════════════════════════════════════════════════

        public override async Task Load()
        {
            await base.Load();
            _font = GraphicsManager.Instance.Font;
            await S6ClassicFrame.EnsureLoadedAsync();
            InvalidateStaticSurface();
        }

        public override void Update(GameTime gameTime)
        {
            if (!Visible) return;
            base.Update(gameTime);

            if (MuGame.Instance.Keyboard.IsKeyDown(Keys.Escape) &&
                MuGame.Instance.PrevKeyboard.IsKeyUp(Keys.Escape))
            {
                Close();
                return;
            }

            Point mousePos = MuGame.Instance.UiMouseState.Position;
            UpdateHoverStates(mousePos);
            HandleWindowDrag(mousePos);
            HandleButtonClicks(mousePos);

            if (_mouseCaptured && MuGame.Instance.UiMouseState.LeftButton == ButtonState.Pressed)
            {
                Scene?.SetMouseInputConsumed();
            }
        }

        public override void Draw(GameTime gameTime)
        {
            if (!Visible || Status != GameControlStatus.Ready) return;

            EnsureStaticSurface();

            var sb = GraphicsManager.Instance.Sprite;
            using var scope = new SpriteBatchScope(
                sb, SpriteSortMode.Deferred, BlendState.AlphaBlend,
                GraphicsManager.GetQualityLinearSamplerState(),
                transform: UiScaler.SpriteTransform);

            sb.Draw(_staticSurface, DisplayRectangle, Color.White * Alpha);
            DrawDynamicContent(sb);
        }

        public override void Dispose()
        {
            base.Dispose();
            Client.Main.Graphics.UiRenderTargetPool.Return(_staticSurface);
            _staticSurface = null;
        }

        // ═══════════════════════════════════════════════════════════════
        // PUBLIC API
        // ═══════════════════════════════════════════════════════════════

        public void ShowQuest(QuestData data, bool canProceed, Action onAccept = null, Action onReject = null)
        {
            _questData = data;
            _infoOnly = !canProceed;

            Accepted = null;
            Rejected = null;

            if (onAccept != null) Accepted += onAccept;
            if (onReject != null) Rejected += onReject;

            if (S6ClassicFrame.Back == null)
            {
                _ = S6ClassicFrame.EnsureLoadedAsync().ContinueWith(_ =>
                    MuGame.ScheduleOnMainThread(InvalidateStaticSurface));
            }

            RecalculateLayout();

            Align = ControlAlign.HorizontalCenter | ControlAlign.VerticalCenter;
            ForceAlignNow();
            Align = ControlAlign.None;

            Visible = true;
            BringToFront();
            Scene.FocusControl = this;

            InvalidateStaticSurface();
        }

        public void ShowInfo(QuestData data)
        {
            ShowQuest(data, canProceed: false);
        }

        public void Close()
        {
            Visible = false;
            if (Scene?.FocusControl == this)
            {
                Scene.FocusControl = null;
            }
            DialogClosed?.Invoke();
        }

        // ═══════════════════════════════════════════════════════════════
        // LAYOUT
        // ═══════════════════════════════════════════════════════════════

        private void RecalculateLayout()
        {
            if (_font == null) _font = GraphicsManager.Instance.Font;
            if (_font == null) return;

            int y = HEADER_HEIGHT + SECTION_SPACING;
            int lineHeight = (int)(_font.LineSpacing * FONT_SCALE_BODY) + 4;

            // Content section (state + wrapped description)
            int descLines = WrapText(_questData?.Description ?? "", WINDOW_WIDTH - PANEL_PADDING * 2 - 24, FONT_SCALE_BODY).Count;
            int stateExtra = !string.IsNullOrEmpty(_questData?.StateText) ? lineHeight + 8 : 0;
            _contentHeight = Math.Max(84, descLines * lineHeight + stateExtra + 22);

            // Requirements section
            int reqCount = _questData?.Requirements?.Count ?? 0;
            int requirementsHeight = reqCount > 0 ? 34 + reqCount * 28 + 8 : 0;

            // Items section (only show for Active or Complete quests, not Inactive)
            bool showItems = _questData?.State == LegacyQuestState.Active || _questData?.State == LegacyQuestState.Complete;
            int itemCount = showItems ? (_questData?.RequiredItems?.Count ?? 0) : 0;
            int itemsHeight = itemCount > 0 ? 34 + itemCount * 28 + 8 : 0;

            // Footer (buttons + bottom frame padding)
            int footerHeight = BUTTON_HEIGHT + 30;

            // Total height
            _calculatedHeight = y + _contentHeight + SECTION_SPACING;
            if (requirementsHeight > 0) _calculatedHeight += requirementsHeight + SECTION_SPACING;
            if (itemsHeight > 0) _calculatedHeight += itemsHeight + SECTION_SPACING;
            _calculatedHeight += footerHeight;

            _calculatedHeight = Math.Clamp(_calculatedHeight, MIN_WINDOW_HEIGHT, MAX_WINDOW_HEIGHT);

            ControlSize = new Point(WINDOW_WIDTH, _calculatedHeight);
            ViewSize = ControlSize;

            BuildLayoutMetrics();
        }

        private void BuildLayoutMetrics()
        {
            _headerRect = new Rectangle(0, 0, WINDOW_WIDTH, HEADER_HEIGHT);
            _closeButtonRect = S6ClassicFrame.GetBuiltInCloseRect(new Rectangle(0, 0, WINDOW_WIDTH, _calculatedHeight));

            int y = HEADER_HEIGHT + SECTION_SPACING;

            // Content (description) section
            _contentRect = new Rectangle(PANEL_PADDING, y, WINDOW_WIDTH - PANEL_PADDING * 2, _contentHeight);
            y += _contentHeight + SECTION_SPACING;

            // Requirements section
            int reqCount = _questData?.Requirements?.Count ?? 0;
            int reqHeight = reqCount > 0 ? 34 + reqCount * 28 + 8 : 0;
            if (reqHeight > 0)
            {
                _requirementsRect = new Rectangle(PANEL_PADDING, y, WINDOW_WIDTH - PANEL_PADDING * 2, reqHeight);
                y += reqHeight + SECTION_SPACING;
            }
            else
            {
                _requirementsRect = Rectangle.Empty;
            }

            // Items section (only show for Active or Complete quests, not Inactive)
            bool showItems = _questData?.State == LegacyQuestState.Active || _questData?.State == LegacyQuestState.Complete;
            int itemCount = showItems ? (_questData?.RequiredItems?.Count ?? 0) : 0;
            int itemsHeight = itemCount > 0 ? 34 + itemCount * 28 + 8 : 0;
            if (itemsHeight > 0)
            {
                _itemsRect = new Rectangle(PANEL_PADDING, y, WINDOW_WIDTH - PANEL_PADDING * 2, itemsHeight);
                y += itemsHeight + SECTION_SPACING;
            }
            else
            {
                _itemsRect = Rectangle.Empty;
            }

            // Footer with S6 pill buttons (kept cleanly above the bottom S6 scrollwork border)
            int footerY = _calculatedHeight - BUTTON_HEIGHT - 22;
            _footerRect = new Rectangle(PANEL_PADDING, footerY - 6, WINDOW_WIDTH - PANEL_PADDING * 2, BUTTON_HEIGHT + 12);

            if (_infoOnly)
            {
                int okX = (WINDOW_WIDTH - BUTTON_WIDTH) / 2;
                _acceptButtonRect = new Rectangle(okX, footerY, BUTTON_WIDTH, BUTTON_HEIGHT);
                _rejectButtonRect = Rectangle.Empty;
            }
            else
            {
                int totalWidth = BUTTON_WIDTH * 2 + BUTTON_GAP;
                int startX = (WINDOW_WIDTH - totalWidth) / 2;
                _acceptButtonRect = new Rectangle(startX, footerY, BUTTON_WIDTH, BUTTON_HEIGHT);
                _rejectButtonRect = new Rectangle(startX + BUTTON_WIDTH + BUTTON_GAP, footerY, BUTTON_WIDTH, BUTTON_HEIGHT);
            }
        }

        private void ForceAlignNow()
        {
            if (Parent == null || Align == ControlAlign.None) return;

            if (Align.HasFlag(ControlAlign.VerticalCenter))
                Y = (Parent.DisplaySize.Y / 2) - (DisplaySize.Y / 2);
            else if (Align.HasFlag(ControlAlign.Top))
                Y = 20;
            else if (Align.HasFlag(ControlAlign.Bottom))
                Y = Parent.DisplaySize.Y - DisplaySize.Y - 20;

            if (Align.HasFlag(ControlAlign.HorizontalCenter))
                X = (Parent.DisplaySize.X / 2) - (DisplaySize.X / 2);
            else if (Align.HasFlag(ControlAlign.Left))
                X = 20;
            else if (Align.HasFlag(ControlAlign.Right))
                X = Parent.DisplaySize.X - DisplaySize.X - 20;
        }

        // ═══════════════════════════════════════════════════════════════
        // STATIC SURFACE RENDERING
        // ═══════════════════════════════════════════════════════════════

        private void EnsureStaticSurface()
        {
            if (!_staticSurfaceDirty && _staticSurface != null && !_staticSurface.IsDisposed)
                return;

            var gd = GraphicsManager.Instance?.GraphicsDevice;
            if (gd == null) return;

            Client.Main.Graphics.UiRenderTargetPool.Return(_staticSurface);
            _staticSurface = Client.Main.Graphics.UiRenderTargetPool.Rent(gd, ControlSize.X, ControlSize.Y);

            var prev = gd.GetRenderTargets();
            gd.SetRenderTarget(_staticSurface);
            gd.Clear(Color.Transparent);

            var sb = GraphicsManager.Instance.Sprite;
            using (new SpriteBatchScope(sb, SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp))
            {
                DrawStaticElements(sb);
            }

            gd.SetRenderTargets(prev);
            _staticSurfaceDirty = false;
        }

        private void InvalidateStaticSurface() => _staticSurfaceDirty = true;

        private void DrawStaticElements(SpriteBatch sb)
        {
            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null) return;

            var windowRect = new Rectangle(0, 0, ControlSize.X, ControlSize.Y);
            string title = _questData?.Title ?? "职业转职";
            string subtitle = !string.IsNullOrEmpty(_questData?.NpcName) ? $"NPC：{_questData.NpcName}" : null;
            S6ClassicFrame.DrawWindowFrame(sb, windowRect, title, 1f, subtitle: subtitle, titleColor: new Color(255, 224, 140));

            DrawContentSection(sb);

            if (_requirementsRect.Width > 0)
                DrawRequirementsSection(sb);

            if (_itemsRect.Width > 0)
                DrawItemsSection(sb);
        }

        private void DrawSectionHeader(SpriteBatch sb, string title, int x, int y, int width)
        {
            if (_font == null) return;

            int barW = Math.Min(width - 16, 220);
            var barRect = new Rectangle(x + (width - barW) / 2, y + 4, barW, 22);
            S6ClassicFrame.DrawStatHeaderBox(sb, barRect, 1f);

            float scale = FONT_SCALE_HEADER;
            Vector2 size = _font.MeasureString(title) * scale;
            Vector2 textPos = new(barRect.X + (barRect.Width - size.X) / 2f, barRect.Y + (barRect.Height - size.Y) / 2f);
            DrawTextWithShadow(sb, title, (int)textPos.X, (int)textPos.Y, scale, new Color(255, 224, 140));
        }

        private void DrawContentSection(SpriteBatch sb)
        {
            S6ClassicFrame.DrawTableBox(sb, _contentRect, 1f, 0.58f);

            if (_font == null || _questData == null) return;

            float scale = FONT_SCALE_BODY;
            int lineHeight = (int)(_font.LineSpacing * scale) + 4;
            int x = _contentRect.X + 12;
            int y = _contentRect.Y + 10;

            if (!string.IsNullOrEmpty(_questData.StateText))
            {
                Color stateColor = _questData.State switch
                {
                    LegacyQuestState.Complete => Theme.Success,
                    LegacyQuestState.Active => Theme.Warning,
                    LegacyQuestState.Inactive => new Color(210, 214, 222),
                    _ => Theme.TextDark
                };
                DrawTextWithShadow(sb, $"当前状态：{_questData.StateText}", x, y, scale, stateColor);
                y += lineHeight + 6;
            }

            // Description (wrapped)
            var lines = WrapText(_questData.Description ?? "", _contentRect.Width - 24, scale);
            foreach (var line in lines)
            {
                if (y + lineHeight > _contentRect.Bottom - 8) break;
                DrawTextWithShadow(sb, line, x, y, scale, new Color(228, 226, 218));
                y += lineHeight;
            }
        }

        private void DrawRequirementsSection(SpriteBatch sb)
        {
            S6ClassicFrame.DrawTableBox(sb, _requirementsRect, 1f, 0.58f);
            DrawSectionHeader(sb, "转职条件", _requirementsRect.X, _requirementsRect.Y + 2, _requirementsRect.Width);

            if (_font == null || _questData?.Requirements == null) return;

            float scale = FONT_SCALE_BODY;
            int lineHeight = 28;
            int x = _requirementsRect.X + 12;
            int y = _requirementsRect.Y + 32;

            foreach (var req in _questData.Requirements)
            {
                DrawRequirementLine(sb, req, x, y, _requirementsRect.Width - 24, scale);
                y += lineHeight;
            }
        }

        private void DrawRequirementLine(SpriteBatch sb, QuestRequirement req, int x, int y, int width, float scale)
        {
            Color indicatorColor = req.IsMet ? Theme.Success : Theme.Danger;
            string indicator = req.IsMet ? "[OK]" : "[X]";

            DrawTextWithShadow(sb, indicator, x, y, scale, indicatorColor);
            DrawTextWithShadow(sb, req.Label, x + 36, y, scale, new Color(228, 226, 218));

            string valueText = $"{req.CurrentValue} / {req.RequiredValue}";
            float valW = _font.MeasureString(valueText).X * scale;
            int valueX = _requirementsRect.Right - 14 - (int)valW;
            DrawTextWithShadow(sb, valueText, valueX, y, scale, req.IsMet ? Theme.Success : Theme.Danger);
        }

        private void DrawItemsSection(SpriteBatch sb)
        {
            S6ClassicFrame.DrawTableBox(sb, _itemsRect, 1f, 0.58f);
            DrawSectionHeader(sb, "所需物品", _itemsRect.X, _itemsRect.Y + 2, _itemsRect.Width);

            if (_font == null || _questData?.RequiredItems == null) return;

            float scale = FONT_SCALE_BODY;
            int lineHeight = 28;
            int x = _itemsRect.X + 12;
            int y = _itemsRect.Y + 32;

            foreach (var item in _questData.RequiredItems)
            {
                DrawItemLine(sb, item, x, y, _itemsRect.Width - 24, scale);
                y += lineHeight;
            }
        }

        private void DrawItemLine(SpriteBatch sb, QuestItem item, int x, int y, int width, float scale)
        {
            Color indicatorColor = item.IsMet ? Theme.Success : Theme.Danger;
            string indicator = item.IsMet ? "[OK]" : "[X]";

            DrawTextWithShadow(sb, indicator, x, y, scale, indicatorColor);
            DrawTextWithShadow(sb, item.Name, x + 36, y, scale, new Color(228, 226, 218));

            string countText = item.RequiredCount > 1
                ? $"{item.CurrentCount} / {item.RequiredCount}"
                : (item.IsMet ? "已拥有" : "缺少");
            float valW = _font.MeasureString(countText).X * scale;
            int valueX = _itemsRect.Right - 14 - (int)valW;
            DrawTextWithShadow(sb, countText, valueX, y, scale, item.IsMet ? Theme.Success : Theme.Danger);
        }

        // ═══════════════════════════════════════════════════════════════
        // DYNAMIC CONTENT (S6 close highlight + classic pill buttons)
        // ═══════════════════════════════════════════════════════════════

        private void DrawDynamicContent(SpriteBatch sb)
        {
            S6ClassicFrame.DrawBuiltInCloseHover(sb, new Rectangle(DisplayRectangle.Location, ViewSize), _closeHovered, Alpha);

            S6ClassicFrame.DrawThreeFramePillButton(
                sb,
                Translate(_acceptButtonRect),
                _infoOnly ? "确定" : "继续",
                _acceptHovered,
                _acceptPressed,
                selected: false,
                disabled: false,
                fontSize: 13f,
                alpha: Alpha,
                useSmall: true);

            if (!_infoOnly && _rejectButtonRect.Width > 0)
            {
                S6ClassicFrame.DrawThreeFramePillButton(
                    sb,
                    Translate(_rejectButtonRect),
                    "关闭",
                    _rejectHovered,
                    _rejectPressed,
                    selected: false,
                    disabled: false,
                    fontSize: 13f,
                    alpha: Alpha,
                    useSmall: true);
            }
        }

        private Rectangle Translate(Rectangle rect)
            => new(DisplayRectangle.X + rect.X, DisplayRectangle.Y + rect.Y, rect.Width, rect.Height);

        // ═══════════════════════════════════════════════════════════════
        // INTERACTION
        // ═══════════════════════════════════════════════════════════════

        private void UpdateHoverStates(Point mousePos)
        {
            _closeHovered = Translate(_closeButtonRect).Contains(mousePos);
            _acceptHovered = Translate(_acceptButtonRect).Contains(mousePos);
            _rejectHovered = !_infoOnly && Translate(_rejectButtonRect).Contains(mousePos);
        }

        private void HandleWindowDrag(Point mousePos)
        {
            bool leftPressed = MuGame.Instance.UiMouseState.LeftButton == ButtonState.Pressed;
            bool leftJustPressed = leftPressed && MuGame.Instance.PrevUiMouseState.LeftButton == ButtonState.Released;
            bool leftJustReleased = !leftPressed && MuGame.Instance.PrevUiMouseState.LeftButton == ButtonState.Pressed;

            if (leftJustPressed && IsMouseOverDragArea(mousePos) && !_isDragging)
            {
                _mouseCaptured = true;
                Scene?.SetMouseInputConsumed();

                DateTime now = DateTime.Now;
                if ((now - _lastClickTime).TotalMilliseconds < 500)
                {
                    Align = ControlAlign.HorizontalCenter | ControlAlign.VerticalCenter;
                    ForceAlignNow();
                    Align = ControlAlign.None;
                    _lastClickTime = DateTime.MinValue;
                }
                else
                {
                    _isDragging = true;
                    _dragOffset = new Point(mousePos.X - X, mousePos.Y - Y);
                    Align = ControlAlign.None;
                    _lastClickTime = now;
                }
            }
            else if (leftJustReleased && _isDragging)
            {
                _isDragging = false;
                _mouseCaptured = false;
            }
            else if (_isDragging && leftPressed)
            {
                Scene?.SetMouseInputConsumed();
                X = mousePos.X - _dragOffset.X;
                Y = mousePos.Y - _dragOffset.Y;
            }
        }

        private bool IsMouseOverDragArea(Point mousePos)
        {
            var header = Translate(new Rectangle(0, 0, ControlSize.X, HEADER_HEIGHT));
            return header.Contains(mousePos) && !Translate(_closeButtonRect).Contains(mousePos);
        }

        private void HandleButtonClicks(Point mousePos)
        {
            bool leftPressed = MuGame.Instance.UiMouseState.LeftButton == ButtonState.Pressed;
            bool leftJustPressed = leftPressed && MuGame.Instance.PrevUiMouseState.LeftButton == ButtonState.Released;
            bool leftJustReleased = !leftPressed && MuGame.Instance.PrevUiMouseState.LeftButton == ButtonState.Pressed;

            if (leftJustPressed)
            {
                if (_closeHovered)
                {
                    SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                    Scene?.SetMouseInputConsumed();
                    Close();
                    return;
                }

                if (_acceptHovered)
                {
                    _acceptPressed = true;
                    _rejectPressed = false;
                    _mouseCaptured = true;
                    Scene?.SetMouseInputConsumed();
                    return;
                }

                if (_rejectHovered)
                {
                    _rejectPressed = true;
                    _acceptPressed = false;
                    _mouseCaptured = true;
                    Scene?.SetMouseInputConsumed();
                }
            }

            if (_mouseCaptured && leftPressed)
            {
                Scene?.SetMouseInputConsumed();
            }

            if (!leftJustReleased)
            {
                return;
            }

            if (_mouseCaptured)
            {
                // Important: consume release as well, to prevent click-through to the world
                // when the dialog closes (or when the mouse is released outside the button).
                Scene?.SetMouseInputConsumed();
            }

            if (_acceptPressed && _acceptHovered)
            {
                int handlerCount = Accepted?.GetInvocationList()?.Length ?? 0;
                _logger?.LogInformation("[QuestDialog] Accept/Continue clicked! Handlers={Count}, infoOnly={InfoOnly}",
                    handlerCount, _infoOnly);

                SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");

                try
                {
                    Accepted?.Invoke();
                }
                catch (Exception ex)
                {
                    _logger?.LogError(ex, "[QuestDialog] Error invoking Accepted event");
                }

                _acceptPressed = false;
                _rejectPressed = false;
                _mouseCaptured = false;
                Close();
                return;
            }

            if (_rejectPressed && _rejectHovered)
            {
                _logger?.LogInformation("[QuestDialog] Close/Reject clicked!");
                SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                Rejected?.Invoke();
                _acceptPressed = false;
                _rejectPressed = false;
                _mouseCaptured = false;
                Close();
                return;
            }

            _acceptPressed = false;
            _rejectPressed = false;
            _mouseCaptured = false;
        }

        // ═══════════════════════════════════════════════════════════════
        // HELPERS
        // ═══════════════════════════════════════════════════════════════

        private void DrawTextWithShadow(SpriteBatch sb, string text, int x, int y, float scale, Color color)
        {
            sb.DrawString(_font, text, new Vector2(x + 1, y + 1), Color.Black * 0.6f, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            sb.DrawString(_font, text, new Vector2(x, y), color, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        }

        private List<string> WrapText(string text, int maxWidth, float scale)
        {
            var lines = new List<string>();
            if (_font == null || string.IsNullOrEmpty(text))
            {
                lines.Add(text ?? "");
                return lines;
            }

            // Handle explicit line breaks
            var paragraphs = text.Replace("\\n", "\n").Split('\n');

            foreach (var paragraph in paragraphs)
            {
                var words = paragraph.Split(' ');
                var currentLine = new StringBuilder();

                foreach (var word in words)
                {
                    string test = currentLine.Length == 0 ? word : currentLine + " " + word;
                    if (_font.MeasureString(test).X * scale <= maxWidth)
                    {
                        currentLine.Clear();
                        currentLine.Append(test);
                        continue;
                    }

                    if (currentLine.Length > 0)
                    {
                        lines.Add(currentLine.ToString());
                        currentLine.Clear();
                    }

                    // Character-by-character fallback for CJK text or long tokens without spaces
                    if (_font.MeasureString(word).X * scale > maxWidth)
                    {
                        foreach (char ch in word)
                        {
                            string next = currentLine.ToString() + ch;
                            if (_font.MeasureString(next).X * scale <= maxWidth)
                            {
                                currentLine.Append(ch);
                            }
                            else
                            {
                                if (currentLine.Length > 0)
                                {
                                    lines.Add(currentLine.ToString());
                                    currentLine.Clear();
                                }
                                currentLine.Append(ch);
                            }
                        }
                    }
                    else
                    {
                        currentLine.Append(word);
                    }
                }

                if (currentLine.Length > 0)
                    lines.Add(currentLine.ToString());
            }

            return lines;
        }
    }
}
